using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryOfflineRuntimePackageEvidence(
    string PackagePath,
    long PackageSize,
    string PackageSha256,
    string ReportPath,
    long ReportSize,
    string ReportSha256,
    DateTimeOffset ObservedUtc,
    DateTimeOffset EvaluatedUtc,
    string FrameworkName,
    string Version,
    StoryWindowsArchitecture Architecture,
    string ExpectedSignerSubject,
    string SourceKind,
    bool AcquisitionConsentRecorded,
    bool AuthenticodeValid,
    bool TimestampPresent,
    bool SigntoolPolicyAllPassed);

public static partial class StoryStandaloneRelease
{
    private sealed record OfflineRuntimePackageAttestation(
        StoryRuntimePrerequisitePlan Plan,
        string PackagePath,
        string ExpectedSignerSubject,
        string ReportPath,
        DateTimeOffset EvaluatedUtc);

    private static readonly ConditionalWeakTable<StoryOfflineRuntimePackageEvidence, OfflineRuntimePackageAttestation> OfflineRuntimePackages = new();

    /// <summary>
    /// Imports explicit offline package/signature evidence for the exact runtime
    /// requirement. It never downloads, executes or installs the package.
    /// </summary>
    public static StoryOfflineRuntimePackageEvidence InspectOfflineRuntimePackageEvidence(
        StoryRuntimePrerequisitePlan plan,
        string packagePath,
        string expectedSignerSubject,
        string reportPath,
        DateTimeOffset evaluatedUtc)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(packagePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedSignerSubject);
        ArgumentException.ThrowIfNullOrWhiteSpace(reportPath);
        _ = VerifyCurrentRuntimePrerequisitePlan(plan);
        if (!RuntimePrerequisitePlans.TryGetValue(plan, out var planAttestation))
            throw new InvalidOperationException("The runtime prerequisite attestation was lost before package inspection.");
        if (evaluatedUtc.Offset != TimeSpan.Zero || evaluatedUtc.Year is < 2020 or > 2200)
            throw new ArgumentOutOfRangeException(nameof(evaluatedUtc), "Use a bounded UTC evaluation time.");
        if (expectedSignerSubject.Length > 240 || expectedSignerSubject.Any(char.IsControl))
            throw new ArgumentException("The expected runtime signer subject is outside the supported boundary.", nameof(expectedSignerSubject));

