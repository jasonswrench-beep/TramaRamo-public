using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>The player's navigation buttons the preview offers (rounds 92 and 93).</summary>
public enum StoryPreviewPlayerButton { Next, Previous }

/// <summary>
/// A base slide's own trigger for one of the player's buttons, which the preview's button of that name runs.
/// <list type="bullet">
/// <item>Round 92, Next: <c>OnNextButtonClick</c> Jump to slide (354 in the corpus: next slide, or one named slide).</item>
/// <item>Round 93, Previous: Storyline stores it as an <c>OnClick</c> Jump to slide on the slide's own list, named "Previous",
/// bound to itself (<c>frame actionG</c> is the trigger's own id) with <c>NavigationIntent="Previous"</c> (377 in the corpus,
/// all to the previous slide).</item>
/// </list>
/// </summary>
public sealed record StoryPreviewPlayerButtonJump(
    StoryPreviewPlayerButton Button,
    string SlidePartName,
    StoryPreviewClickJumpKind Kind,
    string DestinationSlidePartName,
    string DestinationSlideName,
    string TriggerId,
    int Order,
    IReadOnlyList<StoryPreviewNumberConditionTerm>? Conditions = null,
    IReadOnlyList<StoryPreviewStateConditionTerm>? StateConditions = null,
    bool AnyOf = false,
    StoryPreviewElseJump? Else = null)
{
    public bool IsConditional => Conditions is { Count: > 0 } || StateConditions is { Count: > 0 };
}

/// <summary>
/// What one press of a preview player button did: whether the slide's trigger for it ran (its conditions held), or (round 97)
/// its Else branch ran instead.
/// </summary>
public sealed record StoryPreviewPlayerButtonResult(string SlidePartName, string SlideName, StoryPreviewPlayerButtonJump Jump, bool Taken, bool ElseTaken = false);

public sealed partial class StoryProject
{
    public const string NextButtonEvent = "OnNextButtonClick";

    // Storyline's own player navigation triggers keep the action fixed with this edit list.
    private const string NavigationEditList = "variablename, subslides, keypresskeys, actions, operators, variablevalue, variableoperators";

    /// <summary>
    /// The player-button jumps the preview runs, at most one per button per base slide. A slide contributes one for a button
    /// only when its own list holds exactly one enabled trigger for that button (<see cref="PlayerButtonOf"/>), that trigger is
    /// a closed Jump to slide (<see cref="TryClosedJumpTrigger"/> on a copy in the plain user-trigger spelling, conditions
    /// mapped), no layer of the slide holds an enabled trigger for that button (which one Storyline runs then is not known
    /// here), and the slide does not hide that player button (<c>navData/@next</c> or <c>@prev</c> = "false"; a slide without
    /// <c>navData</c> keeps the player's default). Nothing changes.
    /// </summary>
    public IReadOnlyList<StoryPreviewPlayerButtonJump> GetPreviewPlayerButtonJumps()
    {
        var result = new List<StoryPreviewPlayerButtonJump>();
        var triggers = StoredSlideTriggers();
        if (!triggers.Any(item => PlayerButtonOf(item.Trigger) != null)) return result.AsReadOnly();
        foreach (var slide in triggers.GroupBy(item => item.Slide.PartName, StringComparer.Ordinal))
        {
            foreach (var button in new[] { StoryPreviewPlayerButton.Next, StoryPreviewPlayerButton.Previous })
            {
                var found = slide.Where(item => PlayerButtonOf(item.Trigger) == button).ToArray();
                if (found.Length != 1) continue;
                var item = found[0];
                if (item.Trigger.Parent?.Parent is not { } root || HidesPlayerButton(root, button) || LayerHasPlayerButtonTrigger(root, button)) continue;
                // Round 97: a conditional trigger's Else branch runs when the conditions do not hold.
                if (!TrySplitElse(item.Slide, item.Trigger, item.Namespace, item.TriggerIds, out var parent, out var elseJump)
                    || NormalizedPlayerButtonTrigger(parent, button) is not { } normalized
                    || !TryClosedJumpTrigger(item.Slide, normalized, item.Namespace, item.TriggerIds, button == StoryPreviewPlayerButton.Next ? NextButtonEvent : "OnClick",
                        out var kind, out var destination, out var terms, out var states, out var anyOf)) continue;
                result.Add(new StoryPreviewPlayerButtonJump(button, item.Slide.PartName, kind, destination.PartName, destination.Name, A(item.Trigger, "g"), item.Order,
                    terms.Count > 0 ? terms : null, states.Count > 0 ? states : null, anyOf, elseJump));
            }
        }
        return result.AsReadOnly();
    }

