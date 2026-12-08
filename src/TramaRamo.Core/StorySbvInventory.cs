using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TramaRamo.Core;

public sealed record StorySbvCueInventory(
    int SourceOrder,
    long StartMilliseconds,
    long EndMilliseconds,
    string PayloadText);

public sealed record StorySbvResourceInventory(
    string PartName,
    long Size,
    string Sha256,
    bool HasUtf8Bom,
    IReadOnlyList<StorySbvCueInventory> Cues);

public sealed partial class StoryProject
{
    private static readonly UTF8Encoding SbvStrictUtf8 = new(false, true);

    /// <summary>
    /// Parses only a deliberately closed SBV cue subset from exact current
    /// resources already admitted by GetCaptionResourceInventory. It does not
    /// bind cues to media, infer language, interpret markup or execute text.
    /// </summary>
    public IReadOnlyList<StorySbvResourceInventory> GetSbvCueInventory()
    {
        lock (_mediaGate)
        {
            var resources = GetCaptionResourceInventory()
                .Where(item => item.FormatExtension == ".sbv" && item.Size <= 1024 * 1024)
                .OrderBy(item => item.PartName, StringComparer.Ordinal)
                .ToArray();
            if (resources.Length > 1024) return Array.Empty<StorySbvResourceInventory>();

            var result = new List<StorySbvResourceInventory>(resources.Length);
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
                    var text = SbvStrictUtf8.GetString(content);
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
                    var cues = new List<StorySbvCueInventory>();
                    long previousStart = -1;
                    var valid = true;
                    while (cursor < lines.Length)
                    {
                        var block = new List<string>();
                        while (cursor < lines.Length && lines[cursor].Length > 0) block.Add(lines[cursor++]);
                        while (cursor < lines.Length && lines[cursor].Length == 0) cursor++;
                        if (block.Count == 0) continue;
                        if (block.Count > 257 || cues.Count >= 4096 || block.Count < 2
                            || !TryParseSbvTiming(block[0], out var start, out var end)
                            || start < previousStart || end <= start || end > 86_400_000)
                        {
                            valid = false;
                            break;
                        }
                        var payload = string.Join('\n', block.Skip(1));
                        if (payload.Length == 0 || payload.Length > 16 * 1024)
                        {
                            valid = false;
                            break;
                        }
                        cues.Add(new StorySbvCueInventory(cues.Count, start, end, payload));
                        previousStart = start;
                    }
                    if (!valid || cues.Count == 0) continue;
                    totalCues = checked(totalCues + cues.Count);
                    if (totalCues > 8192) return Array.Empty<StorySbvResourceInventory>();
                    result.Add(new StorySbvResourceInventory(resource.PartName, resource.Size, resource.Sha256,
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

    private static bool TryParseSbvTiming(string value, out long start, out long end)
    {
        start = 0;
        end = 0;
        if (value.Length is < 19 or > 47) return false;
        var separator = value.IndexOf(',');
        if (separator <= 0 || separator != value.LastIndexOf(',')) return false;
        return TryParseSbvTimestamp(value[..separator], out start)
            && TryParseSbvTimestamp(value[(separator + 1)..], out end);
    }

    private static bool TryParseSbvTimestamp(string value, out long milliseconds)
    {
        milliseconds = 0;
        var fields = value.Split(':');
        if (fields.Length != 3 || fields[0].Length is < 1 or > 10
            || fields[0].Any(character => character is < '0' or > '9')
            || fields[0].Length > 1 && fields[0][0] == '0'
            || fields[1].Length != 2 || fields[1].Any(character => character is < '0' or > '9'))
            return false;
        var seconds = fields[2].Split('.');
        if (seconds.Length != 2 || seconds[0].Length != 2
            || seconds[0].Any(character => character is < '0' or > '9')
            || seconds[1].Length is < 1 or > 3
            || seconds[1].Any(character => character is < '0' or > '9')
            || !long.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
            || !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            || !int.TryParse(seconds[0], NumberStyles.None, CultureInfo.InvariantCulture, out var second)
            || !int.TryParse(seconds[1], NumberStyles.None, CultureInfo.InvariantCulture, out var fraction)
            || minutes > 59 || second > 59)
            return false;
        if (seconds[1].Length == 1) fraction *= 100;
        else if (seconds[1].Length == 2) fraction *= 10;
        try
        {
            milliseconds = checked(hours * 3_600_000 + minutes * 60_000L + second * 1000L + fraction);
            return milliseconds <= 86_400_000;
        }
        catch (OverflowException)
        {
            return false;
        }
    }
}
