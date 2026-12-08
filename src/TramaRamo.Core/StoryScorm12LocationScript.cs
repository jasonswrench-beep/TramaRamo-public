using System.Security.Cryptography;
using System.Text;

namespace TramaRamo.Core;

public sealed record StoryScorm12LocationScript(string JavaScript, long Utf8Size, string Sha256)
{
    public byte[] GetUtf8Bytes() => new UTF8Encoding(false, true).GetBytes(JavaScript);
}

public static partial class StoryScorm12Packaging
{
    private const string LocationResourceName = "TramaRamo.Core.Resources.storycanvas-scorm12-location.js";
    private static readonly Lazy<StoryScorm12LocationScript> EmbeddedLocation = new(LoadLocationScript);

    /// <summary>
    /// Returns a detached exact source-backed static-slide location serializer.
    /// It is not yet included in the packaged runtime and executes nothing.
    /// </summary>
    public static StoryScorm12LocationScript GetLocationScript() => EmbeddedLocation.Value;

    private static StoryScorm12LocationScript LoadLocationScript()
    {
        using var stream = typeof(StoryScorm12Packaging).Assembly.GetManifestResourceStream(LocationResourceName)
            ?? throw new InvalidDataException("The embedded SCORM static-location model is missing.");
        if (stream.Length is < 1024 or > 16384)
            throw new InvalidDataException("The embedded SCORM static-location model exceeds its closed size boundary.");
        using var copy = new MemoryStream((int)stream.Length);
        stream.CopyTo(copy);
        var bytes = copy.ToArray();
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The embedded SCORM static-location model must be no-BOM UTF-8.");
        var text = new UTF8Encoding(false, true).GetString(bytes);
        string[] required = ["section.slide-section", "storycanvas-resume-v1", "#slide-", "capture", "restore"];
        if (required.Any(token => !text.Contains(token, StringComparison.Ordinal))
            || text.Contains("fetch(", StringComparison.Ordinal) || text.Contains("XMLHttpRequest", StringComparison.Ordinal)
            || text.Contains("sendBeacon", StringComparison.Ordinal) || text.Contains("addEventListener", StringComparison.Ordinal))
            throw new InvalidDataException("The embedded SCORM static-location model left its pure local boundary.");
        return new StoryScorm12LocationScript(text, bytes.LongLength,
            Convert.ToHexString(SHA256.HashData(bytes)));
    }
}