    /// <summary>Round 92: the Next-button jumps alone.</summary>
    public IReadOnlyList<StoryPreviewPlayerButtonJump> GetPreviewNextButtonJumps() =>
        GetPreviewPlayerButtonJumps().Where(jump => jump.Button == StoryPreviewPlayerButton.Next).ToArray();

    // Which player button an enabled trigger serves, or null. Next: the OnNextButtonClick event. Previous: an OnClick named
    // "Previous" whose frame is bound to the trigger itself (actionG = g), with NavigationIntent="Previous" (or, in older saves,
    // no navigation attributes). A slide-list OnClick otherwise names no clicked object, so it is not read as a button.
    private static StoryPreviewPlayerButton? PlayerButtonOf(XElement trigger)
    {
        if (trigger.Elements().FirstOrDefault(element => element.Name.LocalName == "data") is not { } data || A(data, "enabled") != "true") return null;
        if (A(data, "event") == NextButtonEvent) return StoryPreviewPlayerButton.Next;
        if (A(data, "event") != "OnClick" || A(trigger, "name") != "Previous") return null;
        var intent = data.Attribute("NavigationIntent")?.Value;
        if (intent is not (null or "Previous")) return null;
        var frames = data.Elements().Where(element => element.Name.LocalName == "frame").ToArray();
        return frames.Length == 1 && A(frames[0], "actionG").Length > 0 && A(frames[0], "actionG").Equals(A(trigger, "g"), StringComparison.OrdinalIgnoreCase)
            ? StoryPreviewPlayerButton.Previous : null;
    }

    // The slide's own player settings: navData next="false" or prev="false" hides that button (Storyline's Slide Properties).
    private static bool HidesPlayerButton(XElement slideRoot, StoryPreviewPlayerButton button) =>
        slideRoot.Elements().Where(element => element.Name.LocalName == "navData")
            .Any(navData => A(navData, button == StoryPreviewPlayerButton.Next ? "next" : "prev") == "false");

    private static bool LayerHasPlayerButtonTrigger(XElement slideRoot, StoryPreviewPlayerButton button) =>
        slideRoot.Elements().Where(element => element.Name.LocalName == "sldLayerLst").SelectMany(list => list.Elements())
            .SelectMany(layer => layer.Descendants().Where(element => element.Name.LocalName == "trig"))
            .Any(trigger => PlayerButtonOf(trigger) == button);

