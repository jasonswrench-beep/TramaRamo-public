using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>
/// One answer of a gradable multiple-choice question: its radio object, label, order and stored correctness. Round 94:
/// <c>PlaysSoundId</c> is the sound the radio's own click trigger plays (a closed OnClick Play media, the radio's only
/// trigger), or empty.
/// </summary>
public sealed record StoryPreviewQuestionChoice(string ObjectId, string Label, int Order, bool IsCorrect, string FeedbackLayerId,
    string PlaysSoundId = "", string PlaysTriggerId = "")
{
    public override string ToString() => Label;
}

/// <summary>
/// A multiple-choice question (<c>multiChoiceIntr</c>) the preview can grade: its radio choices (children in
/// <c>childLst</c>, each a <c>radio</c> in the same list with <c>parentG</c> naming the question and a
/// <c>scoreData correct="true|false"</c>), exactly one correct, and where its feedback goes. With feedback by question
/// (<c>intrProps feedbk="intr"</c>) a correct answer shows <c>corFbG</c> and a wrong one <c>incFbG</c>; with feedback by
/// choice (<c>feedbk="choice"</c>) the chosen radio's <c>scoreData feedBkG</c>. An empty layer id means no feedback.
/// </summary>
public sealed record StoryPreviewQuestion(
    string SlidePartName,
    string InteractionId,
    string Name,
    IReadOnlyList<StoryPreviewQuestionChoice> Choices,
    bool FeedbackByChoice,
    string CorrectLayerId,
    string IncorrectLayerId,
    double CorrectPoints,
    IReadOnlyList<StoryPreviewSubmitAction>? SubmitActions = null,
    IReadOnlyList<StoryPreviewQuestionSubmit>? Submits = null,
    IReadOnlyList<StoryPreviewObjectClickJump>? SubmitJumps = null,
    string NextSlidePartName = "");

/// <summary>
/// Round 96: a closed trigger that submits the question (<c>submitInteraction</c> whose <c>interaction submitG</c> names it):
/// the slide's player Submit (<c>ObjectId</c> empty) or a click on a base-slide object (a custom Submit button). The
/// preview's answer is the choice plus this submit. <c>Order</c> is the trigger's place in its owner's trigger list.
/// </summary>
public sealed record StoryPreviewQuestionSubmit(string TriggerId, string ObjectId, string ObjectName, int Order);

/// <summary>
/// A slide-owned OnClick Adjust variable that Storyline runs when the question is submitted with one choice Selected: a
/// closed Number, True/False or Text copy action whose only condition is "choice is Selected" (<c>trigCond
/// dataType="state"</c>, <c>shapeState op="eq" name="Selected"</c> naming a radio of the question). In the corpus these
/// sit on quiz slides next to the player Submit trigger and share its <c>frame actionG</c> (GetBananas adds a point for the
/// chosen answer this way); read from the records, not checked in Storyline.
/// </summary>
public sealed record StoryPreviewSubmitAction(string ChoiceObjectId, StoryPreviewLayerStartAction Action);

/// <summary>The result of grading one submitted answer, and the feedback layer it showed, if any.</summary>
/// <para>Round 96: <c>Jump</c> is a Submit-bound slide jump whose conditions held at submit; the preview then left the slide.</para>
/// <para>Round 98: <c>AdvancedToSlideName</c> names the next slide the preview went on to because the result has no
/// feedback layer (Storyline 3.130 does this; checked on the bananas game, 2026-12-07).</para>
public sealed record StoryPreviewGrade(string InteractionId, string ChoiceObjectId, string ChoiceLabel, bool IsCorrect, StoryPreviewLayerChange? Feedback,
    IReadOnlyList<string>? SubmitChanges = null, string? PlayedSound = null, StoryPreviewObjectClickJump? Jump = null, string? AdvancedToSlideName = null);

