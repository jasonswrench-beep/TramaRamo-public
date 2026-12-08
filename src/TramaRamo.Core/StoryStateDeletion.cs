using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private (PartDocument Part, LexicalXml Xml, XElement State, string Name, string[] OwnedIds) StateDeletionTarget(StoryObject item, string stateName)
    {
        ArgumentNullException.ThrowIfNull(item); ArgumentNullException.ThrowIfNull(stateName);
        var rootTarget = StateRootTarget(item, stateName);
        var initial = InitialStateTarget([item]);
        var owner = initial.Nodes.Single();
        if (owner.Name.LocalName != "btn") throw new NotSupportedException("Stored-state deletion currently supports mapped buttons.");
        var name = rootTarget.Name;
        if (name.Equals("Normal", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Normal remains the required base state and cannot be deleted.");
        var current = A(owner, "initState"); if (current.Length == 0) current = "Normal";
        if (current.Equals(name, StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Choose another initial state before deleting this state.");
        var list = owner.Elements().Single(element => element.Name.LocalName == "stateLst");
        var states = list.Elements().Where(state => A(state, "name").Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (states.Length != 1) throw new NotSupportedException("The selected stored state is ambiguous.");
        var state = states[0];
        var ownedIds = state.DescendantsAndSelf().Attributes()
            .Where(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.Namespace == XNamespace.None
                && attribute.Name.LocalName is "g" or "verG" && attribute.Value.Length > 0 && !IsEmptySourceId(attribute.Value))
            .Select(attribute => attribute.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (ownedIds.Length < 2 || !ownedIds.Contains(A(state, "g"), StringComparer.OrdinalIgnoreCase)
            || !ownedIds.Contains(A(state, "defG"), StringComparer.OrdinalIgnoreCase))
            throw new NotSupportedException("The selected state does not have a closed owned identity set.");
        return (initial.Part, initial.Xml, state, name, ownedIds);
    }

    public IReadOnlyList<string> GetDeletableStateNames(StoryObject? item)
    {
        if (item == null) return [];
        try
        {
            return item.StateNames.Where(name => !name.Equals("Normal", StringComparison.OrdinalIgnoreCase))
                .Where(name => { try { _ = StateDeletionTarget(item, name); return true; } catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; } })
                .ToArray();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return []; }
    }

    public bool CanDeleteObjectState(StoryObject? item, string? stateName)
    {
        if (item == null || stateName == null) return false;
        try { _ = StateDeletionTarget(item, stateName); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>Removes one complete non-Normal stored-state block when no surviving package XML references its name or owned identities.</summary>
    public void DeleteObjectState(StoryObject item, string stateName)
    {
        var target = StateDeletionTarget(item, stateName);
        var result = LexicalXml.Apply(target.Xml.Text, [target.Xml.RemoveElement(target.State)]);
        foreach (var partName in _entrySizes.Keys.Where(IsXmlPart).ToArray())
        {
            var xml = partName == target.Part.Name ? LexicalXml.Parse(result) : GetPart(partName).Current(_edits);
            if (xml.Root!.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration)
                    .Any(attribute => target.OwnedIds.Any(id => ContainsSourceReference(attribute.Value, id))
                        || attribute.Value.Contains(target.Name, StringComparison.OrdinalIgnoreCase))
                || xml.DescendantNodes().OfType<XText>().Any(text => target.OwnedIds.Any(id => ContainsSourceReference(text.Value, id))
                    || text.Value.Contains(target.Name, StringComparison.OrdinalIgnoreCase)))
                throw new NotSupportedException("This state is still referenced elsewhere in the project. Its source and Undo history are preserved.");
        }
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(result) }, new Dictionary<string, byte[]>(), []);
    }
}
