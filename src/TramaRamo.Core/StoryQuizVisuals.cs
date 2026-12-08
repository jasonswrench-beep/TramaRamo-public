using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private void PopulateQuizAppearance(StoryObject model, XElement element, RenderContext context)
    {
        // Interaction objects own ordered answer references and authoring
        // styles; the referenced controls provide the visible slide content.
        if (model.Kind.EndsWith("Intr", StringComparison.Ordinal) && Child(element, "childLst")?.Elements().Any(child => child.Name.LocalName == "g") == true && model.TextRuns.All(run => run.Text.Length == 0))
        {
            model.IsVisualContainer = true;
            model.CanEditBounds = false;
            return;
        }
        var controlKind = model.Kind switch { "radio" => "radio", "checkBox" or "checkbox" or "check" => "checkbox", _ => "" };
        if (controlKind.Length == 0 || (!model.IsVisible && model.InitialState != "Hidden")) return;
        var states = Child(element, "stateLst")?.Elements().ToArray() ?? [];
        if (states.Length == 0)
        {
            var labelOffset = Math.Max(0, Number(Child(element, "margins"), "l", 0));
            // This reserved label margin belongs to the control itself, in
            // addition to the ordinary text inset. It keeps text off the glyph.
            model.MarginLeft += labelOffset;
            if (A(element, "vertAlign") is "" or "not") model.VerticalAlignment = "center";
            var glyph = Child(element, "btnBg");
            var size = Math.Clamp(labelOffset > 0 ? labelOffset * 2 / 3 : 18, 10, 24);
            model.ChoiceGlyph = new StoryChoiceGlyph(controlKind, false, size,
                FillColor(glyph, context) ?? "#FFF0F0F0",
                ResolveColor(Child(Child(glyph, "solidLine"), "clr"), context) ?? "#66000000",
                ResolveColor(Child(glyph, "foreClr"), context) ?? "#FF4472C4",
                Math.Clamp(Number(Child(glyph, "lineStyle"), "w", 1) is var stroke && stroke > 0 ? stroke : 1, .5, 10));
            return;
        }
        var initial = model.InitialState == "Hidden" ? "Normal" : A(element, "initState");
        if (initial.Length == 0) initial = "Normal";
        var selectedState = states.FirstOrDefault(state => A(state, "name").Equals(initial, StringComparison.OrdinalIgnoreCase));
        var normalState = states.FirstOrDefault(state => A(state, "name").Equals("Normal", StringComparison.OrdinalIgnoreCase));
        XElement? RootShape(XElement? state)
        {
            var reference = A(state, "defG");
            return reference.Length == 0 ? null : Child(state, "shapeLst")?.Elements().FirstOrDefault(shape => A(shape, "g") == reference);
        }
        var selectedRoot = RootShape(selectedState);
        var normalRoot = RootShape(normalState);
        if (selectedRoot == null) return;
        // Selected/Hover/etc. often contain only appearance deltas and a plain
        // mirror. Their label is inherited from Normal's rich-text document.
        var contentState = normalRoot != null ? normalState! : selectedState!;
        var visuals = Objects(GetPart(model.PartName), contentState, model.LayerId, context).ToArray();
        var contentRootId = A(contentState, "defG");
        var rootVisual = visuals.FirstOrDefault(visual => visual.Id == contentRootId);
        if (rootVisual == null) return;
        if (normalRoot != null && !ReferenceEquals(selectedRoot, normalRoot))
        {
            var selectedVisual = Objects(GetPart(model.PartName), selectedState!, model.LayerId, context).FirstOrDefault(visual => visual.Id == A(selectedState, "defG"));
            if (selectedVisual != null)
            {
                if (Child(selectedRoot, "text") is XElement text && !text.IsEmpty && selectedVisual.TextRuns.Count > 0)
                {
                    rootVisual.Text = selectedVisual.Text;
                    rootVisual.TextRuns = selectedVisual.TextRuns;
                    rootVisual.Paragraphs = selectedVisual.Paragraphs;
                }
                if (Child(Child(selectedRoot, "bG"), "solidFill") != null) rootVisual.FillColor = selectedVisual.FillColor;
                if (Child(Child(selectedRoot, "bG"), "noFill") != null) rootVisual.FillColor = null;
                if (rootVisual.ChoiceGlyph is StoryChoiceGlyph inherited && selectedVisual.ChoiceGlyph is StoryChoiceGlyph overlay)
                {
                    var glyph = Child(selectedRoot, "btnBg");
                    rootVisual.ChoiceGlyph = inherited with
                    {
                        FillColor = Child(glyph, "solidFill") != null ? overlay.FillColor : inherited.FillColor,
                        StrokeColor = Child(glyph, "solidLine") != null ? overlay.StrokeColor : inherited.StrokeColor,
                        MarkColor = Child(glyph, "foreClr") != null ? overlay.MarkColor : inherited.MarkColor
                    };
                }
            }
        }
        if (rootVisual.ChoiceGlyph is StoryChoiceGlyph sourceGlyph)
            rootVisual.ChoiceGlyph = sourceGlyph with { IsSelected = initial.Equals("Selected", StringComparison.OrdinalIgnoreCase) || initial.Equals("Checked", StringComparison.OrdinalIgnoreCase) };
        foreach (var visual in visuals)
        {
            visual.IsInherited = true;
            visual.IsEditableText = false;
            visual.CanEditBounds = false;
        }
        model.StateVisuals = visuals;
        model.Text = rootVisual.Text;
        model.TextRuns = rootVisual.TextRuns;
        model.Paragraphs = rootVisual.Paragraphs;
        model.IsEditableText = false;
        model.CanEditBounds = false;
    }
}
