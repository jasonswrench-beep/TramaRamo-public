namespace TramaRamo.Core;

public sealed record StoryPreviewAutomaticAdvanceResult(
    int ObservationsDrained,
    int ActionsApplied,
    string? DestinationSlidePartName);

public sealed partial class StoryPreviewSession
{
    /// <summary>
    /// Consumes the current lifecycle batch and, only when it contains the
    /// current slide's TimelineEnd and that regular slide was captured with
    /// advMode=auto, moves to the next slide in the same regular scene.
    /// Transition and trigger semantics remain independent.
    /// </summary>
    public StoryPreviewAutomaticAdvanceResult DispatchStoredAutomaticAdvance()
    {
        var observations = _events.ToArray();
        var currentPart = _slides[_current].PartName;
        var ended = observations.Any(observation => observation.Kind == StoryPreviewEventKind.TimelineEnd
            && observation.SlidePartName.Equals(currentPart, StringComparison.Ordinal));
        _events.Clear();
        if (!ended || !_storedAutomaticSlides.Contains(currentPart)
            || !_storedAutomaticNextParts.TryGetValue(currentPart, out var nextPart))
            return new StoryPreviewAutomaticAdvanceResult(observations.Length, 0, null);
        var destination = _projectSlides.Single(slide => slide.PartName.Equals(nextPart, StringComparison.Ordinal));
        NavigateTo(destination);
        return new StoryPreviewAutomaticAdvanceResult(observations.Length, 1, destination.PartName);
    }
}
