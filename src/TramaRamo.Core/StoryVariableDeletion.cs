using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private VariableDefaultTarget ResolveUnusedVariableDeletion(string variableName)
    {
        var target = ResolveVariableDefaultTarget(variableName);
        var owned = new[] { target.Name, A(target.Variable, "g"), A(target.Variable, "verG") };
        foreach (var partName in _entrySizes.Keys.Where(IsXmlPart))
        {
            var xml = partName == target.Part.Name ? target.Xml : StructuralXmlFor(GetPart(partName));
            foreach (var attribute in xml.Document.Root!.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
            {
                if (partName == target.Part.Name && attribute.Parent!.AncestorsAndSelf().Any(ancestor => ReferenceEquals(ancestor, target.Variable))) continue;
                if (owned.Any(value => value.Length > 0 && (Guid.TryParse(value, out _) ? ContainsSourceReference(attribute.Value, value)
                        : attribute.Value.Contains(value, StringComparison.OrdinalIgnoreCase))))
                    throw new NotSupportedException("This variable name or identity appears elsewhere in project XML. Referenced deletion is not mapped.");
            }
            foreach (var text in xml.Document.DescendantNodes().OfType<XText>())
            {
                if (partName == target.Part.Name && text.Parent is { } parent && parent.AncestorsAndSelf().Any(ancestor => ReferenceEquals(ancestor, target.Variable))) continue;
                if (owned.Any(value => value.Length > 0 && (Guid.TryParse(value, out _) ? ContainsSourceReference(text.Value, value)
                        : text.Value.Contains(value, StringComparison.OrdinalIgnoreCase))))
                    throw new NotSupportedException("This variable name or identity appears in project text. Referenced deletion is not mapped.");
            }
        }
        return target;
    }

    public bool CanDeleteUnusedVariable(string? variableName)
    {
        if (variableName == null) return false;
        try { _ = ResolveUnusedVariableDeletion(variableName); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException or XmlException) { return false; }
    }

    /// <summary>Removes one complete mapped user-variable record only when its name and identities are unused elsewhere.</summary>
    public void DeleteUnusedVariable(string variableName)
    {
        var target = ResolveUnusedVariableDeletion(variableName);
        var text = LexicalXml.Apply(target.Xml.Text, [target.Xml.RemoveElement(target.Variable)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }
}
