using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private readonly List<(StoryObject Item, Border Frame, Border Outline)> _stageItems = [];
    private readonly SemaphoreSlim _imageLoadGate = new(1, 1);
    private long _imageLoadSerial;
    private bool _fitView = true, _dragInProgress, _panning;
    private double _zoom = 1, _panHorizontal, _panVertical;
    private Point _panOrigin;

    private StoryLayer? CurrentLayer() => _slide?.Layers.FirstOrDefault(x => x.Id == _layerId);
    private IEnumerable<StoryObject> VisibleStageObjects() => _slide is null ? [] :
        (CurrentLayer()?.HideBaseObjects == true ? [] : _slide.InheritedObjects.Concat(_slide.Objects))
        .Concat(CurrentLayer()?.InheritedObjects ?? []).Concat(_layerId.Length == 0 ? [] : CurrentObjects()).Where(x => x.IsVisibleInEditor);

    private static IEnumerable<StoryObject> WithStateVisuals(IEnumerable<StoryObject> objects, int depth = 0)
    {
        foreach (var item in objects)
        {
            yield return item;
            if (depth < 16)
                foreach (var child in WithStateVisuals(item.StateVisuals.Concat(item.StatePreviews.Values.SelectMany(value => value))
                    .Where(child => child.IsVisible).DistinctBy(child => child.PartName + "\u0001" + child.Id), depth + 1)) yield return child;
        }
    }

    private void RenderStage()
    {
        if (_project is null || _slide is null) return;
        Stage.Children.Clear(); _stageItems.Clear();
        _marqueeActive = false; _marquee = null;
        Stage.Width = ReferenceImage.Width = StageSurface.Width = SafePositive(_project.CanvasWidth, 720);
        Stage.Height = ReferenceImage.Height = StageSurface.Height = SafePositive(_project.CanvasHeight, 540);
        Stage.Background = ColorBrush(_slide.BackgroundColor, Brushes.White);
        StageSurface.Background = Stage.Background;
        if (_slide.BackgroundImagePartName is string background && CachedImage(background) is BitmapSource backgroundImage)
            Stage.Children.Add(new Image { Width = Stage.Width, Height = Stage.Height, Source = backgroundImage, Stretch = Stretch.Fill, IsHitTestVisible = false });
        if (CurrentLayer()?.HideBaseObjects != true)
            foreach (var item in _slide.InheritedObjects.Concat(_slide.Objects).Where(x => x.IsVisibleInEditor)) AddObject(item);
        if (CurrentLayer() is StoryLayer layer)
        {
            if (layer.BackgroundColor is string layerBackground)
                Stage.Children.Add(new Rectangle { Width = Stage.Width, Height = Stage.Height, Fill = ColorBrush(layerBackground, Brushes.Transparent), IsHitTestVisible = false });
            foreach (var item in layer.InheritedObjects.Concat(layer.Objects).Where(x => x.IsVisibleInEditor)) AddObject(item);
        }
        CanvasSizeText.Text = $"{Number(Stage.Width)} x {Number(Stage.Height)} px";
        UpdateStageSelection();

        void AddObject(StoryObject item)
        {
            var frame = ObjectFrame(item, selectable: true, depth: 0);
            if (frame != null) Stage.Children.Add(frame);
        }

        Border? ObjectFrame(StoryObject item, bool selectable, int depth)
        {
            if (!double.IsFinite(item.X + item.Y + item.Width + item.Height) || depth > 16 || item.IsVisualContainer) return null;
            var stateVisuals = PreviewStateVisuals(item);
            var width = Math.Max(1, Math.Abs(item.Width)); var height = Math.Max(1, Math.Abs(item.Height));
            var frame = new StageObjectFrame { Width = width, Height = height, Background = Brushes.Transparent, ToolTip = $"{item.Name} | {item.Kind}{(item.IsInherited ? " | inherited, read-only" : "")}{(item.InitialState == "Hidden" ? " | initial state Hidden; Normal artwork shown for editing" : "")}{(_statePreviewPart == item.PartName && _statePreviewLayer == item.LayerId && _statePreviewObjectId == item.Id && _statePreviewName != null ? " | preview " + _statePreviewName : "")}",
                IsHitTestVisible = selectable && !item.IsInherited, Cursor = item.CanEditBounds ? Cursors.SizeAll : Cursors.Hand, Tag = item, Focusable = true,
                RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform(double.IsFinite(item.Rotation) ? item.Rotation : 0) };
            System.Windows.Automation.AutomationProperties.SetName(frame, StageObjectFrame.NameFor(item));
            var content = new Grid();
            var visual = new Grid { Opacity = double.IsFinite(item.Opacity) ? Math.Clamp(item.Opacity, 0, 1) : 1 };
            var graphic = new Grid { IsHitTestVisible = false, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform(item.FlipX ? -1 : 1, item.FlipY ? -1 : 1) };
            if (stateVisuals.Count == 0) graphic.Children.Add(CreateShape(item, width, height));
            if (stateVisuals.Count == 0 && item.ImagePartName is string imagePart)
            {
                if (CachedImage(imagePart) is BitmapSource image) graphic.Children.Add(new Image { Source = image, Stretch = Stretch.Fill });
                else
                {
                    graphic.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(18, 90, 120, 140)), BorderBrush = new SolidColorBrush(Color.FromArgb(60, 90, 120, 140)), BorderThickness = new Thickness(1),
                        Child = new TextBlock { Text = _images.ContainsKey(imagePart) ? "Image unavailable" : "Loading image...", Foreground = Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(5), VerticalAlignment = System.Windows.VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center } });
                }
            }
            visual.Children.Add(graphic);
            if (stateVisuals.Count == 0 && item.ChoiceGlyph != null) visual.Children.Add(CreateChoiceGlyph(item.ChoiceGlyph, width, height));
            if (stateVisuals.Count == 0 && (item.TextRuns.Count > 0 || item.Text.Length > 0)) visual.Children.Add(CreateText(item));
            if (stateVisuals.Count > 0)
            {
                var stateCanvas = new Canvas { Width = width, Height = height, IsHitTestVisible = false };
                foreach (var child in stateVisuals.Where(child => child.IsVisible))
                    if (ObjectFrame(child, selectable: false, depth + 1) is Border childFrame) stateCanvas.Children.Add(childFrame);
                visual.Children.Add(stateCanvas);
            }
            content.Children.Add(visual);
            var outline = new Border { BorderBrush = Teal, BorderThickness = new Thickness(2), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            content.Children.Add(outline); frame.Child = content;
            if (selectable && !item.IsInherited) AddResizeHandle(content, frame, item);
            Canvas.SetLeft(frame, item.X); Canvas.SetTop(frame, item.Y);
            if (selectable && !item.IsInherited) AttachObjectDrag(frame, item);
            if (selectable) _stageItems.Add((item, frame, outline));
            return frame;
        }
    }

    private static Shape CreateShape(StoryObject item, double width, double height)
    {
        Shape shape = item.Geometry.ToLowerInvariant() switch
        {
            "ellipse" or "oval" => new Ellipse(),
            "roundrect" or "roundrectangle" => new Rectangle { RadiusX = Math.Min(width, height) * .12, RadiusY = Math.Min(width, height) * .12 },
            "pill" => new Rectangle { RadiusX = Math.Min(width, height) / 2, RadiusY = Math.Min(width, height) / 2 },
            "line" => new Line { X1 = 0, Y1 = 0, X2 = width, Y2 = height },
            _ => new Rectangle()
        };
        shape.Fill = FillBrush(item);
        shape.Stroke = ColorBrush(item.StrokeColor, Brushes.Transparent);
        shape.StrokeThickness = double.IsFinite(item.StrokeWidth) ? Math.Clamp(item.StrokeWidth, 0, 100) : 0;
        shape.IsHitTestVisible = false;
        return shape;
    }

    private static FrameworkElement CreateChoiceGlyph(StoryChoiceGlyph glyph, double width, double height)
    {
        var size = Math.Clamp(SafePositive(glyph.Size, 18), 8, Math.Max(8, Math.Min(width, height)));
        var canvas = new Canvas { Width = width, Height = height, IsHitTestVisible = false };
        var frame = glyph.Kind == "radio" ? (Shape)new Ellipse() : new Rectangle { RadiusX = 1, RadiusY = 1 };
        frame.Width = frame.Height = size;
        frame.Fill = ColorBrush(glyph.FillColor, Brushes.White);
        frame.Stroke = ColorBrush(glyph.StrokeColor, Brushes.Gray);
        frame.StrokeThickness = Math.Clamp(SafePositive(glyph.StrokeWidth, 1), .5, 10);
        var top = (height - size) / 2;
        Canvas.SetTop(frame, top); canvas.Children.Add(frame);
        if (glyph.IsSelected)
        {
            if (glyph.Kind == "radio")
            {
                var mark = new Ellipse { Width = size * .5, Height = size * .5, Fill = ColorBrush(glyph.MarkColor, Brushes.SteelBlue) };
                Canvas.SetLeft(mark, size * .25); Canvas.SetTop(mark, top + size * .25); canvas.Children.Add(mark);
            }
            else
            {
                var mark = new Polyline { Stroke = ColorBrush(glyph.MarkColor, Brushes.SteelBlue), StrokeThickness = Math.Max(1.5, size * .12), Points = new PointCollection { new(size * .2, top + size * .5), new(size * .43, top + size * .73), new(size * .82, top + size * .25) } };
                canvas.Children.Add(mark);
            }
        }
        return canvas;
    }

    private static Brush FillBrush(StoryObject item)
    {
        if (item.GradientStops.Count == 0) return ColorBrush(item.FillColor, Brushes.Transparent);
        var angle = (double.IsFinite(item.GradientAngle) ? item.GradientAngle : 0) * Math.PI / 180;
        var gradient = new LinearGradientBrush { StartPoint = new Point(.5 - .5 * Math.Cos(angle), .5 - .5 * Math.Sin(angle)), EndPoint = new Point(.5 + .5 * Math.Cos(angle), .5 + .5 * Math.Sin(angle)) };
        foreach (var stop in item.GradientStops)
            if (double.IsFinite(stop.Offset) && ColorBrush(stop.Color, Brushes.Transparent) is SolidColorBrush color)
                gradient.GradientStops.Add(new GradientStop(color.Color, Math.Clamp(stop.Offset, 0, 1)));
        return gradient;
    }

    private static FrameworkElement CreateText(StoryObject item)
    {
        var left = SafeMargin(item.MarginLeft); var top = SafeMargin(item.MarginTop);
        var width = Math.Max(.5, SafePositive(item.Width, 1) - left - SafeMargin(item.MarginRight));
        var height = Math.Max(.5, SafePositive(item.Height, 1) - top - SafeMargin(item.MarginBottom));
        // A Storyline text box is an anchor rectangle, not an unconditional
        // clipping rectangle. No-autofit text may extend beyond its bounds.
        // Measure with a finite wrap width and unlimited height, then anchor the
        // full text at top/center/bottom. The slide still clips at its own edges.
        var host = new Canvas { IsHitTestVisible = false, ClipToBounds = false, Margin = new Thickness(left, top, 0, 0) };
        var paragraphs = BuildParagraphs(1);
        paragraphs.Measure(new Size(width, double.PositiveInfinity));
        if (item.TextFitMode == "shrink" && paragraphs.DesiredSize.Height > height + .1)
        {
            // Shrinking is opt-in from the source (including placeholder
            // inheritance). Never silently shrink a no-autofit object.
            double low = .05, high = 1;
            for (var iteration = 0; iteration < 13; iteration++)
            {
                var trialScale = (low + high) / 2;
                var trial = BuildParagraphs(trialScale);
                trial.Measure(new Size(width, double.PositiveInfinity));
                if (trial.DesiredSize.Height <= height + .1) low = trialScale;
                else high = trialScale;
            }
            paragraphs = BuildParagraphs(low);
            paragraphs.Measure(new Size(width, double.PositiveInfinity));
        }
        var textHeight = paragraphs.DesiredSize.Height;
        paragraphs.Width = width; paragraphs.Height = textHeight;
        Canvas.SetTop(paragraphs, item.VerticalAlignment.ToLowerInvariant() switch { "center" => (height - textHeight) / 2, "bottom" => height - textHeight, _ => 0 });
        host.Children.Add(paragraphs);
        return host;

        StackPanel BuildParagraphs(double scale)
        {
            var result = new StackPanel { Width = width };
            if (item.Paragraphs.Count > 0)
            {
                foreach (var paragraph in item.Paragraphs)
                {
                    var block = NewTextBlock(paragraph.Alignment);
                    block.TextWrapping = item.WordWrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
                    block.Margin = new Thickness(0, SafeMargin(paragraph.SpaceBefore) * 96 / 72 * scale, 0, SafeMargin(paragraph.SpaceAfter) * 96 / 72 * scale);
                    var firstRun = paragraph.Runs.FirstOrDefault();
                    if (firstRun != null)
                    {
                        block.FontSize = Math.Clamp(SafePositive(firstRun.FontSize, 12) * 96 / 72 * scale, 1, 700);
                        block.Foreground = ColorBrush(firstRun.Color, Brushes.Black);
                    }
                    if (paragraph.BulletText.Length > 0) block.Inlines.Add(new Run(paragraph.BulletText));
                    AddRuns(block, paragraph.Runs, trimParagraphDelimiter: true, scale);
                    if (block.Inlines.Count == 0) block.Inlines.Add(new Run("\u200B"));
                    result.Children.Add(block);
                }
            }
            else
            {
                var block = NewTextBlock("Left");
                block.TextWrapping = item.WordWrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
                if (item.TextRuns.Count > 0) AddRuns(block, item.TextRuns, trimParagraphDelimiter: false, scale);
                else { block.FontSize *= scale; block.Text = item.Text; }
                result.Children.Add(block);
            }
            return result;
        }
    }

    private static TextBlock NewTextBlock(string alignment) => new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black, FontFamily = new FontFamily("Arial"), FontSize = 16,
        TextAlignment = alignment.ToLowerInvariant() switch { "center" => TextAlignment.Center, "right" => TextAlignment.Right, "justify" => TextAlignment.Justify, _ => TextAlignment.Left } };

    private static void AddRuns(TextBlock block, IReadOnlyList<StoryTextRun> runs, bool trimParagraphDelimiter, double scale = 1)
    {
        var combined = string.Concat(runs.Select(run => run.Text));
        var remaining = combined.Length;
        // A native paragraph's terminal CRLF separates blocks. Rendering it
        // again as a line break would introduce an extra blank line.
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
            var inline = new Run(run.Text[..length]) { FontSize = Math.Clamp(SafePositive(run.FontSize, 12) * 96 / 72 * scale * (raised || lowered ? .65 : 1), 1, 700),
                FontWeight = run.Bold ? FontWeights.Bold : FontWeights.Normal, FontStyle = run.Italic ? FontStyles.Italic : FontStyles.Normal,
                Foreground = ColorBrush(run.Color, Brushes.Black) };
            if (raised || lowered) inline.BaselineAlignment = raised ? BaselineAlignment.Superscript : BaselineAlignment.Subscript;
            if (run.Underline || run.Strikeout)
            {
                inline.TextDecorations = new TextDecorationCollection();
                if (run.Underline) foreach (var decoration in TextDecorations.Underline) inline.TextDecorations.Add(decoration);
                if (run.Strikeout) foreach (var decoration in TextDecorations.Strikethrough) inline.TextDecorations.Add(decoration);
            }
            if (!string.IsNullOrWhiteSpace(run.FontFamily) && run.FontFamily.IndexOfAny([':', '/', '\\', '#']) < 0)
            {
                try { inline.FontFamily = new FontFamily(run.FontFamily); }
                catch (ArgumentException) { /* Keep Arial for malformed or unsupported names. */ }
            }
            block.Inlines.Add(inline);
        }
    }

    private async Task PrepareSlideImagesAsync()
    {
        if (_project is null || _slide is null) return;
        var project = _project; var serial = ++_imageLoadSerial;
        var parts = WithStateVisuals(VisibleStageObjects()).Select(x => x.ImagePartName).Append(_slide.BackgroundImagePartName).Where(x => x is not null).Cast<string>().Distinct(StringComparer.Ordinal).ToArray();
        if (parts.All(_images.ContainsKey)) { ImageLoadText.Text = "Ctrl+wheel zoom | middle-drag pan"; return; }
        ImageLoadText.Text = "Loading embedded images...";
        await _imageLoadGate.WaitAsync();
        try
        {
            if (!ReferenceEquals(_project, project)) return;
            var missing = parts.Where(part => !_images.ContainsKey(part)).ToArray();
            // Security review N1: decode one picture at a time and stop at the session budget, so a slide of many large
            // pictures never holds more than the budget (each decode is itself bounded to 4096 x 4096).
            var remaining = Math.Max(0, MaxCachedImageBytes - _cachedImageBytes);
            var loaded = await Task.Run(() =>
            {
                var result = new List<(string Part, BitmapSource? Image)>(); long used = 0;
                foreach (var part in missing)
                {
                    BitmapSource? image = used >= remaining ? null : ReadProjectImage(project, part);
                    if (image != null)
                    {
                        var size = (long)image.PixelWidth * image.PixelHeight * 4;
                        if (used + size > remaining) image = null; else used += size;
                    }
                    result.Add((part, image));
                }
                return result.ToArray();
            });
            if (!ReferenceEquals(_project, project)) return;
            foreach (var entry in loaded)
            {
                // Security review T-M2: the session's decoded pictures share one memory budget; past it a placeholder shows.
                var image = entry.Image;
                if (image != null)
                {
                    var size = (long)image.PixelWidth * image.PixelHeight * 4;
                    if (_cachedImageBytes + size > MaxCachedImageBytes) image = null; else _cachedImageBytes += size;
                }
                _images[entry.Part] = image;
            }
            if (serial == _imageLoadSerial)
            {
                if (!_dragInProgress && !_marqueeActive) RenderStage();
                ImageLoadText.Text = loaded.Any(x => x.Image is null) ? "Some images could not be rendered | see media" : "Ctrl+wheel zoom | middle-drag pan";
            }
        }
        catch (Exception) { if (serial == _imageLoadSerial) ImageLoadText.Text = "Image rendering unavailable for this slide"; }
        finally { _imageLoadGate.Release(); }
    }

    private BitmapSource? CachedImage(string partName) => _images.TryGetValue(partName, out var image) ? image : null;
    private static BitmapSource? ReadProjectImage(StoryProject project, string partName)
    {
        // Asset-library pictures are referenced as "asset:<id>", which has no extension; judge the resolved media file name.
        try { return Bitmap(project.GetMediaBytes(partName), project.MediaPartName(partName) ?? partName); }
        catch (Exception) { return null; }
    }

    private static BitmapSource? MetafileBitmap(byte[] bytes)
    {
        // GDI+ supplies the Windows vector-image codec missing from WPF.
        // The project stays untouched; only the canvas preview is rasterized.
        try
        {
            using var source = new MemoryStream(bytes, writable: false);
            using var vector = new System.Drawing.Imaging.Metafile(source);
            var scale = Math.Min(1, 4096.0 / Math.Max(vector.Width, vector.Height));
            var width = Math.Max(1, (int)(vector.Width * scale));
            var height = Math.Max(1, (int)(vector.Height * scale));
            using var raster = new System.Drawing.Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var graphics = System.Drawing.Graphics.FromImage(raster))
            {
                graphics.Clear(System.Drawing.Color.Transparent);
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.DrawImage(vector, new System.Drawing.Rectangle(0, 0, width, height));
            }
            using var png = new MemoryStream();
            raster.Save(png, System.Drawing.Imaging.ImageFormat.Png); png.Position = 0;
            var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.StreamSource = png; image.EndInit(); image.Freeze(); return image;
        }
        catch (Exception) { return null; }
    }
    // Security review T-M2: course pictures are decoded only by the built-in decoder their signature names, when their file
    // extension is a picture extension of the same family (raster or metafile), only after the header shows at most 16 megapixels, and at most 4096 pixels on a side; GDI+ sees only real
    // .emf/.wmf parts. Anything else shows a placeholder.
    internal const long MaxPreviewPixels = 16L * 1024 * 1024;
    internal const int MaxPreviewEdge = 4096;
    private const long MaxCachedImageBytes = 512L * 1024 * 1024;
    private long _cachedImageBytes;
    internal enum PreviewImageKind { Unknown, Png, Jpeg, Gif, Bmp, Metafile }

    internal static PreviewImageKind SniffPreviewImage(byte[] bytes)
    {
        bool Starts(params byte[] magic) => bytes.Length >= magic.Length && magic.Select((value, index) => bytes[index] == value).All(match => match);
        if (Starts(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)) return PreviewImageKind.Png;
        if (Starts(0xFF, 0xD8, 0xFF)) return PreviewImageKind.Jpeg;
        if (Starts(0x47, 0x49, 0x46, 0x38, 0x37, 0x61) || Starts(0x47, 0x49, 0x46, 0x38, 0x39, 0x61)) return PreviewImageKind.Gif;
        if (bytes.Length >= 26 && Starts(0x42, 0x4D)) return PreviewImageKind.Bmp;
        if (bytes.Length >= 44 && Starts(0x01, 0x00, 0x00, 0x00) && bytes[40] == 0x20 && bytes[41] == 0x45 && bytes[42] == 0x4D && bytes[43] == 0x46) return PreviewImageKind.Metafile;
        if (Starts(0xD7, 0xCD, 0xC6, 0x9A) || (bytes.Length >= 18 && (Starts(0x01, 0x00, 0x09, 0x00) || Starts(0x02, 0x00, 0x09, 0x00)))) return PreviewImageKind.Metafile;
        return PreviewImageKind.Unknown;
    }

    private static PreviewImageKind ExpectedPreviewKind(string? partName) => System.IO.Path.GetExtension(partName ?? "").ToLowerInvariant() switch
    {
        ".png" => PreviewImageKind.Png, ".jpg" or ".jpeg" => PreviewImageKind.Jpeg, ".gif" => PreviewImageKind.Gif, ".bmp" => PreviewImageKind.Bmp,
        ".emf" or ".wmf" => PreviewImageKind.Metafile, _ => PreviewImageKind.Unknown
    };

    /// <summary>A preview of one course picture or stored thumbnail, or null (a placeholder). With no part name only raster formats are read.</summary>
    internal static BitmapSource? Bitmap(byte[]? bytes, string? partName = null)
    {
        if (bytes is null || bytes.Length == 0) return null;
        try
        {
            var kind = SniffPreviewImage(bytes);
            // Storyline often stores a PNG under a .jpg name (659 of the corpus pictures) and the reverse, so any raster name
            // admits any built-in raster decoder; a metafile needs a metafile name and signature.
            var expected = ExpectedPreviewKind(partName);
            if (kind == PreviewImageKind.Unknown || (partName != null && (expected == PreviewImageKind.Unknown || (expected == PreviewImageKind.Metafile) != (kind == PreviewImageKind.Metafile)))) return null;
            if (kind == PreviewImageKind.Metafile) return partName != null ? MetafileBitmap(bytes) : null;
            using var stream = new MemoryStream(bytes, writable: false);
            var decoder = CreatePreviewDecoder(kind, stream);
            if (decoder.Frames.Count < 1) return null;
            var frame = decoder.Frames[0];
            long width = frame.PixelWidth, height = frame.PixelHeight;
            if (width < 1 || height < 1 || width * height > MaxPreviewPixels) return null;
            var scale = Math.Min(1.0, (double)MaxPreviewEdge / Math.Max(width, height));
            BitmapSource source = scale < 1 ? new TransformedBitmap(frame, new ScaleTransform(scale, scale)) : frame;
            var copy = new WriteableBitmap(new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0));
            copy.Freeze(); return copy;
        }
        catch (Exception) { return null; }
    }

    private void AttachObjectDrag(Border frame, StoryObject item)
    {
        Point origin = default;
        StoryObject[] dragItems = [];
        double deltaX = 0, deltaY = 0;
        bool dragging = false, moved = false;
        frame.MouseLeftButtonDown += (_, e) =>
        {
            if (_loading || _busy || ReferenceCheck.IsChecked == true) return;
            if (HasDrafts) { ResolveDrafts(); e.Handled = true; return; }
            if (_slide is not null && item.LayerId != _layerId) { SetSlide(_slide, item.LayerId, item.Id); e.Handled = true; return; }
            SelectStageObject(item.Id, Keyboard.Modifiers, preserveSelected: true); frame.Focus(); e.Handled = true;
            if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0) return;
            dragItems = SelectedObjects();
            if (_project?.CanMoveObjects(dragItems) != true || !Stage.Children.Contains(frame)) return;
            origin = e.GetPosition(Stage); deltaX = deltaY = 0;
            dragging = frame.CaptureMouse(); _dragInProgress = dragging; moved = false;
        };
        frame.MouseMove += (_, e) =>
        {
            if (!dragging || e.LeftButton != MouseButtonState.Pressed) return;
            var point = e.GetPosition(Stage); var dx = point.X - origin.X; var dy = point.Y - origin.Y;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) { if (Math.Abs(dx) >= Math.Abs(dy)) dy = 0; else dx = 0; }
            if (!moved && Math.Abs(dx) + Math.Abs(dy) < 3) return;
            moved = true; deltaX = dx; deltaY = dy;
            foreach (var entry in _stageItems.Where(entry => dragItems.Any(o => o.Id == entry.Item.Id && o.LayerId == entry.Item.LayerId)))
            {
                Canvas.SetLeft(entry.Frame, entry.Item.X + dx); Canvas.SetTop(entry.Frame, entry.Item.Y + dy);
            }
            var wasLoading = _loading; _loading = true; XBox.Text = Number((_object?.X ?? item.X) + dx); YBox.Text = Number((_object?.Y ?? item.Y) + dy); _loading = wasLoading;
        };
        frame.MouseLeftButtonUp += (_, e) =>
        {
            if (!dragging) return;
            dragging = false; _dragInProgress = false; frame.ReleaseMouseCapture(); e.Handled = true;
            if (!moved || _project is null) { RenderStage(); return; }
            try
            {
                _project.MoveObjects(dragItems, deltaX, deltaY);
                ReferenceCheck.IsChecked = false;
                RefreshProject(_slide?.PartName, _object?.Id); SetStatus("Selected objects moved. Save a copy to write your changes.");
            }
            catch (Exception error) { RefreshProject(_slide?.PartName, item.Id); ShowError("Could not move this object", error); }
        };
        frame.LostMouseCapture += (_, _) =>
        {
            if (!dragging) return;
            dragging = false; _dragInProgress = false;
            RefreshProject(_slide?.PartName, item.Id); SetStatus("Object move cancelled.");
        };
    }

    private void SelectObjectById(string id)
    {
        SelectTimelineObject(id, Keyboard.Modifiers);
        var choice = ObjectList.Items.Cast<ObjectChoice>().FirstOrDefault(x => x.Item.Id == id);
        if (choice != null) ObjectList.ScrollIntoView(choice);
        if (!_busy && !HasDrafts) Stage.Focus();
    }
    private void UpdateStageSelection()
    {
        var canMoveSelection = _project?.CanMoveObjects(SelectedObjects()) == true;
        foreach (var (item, frame, outline) in _stageItems)
        {
            var selected = !item.IsInherited && IsObjectSelected(item);
            outline.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            frame.Cursor = selected && canMoveSelection || item.CanEditBounds ? Cursors.SizeAll : Cursors.Hand;
            if (frame.Child is Grid grid)
                foreach (var handle in grid.Children.OfType<System.Windows.Controls.Primitives.Thumb>())
                    handle.Visibility = selected && _selectedObjectIds.Count == 1 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void RenderTimeline()
    {
        TimelineGrid.Children.Clear(); TimelineGrid.RowDefinitions.Clear(); TimelineGrid.ColumnDefinitions.Clear();
        if (_slide is null) return;
        var items = CurrentObjects();
        var minimum = _slide.Layers.FirstOrDefault(l => l.Id == _layerId)?.MinimumTimelineMilliseconds ?? 5000;
        var duration = Math.Max(minimum, items.Select(x => Math.Max(0, x.StartMs) + Math.Max(0, x.DurationMs)).DefaultIfEmpty(minimum).Max());
        if (!double.IsFinite(duration)) duration = 5000;
        TimelineInfo.Text = $"{Counted.Of(items.Count, "object", "objects")} | {Number(duration / 1000)} s | read-only timing";
        TimelineGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        TimelineGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(650) });
        TimelineGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
        var ruler = new Canvas { Width = 650, Height = 22 };
        for (var tick = 0; tick <= 4; tick++)
        {
            var label = new TextBlock { Text = Number(duration * tick / 4000) + " s", FontSize = 10, Foreground = Muted };
            Canvas.SetLeft(label, tick * 650.0 / 4 - (tick == 4 ? 20 : 0)); ruler.Children.Add(label);
        }
        Grid.SetColumn(ruler, 1); TimelineGrid.Children.Add(ruler);
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index]; var row = index + 1;
            TimelineGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(29) });
            var label = new TextBlock { Text = string.IsNullOrWhiteSpace(item.Name) ? item.Kind : item.Name, FontSize = 11, Foreground = IsObjectSelected(item) ? Teal : Ink,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 5, 10, 3), Cursor = Cursors.Hand, ToolTip = item.Name };
            label.MouseLeftButtonDown += (_, _) => SelectObjectById(item.Id); Grid.SetRow(label, row); TimelineGrid.Children.Add(label);
            var track = new Canvas { Width = 650, Height = 29, Background = row % 2 == 0 ? new SolidColorBrush(Color.FromRgb(248, 246, 241)) : Brushes.White };
            var start = Math.Clamp(item.StartMs / duration * 650, 0, 650);
            var width = Math.Clamp(item.DurationMs / duration * 650, 4, Math.Max(4, 650 - start));
            if (!double.IsFinite(start)) start = 0; if (!double.IsFinite(width)) width = 4;
            var bar = new Border { Width = width, Height = 17, Background = IsObjectSelected(item) ? Teal : new SolidColorBrush(Color.FromRgb(163, 181, 160)), CornerRadius = new CornerRadius(3), Cursor = Cursors.Hand,
                ToolTip = $"{item.Name}\nStart {Number(item.StartMs / 1000)} s | duration {Number(item.DurationMs / 1000)} s" };
            Canvas.SetLeft(bar, start); Canvas.SetTop(bar, 5); track.Children.Add(bar);
            bar.MouseLeftButtonDown += (_, _) => SelectObjectById(item.Id); Grid.SetColumn(track, 1); Grid.SetRow(track, row); TimelineGrid.Children.Add(track);
        }
    }

    private void Reference_Changed(object sender, RoutedEventArgs e) { if (Stage is not null) RenderReference(); }
    private void RenderReference()
    {
        var show = ReferenceCheck.IsChecked == true && _project is not null && _slide is not null;
        ReferenceImage.Source = show ? Bitmap(_project!.GetSlideThumbnail(_slide!)) : null;
        ReferenceImage.Visibility = show && ReferenceImage.Source is not null ? Visibility.Visible : Visibility.Collapsed;
        Stage.Visibility = ReferenceImage.Visibility == Visibility.Visible ? Visibility.Hidden : Visibility.Visible;
        StageHint.Text = show ? _slide?.IsChanged == true ? "Stored reference | captured before edits" : "Stored reference | original thumbnail" : "Editable layout | approximate rendering";
    }

    private void FitStage()
    {
        if (_slide is null || StageScroll.ActualWidth <= 50 || StageScroll.ActualHeight <= 50) return;
        var scale = Math.Min((StageScroll.ActualWidth - 48) / StageSurface.Width, (StageScroll.ActualHeight - 48) / StageSurface.Height);
        SetZoom(scale, fit: true);
    }
    private void SetZoom(double scale, bool fit = false)
    {
        if (_slide is null || !double.IsFinite(scale)) return;
        var oldZoom = _zoom;
        var centerX = StageSurface.Width * oldZoom <= StageScroll.ViewportWidth ? StageSurface.Width / 2 : (StageScroll.HorizontalOffset + StageScroll.ViewportWidth / 2) / oldZoom;
        var centerY = StageSurface.Height * oldZoom <= StageScroll.ViewportHeight ? StageSurface.Height / 2 : (StageScroll.VerticalOffset + StageScroll.ViewportHeight / 2) / oldZoom;
        _fitView = fit; _zoom = Math.Clamp(scale, .05, 4);
        StageScale.ScaleX = StageScale.ScaleY = _zoom;
        ZoomText.Text = $"{_zoom * 100:0}%"; FitButton.FontWeight = fit ? FontWeights.Bold : FontWeights.Normal;
        Dispatcher.BeginInvoke(() =>
        {
            if (fit) { StageScroll.ScrollToHorizontalOffset(0); StageScroll.ScrollToVerticalOffset(0); }
            else { StageScroll.ScrollToHorizontalOffset(centerX * _zoom - StageScroll.ViewportWidth / 2); StageScroll.ScrollToVerticalOffset(centerY * _zoom - StageScroll.ViewportHeight / 2); }
        }, DispatcherPriority.Loaded);
    }
    private void ChangeZoom(double factor) { if (_slide is not null) SetZoom(_zoom * factor); }
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => ChangeZoom(1 / 1.2);
    private void ZoomIn_Click(object sender, RoutedEventArgs e) => ChangeZoom(1.2);
    private void Fit_Click(object sender, RoutedEventArgs e) => FitStage();
    private void ActualSize_Click(object sender, RoutedEventArgs e) => SetZoom(1);
    private void StageScroll_SizeChanged(object sender, SizeChangedEventArgs e) { if (_fitView && _slide is not null) FitStage(); }
    private void StageScroll_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        e.Handled = true; ChangeZoom(e.Delta > 0 ? 1.15 : 1 / 1.15);
    }
    private void StageScroll_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle || _slide is null) return;
        _panning = StageScroll.CaptureMouse(); _panOrigin = e.GetPosition(StageScroll);
        _panHorizontal = StageScroll.HorizontalOffset; _panVertical = StageScroll.VerticalOffset;
        StageScroll.Cursor = Cursors.ScrollAll; e.Handled = true;
    }
    private void StageScroll_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_panning) return;
        if (e.MiddleButton != MouseButtonState.Pressed) { EndPan(); return; }
        var point = e.GetPosition(StageScroll);
        StageScroll.ScrollToHorizontalOffset(_panHorizontal + _panOrigin.X - point.X);
        StageScroll.ScrollToVerticalOffset(_panVertical + _panOrigin.Y - point.Y); e.Handled = true;
    }
    private void StageScroll_MouseUp(object sender, MouseButtonEventArgs e) { if (_panning && e.ChangedButton == MouseButton.Middle) { EndPan(); e.Handled = true; } }
    private void EndPan() { _panning = false; StageScroll.ReleaseMouseCapture(); StageScroll.Cursor = Cursors.Arrow; }

    private static double SafeMargin(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 10000) : 0;
    private static double SafePositive(double value, double fallback) => double.IsFinite(value) && value > 0 ? value : fallback;
    private static Brush ColorBrush(string? value, Brush fallback)
    {
        if (string.IsNullOrWhiteSpace(value) || value[0] != '#') return fallback;
        try { var color = (Color)ColorConverter.ConvertFromString(value); var brush = new SolidColorBrush(color); brush.Freeze(); return brush; }
        catch (Exception) { return fallback; }
    }
}
