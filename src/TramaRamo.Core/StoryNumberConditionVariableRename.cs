using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private (VariableDefaultTarget Target, string NewName, IReadOnlyList<NumberConditionTarget> Conditions) ResolveNumberConditionVariableRename(string variableName, string newName)
    {
        var target = ResolveVariableDefaultTarget(variableName); var proposed = NormalizeVariableName(newName);
        if (target.DataType != "number") throw new NotSupportedException("Choose one mapped user Number variable.");
        var mapped = ResolveNumberConditionVariables().SingleOrDefault(variable => variable.Id.Equals(A(target.Variable, "g"), StringComparison.OrdinalIgnoreCase)
            && variable.Name.Equals(target.Name, StringComparison.Ordinal));
        if (mapped == null) throw new NotSupportedException("This Number variable is outside the exact condition-reference contract.");
        var variables = target.Variable.Parent!.Elements().Where(element => element.Name.LocalName == "var").ToArray();
        if (variables.Where(element => !ReferenceEquals(element, target.Variable)).Any(element => A(element, "name").Equals(proposed, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Another project variable already uses that name.");

        var documents = _entrySizes.Keys.Where(IsXmlPart).ToDictionary(name => name,
            name => name == target.Part.Name ? target.Xml : StructuralXmlFor(GetPart(name)), StringComparer.Ordinal);
        var candidateParts = documents.Where(entry => entry.Value.Document.Root!.DescendantsAndSelf().Attributes()
                .Any(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.Namespace == XNamespace.None
                    && attribute.Name.LocalName is "varG" or "varG2" && attribute.Value.Equals(mapped.Id, StringComparison.OrdinalIgnoreCase)))
            .Select(entry => entry.Key).ToArray();
        var allowed = new HashSet<string>(StringComparer.Ordinal);
        var conditionTargets = new List<NumberConditionTarget>();
        foreach (var partName in candidateParts)
        {
            var slide = Slides.SingleOrDefault(item => item.PartName == partName)
                ?? throw new NotSupportedException("The variable identity is referenced outside a mapped slide condition owner.");
            // Round 79: a mapped comparison that names the variable as its second variable (varG2, round 78) counts too.
            foreach (var condition in ResolveNumberEqualsConditions(slide).Where(item => item.Item.VariableId.Equals(mapped.Id, StringComparison.OrdinalIgnoreCase)
                || item.Item.OtherVariableId?.Equals(mapped.Id, StringComparison.OrdinalIgnoreCase) == true))
            {
                allowed.Add(partName + "\0" + condition.Item.ConditionId); conditionTargets.Add(condition);
            }
        }
        if (allowed.Count == 0) throw new NotSupportedException("Choose a Number variable referenced by at least one exact mapped equality condition.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var versionId = A(target.Variable, "verG");
        foreach (var entry in documents)
        {
            foreach (var attribute in entry.Value.Document.Root!.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
            {
                if (entry.Key == target.Part.Name && ReferenceEquals(attribute.Parent, target.Variable)
                    && attribute.Name.Namespace == XNamespace.None && attribute.Name.LocalName is "name" or "g" or "verG") continue;
                var conditionKey = attribute.Parent?.Name.LocalName == "trigCond" ? entry.Key + "\0" + A(attribute.Parent, "g") : "";
                var exactAllowedReference = attribute.Name.Namespace == XNamespace.None && attribute.Name.LocalName is "varG" or "varG2"
                    && attribute.Value.Equals(mapped.Id, StringComparison.OrdinalIgnoreCase) && allowed.Contains(conditionKey);
                if (exactAllowedReference) seen.Add(conditionKey);
                if ((!exactAllowedReference && ContainsSourceReference(attribute.Value, mapped.Id))
                    || ContainsSourceReference(attribute.Value, versionId)
                    || attribute.Value.Contains(target.Name, StringComparison.OrdinalIgnoreCase)
                    || attribute.Value.Contains(proposed, StringComparison.OrdinalIgnoreCase))
                    throw new NotSupportedException("The variable name or identity has an external reference outside exact mapped equality conditions.");
            }
            foreach (var text in entry.Value.Document.DescendantNodes().OfType<XText>())
                if (ContainsSourceReference(text.Value, mapped.Id) || ContainsSourceReference(text.Value, versionId)
                    || text.Value.Contains(target.Name, StringComparison.OrdinalIgnoreCase)
                    || text.Value.Contains(proposed, StringComparison.OrdinalIgnoreCase))
                    throw new NotSupportedException("The variable name or identity appears in project text outside the mapped condition contract.");
        }
        if (!seen.SetEquals(allowed)) throw new NotSupportedException("The mapped condition reference inventory is incomplete or ambiguous.");
        return (target, proposed, conditionTargets.AsReadOnly());
    }

    public bool CanRenameNumberVariableReferencedOnlyByMappedConditions(string? variableName)
    {
        if (variableName == null) return false;
        try { _ = ResolveNumberConditionVariableRename(variableName, variableName); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException or XmlException) { return false; }
    }

    /// <summary>
    /// Renames one closed Number variable only when every external identity
    /// reference is an exact mapped equality-condition varG field.
    /// </summary>
    public void RenameNumberVariableReferencedOnlyByMappedConditions(string variableName, string newName)
    {
        var resolved = ResolveNumberConditionVariableRename(variableName, newName);
        if (resolved.Target.Name.Equals(resolved.NewName, StringComparison.Ordinal)) return;
        var text = LexicalXml.Apply(resolved.Target.Xml.Text, [resolved.Target.Xml.Attribute(resolved.Target.Variable, "name", resolved.NewName)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [resolved.Target.Part.Name] = resolved.Target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    public bool CanDeleteNumberVariableWithMappedConditions(string? variableName)
    {
        if (variableName == null) return false;
        try { _ = ResolveNumberConditionVariableRename(variableName, variableName); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException or XmlException) { return false; }
    }

    /// <summary>
    /// Removes one closed Number variable and every exact mapped equality
    /// condition that comprises its complete proven external reference set.
    /// </summary>
    public void DeleteNumberVariableWithMappedConditions(string variableName)
    {
        var resolved = ResolveNumberConditionVariableRename(variableName, variableName);
        var changes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var group in resolved.Conditions.GroupBy(condition => condition.Part.Name, StringComparer.Ordinal))
        {
            var first = group.First();
            var text = LexicalXml.Apply(first.Xml.Text, group.Select(condition => first.Xml.RemoveElement(condition.Condition)).ToArray());
            changes[first.Part.Name] = first.Part.Encode(text);
        }
        var storyText = LexicalXml.Apply(resolved.Target.Xml.Text, [resolved.Target.Xml.RemoveElement(resolved.Target.Variable)]);
        changes[resolved.Target.Part.Name] = resolved.Target.Part.Encode(storyText);
        ApplyPackageChanges(changes, new Dictionary<string, byte[]>(), []);
    }
}
