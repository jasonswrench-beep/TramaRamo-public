namespace TramaRamo.Core;

/// <summary>
/// A read-only source-backed candidate for one native True/False Set Literal action, owned either by a slide (event
/// <c>OnStart</c>, empty object fields) or by a top-level object (event <c>OnClick</c>). In the readable corpus every
/// True/False action is a Set (<c>op="ass"</c>) with the value in <c>boolVal</c>: OnStart 33 (25 on slides, 1 of them
/// conditional, 7 on layers) and OnClick 25.
/// </summary>
public sealed record StoryPreviewStoredBooleanCandidate(
    string SlidePartName,
    string SlideId,
    string ObjectId,
    string ObjectName,
    string Event,
    string VariableId,
    string VariableName,
    bool Value,
    string TriggerId,
    int Order);

/// <summary>
/// An object whose stored click actions the preview runs: how many states it has (the preview does not show state
/// changes), how many closed variable actions it runs, the OnClick actions it owns that the preview does not run, such as
/// <c>ResetQuizSL</c> or an unsupported <c>jumpToSlide</c>, which only ever come after the variable actions or have no
/// variable effect, and the Jump to slide it runs after them (round 27), if any.
/// </summary>
public sealed record StoryPreviewObjectClickOwner(
    string SlidePartName,
    string ObjectId,
    string ObjectName,
    int StateCount,
    int ActionCount,
    IReadOnlyList<string> NotRunActions,
    StoryPreviewObjectClickJump? Jump = null,
    IReadOnlyList<StoryPreviewObjectLayerAction>? LayerActions = null,
    string LayerId = "",
    double LayerWindowStartMs = 0,
    double LayerWindowEndMs = double.PositiveInfinity,
    IReadOnlyList<StoryPreviewObjectStateChange>? StateChanges = null);

public sealed partial class StoryProject
{
    /// <summary>
    /// Base-slide <c>sld/trigLst</c> True/False Set Literal actions on <c>OnStart</c>, in source order. Layer, object and
    /// conditional triggers contribute nothing. Nothing in the project changes.
    /// </summary>
    public IReadOnlyList<StoryPreviewStoredBooleanCandidate> GetPreviewSlideStartBooleanCandidates()
    {
        var result = new List<StoryPreviewStoredBooleanCandidate>();
        var variables = ClosedStoredVariables(IsBooleanVariableType);
        if (variables.Count == 0) return result.AsReadOnly();
        foreach (var item in StoredSlideTriggers())
        {
            if (!TryClosedStoredBooleanAction(item.Trigger, item.Namespace, item.TriggerIds, variables, "OnStart", out var action)) continue;
            result.Add(new StoryPreviewStoredBooleanCandidate(item.Slide.PartName, item.Slide.Id, "", "", "OnStart",
                action.VariableId, action.VariableName, action.Value, action.TriggerId, item.Order));
        }
        return result.AsReadOnly();
    }

    /// <summary>
    /// True/False Set Literal actions on <c>OnClick</c> of the same top-level objects that the Number click candidates
    /// use (owners whose click the preview can run as a whole), in source order. Nothing in the project changes.
    /// </summary>
    public IReadOnlyList<StoryPreviewStoredBooleanCandidate> GetPreviewObjectBooleanCandidates() =>
        ClosedObjectClickOwners().SelectMany(owner => owner.Actions).Where(action => action.Boolean != null).Select(action =>
        {
            var item = action.Item; var value = action.Boolean!.Value;
            return new StoryPreviewStoredBooleanCandidate(item.Slide.PartName, item.Slide.Id, item.Owner.Id, item.Owner.Name, "OnClick",
                value.VariableId, value.VariableName, value.Value, value.TriggerId, item.Order);
        }).ToList().AsReadOnly();
}
