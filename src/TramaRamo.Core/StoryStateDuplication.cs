using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private sealed record StateDuplicationTarget(PartDocument Part, LexicalXml Xml, XElement State, string Name, string[] OwnedIds);

    private StateDuplicationTarget ResolveStateDuplicationTarget(StoryObject item, string stateName)
    {
        ArgumentNullException.ThrowIfNull(item); ArgumentNullException.ThrowIfNull(stateName);
        var rootTarget = StateRootTarget(item, stateName);
        var initial = InitialStateTarget([item]);
        var owner = initial.Nodes.Single();
        if (owner.Name.LocalName != "btn") throw new NotSupportedException("Stored-state duplication currently supports mapped buttons.");
        var states = owner.Elements().Single(element => element.Name.LocalName == "stateLst").Elements()
            .Where(state => A(state, "name").Equals(rootTarget.Name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (states.Length != 1 || states[0].Attribute("name") == null)
            throw new NotSupportedException("The selected stored state is ambiguous.");
        var state = states[0];
        if (state.DescendantsAndSelf().Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
            && attribute.Name.Namespace != XNamespace.None && attribute.Name.LocalName is "g" or "verG" && attribute.Value.Length > 0))
            throw new NotSupportedException("The selected state contains a qualified source identity whose ownership is not mapped.");
        var declarations = state.DescendantsAndSelf().Attributes()
            .Where(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.Namespace == XNamespace.None
                && attribute.Name.LocalName is "g" or "verG" && attribute.Value.Length > 0 && !IsEmptySourceId(attribute.Value))
            .Select(attribute => attribute.Value).ToArray();
        var ownedIds = declarations.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (ownedIds.Length != declarations.Length || ownedIds.Length < 2
            || !ownedIds.Contains(A(state, "g"), StringComparer.OrdinalIgnoreCase)
            || !ownedIds.Contains(A(state, "defG"), StringComparer.OrdinalIgnoreCase))
            throw new NotSupportedException("The selected state does not have a closed, unique owned identity set.");
        foreach (var attribute in state.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
        {
            var exactOwned = ownedIds.Contains(attribute.Value, StringComparer.OrdinalIgnoreCase);
            if (exactOwned && attribute.Name.LocalName is "assetG" or "layoutG" or "masterG" or "styleG" or "fontG" or "themeG")
                throw new NotSupportedException("A state-owned identity is also used as a shared resource identity. Duplication is blocked to preserve ownership.");
            if (!exactOwned && ownedIds.Any(id => ContainsSourceReference(attribute.Value, id)))
                throw new NotSupportedException("The state contains an encoded source-identity reference that cannot be rewritten safely.");
        }
        if (state.DescendantNodes().OfType<XText>().Any(text => ownedIds.Any(id => ContainsSourceReference(text.Value, id))))
            throw new NotSupportedException("The state contains an embedded source-identity reference that cannot be rewritten safely.");
        return new(initial.Part, initial.Xml, state, rootTarget.Name, ownedIds);
    }

    public IReadOnlyList<string> GetDuplicableStateNames(StoryObject? item)
    {
        if (item == null) return [];
        return item.StateNames.Where(name =>
        {
            try { _ = ResolveStateDuplicationTarget(item, name); return true; }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
        }).ToArray();
    }

    public bool CanDuplicateObjectState(StoryObject? item, string? stateName)
    {
        if (item == null || stateName == null) return false;
        try { _ = ResolveStateDuplicationTarget(item, stateName); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>Clones one complete mapped state block under a custom name, replacing every state-owned identity and retaining shared resources.</summary>
    public string DuplicateObjectState(StoryObject item, string stateName, string newName)
    {
        var target = ResolveStateDuplicationTarget(item, stateName);
        var value = ValidateCustomStateName(newName);
        var stateList = target.State.Parent!;
        if (stateList.Elements().Any(state => A(state, "name").Trim().Equals(value, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Another state already uses that name.");

        var reserved = _entrySizes.Keys.Where(IsXmlPart).SelectMany(name => GetPart(name).Current(_edits).Descendants().Attributes())
            .Select(attribute => attribute.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string NewId() { string id; do { id = Guid.NewGuid().ToString(); } while (!reserved.Add(id)); return id; }
        var mapping = target.OwnedIds.ToDictionary(id => id, _ => NewId(), StringComparer.OrdinalIgnoreCase);
        var patches = new List<TextPatch> { target.Xml.Attribute(target.State, "name", value) };
        foreach (var attribute in target.State.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
        {
            if (mapping.TryGetValue(attribute.Value, out var mapped))
            {
                if (attribute.Name.LocalName is "assetG" or "layoutG" or "masterG" or "styleG" or "fontG" or "themeG")
                    throw new NotSupportedException("A state-owned identity is also used as a shared resource identity. Duplication is blocked to preserve ownership.");
                patches.Add(target.Xml.Attribute(attribute, mapped));
            }
            else if (target.OwnedIds.Any(id => ContainsSourceReference(attribute.Value, id)))
                throw new NotSupportedException("The state contains an encoded source-identity reference that cannot be rewritten safely.");
        }
        if (target.State.DescendantNodes().OfType<XText>().Any(text => target.OwnedIds.Any(id => ContainsSourceReference(text.Value, id))))
            throw new NotSupportedException("The state contains an embedded source-identity reference that cannot be rewritten safely.");

        var span = target.Xml.Spans[target.Xml.Index(target.State)];
        var localPatches = patches.Select(patch => new TextPatch(patch.Start - span.Start, patch.Length, patch.Replacement));
        var clone = LexicalXml.Apply(target.Xml.RawElement(target.State), localPatches);
        var text = LexicalXml.Apply(target.Xml.Text, [new TextPatch(span.End, 0, clone)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
        return value;
    }
}
