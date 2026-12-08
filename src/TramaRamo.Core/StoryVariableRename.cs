using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private static string NormalizeVariableName(string value)
    {
        ArgumentNullException.ThrowIfNull(value); value = value.Trim(); XmlConvert.VerifyXmlChars(value);
        if (value.Length is < 1 or > 64 || !IsAsciiLetter(value[0]) || value.Any(character => !IsAsciiLetter(character) && !char.IsAsciiDigit(character)))
            throw new ArgumentException("Variable names must start with a letter, contain only letters and numbers, and be at most 64 characters.");
        return value;
    }

    private static bool IsAsciiLetter(char value) => value is >= 'A' and <= 'Z' or >= 'a' and <= 'z';

    private (VariableDefaultTarget Target, string NewName) ResolveUnusedVariableRename(string variableName, string newName)
    {
        var target = ResolveVariableDefaultTarget(variableName); var proposed = NormalizeVariableName(newName);
        var variables = target.Variable.Parent!.Elements().Where(element => element.Name.LocalName == "var").ToArray();
        if (variables.Where(element => !ReferenceEquals(element, target.Variable)).Any(element => A(element, "name").Equals(proposed, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Another project variable already uses that name.");
        var owned = new[] { A(target.Variable, "g"), A(target.Variable, "verG") };
        foreach (var name in _entrySizes.Keys.Where(IsXmlPart))
        {
            var xml = name == target.Part.Name ? target.Xml : StructuralXmlFor(GetPart(name));
            foreach (var attribute in xml.Document.Root!.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
            {
                if (name == target.Part.Name && ReferenceEquals(attribute.Parent, target.Variable)
                    && attribute.Name.Namespace == XNamespace.None && attribute.Name.LocalName is "name" or "g" or "verG") continue;
                if (owned.Any(identity => identity.Length > 0 && ContainsSourceReference(attribute.Value, identity))
                    || attribute.Value.Contains(target.Name, StringComparison.OrdinalIgnoreCase)
                    || attribute.Value.Contains(proposed, StringComparison.OrdinalIgnoreCase))
                    throw new NotSupportedException("This variable name or identity appears elsewhere in project XML. Referenced rename is not mapped.");
            }
            foreach (var text in xml.Document.DescendantNodes().OfType<XText>())
                if (owned.Any(identity => identity.Length > 0 && ContainsSourceReference(text.Value, identity))
                    || text.Value.Contains(target.Name, StringComparison.OrdinalIgnoreCase)
                    || text.Value.Contains(proposed, StringComparison.OrdinalIgnoreCase))
                    throw new NotSupportedException("This variable name or identity appears in project text. Referenced rename is not mapped.");
        }
        return (target, proposed);
    }

    public bool CanRenameUnusedVariable(string? variableName)
    {
        if (variableName == null) return false;
        try { _ = ResolveUnusedVariableRename(variableName, variableName); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException or XmlException) { return false; }
    }

    /// <summary>Renames one closed unused user variable without guessing or rewriting references.</summary>
    public void RenameUnusedVariable(string variableName, string newName)
    {
        var resolved = ResolveUnusedVariableRename(variableName, newName);
        if (resolved.Target.Name.Equals(resolved.NewName, StringComparison.Ordinal)) return;
        var text = LexicalXml.Apply(resolved.Target.Xml.Text, [resolved.Target.Xml.Attribute(resolved.Target.Variable, "name", resolved.NewName)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [resolved.Target.Part.Name] = resolved.Target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }
}
