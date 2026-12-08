using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>
/// A Text Entry box whose stored trigger sets a Text variable to what the learner typed when the box loses focus. In
/// the readable corpus every Text Adjust variable with <c>useVar="false"</c> (8 of 8) is this trigger: a
/// <c>textEntryTrig</c> (<c>type="internalEdit"</c>) on <c>OnLostFocus</c>, <c>op="ass"</c> with an empty
/// <c>varVal1</c>. None sets a fixed text. <see cref="VariableId"/> comes from the trigger, which may differ from the
/// variable the box was created with (<c>createVarG</c>; the shootout courses point it at Username).
/// </summary>
public sealed record StoryPreviewTextEntryBinding(
    string SlidePartName,
    string ObjectId,
    string ObjectName,
    string VariableId,
    string VariableName,
    int MaxLength,
    string TriggerId);

/// <summary>One transient Text change made in the preview, such as a Text Entry box losing focus.</summary>
public sealed record StoryPreviewTextChange(long Sequence, string SlidePartName, string ObjectId, string VariableName,
    string PreviousValue, string Value, string RuleId, int RuleOrder = 0, string SourceVariableName = "");

/// <summary>
/// A read-only candidate for one native object click Text copy: Set <see cref="TargetVariableName"/> to the current value of
/// <see cref="SourceVariableName"/>. In the readable corpus the 3 base-slide copies (shootout, shootout - SL2 Backup, Module 3)
/// copy TextEntry into Username.
/// </summary>
public sealed record StoryPreviewStoredTextCopyCandidate(
    string SlidePartName,
    string SlideId,
    string ObjectId,
    string ObjectName,
    string Event,
    string TargetVariableId,
    string TargetVariableName,
    string SourceVariableId,
    string SourceVariableName,
    string TriggerId,
    int Order);

public sealed partial class StoryProject
{
    /// <summary>Text copies on <c>OnClick</c> of the same click owners the Number and True/False candidates use, in source order.</summary>
    public IReadOnlyList<StoryPreviewStoredTextCopyCandidate> GetPreviewObjectTextCopyCandidates() =>
        ClosedObjectClickOwners().SelectMany(owner => owner.Actions).Where(action => action.Copy != null).Select(action =>
        {
            var item = action.Item; var copy = action.Copy!.Value;
            return new StoryPreviewStoredTextCopyCandidate(item.Slide.PartName, item.Slide.Id, item.Owner.Id, item.Owner.Name, "OnClick",
                copy.TargetId, copy.TargetName, copy.SourceId, copy.SourceName, copy.TriggerId, item.Order);
        }).ToList().AsReadOnly();

    /// <summary>
    /// Round 58: Text copies on a base slide's own OnStart triggers ("Set Text variable to another one's value when the
    /// timeline starts"), in the same closed native form as the click copies, in source order. ObjectId and ObjectName are empty.
    /// </summary>
    public IReadOnlyList<StoryPreviewStoredTextCopyCandidate> GetPreviewSlideStartTextCopyCandidates()
    {
        var result = new List<StoryPreviewStoredTextCopyCandidate>();
        var texts = ClosedStoredVariables(IsTextVariableType);
        if (texts.Count < 2) return result.AsReadOnly();
        foreach (var item in StoredSlideTriggers())
            if (TryClosedStoredTextCopy(item.Trigger, item.Namespace, item.TriggerIds, texts, "OnStart", out var copy))
                result.Add(new StoryPreviewStoredTextCopyCandidate(item.Slide.PartName, item.Slide.Id, "", "", "OnStart",
                    copy.TargetId, copy.TargetName, copy.SourceId, copy.SourceName, copy.TriggerId, item.Order));
        return result.AsReadOnly();
    }

    internal static bool IsTextVariableType(string? dataType) =>
        dataType is not null && (dataType.Equals("text", StringComparison.OrdinalIgnoreCase) || dataType.Equals("string", StringComparison.OrdinalIgnoreCase));

    private static readonly HashSet<string> TextEntryOtherAttributes = new(StringComparer.Ordinal)
    {
        "open", "email", "js", "varG", "op", "varVal1", "useVar", "dblVal", "boolVal", "time", "cuePoint"
    };

