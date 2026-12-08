using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryHtmlPlayerWriteResult(
    string DestinationDirectory,
    string LaunchFile,
    IReadOnlyList<StoryHtmlExportFile> Files);

public static partial class StoryHtmlPlayerPackagingWriter
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static StoryHtmlPlayerWriteResult WriteFresh(StoryHtmlPlayerPlan plan, string destinationDirectory)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);
        if (!StoryHtmlPlayerPackaging.TryGetAttestation(plan, out var verification, out var runtime))
            throw new InvalidOperationException("Create a current exact accessible-player plan first.");
        var current = StoryHtmlExportVerifier.Verify(plan.SourceDirectory);
        if (!EqualVerification(verification, current) || plan.SourceFiles.Count != current.Files.Count
            || !plan.SourceFiles.SequenceEqual(current.Files.OrderBy(file => file.RelativePath, StringComparer.Ordinal)))
            throw new InvalidOperationException("The verified static source changed; create a new accessible-player plan.");
        var requested = Path.GetFullPath(destinationDirectory);
        var full = requested.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parent = Path.GetDirectoryName(full); var leaf = Path.GetFileName(full);
        if (full == Path.GetPathRoot(full) || string.IsNullOrWhiteSpace(parent) || string.IsNullOrWhiteSpace(leaf)
            || !Directory.Exists(parent) || Directory.Exists(full) || File.Exists(full))
            throw new IOException("Choose a new accessible-player folder inside an existing local directory.");
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var sourcePrefix = plan.SourceDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var destinationPrefix = full + Path.DirectorySeparatorChar;
        if (full.Equals(plan.SourceDirectory, comparison) || full.StartsWith(sourcePrefix, comparison)
            || plan.SourceDirectory.StartsWith(destinationPrefix, comparison))
            throw new IOException("The accessible-player destination must be separate from the verified static source.");
        var staging = Path.Combine(parent, "." + leaf + ".storycanvas-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(staging);
            foreach (var file in plan.SourceFiles)
            {
                if (file.RelativePath is "index.html" or "styles.css" or "integrity.json") continue;
                var input = ResolveMember(plan.SourceDirectory, file.RelativePath);
                var output = ResolveMember(staging, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                WriteExact(output, ReadVerified(input, file));
            }
            var sourceIndex = plan.SourceFiles.Single(file => file.RelativePath == "index.html");
            var sourceStyles = plan.SourceFiles.Single(file => file.RelativePath == "styles.css");
            var html = Decode(ReadVerified(ResolveMember(plan.SourceDirectory, "index.html"), sourceIndex), "index.html");
            var css = Decode(ReadVerified(ResolveMember(plan.SourceDirectory, "styles.css"), sourceStyles), "styles.css");
            // Security review T-L3: only attribute values block, not the same words in encoded slide text.
            if (html.Contains("=\"" + plan.PreviousControlId + "\"", StringComparison.Ordinal)
                || html.Contains("=\"" + plan.NextControlId + "\"", StringComparison.Ordinal)
                || html.Contains("=\"" + plan.PositionRegionId + "\"", StringComparison.Ordinal)
                || html.Contains("=\"" + plan.RuntimePath + "\"", StringComparison.Ordinal))
                throw new InvalidDataException("The static launch document collides with accessible-player identities.");
            var controls = "<div class=\"storycanvas-player-controls\" role=\"group\" aria-label=\"Course slide controls\">"
                + "<button type=\"button\" id=\"" + plan.PreviousControlId + "\">" + WebUtility.HtmlEncode(plan.PreviousControlLabel) + "</button>"
                + "<p id=\"" + plan.PositionRegionId + "\" role=\"status\" aria-live=\"polite\">All course sections are visible until interactive navigation starts.</p>"
                + "<button type=\"button\" id=\"" + plan.NextControlId + "\">" + WebUtility.HtmlEncode(plan.NextControlLabel) + "</button></div>\n";
            html = ReplaceOnce(html, "<main id=\"course\">\n", "<main id=\"course\">\n" + controls);
            html = ReplaceOnce(html, "</body>\n</html>\n", "<script src=\"" + plan.RuntimePath + "\"></script>\n</body>\n</html>\n");
            css += ".storycanvas-player-controls{display:flex;align-items:center;justify-content:center;gap:1rem;flex-wrap:wrap;margin-block:1rem}"
                + ".storycanvas-player-controls button{font:inherit;min-height:2.75rem;padding:.55rem 1rem;border:2px solid #0645ad;border-radius:.25rem;background:#fff;color:#111;cursor:pointer}"
                + ".storycanvas-player-controls button:focus-visible{outline:3px solid #f59e0b;outline-offset:3px}"
                + ".storycanvas-player-controls button:disabled{opacity:.55;cursor:not-allowed}"
                + ".storycanvas-player-controls p{margin:0;min-width:14rem;text-align:center}\n";
            WriteExact(Path.Combine(staging, "index.html"), StrictUtf8.GetBytes(html));
            WriteExact(Path.Combine(staging, "styles.css"), StrictUtf8.GetBytes(css));
            var runtimeBytes = runtime.GetUtf8Bytes();
            if (runtimeBytes.LongLength != plan.RuntimeSize || Convert.ToHexString(SHA256.HashData(runtimeBytes)) != plan.RuntimeSha256)
                throw new InvalidDataException("The planned accessible-player runtime bytes changed.");
            WriteExact(Path.Combine(staging, plan.RuntimePath), runtimeBytes);
            var policy = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "storycanvas-player-policy-v1",
                title = plan.Title,
                slideCount = plan.SlideCount,
                sourceClassification = plan.SourceClassification,
                targetClassification = plan.TargetClassification,
                runtime = new { path = plan.RuntimePath, size = plan.RuntimeSize, sha256 = plan.RuntimeSha256 },
                controls = new
                {
                    previous = new { id = plan.PreviousControlId, label = plan.PreviousControlLabel },
                    next = new { id = plan.NextControlId, label = plan.NextControlLabel },
                    position = new { id = plan.PositionRegionId, role = "status", live = "polite" }
                },
                behavior = new { maximumSlides = plan.MaximumSlides, progressiveFallbackAllVisible = plan.ProgressiveFallbackAllVisible, focusDestinationHeading = plan.FocusDestinationHeading, usesNetwork = plan.UsesNetwork },
                sourceFiles = plan.SourceFiles.Select(file => new { path = file.RelativePath, size = file.Size, sha256 = file.Sha256 }).ToArray()
            });
            WriteExact(Path.Combine(staging, "player-policy.json"), policy);
            var integrityFiles = Enumerate(staging, "integrity.json");
            var integrity = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "storycanvas-integrity-v1",
                files = integrityFiles.Select(file => new { path = file.RelativePath, size = file.Size, sha256 = file.Sha256 }).ToArray()
            });
            WriteExact(Path.Combine(staging, "integrity.json"), integrity);
            current = StoryHtmlExportVerifier.Verify(plan.SourceDirectory);
            if (!EqualVerification(verification, current))
                throw new InvalidOperationException("The verified static source changed while creating accessible-player output.");
            var completed = Enumerate(staging).AsReadOnly();
            Directory.Move(staging, full);
            return new StoryHtmlPlayerWriteResult(full, "index.html", completed);
        }
        catch
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            throw;
        }
    }

    private static bool EqualVerification(StoryHtmlExportVerification left, StoryHtmlExportVerification right) =>
        left.Directory == right.Directory && left.Title == right.Title && left.CanvasWidth == right.CanvasWidth
        && left.CanvasHeight == right.CanvasHeight && left.SlideCount == right.SlideCount
        && left.ObjectCount == right.ObjectCount && left.Files.SequenceEqual(right.Files);

    private static string ResolveMember(string root, string relative)
    {
        if (relative.StartsWith('/') || relative.Contains('\\') || relative.Split('/').Any(segment => segment is "" or "." or ".."))
            throw new InvalidDataException("An accessible-player member path is unsafe.");
        var result = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!result.StartsWith(prefix, comparison)) throw new InvalidDataException("An accessible-player member escapes its root.");
        return result;
    }

    private static byte[] ReadVerified(string path, StoryHtmlVerifiedFile evidence)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.LongLength != evidence.Size || Convert.ToHexString(SHA256.HashData(bytes)) != evidence.Sha256)
            throw new IOException("A verified static source file changed while being copied.");
        return bytes;
    }

    private static string Decode(byte[] bytes, string name)
    {
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) throw new InvalidDataException(name + " must be UTF-8 without a byte-order mark.");
        try { return StrictUtf8.GetString(bytes); }
        catch (DecoderFallbackException exception) { throw new InvalidDataException(name + " is not strict UTF-8.", exception); }
    }

    private static string ReplaceOnce(string value, string oldValue, string newValue)
    {
        var first = value.IndexOf(oldValue, StringComparison.Ordinal);
        if (first < 0 || value.IndexOf(oldValue, first + oldValue.Length, StringComparison.Ordinal) >= 0)
            throw new InvalidDataException("The static launch document is outside the exact player injection contract.");
        return value[..first] + newValue + value[(first + oldValue.Length)..];
    }

    private static void WriteExact(string path, byte[] bytes)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes); stream.Flush(true);
        if (stream.Length != bytes.LongLength) throw new IOException("An accessible-player output file was not written completely.");
    }

    private static List<StoryHtmlExportFile> Enumerate(string root, string? exclude = null) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => (Path: path, Relative: Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/')))
            .Where(item => item.Relative != exclude).OrderBy(item => item.Relative, StringComparer.Ordinal)
            .Select(item =>
            {
                var bytes = File.ReadAllBytes(item.Path);
                return new StoryHtmlExportFile(item.Relative, bytes.LongLength, Convert.ToHexString(SHA256.HashData(bytes)));
            }).ToList();
}
