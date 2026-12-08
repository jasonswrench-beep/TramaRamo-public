using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private static readonly HashSet<string> PredefinedStateNames = new(StringComparer.OrdinalIgnoreCase)
    { "Normal", "Down", "Hover", "Visited", "Selected", "Disabled", "Drag Over", "Drop Correct", "Drop Incorrect", "Hidden" };

    private (PartDocument Part, LexicalXml Xml, XElement Owner, XElement State, string Name) StateRenameTarget(StoryObject item, string stateName)
    {
        ArgumentNullException.ThrowIfNull(item); ArgumentNullException.ThrowIfNull(stateName);
        var rootTarget = StateRootTarget(item, stateName);
        var initial = InitialStateTarget([item]);
        var owner = initial.Nodes.Single();
        if (owner.Name.LocalName != "btn") throw new NotSupportedException("Stored-state rename currently supports mapped buttons.");
        var name = rootTarget.Name;
        if (PredefinedStateNames.Contains(name))
            throw new NotSupportedException("Built-in state names are preserved so their automatic behavior remains intact.");
        var states = owner.Elements().Single(element => element.Name.LocalName == "stateLst").Elements()
            .Where(state => A(state, "name").Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (states.Length != 1 || states[0].Attribute("name") == null)
            throw new NotSupportedException("The selected custom state name is ambiguous.");
        return (initial.Part, initial.Xml, owner, states[0], name);
    }

    private static string ValidateCustomStateName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        name = name.Trim();
        if (name.Length == 0 || name.Length > 128 || name.Any(char.IsControl))
            throw new ArgumentException("Enter a custom state name from 1 to 128 visible characters.");
        XmlConvert.VerifyXmlChars(name);
        if (PredefinedStateNames.Contains(name))
            throw new NotSupportedException("Choose a custom name; built-in state behavior is not created or changed by this workflow.");
        return name;
    }

    public IReadOnlyList<string> GetRenamableStateNames(StoryObject? item)
    {
        if (item == null) return [];
        return item.StateNames.Where(name =>
        {
            try { _ = StateRenameTarget(item, name); return true; }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
        }).ToArray();
    }

    public bool CanRenameObjectState(StoryObject? item, string? stateName)
    {
        if (item == null || stateName == null) return false;
        try { _ = StateRenameTarget(item, stateName); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>Renames one custom stored state and its optional initState reference without rewriting state artwork or built-in behavior.</summary>
    public void RenameObjectState(StoryObject item, string stateName, string newName)
    {
        var target = StateRenameTarget(item, stateName);
        var value = ValidateCustomStateName(newName);
        if (value.Equals(target.Name, StringComparison.OrdinalIgnoreCase)) return;
        var stateList = target.State.Parent!;
        if (stateList.Elements().Any(state => !ReferenceEquals(state, target.State) && A(state, "name").Trim().Equals(value, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Another state already uses that name.");

        var nameAttribute = target.State.Attribute("name")!;
        var initialAttribute = target.Owner.Attribute("initState")!;
        foreach (var partName in _entrySizes.Keys.Where(IsXmlPart).ToArray())
        {
            var document = partName == target.Part.Name ? target.Xml.Document : GetPart(partName).Current(_edits);
            foreach (var attribute in document.Root!.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
            {
                if (partName == target.Part.Name && (ReferenceEquals(attribute, nameAttribute)
                    || ReferenceEquals(attribute, initialAttribute) && attribute.Value.Equals(target.Name, StringComparison.OrdinalIgnoreCase))) continue;
                if (attribute.Value.Contains(target.Name, StringComparison.OrdinalIgnoreCase)
                    || attribute.Value.Contains(value, StringComparison.OrdinalIgnoreCase))
                    throw new NotSupportedException("The old or proposed state name appears elsewhere in project XML. Rename is blocked to preserve unknown references.");
            }
            if (document.DescendantNodes().OfType<XText>().Any(text => text.Value.Contains(target.Name, StringComparison.OrdinalIgnoreCase)
                || text.Value.Contains(value, StringComparison.OrdinalIgnoreCase)))
                throw new NotSupportedException("The old or proposed state name appears in embedded project text. Rename is blocked to preserve unknown references.");
        }

        var patches = new List<TextPatch> { target.Xml.Attribute(target.State, "name", value) };
        if (initialAttribute.Value.Equals(target.Name, StringComparison.OrdinalIgnoreCase))
            patches.Add(target.Xml.Attribute(target.Owner, "initState", value));
        var text = LexicalXml.Apply(target.Xml.Text, patches);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }
}
