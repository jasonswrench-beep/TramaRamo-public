namespace TramaRamo.Core;

public sealed record StoryCaptionCueTrackCue(
    int SourceOrder,
    long StartMilliseconds,
    long EndMilliseconds,
    string PayloadText,
    string IdentifierSourceValue,
    int? SequenceSourceValue,
    string SettingsSourceValue);

public sealed record StoryCaptionCueTrackInventory(
    string PartName,
    string FormatExtension,
    long Size,
    string Sha256,
    bool HasUtf8Bom,
    string HeaderSourceValue,
    IReadOnlyList<StoryCaptionCueTrackCue> Cues)
{
    public override string ToString() => PartName;

    public string FormatTranscript() => string.Join("\r\n\r\n", Cues.Select(cue =>
        FormatTime(cue.StartMilliseconds) + " → " + FormatTime(cue.EndMilliseconds) + "\r\n"
        + cue.PayloadText.ReplaceLineEndings("\r\n")));

    private static string FormatTime(long milliseconds) =>
        FormattableString.Invariant($"{milliseconds / 3600000:00}:{milliseconds / 60000 % 60:00}:{milliseconds / 1000 % 60:00}.{milliseconds % 1000:000}");
}

public sealed partial class StoryProject
{
    /// <summary>
    /// Projects the already closed WebVTT, SRT and SBV inventories into one
    /// format-neutral read-only cue track. It does not parse SUB, bind a track
    /// to media, infer language, interpret markup or execute caption text.
    /// </summary>
    public IReadOnlyList<StoryCaptionCueTrackInventory> GetCaptionCueTrackInventory()
    {
        lock (_mediaGate)
        {
            var tracks = new List<StoryCaptionCueTrackInventory>();
            foreach (var resource in GetWebVttCueInventory())
                tracks.Add(new StoryCaptionCueTrackInventory(resource.PartName, ".vtt", resource.Size,
                    resource.Sha256, resource.HasUtf8Bom, resource.HeaderSourceValue,
                    resource.Cues.Select(cue => new StoryCaptionCueTrackCue(cue.SourceOrder,
                        cue.StartMilliseconds, cue.EndMilliseconds, cue.PayloadText,
                        cue.IdentifierSourceValue, null, cue.SettingsSourceValue)).ToList().AsReadOnly()));

            foreach (var resource in GetSrtCueInventory())
                tracks.Add(new StoryCaptionCueTrackInventory(resource.PartName, ".srt", resource.Size,
                    resource.Sha256, resource.HasUtf8Bom, "",
                    resource.Cues.Select(cue => new StoryCaptionCueTrackCue(cue.SourceOrder,
                        cue.StartMilliseconds, cue.EndMilliseconds, cue.PayloadText, "",
                        cue.SequenceSourceValue, "")).ToList().AsReadOnly()));

            foreach (var resource in GetSbvCueInventory())
                tracks.Add(new StoryCaptionCueTrackInventory(resource.PartName, ".sbv", resource.Size,
                    resource.Sha256, resource.HasUtf8Bom, "",
                    resource.Cues.Select(cue => new StoryCaptionCueTrackCue(cue.SourceOrder,
                        cue.StartMilliseconds, cue.EndMilliseconds, cue.PayloadText, "", null, ""))
                        .ToList().AsReadOnly()));

            if (tracks.Count > 1024
                || tracks.Select(track => track.PartName).Distinct(StringComparer.Ordinal).Count() != tracks.Count)
                return Array.Empty<StoryCaptionCueTrackInventory>();
            var totalCues = 0;
            foreach (var track in tracks)
            {
                totalCues = checked(totalCues + track.Cues.Count);
                if (totalCues > 8192) return Array.Empty<StoryCaptionCueTrackInventory>();
            }
            return tracks.OrderBy(track => track.PartName, StringComparer.Ordinal).ToList().AsReadOnly();
        }
    }
}
