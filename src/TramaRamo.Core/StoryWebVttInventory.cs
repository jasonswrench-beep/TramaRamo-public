using System.Security.Cryptography;
using System.Text;

namespace TramaRamo.Core;

public sealed record StoryWebVttCueInventory(
    int SourceOrder,
    string IdentifierSourceValue,
    long StartMilliseconds,
    long EndMilliseconds,
    string SettingsSourceValue,
    string PayloadText);

public sealed record StoryWebVttResourceInventory(
    string PartName,
    long Size,
    string Sha256,
    bool HasUtf8Bom,
    string HeaderSourceValue,
    IReadOnlyList<StoryWebVttCueInventory> Cues)
{
    /// <summary>Exact header lines between the WEBVTT line and the first blank line (for example Storyline's
    /// <c>Kind: captions</c> and <c>Source: …</c> lines). They are retained as source text and never interpreted.</summary>
    public IReadOnlyList<string> HeaderLineSourceValues { get; init; } = Array.Empty<string>();
}

public sealed partial class StoryProject
{
    private static readonly UTF8Encoding WebVttStrictUtf8 = new(false, true);

    /// <summary>
    /// Parses only a deliberately closed WebVTT cue subset from exact current
    /// resources already admitted by GetCaptionResourceInventory. It does not
    /// bind cues to media, infer language, interpret cue markup or execute text.
    /// </summary>
    public IReadOnlyList<StoryWebVttResourceInventory> GetWebVttCueInventory()
    {
        lock (_mediaGate)
        {
            var resources = GetCaptionResourceInventory()
                .Where(item => item.FormatExtension == ".vtt" && item.Size <= 1024 * 1024)
                .OrderBy(item => item.PartName, StringComparer.Ordinal)
                .ToArray();
            if (resources.Length > 1024) return Array.Empty<StoryWebVttResourceInventory>();
            var result = new List<StoryWebVttResourceInventory>(resources.Length);
            var totalCues = 0;
            foreach (var resource in resources)
            {
                try
                {
                    var bytes = ReadBytes(resource.PartName, 1024 * 1024);
                    if (bytes.LongLength != resource.Size
                        || !Convert.ToHexString(SHA256.HashData(bytes)).Equals(resource.Sha256, StringComparison.Ordinal))
                        continue;
                    var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
                    var content = hasBom ? bytes.AsSpan(3) : bytes.AsSpan();
                    var text = WebVttStrictUtf8.GetString(content);
                    if (text.Length == 0 || text.Any(character => char.IsControl(character)
                            && character is not ('\r' or '\n' or '\t')))
                        continue;
                    if (text.Contains('\r'))
                    {
                        var validTerminators = true;
                        for (var index = 0; index < text.Length; index++)
                            if (text[index] == '\r' && (index + 1 >= text.Length || text[index + 1] != '\n'))
                            {
                                validTerminators = false;
                                break;
                            }
                        if (!validTerminators) continue;
                        text = text.Replace("\r\n", "\n", StringComparison.Ordinal);
                    }
                    var lines = text.Split('\n');
                    if (lines.Length == 0 || !lines[0].StartsWith("WEBVTT", StringComparison.Ordinal)
                        || lines[0].Length > 1024
                        || lines[0].Length > 6 && lines[0][6] is not (' ' or '\t')
                        || lines[0].Contains("-->", StringComparison.Ordinal))
                        continue;
                    var header = lines[0][6..];
                    var cursor = 1;
                    var headerLines = new List<string>();
                    while (cursor < lines.Length && lines[cursor].Length != 0 && headerLines.Count <= 64)
                        headerLines.Add(lines[cursor++]);
                    if (cursor >= lines.Length || headerLines.Count > 64
                        || headerLines.Any(line => line.Length > 1024 || line.Contains("-->", StringComparison.Ordinal)))
                        continue;
                    while (cursor < lines.Length && lines[cursor].Length == 0) cursor++;

                    var cues = new List<StoryWebVttCueInventory>();
                    var identifiers = new HashSet<string>(StringComparer.Ordinal);
                    long previousStart = -1;
                    var valid = true;
                    while (cursor < lines.Length)
                    {
                        var block = new List<string>();
                        while (cursor < lines.Length && lines[cursor].Length > 0) block.Add(lines[cursor++]);
                        while (cursor < lines.Length && lines[cursor].Length == 0) cursor++;
                        if (block.Count == 0) continue;
                        if (block.Count > 258 || cues.Count >= 4096)
                        {
                            valid = false;
                            break;
                        }
                        var timingIndex = block[0].Contains("-->", StringComparison.Ordinal) ? 0 : 1;
                        if (timingIndex >= block.Count || timingIndex == 1 && block[0].Length > 1024)
                        {
                            valid = false;
                            break;
                        }
                        var identifier = timingIndex == 0 ? "" : block[0];
                        if (identifier.Contains("-->", StringComparison.Ordinal)
                            || identifier.Length > 0 && !identifiers.Add(identifier)
                            || !TryParseWebVttTiming(block[timingIndex], out var start, out var end, out var settings)
                            || start < previousStart || end <= start || end > 86_400_000)
                        {
                            valid = false;
                            break;
                        }
                        var payloadLines = block.Skip(timingIndex + 1).ToArray();
                        var payload = string.Join('\n', payloadLines);
                        if (payloadLines.Length == 0 || payload.Length == 0 || payload.Length > 16 * 1024
                            || payload.Contains("-->", StringComparison.Ordinal))
                        {
                            valid = false;
                            break;
                        }
                        cues.Add(new StoryWebVttCueInventory(cues.Count, identifier, start, end, settings, payload));
                        previousStart = start;
                    }
                    if (!valid || cues.Count == 0) continue;
                    totalCues = checked(totalCues + cues.Count);
                    if (totalCues > 8192) return Array.Empty<StoryWebVttResourceInventory>();
                    result.Add(new StoryWebVttResourceInventory(resource.PartName, resource.Size, resource.Sha256,
                        hasBom, header, cues.AsReadOnly()) { HeaderLineSourceValues = headerLines.AsReadOnly() });
                }
                catch (Exception error) when (error is DecoderFallbackException or InvalidDataException
                           or IOException or NotSupportedException or OverflowException)
                {
                    // An invalid or out-of-contract resource contributes no cues.
                }
            }
            return result.AsReadOnly();
        }
    }