    /// <summary>
    /// The Text Entry boxes on base slides (top-level, not inherited, single-line text) whose one trigger is Storyline's
    /// native lost-focus Text binding to a readable user Text variable, in slide then source order. Nothing changes.
    /// </summary>
    public IReadOnlyList<StoryPreviewTextEntryBinding> GetPreviewTextEntryBindings()
    {
        var result = new List<StoryPreviewTextEntryBinding>();
        var variables = ClosedStoredVariables(IsTextVariableType);
        if (variables.Count == 0) return result.AsReadOnly();
        foreach (var slide in Slides)
        {
            try
            {
                var root = GetPart(slide.PartName).Current(_edits).Root;
                if (root == null || root.Name.LocalName != "sld" || !A(root, "g").Equals(slide.Id, StringComparison.OrdinalIgnoreCase)) continue;
                var shapeLists = root.Elements().Where(element => element.Name.LocalName == "shapeLst").ToArray();
                if (shapeLists.Length != 1) continue;
                var ns = root.Name.Namespace;
                var triggerIds = root.Descendants().Where(element => element.Name.LocalName is "trig" or "elseTrigger" or "textEntryTrig")
                    .Select(element => A(element, "g")).Where(id => id.Length > 0).ToArray();
                foreach (var owner in shapeLists[0].Elements().Where(element => element.Name.LocalName is "textEntry" or "intrTextEntryBox"))
                {
                    var ownerId = A(owner, "g");
                    if (owner.Name.Namespace != ns || !Guid.TryParseExact(ownerId, "D", out var parsed) || parsed == Guid.Empty
                        || A(owner, "multi") != "false" || A(owner, "numeric") != "false" || A(owner, "initState") is not ("" or "Normal")
                        || !int.TryParse(A(owner, "maxLength"), out var maxLength) || maxLength is < 0 or > 100000) continue;
                    var models = slide.Objects.Where(item => item.LayerId.Length == 0 && !item.IsInherited && item.PartName == slide.PartName
                        && item.Id.Equals(ownerId, StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (models.Length != 1 || models[0].Kind != owner.Name.LocalName) continue;
                    var lists = owner.Elements().Where(element => element.Name.LocalName == "trigLst").ToArray();
                    if (lists.Length != 1 || lists[0].Elements().Count() != 1) continue;
                    var trigger = lists[0].Elements().Single();
                    if (!TryClosedTextEntryTrigger(trigger, ns, ownerId, triggerIds, variables, out var variableId, out var variableName)) continue;
                    result.Add(new StoryPreviewTextEntryBinding(slide.PartName, models[0].Id, models[0].Name, variableId, variableName,
                        maxLength, A(trigger, "g")));
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException)
            {
                // An unclosed slide contributes no binding.
            }
        }
        return result.AsReadOnly();
    }

    // Storyline's native lost-focus binding, exactly as all 8 corpus records write it (the optional useRandom="false",
    // randomMin="0" and randomMax="0" appear in one course).
    private static bool TryClosedTextEntryTrigger(XElement trigger, XNamespace ns, string ownerId, IReadOnlyList<string> triggerIds,
        IReadOnlyDictionary<string, string> variables, out string variableId, out string variableName)
    {
        variableId = ""; variableName = "";
        var id = A(trigger, "g");
        if (trigger.Name != ns + "textEntryTrig" || !Guid.TryParseExact(id, "D", out var parsed) || parsed == Guid.Empty
            || triggerIds.Count(item => item.Equals(id, StringComparison.OrdinalIgnoreCase)) != 1
            || trigger.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration && (attribute.Name.Namespace != XNamespace.None
                || attribute.Name.LocalName is not ("g" or "verG" or "name" or "type" or "edit" or "group" or "copiedG")))
            || A(trigger, "type") != "internalEdit" || A(trigger, "edit") != "variablename, keypresskeys" || A(trigger, "group") != "none"
            || !A(trigger, "name").Equals(ownerId, StringComparison.OrdinalIgnoreCase)
            || !A(trigger, "copiedG").Equals(ownerId, StringComparison.OrdinalIgnoreCase)) return false;
        var children = trigger.Elements().ToArray();
        if (children.Length != 2 || children[0].Name != ns + "data" || children[1].Name != ns + "condLst" || children[1].HasElements
            || children[1].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)) return false;
        var data = children[0];
        // Older saves (shootout - SL2 Backup) omit the NavigationIntent/NavigationState pair.
        var navigation = data.Attribute("NavigationIntent") != null || data.Attribute("NavigationState") != null;
        if (!HasExactUnqualifiedAttributes(data, navigation ? StoredNumberDataAttributes : NativeNumberDataAttributes)
            || A(data, "enabled") != "true" || A(data, "event") != "OnLostFocus" || A(data, "action") != "adjustVar" || A(data, "actSubType") != "next"
            || navigation && (A(data, "NavigationIntent") != "Unspecified" || A(data, "NavigationState") != "None")) return false;
        var dataChildren = data.Elements().ToArray();
        if (!dataChildren.Select(element => element.Name.LocalName).SequenceEqual(NativeTriggerDataChildren)
            || dataChildren.Any(element => element.Name.Namespace != ns)
            || dataChildren.Where(element => element.Name.LocalName != "other").Any(element => !IsInertNativeDataChild(element, ns))) return false;
        var other = dataChildren.Single(element => element.Name.LocalName == "other");
        var random = other.Attribute("useRandom") != null;
        var names = random ? new HashSet<string>(TextEntryOtherAttributes) { "useRandom", "randomMin", "randomMax" } : TextEntryOtherAttributes;
        if (other.HasElements || !HasExactUnqualifiedAttributes(other, names)
            || A(other, "open") != "" || A(other, "email") != "" || A(other, "js") != "" || A(other, "op") != "ass" || A(other, "varVal1") != ""
            || A(other, "useVar") != "false" || A(other, "dblVal") != "0" || A(other, "boolVal") != "" || A(other, "time") != "PT0S"
            || A(other, "cuePoint") != "0"
            || random && (A(other, "useRandom") != "false" || A(other, "randomMin") != "0" || A(other, "randomMax") != "0")) return false;
        if (!variables.TryGetValue(A(other, "varG"), out var name)) return false;
        variableId = A(other, "varG"); variableName = name;
        return true;
    }
}

public sealed partial class StoryPreviewSession
{
    private IReadOnlyList<StoryPreviewTextEntryBinding> _textEntryBindings = [];
    private IReadOnlyList<StoryPreviewStoredTextCopyCandidate> _storedObjectTextCopies = [];

