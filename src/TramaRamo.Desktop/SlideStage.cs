using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using TramaRamo.Core;

namespace TramaRamo.Desktop;

// Step 2 of the cross-platform interface: a read-only drawing of one slide, ported from the WPF stage
// (src/TramaRamo.App/MainWindow.Rendering.cs). It draws the slide's background, its inherited and own objects, and a
// chosen layer, with the same shape, gradient, text and picture rules. Nothing here edits the course; selection,
// dragging and resizing come with the editing step.
public sealed class SlideStage : Canvas
{
    private readonly List<(StoryObject Item, StageObjectFrame Frame)> _items = [];

    public SlideStage()
    {
        ClipToBounds = true;
        Focusable = true;
        AutomationProperties.SetName(this, "Slide stage");
    }

    internal IReadOnlyList<(StoryObject Item, StageObjectFrame Frame)> Items => _items;

    /// <summary>The objects the stage shows for a slide and layer (an empty layer id is the base layer), as the WPF stage chooses them.</summary>
    public static IEnumerable<StoryObject> VisibleObjects(StorySlide slide, string layerId)
    {
        var layer = slide.Layers.FirstOrDefault(x => x.Id == layerId && layerId.Length > 0);
        var objects = layer?.HideBaseObjects == true ? [] : slide.InheritedObjects.Concat(slide.Objects);
        if (layer != null) objects = objects.Concat(layer.InheritedObjects).Concat(layer.Objects);
        return objects.Where(x => x.IsVisibleInEditor);
    }

    /// <summary>Every picture part the slide and layer need, including those inside state artwork and the background.</summary>
    public static IEnumerable<string> PictureParts(StorySlide slide, string layerId) =>
        WithStateVisuals(VisibleObjects(slide, layerId)).Select(x => x.ImagePartName).Append(slide.BackgroundImagePartName)
            .Where(x => x is not null).Cast<string>().Distinct(StringComparer.Ordinal);

    private static IEnumerable<StoryObject> WithStateVisuals(IEnumerable<StoryObject> objects, int depth = 0)
    {
        foreach (var item in objects)
        {
            yield return item;
            if (depth < 16)
                foreach (var child in WithStateVisuals(item.StateVisuals.Where(child => child.IsVisible), depth + 1)) yield return child;
        }
    }

    /// <summary>Draws a slide. <paramref name="picture"/> returns a prepared picture, or null while it is still loading.</summary>
    internal void Render(StoryProject project, StorySlide slide, string layerId, Func<string, PreviewImage?> picture)
    {
        Children.Clear(); _items.Clear();
        Width = SafePositive(project.CanvasWidth, 720);
        Height = SafePositive(project.CanvasHeight, 540);
        Background = ColorBrush(slide.BackgroundColor, Brushes.White);
        if (slide.BackgroundImagePartName is string background && picture(background)?.Bitmap is { } backgroundImage)
            Children.Add(new Image { Width = Width, Height = Height, Source = backgroundImage, Stretch = Stretch.Fill, IsHitTestVisible = false });
        var layer = slide.Layers.FirstOrDefault(x => x.Id == layerId && layerId.Length > 0);
        if (layer?.HideBaseObjects != true)
            foreach (var item in slide.InheritedObjects.Concat(slide.Objects).Where(x => x.IsVisibleInEditor)) Add(item);
        if (layer != null)
        {
            if (layer.BackgroundColor is string layerBackground)
                Children.Add(new Rectangle { Width = Width, Height = Height, Fill = ColorBrush(layerBackground, Brushes.Transparent), IsHitTestVisible = false });
            foreach (var item in layer.InheritedObjects.Concat(layer.Objects).Where(x => x.IsVisibleInEditor)) Add(item);
        }

        void Add(StoryObject item)
        {
            if (ObjectFrame(item, 0, picture) is { } frame) { Children.Add(frame); _items.Add((item, frame)); }
        }
    }