    private static bool TryParseWebVttTiming(string value, out long start, out long end, out string settings)
    {
        start = 0; end = 0; settings = "";
        if (value.Length == 0 || value.Length > 2048) return false;
        var arrow = value.IndexOf("-->", StringComparison.Ordinal);
        if (arrow <= 0 || arrow != value.LastIndexOf("-->", StringComparison.Ordinal)) return false;
        var left = value[..arrow]; var right = value[(arrow + 3)..];
        if (left.Length == 0 || right.Length == 0 || left[^1] is not (' ' or '\t') || right[0] is not (' ' or '\t')) return false;
        var startToken = left.Trim(' ', '\t');
        var rightStart = 0;
        while (rightStart < right.Length && right[rightStart] is ' ' or '\t') rightStart++;
        var endStop = rightStart;
        while (endStop < right.Length && right[endStop] is not (' ' or '\t')) endStop++;
        if (rightStart == endStop) return false;
        var endToken = right[rightStart..endStop];
        settings = right[endStop..];
        if (settings.Length > 1024 || settings.Contains("-->", StringComparison.Ordinal)) return false;
        return TryParseWebVttTimestamp(startToken, out start) && TryParseWebVttTimestamp(endToken, out end);
    }

    private static bool TryParseWebVttTimestamp(string value, out long milliseconds)
    {
        milliseconds = 0;
        var fields = value.Split(':');
        if (fields.Length is not (2 or 3)) return false;
        long hours = 0; string minutes; string seconds;
        if (fields.Length == 3)
        {
            if (fields[0].Length < 2 || fields[0].Any(character => character is < '0' or > '9')
                || !long.TryParse(fields[0], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out hours)) return false;
            minutes = fields[1]; seconds = fields[2];
        }
        else
        {
            minutes = fields[0]; seconds = fields[1];
        }
        if (minutes.Length != 2 || minutes.Any(character => character is < '0' or > '9')
            || seconds.Length != 6 || seconds[2] != '.'
            || seconds.Where((_, index) => index != 2).Any(character => character is < '0' or > '9')
            || !int.TryParse(minutes, out var minute) || minute > 59
            || !int.TryParse(seconds[..2], out var second) || second > 59
            || !int.TryParse(seconds[3..], out var fraction)) return false;
        try
        {
            milliseconds = checked(hours * 3_600_000 + minute * 60_000L + second * 1000L + fraction);
            return milliseconds <= 86_400_000;
        }
        catch (OverflowException)
        {
            return false;
        }
    }
}