        var package = ReadExternalEvidenceFile(planAttestation.Inventory, packagePath, 1024L * 1024 * 1024,
            "offline runtime package", captureBytes: false);
        if (!Path.GetExtension(package.Path).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The closed offline runtime package must be an explicit .exe file.");
        var report = ReadExternalEvidenceFile(planAttestation.Inventory, reportPath, 1024 * 1024,
            "offline runtime package report", captureBytes: true);
        var reportBytes = report.Bytes ?? throw new InvalidOperationException("The bounded runtime package report bytes were not captured.");
        if (package.Path.Equals(report.Path, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            || reportBytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The runtime package/report paths or strict UTF-8 boundary are invalid.");
        _ = new UTF8Encoding(false, true).GetString(reportBytes);

        using var document = JsonDocument.Parse(reportBytes, new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 8
        });
        var root = document.RootElement;
        RequireExactProperties(root, "offline runtime package report", "schema", "observed_utc", "package_file_name",
            "package_sha256", "framework_name", "version", "architecture", "source_kind", "acquisition_consent_recorded",
            "authenticode_status", "signer_subject", "timestamp_present", "signtool_policy", "signtool_exit_code");
        if (GetRequiredString(root, "schema", 80) != "storycanvas-offline-runtime-package-evidence-v1")
            throw new InvalidDataException("The offline runtime package report schema is unsupported.");
        var observed = ReadCanonicalUtc(root, "observed_utc");
        if (observed > evaluatedUtc.AddMinutes(5) || evaluatedUtc - observed > TimeSpan.FromDays(7))
            throw new InvalidDataException("The offline runtime package evidence is future-dated or older than seven days.");
        if (GetRequiredString(root, "package_file_name", 240) != Path.GetFileName(package.Path)
            || GetRequiredString(root, "package_sha256", 64) != package.Sha256)
            throw new InvalidDataException("The runtime package report is not bound to the exact supplied package bytes.");
        var frameworkName = GetRequiredString(root, "framework_name", 80);
        var version = GetRequiredString(root, "version", 64);
        if (frameworkName != "Microsoft.WindowsDesktop.App" || version != plan.RequiredWindowsDesktopVersion)
            throw new InvalidDataException("The runtime package report does not match the exact Windows Desktop requirement.");
        var architectureText = GetRequiredString(root, "architecture", 16);
        if (!Enum.TryParse<StoryWindowsArchitecture>(architectureText, false, out var architecture) || architecture != plan.Architecture)
            throw new InvalidDataException("The runtime package architecture does not match the prerequisite plan.");
        var sourceKind = GetRequiredString(root, "source_kind", 48);
        if (sourceKind is not ("offline-user-supplied" or "official-user-approved-download"))
            throw new InvalidDataException("The runtime package source kind is outside the closed consent boundary.");
        var consent = ReadRequiredBoolean(root, "acquisition_consent_recorded");
        if (!consent) throw new InvalidDataException("Runtime package acquisition requires explicit recorded user consent.");
        var authenticode = GetRequiredString(root, "authenticode_status", 16) == "Valid";
        var signer = ReadBoundedDisplayString(root, "signer_subject", 240);
        var timestamp = ReadRequiredBoolean(root, "timestamp_present");
        var signtoolPolicy = GetRequiredString(root, "signtool_policy", 32) == "pa-all";
        var exitCodeElement = GetRequiredUniqueProperty(root, "signtool_exit_code");
        var signtoolExit = exitCodeElement.ValueKind == JsonValueKind.Number && exitCodeElement.TryGetInt32(out var exitCode) && exitCode == 0;
        if (!authenticode || signer != expectedSignerSubject || !timestamp || !signtoolPolicy || !signtoolExit)
            throw new InvalidDataException("The runtime package signature/timestamp/signtool evidence did not pass exactly.");

        _ = VerifyCurrentRuntimePrerequisitePlan(plan);
        var packageCurrent = ReadExternalEvidenceFile(planAttestation.Inventory, package.Path, 1024L * 1024 * 1024,
            "offline runtime package", captureBytes: false);
        var reportCurrent = ReadExternalEvidenceFile(planAttestation.Inventory, report.Path, 1024 * 1024,
            "offline runtime package report", captureBytes: false);
        if (packageCurrent.Sha256 != package.Sha256 || reportCurrent.Sha256 != report.Sha256)
            throw new IOException("The runtime package or evidence report changed during inspection.");
        var evidence = new StoryOfflineRuntimePackageEvidence(package.Path, package.Size, package.Sha256,
            report.Path, report.Size, report.Sha256, observed, evaluatedUtc, frameworkName, version, architecture,
            expectedSignerSubject, sourceKind, consent, authenticode, timestamp, signtoolPolicy && signtoolExit);
        OfflineRuntimePackages.Add(evidence, new OfflineRuntimePackageAttestation(plan, package.Path,
            expectedSignerSubject, report.Path, evaluatedUtc));
        return evidence;
    }

    public static StoryOfflineRuntimePackageEvidence VerifyCurrentOfflineRuntimePackageEvidence(
        StoryOfflineRuntimePackageEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (!OfflineRuntimePackages.TryGetValue(evidence, out var attestation))
            throw new InvalidOperationException("The offline runtime package evidence was not created by this process.");
        var current = InspectOfflineRuntimePackageEvidence(attestation.Plan, attestation.PackagePath,
            attestation.ExpectedSignerSubject, attestation.ReportPath, attestation.EvaluatedUtc);
        if (current != evidence) throw new IOException("The runtime package evidence, report, package or plan changed after inspection.");
        return current;
    }
}
