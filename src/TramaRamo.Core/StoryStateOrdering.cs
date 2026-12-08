using System.Xml.Linq;

namespace TramaRamo.Core;

public enum StoryStateOrder { Earlier, Later }

public sealed partial class StoryProject
{
    private (PartDocument Part, LexicalXml Xml, XElement[] States, int Index) StateOrderingTarget(StoryObject item, string stateName)
    {
        ArgumentNullException.ThrowIfNull(item); ArgumentNullException.ThrowIfNull(stateName);
        var initial = InitialStateTarget([item]);
        if (initial.Nodes.Length != 1) throw new NotSupportedException("Choose one mapped stateful control.");
        var list = initial.Nodes[0].Elements().Single(e => e.Name.LocalName == "stateLst");
        var states = list.Elements().ToArray();
        if (states.Length < 2 || !A(states[0], "name").Equals("Normal", StringComparison.OrdinalIgnoreCase)
            || states.Any(state => state.Attributes().Any(a => a.Name.LocalName is "zOrder" or "index" or "order")))
            throw new NotSupportedException("This state list has no safely reorderable native block sequence.");
        var index = Array.FindIndex(states, state => A(state, "name").Equals(stateName.Trim(), StringComparison.OrdinalIgnoreCase));
        if (index < 1) throw new NotSupportedException("Normal remains the first editable state; choose another existing state.");
        return (initial.Part, initial.Xml, states, index);
    }

    public IReadOnlyList<string> GetReorderableStateNames(StoryObject? item)
    {
        if (item == null) return [];
        try
        {
            var initial = InitialStateTarget([item]);
            if (initial.Nodes.Length != 1) return [];
            var states = initial.Nodes[0].Elements().Single(e => e.Name.LocalName == "stateLst").Elements().ToArray();
            if (states.Length < 2 || !A(states[0], "name").Equals("Normal", StringComparison.OrdinalIgnoreCase)
                || states.Any(state => state.Attributes().Any(a => a.Name.LocalName is "zOrder" or "index" or "order"))) return [];
            return states.Skip(1).Select(state => A(state, "name")).ToArray();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return []; }
    }

    public bool CanReorderObjectState(StoryObject? item, string? stateName, StoryStateOrder direction)
    {
        if (item == null || stateName == null || !Enum.IsDefined(direction)) return false;
        try
        {
            var target = StateOrderingTarget(item, stateName);
            return direction == StoryStateOrder.Earlier ? target.Index > 1 : target.Index < target.States.Length - 1;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>Moves one complete existing native state block without rewriting its identity, artwork or references.</summary>
    public void ReorderObjectState(StoryObject item, string stateName, StoryStateOrder direction)
    {
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        var target = StateOrderingTarget(item, stateName);
        var index = target.Index + (direction == StoryStateOrder.Earlier ? -1 : 1);
        if (index < 1 || index >= target.States.Length) throw new ArgumentOutOfRangeException(nameof(direction), "The state is already at that end of the supported list.");
        var ordered = target.States.ToList(); var state = ordered[target.Index]; ordered.RemoveAt(target.Index); ordered.Insert(index, state);
        var text = LexicalXml.Apply(target.Xml.Text, CourseOrderPatches(target.Xml, target.States, ordered.ToArray()));
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }
}
