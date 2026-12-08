namespace TramaRamo.Core;

public enum StoryPreviewMediaKind { Audio, Video }
public enum StoryPreviewMediaPhase { Before, Active, Ended }

public sealed record StoryPreviewMediaInterval(
    string SlidePartName,
    string SlideId,
    string SlideName,
    string LayerId,
    string LayerName,
    string ObjectId,
    string ObjectName,
    int SourceOrder,
    StoryPreviewMediaKind Kind,
    double StartMilliseconds,
    double DurationMilliseconds,
    string MediaPartName,
    string Sha256);

public sealed record StoryPreviewMediaTimelineState(
    string SlidePartName,
    string LayerId,
    string ObjectId,
    string ObjectName,
    StoryPreviewMediaKind Kind,
    StoryPreviewMediaPhase Phase,
    double PositionMilliseconds,
    double DurationMilliseconds,
    string MediaPartName,
    string Sha256);

public sealed partial class StoryProject
{
    /// <summary>
    /// Projects only already-closed direct audio/video ownership evidence into
    /// detached media intervals. No bytes are decoded and raw playback option
    /// tokens are deliberately not interpreted.
    /// </summary>
    public IReadOnlyList<StoryPreviewMediaInterval> GetPreviewMediaTimelinePlan()
    {
        var result = new List<StoryPreviewMediaInterval>();
        foreach (var item in GetAudioInventory())
            result.Add(new(item.SlidePartName, item.SlideId, item.SlideName, item.LayerId, item.LayerName,
                item.ObjectId, item.ObjectName, item.SourceOrder, StoryPreviewMediaKind.Audio,
                item.StartMilliseconds, item.DurationMilliseconds, item.MediaPartName, item.Sha256));
        foreach (var item in GetVideoInventory())
            result.Add(new(item.SlidePartName, item.SlideId, item.SlideName, item.LayerId, item.LayerName,
                item.ObjectId, item.ObjectName, item.SourceOrder, StoryPreviewMediaKind.Video,
                item.StartMilliseconds, item.DurationMilliseconds, item.MediaPartName, item.Sha256));
        if (result.Count > 4096 || result.GroupBy(item => (item.SlidePartName, item.LayerId, item.ObjectId), new MediaTimelineOwnerComparer()).Any(group => group.Count() != 1))
            return [];
        var slideOrder = Slides.Select((slide, order) => (slide.PartName, order)).ToDictionary(item => item.PartName, item => item.order, StringComparer.Ordinal);
        if (result.Any(item => !slideOrder.ContainsKey(item.SlidePartName))) return [];
        return result.OrderBy(item => slideOrder[item.SlidePartName])
            .ThenBy(item => item.LayerId.Length == 0 ? 0 : 1)
            .ThenBy(item => item.LayerId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.SourceOrder)
            .ThenBy(item => item.ObjectId, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private sealed class MediaTimelineOwnerComparer : IEqualityComparer<(string SlidePartName, string LayerId, string ObjectId)>
    {
        public bool Equals((string SlidePartName, string LayerId, string ObjectId) left, (string SlidePartName, string LayerId, string ObjectId) right) =>
            left.SlidePartName.Equals(right.SlidePartName, StringComparison.Ordinal)
            && left.LayerId.Equals(right.LayerId, StringComparison.OrdinalIgnoreCase)
            && left.ObjectId.Equals(right.ObjectId, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode((string SlidePartName, string LayerId, string ObjectId) value) => HashCode.Combine(
            StringComparer.Ordinal.GetHashCode(value.SlidePartName), StringComparer.OrdinalIgnoreCase.GetHashCode(value.LayerId),
            StringComparer.OrdinalIgnoreCase.GetHashCode(value.ObjectId));
    }
}

public sealed partial class StoryPreviewSession
{
    // Round 94: base-slide sounds a click played on this visit, by object id, with the preview time they started. Cleared on
    // every visit; such a sound's interval runs from that time instead of its timeline start.
    private readonly Dictionary<string, double> _playedSounds = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The sounds clicks played on this visit (object id to the preview time each started).</summary>
    public IReadOnlyDictionary<string, double> PlayedSounds => _playedSounds;

    // Plays a base-slide sound of the current slide from its start at the current preview time; returns its name, or null when
    // the id names no base media interval of that slide.
    private string? PlayBaseSound(string slidePartName, string soundId)
    {
        if (soundId.Length == 0 || !StringComparer.Ordinal.Equals(_slides[_current].PartName, slidePartName)) return null;
        var interval = _mediaTimelinePlan.FirstOrDefault(item => item.SlidePartName == slidePartName && item.LayerId.Length == 0
            && item.Kind == StoryPreviewMediaKind.Audio && item.ObjectId.Equals(soundId, StringComparison.OrdinalIgnoreCase));
        if (interval == null) return null;
        _playedSounds[interval.ObjectId] = _elapsed;
        return interval.ObjectName;
    }

    // The media plan with each played sound's interval moved to start when it was played.
    private IReadOnlyList<StoryPreviewMediaInterval> PlayedMediaPlan() => _playedSounds.Count == 0 ? _mediaTimelinePlan
        : _mediaTimelinePlan.Select(item => item.SlidePartName == _slides[_current].PartName && item.LayerId.Length == 0
            && _playedSounds.TryGetValue(item.ObjectId, out var at) ? item with { StartMilliseconds = at } : item).ToArray();
}

public sealed class StoryPreviewMediaTimelineEvaluator
{
    public IReadOnlyList<StoryPreviewMediaTimelineState> Evaluate(
        string slidePartName,
        double elapsedMilliseconds,
        IReadOnlyList<StoryPreviewMediaInterval> plan)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(slidePartName); ArgumentNullException.ThrowIfNull(plan);
        if (!double.IsFinite(elapsedMilliseconds) || elapsedMilliseconds < 0 || elapsedMilliseconds > 172_800_000)
            throw new ArgumentOutOfRangeException(nameof(elapsedMilliseconds));
        if (plan.Count > 4096) throw new NotSupportedException("The preview media timeline exceeds its bounded interval limit.");
        var owners = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in plan)
        {
            var end = item.StartMilliseconds + item.DurationMilliseconds;
            if (string.IsNullOrWhiteSpace(item.SlidePartName) || string.IsNullOrWhiteSpace(item.SlideId)
                || string.IsNullOrWhiteSpace(item.ObjectId) || string.IsNullOrWhiteSpace(item.ObjectName)
                || string.IsNullOrWhiteSpace(item.MediaPartName) || item.SourceOrder < 0
                || item.Kind is not (StoryPreviewMediaKind.Audio or StoryPreviewMediaKind.Video)
                || !double.IsFinite(item.StartMilliseconds) || item.StartMilliseconds < 0 || item.StartMilliseconds > 86_400_000
                || !double.IsFinite(item.DurationMilliseconds) || item.DurationMilliseconds <= 0 || item.DurationMilliseconds > 86_400_000
                || !double.IsFinite(end) || end > 172_800_000 || item.Sha256.Length != 64 || item.Sha256.Any(character => !Uri.IsHexDigit(character))
                || !owners.Add(item.SlidePartName + "\0" + item.LayerId + "\0" + item.ObjectId))
                throw new NotSupportedException("The detached preview media interval plan is invalid or ambiguous.");
        }
        return plan.Where(item => item.SlidePartName.Equals(slidePartName, StringComparison.Ordinal)).Select(item =>
        {
            var position = Math.Clamp(elapsedMilliseconds - item.StartMilliseconds, 0, item.DurationMilliseconds);
            var phase = elapsedMilliseconds < item.StartMilliseconds ? StoryPreviewMediaPhase.Before
                : elapsedMilliseconds < item.StartMilliseconds + item.DurationMilliseconds ? StoryPreviewMediaPhase.Active
                : StoryPreviewMediaPhase.Ended;
            return new StoryPreviewMediaTimelineState(item.SlidePartName, item.LayerId, item.ObjectId, item.ObjectName,
                item.Kind, phase, position, item.DurationMilliseconds, item.MediaPartName, item.Sha256);
        }).ToArray();
    }
}