    private static StageObjectFrame? ObjectFrame(StoryObject item, int depth, Func<string, PreviewImage?> picture)
    {
        if (!double.IsFinite(item.X + item.Y + item.Width + item.Height) || depth > 16 || item.IsVisualContainer) return null;
        var width = Math.Max(1, Math.Abs(item.Width)); var height = Math.Max(1, Math.Abs(item.Height));
        var frame = new StageObjectFrame
        {
            Width = width, Height = height, Background = Brushes.Transparent, Focusable = depth == 0, Tag = item,
            RenderTransformOrigin = RelativePoint.Center, RenderTransform = new RotateTransform(double.IsFinite(item.Rotation) ? item.Rotation : 0)
        };
        AutomationProperties.SetName(frame, StageObjectFrame.NameFor(item));
        if (depth == 0)
            ToolTip.SetTip(frame, $"{item.Name} | {item.Kind}{(item.IsInherited ? " | inherited, read-only" : "")}{(item.InitialState == "Hidden" ? " | initial state Hidden; Normal artwork shown" : "")}");
        var visual = new Grid { Opacity = double.IsFinite(item.Opacity) ? Math.Clamp(item.Opacity, 0, 1) : 1 };
        var stateVisuals = item.StateVisuals;
        if (stateVisuals.Count == 0)
        {
            var graphic = new Grid { IsHitTestVisible = false, RenderTransformOrigin = RelativePoint.Center, RenderTransform = new ScaleTransform(item.FlipX ? -1 : 1, item.FlipY ? -1 : 1) };
            graphic.Children.Add(CreateShape(item, width, height));
            if (item.ImagePartName is string imagePart)
            {
                var prepared = picture(imagePart);
                if (prepared?.Bitmap is { } image) graphic.Children.Add(new Image { Source = image, Stretch = Stretch.Fill });
                else graphic.Children.Add(Placeholder(prepared?.Placeholder ?? "Loading image…"));
            }
            visual.Children.Add(graphic);
            if (item.ChoiceGlyph != null) visual.Children.Add(CreateChoiceGlyph(item.ChoiceGlyph, width, height));
            if (item.TextRuns.Count > 0 || item.Text.Length > 0) visual.Children.Add(CreateText(item));
        }
        else
        {
            var stateCanvas = new Canvas { Width = width, Height = height, IsHitTestVisible = false };
            foreach (var child in stateVisuals.Where(child => child.IsVisible))
                if (ObjectFrame(child, depth + 1, picture) is { } childFrame) stateCanvas.Children.Add(childFrame);
            visual.Children.Add(stateCanvas);
        }
        frame.Child = visual;
        SetLeft(frame, item.X); SetTop(frame, item.Y);
        return frame;
    }

    private static Control Placeholder(string text) => new Border
    {
        Background = new SolidColorBrush(Color.FromArgb(18, 90, 120, 140)), BorderBrush = new SolidColorBrush(Color.FromArgb(60, 90, 120, 140)), BorderThickness = new Thickness(1),
        Child = new TextBlock { Text = text, Foreground = Palette.Moss, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(5), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }
    };

    internal static Shape CreateShape(StoryObject item, double width, double height)
    {
        Shape shape = item.Geometry.ToLowerInvariant() switch
        {
            "ellipse" or "oval" => new Ellipse(),
            "roundrect" or "roundrectangle" => new Rectangle { RadiusX = Math.Min(width, height) * .12, RadiusY = Math.Min(width, height) * .12 },
            "pill" => new Rectangle { RadiusX = Math.Min(width, height) / 2, RadiusY = Math.Min(width, height) / 2 },
            "line" => new Line { StartPoint = new Point(0, 0), EndPoint = new Point(width, height) },
            _ => new Rectangle()
        };
        shape.Fill = FillBrush(item);
        shape.Stroke = ColorBrush(item.StrokeColor, Brushes.Transparent);
        shape.StrokeThickness = double.IsFinite(item.StrokeWidth) ? Math.Clamp(item.StrokeWidth, 0, 100) : 0;
        shape.IsHitTestVisible = false;
        return shape;
    }

    private static Control CreateChoiceGlyph(StoryChoiceGlyph glyph, double width, double height)
    {
        var size = Math.Clamp(SafePositive(glyph.Size, 18), 8, Math.Max(8, Math.Min(width, height)));
        var canvas = new Canvas { Width = width, Height = height, IsHitTestVisible = false };
        Shape frame = glyph.Kind == "radio" ? new Ellipse() : new Rectangle { RadiusX = 1, RadiusY = 1 };
        frame.Width = frame.Height = size;
        frame.Fill = ColorBrush(glyph.FillColor, Brushes.White);
        frame.Stroke = ColorBrush(glyph.StrokeColor, Brushes.Gray);
        frame.StrokeThickness = Math.Clamp(SafePositive(glyph.StrokeWidth, 1), .5, 10);
        var top = (height - size) / 2;
        SetTop(frame, top); canvas.Children.Add(frame);
        if (glyph.IsSelected)
        {
            if (glyph.Kind == "radio")
            {
                var mark = new Ellipse { Width = size * .5, Height = size * .5, Fill = ColorBrush(glyph.MarkColor, Brushes.SteelBlue) };
                SetLeft(mark, size * .25); SetTop(mark, top + size * .25); canvas.Children.Add(mark);
            }
            else
            {
                canvas.Children.Add(new Polyline
                {
                    Stroke = ColorBrush(glyph.MarkColor, Brushes.SteelBlue), StrokeThickness = Math.Max(1.5, size * .12),
                    Points = new Points { new(size * .2, top + size * .5), new(size * .43, top + size * .73), new(size * .82, top + size * .25) }
                });
            }
        }
        return canvas;
    }

