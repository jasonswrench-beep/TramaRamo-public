using System.Xml.Linq;

namespace TramaRamo.Core;

public enum StoryInitialState { Normal, Hidden }

public sealed partial class StoryProject
{
    private (PartDocument Part, LexicalXml Xml, XElement[] Nodes, string[] Choices) InitialStateTarget(IEnumerable<StoryObject> selection)
    {
        var items = ResolveSelection(selection);
        var part = GetOwnedPart(items[0].PartName); var xml = StructuralXmlFor(part);
        var root = xml.Document.Root!;
        if (root.Name.LocalName != "sld" || root.Name.Namespace != _story.Current(_edits).Root!.Name.Namespace)
            throw new NotSupportedException("Initial state requires a mapped slide source.");
        var nodes = items.Select(o => xml.Elements[o.ElementIndex]).ToArray();
        var stateful = false; var sourceChoices = new List<string>();
        foreach (var pair in items.Zip(nodes))
        {
            var item = pair.First; var node = pair.Second;
            if (item.IsInherited || item.IsVisualContainer
                || node.Name.Namespace != root.Name.Namespace || !Guid.TryParseExact(A(node, "g"), "D", out var id) || id == Guid.Empty
                || xml.Elements.Count(e => A(e, "g").Equals(A(node, "g"), StringComparison.OrdinalIgnoreCase)) != 1 || A(node, "parentG").Length != 0)
                throw new NotSupportedException("Choose independent top-level objects with unique source identities.");
            var parent = node.Parent; var owner = parent?.Parent;
            if (parent?.Name != root.Name.Namespace + "shapeLst" || owner == null
                || (item.LayerId.Length == 0 ? !ReferenceEquals(owner, root) : owner.Name != root.Name.Namespace + "sldLayer" || A(owner, "g") != item.LayerId))
                throw new NotSupportedException("The object's slide/layer ownership is ambiguous.");
            var childLists = node.Elements().Where(e => e.Name.LocalName == "childLst").ToArray();
            if (childLists.Length != 1 || childLists[0].Name.Namespace != root.Name.Namespace || childLists[0].HasElements
                || childLists[0].Attributes().Any(a => !a.IsNamespaceDeclaration) || !string.IsNullOrWhiteSpace(childLists[0].Value))
                throw new NotSupportedException("Grouped initial appearance is not mapped yet.");
            var stateLists = node.Elements().Where(e => e.Name.LocalName == "stateLst").ToArray();
            if (stateLists.Length != 1 || stateLists[0].Name.Namespace != root.Name.Namespace
                || stateLists[0].Attributes().Any(a => !a.IsNamespaceDeclaration)
                || stateLists[0].Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
                throw new NotSupportedException("The object's state list is ambiguous.");
            var states = stateLists[0].Elements().ToArray();
            var ownedStateNames = new List<string>();
            if (states.Length == 0)
            {
                if (!item.CanEditBounds || item.StateNames.Count != 0 || item.StateVisuals.Count != 0
                    || node.Name.LocalName is not ("shape" or "textBox" or "rect" or "roundRect" or "oval" or "ellipse" or "line" or "pic" or "picture" or "image"))
                    throw new NotSupportedException("Choose independent text, shape or picture objects without authored states.");
            }
            else
            {
                if (items.Length != 1 || stateful || node.Name.LocalName is not ("btn" or "radio" or "checkBox" or "checkbox" or "check"))
                    throw new NotSupportedException("Existing authored-state selection supports one mapped button or choice control at a time.");
                stateful = true;
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var identities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var state in states)
                {
                    if (state.Name.Namespace != root.Name.Namespace || state.Attribute("name") is not XAttribute nameAttribute
                        || state.Attribute("defG") is not XAttribute rootAttribute
                        || state.Attributes().Any(a => (a.Name.LocalName is "name" or "defG") && a.Name.Namespace != XNamespace.None))
                        throw new NotSupportedException("A state name or root reference is not mapped.");
                    var name = nameAttribute.Value.Trim(); var stateId = A(state, "g"); var rootId = rootAttribute.Value;
                    if (name.Length == 0 || name.Length > 128 || name.Any(char.IsControl) || name.Equals("Hidden", StringComparison.OrdinalIgnoreCase)
                        || !names.Add(name) || !Guid.TryParseExact(stateId, "D", out var parsedState) || parsedState == Guid.Empty || !identities.Add(stateId)
                        || !Guid.TryParseExact(rootId, "D", out var parsedRoot) || parsedRoot == Guid.Empty)
                        throw new NotSupportedException("A state identity, name or root reference is invalid or duplicated.");
                    var shapeLists = state.Elements().Where(e => e.Name.LocalName == "shapeLst").ToArray();
                    if (shapeLists.Length != 1 || shapeLists[0].Name.Namespace != root.Name.Namespace
                        || shapeLists[0].Elements().Count(e => A(e, "g").Equals(rootId, StringComparison.OrdinalIgnoreCase)) != 1)
                        throw new NotSupportedException("A state's owned root artwork cannot be resolved uniquely.");
                    sourceChoices.Add(name);
                    ownedStateNames.Add(name);
                }
                if (!names.Contains("Normal")) throw new NotSupportedException("The editable Normal state is missing.");
            }
            if (node.Attribute("initState") == null
                || node.Attributes().Any(a => (a.Name.LocalName is "initState" or "editCtx") && a.Name.Namespace != XNamespace.None)
                || A(node, "editCtx") is not ("" or "Normal"))
                throw new NotSupportedException("The object's initial-state source is not mapped.");
            var current = A(node, "initState"); if (current.Length == 0) current = "Normal";
            if (!current.Equals("Normal", StringComparison.OrdinalIgnoreCase) && !current.Equals("Hidden", StringComparison.OrdinalIgnoreCase)
                && !ownedStateNames.Contains(current, StringComparer.OrdinalIgnoreCase))
                throw new NotSupportedException("The current initial state is not owned by this object.");
            if (GeometryFlags(node) is uint flags && (flags & 0x10) != 0)
                throw new NotSupportedException("A source-locked object's initial state cannot be changed.");
        }
        var choices = new[] { "Normal", "Hidden" }.Concat(sourceChoices.Where(name => !name.Equals("Normal", StringComparison.OrdinalIgnoreCase))).ToArray();
        return (part, xml, nodes, choices);
    }

