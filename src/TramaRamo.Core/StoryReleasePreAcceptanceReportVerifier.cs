using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryReleasePreAcceptanceReportEvidence(
    string ReportPath,
    long Size,
    string Sha256,
    string ProductVersion,
    bool ImportedSecurityEvidencePassed,
    string PayloadInventorySha256,
    string SbomSha256,
    string VulnerabilityReportSha256,
    string MalwareReportSha256,
    string SmartScreenReportSha256,
    string InstallerSha256,
    Guid InstallerUpgradeCode,
    IReadOnlyList<string> BlockingGates);

public static partial class StoryStandaloneRelease
{
    private static readonly string[] MandatoryPreAcceptanceGates =
    {
        "actual editor, keyboard, zoom, high-contrast and assistive-technology review",
        "Authenticode, timestamp and signtool verification on final signed bytes",
        "disposable native Storyline open, separate Save As, close/reopen and inventory",
        "final report index whose app, Core and installer hashes match delivered bytes",
        "full serial Windows continuation compile and regression",
        "installer install, repair, update, rollback and uninstall validation",
        "real browser, SCORM schema/PIF and LMS validation"
    };

    private static readonly HashSet<string> AllowedPreAcceptanceGates = new(MandatoryPreAcceptanceGates.Concat(new[]
    {
        "distributed third-party license review",
        "framework-dependent payload security review",
        "malware scan findings or incomplete coverage",
        "managed dependency closure",
        "SmartScreen warning, block, unavailable policy or observation",
        "unresolved vulnerability findings"
    }), StringComparer.Ordinal);

    /// <summary>
    /// Independently reads a standalone pre-acceptance report. It requires no
    /// process attestation and cannot convert the report into release approval.
    /// </summary>
    public static StoryReleasePreAcceptanceReportEvidence InspectPreAcceptanceReportFile(string reportPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reportPath);
        var path = Path.GetFullPath(reportPath);
        var parent = Path.GetDirectoryName(path) ?? throw new InvalidDataException("The pre-acceptance report has no parent directory.");
        EnsureRealPath(parent);
        var file = new FileInfo(path);
        file.Refresh();
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length is < 2 or > 64 * 1024)
            throw new InvalidDataException("The pre-acceptance report is missing, linked or outside the supported size limit.");
        var recordedLength = file.Length;
        var recordedWriteTime = file.LastWriteTimeUtc.Ticks;
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan))
        {
            if (stream.Length != recordedLength) throw new IOException("The pre-acceptance report changed during inspection.");
            bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
        }
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The pre-acceptance report must be strict UTF-8 without a byte-order mark.");
        _ = new UTF8Encoding(false, true).GetString(bytes);
        file.Refresh();
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length != recordedLength
            || file.LastWriteTimeUtc.Ticks != recordedWriteTime)
            throw new IOException("The pre-acceptance report changed during inspection.");

        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 8
        });
        var root = document.RootElement;
        RequireExactProperties(root, "pre-acceptance report", "schema", "status", "product_version",
            "release_allowed", "imported_security_evidence_passed", "hashes", "installer_upgrade_code", "blocking_gates");
        if (GetRequiredString(root, "schema", 80) != "storycanvas-release-preacceptance-report-v1"
            || GetRequiredString(root, "status", 80) != "blocked-pending-independent-gates")
            throw new InvalidDataException("The pre-acceptance schema or blocked status is unsupported.");
        if (ReadRequiredBoolean(root, "release_allowed"))
            throw new InvalidDataException("A pre-acceptance report must never claim release_allowed=true.");
        var importedPassed = ReadRequiredBoolean(root, "imported_security_evidence_passed");
        var productVersion = GetRequiredString(root, "product_version", 32);
        if (!VersionPattern.IsMatch(productVersion)) throw new InvalidDataException("The pre-acceptance product version is not canonical.");

        var hashes = GetRequiredUniqueProperty(root, "hashes");
        RequireExactProperties(hashes, "pre-acceptance hashes", "payload_inventory_sha256", "sbom_sha256",
            "vulnerability_report_sha256", "malware_report_sha256", "smartscreen_report_sha256", "installer_sha256");
        string ReadHash(string name)
        {
            var value = GetRequiredString(hashes, name, 64);
            if (!UpperSha256Pattern.IsMatch(value)) throw new InvalidDataException("A pre-acceptance hash is not canonical uppercase hexadecimal.");
            return value;
        }
        var payloadHash = ReadHash("payload_inventory_sha256");
        var sbomHash = ReadHash("sbom_sha256");
        var vulnerabilityHash = ReadHash("vulnerability_report_sha256");
        var malwareHash = ReadHash("malware_report_sha256");
        var smartScreenHash = ReadHash("smartscreen_report_sha256");
        var installerHash = ReadHash("installer_sha256");

        var upgradeText = GetRequiredString(root, "installer_upgrade_code", 36);
        if (!Guid.TryParseExact(upgradeText, "D", out var upgradeCode) || upgradeCode != InstallerUpgradeCode)
            throw new InvalidDataException("The pre-acceptance installer family does not match StoryCanvas.");
        var gatesElement = GetRequiredUniqueProperty(root, "blocking_gates");
        if (gatesElement.ValueKind != JsonValueKind.Array || gatesElement.GetArrayLength() is < 7 or > 13)
            throw new InvalidDataException("The pre-acceptance blocking-gate list is outside the closed boundary.");
        var gates = new List<string>();
        foreach (var item in gatesElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) throw new InvalidDataException("A pre-acceptance blocking gate is not text.");
            var value = item.GetString()!;
            if (!AllowedPreAcceptanceGates.Contains(value)) throw new InvalidDataException("The pre-acceptance report contains an unknown blocking gate.");
            gates.Add(value);
        }
        if (gates.Count != gates.Distinct(StringComparer.Ordinal).Count()
            || !gates.SequenceEqual(gates.OrderBy(value => value, StringComparer.Ordinal), StringComparer.Ordinal)
            || MandatoryPreAcceptanceGates.Any(required => !gates.Contains(required, StringComparer.Ordinal)))
            throw new InvalidDataException("The pre-acceptance report omits, duplicates or reorders mandatory blocking gates.");

        return new StoryReleasePreAcceptanceReportEvidence(path, recordedLength,
            Convert.ToHexString(SHA256.HashData(bytes)), productVersion, importedPassed, payloadHash, sbomHash,
            vulnerabilityHash, malwareHash, smartScreenHash, installerHash, upgradeCode, gates.AsReadOnly());
    }
}
