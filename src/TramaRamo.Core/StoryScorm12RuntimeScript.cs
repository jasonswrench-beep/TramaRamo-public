using System.Security.Cryptography;
using System.Text;

namespace TramaRamo.Core;

public sealed record StoryScorm12RuntimeScript(string JavaScript, long Utf8Size, string Sha256)
{
    public byte[] GetUtf8Bytes() => new UTF8Encoding(false, true).GetBytes(JavaScript);
}

public static partial class StoryScorm12Packaging
{
    private const string RuntimeResourceName = "TramaRamo.Core.Resources.storycanvas-scorm12-runtime.js";
    private static readonly UTF8Encoding RuntimeUtf8 = new(false, true);
    private static readonly Lazy<StoryScorm12RuntimeScript> EmbeddedRuntime = new(LoadRuntimeScript);

    /// <summary>
    /// Returns the exact inert embedded SCORM 1.2 browser adapter. Loading the
    /// document performs no LMS call and does not change package classification.
    /// </summary>
    public static StoryScorm12RuntimeScript GetRuntimeScript() => EmbeddedRuntime.Value;

    internal static bool IsAttestedRuntimeScript(StoryScorm12RuntimeScript script) =>
        ReferenceEquals(script, EmbeddedRuntime.Value);

    private static StoryScorm12RuntimeScript LoadRuntimeScript()
    {
        using var stream = typeof(StoryScorm12Packaging).Assembly.GetManifestResourceStream(RuntimeResourceName)
            ?? throw new InvalidDataException("The embedded SCORM 1.2 runtime adapter is missing.");
        if (stream.Length is < 4096 or > 65536)
            throw new InvalidDataException("The embedded SCORM 1.2 runtime adapter exceeds its closed size boundary.");
        using var copy = new MemoryStream((int)stream.Length);
        stream.CopyTo(copy);
        var bytes = copy.ToArray();
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The embedded SCORM 1.2 runtime adapter must be no-BOM UTF-8.");
        var text = RuntimeUtf8.GetString(bytes);
        string[] required =
        [
            "LMSInitialize", "LMSFinish", "LMSGetValue", "LMSSetValue", "LMSCommit",
            "LMSGetLastError", "LMSGetErrorString", "LMSGetDiagnostic",
            "cmi.core.lesson_status", "cmi.core.score.raw", "cmi.core.score.min",
            "cmi.core.score.max", "cmi.suspend_data", "MAX_PARENT_DEPTH = 32",
            "cmi.core.exit", "writeResumeState", "clearResumeExit",
            "MAX_SUSPEND_DATA_BYTES = 4096"
        ];
        if (required.Any(token => !text.Contains(token, StringComparison.Ordinal))
            || text.Contains("fetch(", StringComparison.Ordinal)
            || text.Contains("XMLHttpRequest", StringComparison.Ordinal)
            || text.Contains("sendBeacon", StringComparison.Ordinal)
            || text.Contains("addEventListener", StringComparison.Ordinal))
            throw new InvalidDataException("The embedded SCORM 1.2 runtime adapter left its closed local API boundary.");
        return new StoryScorm12RuntimeScript(text, bytes.LongLength, Convert.ToHexString(SHA256.HashData(bytes)));
    }
}