    /// <summary>The stored object click Text copies the preview runs.</summary>
    public int StoredObjectTextCopyCount => _storedObjectTextCopies.Count;
    private IReadOnlyList<StoryPreviewStoredTextCopyCandidate> _storedSlideStartTextCopies = [];

    /// <summary>The closed stored slide-owned OnStart Text copies captured with this session (round 58).</summary>
    public int StoredSlideStartTextCopyCount => _storedSlideStartTextCopies.Count;
    private IReadOnlyDictionary<string, string> _textValues = new Dictionary<string, string>();
    private long _textChangeSequence;

    /// <summary>Transient values of the mapped user Text variables, from their stored defaults.</summary>
    public IReadOnlyDictionary<string, string> TextValues => _textValues;

    /// <summary>The Text Entry boxes whose lost-focus binding the preview runs.</summary>
    public IReadOnlyList<StoryPreviewTextEntryBinding> TextEntryBindings => _textEntryBindings;

    private void InitializeTextEntries(StoryProject project)
    {
        var bindings = project.GetPreviewTextEntryBindings();
        _textEntryBindings = bindings.Count > 128 ? [] : bindings;
        var copies = project.GetPreviewObjectTextCopyCandidates();
        _storedObjectTextCopies = copies.Count > 128 ? [] : copies;
        var startCopies = project.GetPreviewSlideStartTextCopyCandidates();
        _storedSlideStartTextCopies = startCopies.Count > 128 ? [] : startCopies;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var variable in project.Variables)
        {
            if (!StoryProject.IsTextVariableType(variable.DataType) || !variable.Kind.Equals("user", StringComparison.OrdinalIgnoreCase)
                || !project.CanReadVariableDefault(variable.Name)) continue;
            if (!values.TryAdd(variable.Name, variable.Value))
                throw new InvalidOperationException("Mapped preview Text variables must have distinct names.");
        }
        _textValues = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(values);
    }

    /// <summary>
    /// Runs one Text Entry box's lost-focus binding: sets its Text variable to <paramref name="text"/> in transient
    /// state. The box must be bound, on the current slide, visible and active at the playhead, and the text must fit its
    /// maximum length (0 means none) and be one line. Rejection returns null and changes nothing; the project never changes.
    /// </summary>
    public StoryPreviewTextChange? TryCommitTextEntry(StoryObject target, string text)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(text);
        var slide = _projectSlides[_current];
        var binding = _textEntryBindings.FirstOrDefault(item => item.SlidePartName == slide.PartName
            && item.ObjectId.Equals(target.Id, StringComparison.OrdinalIgnoreCase));
        if (binding == null || target.ProjectIdentity != _projectIdentity || target.PartName != slide.PartName || target.LayerId.Length != 0
            || target.IsInherited || !target.IsVisible || _textChangeSequence == long.MaxValue
            || text.Length > (binding.MaxLength == 0 ? 100000 : binding.MaxLength) || text.IndexOfAny(['\r', '\n']) >= 0
            || !_textValues.TryGetValue(binding.VariableName, out var previous)) return null;
        var start = Math.Max(0, target.StartMs); var end = start + Math.Max(0, target.DurationMs);
        if (!double.IsFinite(end) || _elapsed < start || _elapsed > end) return null;
        var values = new Dictionary<string, string>(_textValues, StringComparer.OrdinalIgnoreCase) { [binding.VariableName] = text };
        _textValues = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(values);
        return new StoryPreviewTextChange(++_textChangeSequence, slide.PartName, binding.ObjectId, binding.VariableName, previous, text, binding.TriggerId);
    }
}
