namespace TramaRamo.Core;

/// <summary>
/// Explicit input provenance for a transient preview object activation. The
/// current closed contract covers only a primary mouse activation and the
/// documented keyboard Enter equivalent; it does not infer hover, Space,
/// double-click, touch gestures or assistive-technology command routing.
/// </summary>
public enum StoryPreviewObjectActivationSource
{
    MousePrimary,
    KeyboardEnter
}

/// <summary>
/// A detached observation of one accepted activation on the current base
/// slide visit. It is deliberately separate from lifecycle observations and
/// is not executable by the preview batch planner.
/// </summary>
public sealed record StoryPreviewObjectActivation(
    long Sequence,
    long VisitSequence,
    StoryPreviewObjectActivationSource Source,
    string SlideId,
    string SlidePartName,
    string ObjectId,
    string ObjectName,
    double ElapsedMilliseconds,
    bool Focusable,
    bool HitTestEligible);

public sealed partial class StoryPreviewSession
{
    private const int MaxPendingObjectActivations = 256;
    private readonly Queue<StoryPreviewObjectActivation> _objectActivations = [];
    private long _objectActivationSequence;
    private long _visitSequence;

    public int PendingObjectActivations => _objectActivations.Count;

    /// <summary>
    /// Records an explicit caller-supplied activation only for one uniquely
    /// owned, visible, timeline-active top-level object on the current base
    /// slide. Both focusability and hit-test eligibility must be affirmed so
    /// mouse-only content cannot enter this accessibility-aware contract.
    /// Rejection is a no-op and never drains lifecycle or activation queues.
    /// </summary>
    public bool TryObserveObjectActivation(
        StoryObject target,
        StoryPreviewObjectActivationSource source,
        bool isFocusable,
        bool isHitTestEligible)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!Enum.IsDefined(source) || !isFocusable || !isHitTestEligible
            || _objectActivationSequence == long.MaxValue
            || _objectActivations.Count >= MaxPendingObjectActivations) return false;

        var slide = _projectSlides[_current];
        if (target.ProjectIdentity != _projectIdentity
            || !StringComparer.Ordinal.Equals(target.PartName, slide.PartName)
            || target.IsInherited || target.IsVisualContainer || !IsObjectReachable(target)
            || !(target.CanEditBounds || _storedClickOwnerIds.Contains(target.PartName + "\0" + target.Id.ToLowerInvariant())) || !target.IsVisible
            || !Guid.TryParseExact(target.Id, "D", out var objectId) || objectId == Guid.Empty
            || !double.IsFinite(target.X) || !double.IsFinite(target.Y)
            || !double.IsFinite(target.Width) || !double.IsFinite(target.Height)
            || target.Width <= 0 || target.Height <= 0) return false;

        var candidates = target.LayerId.Length == 0 ? slide.Objects
            : slide.Layers.Where(layer => layer.Id.Equals(target.LayerId, StringComparison.OrdinalIgnoreCase)).SelectMany(layer => layer.Objects);
        var owned = candidates.Where(item => item.ProjectIdentity == _projectIdentity
            && item.LayerId.Equals(target.LayerId, StringComparison.OrdinalIgnoreCase) && !item.IsInherited
            && StringComparer.Ordinal.Equals(item.PartName, slide.PartName)
            && item.Id.Equals(target.Id, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (owned.Length != 1 || !ReferenceEquals(owned[0], target)) return false;

        // Base objects follow the slide playhead. Layer objects are click owners only when they span their layer's whole
        // timeline (StoryProject.StoredObjectOwnerTriggers), so a visible layer's object is always active.
        var start = Math.Max(0, target.StartMs);
        var duration = Math.Max(0, target.DurationMs);
        var end = start + duration;
        if (!double.IsFinite(start) || !double.IsFinite(duration) || !double.IsFinite(end)
            || target.LayerId.Length == 0 && (_elapsed < start || _elapsed > end)) return false;

        _objectActivations.Enqueue(new StoryPreviewObjectActivation(
            ++_objectActivationSequence,
            _visitSequence,
            source,
            slide.Id,
            slide.PartName,
            target.Id,
            target.Name,
            _elapsed,
            isFocusable,
            isHitTestEligible));
        return true;
    }

    public IReadOnlyList<StoryPreviewObjectActivation> DrainObjectActivations()
    {
        var result = _objectActivations.ToArray();
        _objectActivations.Clear();
        return result;
    }

    private void BeginVisit()
    {
        if (_visitSequence == long.MaxValue)
            throw new InvalidOperationException("Preview visit sequence exhausted its bounded identity space.");
        _visitSequence++;
        _visibleLayers.Clear(); _layerShownAt.Clear(); _selectedChoices.Clear(); _objectStates.Clear(); _playedSounds.Clear(); ResetLayerEnds();
        Enqueue(StoryPreviewEventKind.TimelineStart);
        ApplyStoredSlideStartActions(_events.Last());
    }
}
