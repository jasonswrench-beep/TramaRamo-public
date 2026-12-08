using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace TramaRamo.Core;

public sealed record StoryDiagnosticsTextDocument(string Text, long Utf8Size, string Utf8Sha256,
    string ReportEvidenceSha256);

public static class StoryDiagnosticsTextRenderer
{
    private const int MaximumNotices = 2048;
    internal const int MaximumDiagnosticsBytes = 4 * 1024 * 1024;
    private static readonly ConditionalWeakTable<StoryDiagnosticsTextDocument, byte[]> Documents = new();

    public static StoryDiagnosticsTextDocument Render(StoryDiagnosticsReport report)
    {
        Validate(report);
        var project = report.Project;
        var recovery = report.Recovery;
        var lines = new List<string>
        {
            "TramaRamo diagnostics",
            "Generated UTC: " + report.GeneratedUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
            "Evidence SHA-256: " + report.EvidenceSha256,
            "",
            "PROJECT",
            "Source: " + OneLine(project.SourcePath),
            "Source size: " + project.SourceSize.ToString(CultureInfo.InvariantCulture) + " bytes",
            "Source SHA-256: " + project.SourceSha256,
            "Matches opened bytes: " + YesNo(project.SourceMatchesOpenedBytes),
            "Application version: " + OneLine(project.AppVersion),
            "Package entries: " + project.EntryCount.ToString(CultureInfo.InvariantCulture),
            "Scenes: " + project.SceneCount.ToString(CultureInfo.InvariantCulture),
            "Slides: " + project.SlideCount.ToString(CultureInfo.InvariantCulture),
            "Variables: " + project.VariableCount.ToString(CultureInfo.InvariantCulture),
            "Media items: " + project.MediaCount.ToString(CultureInfo.InvariantCulture),
            "Dirty: " + YesNo(project.IsDirty),
            "Pending changes: " + project.PendingChanges.ToString(CultureInfo.InvariantCulture),
            "Can undo: " + YesNo(project.CanUndo),
            "Can redo: " + YesNo(project.CanRedo),
            "",
            "RECOVERY",
            "Candidates: " + recovery.CandidateCount.ToString(CultureInfo.InvariantCulture),
            "Catalog diagnostics: " + recovery.CatalogDiagnosticCount.ToString(CultureInfo.InvariantCulture),
            "Matching sources: " + recovery.MatchingCount.ToString(CultureInfo.InvariantCulture),
            "Changed sources: " + recovery.ChangedCount.ToString(CultureInfo.InvariantCulture),
            "Missing sources: " + recovery.MissingCount.ToString(CultureInfo.InvariantCulture),
            "Candidate package bytes: " + recovery.PackageBytes.ToString(CultureInfo.InvariantCulture),
            "Retained by policy: " + recovery.RetainedCount.ToString(CultureInfo.InvariantCulture),
            "Review only: " + recovery.ReviewCount.ToString(CultureInfo.InvariantCulture),
            "Review bytes: " + recovery.ReviewBytes.ToString(CultureInfo.InvariantCulture),
            "",
            "PRIOR SESSION"
        };
        if (report.PriorSession is { } prior)
        {
            lines.Add("Session identity: " + prior.SessionId.ToString("D"));
            lines.Add("Started UTC: " + prior.StartedUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture));
            lines.Add("Marker: " + OneLine(prior.MarkerPath));
            lines.Add("Marker size: " + prior.MarkerSize.ToString(CultureInfo.InvariantCulture) + " bytes");
            lines.Add("Marker SHA-256: " + prior.MarkerSha256);
            lines.Add("Recorded source: " + OneLine(prior.SourcePath));
            lines.Add("Recorded source size: " + prior.SourceSize.ToString(CultureInfo.InvariantCulture) + " bytes");
            lines.Add("Recorded source SHA-256: " + prior.SourceSha256);
            lines.Add("Recorded source state: " + prior.SourceState);
        }
        else lines.Add("None recorded.");
        lines.AddRange([
            "",
            "LIMITS",
            "Maximum package parts: " + report.Limits.MaximumPackageParts.ToString(CultureInfo.InvariantCulture),
            "Maximum expanded package bytes: " + report.Limits.MaximumExpandedPackageBytes.ToString(CultureInfo.InvariantCulture),
            "Maximum recovery entries: " + report.Limits.MaximumRecoveryEntries.ToString(CultureInfo.InvariantCulture),
            "Maximum recovery metadata bytes: " + report.Limits.MaximumRecoveryMetadataBytes.ToString(CultureInfo.InvariantCulture),
            "Maximum recovery changed bytes: " + report.Limits.MaximumRecoveryChangedBytes.ToString(CultureInfo.InvariantCulture),
            "Maximum prior-session marker bytes: " + report.Limits.MaximumPriorSessionMarkerBytes.ToString(CultureInfo.InvariantCulture),
            "",
            "NOTICES (" + report.Notices.Count.ToString(CultureInfo.InvariantCulture) + ")"
        ]);
        if (report.Notices.Count == 0) lines.Add("None.");
        else foreach (var notice in report.Notices)
            lines.Add("[" + notice.Severity + "] " + OneLine(notice.Code) + ": " + OneLine(notice.Message));
        lines.AddRange([
            "",
            "This report is read-only evidence. It did not repair, delete, restore, open, save, or publish project data."
        ]);
        var text = string.Join('\n', lines) + "\n";
        var bytes = new UTF8Encoding(false, true).GetBytes(text);
        if (bytes.Length > MaximumDiagnosticsBytes)
            throw new InvalidDataException("Rendered diagnostics exceed the 4 MiB text limit.");
        var document = new StoryDiagnosticsTextDocument(text, bytes.LongLength,
            Convert.ToHexString(SHA256.HashData(bytes)), report.EvidenceSha256);
        Documents.Add(document, bytes); return document;
    }

    internal static byte[] GetAttestedBytes(StoryDiagnosticsTextDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!Documents.TryGetValue(document, out var bytes))
            throw new InvalidOperationException("Render the diagnostics document in this process before exporting it.");
        if (bytes.Length is < 1 or > MaximumDiagnosticsBytes || document.Utf8Size != bytes.LongLength
            || document.Text.Length == 0 || document.Text[0] == '\uFEFF' || document.Text.Contains('\r')
            || !document.Text.EndsWith('\n') || document.Text != new UTF8Encoding(false, true).GetString(bytes)
            || document.Utf8Sha256 != Convert.ToHexString(SHA256.HashData(bytes))
            || !Sha256(document.ReportEvidenceSha256))
            throw new InvalidDataException("The rendered diagnostics document changed after attestation.");
        return bytes;
    }

    private static void Validate(StoryDiagnosticsReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(report.Project); ArgumentNullException.ThrowIfNull(report.Recovery);
        ArgumentNullException.ThrowIfNull(report.Limits); ArgumentNullException.ThrowIfNull(report.Notices);
        if (report.GeneratedUtc.Offset != TimeSpan.Zero || report.GeneratedUtc.Year is < 2000 or > 2100)
            throw new InvalidDataException("Diagnostics generation time must be bounded UTC.");
        var project = report.Project;
        if (string.IsNullOrWhiteSpace(project.SourcePath) || !Path.IsPathFullyQualified(project.SourcePath)
            || project.SourceSize < 0 || !Sha256(project.SourceSha256)
            || string.IsNullOrWhiteSpace(project.AppVersion) || project.AppVersion.Length > 100
            || project.EntryCount < 0 || project.EntryCount > 30000 || project.SceneCount < 0
            || project.SlideCount < 0 || project.VariableCount < 0 || project.MediaCount < 0
            || project.PendingChanges < 0)
            throw new InvalidDataException("Project diagnostics evidence is outside the closed contract.");
        var recovery = report.Recovery;
        if (recovery.CandidateCount < 0 || recovery.CandidateCount > 1024 || recovery.CatalogDiagnosticCount < 0
            || recovery.CatalogDiagnosticCount > 1024 || recovery.MatchingCount < 0 || recovery.ChangedCount < 0
            || recovery.MissingCount < 0 || recovery.PackageBytes < 0 || recovery.RetainedCount < 0
            || recovery.ReviewCount < 0 || recovery.ReviewBytes < 0 || recovery.ReviewBytes > recovery.PackageBytes
            || recovery.MatchingCount + recovery.ChangedCount + recovery.MissingCount != recovery.CandidateCount
            || recovery.RetainedCount + recovery.ReviewCount != recovery.CandidateCount)
            throw new InvalidDataException("Recovery diagnostics evidence is outside the closed contract.");
        var limits = report.Limits;
        if (limits != new StoryDiagnosticsLimits(30000, 4L * 1024 * 1024 * 1024, 1024,
                4L * 1024 * 1024, 512L * 1024 * 1024, 1024 * 1024))
            throw new InvalidDataException("Diagnostics limits do not match this renderer contract.");
        if (report.PriorSession is { } prior && (prior.SessionId == Guid.Empty
            || prior.StartedUtc.Offset != TimeSpan.Zero || prior.StartedUtc.Year is < 2000 or > 2100
            || string.IsNullOrWhiteSpace(prior.MarkerPath) || !Path.IsPathFullyQualified(prior.MarkerPath)
            || prior.MarkerSize < 0 || !Sha256(prior.MarkerSha256)
            || string.IsNullOrWhiteSpace(prior.SourcePath) || !Path.IsPathFullyQualified(prior.SourcePath)
            || prior.SourceSize < 0 || !Sha256(prior.SourceSha256)
            || !Enum.IsDefined(prior.SourceState)))
            throw new InvalidDataException("Prior-session diagnostics evidence is outside the closed contract.");
        if (report.Notices.Count > MaximumNotices) throw new InvalidDataException("Too many diagnostics notices.");
        foreach (var notice in report.Notices)
        {
            if (notice == null || string.IsNullOrWhiteSpace(notice.Code) || notice.Code.Length > 100
                || notice.Message == null || notice.Message.Length > 1000 || !Enum.IsDefined(notice.Severity))
                throw new InvalidDataException("A diagnostics notice is outside the closed contract.");
        }
        if (!Sha256(report.EvidenceSha256) || !StringComparer.Ordinal.Equals(report.EvidenceSha256,
                StoryDiagnosticsEvidence.ComputeSha256(report.GeneratedUtc, project, recovery,
                    report.PriorSession, limits, report.Notices)))
            throw new InvalidDataException("Diagnostics evidence hash does not match the detached report.");
    }

    private static bool Sha256(string value) => value is { Length: 64 }
        && value.All(character => character is >= '0' and <= '9' or >= 'A' and <= 'F');
    private static string YesNo(bool value) => value ? "Yes" : "No";
    private static string OneLine(string value) => value.Replace("\r", "\\r", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal)
        .Replace("\t", "\\t", StringComparison.Ordinal);
}
