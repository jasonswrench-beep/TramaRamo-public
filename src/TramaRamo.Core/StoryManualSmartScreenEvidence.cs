using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryManualSmartScreenObservation(
    string Subject,
    string Sha256,
    bool AcquiredAsDownload,
    bool ZoneIdentifierPresent,
    bool LaunchAttempted,
    bool BypassAttempted,
    string Outcome,
    string PublisherDisplayed,
    string ScreenshotSha256);

public sealed record StoryManualSmartScreenEvidence(
    string ReportPath,
    long ReportSize,
    string ReportSha256,
    string InstallerPath,
    long InstallerSize,
    string InstallerSha256,
    string ExpectedSignerSubject,
    DateTimeOffset ObservedUtc,
    DateTimeOffset EvaluatedUtc,
    string WindowsEdition,
    string WindowsVersion,
    string WindowsBuild,
    string PolicyState,
    bool Passed,
    IReadOnlyList<StoryManualSmartScreenObservation> Observations);

public static partial class StoryStandaloneRelease
{
    private sealed record SmartScreenEvidenceAttestation(
        StoryStandaloneReleaseInventory Inventory,
        string InstallerPath,
        string ExpectedSignerSubject,
        string ReportPath,
        DateTimeOffset EvaluatedUtc);

    private static readonly ConditionalWeakTable<StoryManualSmartScreenEvidence, SmartScreenEvidenceAttestation> SmartScreenEvidence = new();

    /// <summary>
    /// Imports explicit manual downloaded-launch observations for the exact app
    /// entry point and installer. Installer hashing is streamed; only the
    /// bounded JSON report is retained in memory. It never launches a file or
    /// bypasses a warning.
    /// </summary>
    public static StoryManualSmartScreenEvidence InspectManualSmartScreenEvidence(
        StoryStandaloneReleaseInventory inventory,
        string installerPath,
        string expectedSignerSubject,
        string reportPath,
        DateTimeOffset evaluatedUtc)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentException.ThrowIfNullOrWhiteSpace(installerPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedSignerSubject);
        ArgumentException.ThrowIfNullOrWhiteSpace(reportPath);
        VerifyCurrentInventory(inventory);
        if (evaluatedUtc.Offset != TimeSpan.Zero || evaluatedUtc.Year is < 2020 or > 2200)
            throw new ArgumentOutOfRangeException(nameof(evaluatedUtc), "Use a bounded UTC evaluation time.");
        if (expectedSignerSubject.Length > 240 || expectedSignerSubject.Any(char.IsControl))
            throw new ArgumentException("The expected signer subject is outside the supported boundary.", nameof(expectedSignerSubject));

