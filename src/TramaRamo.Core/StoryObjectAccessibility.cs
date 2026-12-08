using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private sealed record ObjectAccessibilityTarget(StoryObject Object, PartDocument Part,
        LexicalXml Xml, XElement Element, XAttribute? Attribute, StoryAccessibilityInclusion Inclusion);

    private ObjectAccessibilityTarget ResolveObjectAccessibilityTarget(StoryObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var current = ResolveSelection([item])[0];
        var inventory = GetAccessibilityInventory().Where(record =>
            record.SlidePartName == current.PartName
            && record.LayerId == current.LayerId
            && record.ObjectId.Equals(current.Id, StringComparison.OrdinalIgnoreCase)
            && record.ObjectKind == current.Kind).ToArray();
        if (inventory.Length != 1)
            throw new NotSupportedException("This object does not have one closed direct accessibility owner.");

        var part = GetPart(current.PartName); var xml = StructuralXmlFor(part);
        if (current.ElementIndex < 0 || current.ElementIndex >= xml.Elements.Length)
            throw new InvalidDataException("The object source location is no longer available.");
        var element = xml.Elements[current.ElementIndex];
        if (element.Name.LocalName != current.Kind
            || !A(element, "g").Equals(current.Id, StringComparison.OrdinalIgnoreCase)
            || A(element, "parentG").Length != 0
            || element.Parent?.Name.LocalName != "shapeLst"
            || xml.Elements.Count(candidate => A(candidate, "g").Equals(current.Id, StringComparison.OrdinalIgnoreCase)) != 1)
            throw new NotSupportedException("This object source does not have one independent direct declaration.");

        var owner = element.Parent.Parent;
        if (current.LayerId.Length == 0)
        {
            if (owner != xml.Document.Root) throw new NotSupportedException("This base object is not directly owned by its slide.");
        }
        else if (owner == null || owner.Name.LocalName is not ("sldLayer" or "feedBackLayer")
                 || !A(owner, "g").Equals(current.LayerId, StringComparison.OrdinalIgnoreCase)
                 || owner.Parent?.Name.LocalName != "sldLayerLst")
            throw new NotSupportedException("This layer object is not directly owned by its mapped layer.");

        var attributes = element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration
            && attribute.Name.LocalName == "acc").ToArray();
        if (attributes.Length > 1 || attributes.Length == 1 && attributes[0].Name.Namespace != XNamespace.None)
            throw new NotSupportedException("This object has ambiguous accessibility source data.");
        var attribute = attributes.SingleOrDefault();
        var inclusion = attribute?.Value switch
        {
            "true" => StoryAccessibilityInclusion.Included,
            "false" => StoryAccessibilityInclusion.Excluded,
            null => StoryAccessibilityInclusion.Unspecified,
            _ => throw new NotSupportedException("This object has an unsupported accessibility source value.")
        };
        if (inclusion != inventory[0].Inclusion)
            throw new InvalidDataException("The object accessibility inventory no longer matches its direct source.");
        return new(current, part, xml, element, attribute, inclusion);
    }

    public bool TryGetObjectAccessibilityInclusion(StoryObject? item, out StoryAccessibilityInclusion inclusion)
    {
        inclusion = StoryAccessibilityInclusion.Unspecified;
        if (item == null) return false;
        try { inclusion = ResolveObjectAccessibilityTarget(item).Inclusion; return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return false; }
    }

    /// <summary>
    /// Resolves one unique direct object's existing or absent accessibility flag.
    /// No focus order, label, description, grouping, state or inherited data is changed.
    /// </summary>
    public void SetObjectAccessibilityInclusion(StoryObject item, StoryAccessibilityInclusion inclusion)
    {
        if (inclusion == StoryAccessibilityInclusion.Unspecified)
            throw new ArgumentOutOfRangeException(nameof(inclusion), "Choose Included or Decorative/Excluded explicitly.");
        if (!Enum.IsDefined(inclusion)) throw new ArgumentOutOfRangeException(nameof(inclusion));
        var target = ResolveObjectAccessibilityTarget(item);
        if (target.Inclusion == inclusion) return;
        var value = inclusion == StoryAccessibilityInclusion.Included ? "true" : "false";
        var patch = target.Attribute == null
            ? target.Xml.AddUnqualifiedAttribute(target.Element, "acc", value)
            : target.Xml.Attribute(target.Attribute, value);
        var text = LexicalXml.Apply(target.Xml.Text, [patch]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) },
            new Dictionary<string, byte[]>(), []);
    }
}