    // Storyline's own player navigation trigger, as a copy in the plain user-trigger spelling that TryClosedJumpTrigger reads,
    // or null. Accepted: the fixed edit list, group "next" (Next) or "none", and on the data the button's navigation pair
    // (Next: "Next" with "Button, Gesture"; Previous: "Previous" with "Button, Gesture"), neither, or the user-trigger defaults.
    // frame actionG binds the trigger to the player action that fires it (Next: the same id, 0ec0db78-..., on all 423 corpus
    // Next-button triggers and 353 timeline-end jumps; Previous: the trigger's own id), as on the quiz Submit actions
    // (StoryPreviewQuestions); it is that binding, not an operand, so it is set aside for the closed-form check.
    private static XElement? NormalizedPlayerButtonTrigger(XElement trigger, StoryPreviewPlayerButton button)
    {
        if (A(trigger, "edit") is not ("all" or NavigationEditList) || A(trigger, "group") is not ("none" or "next")) return null;
        var data = trigger.Elements().FirstOrDefault(element => element.Name.LocalName == "data");
        if (data == null) return null;
        var intent = data.Attribute("NavigationIntent")?.Value; var state = data.Attribute("NavigationState")?.Value;
        var own = button == StoryPreviewPlayerButton.Next ? "Next" : "Previous";
        if (!((intent, state) is (null, null) or ("Unspecified", "None") || intent == own && state == "Button, Gesture")) return null;
        var copy = new XElement(trigger);
        copy.SetAttributeValue("edit", "all"); copy.SetAttributeValue("group", "none");
        var copiedData = copy.Elements().First(element => element.Name.LocalName == "data");
        copiedData.SetAttributeValue("NavigationIntent", null); copiedData.SetAttributeValue("NavigationState", null);
        foreach (var frame in copiedData.Elements().Where(element => element.Name.LocalName == "frame"))
        {
            if (frame.Attribute("actionG") is not { } action) continue;
            if (!Guid.TryParseExact(action.Value, "D", out var parsed) || parsed == Guid.Empty) return null;
            action.Remove();
        }
        return copy;
    }
}

public sealed partial class StoryPreviewSession
{
    private IReadOnlyList<StoryPreviewPlayerButtonJump> _playerButtonJumps = [];

    /// <summary>The player-button jumps the preview runs (rounds 92 and 93).</summary>
    public int StoredPlayerButtonJumpCount => _playerButtonJumps.Count;

    /// <summary>The Next-button jumps the preview runs (round 92).</summary>
    public int StoredNextButtonJumpCount => _playerButtonJumps.Count(jump => jump.Button == StoryPreviewPlayerButton.Next);

    /// <summary>The current slide's jump for a player button, when the preview runs one.</summary>
    public StoryPreviewPlayerButtonJump? CurrentPlayerButtonJump(StoryPreviewPlayerButton button) =>
        _playerButtonJumps.FirstOrDefault(jump => jump.Button == button && jump.SlidePartName == _slides[_current].PartName);

    /// <summary>Whether a preview player button does anything on the current slide.</summary>
    public bool CanPress(StoryPreviewPlayerButton button) => CurrentPlayerButtonJump(button) != null;

    public bool CanPressNext => CanPress(StoryPreviewPlayerButton.Next);

    public bool CanPressPrevious => CanPress(StoryPreviewPlayerButton.Previous);

    /// <summary>
    /// Presses a player button: runs the current slide's jump for it when its conditions hold on the values and object states
    /// as they stand (the destination's own start actions then run as on any visit), or else (round 97) its Else branch. Null
    /// when the slide has no jump for that button that the preview runs.
    /// </summary>
    public StoryPreviewPlayerButtonResult? Press(StoryPreviewPlayerButton button)
    {
        if (CurrentPlayerButtonJump(button) is not { } jump) return null;
        var slide = _slides[_current];
        var taken = PreviewConditionsHold(jump.Conditions, jump.StateConditions, jump.AnyOf, _numberValues, _booleanValues, _textValues,
            objectId => PreviewStateOf(slide.PartName, objectId, _objectStates));
        var result = new StoryPreviewPlayerButtonResult(slide.PartName, slide.Name, jump, taken, !taken && jump.Else != null);
        if (taken) NavigateTo(_projectSlides.Single(item => item.PartName == jump.DestinationSlidePartName));
        else if (jump.Else is { } other) NavigateTo(_projectSlides.Single(item => item.PartName == other.DestinationSlidePartName));
        return result;
    }

    public StoryPreviewPlayerButtonResult? PressNext() => Press(StoryPreviewPlayerButton.Next);

    public StoryPreviewPlayerButtonResult? PressPrevious() => Press(StoryPreviewPlayerButton.Previous);

    private void InitializePlayerButtons(StoryProject project)
    {
        var jumps = project.GetPreviewPlayerButtonJumps();
        _playerButtonJumps = jumps.Count > 8192 ? [] : jumps;
    }
}
