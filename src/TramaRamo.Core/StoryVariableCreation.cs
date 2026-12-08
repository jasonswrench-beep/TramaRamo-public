using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private sealed record VariableCreationTarget(PartDocument Part, LexicalXml Xml, XElement List, XElement[] Variables);

    private VariableCreationTarget ResolveVariableCreationTarget()
    {
        var part = GetPart("story/story.xml"); var xml = StructuralXmlFor(part); var root = xml.Document.Root!;
        var lists = root.Elements().Where(element => element.Name.LocalName == "varLst").ToArray();
        if (lists.Length != 1 || lists[0].Name.Namespace != root.Name.Namespace
            || lists[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
            throw new NotSupportedException("The project needs one direct variable list without unmapped list metadata.");
        var variables = lists[0].Elements().ToArray();
        if (variables.Length >= 256 || variables.Any(variable => variable.Name.Namespace != root.Name.Namespace || variable.Name.LocalName != "var"
                || !IsPlainVariableRecord(variable) || variable.Attribute("name") == null
                || variable.Attribute("g") == null || variable.Attribute("verG") == null)
            || variables.Select(variable => A(variable, "name")).Any(string.IsNullOrWhiteSpace)
            || variables.Select(variable => A(variable, "name")).Distinct(StringComparer.OrdinalIgnoreCase).Count() != variables.Length)
            throw new NotSupportedException("Variable creation requires fewer than 256 distinctly named direct variable records.");
        var identities = variables.SelectMany(variable => new[] { A(variable, "g"), A(variable, "verG") }).ToArray();
        if (identities.Any(identity => !Guid.TryParseExact(identity, "D", out var parsed) || parsed == Guid.Empty)
            || identities.Distinct(StringComparer.OrdinalIgnoreCase).Count() != identities.Length)
            throw new NotSupportedException("Existing variable identities are incomplete, repeated or ambiguous.");
        return new(part, xml, lists[0], variables);
    }

    /// <summary>
    /// A variable record with no content, or Storyline's own built-in Text record. Round 76: Storyline 3.130's save adds
    /// its 34 built-in variables, and each of the 4 built-in Text ones holds one empty &lt;localizedValue/&gt; child; user
    /// variables never do (`storyline-roundtrip\r76rt`). Without this, one save in Storyline closed condition editing
    /// and variable creation for the whole course.
    /// </summary>
    internal static bool IsPlainVariableRecord(XElement variable)
    {
        if (!string.IsNullOrWhiteSpace(variable.Value)) return false;
        var children = variable.Elements().ToArray();
        return children.Length == 0 || children is [var localized] && localized.Name == variable.Name.Namespace + "localizedValue"
            && !localized.HasAttributes && !localized.Nodes().Any() && A(variable, "type") == "builtIn" && A(variable, "dataType") == "text";
    }

    /// <summary>Storyline stores Number variables as "num"; earlier StoryCanvas builds wrote "number".</summary>
    internal static bool IsNumberVariableType(string? dataType) =>
        dataType is not null && (dataType.Equals("num", StringComparison.OrdinalIgnoreCase) || dataType.Equals("number", StringComparison.OrdinalIgnoreCase));

    public bool CanCreateVariable()
    {
        try { _ = ResolveVariableCreationTarget(); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException or XmlException) { return false; }
    }

    /// <summary>Appends one independent Text, Number or True/False user variable to the closed root variable list.</summary>
    public StoryVariable CreateVariable(StoryNewVariableOptions options)
    {
        ArgumentNullException.ThrowIfNull(options); if (!Enum.IsDefined(options.Type)) throw new ArgumentOutOfRangeException(nameof(options.Type));
        var target = ResolveVariableCreationTarget(); var name = NormalizeVariableName(options.Name);
        if (target.Variables.Any(variable => A(variable, "name").Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Another project variable already uses that name.");
        // Storyline 360 accepts only its own type names (num, text, bool); "number" and "string" make it reject the whole course.
        var dataType = options.Type switch { StoryVariableType.Text => "text", StoryVariableType.Number => "num", StoryVariableType.TrueFalse => "bool", _ => throw new ArgumentOutOfRangeException(nameof(options.Type)) };
        var normalizedType = options.Type switch { StoryVariableType.Text => "text", StoryVariableType.Number => "number", StoryVariableType.TrueFalse => "bool", _ => "" };
        var value = NormalizeVariableDefault(normalizedType, options.DefaultValue);

        var reserved = _entrySizes.Keys.Where(IsXmlPart).SelectMany(partName =>
        {
            var document = StructuralXmlFor(GetPart(partName)).Document.Root!;
            return document.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).Select(attribute => attribute.Value)
                .Concat(document.DescendantNodes().OfType<XText>().Select(text => text.Value));
        }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string NewIdentity() { string identity; do { identity = Guid.NewGuid().ToString(); } while (!reserved.Add(identity)); return identity; }
        var id = NewIdentity(); var versionId = NewIdentity(); var ns = target.List.Name.Namespace;
        // Storyline's own user-variable record; without propPath its Save fails in Variable.CreateXElement.
        var node = new XElement(ns + "var", new XAttribute("g", id), new XAttribute("verG", versionId), new XAttribute("name", name),
            new XAttribute("dataType", dataType), new XAttribute("val", value), new XAttribute("type", "user"), new XAttribute("propPath", ""),
            new XAttribute("isRandom", "false"), new XAttribute("randomMin", "0"), new XAttribute("randomMax", "0"),
            new XAttribute("defaultEmptyIfZero", "false"));
        var text = LexicalXml.Apply(target.Xml.Text, [target.Xml.AppendChild(target.List, node.ToString(SaveOptions.DisableFormatting))]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
        return Variables.Single(variable => variable.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }
}