public sealed partial class StoryProject
{
    /// <summary>
    /// The multiple-choice questions on base slides that the preview can grade. A question is left out when its choices,
    /// correctness or feedback layers do not resolve exactly (no correct answer or several, a choice outside the list, a
    /// feedback layer that is not one of the slide's quiz feedback layers, another feedback mode). Nothing changes.
    /// </summary>
    public IReadOnlyList<StoryPreviewQuestion> GetPreviewQuestions()
    {
        var result = new List<StoryPreviewQuestion>();
        var numbers = ClosedStoredVariables(IsNumberVariableType);
        var booleans = ClosedStoredVariables(IsBooleanVariableType);
        var texts = ClosedStoredVariables(IsTextVariableType);
        var feedback = GetPreviewLayers().Where(layer => layer.IsQuizFeedback)
            .Select(layer => layer.SlidePartName + "\0" + layer.LayerId.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        foreach (var slide in Slides)
        {
            try
            {
                var root = GetPart(slide.PartName).Current(_edits).Root;
                if (root == null || root.Name.LocalName != "sld" || !A(root, "g").Equals(slide.Id, StringComparison.OrdinalIgnoreCase)) continue;
                var shapeLists = root.Elements().Where(element => element.Name.LocalName == "shapeLst").ToArray();
                if (shapeLists.Length != 1) continue;
                var sources = shapeLists[0].Elements().ToArray();
                foreach (var interaction in sources.Where(element => element.Name.LocalName == "multiChoiceIntr"))
                {
                    var interactionId = A(interaction, "g");
                    if (!Guid.TryParseExact(interactionId, "D", out var parsed) || parsed == Guid.Empty
                        || sources.Count(element => A(element, "g").Equals(interactionId, StringComparison.OrdinalIgnoreCase)) != 1) continue;
                    var props = interaction.Elements().Where(element => element.Name.LocalName == "intrProps").ToArray();
                    var children = interaction.Elements().Where(element => element.Name.LocalName == "childLst").ToArray();
                    if (props.Length != 1 || children.Length != 1) continue;
                    var mode = A(props[0], "feedbk");
                    if (mode is not ("intr" or "choice")) continue;
                    var references = children[0].Elements().ToArray();
                    if (references.Length is < 2 or > 10 || references.Any(reference => reference.Name.LocalName != "g")) continue;

                    // A feedback id naming nothing on the slide is a stale reference (GetBananas names a deleted Correct layer):
                    // Storyline then shows no feedback for that result (round 36). One naming another element is refused.
                    var slideIds = root.DescendantsAndSelf().Select(element => A(element, "g")).Where(value => value.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    string Layer(string id) => Guid.TryParseExact(id, "D", out var layerGuid) && layerGuid == Guid.Empty ? ""
                        : feedback.Contains(slide.PartName + "\0" + id.ToLowerInvariant()) ? id : slideIds.Contains(id) ? "?" : "";
                    var choices = new List<StoryPreviewQuestionChoice>(); var closed = true;
                    for (var order = 0; order < references.Length; order++)
                    {
                        var id = references[order].Value.Trim();
                        var radios = sources.Where(element => A(element, "g").Equals(id, StringComparison.OrdinalIgnoreCase)).ToArray();
                        var score = radios.Length == 1 ? radios[0].Elements().Where(element => element.Name.LocalName == "scoreData").ToArray() : [];
                        var model = slide.Objects.FirstOrDefault(item => item.LayerId.Length == 0 && item.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                        if (radios.Length != 1 || radios[0].Name.LocalName != "radio" || !A(radios[0], "parentG").Equals(interactionId, StringComparison.OrdinalIgnoreCase)
                            || score.Length != 1 || A(score[0], "correct") is not ("true" or "false") || model == null) { closed = false; break; }
                        var choiceLayer = mode == "choice" ? Layer(A(score[0], "feedBkG")) : "";
                        if (choiceLayer == "?") { closed = false; break; }
                        var label = model.Text.Trim().Length > 0 ? model.Text.Trim() : $"Choice {order + 1}";
                        var (sound, play) = ChoiceClickPlay(radios[0]);
                        choices.Add(new StoryPreviewQuestionChoice(model.Id, label.Length > 120 ? label[..120] + "…" : label, order, A(score[0], "correct") == "true", choiceLayer,
                            sound, play));
                    }
                    if (!closed || choices.Count(choice => choice.IsCorrect) != 1) continue;
                    var correct = mode == "intr" ? Layer(A(props[0], "corFbG")) : "";
                    var incorrect = mode == "intr" ? Layer(A(props[0], "incFbG")) : "";
                    if (correct == "?" || incorrect == "?") continue;
                    var points = double.TryParse(A(props[0], "corPts"), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : 0;
                    var submit = SubmitActions(root, choices, numbers, booleans, texts);
                    var submits = QuestionSubmits(root, slide, interactionId);
                    result.Add(new StoryPreviewQuestion(slide.PartName, interactionId, A(interaction, "name"), choices.AsReadOnly(), mode == "choice", correct, incorrect, points, submit,
                        submits, SubmitJumps(slide, root, submits, submit), ResolvePreviewJumpDestination(slide, StoryPreviewClickJumpKind.Next, "")?.PartName ?? ""));
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException)
            {
                // An unclosed slide contributes no question.
            }
        }
        return result.AsReadOnly();
    }
}

public sealed partial class StoryProject
{
    // Round 94: the sound a choice radio's click plays, from its trigger list holding exactly one trigger: an enabled OnClick
    // Play media of a sound (actSubType "audio", <audio playG>) with no conditions, every other data child inert, and the
    // navigation pair absent or Storyline's user-trigger default (Unspecified, None). 120 in the corpus (the Jeopardy game
    // and Sample Quiz Module 2). The session plays it only when the sound is one of the slide's base media intervals.
    private static (string SoundId, string TriggerId) ChoiceClickPlay(XElement radio)
    {
        var lists = radio.Elements().Where(element => element.Name.LocalName == "trigLst").ToArray();
        if (lists.Length != 1 || lists[0].Elements().Count() != 1) return ("", "");
        var trigger = lists[0].Elements().Single(); var ns = radio.Name.Namespace;
        if (trigger.Name != ns + "trig" || !IsClosedNumberActionTriggerElement(trigger)) return ("", "");
        var children = trigger.Elements().ToArray();
        if (children.Any(child => child.Name.LocalName is not ("data" or "condLst"))
            || children.Count(child => child.Name.LocalName == "data") != 1
            || children.Any(child => child.Name.LocalName == "condLst" && (child.HasElements || child.HasAttributes))) return ("", "");
        var data = children.Single(child => child.Name.LocalName == "data");
        if (data.Attributes().Any(attribute => attribute.IsNamespaceDeclaration || attribute.Name.Namespace != XNamespace.None
                || attribute.Name.LocalName is not ("enabled" or "event" or "action" or "actSubType" or "NavigationIntent" or "NavigationState"))
            || A(data, "enabled") != "true" || A(data, "event") != "OnClick" || A(data, "action") != "playMedia" || A(data, "actSubType") != "audio"
            || !((data.Attribute("NavigationIntent")?.Value, data.Attribute("NavigationState")?.Value) is (null, null) or ("Unspecified", "None"))) return ("", "");
        var sound = "";
        foreach (var child in data.Elements().GroupBy(element => element.Name.LocalName))
        {
            if (child.Count() != 1 || child.Single().Name.Namespace != ns) return ("", "");
            var element = child.Single();
            if (child.Key == "audio")
            {
                if (element.HasElements || element.Attributes().Count() != 1 || element.Attribute("playG") is not { } play
                    || !Guid.TryParseExact(play.Value, "D", out var id) || id == Guid.Empty) return ("", "");
                sound = play.Value;
            }
            else if (child.Key == "other" ? !IsInertClickOperand(element, ns, false) : !IsInertClickDataChild(element, ns)) return ("", "");
        }
        return sound.Length == 0 ? ("", "") : (sound, A(trigger, "g"));
    }

    // The slide's OnClick Adjust variable triggers whose only condition is one of these choices being Selected, in source
    // order. The closed operand is checked on a copy without the condition.
    private static IReadOnlyList<StoryPreviewSubmitAction> SubmitActions(XElement root, IReadOnlyList<StoryPreviewQuestionChoice> choices,
        IReadOnlyDictionary<string, string> numbers, IReadOnlyDictionary<string, string> booleans, IReadOnlyDictionary<string, string> texts)
    {
        var result = new List<StoryPreviewSubmitAction>(); var ns = root.Name.Namespace;
        var triggerIds = root.Descendants().Where(element => element.Name.LocalName is "trig" or "elseTrigger"
                && !element.Ancestors().Any(ancestor => ancestor.Name.LocalName == "stateLst"))
            .Select(element => A(element, "g")).Where(id => id.Length > 0).ToArray();
        var triggers = root.Elements().Where(element => element.Name.LocalName == "trigLst").SelectMany(list => list.Elements()).ToArray();
        for (var order = 0; order < triggers.Length; order++)
        {
            var conditions = triggers[order].Elements().Where(element => element.Name.LocalName == "condLst").SelectMany(list => list.Elements()).ToArray();
            if (conditions.Length != 1 || conditions[0].Name.LocalName != "trigCond" || A(conditions[0], "dataType") != "state") continue;
            var states = conditions[0].Elements().ToArray();
            if (states.Length != 1 || states[0].Name.LocalName != "shapeState" || A(states[0], "op") != "eq" || A(states[0], "name") != "Selected") continue;
            var choice = choices.FirstOrDefault(item => item.ObjectId.Equals(A(states[0], "shapeG"), StringComparison.OrdinalIgnoreCase));
            if (choice == null) continue;
            var bare = new XElement(triggers[order]);
            foreach (var list in bare.Elements().Where(element => element.Name.LocalName == "condLst")) list.RemoveNodes();
            // frame actionG binds the trigger to the player action that fires it (the Submit button); it is that binding,
            // not an operand, so it is set aside for the closed-form check.
            foreach (var frame in bare.Descendants().Where(element => element.Name.LocalName == "frame")) frame.Attribute("actionG")?.Remove();
            StoryPreviewLayerStartAction? action = null;
            if (TryClosedStoredNumberAction(bare, ns, triggerIds, numbers, "OnClick", out var number))
                action = new StoryPreviewLayerStartAction(number.TriggerId, order, number.VariableName, number.Operation, number.Literal);
            else if (TryClosedStoredBooleanAction(bare, ns, triggerIds, booleans, "OnClick", out var flag))
                action = new StoryPreviewLayerStartAction(flag.TriggerId, order, flag.VariableName, BooleanValue: flag.Value);
            else if (TryClosedStoredTextCopy(bare, ns, triggerIds, texts, "OnClick", out var copy))
                action = new StoryPreviewLayerStartAction(copy.TriggerId, order, copy.TargetName, CopySourceVariableName: copy.SourceName);
            if (action != null) result.Add(new StoryPreviewSubmitAction(choice.ObjectId, action));
        }
        return result.AsReadOnly();
    }
}

public sealed partial class StoryProject
{
    private static readonly HashSet<string> SubmitInteractionAttributes = new(StringComparer.Ordinal) { "submitG" };
    private static readonly HashSet<string> LeftoverShowLayerAttributes = new(StringComparer.Ordinal) { "showG" };

    private static string[] SlideTriggerIds(XElement root) => root.Descendants().Where(element => element.Name.LocalName is "trig" or "elseTrigger"
            && !element.Ancestors().Any(ancestor => ancestor.Name.LocalName == "stateLst"))
        .Select(element => A(element, "g")).Where(id => id.Length > 0).ToArray();

    // Round 96: the closed triggers that submit this question (survey-r96.py: all 197 corpus submitInteraction triggers are
    // enabled, unconditional OnClick with actSubType "next" and an <interaction submitG>, in Storyline's native data
    // sequence). The slide's own is the player Submit (IsPlayerButtonTrigger); an object's is a custom Submit button on the
    // base slide. Its other data children must be inert, and its id unique on the slide. Storyline files its own player
    // Submit (type internalEdit) under group="next" in 98 of the 125, which the trigger panel uses to list it with Next.
    private static IReadOnlyList<StoryPreviewQuestionSubmit> QuestionSubmits(XElement root, StorySlide slide, string interactionId)
    {
        var result = new List<StoryPreviewQuestionSubmit>(); var ns = root.Name.Namespace; var ids = SlideTriggerIds(root);
        bool Closed(XElement trigger, bool player) => ids.Count(id => id.Equals(A(trigger, "g"), StringComparison.OrdinalIgnoreCase)) == 1
            && IsClosedSubmitTrigger(trigger, ns, interactionId) && (!player || IsPlayerButtonTrigger(trigger, trigger.Elements().First()));
        var slideTriggers = root.Elements().Where(element => element.Name.LocalName == "trigLst").SelectMany(list => list.Elements()).ToArray();
        for (var order = 0; order < slideTriggers.Length; order++)
            if (Closed(slideTriggers[order], player: true)) result.Add(new StoryPreviewQuestionSubmit(A(slideTriggers[order], "g"), "", "", order));
        foreach (var owner in root.Elements().Where(element => element.Name.LocalName == "shapeLst").SelectMany(list => list.Elements()))
        {
            var model = slide.Objects.FirstOrDefault(item => item.LayerId.Length == 0 && item.Id.Equals(A(owner, "g"), StringComparison.OrdinalIgnoreCase));
            if (model == null) continue;
            var triggers = owner.Elements().Where(element => element.Name.LocalName == "trigLst").SelectMany(list => list.Elements()).ToArray();
            for (var order = 0; order < triggers.Length; order++)
                if (Closed(triggers[order], player: false)) result.Add(new StoryPreviewQuestionSubmit(A(triggers[order], "g"), model.Id, model.Name, order));
        }
        return result.AsReadOnly();
    }

    private static bool IsClosedSubmitTrigger(XElement trigger, XNamespace ns, string interactionId)
    {
        if (trigger.Name != ns + "trig" || !Guid.TryParseExact(A(trigger, "g"), "D", out var id) || id == Guid.Empty
            || trigger.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration && (attribute.Name.Namespace != XNamespace.None
                || attribute.Name.LocalName is not ("g" or "verG" or "name" or "type" or "edit" or "group" or "copiedG")))
            || A(trigger, "type") is not ("user" or "internalEdit") || A(trigger, "name") is not ("SubmitInteraction" or "")
            || trigger.Attribute("edit") is { Value: not "all" } || trigger.Attribute("group") is { Value: not ("none" or "next") }
            || trigger.Attribute("copiedG") is { } copied && (!Guid.TryParseExact(copied.Value, "D", out var source) || source == Guid.Empty)) return false;
        var children = trigger.Elements().ToArray();
        if (children.Length != 2 || children[0].Name != ns + "data" || children[1].Name != ns + "condLst" || children[1].HasElements) return false;
        var data = children[0];
        if (data.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value))
            || data.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && (attribute.Name.Namespace != XNamespace.None || !NavigationDataAttributes.Contains(attribute.Name.LocalName)))
            || A(data, "enabled") != "true" || A(data, "event") != "OnClick" || A(data, "action") != "submitInteraction" || A(data, "actSubType") != "next"
            || data.Attribute("NavigationIntent") is { Value: not "Unspecified" } || data.Attribute("NavigationState") is { Value: not "None" }) return false;
        var dataChildren = data.Elements().ToArray();
        if (dataChildren.Any(element => element.Name.Namespace != ns) || !IsNativeDataSequence(dataChildren.Select(element => element.Name.LocalName))) return false;
        foreach (var child in dataChildren)
        {
            var inert = child.Name.LocalName switch
            {
                "interaction" => !child.HasElements && string.IsNullOrWhiteSpace(child.Value) && HasExactUnqualifiedAttributes(child, SubmitInteractionAttributes)
                    && A(child, "submitG").Equals(interactionId, StringComparison.OrdinalIgnoreCase),
                "other" => IsInertClickOperand(child, ns, allowBrowserOptions: true),
                "frame" => IsInertNavigationDataChild(child, ns),
                // A layer id left from an earlier Show layer action (the shootout games' and Sample Quiz Module 3's 30 Submit
                // buttons): Submit reads only its interaction. Read from the records, not checked in Storyline.
                "sldLayer" => IsInertClickDataChild(child, ns) || !child.HasElements && string.IsNullOrWhiteSpace(child.Value)
                    && HasExactUnqualifiedAttributes(child, LeftoverShowLayerAttributes) && Guid.TryParseExact(A(child, "showG"), "D", out _),
                _ => IsInertClickDataChild(child, ns)
            };
            if (!inert) return false;
        }
        return true;
    }

    // Round 96: the slide's Jump to slide triggers bound to the player Submit (frame actionG, SubmitBinding), which Storyline
    // runs with the other bound triggers in list order when Submit is pressed (the bananas game's 24 question slides jump
    // to its end slide when a counter reaches 5). Read from the records, not checked in Storyline. Each must be a closed
    // jump (TryClosedJumpTrigger) without object-state conditions; reading stops at the first bound trigger the preview
    // does not run (not one of the question's submit actions, its Submit or such a jump), since what follows may depend on it.
    private IReadOnlyList<StoryPreviewObjectClickJump> SubmitJumps(StorySlide slide, XElement root, IReadOnlyList<StoryPreviewQuestionSubmit> submits,
        IReadOnlyList<StoryPreviewSubmitAction> actions)
    {
        var player = submits.Where(item => item.ObjectId.Length == 0).ToArray(); var binding = SubmitBinding(root);
        if (player.Length != 1 || binding == null) return [];
        var ns = root.Name.Namespace; var ids = SlideTriggerIds(root); var result = new List<StoryPreviewObjectClickJump>();
        var modeled = actions.Select(item => item.Action.TriggerId).Append(player[0].TriggerId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var triggers = root.Elements().Where(element => element.Name.LocalName == "trigLst").SelectMany(list => list.Elements()).ToArray();
        for (var order = 0; order < triggers.Length; order++)
        {
            var data = triggers[order].Elements().FirstOrDefault(element => element.Name.LocalName == "data");
            if (data == null) break;
            if (FrameBinding(data) != binding || modeled.Contains(A(triggers[order], "g"))) continue;
            var bare = new XElement(triggers[order]);
            foreach (var frame in bare.Descendants().Where(element => element.Name.LocalName == "frame")) frame.Attribute("actionG")?.Remove();
            if (A(data, "action") != "jumpToSlide" || !TryClosedJumpTrigger(slide, bare, ns, ids, "OnClick", out var kind, out var destination, out var terms,
                    out var states, out var anyOf) || states.Count > 0 || destination.PartName == slide.PartName) break;
            result.Add(new StoryPreviewObjectClickJump(slide.PartName, "", kind, destination.PartName, destination.Name, A(triggers[order], "g"), order, terms, states, anyOf));
        }
        return result.AsReadOnly();
    }
}

public sealed partial class StoryPreviewSession
{
    private IReadOnlyList<StoryPreviewQuestion> _questions = [];
    private readonly Dictionary<string, string> _selectedChoices = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The choice submitted for each question on this visit (its radio is Selected); cleared on every visit.</summary>
    public IReadOnlyDictionary<string, string> SelectedChoices => _selectedChoices;

    /// <summary>The gradable multiple-choice questions of the current slide.</summary>
    public IReadOnlyList<StoryPreviewQuestion> Questions => _questions.Where(question => question.SlidePartName == _slides[_current].PartName).ToArray();

    private void InitializeQuestions(StoryProject project)
    {
        var questions = project.GetPreviewQuestions();
        _questions = questions.Count > 512 ? [] : questions;
    }

    /// <summary>
    /// Grades one submitted answer of a question on the current slide from its stored correctness, then shows the feedback
    /// layer Storyline names for that result (as <see cref="TryShowQuizFeedback"/> does), if any. Attempts, points and quiz
    /// results are not recorded. Refused (null, nothing changes) for an unknown question or choice, or while a feedback
    /// layer is visible.
    /// </summary>
    public StoryPreviewGrade? TrySubmitAnswer(string interactionId, string choiceObjectId)
    {
        ArgumentNullException.ThrowIfNull(interactionId); ArgumentNullException.ThrowIfNull(choiceObjectId);
        var question = Questions.FirstOrDefault(item => item.InteractionId.Equals(interactionId, StringComparison.OrdinalIgnoreCase));
        var choice = question?.Choices.FirstOrDefault(item => item.ObjectId.Equals(choiceObjectId, StringComparison.OrdinalIgnoreCase));
        var part = _slides[_current].PartName;
        if (question == null || choice == null || _visibleLayers.Any(id => _previewLayers[part + "\0" + id].IsQuizFeedback)) return null;
        // The chosen radio is Selected; the slide's submit actions conditioned on it run first, then the feedback appears.
        // Both commit together: a refused feedback layer restores the values.
        var before = (_numberValues, _booleanValues, _textValues);
        var numbers = new Dictionary<string, double>(_numberValues, StringComparer.OrdinalIgnoreCase);
        var booleans = new Dictionary<string, bool>(_booleanValues, StringComparer.OrdinalIgnoreCase);
        var texts = new Dictionary<string, string>(_textValues, StringComparer.OrdinalIgnoreCase);
        var submitted = new List<string>();
        // Round 96: the Submit-bound jumps run among the submit actions in list order; the first whose conditions hold on the
        // values at that point leaves the slide, and the bound triggers after it do not run.
        StoryPreviewObjectClickJump? taken = null;
        try
        {
            var steps = (question.SubmitActions ?? []).Where(item => item.ChoiceObjectId.Equals(choice.ObjectId, StringComparison.OrdinalIgnoreCase))
                .Select(item => (item.Action.Order, Action: (StoryPreviewLayerStartAction?)item.Action, Jump: (StoryPreviewObjectClickJump?)null))
                .Concat((question.SubmitJumps ?? []).Select(jump => (jump.Order, Action: (StoryPreviewLayerStartAction?)null, Jump: (StoryPreviewObjectClickJump?)jump)))
                .OrderBy(step => step.Order).ToArray();
            foreach (var step in steps)
            {
                if (step.Action != null) { submitted.Add(ApplyStartAction(step.Action, "the submitted answer", numbers, booleans, texts)); continue; }
                if (PreviewConditionsHold(step.Jump!.Conditions, step.Jump.StateConditions, step.Jump.AnyOf, numbers, booleans, texts, _ => "Normal")) { taken = step.Jump; break; }
            }
        }
        catch (InvalidOperationException) { return null; }
        // The Submit itself (grading, feedback) runs unless a jump listed before it left the slide.
        var player = (question.Submits ?? []).FirstOrDefault(item => item.ObjectId.Length == 0);
        var graded = taken == null || player != null && player.Order < taken.Order;
        _numberValues = ReadOnlyNumbers(numbers); _booleanValues = new System.Collections.ObjectModel.ReadOnlyDictionary<string, bool>(booleans);
        _textValues = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(texts);
        // Round 89: the slide's "when variable changes" Change state actions for the submitted answer's changes; undone with
        // the values when the feedback layer is refused.
        var statesBefore = new Dictionary<string, string>(_objectStates, StringComparer.Ordinal); var lastRecorded = _variableChangeResults.LastOrDefault();
        RunVariableChangeStateChanges(before.Item1, before.Item2, before.Item3);
        var layerId = question.FeedbackByChoice ? choice.FeedbackLayerId : choice.IsCorrect ? question.CorrectLayerId : question.IncorrectLayerId;
        StoryPreviewLayerChange? shown = null;
        if (graded && layerId.Length > 0 && (shown = TryShowQuizFeedback(layerId)) == null)
        {
            (_numberValues, _booleanValues, _textValues) = before;
            _objectStates.Clear(); foreach (var pair in statesBefore) _objectStates[pair.Key] = pair.Value;
            if (_variableChangeResults.LastOrDefault() is { } added && !ReferenceEquals(added, lastRecorded)) _variableChangeResults.RemoveAt(_variableChangeResults.Count - 1);
            return null;
        }
        _selectedChoices[question.InteractionId] = choice.ObjectId;
        if (taken != null)
        {
            // Round 96: the jump runs last, after the values are committed, so the destination's start actions see them.
            NavigateTo(_projectSlides.Single(item => item.PartName == taken.DestinationSlidePartName));
            return new StoryPreviewGrade(question.InteractionId, choice.ObjectId, choice.Label, choice.IsCorrect, shown, submitted.AsReadOnly(), null, taken);
        }
        // Round 98: a submitted result with no feedback layer goes on to the next slide of the scene, as Storyline does (the
        // bananas game's correct answers, whose Correct reference names a deleted layer). No next slide: the preview stays.
        if (graded && layerId.Length == 0 && question.NextSlidePartName.Length > 0)
        {
            var next = _projectSlides.Single(item => item.PartName == question.NextSlidePartName);
            NavigateTo(next);
            return new StoryPreviewGrade(question.InteractionId, choice.ObjectId, choice.Label, choice.IsCorrect, null, submitted.AsReadOnly(), AdvancedToSlideName: next.Name);
        }
        // Round 94: the chosen radio's own click plays its sound from the start, now (the preview's clock at the answer).
        var played = PlayBaseSound(question.SlidePartName, choice.PlaysSoundId);
        return new StoryPreviewGrade(question.InteractionId, choice.ObjectId, choice.Label, choice.IsCorrect, shown, submitted.AsReadOnly(), played);
    }
}
