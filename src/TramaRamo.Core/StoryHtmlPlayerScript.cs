using System.Security.Cryptography;
using System.Text;

namespace TramaRamo.Core;

public sealed record StoryHtmlPlayerScript(string JavaScript, long Utf8Size, string Sha256)
{
    public byte[] GetUtf8Bytes() => new UTF8Encoding(false, true).GetBytes(JavaScript);
}

public static class StoryHtmlPlayerRuntime
{
    private const string ResourceName = "TramaRamo.Core.Resources.storycanvas-html-player.js";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Lazy<StoryHtmlPlayerScript> Embedded = new(Load);

    public static StoryHtmlPlayerScript GetScript() => Embedded.Value;
    internal static bool IsAttested(StoryHtmlPlayerScript script) => ReferenceEquals(script, Embedded.Value);

    private static StoryHtmlPlayerScript Load()
    {
        using var stream = typeof(StoryHtmlPlayerRuntime).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException("The embedded accessible HTML player runtime is missing.");
        if (stream.Length is < 2048 or > 32768)
            throw new InvalidDataException("The embedded accessible HTML player runtime exceeds its closed size boundary.");
        using var copy = new MemoryStream((int)stream.Length); stream.CopyTo(copy); var bytes = copy.ToArray();
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The embedded accessible HTML player runtime must be no-BOM UTF-8.");
        var text = StrictUtf8.GetString(bytes);
        string[] required =
        [
            "MAX_SLIDES = 256", "storycanvas-player-previous", "storycanvas-player-next",
            "storycanvas-player-position", "StoryCanvasAccessiblePlayer", "aria-current",
            "Interactive slide navigation is unavailable; all course sections remain visible.",
            "DOMContentLoaded", "Object.freeze"
        ];
        string[] forbidden =
        [
            "fetch(", "XMLHttpRequest", "sendBeacon", "WebSocket", "localStorage", "sessionStorage",
            "document.cookie", "eval(", "new Function", "innerHTML", "outerHTML"
        ];
        if (required.Any(token => !text.Contains(token, StringComparison.Ordinal))
            || forbidden.Any(token => text.Contains(token, StringComparison.Ordinal)))
            throw new InvalidDataException("The embedded accessible HTML player runtime left its closed local navigation boundary.");
        return new StoryHtmlPlayerScript(text, bytes.LongLength, Convert.ToHexString(SHA256.HashData(bytes)));
    }
}
