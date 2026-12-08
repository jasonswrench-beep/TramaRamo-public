using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private static bool TryClosedStateSolidFill(XElement root, out string rgb)
    {
        rgb = "";
        var backgrounds = root.Elements().Where(e => e.Name.LocalName == "bG").ToArray();
        if (backgrounds.Length != 1 || backgrounds[0].Name.Namespace != root.Name.Namespace) return false;
        var background = backgrounds[0];
        if (background.Elements().Any(e => e.Name.LocalName is "noFill" or "gradFill" or "picFill" or "blipFill")) return false;
        var fills = background.Elements().Where(e => e.Name.LocalName == "solidFill").ToArray();
        if (fills.Length != 1 || fills[0].Name.Namespace != root.Name.Namespace || fills[0].Attributes().Any(a => !a.IsNamespaceDeclaration)) return false;
        var fillChildren = fills[0].Elements().ToArray();
        if (fillChildren.Length != 1 || fillChildren[0].Name.LocalName != "clr" || fillChildren[0].Name.Namespace != root.Name.Namespace
            || fillChildren[0].Attributes().Any(a => !a.IsNamespaceDeclaration)) return false;
        var colorNodes = fillChildren[0].Elements().ToArray();
        if (colorNodes.Length != 1 || colorNodes[0].Name.LocalName != "srgbClr" || colorNodes[0].Name.Namespace != root.Name.Namespace
            || colorNodes[0].Elements().Any() || !string.IsNullOrWhiteSpace(colorNodes[0].Value)) return false;
        var valueAttributes = colorNodes[0].Attributes().Where(a => !a.IsNamespaceDeclaration).ToArray();
        if (valueAttributes.Length != 1 || valueAttributes[0].Name != "val") return false;
        var value = valueAttributes[0].Value;
        if (value.Length != 6 || !value.All(Uri.IsHexDigit)) return false;
        rgb = value.ToUpperInvariant(); return true;
    }

    private (PartDocument Part, XElement Rgb, string Name) StateFillTarget(StoryObject item, string stateName)
    {
        var target = StateRootTarget(item, stateName);
        if (!target.Current.StateAppearances.TryGetValue(target.Name, out var appearance) || !appearance.CanEditSolidFill
            || !TryClosedStateSolidFill(target.Root, out _))
            throw new NotSupportedException("The selected state does not have one direct authored RGB solid fill.");
        var rgb = Child(Child(Child(target.Root, "bG"), "solidFill"), "clr")!.Elements().Single();
        return (target.Part, rgb, target.Name);
    }

    public bool CanEditObjectStateFill(StoryObject item, string stateName)
    {
        try { _ = StateFillTarget(item, stateName); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>Changes only one selected stored state's exact authored RGB fill in one Undo action.</summary>
    public void UpdateObjectStateFill(StoryObject item, string stateName, string color)
    {
        ArgumentNullException.ThrowIfNull(color);
        var value = color.Trim();
        if (value.Length != 7 || value[0] != '#' || !value.AsSpan(1).ToArray().All(Uri.IsHexDigit))
            throw new ArgumentException("Use a state fill color in #RRGGBB form.", nameof(color));
        var target = StateFillTarget(item, stateName);
        var original = target.Part.Original.Elements[target.Part.CurrentIndex(target.Rgb)];
        ApplyEdit([(target.Part, target.Part.Original.Attribute(original, "val", value[1..].ToUpperInvariant()))]);
    }
}
