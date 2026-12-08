using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryReleasePreAcceptanceReport(
    string Schema,
    string Status,
    string Utf8Json,
    int Utf8ByteCount,
    string Utf8Sha256);

public static partial class StoryStandaloneRelease
{
    private sealed record PreAcceptanceReportAttestation(StoryReleasePreAcceptanceReview Review, string PayloadDirectory);
    private static readonly ConditionalWeakTable<StoryReleasePreAcceptanceReport, PreAcceptanceReportAttestation> PreAcceptanceReports = new();

    /// <summary>Renders the exact current nonpromoting review to deterministic no-BOM JSON in memory.</summary>
    public static StoryReleasePreAcceptanceReport RenderPreAcceptanceReport(StoryReleasePreAcceptanceReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        var current = VerifyCurrentPreAcceptanceReview(review);
        if (current.ReleaseAllowed) throw new InvalidDataException("A pre-acceptance report cannot render a release-allowed review.");
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", "storycanvas-release-preacceptance-report-v1");
            writer.WriteString("status", "blocked-pending-independent-gates");
            writer.WriteString("product_version", current.ProductVersion);
            writer.WriteBoolean("release_allowed", false);
            writer.WriteBoolean("imported_security_evidence_passed", current.ImportedSecurityEvidencePassed);
            writer.WriteStartObject("hashes");
            writer.WriteString("payload_inventory_sha256", current.PayloadInventorySha256);
            writer.WriteString("sbom_sha256", current.SbomSha256);
            writer.WriteString("vulnerability_report_sha256", current.VulnerabilityReportSha256);
            writer.WriteString("malware_report_sha256", current.MalwareReportSha256);
            writer.WriteString("smartscreen_report_sha256", current.SmartScreenReportSha256);
            writer.WriteString("installer_sha256", current.InstallerSha256);
            writer.WriteEndObject();
            writer.WriteString("installer_upgrade_code", current.InstallerUpgradeCode.ToString("D"));
            writer.WriteStartArray("blocking_gates");
            foreach (var blocker in current.BlockingGates) writer.WriteStringValue(blocker);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        var bytes = output.ToArray();
        var json = new UTF8Encoding(false, true).GetString(bytes);
        var report = new StoryReleasePreAcceptanceReport("storycanvas-release-preacceptance-report-v1",
            "blocked-pending-independent-gates", json, bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)));
        if (!PreAcceptanceReviews.TryGetValue(review, out var reviewAttestation))
            throw new InvalidOperationException("The pre-acceptance review attestation was lost before rendering.");
        PreAcceptanceReports.Add(report, new PreAcceptanceReportAttestation(review, reviewAttestation.Inventory.SourceDirectory));
        return report;
    }

    public static StoryReleasePreAcceptanceReport VerifyCurrentPreAcceptanceReport(StoryReleasePreAcceptanceReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (!PreAcceptanceReports.TryGetValue(report, out var attestation))
            throw new InvalidOperationException("The pre-acceptance report was not created by this process.");
        var current = RenderPreAcceptanceReport(attestation.Review);
        if (current.Schema != report.Schema || current.Status != report.Status || current.Utf8Json != report.Utf8Json
            || current.Utf8ByteCount != report.Utf8ByteCount || current.Utf8Sha256 != report.Utf8Sha256)
            throw new IOException("The pre-acceptance report or its exact review evidence changed after rendering.");
        return current;
    }

    private static (byte[] Bytes, string PayloadDirectory) GetAttestedPreAcceptanceReportBytes(StoryReleasePreAcceptanceReport report)
    {
        _ = VerifyCurrentPreAcceptanceReport(report);
        if (!PreAcceptanceReports.TryGetValue(report, out var attestation))
            throw new InvalidOperationException("The pre-acceptance report attestation was lost before writing.");
        var bytes = new UTF8Encoding(false, true).GetBytes(report.Utf8Json);
        if (bytes.Length != report.Utf8ByteCount || Convert.ToHexString(SHA256.HashData(bytes)) != report.Utf8Sha256)
            throw new InvalidDataException("The pre-acceptance report bytes do not match their attested evidence.");
        return (bytes, attestation.PayloadDirectory);
    }
}
