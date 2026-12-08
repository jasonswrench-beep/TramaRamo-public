using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private void PopulateTextOwnership(StoryObject model, XElement element, RenderContext context)
    {
        var part = GetPart(model.PartName);
        var source = element;
        var states = Child(element, "stateLst")?.Elements().ToArray() ?? [];
        if (states.Length > 0 && model.Kind is "btn" or "radio" or "checkBox" or "checkbox" or "check")
        {
            var normals = states.Where(s => A(s, "name").Equals("Normal", StringComparison.OrdinalIgnoreCase)).ToArray();
            var roots = normals.Length == 1 ? Child(normals[0], "shapeLst")?.Elements().Where(e => A(e, "g") == A(normals[0], "defG")).ToArray() ?? [] : [];
            if (roots.Length != 1) { model.IsEditableText = false; return; }
            source = roots[0];
            var textModel = new StoryObject { Kind = source.Name.LocalName };
            PopulateText(textModel, source, null, null, 1, context);
            model.Text = textModel.Text; model.TextRuns = textModel.TextRuns;
            model.Paragraphs = textModel.Paragraphs; model.IsEditableText = textModel.IsEditableText;
            model.TextSource = "Normal state label";
        }
        model.TextOwnerElementIndex = part.CurrentIndex(source);
        var rich = RichDocument(Child(source, "text")?.Value ?? "");
        model.CanFormatText = model.IsEditableText && rich != null;
        model.CanEditFullText = model.IsEditableText && (rich == null || RichTextEditing.Supports(rich)
            && RichTextEditing.Normalize(RichTextEditing.Text(rich)) == RichTextEditing.Normalize(model.Text));
    }

    private (PartDocument Part, XElement Owner, XElement Source) EditableTextSource(StoryObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.ProjectIdentity != _identity) throw new InvalidOperationException("This object does not belong to the open project.");
        if (item.IsInherited) throw new NotSupportedException("Inherited and state-visual text cannot be edited independently.");
        var current = Slides.SelectMany(s => s.Objects.Concat(s.Layers.SelectMany(l => l.Objects)))
            .SingleOrDefault(o => o.PartName == item.PartName && o.Id == item.Id && o.LayerId == item.LayerId);
        if (current == null || !current.IsEditableText || current.IsInherited || current.TextOwnerElementIndex < 0)
            throw new NotSupportedException("This object's text is read-only. Its source structure cannot be edited safely.");
        var part = GetOwnedPart(current.PartName);
        var elements = part.CurrentElements(_edits);
        return (part, elements[current.ElementIndex], elements[current.TextOwnerElementIndex]);
    }

    public void UpdateText(StoryObject item, string text)
    {
        ValidateText(text);
        var (part, owner, source) = EditableTextSource(item);
        var patches = BuildTextPatches(part, source, text, null);
        AddStateTextMirrors(part, owner, source, patches);
        ApplyEdit(patches);
    }

    private static void ValidateText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 1000000) throw new ArgumentException("Text is limited to one million characters per object.");
        XmlConvert.VerifyXmlChars(text);
    }

    private List<(PartDocument Part, TextPatch Patch)> BuildTextPatches(PartDocument part, XElement element, string text, int? runIndex)
    {
        var textElement = Child(element, "text") ?? throw new NotSupportedException("This object has no editable text document.");
        var original = part.Original.Elements[part.CurrentIndex(textElement)];
        var raw = CurrentContent(part, original);
        var rich = RichDocument(raw);
        var plain = Child(element, "plain");
        string nextRich, nextPlain;
        if (rich == null)
        {
            if (runIndex is not null and not 0) throw new ArgumentOutOfRangeException(nameof(runIndex));
            if (plain != null && plain.Value != textElement.Value) throw new NotSupportedException("The plain-text mirror does not match this label.");
            if (textElement.Value == text) return [];
            nextRich = nextPlain = text;
        }
        else
        {
            var lexical = new LexicalXml(raw);
            var spans = lexical.Elements.Where(e => e.Name.LocalName == "Span").ToArray();
            if (runIndex is int index)
            {
                if (index < 0 || index >= spans.Length) throw new ArgumentOutOfRangeException(nameof(runIndex));
                if (A(spans[index], "Text") == text) return [];
                nextRich = LexicalXml.Apply(raw, [lexical.Attribute(spans[index], "Text", text)]);
                if (!TryPlainReplacement(plain?.Value ?? RichTextEditing.Text(rich), spans.Select(e => A(e, "Text")).ToArray(), index, text, out nextPlain))
                    throw new NotSupportedException("The rich text and plain-text mirror cannot be safely matched.");
            }
            else
            {
                if (plain != null && RichTextEditing.Normalize(plain.Value) != RichTextEditing.Normalize(RichTextEditing.Text(rich)))
                    throw new NotSupportedException("Whole-object editing requires a matching plain-text mirror. Edit a supported individual run instead.");
                nextRich = RichTextEditing.Replace(raw, text);
                nextPlain = NewlineStyle(text, plain?.Value ?? "");
                if (nextRich == raw && (plain == null || nextPlain == plain.Value)) return [];
            }
        }
        var patches = new List<(PartDocument Part, TextPatch Patch)> { (part, part.Original.Content(original, nextRich)) };
        var formatted = Child(element, "fmtText");
        if (formatted != null && RichDocumentsMatch(rich, RichDocument(formatted.Value)))
        {
            var formattedOriginal = part.Original.Elements[part.CurrentIndex(formatted)];
            var fmtRaw = CurrentContent(part, formattedOriginal);
            string nextFormatted;
            if (runIndex is int index)
            {
                var fmtLexical = new LexicalXml(fmtRaw);
                var span = fmtLexical.Elements.Where(e => e.Name.LocalName == "Span").ElementAt(index);
                nextFormatted = LexicalXml.Apply(fmtRaw, [fmtLexical.Attribute(span, "Text", text)]);
            }
            else nextFormatted = RichTextEditing.Replace(fmtRaw, text);
            patches.Add((part, part.Original.Content(formattedOriginal, nextFormatted)));
        }
        if (plain != null) patches.Add((part, part.Original.Content(part.Original.Elements[part.CurrentIndex(plain)], nextPlain)));
        return patches;
    }

    private static string NewlineStyle(string text, string template) => template.Contains("\r\n", StringComparison.Ordinal)
        ? RichTextEditing.Normalize(text).Replace("\n", "\r\n") : RichTextEditing.Normalize(text);

    private void AddStateTextMirrors(PartDocument part, XElement owner, XElement source, List<(PartDocument Part, TextPatch Patch)> patches)
    {
        if (ReferenceEquals(owner, source) || patches.Count == 0) return;
        static string Label(XElement node) => Child(node, "plain")?.Value ?? (RichDocument(Child(node, "text")?.Value ?? "") is XDocument rich ? RichTextEditing.Text(rich) : Child(node, "text")?.Value ?? "");
        var oldText = Label(source);
        var pending = new Dictionary<Slot, string>(_edits);
        foreach (var (_, patch) in patches) pending[new Slot(part.Name, patch.Start, patch.Length)] = patch.Replacement;
        var changed = LexicalXml.Parse(part.PatchedText(pending)).Root!.DescendantsAndSelf().ToArray()[part.CurrentIndex(source)];
        var newText = Label(changed);
        var targets = new List<XElement> { owner };
        foreach (var state in Child(owner, "stateLst")?.Elements() ?? [])
        {
            var rootId = A(state, "defG");
            var roots = Child(state, "shapeLst")?.Elements().Where(e => rootId.Length > 0 && A(e, "g") == rootId).ToArray() ?? [];
            if (roots.Length == 1) targets.Add(roots[0]);
        }
        foreach (var target in targets.Where(t => !ReferenceEquals(t, source)).Distinct())
        {
            var text = Child(target, "text"); var plain = Child(target, "plain");
            var rich = RichDocument(text?.Value ?? "");
            var actual = rich != null ? RichTextEditing.Text(rich) : text?.Value;
            // Distinct authored state labels remain distinct. Only identical
            // labels and source-proven inherited plain mirrors follow Normal.
            if (text != null && !text.IsEmpty && RichTextEditing.Normalize(actual ?? "") == RichTextEditing.Normalize(oldText))
                patches.AddRange(BuildTextPatches(part, target, newText, null));
            else if ((text == null || text.IsEmpty) && plain != null && !plain.IsEmpty
                && RichTextEditing.Normalize(plain.Value) == RichTextEditing.Normalize(oldText))
                patches.Add((part, part.Original.Content(part.Original.Elements[part.CurrentIndex(plain)], NewlineStyle(newText, plain.Value))));
        }
    }

    public void RunTransaction(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var before = CaptureSnapshot();
        var saved = _savedSnapshot;
        var undo = _undo.ToArray(); var redo = _redo.ToArray();
        try
        {
            action();
            var changed = !EqualSnapshots(before, CaptureSnapshot());
            RestoreStack(_undo, undo); RestoreStack(_redo, redo);
            if (changed) { _undo.Push(before); _redo.Clear(); }
        }
        catch
        {
            RestoreSnapshot(before); _savedSnapshot = saved;
            RestoreStack(_undo, undo); RestoreStack(_redo, redo);
            throw;
        }
    }

    private static void RestoreStack(Stack<ProjectSnapshot> stack, ProjectSnapshot[] snapshot)
    {
        stack.Clear(); foreach (var value in snapshot.Reverse()) stack.Push(value);
    }
}
