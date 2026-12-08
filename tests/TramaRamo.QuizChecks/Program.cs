using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using TramaRamo.App;
using TramaRamo.Core;

internal static class QuizChecks
{
    private static readonly List<Case> Cases = [];
    private static readonly List<object> Inventory = [];
    private static readonly List<object> Images = [];
    private static readonly List<(string Label, BitmapSource Image)> BaseCaptures = [];
    private static string _root = "", _output = "";
    private static readonly string Source = CorpusPaths.Resolve(@"{cmm125-2017}\M5\Sample Quiz Module 5.story");
    private static int _imageObjects, _posters, _choices, _containers, _owners;

    [STAThread]
    public static int Main(string[] args)
    {
        _root = Path.GetFullPath(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
        _output = Path.Combine(_root, "work", "storycanvas-v031"); Directory.CreateDirectory(_output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        try { Resources(app); RunProject(); }
        catch (Exception error) { Cases.Add(new("Harness initialization", false, error.ToString())); }
        var result = new
        {
            timestamp_utc = DateTimeOffset.UtcNow, source = Source,
            app_sha256 = Hash(typeof(MainWindow).Assembly.Location), core_sha256 = Hash(typeof(StoryProject).Assembly.Location),
            passed = Cases.Count(x => x.Passed), failed = Cases.Count(x => !x.Passed),
            inspected_owners = _owners, image_objects = _imageObjects, video_posters = _posters, choice_controls = _choices, logical_containers = _containers,
            approach = "Independent ZIP/XML inventory, reverse resource-stem decoding, byte hashes, real WPF image decoding, rendered object/label/glyph inspection and actual stage captures. Plain Application; unshown MainWindow; no native OS or vendor-app automation.",
            cases = Cases, owners = Inventory, images = Images,
            internal_capture_directory = _output,
            limitations = "Checks establish that authored assets and initial quiz controls are present in StoryCanvas. They do not establish native pixel equivalence, interactive scoring, playback, all state transitions, or native acceptance of edited packages. A selected answer is rendered only when the source initial state requests it."
        };
        var docs = Path.Combine(_root, "StoryCanvas", "docs");
        CorpusPaths.WriteAllText(Path.Combine(docs, "quiz-v031-check-results.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        CorpusPaths.WriteAllText(Path.Combine(docs, "quiz-v031-check-results.md"), $"# Quiz rendering checks for 0.3.1\n\nRan {DateTime.UtcNow:yyyy-MM-dd}. **{result.passed} checks passed; {result.failed} failed.**\n\nThe M5 source was inspected through independent ZIP/XML inventory and the actual WPF renderer. {_owners} base-slide/layer owners, {_imageObjects} authored image objects (including {_posters} video posters), {_choices} choice controls, and {_containers} logical interaction containers were checked. Original bytes were hashed before and after inspection.\n\n| Check | Result |\n| --- | --- |\n" + string.Join("\n", Cases.Select(x => $"| {x.Name} | {(x.Passed ? "Passed" : "FAILED: " + x.Detail.Split('\n')[0].Replace("|", "/"))} |")) + "\n\nAll 13 base slides have full-resolution internal stage captures; authored layers are also captured. `work/storycanvas-v031/m5-contact-sheet.png` collects base slides for visual review. Captures are development evidence and are not bundled in the download.\n\nResource names are independently decoded from base 62 and compared to declared media GUID fields and relationship targets. Returned asset bytes are hashed against the exact ZIP member. Bitmap decoding, rendered image pixels, radio labels and glyphs, source initial selection, and omission of logical-container rectangles are checked. These are presence and integrity checks, not a claim of native visual equivalence, scoring, interaction playback, or complete state support. Machine-readable owner/asset details are in the JSON report.\n");
        Console.WriteLine(JsonSerializer.Serialize(new { result.passed, result.failed, _owners, _imageObjects, _posters, _choices, _containers, errors = Cases.Where(x => !x.Passed) }));
        app.Shutdown(); return result.failed == 0 ? 0 : 1;
    }

    private static void RunProject()
    {
        var before = Hash(Source);
        using var zip = ZipFile.OpenRead(Source);
        var story = Xml(zip, "story/story.xml");
        var metadata = story.Descendants().Where(x => x.Name.LocalName == "media" && x.Attribute("g") != null).ToDictionary(x => A(x, "g"), StringComparer.OrdinalIgnoreCase);
        var resourceIndex = zip.Entries.Where(x => IsImage(x.FullName)).GroupBy(x => DecodeStem(Path.GetFileNameWithoutExtension(x.FullName))).ToDictionary(x => x.Key, x => x.ToArray());
        var relationships = Xml(zip, "story/_rels/story.xml.rels").Descendants().Where(x => x.Name.LocalName == "Relationship").ToDictionary(x => A(x, "Id"), x => Resolve("story/story.xml", A(x, "Target")));
        var rawScenes = story.Descendants().Where(x => x.Name.LocalName == "scene" && x.Parent?.Name.LocalName is "sceneLst" or "bankLst").ToArray();
        var rawParts = rawScenes.SelectMany(x => Child(x, "sldIdLst")?.Elements() ?? []).Select(x => relationships[x.Value.Trim()]).ToArray();
        var project = StoryProject.Open(Source);
        var window = new MainWindow { Width = 1280, Height = 800 };
        Call(window, "ApplyProject", project); Call(window, "SetWorkspaceMode", false); Layout(window);
        try
        {
            Check("Independent source inventory matches 13 slides, authored scene order, and every layer", () =>
            {
                Require(rawParts.Length == 13 && project.Slides.Count == 13, "M5 should contain 13 authored slides");
                Require(project.Slides.Select(x => x.PartName).SequenceEqual(rawParts), "Slide order differs from scene relationship references");
                var rawLayers = rawParts.Sum(x => Child(Xml(zip, x), "sldLayerLst")?.Elements().Count(x => x.Name.LocalName is "sldLayer" or "feedBackLayer") ?? 0);
                Require(rawLayers == project.Slides.Sum(x => x.Layers.Count), "Layer inventory differs from source");
                Require(project.CanvasWidth == 720 && project.CanvasHeight == 540, "Unexpected M5 slide dimensions");
            });
            foreach (var slide in project.Slides)
            {
                var source = Xml(zip, slide.PartName);
                InspectOwner(slide, "", source, $"m5-slide-{slide.Index:00}");
                foreach (var layer in slide.Layers)
                {
                    var raw = Child(source, "sldLayerLst")!.Elements().Single(x => A(x, "g") == layer.Id);
                    InspectOwner(slide, layer.Id, raw, $"m5-slide-{slide.Index:00}-layer-{slide.Layers.ToList().IndexOf(layer) + 1:00}");
                }
            }
            Check("All base slides have nonempty 720 by 540 stage captures", () =>
            {
                Require(BaseCaptures.Count == 13 && BaseCaptures.All(x => x.Image.PixelWidth == 720 && x.Image.PixelHeight == 540 && PixelVariation(x.Image)), "Missing or blank slide captures");
                ContactSheet();
            });
            Check("Inspection and rendering preserve the original project bytes and clean edit state", () => Require(before == Hash(Source) && !project.IsDirty, "Source changed during inspection"));

            void InspectOwner(StorySlide slide, string layerId, XElement sourceOwner, string capture)
            {
                _owners++;
                Check($"Slide {slide.Index:00}{(layerId.Length > 0 ? " / " + slide.Layers.Single(x => x.Id == layerId).Name : " base")}: images, choice labels, glyphs and stage", () =>
                {
                    Call(window, "SetSlide", slide, layerId, "", 0); LoadImages(window); Call(window, "SetObject", null, 0); Layout(window);
                    var stage = Control<Canvas>(window, "Stage");
                    var models = layerId.Length == 0 ? slide.Objects : slide.Layers.Single(x => x.Id == layerId).Objects;
                    var authored = Child(sourceOwner, "shapeLst")?.Elements().ToArray() ?? [];
                    var snapshot = Capture(stage, capture);
                    if (layerId.Length == 0) BaseCaptures.Add(($"{slide.Index:00}  {slide.Name}", snapshot));
                    var sourceImages = authored.Where(x => x.Name.LocalName is "pic" or "backPic" || x.Name.LocalName is "video" or "actSubFrm" && A(x, "thumbG").Length > 0).ToArray();
                    foreach (var sourceImage in sourceImages)
                    {
                        var id = A(sourceImage, "g"); var model = models.Single(x => x.Id == id);
                        var asset = sourceImage.Name.LocalName is "video" or "actSubFrm" ? A(sourceImage, "thumbG") : A(sourceImage, "assetG");
                        Require(metadata.TryGetValue(asset, out var declared), "Image asset is not declared: " + asset);
                        var prefix = GuidPrefix(asset);
                        Require(resourceIndex.TryGetValue(prefix, out var candidates) && candidates.Length == 1, "Image resource name is missing or ambiguous for " + asset);
                        var expected = candidates![0];
                        var relPart = slide.PartName.Replace("/slides/", "/slides/_rels/") + ".rels";
                        var allowed = Xml(zip, relPart).Descendants().Where(x => x.Name.LocalName == "Relationship").Select(x => Resolve(slide.PartName, A(x, "Target"))).ToArray();
                        Require(allowed.Contains(expected.FullName, StringComparer.Ordinal), "GUID-named resource is not a relationship target");
                        Require(model.ImagePartName != null, "Authored image did not receive an image reference: " + model.Name);
                        var bytes = project.GetMediaBytes(model.ImagePartName!);
                        var original = Bytes(expected);
                        Require(bytes != null && SHA256.HashData(bytes).SequenceEqual(SHA256.HashData(original)), "Asset bytes do not match the exact GUID-named ZIP member");
                        var bitmap = StaticCall("ReadProjectImage", project, model.ImagePartName) as BitmapSource;
                        Require(bitmap != null && bitmap.PixelWidth > 0 && bitmap.PixelHeight > 0 && PixelVariation(bitmap), "Image did not decode into nonempty bitmap pixels");
                        if (model.IsVisible)
                        {
                            var frame = StageFrame(stage, id);
                            var cached = window.GetType().GetField("_images", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window) as System.Collections.IDictionary;
                            Require(Descendants(frame).OfType<Image>().Any(x => x.Source is BitmapSource b && b.PixelWidth > 0 && b.PixelHeight > 0), $"Decoded image was not inserted into its rendered object frame: {model.Kind} {model.Name} id={id} ref={model.ImagePartName} states={model.StateVisuals.Count} cached={(cached?[model.ImagePartName!] is BitmapSource ? "bitmap" : "missing")} stageStatus={Control<TextBlock>(window, "ImageLoadText").Text}; texts={string.Join(" | ", Descendants(frame).OfType<TextBlock>().Select(BlockText))}");
                        }
                        _imageObjects++; if (sourceImage.Name.LocalName is "video" or "actSubFrm") _posters++;
                        Images.Add(new { slide = slide.Index, layer = layerId, object_id = id, asset_guid = asset, member = expected.FullName, declared_original_bytes = A(declared!, "bytes"), member_bytes = original.Length, sha256 = Convert.ToHexString(SHA256.HashData(original)), width = bitmap!.PixelWidth, height = bitmap.PixelHeight });
                    }
                    var choices = authored.Where(x => x.Name.LocalName is "radio" or "checkBox" or "checkbox" or "check").ToArray();
                    foreach (var choice in choices)
                    {
                        var model = models.Single(x => x.Id == A(choice, "g"));
                        var states = Child(choice, "stateLst")?.Elements().ToArray() ?? [];
                        var normal = states.FirstOrDefault(x => A(x, "name").Equals("Normal", StringComparison.OrdinalIgnoreCase));
                        var initial = A(choice, "initState"); if (initial.Length == 0) initial = "Normal";
                        var selected = states.FirstOrDefault(x => A(x, "name").Equals(initial, StringComparison.OrdinalIgnoreCase));
                        XElement? StateRoot(XElement? state) => Child(state, "shapeLst")?.Elements().FirstOrDefault(x => A(x, "g") == A(state, "defG"));
                        var label = RichLabel(StateRoot(selected)); if (label.Length == 0) label = RichLabel(StateRoot(normal)); if (label.Length == 0) label = RichLabel(choice);
                        Require(label.Length > 0, "Source choice has no independently readable label");
                        var frame = StageFrame(stage, model.Id);
                        Require(Descendants(frame).OfType<TextBlock>().Select(BlockText).Any(x => Normalize(x) == Normalize(label)), "Choice label is absent from the stage: " + label);
                        var glyphFrame = Descendants(frame).OfType<Border>().FirstOrDefault(x => x.Tag is StoryObject o && o.ChoiceGlyph != null) ?? (model.ChoiceGlyph != null ? frame : null);
                        Require(glyphFrame != null && glyphFrame.Tag is StoryObject glyphModel && glyphModel.ChoiceGlyph != null, "Choice has no rendered initial glyph");
                        var glyph = ((StoryObject)glyphFrame!.Tag).ChoiceGlyph!;
                        Require(glyph.IsSelected == (initial.Equals("Selected", StringComparison.OrdinalIgnoreCase) || initial.Equals("Checked", StringComparison.OrdinalIgnoreCase)), "Choice selection was derived from something other than its source initial state");
                        Require(Descendants(glyphFrame).OfType<System.Windows.Shapes.Shape>().Any(x => glyph.Kind == "radio" ? x is System.Windows.Shapes.Ellipse : x is System.Windows.Shapes.Rectangle), "Choice has no visible radio/checkbox outline");
                        if (glyph.Kind == "radio" && glyph.IsSelected) Require(Descendants(glyphFrame).OfType<System.Windows.Shapes.Ellipse>().Count() >= 2, "Initially selected radio has no visible selected mark");
                        _choices++;
                    }
                    var containers = authored.Where(x => x.Name.LocalName.EndsWith("Intr", StringComparison.Ordinal) && Child(x, "childLst")?.Elements().Any(x => x.Name.LocalName == "g") == true).ToArray();
                    foreach (var logical in containers)
                    {
                        var model = models.Single(x => x.Id == A(logical, "g"));
                        Require(model.IsVisualContainer, "Logical interaction container was not identified");
                        Require(!stage.Children.OfType<Border>().Any(x => x.Tag is StoryObject o && o.Id == model.Id), "Logical interaction container produced an empty stage rectangle");
                        _containers++;
                    }
                    Require(!Descendants(stage).OfType<TextBlock>().Select(BlockText).Any(x => x is "Loading image..." or "Image unavailable"), "Stage contains an unresolved image placeholder");
                    Inventory.Add(new { slide = slide.Index, part = slide.PartName, layer = layerId, raw_objects = authored.Length, model_objects = models.Count, images = sourceImages.Length, choices = choices.Length, logical_containers = containers.Length, capture = capture + ".png" });
                });
            }
        }
        finally { Field(window, "_allowClose", true); window.Close(); Pump(); }
    }

    private static ulong DecodeStem(string stem)
    {
        Require(stem.Length > 1 && stem[0] == 'R', "Unexpected media resource name");
        ulong result = 0;
        foreach (var c in stem.AsSpan(1)) { var digit = c is >= '0' and <= '9' ? c - '0' : c is >= 'A' and <= 'Z' ? c - 'A' + 10 : c is >= 'a' and <= 'z' ? c - 'a' + 36 : throw new InvalidDataException("Invalid resource digit"); result = checked(result * 62 + (uint)digit); }
        return result;
    }
    private static ulong GuidPrefix(string guid) { var fields = guid.Split('-'); return Convert.ToUInt64(fields[0], 16) | (Convert.ToUInt64(fields[1], 16) << 32) | (Convert.ToUInt64(fields[2], 16) << 48); }
    private static bool IsImage(string name) => name.StartsWith("story/media/", StringComparison.Ordinal) && new[] { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".emf", ".wmf" }.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);
    private static string RichLabel(XElement? shape)
    {
        var text = Child(shape, "text")?.Value;
        if (!string.IsNullOrEmpty(text)) { try { return string.Concat(XDocument.Parse(text).Descendants().Where(x => x.Name.LocalName == "Span").Select(x => A(x, "Text"))).Trim(); } catch (System.Xml.XmlException) { return text.Trim(); } }
        return "";
    }
    private static string Normalize(string text) => string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    private static XElement Xml(ZipArchive zip, string part) { using var stream = zip.GetEntry(part)!.Open(); return XDocument.Load(stream).Root!; }
    private static byte[] Bytes(ZipArchiveEntry entry) { using var stream = entry.Open(); using var output = new MemoryStream(); stream.CopyTo(output); return output.ToArray(); }
    private static string A(XElement? element, string name) => element?.Attribute(name)?.Value ?? "";
    private static XElement? Child(XElement? element, string name) => element?.Elements().FirstOrDefault(x => x.Name.LocalName == name);
    private static string Resolve(string source, string target) => Uri.UnescapeDataString(new Uri(new Uri("https://package/" + source), target).AbsolutePath).TrimStart('/');
    private static void Resources(Application app)
    {
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation", x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var xml = XDocument.Load(Path.Combine(_root, "StoryCanvas", "src", "TramaRamo.App", "App.xaml"));
        app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", x), xml.Root!.Element(ns + "Application.Resources")!.Elements()).ToString());
    }
    private static void Layout(MainWindow window) { var content = (FrameworkElement)window.Content; content.Measure(new Size(1280, 800)); content.Arrange(new Rect(0, 0, 1280, 800)); content.UpdateLayout(); Pump(); content.UpdateLayout(); }
    private static void LoadImages(MainWindow window) { if (Call(window, "PrepareSlideImagesAsync") is Task pending) { Until(() => pending.IsCompleted); pending.GetAwaiter().GetResult(); } Layout(window); }
    private static Border StageFrame(Canvas stage, string id) => stage.Children.OfType<Border>().Single(x => x.Tag is StoryObject o && o.Id == id);
    private static string BlockText(TextBlock block) => new TextRange(block.ContentStart, block.ContentEnd).Text.Trim();
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent) { for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var next in Descendants(child)) yield return next; } }
    private static bool PixelVariation(BitmapSource source)
    {
        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0); var stride = converted.PixelWidth * 4; var data = new byte[stride * converted.PixelHeight]; converted.CopyPixels(data, stride, 0);
        var first = BitConverter.ToUInt32(data, 0); var visible = false; var variation = false;
        for (var offset = 0; offset < data.Length; offset += 4) { if (data[offset + 3] != 0) visible = true; if (BitConverter.ToUInt32(data, offset) != first) variation = true; if (visible && variation) return true; } return false;
    }
    private static BitmapSource Capture(Canvas stage, string name)
    {
        var image = new RenderTargetBitmap(720, 540, 96, 96, PixelFormats.Pbgra32); image.Render(stage); image.Freeze(); Save(image, Path.Combine(_output, name + ".png")); return image;
    }
    private static void ContactSheet()
    {
        var canvas = new DrawingVisual();
        using (var drawing = canvas.RenderOpen())
        {
            drawing.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1440, 1220));
            for (var i = 0; i < BaseCaptures.Count; i++) { var x = (i % 4) * 360; var y = (i / 4) * 305; drawing.DrawImage(BaseCaptures[i].Image, new Rect(x + 4, y + 3, 352, 264)); drawing.DrawText(new FormattedText(BaseCaptures[i].Label.Length > 53 ? BaseCaptures[i].Label[..50] + "..." : BaseCaptures[i].Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.Black, 1), new Point(x + 7, y + 274)); }
        }
        var image = new RenderTargetBitmap(1440, 1220, 96, 96, PixelFormats.Pbgra32); image.Render(canvas); Save(image, Path.Combine(_output, "m5-contact-sheet.png"));
    }
    private static void Save(BitmapSource image, string path) { var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(path); encoder.Save(file); }
    private static T Control<T>(MainWindow w, string name) where T : class => w.FindName(name) as T ?? throw new InvalidOperationException("Missing control " + name);
    private static object? Call(object target, string method, params object?[] args) => Invoke(target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single(x => x.Name == method), target, args);
    private static object? StaticCall(string method, params object?[] args) => Invoke(typeof(MainWindow).GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Single(x => x.Name == method), null, args);
    private static object? Invoke(MethodInfo member, object? target, object?[] args) { try { return member.Invoke(target, args); } catch (TargetInvocationException error) { throw error.InnerException ?? error; } }
    private static void Field(object target, string name, object value) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
    private static void Pump() { var frame = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false)); Dispatcher.PushFrame(frame); }
    private static void Until(Func<bool> done) { var clock = Stopwatch.StartNew(); while (!done() && clock.Elapsed.TotalSeconds < 25) { Pump(); Thread.Sleep(5); } Require(done(), "Image loading timed out"); Pump(); }
    private static string Hash(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }
    private static void Require(bool value, string detail) { if (!value) throw new InvalidOperationException(detail); }
    private static void Check(string name, Action action) { try { action(); Cases.Add(new(name, true, "Passed")); } catch (Exception error) { Cases.Add(new(name, false, error.ToString())); } }
    private sealed record Case(string Name, bool Passed, string Detail);
}
