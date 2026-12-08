namespace TramaRamo.Core;

public sealed record StoryPreviewSnapshot(
    string SlideId,
    string SlidePartName,
    string SlideName,
    int SlideIndex,
    double ElapsedMilliseconds,
    double DurationMilliseconds,
    bool IsPlaying,
    bool CanGoBack,
    int PendingEvents);

public enum StoryPreviewEventKind { TimelineStart, TimelineEnd }
public sealed record StoryPreviewEvent(long Sequence, StoryPreviewEventKind Kind, string SlideId,
    string SlidePartName, double ElapsedMilliseconds);
public sealed record StoryPreviewDispatchResult(int ObservationsDrained, int ActionsApplied, string? DestinationSlidePartName);
public sealed record StoryPreviewBatchDispatchResult(
    int ObservationsDrained,
    int NavigationActionsApplied,
    int NumberActionsApplied,
    string? DestinationSlidePartName,
    IReadOnlyDictionary<string, double> NumberValues,
    IReadOnlyList<StoryPreviewPlannedAction> OrderedActions);

/// <summary>
/// Deterministic transient playback state. Closed preview actions may update
/// detached Number values or navigation, but never stored defaults/package bytes.
/// </summary>
public sealed partial class StoryPreviewSession
{
    private sealed record SlideState(string Id, string PartName, string Name, int Index, double DurationMilliseconds);

    private readonly Guid _projectIdentity;
    private readonly StoryPreviewSyntheticActionEvaluator _relativeEvaluator;
    private readonly StoryPreviewBatchPlanner _batchPlanner;
    private readonly StoryPreviewSyntheticObjectNumberAddEvaluator _objectNumberEvaluator;
    private readonly StoryPreviewNumberEqualsRelativeEvaluator _numberConditionEvaluator;
    private readonly StoryPreviewMediaTimelineEvaluator _mediaTimelineEvaluator;
    private readonly IReadOnlyList<StoryPreviewObjectNumberAddRule> _storedObjectNumberRules;
    private readonly IReadOnlyList<StoryPreviewNumberEqualsRelativeRule> _storedNumberConditionRules;
    private readonly IReadOnlyList<StoryPreviewMediaInterval> _mediaTimelinePlan;
    private readonly IReadOnlyList<StorySlide> _projectSlides;
    private readonly IReadOnlyList<SlideState> _slides;
    private readonly Dictionary<string, int> _parts;
    private readonly HashSet<string> _storedAutomaticSlides;
    private readonly Dictionary<string, string> _storedAutomaticNextParts;
    private readonly Stack<int> _history = [];
    private readonly Queue<StoryPreviewEvent> _events = [];
    private int _current;
    private double _elapsed;
    private bool _playing;
    private bool _endEventRaised;
    private long _eventSequence;
    private IReadOnlyDictionary<string, double> _numberValues;

