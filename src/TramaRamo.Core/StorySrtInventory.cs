using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TramaRamo.Core;

public sealed record StorySrtCueInventory(
    int SourceOrder,
    int SequenceSourceValue,
    long StartMilliseconds,
    long EndMilliseconds,
    string PayloadText);

public sealed record StorySrtResourceInventory(
    string PartName,
    long Size,
    string Sha256,
    bool HasUtf8Bom,
    IReadOnlyList<StorySrtCueInventory> Cues);

public sealed partial class StoryProject
{
    private static readonly UTF8Encoding SrtStrictUtf8 = new(false, true);

    /// <summary>
    /// Parses only a deliberately closed SRT cue subset from exact current
    /// resources already admitted by GetCaptionResourceInventory. It does not
    /// bind cues to media, infer language, interpret markup or execute text.
    /// </summary>
    public IReadOnlyList<StorySrtResourceInventory> GetSrtCueInventory()
    {
        lock (_mediaGate)
        {
            var resources = GetCaptionResourceInventory()
                .Where(item => item.FormatExtension == ".srt" && item.Size <= 1024 * 1024)
                .OrderBy(item => item.PartName, StringComparer.Ordinal)
                .ToArray();
            if (resources.Length > 1024) return Array.Empty<StorySrtResourceInventory>();

            var result = new List<StorySrtResourceInventory>(resources.Length);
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
                    var text = SrtStrictUtf8.GetString(content);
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
                    var cursor = 0;
                    while (cursor < lines.Length && lines[cursor].Length == 0) cursor++;
                    var cues = new List<StorySrtCueInventory>();
                    var expectedSequence = 1;
                    long previousStart = -1;
                    var valid = true;
                    while (cursor < lines.Length)
                    {
                        var block = new List<string>();
                        while (cursor < lines.Length && lines[cursor].Length > 0) block.Add(lines[cursor++]);
                        while (cursor < lines.Length && lines[cursor].Length == 0) cursor++;
                        if (block.Count == 0) continue;
                        if (block.Count > 258 || cues.Count >= 4096
                            || !TryParseSrtSequence(block[0], out var sequence)
                            || sequence != expectedSequence
                            || block.Count < 3
                            || !TryParseSrtTiming(block[1], out var start, out var end)
                            || start < previousStart || end <= start || end > 86_400_000)
                        {
                            valid = false;
                            break;
                        }
                        var payload = string.Join('\n', block.Skip(2));
                        if (payload.Length == 0 || payload.Length > 16 * 1024
                            || payload.Contains("-->", StringComparison.Ordinal))
                        {
                            valid = false;
                            break;
                        }
                        cues.Add(new StorySrtCueInventory(cues.Count, sequence, start, end, payload));
                        expectedSequence = checked(expectedSequence + 1);
                        previousStart = start;
                    }
                    if (!valid || cues.Count == 0) continue;
                    totalCues = checked(totalCues + cues.Count);
                    if (totalCues > 8192) return Array.Empty<StorySrtResourceInventory>();
                    result.Add(new StorySrtResourceInventory(resource.PartName, resource.Size, resource.Sha256,
                        hasBom, cues.AsReadOnly()));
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

    private static bool TryParseSrtSequence(string value, out int sequence)
    {
        sequence = 0;
        return value.Length is > 0 and <= 10
            && value.All(character => character is >= '0' and <= '9')
            && (value.Length == 1 || value[0] != '0')
            && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out sequence)
            && sequence > 0;
    }

    private static bool TryParseSrtTiming(string value, out long start, out long end)
    {
        start = 0;
        end = 0;
        if (value.Length is < 29 or > 64) return false;
        const string separator = " --> ";
        var arrow = value.IndexOf(separator, StringComparison.Ordinal);
        if (arrow <= 0 || arrow != value.LastIndexOf(separator, StringComparison.Ordinal)) return false;
        return TryParseSrtTimestamp(value[..arrow], out start)
            && TryParseSrtTimestamp(value[(arrow + separator.Length)..], out end);
    }

    private static bool TryParseSrtTimestamp(string value, out long milliseconds)
    {
        milliseconds = 0;
        var fields = value.Split(':');
        if (fields.Length != 3 || fields[0].Length < 2
            || fields[0].Any(character => character is < '0' or > '9')
            || fields[1].Length != 2 || fields[1].Any(character => character is < '0' or > '9')
            || fields[2].Length != 6 || fields[2][2] != ','
            || fields[2].Where((_, index) => index != 2).Any(character => character is < '0' or > '9')
            || !long.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
            || !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            || !int.TryParse(fields[2][..2], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || !int.TryParse(fields[2][3..], NumberStyles.None, CultureInfo.InvariantCulture, out var fraction)
            || minutes > 59 || seconds > 59)
            return false;
        try
        {
            milliseconds = checked(hours * 3_600_000 + minutes * 60_000L + seconds * 1000L + fraction);
            return milliseconds <= 86_400_000;
        }
        catch (OverflowException)
        {
            return false;
        }
    }
}
