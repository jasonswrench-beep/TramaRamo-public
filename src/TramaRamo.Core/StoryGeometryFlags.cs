using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    // Observed format declarations: UserDefinedSize=0x100 and
    // UserDefinedLocation=0x200. Other source bits are retained verbatim.
    // See docs/geometry-source-contract.md for evidence and limits.
    private static uint? GeometryFlags(XElement element)
    {
        var raw = A(element, "state");
        if (raw.Length == 0) return null;
        if (!uint.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var flags))
            throw new NotSupportedException("This object's geometry flags are not mapped and are preserved read-only.");
        return flags;
    }

    private static void AddGeometryFlags(PartDocument part, XElement element, bool moved, bool resized, List<(PartDocument Part, TextPatch Patch)> patches)
    {
        var flags = GeometryFlags(element);
        if (flags == null) return;
        var next = flags.Value | (moved ? 0x200u : 0) | (resized ? 0x100u : 0);
        if (next != flags.Value)
            patches.Add((part, part.Original.Attribute(part.Original.Elements[part.CurrentIndex(element)], "state", next.ToString(CultureInfo.InvariantCulture))));
    }
}