    public StoryPreviewSession(StoryProject project, StorySlide? initialSlide = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (project.Slides.Count == 0) throw new InvalidOperationException("Preview requires at least one slide.");
        _projectIdentity = project.Slides[0].ProjectIdentity;
        _projectSlides = project.Slides.ToArray();
        _relativeEvaluator = new StoryPreviewSyntheticActionEvaluator(project);
        _batchPlanner = new StoryPreviewBatchPlanner(project);
        _objectNumberEvaluator = new StoryPreviewSyntheticObjectNumberAddEvaluator(project);
        _numberConditionEvaluator = new StoryPreviewNumberEqualsRelativeEvaluator(project);
        _mediaTimelineEvaluator = new StoryPreviewMediaTimelineEvaluator();
        var storedObjectCandidates = project.GetPreviewObjectNumberAddCandidates();
        _storedObjectNumberRules = storedObjectCandidates.Count > 128 ? [] : storedObjectCandidates
            .SelectMany((candidate, candidateIndex) => new[]
            {
                new StoryPreviewObjectNumberAddRule(candidate.SlidePartName, candidate.ObjectId,
                    StoryPreviewObjectActivationSource.MousePrimary, candidate.VariableName, candidate.Literal,
                    candidate.TriggerId + ":" + candidateIndex + ":mouse", candidate.Order, candidate.Operation),
                new StoryPreviewObjectNumberAddRule(candidate.SlidePartName, candidate.ObjectId,
                    StoryPreviewObjectActivationSource.KeyboardEnter, candidate.VariableName, candidate.Literal,
                    candidate.TriggerId + ":" + candidateIndex + ":enter", candidate.Order, candidate.Operation)
            }).ToArray();
        var storedNumberConditions = project.GetPreviewNumberEqualsRelativeTriggerPlan();
        _storedNumberConditionRules = storedNumberConditions.Count > 128 ? [] : storedNumberConditions.ToArray();
        var mediaTimeline = project.GetPreviewMediaTimelinePlan();
        _mediaTimelinePlan = mediaTimeline.Count > 4096 ? [] : mediaTimeline.ToArray();
        _slideStartNumberEvaluator = new StoryPreviewSyntheticNumberAddEvaluator(project);
        var storedSlideStartCandidates = project.GetPreviewSlideStartNumberCandidates();
        _storedSlideStartNumberRules = storedSlideStartCandidates.Count > 128 ? [] : storedSlideStartCandidates
            .Select(candidate => new StoryPreviewNumberAddRule(candidate.SlidePartName, StoryPreviewEventKind.TimelineStart,
                candidate.VariableName, candidate.Literal, candidate.TriggerId + ":start", candidate.Order, candidate.Operation)).ToArray();
        var storedSlideStartBooleans = project.GetPreviewSlideStartBooleanCandidates();
        _storedSlideStartBooleanRules = storedSlideStartBooleans.Count > 128 ? [] : storedSlideStartBooleans.ToArray();
        var storedObjectBooleans = project.GetPreviewObjectBooleanCandidates();
        _storedObjectBooleanRules = storedObjectBooleans.Count > 128 ? [] : storedObjectBooleans.ToArray();
        var clickOwners = project.GetPreviewObjectClickOwners();
        InitializeLayers(project, clickOwners);
        InitializeObjectStates(project, clickOwners);
        InitializeQuestions(project);
        InitializePlayerButtons(project); // rounds 92 and 93
        var storedClickJumps = clickOwners.Where(owner => owner.Jump != null).Select(owner => owner.Jump!).ToArray();
        _storedObjectClickJumps = storedClickJumps.Length > 128 ? [] : storedClickJumps;
        _booleanValues = InitialBooleanValues(project);
        InitializeTextEntries(project);
        _numberValues = _batchPlanner.InitialNumberValues;
        _slides = project.Slides.Select(slide => new SlideState(
            slide.Id,
            slide.PartName,
            slide.Name,
            slide.Index,
            EffectiveDuration(slide))).ToArray();
        _parts = _slides.Select((slide, index) => (slide.PartName, index))
            .ToDictionary(item => item.PartName, item => item.index, StringComparer.Ordinal);
        _storedAutomaticSlides = project.Scenes.Where(scene => !scene.IsQuestionBank && scene.Id != "unassigned")
            .SelectMany(scene => scene.Slides).Where(slide => slide.AdvancesAutomatically && project.CanEditSlideAdvanceMode(slide))
            .Select(slide => slide.PartName).ToHashSet(StringComparer.Ordinal);
        _storedAutomaticNextParts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var scene in project.Scenes.Where(scene => !scene.IsQuestionBank && scene.Id != "unassigned"))
            for (var index = 0; index + 1 < scene.Slides.Count; index++)
                _storedAutomaticNextParts.TryAdd(scene.Slides[index].PartName, scene.Slides[index + 1].PartName);
        _current = initialSlide == null ? 0 : Resolve(initialSlide);
        BeginVisit();
    }

    public StoryPreviewSnapshot Snapshot => CurrentSnapshot();
    public IReadOnlyDictionary<string, double> NumberValues => _numberValues;
    public int StoredObjectNumberActionCount => _storedObjectNumberRules.Count / 2;
    public int StoredNumberConditionActionCount => _storedNumberConditionRules.Count;
    public int StoredAutomaticAdvanceSlideCount => _storedAutomaticSlides.Count;
    public int StoredMediaTimelineIntervalCount => _mediaTimelinePlan.Count;
    public IReadOnlyList<StoryPreviewMediaTimelineState> MediaTimelineState =>
        _mediaTimelineEvaluator.Evaluate(_slides[_current].PartName, _elapsed, PlayedMediaPlan());

    public void Play() { _playing = true; _stoppedAtEnd = false; }

    public void Pause() { _playing = false; _stoppedAtEnd = false; }

    public void Seek(double elapsedMilliseconds)
    {
        if (!double.IsFinite(elapsedMilliseconds)) throw new ArgumentOutOfRangeException(nameof(elapsedMilliseconds));
        _elapsed = Math.Clamp(elapsedMilliseconds, 0, _slides[_current].DurationMilliseconds);
        _endEventRaised = _elapsed >= _slides[_current].DurationMilliseconds;
        _stoppedAtEnd = false; SeekLayerEnds();
    }

    public void Advance(double elapsedMilliseconds)
    {
        if (!double.IsFinite(elapsedMilliseconds) || elapsedMilliseconds < 0)
            throw new ArgumentOutOfRangeException(nameof(elapsedMilliseconds));
        if (!_playing || elapsedMilliseconds == 0) return;
        // Round 83: the clock runs past the base timeline's end while a visible layer's own timeline still plays, and queues
        // each layer's end (DispatchLayerTimelineEnds runs its actions). Without such a layer this is the base timeline alone.
        var duration = _slides[_current].DurationMilliseconds;
        // Never backwards: a layer that hid itself can leave the horizon behind the clock.
        var before = _elapsed; _elapsed = Math.Max(before, Math.Min(ClockHorizon(), _elapsed + elapsedMilliseconds));
        if (before < duration && _elapsed >= duration && !_endEventRaised) { _endEventRaised = true; Enqueue(StoryPreviewEventKind.TimelineEnd); }
        QueueLayerEnds();
        if (_elapsed >= ClockHorizon()) { _playing = false; _stoppedAtEnd = true; }
    }

    public void NavigateTo(StorySlide slide)
    {
        var destination = Resolve(slide);
        if (destination == _current) return;
        _history.Push(_current);
        _current = destination;
        _elapsed = 0;
        _playing = false;
        _endEventRaised = false;
        BeginVisit();
    }

    public bool GoBack()
    {
        if (_history.Count == 0) return false;
        _current = _history.Pop();
        _elapsed = 0;
        _playing = false;
        _endEventRaised = false;
        BeginVisit();
        return true;
    }

    public IReadOnlyList<StoryPreviewEvent> DrainEvents()
    {
        var result = _events.ToArray(); _events.Clear(); return result;
    }

    public StoryPreviewDispatchResult DispatchRelativeActions(IReadOnlyList<StoryPreviewRelativeRule> rules, int actionBudget = 64)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var observations = _events.ToArray();
        var decisions = _relativeEvaluator.Evaluate(observations, rules, actionBudget);
        var destinations = decisions.Select(decision => decision.DestinationSlidePartName).Distinct(StringComparer.Ordinal).ToArray();
        if (destinations.Length > 1) throw new InvalidOperationException("Competing preview navigation destinations were blocked before dispatch.");
        _events.Clear();
        if (destinations.Length == 0) return new(observations.Length, 0, null);
        var destination = _projectSlides.Single(slide => slide.PartName == destinations[0]);
        NavigateTo(destination);
        return new(observations.Length, decisions.Count, destination.PartName);
    }

    public StoryPreviewDispatchResult DispatchStoredNumberEqualsRelativeActions(int actionBudget = 64)
    {
        var observations = _events.ToArray();
        var decisions = _numberConditionEvaluator.Evaluate(observations, _storedNumberConditionRules, _numberValues, actionBudget, _booleanValues, _textValues);
        var destinations = decisions.Select(decision => decision.DestinationSlidePartName).Distinct(StringComparer.Ordinal).ToArray();
        if (destinations.Length > 1) throw new InvalidOperationException("Competing conditional preview navigation destinations were blocked before dispatch.");
        var destination = destinations.Length == 0 ? null : _projectSlides.Single(slide => slide.PartName == destinations[0]);
        _events.Clear();
        if (destination != null) NavigateTo(destination);
        return new(observations.Length, decisions.Count, destination?.PartName);
    }

    public StoryPreviewBatchDispatchResult DispatchBatch(
        IReadOnlyList<StoryPreviewRelativeRule> navigationRules,
        IReadOnlyList<StoryPreviewNumberAddRule> numberRules,
        int actionBudget = 64)
    {
        ArgumentNullException.ThrowIfNull(navigationRules); ArgumentNullException.ThrowIfNull(numberRules);
        var observations = _events.ToArray();
        var plan = _batchPlanner.Evaluate(observations, navigationRules, numberRules, _numberValues, actionBudget);
        var destinations = plan.Navigation.Select(decision => decision.DestinationSlidePartName).Distinct(StringComparer.Ordinal).ToArray();
        if (destinations.Length > 1) throw new InvalidOperationException("Competing preview navigation destinations were blocked before dispatch.");
        var destination = destinations.Length == 0 ? null : _projectSlides.Single(slide => slide.PartName == destinations[0]);

        _events.Clear();
        _numberValues = plan.Numbers.Values;
        if (destination != null) NavigateTo(destination);
        return new StoryPreviewBatchDispatchResult(observations.Length, plan.Navigation.Count, plan.Numbers.Changes.Count,
            destination?.PartName, _numberValues, plan.OrderedActions);
    }

    private StoryPreviewSnapshot CurrentSnapshot()
    {
        var slide = _slides[_current];
        return new(slide.Id, slide.PartName, slide.Name, slide.Index, _elapsed,
            slide.DurationMilliseconds, _playing, _history.Count > 0, _events.Count);
    }

    private void Enqueue(StoryPreviewEventKind kind)
    {
        var slide = _slides[_current];
        _events.Enqueue(new StoryPreviewEvent(++_eventSequence, kind, slide.Id, slide.PartName, _elapsed));
    }

    private int Resolve(StorySlide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (slide.ProjectIdentity != _projectIdentity || !_parts.TryGetValue(slide.PartName, out var index)
            || !StringComparer.Ordinal.Equals(_slides[index].Id, slide.Id))
            throw new InvalidOperationException("The preview destination does not belong to this project snapshot.");
        return index;
    }

    private static double EffectiveDuration(StorySlide slide)
    {
        static double End(StoryObject item) => Math.Max(0, item.StartMs) + Math.Max(0, item.DurationMs);
        var duration = Math.Max(5000, slide.Objects.Select(End).DefaultIfEmpty(0).Max());
        foreach (var layer in slide.Layers)
            duration = Math.Max(duration, Math.Max(layer.MinimumTimelineMilliseconds,
                layer.Objects.Select(End).DefaultIfEmpty(0).Max()));
        return double.IsFinite(duration) && duration > 0 ? duration : 5000;
    }
}
