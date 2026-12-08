using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private sealed record VariableDefaultTarget(PartDocument Part, LexicalXml Xml, XElement Variable, string Name, string DataType);

    // allowSharedVersion: reading a default (the preview) accepts a verG that other variables share, as Storyline writes
    // when variables are copied together (8 Number variables in the battleship corpus course). The verG must still differ
    // from every g. Editing keeps the stricter check, since an edit would have to restamp a shared version.
    private VariableDefaultTarget ResolveVariableDefaultTarget(string variableName, bool allowSharedVersion = false)
    {
        ArgumentNullException.ThrowIfNull(variableName);
        var part = GetPart("story/story.xml"); var xml = StructuralXmlFor(part); var root = xml.Document.Root!;
        var lists = root.Elements().Where(element => element.Name.LocalName == "varLst").ToArray();
        if (lists.Length != 1 || lists[0].Name.Namespace != root.Name.Namespace)
            throw new NotSupportedException("The project does not have one mapped variable list.");
        var variables = lists[0].Elements().Where(element => element.Name.LocalName == "var").ToArray();
        if (variables.Any(element => element.Name.Namespace != root.Name.Namespace)
            || variables.Select(element => A(element, "name")).Any(string.IsNullOrWhiteSpace)
            || variables.Select(element => A(element, "name")).Distinct(StringComparer.OrdinalIgnoreCase).Count() != variables.Length)
            throw new NotSupportedException("The project variable names or source ownership are ambiguous.");
        var matches = variables.Where(element => A(element, "name").Equals(variableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1) throw new InvalidOperationException("Choose one current project variable.");
        var variable = matches[0];
        if (!A(variable, "type").Equals("user", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Built-in and interaction-owned variable defaults are preserved read-only.");
        if (variable.Attribute("val") == null || variable.Attribute("dataType") == null || variable.Attribute("name") == null
            || variable.HasElements || !string.IsNullOrWhiteSpace(variable.Value))
            throw new NotSupportedException("This variable does not have one mapped stored default.");
        if (variable.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.Namespace != XNamespace.None
            && attribute.Name.LocalName is "g" or "verG"))
            throw new NotSupportedException("This variable has a qualified source identity whose ownership is not mapped.");
        var g = A(variable, "g"); var version = A(variable, "verG");
        if (!Guid.TryParseExact(g, "D", out var id) || id == Guid.Empty || !Guid.TryParseExact(version, "D", out var ver) || ver == Guid.Empty
            || g.Equals(version, StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("This variable does not have distinct mapped source identities.");
        var identityValues = variables.SelectMany(element => element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration
                && attribute.Name.Namespace == XNamespace.None && attribute.Name.LocalName is "g" or "verG"))
            .Select(attribute => attribute.Value).ToArray();
        if (identityValues.Count(value => value.Equals(g, StringComparison.OrdinalIgnoreCase)) != 1
            || (allowSharedVersion
                ? variables.Any(element => A(element, "g").Equals(version, StringComparison.OrdinalIgnoreCase))
                : identityValues.Count(value => value.Equals(version, StringComparison.OrdinalIgnoreCase)) != 1))
            throw new NotSupportedException("This variable's source identity is shared or repeated.");
        if (A(variable, "isRandom") is not ("" or "false") || A(variable, "defaultEmptyIfZero") is not ("" or "false"))
            throw new NotSupportedException("Random and empty-if-zero number defaults need a separate mapped workflow.");
        var dataType = A(variable, "dataType").ToLowerInvariant() switch
        {
            "string" or "text" => "text",
            "number" or "num" => "number",
            "bool" or "boolean" => "bool",
            _ => throw new NotSupportedException("This variable data type is not mapped for default editing.")
        };
        _ = NormalizeVariableDefault(dataType, A(variable, "val"));
        return new(part, xml, variable, A(variable, "name"), dataType);
    }

    private static string NormalizeVariableDefault(string dataType, string value)
    {
        ArgumentNullException.ThrowIfNull(value); XmlConvert.VerifyXmlChars(value);
        return dataType switch
        {
            "text" when value.Length <= 4096 => value,
            "text" => throw new ArgumentException("Text defaults can contain up to 4096 characters."),
            "bool" when value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) => "true",
            "bool" when value.Trim().Equals("false", StringComparison.OrdinalIgnoreCase) => "false",
            "bool" => throw new ArgumentException("A True/False variable default must be true or false."),
            "number" when double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
                => number.ToString("R", CultureInfo.InvariantCulture),
            "number" => throw new ArgumentException("Enter a finite number using a period for the decimal separator."),
            _ => throw new NotSupportedException("This variable data type is not mapped for default editing.")
        };
    }

    /// <summary>Whether a user variable has one mapped stored default that the preview can read (see <see cref="ResolveVariableDefaultTarget"/>).</summary>
    public bool CanReadVariableDefault(string? variableName)
    {
        if (variableName == null) return false;
        try { _ = ResolveVariableDefaultTarget(variableName, allowSharedVersion: true); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException or XmlException) { return false; }
    }

    public bool CanEditVariableDefault(string? variableName)
    {
        if (variableName == null) return false;
        try { _ = ResolveVariableDefaultTarget(variableName); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException or XmlException) { return false; }
    }

    /// <summary>Changes only one existing user variable's stored default; its name, type, identities and references remain unchanged.</summary>
    public void UpdateVariableDefault(string variableName, string value)
    {
        var target = ResolveVariableDefaultTarget(variableName);
        var normalized = NormalizeVariableDefault(target.DataType, value);
        if (NormalizeVariableDefault(target.DataType, A(target.Variable, "val")) == normalized) return;
        var text = LexicalXml.Apply(target.Xml.Text, [target.Xml.Attribute(target.Variable, "val", normalized)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }
}