        var installer = ReadExternalEvidenceFile(inventory, installerPath, 1024L * 1024 * 1024, "installer", captureBytes: false);
        var report = ReadExternalEvidenceFile(inventory, reportPath, 1024 * 1024, "SmartScreen report", captureBytes: true);
        if (installer.Path.Equals(report.Path, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("The installer and SmartScreen report must be separate files.");
        var reportBytes = report.Bytes ?? throw new InvalidOperationException("The bounded SmartScreen report bytes were not captured.");
        if (reportBytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The SmartScreen report must be strict UTF-8 without a byte-order mark.");
        _ = new UTF8Encoding(false, true).GetString(reportBytes);

        using var document = JsonDocument.Parse(reportBytes, new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 12
        });
        var root = document.RootElement;
        RequireExactProperties(root, "SmartScreen report", "schema", "observed_utc", "windows", "policy_state", "observations");
        if (GetRequiredString(root, "schema", 80) != "storycanvas-manual-smartscreen-evidence-v1")
            throw new InvalidDataException("The SmartScreen report schema is unsupported.");
        var observedUtc = ReadCanonicalUtc(root, "observed_utc");
        if (observedUtc > evaluatedUtc.AddMinutes(5) || evaluatedUtc - observedUtc > TimeSpan.FromDays(7))
            throw new InvalidDataException("The SmartScreen observation is future-dated or older than seven days.");

        var windows = GetRequiredUniqueProperty(root, "windows");
        RequireExactProperties(windows, "Windows observation", "edition", "version", "build");
        var windowsEdition = ReadBoundedDisplayString(windows, "edition", 120);
        var windowsVersion = ReadBoundedDisplayString(windows, "version", 80);
        var windowsBuild = ReadBoundedDisplayString(windows, "build", 80);
        var policyState = GetRequiredString(root, "policy_state", 32);
        if (policyState is not ("enabled" or "disabled" or "unavailable"))
            throw new InvalidDataException("The SmartScreen policy state is outside the closed vocabulary.");

        var appFile = inventory.Files.Single(file => file.RelativePath == inventory.EntryPoint);
        var expectedHashes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["application_entrypoint"] = appFile.Sha256,
            ["installer"] = installer.Sha256
        };
        var observationsElement = GetRequiredUniqueProperty(root, "observations");
        if (observationsElement.ValueKind != JsonValueKind.Array || observationsElement.GetArrayLength() != 2)
            throw new InvalidDataException("The SmartScreen report requires exactly app-entrypoint and installer observations.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var observations = new List<StoryManualSmartScreenObservation>();
        foreach (var item in observationsElement.EnumerateArray())
        {
            RequireExactProperties(item, "SmartScreen observation", "subject", "sha256", "acquired_as_download",
                "zone_identifier_present", "launch_attempted", "bypass_attempted", "outcome", "publisher_displayed", "screenshot_sha256");
            var subject = GetRequiredString(item, "subject", 40);
            if (!seen.Add(subject) || !expectedHashes.TryGetValue(subject, out var expectedHash))
                throw new InvalidDataException("The SmartScreen report contains a duplicate or unsupported subject.");
            var hash = GetRequiredString(item, "sha256", 64);
            if (hash != expectedHash) throw new InvalidDataException("A SmartScreen observation is not bound to the exact subject bytes.");
            var acquired = ReadRequiredBoolean(item, "acquired_as_download");
            var zone = ReadRequiredBoolean(item, "zone_identifier_present");
            var attempted = ReadRequiredBoolean(item, "launch_attempted");
            var bypass = ReadRequiredBoolean(item, "bypass_attempted");
            if (!acquired || !zone || !attempted || bypass)
                throw new InvalidDataException("SmartScreen evidence requires downloaded provenance, zone evidence, an attempted launch and no bypass attempt.");
            var outcome = GetRequiredString(item, "outcome", 32);
            if (outcome is not ("no_warning" or "warning" or "blocked" or "unavailable"))
                throw new InvalidDataException("A SmartScreen outcome is outside the closed vocabulary.");
            var publisher = ReadBoundedDisplayString(item, "publisher_displayed", 240);
            if (publisher != expectedSignerSubject)
                throw new InvalidDataException("The displayed publisher does not match the explicit expected signer subject.");
            var screenshotSha = GetRequiredString(item, "screenshot_sha256", 64);
            if (!UpperSha256Pattern.IsMatch(screenshotSha))
                throw new InvalidDataException("A SmartScreen screenshot SHA-256 is not canonical uppercase hexadecimal.");
            observations.Add(new StoryManualSmartScreenObservation(subject, hash, acquired, zone, attempted, bypass,
                outcome, publisher, screenshotSha));
        }
        observations.Sort((left, right) => StringComparer.Ordinal.Compare(left.Subject, right.Subject));
        var passed = policyState == "enabled" && observations.All(item => item.Outcome == "no_warning");
        VerifyCurrentInventory(inventory);
        var installerCurrent = ReadExternalEvidenceFile(inventory, installer.Path, 1024L * 1024 * 1024, "installer", captureBytes: false);
        var reportCurrent = ReadExternalEvidenceFile(inventory, report.Path, 1024 * 1024, "SmartScreen report", captureBytes: false);
        if (installerCurrent.Sha256 != installer.Sha256 || reportCurrent.Sha256 != report.Sha256)
            throw new IOException("The installer or SmartScreen report changed during inspection.");

        var evidence = new StoryManualSmartScreenEvidence(report.Path, report.Size, report.Sha256, installer.Path,
            installer.Size, installer.Sha256, expectedSignerSubject, observedUtc, evaluatedUtc, windowsEdition,
            windowsVersion, windowsBuild, policyState, passed, observations.AsReadOnly());
        SmartScreenEvidence.Add(evidence, new SmartScreenEvidenceAttestation(inventory, installer.Path,
            expectedSignerSubject, report.Path, evaluatedUtc));
        return evidence;
    }

    public static StoryManualSmartScreenEvidence VerifyCurrentManualSmartScreenEvidence(StoryManualSmartScreenEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (!SmartScreenEvidence.TryGetValue(evidence, out var attestation))
            throw new InvalidOperationException("The SmartScreen evidence was not created by this process.");
        var current = InspectManualSmartScreenEvidence(attestation.Inventory, attestation.InstallerPath,
            attestation.ExpectedSignerSubject, attestation.ReportPath, attestation.EvaluatedUtc);
        if (current.ReportPath != evidence.ReportPath || current.ReportSize != evidence.ReportSize || current.ReportSha256 != evidence.ReportSha256
            || current.InstallerPath != evidence.InstallerPath || current.InstallerSize != evidence.InstallerSize || current.InstallerSha256 != evidence.InstallerSha256
            || current.ExpectedSignerSubject != evidence.ExpectedSignerSubject || current.ObservedUtc != evidence.ObservedUtc || current.EvaluatedUtc != evidence.EvaluatedUtc
            || current.WindowsEdition != evidence.WindowsEdition || current.WindowsVersion != evidence.WindowsVersion || current.WindowsBuild != evidence.WindowsBuild
            || current.PolicyState != evidence.PolicyState || current.Passed != evidence.Passed || !current.Observations.SequenceEqual(evidence.Observations))
            throw new IOException("The SmartScreen evidence, report, installer or payload changed after inspection.");
        return current;
    }

    private sealed record ExternalEvidenceFile(string Path, long Size, string Sha256, byte[]? Bytes);

    private static ExternalEvidenceFile ReadExternalEvidenceFile(StoryStandaloneReleaseInventory inventory,
        string sourcePath, long maximumBytes, string label, bool captureBytes)
    {
        var fullPath = Path.GetFullPath(sourcePath);
        var payloadPrefix = inventory.SourceDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (fullPath.StartsWith(payloadPrefix, comparison) || fullPath.Equals(inventory.SourceDirectory, comparison))
            throw new InvalidDataException("The " + label + " must remain outside the release payload.");
        var parent = Path.GetDirectoryName(fullPath) ?? throw new InvalidDataException("The " + label + " has no parent directory.");
        EnsureRealPath(parent);
        var file = new FileInfo(fullPath);
        file.Refresh();
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length is < 1 || file.Length > maximumBytes)
            throw new InvalidDataException("The " + label + " is missing, linked or outside the supported size limit.");
        var length = file.Length;
        var writeTime = file.LastWriteTimeUtc.Ticks;
        byte[]? bytes = null;
        byte[] hash;
        using (var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan))
        {
            if (stream.Length != length) throw new IOException("The " + label + " changed during inspection.");
            if (captureBytes)
            {
                if (stream.Length > int.MaxValue) throw new NotSupportedException("The captured evidence file is too large for bounded parsing.");
                bytes = new byte[(int)stream.Length];
                stream.ReadExactly(bytes);
                hash = SHA256.HashData(bytes);
            }
            else
                hash = SHA256.HashData(stream);
        }
        file.Refresh();
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length != length || file.LastWriteTimeUtc.Ticks != writeTime)
            throw new IOException("The " + label + " changed during inspection.");
        return new ExternalEvidenceFile(fullPath, length, Convert.ToHexString(hash), bytes);
    }

    private static bool ReadRequiredBoolean(JsonElement owner, string propertyName)
    {
        var value = GetRequiredUniqueProperty(owner, propertyName);
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidDataException("A SmartScreen Boolean field is not a JSON Boolean.")
        };
    }
}
