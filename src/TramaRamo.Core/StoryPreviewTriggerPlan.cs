using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    /// <summary>
    /// Projects only enabled unconditional base-slide OnEnd relative actions
    /// from a wholly closed direct trigger list. No source bytes are changed.
    /// </summary>
    public IReadOnlyList<StoryPreviewRelativeRule> GetPreviewRelativeTriggerPlan()
    {
        var result = new List<StoryPreviewRelativeRule>();
        foreach (var slide in Slides)
        {
            try
            {
                var target = ResolveSlideTriggerOrdering(slide, minimumTriggers: 0);
                foreach (var trigger in target.Triggers.Select((element, index) => (element, index)))
                {
                    var data = Child(trigger.element, "data")!;
                    if (!A(data, "enabled").Equals("true", StringComparison.OrdinalIgnoreCase)
                        || A(data, "event") != "OnEnd" || A(data, "action") != "jumpToSlide") continue;
                    var action = A(data, "actSubType") switch
                    {
                        "next" => StoryPreviewRelativeAction.Next,
                        "prev" => StoryPreviewRelativeAction.Previous,
                        _ => (StoryPreviewRelativeAction?)null
                    };
                    if (action != null) result.Add(new StoryPreviewRelativeRule(slide.PartName, action.Value, A(trigger.element, "g"), trigger.index));
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException)
            {
                // One unclosed slide remains inspectable but contributes no executable plan.
            }
        }
        return result;
    }

    /// <summary>
    /// Projects only exact mapped Number-comparison conditions (one, an AND group, or (round 72) an OR group, with an optional Else jump) on
    /// enabled base-slide OnEnd relative navigation actions. The detached rules
    /// remain unexecuted until an explicit preview consumer evaluates them.
    /// </summary>
    public IReadOnlyList<StoryPreviewNumberEqualsRelativeRule> GetPreviewNumberEqualsRelativeTriggerPlan()
    {
        var result = new List<StoryPreviewNumberEqualsRelativeRule>();
        foreach (var slide in Slides)
        {
            try
            {
                // One rule per trigger: its first condition, plus the rest as AND terms (round 71).
                // Round 79: layer timeline-end triggers are not part of this base-slide plan.
                foreach (var group in ResolveNumberEqualsConditions(slide).Where(target => !target.Item.IsOnLayer).GroupBy(target => target.Trigger))
                {
                    var target = group.First();
                    var data = Child(target.Trigger, "data")!;
                    if (A(data, "enabled") != "true" || A(data, "event") != "OnEnd" || A(data, "action") != "jumpToSlide") continue;
                    var action = A(data, "actSubType") switch
                    {
                        "next" => StoryPreviewRelativeAction.Next,
                        "prev" => StoryPreviewRelativeAction.Previous,
                        _ => (StoryPreviewRelativeAction?)null
                    };
                    // Round 72: an OR group is eligible when any condition holds; an Else jump to the next or previous slide
                    // runs when the conditions are false. A trigger whose Else jumps to a named slide contributes no rule,
                    // because this relative-navigation preview cannot take that jump.
                    StoryPreviewRelativeAction? elseAction = null;
                    if (FindElseBranch(target.Trigger) is { } branch)
                    {
                        elseAction = A(Child(branch, "data"), "actSubType") switch
                        {
                            "next" => StoryPreviewRelativeAction.Next,
                            "prev" => StoryPreviewRelativeAction.Previous,
                            _ => null
                        };
                        if (elseAction == null) continue;
                    }
                    if (action != null) result.Add(new(slide.PartName, action.Value, target.Item.VariableName,
                        target.Item.Literal, target.Item.TriggerId, target.Trigger.ElementsBeforeSelf().Count(), target.Item.Operator,
                        group.Count() > 1 ? group.Skip(1).Select(term => new StoryPreviewNumberConditionTerm(term.Item.VariableName, term.Item.Operator, term.Item.Literal, term.Item.TrueFalseValue, term.Item.TextOperator, term.Item.TextValue, term.Item.OtherVariableName)).ToArray() : null,
                        target.Item.GroupJoin == StoryConditionJoin.Or, elseAction, target.Item.TrueFalseValue, target.Item.TextOperator, target.Item.TextValue, target.Item.OtherVariableName));
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                       or InvalidDataException or IOException or System.Xml.XmlException)
            {
                // An unclosed slide contributes no executable conditional plan.
            }
        }
        return result.AsReadOnly();
    }
}