    public IReadOnlyList<string> GetInitialStateChoices(IEnumerable<StoryObject> selection)
    {
        try { return InitialStateTarget(selection).Choices; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return []; }
    }

    public bool CanEditInitialState(IEnumerable<StoryObject> selection) => GetInitialStateChoices(selection).Count > 0;

    public void SetInitialState(IEnumerable<StoryObject> selection, StoryInitialState state)
    {
        if (!Enum.IsDefined(state)) throw new ArgumentOutOfRangeException(nameof(state));
        SetInitialState(selection, state.ToString());
    }

    /// <summary>Changes only initState, preserving state artwork, timing and timeline visibility, in one Undo.</summary>
    public void SetInitialState(IEnumerable<StoryObject> selection, string state)
    {
        if (state == null) throw new ArgumentNullException(nameof(state));
        var target = InitialStateTarget(selection);
        var value = target.Choices.FirstOrDefault(choice => choice.Equals(state.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new NotSupportedException("Choose Normal, Hidden or an existing mapped state owned by this object.");
        var patches = target.Nodes.Where(node => value == "Normal" ? A(node, "initState") is not ("" or "Normal") : A(node, "initState") != value)
            .Select(node => target.Xml.Attribute(node, "initState", value)).ToArray();
        if (patches.Length == 0) return;
        var text = LexicalXml.Apply(target.Xml.Text, patches);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }
}