    internal static IBrush FillBrush(StoryObject item)
    {
        if (item.GradientStops.Count == 0) return ColorBrush(item.FillColor, Brushes.Transparent);
        var angle = (double.IsFinite(item.GradientAngle) ? item.GradientAngle : 0) * Math.PI / 180;
        var gradient = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(.5 - .5 * Math.Cos(angle), .5 - .5 * Math.Sin(angle), RelativeUnit.Relative),
            EndPoint = new RelativePoint(.5 + .5 * Math.Cos(angle), .5 + .5 * Math.Sin(angle), RelativeUnit.Relative)
        };
        foreach (var stop in item.GradientStops)
            if (double.IsFinite(stop.Offset) && TryColor(stop.Color, out var color))
                gradient.GradientStops.Add(new GradientStop(color, Math.Clamp(stop.Offset, 0, 1)));
        return gradient;
    }

    internal static Control CreateText(StoryObject item)
    {
        var left = SafeMargin(item.MarginLeft); var top = SafeMargin(item.MarginTop);
        var width = Math.Max(.5, SafePositive(item.Width, 1) - left - SafeMargin(item.MarginRight));
        var height = Math.Max(.5, SafePositive(item.Height, 1) - top - SafeMargin(item.MarginBottom));
        // As on the WPF stage: a Storyline text box is an anchor rectangle, not a clipping rectangle. Measure with a
        // finite wrap width and unlimited height, then anchor the whole text at top, center or bottom. Text shrinks only
        // when the source asks for it.
        var host = new Canvas { IsHitTestVisible = false, ClipToBounds = false, Margin = new Thickness(left, top, 0, 0) };
        var paragraphs = BuildParagraphs(1);
        paragraphs.Measure(new Size(width, double.PositiveInfinity));
        if (item.TextFitMode == "shrink" && paragraphs.DesiredSize.Height > height + .1)
        {
            double low = .05, high = 1;
            for (var iteration = 0; iteration < 13; iteration++)
            {
                var trialScale = (low + high) / 2;
                var trial = BuildParagraphs(trialScale);
                trial.Measure(new Size(width, double.PositiveInfinity));
                if (trial.DesiredSize.Height <= height + .1) low = trialScale; else high = trialScale;
            }
            paragraphs = BuildParagraphs(low);
            paragraphs.Measure(new Size(width, double.PositiveInfinity));
        }
        var textHeight = paragraphs.DesiredSize.Height;
        paragraphs.Width = width; paragraphs.Height = textHeight;
        SetTop(paragraphs, item.VerticalAlignment.ToLowerInvariant() switch { "center" => (height - textHeight) / 2, "bottom" => height - textHeight, _ => 0 });
        host.Children.Add(paragraphs);
        return host;

        StackPanel BuildParagraphs(double scale)
        {
            var result = new StackPanel { Width = width };
            if (item.Paragraphs.Count > 0)
            {
                foreach (var paragraph in item.Paragraphs)
                {
                    var block = NewTextBlock(paragraph.Alignment, item.WordWrap);
                    block.Margin = new Thickness(0, SafeMargin(paragraph.SpaceBefore) * 96 / 72 * scale, 0, SafeMargin(paragraph.SpaceAfter) * 96 / 72 * scale);
                    if (paragraph.Runs.FirstOrDefault() is { } firstRun)
                    {
                        block.FontSize = Math.Clamp(SafePositive(firstRun.FontSize, 12) * 96 / 72 * scale, 1, 700);
                        block.Foreground = ColorBrush(firstRun.Color, Brushes.Black);
                    }
                    var inlines = block.Inlines ??= new InlineCollection();
                    if (paragraph.BulletText.Length > 0) inlines.Add(new Run(paragraph.BulletText));
                    AddRuns(inlines, paragraph.Runs, trimParagraphDelimiter: true, scale);
                    if (inlines.Count == 0) inlines.Add(new Run("​"));
                    result.Children.Add(block);
                }
            }
            else
            {
                var block = NewTextBlock("Left", item.WordWrap);
                if (item.TextRuns.Count > 0) AddRuns(block.Inlines ??= new InlineCollection(), item.TextRuns, trimParagraphDelimiter: false, scale);
                else { block.FontSize *= scale; block.Text = item.Text; }
                result.Children.Add(block);
            }
            return result;
        }
    }

    private static TextBlock NewTextBlock(string alignment, bool wrap) => new()
    {
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, Foreground = Brushes.Black, FontFamily = new FontFamily("Arial"), FontSize = 16,
        TextAlignment = alignment.ToLowerInvariant() switch { "center" => TextAlignment.Center, "right" => TextAlignment.Right, "justify" => TextAlignment.Justify, _ => TextAlignment.Left }
    };

    private static void AddRuns(InlineCollection inlines, IReadOnlyList<StoryTextRun> runs, bool trimParagraphDelimiter, double scale)
    {
        var combined = string.Concat(runs.Select(run => run.Text));
        var remaining = combined.Length;
        // A native paragraph's terminal CRLF separates blocks; drawing it again would add a blank line.
        if (trimParagraphDelimiter)
        {
            if (combined.EndsWith("\r\n", StringComparison.Ordinal)) remaining -= 2;
            else if (combined.EndsWith('\r') || combined.EndsWith('\n')) remaining--;
        }
        foreach (var run in runs)
        {
            var length = Math.Min(run.Text.Length, Math.Max(0, remaining));
            remaining -= length;
            var raised = run.Elevation.Equals("Superscript", StringComparison.OrdinalIgnoreCase);
            var lowered = run.Elevation.Equals("Subscript", StringComparison.OrdinalIgnoreCase);
            var inline = new Run(run.Text[..length])
            {
                FontSize = Math.Clamp(SafePositive(run.FontSize, 12) * 96 / 72 * scale * (raised || lowered ? .65 : 1), 1, 700),
                FontWeight = run.Bold ? FontWeight.Bold : FontWeight.Normal, FontStyle = run.Italic ? FontStyle.Italic : FontStyle.Normal,
                Foreground = ColorBrush(run.Color, Brushes.Black)
            };
            if (raised || lowered) inline.BaselineAlignment = raised ? BaselineAlignment.Superscript : BaselineAlignment.Subscript;
            if (run.Underline || run.Strikeout)
            {
                var decorations = new TextDecorationCollection();
                if (run.Underline) decorations.Add(new TextDecoration { Location = TextDecorationLocation.Underline });
                if (run.Strikeout) decorations.Add(new TextDecoration { Location = TextDecorationLocation.Strikethrough });
                inline.TextDecorations = decorations;
            }
            if (!string.IsNullOrWhiteSpace(run.FontFamily) && run.FontFamily.IndexOfAny([':', '/', '\\', '#']) < 0)
            {
                try { inline.FontFamily = new FontFamily(run.FontFamily); }
                catch (ArgumentException) { /* Keep Arial for malformed names. */ }
            }
            inlines.Add(inline);
        }
    }

    private static double SafeMargin(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 10000) : 0;
    private static double SafePositive(double value, double fallback) => double.IsFinite(value) && value > 0 ? value : fallback;
    private static bool TryColor(string? value, out Color color)
    {
        color = default;
        return !string.IsNullOrWhiteSpace(value) && value[0] == '#' && Color.TryParse(value, out color);
    }
    internal static IBrush ColorBrush(string? value, IBrush fallback) => TryColor(value, out var color) ? new SolidColorBrush(color) : fallback;

    protected override AutomationPeer OnCreateAutomationPeer() => new NamedStagePeer(this, AutomationControlType.Pane, "slide stage");
}

/// <summary>One object on the stage. Screen readers read its name and kind, as on the WPF stage.</summary>
public sealed class StageObjectFrame : Border
{
    public static string NameFor(StoryObject item) =>
        $"{(string.IsNullOrWhiteSpace(item.Name) ? item.Kind : item.Name)}, {item.Kind}{(item.IsInherited ? ", inherited, read-only" : "")}";

    protected override AutomationPeer OnCreateAutomationPeer() => new NamedStagePeer(this, AutomationControlType.Custom, "slide object");
}

internal sealed class NamedStagePeer(Control owner, AutomationControlType type, string localizedType) : ControlAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => type;
    protected override string GetLocalizedControlTypeCore() => localizedType;
    protected override bool IsControlElementCore() => true;
    protected override bool IsContentElementCore() => true;
}
