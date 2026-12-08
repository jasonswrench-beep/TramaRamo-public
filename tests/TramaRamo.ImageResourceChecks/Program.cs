using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using TramaRamo.App;
using TramaRamo.Core;

internal static class ImageResourceUIChecks
{
    private static readonly List<object> Cases = []; private static int _failures;
    private static MainWindow? _observedWindow;
    [STAThread]
    public static int Main(string[] args)
    {
        var root = Path.GetFullPath(args[0]); var output = Path.Combine(root, "check-results/image-resource-ui-pending"); Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"; XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var xml = XDocument.Load(Path.Combine(root, "src/TramaRamo.App/App.xaml"));
        app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", x), xml.Root!.Element(ns + "Application.Resources")!.Elements()).ToString());
        var temporary = Path.Combine(Path.GetTempPath(), "StoryCanvasImageResourceUI", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
        var fixture = Path.Combine(temporary, "source.story");
        using (var zip = ZipFile.Open(fixture, ZipArchiveMode.Create))
        {
            void Add(string part, string text) { using var w = new StreamWriter(zip.CreateEntry(part).Open(), new System.Text.UTF8Encoding(false)); w.Write(text); }
            Add("story/story.xml", "<story pG='scene1'><propLst><sz w='720' h='540'/></propLst><mediaLst/><sceneLst><scene g='scene1' name='Alpha'><sldIdLst><sldId>r1</sldId><sldId>r2</sldId></sldIdLst></scene><scene g='scene2' name='Beta'><sldIdLst><sldId>r3</sldId></sldIdLst></scene><scene g='empty' name='Empty'><sldIdLst/></scene></sceneLst></story>");
            Add("story/_rels/story.xml.rels", "<Relationships><Relationship Id='r1' Type='slide' Target='slides/one.xml'/><Relationship Id='r2' Type='slide' Target='slides/two.xml'/><Relationship Id='r3' Type='slide' Target='slides/three.xml'/></Relationships>");
            foreach (var (fixturePart, id, name) in new[] { ("one", "s1", "Introduction"), ("two", "s2", "Learning activity"), ("three", "s3", "Assessment") })
                Add("story/slides/" + fixturePart + ".xml", "<sld g='" + id + "' name='" + name + "'><shapeLst/></sld>");
        }
        // The native package fixture is disposable; no user project is changed.
        using (var zip = ZipFile.Open(fixture, ZipArchiveMode.Update))
        {
            using var writer = new StreamWriter(zip.CreateEntry("[Content_Types].xml").Open(), new System.Text.UTF8Encoding(false));
            writer.Write("<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='xml' ContentType='application/xml'/><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='png' ContentType='image/png'/></Types>");
        }
        var original = Hash(fixture); var project = StoryProject.Open(fixture); var window = new MainWindow { Width = 1440, Height = 900 }; _observedWindow = window;
        Set(window, "_readObjectClipboard", new Func<string?>(() => null));
        const string asset = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", media = "story/media/R6PRpcv9Xzx4.png", part = "story/slides/one.xml";
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+ip1sAAAAASUVORK5CYII=");
        var donor = StoryProject.Open(fixture); var donorRoot = XDocument.Parse(System.Text.Encoding.UTF8.GetString(donor.GetPackagePartBytes("story/story.xml")));
        donorRoot.Descendants("mediaLst").Single().Add(new XElement("media", new XAttribute("g", asset), new XAttribute("type", "Png")));
        donor.ApplyPackageChanges(new Dictionary<string, byte[]> {
            ["story/story.xml"] = System.Text.Encoding.UTF8.GetBytes(donorRoot.ToString(SaveOptions.DisableFormatting)),
            [part] = System.Text.Encoding.UTF8.GetBytes("<sld g='s1' name='Picture'><shapeLst><pic g='11111111-1111-4111-8111-111111111111' verG='22222222-2222-4222-8222-222222222222' name='Picture' zOrder='0' state='7' assetG='" + asset + "'><loc l='10' t='20' r='210' b='120'/></pic></shapeLst></sld>")
        }, new Dictionary<string, byte[]> {
            [media] = png, ["story/slides/_rels/one.xml.rels"] = System.Text.Encoding.UTF8.GetBytes("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='source' Type='media' Target='/" + media + "'/></Relationships>")
        }, []);
        string? transport = null;
        Set(window, "_readObjectClipboard", new Func<string?>(() => transport));
        Set(window, "_writeObjectClipboard", new Action<string, string>((json, _) => transport = json));
        void Click(string name) => Control<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Target() { Call(window, "ApplyProject", project); Call(window, "SetWorkspaceMode", false); Layout(window); }
        void Restore() { while (project.CanUndo) project.Undo(); Call(window, "RefreshProject", null, null, "", null); Layout(window); }
        Check("Actual Copy captures selected PNG bytes and Media import uses them in another open project", () =>
        {
            Call(window, "ApplyProject", donor); Call(window, "SetWorkspaceMode", false); Call(window, "SetSlide", donor.Slides.Single(s => s.PartName == part), "", "11111111-1111-4111-8111-111111111111", -1); Layout(window);
            Click("CopyObjectsButton"); Require(transport != null && donor.ReadObjectClipboard(transport).ImageResources?.ImageCount == 1, "Copy control omitted bounded resources");
            Target(); Require(Control<Button>(window, "ImportCopiedImagesButton").IsEnabled && Control<Button>(window, "PasteObjectsButton").IsEnabled, "Closed foreign picture was not eligible for resource-only import and object paste");
            Click("ImportCopiedImagesButton"); Layout(window);
            Require(project.Media.Count == 1 && Control<ListBox>(window, "MediaList").Items.Count == 1 && project.Slides.All(s => s.Objects.Count == 0), "Media command did not import resource-only content");
            Require(Control<ListBox>(window, "MediaList").SelectedItem != null && project.GetMediaBytes(project.Media[0].PartName)!.SequenceEqual(png), "Imported media selection/bytes wrong");
        });
        Check("Media import saves/reopens and Undo/Redo refresh the real media list and counts", () =>
        {
            var saved = Path.Combine(temporary, "imported.story"); project.SaveCopy(saved); Require(StoryProject.Open(saved).Media.Count == 1, "Media did not reopen");
            Call(window, "Undo_Click", window, new RoutedEventArgs()); Require(project.Media.Count == 0 && Control<ListBox>(window, "MediaList").Items.Count == 0 && !project.CanUndo, "Undo left stale media UI or multiple history actions");
            Call(window, "Redo_Click", window, new RoutedEventArgs()); Require(project.Media.Count == 1 && Control<ListBox>(window, "MediaList").Items.Count == 1 && Control<TextBlock>(window, "MediaSummary").Text.StartsWith("1 embedded"), "Redo failed media UI refresh"); Restore();
        });
        Check("Routed foreign picture Paste creates a selected rendered object and its resource in one Undo", () =>
        {
            Require(Control<Button>(window, "PasteObjectsButton").IsEnabled, "Foreign picture Paste control disabled"); Click("PasteObjectsButton"); Layout(window);
            var picture = project.Slides[0].Objects.Single();
            Require(project.Media.Count == 1 && picture.ImagePartName != null && Field<StoryObject>(window, "_object").Id == picture.Id
                && project.GetMediaBytes(picture.ImagePartName)!.SequenceEqual(png), "Routed Paste did not select the target-owned picture");
            Capture(window, 1080, 700, Path.Combine(output, "foreign-picture-paste.png"));
            Click("UndoButton"); Require(project.Media.Count == 0 && project.Slides[0].Objects.Count == 0 && !project.CanUndo, "Routed foreign picture Undo was not atomic");
            Click("RedoButton"); Require(project.Media.Count == 1 && project.Slides[0].Objects.Single().Id == picture.Id, "Routed foreign picture Redo changed identity"); Restore();
        });
        Check("Action-boundary clipboard replacement does not import stale cached bytes", () =>
        {
            var cached = transport; transport = null; Click("ImportCopiedImagesButton"); Require(!project.CanUndo && project.Media.Count == 0 && !Control<Button>(window, "ImportCopiedImagesButton").IsEnabled, "Missing clipboard imported cached bytes");
            transport = cached; Call(window, "RefreshObjectClipboard"); Require(Control<Button>(window, "ImportCopiedImagesButton").IsEnabled, "Fresh resource clipboard did not restore control");
            transport = "malformed JSON"; Click("ImportCopiedImagesButton"); Require(project.Media.Count == 0 && !project.CanUndo && Control<Border>(window, "ErrorBanner").Visibility == Visibility.Visible, "Malformed clipboard partly imported resources"); transport = cached; Call(window, "RefreshObjectClipboard");
        });
        Check("Busy, drag and marquee guards prevent imports through direct and routed commands", () =>
        {
            Call(window, "SetBusy", true, "Testing", "", false); Require(!Control<Button>(window, "ImportCopiedImagesButton").IsEnabled, "Busy import exposed"); Call(window, "ImportCopiedImages_Click", window, new RoutedEventArgs()); Call(window, "SetBusy", false, "", "", false);
            foreach (var field in new[] { "_dragInProgress", "_marqueeActive" }) { Set(window, field, true); Call(window, "ImportCopiedImages_Click", window, new RoutedEventArgs()); Set(window, field, false); }
            Require(!project.CanUndo && project.Media.Count == 0, "Pointer/busy guard allowed import");
        });
        Check("Draft Cancel retains input and prevents import; Discard permits one resource action", () =>
        {
            Control<TextBox>(window, "SlideNameBox").Text = "Pending name"; Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.Cancel));
            Click("ImportCopiedImagesButton"); Require(Control<TextBox>(window, "SlideNameBox").Text == "Pending name" && project.Media.Count == 0 && !project.CanUndo, "Cancel lost input or imported resources");
            Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.No)); Click("ImportCopiedImagesButton"); Require(project.Media.Count == 1 && project.Slides.Single(s => s.PartName == part).Name == "Introduction", "Discard renamed source or blocked import"); Restore();
        });
        Check("Media panel command is visible and arranged at minimum editor size", () =>
        {
            var tabs = Control<TabControl>(window, "InspectorTabs"); tabs.SelectedItem = tabs.Items.Cast<TabItem>().Single(t => Equals(t.Header, "Media"));
            Capture(window, 1080, 700, Path.Combine(output, "media-import-minimum.png")); var button = Control<Button>(window, "ImportCopiedImagesButton");
            Require(button.ActualWidth > 100 && button.ActualHeight > 20 && button.Content.ToString() == "Import copied images", "Media import action not arranged");
            Require(Control<ListBox>(window, "MediaList").ActualHeight > 20, "Media commands consumed the media list viewport");
        });
        Require(Hash(fixture) == original, "Original source fixture changed");
        var filePath = Path.Combine(temporary, "standalone.png"); File.WriteAllBytes(filePath, png);
        Set(window, "_choosePngImportPath", new Func<string?>(() => filePath));
        Check("Routed standalone PNG import decodes the file and preloads selected media with one Undo", () =>
        {
            Target(); Click("ImportPngFileButton"); WaitFor(() => !Field<bool>(window, "_busy")); Layout(window);
            Require(project.Media.Count == 1 && project.Slides.All(s => s.Objects.Count == 0) && Control<ListBox>(window, "MediaList").SelectedItem != null, "PNG file command failed media-only import");
            Require(project.GetMediaBytes(project.Media[0].PartName)!.SequenceEqual(png) && File.ReadAllBytes(filePath).SequenceEqual(png), "File import changed source bytes");
            var saved = Path.Combine(temporary, "file-import.story"); project.SaveCopy(saved); Require(StoryProject.Open(saved).Media.Count == 1, "File import failed save/reopen");
            Click("UndoButton"); Require(project.Media.Count == 0 && !project.CanUndo, "File import had multiple history steps"); Click("RedoButton"); Require(project.Media.Count == 1, "File import Redo failed"); Restore();
        });
        Check("Import and place routes to one atomic picture and media action", () =>
        {
            Target();
            try
            {
                var button = Control<Button>(window, "ImportAndPlacePictureButton");
                Require(button.IsEnabled && AutomationProperties.GetHelpText(button).Contains("One Undo"), "Import-and-place command is unavailable");
                Click("ImportAndPlacePictureButton"); WaitFor(() => !Field<bool>(window, "_busy")); Layout(window);
                var picture = project.Slides[0].Objects.Single();
                Require(project.Media.Count == 1 && Field<StoryObject>(window, "_object").Id == picture.Id
                    && project.GetMediaBytes(picture.ImagePartName!)!.SequenceEqual(png), "Import and place did not select a picture with the imported bytes");
                Click("UndoButton");
                Require(!project.CanUndo && project.Media.Count == 0 && project.Slides[0].Objects.Count == 0, "Undo did not remove the picture and its media together");
                Click("RedoButton");
                Require(project.Media.Count == 1 && project.Slides[0].Objects.Single().Id == picture.Id, "Redo changed the imported picture identity");
            }
            finally { Restore(); }
        });
        Check("Routed transform honors draft cancellation and restores its complete package change on Undo", () =>
        {
            try
            {
                var picture = project.ImportAndPlacePicture(StoryImageResourceBundle.FromPng(png), project.Slides[0]);
                Target();
                Call(window, "SetSlide", project.Slides[0], "", picture.Id, -1);
                var before = project.GetPackagePartBytes(picture.PartName);
                var button = Control<Button>(window, "FlipPictureVerticallyButton");
                Require(button.IsEnabled && button.Focusable && AutomationProperties.GetName(button) == "Flip vertically",
                    "The mapped PNG did not expose a named keyboard-focusable transform");
                Control<TextBox>(window, "SlideNameBox").Text = "Pending transform draft";
                Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.Cancel));
                Click("FlipPictureVerticallyButton");
                Require(project.Media.Count == 1 && before.SequenceEqual(project.GetPackagePartBytes(picture.PartName))
                    && Control<TextBox>(window, "SlideNameBox").Text == "Pending transform draft", "Cancelled transform modified the draft or package");
                Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.No));
                Click("FlipPictureVerticallyButton");
                Require(project.Media.Count == 2 && Field<StoryObject>(window, "_object").Id == picture.Id, "Routed transform did not retain the picture selection");
                Click("UndoButton");
                Require(project.Media.Count == 1 && before.SequenceEqual(project.GetPackagePartBytes(picture.PartName)),
                    "Transform Undo did not restore the prior binding and remove its resource");
            }
            finally { Restore(); }
        });
        Check("Routed crop preserves the frame, supports Undo, and leaves drafts alone on cancel", () =>
        {
            var encode = typeof(MainWindow).GetMethod("EncodePicturePng", BindingFlags.Static | BindingFlags.NonPublic)!;
            var bitmap = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null,
                new byte[] { 0, 0, 255, 255, 255, 0, 0, 255 }, 8);
            var bundle = (StoryImageResourceBundle)encode.Invoke(null, [bitmap, CancellationToken.None])!;
            var chooser = typeof(MainWindow).GetField("_chooseCropRectangle", BindingFlags.Instance | BindingFlags.NonPublic)!;
            try
            {
                var picture = project.ImportAndPlacePicture(bundle, project.Slides[0]);
                Target();
                Call(window, "SetSlide", project.Slides[0], "", picture.Id, -1);
                var before = project.GetPackagePartBytes(picture.PartName);
                Control<TextBox>(window, "SlideNameBox").Text = "Pending crop draft";
                chooser.SetValue(window, new Func<int, int, (Int32Rect, bool)?>((_, _) => null));
                Click("CropPictureButton");
                Require(project.Media.Count == 1 && before.SequenceEqual(project.GetPackagePartBytes(picture.PartName))
                    && Control<TextBox>(window, "SlideNameBox").Text == "Pending crop draft", "Cancelled crop discarded a draft or changed the package");
                Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.No));
                chooser.SetValue(window, new Func<int, int, (Int32Rect, bool)?>((_, _) => (new Int32Rect(1, 0, 1, 1), false)));
                Click("CropPictureButton");
                var result = project.Slides[0].Objects.Single(o => o.Id == picture.Id);
                Require(project.Media.Count == 2 && result.Width == picture.Width && result.Height == picture.Height
                    && result.ImagePartName != picture.ImagePartName, "Crop did not preserve the frame and replace its image");
                using var stream = new MemoryStream(project.GetMediaBytes(result.ImagePartName!)!);
                var cropped = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames.Single();
                var pixel = new byte[4];
                new FormatConvertedBitmap(cropped, PixelFormats.Bgra32, null, 0).CopyPixels(pixel, 4, 0);
                Require(cropped.PixelWidth == 1 && cropped.PixelHeight == 1 && pixel.SequenceEqual(new byte[] { 255, 0, 0, 255 }),
                    "Crop did not retain the selected pixel");
                Click("UndoButton");
                Require(project.Media.Count == 1 && before.SequenceEqual(project.GetPackagePartBytes(picture.PartName)),
                    "Undo did not restore the original image binding and inventory");
                Call(window, "SetSlide", project.Slides[0], "", picture.Id, -1);
                chooser.SetValue(window, new Func<int, int, (Int32Rect, bool)?>((_, _) => (new Int32Rect(1, 0, 1, 1), true)));
                Click("CropPictureButton");
                var fitted = project.Slides[0].Objects.Single(o => o.Id == picture.Id);
                Require(project.Media.Count == 2 && fitted.Width == 1 && fitted.Height == 1
                    && fitted.X == picture.X && fitted.Y == picture.Y, "The fitted crop changed its anchor or stretched its pixels");
                Click("UndoButton");
                Require(project.Media.Count == 1 && before.SequenceEqual(project.GetPackagePartBytes(picture.PartName)),
                    "The fitted crop required more than one Undo");
            }
            finally { chooser.SetValue(window, null); Restore(); }
        });
        Check("Routed restore opened image honors draft cancellation and refreshes after Undo", () =>
        {
            var path = Path.Combine(temporary, "restore-opened-image.story");
            donor.SaveCopy(path);
            var openedHash = Hash(path);
            var opened = StoryProject.Open(path);
            var originalPicture = opened.Slides[0].Objects.Single();
            try
            {
                Call(window, "ApplyProject", opened);
                Call(window, "SetWorkspaceMode", false);
                Call(window, "SetSlide", opened.Slides[0], "", originalPicture.Id, -1);
                var button = Control<Button>(window, "RestoreOpenedPictureImageButton");
                Require(!button.IsEnabled, "An unchanged picture was eligible for restore");
                opened.ImportPictureReplacement(originalPicture, StoryImageResourceBundle.FromPng(png));
                Call(window, "RefreshProject", originalPicture.PartName, originalPicture.Id, "", -1);
                var before = opened.GetPackagePartBytes(originalPicture.PartName);
                Require(button.IsEnabled && AutomationProperties.GetHelpText(button).Contains("when the project was opened"),
                    "Restore did not expose its eligible action and source description");
                Control<TextBox>(window, "SlideNameBox").Text = "Pending restore draft";
                Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.Cancel));
                Click("RestoreOpenedPictureImageButton");
                Require(before.SequenceEqual(opened.GetPackagePartBytes(originalPicture.PartName))
                    && Control<TextBox>(window, "SlideNameBox").Text == "Pending restore draft", "Cancelled restore changed the draft or binding");
                Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.No));
                Click("RestoreOpenedPictureImageButton");
                Require(Field<StoryObject>(window, "_object").Id == originalPicture.Id && !button.IsEnabled
                    && opened.Slides[0].Objects.Single().ImagePartName == originalPicture.ImagePartName
                    && opened.Media.Count == 2 && Hash(path) == openedHash, "Restore changed selection, inventory or source bytes");
                Click("UndoButton");
                Require(button.IsEnabled && before.SequenceEqual(opened.GetPackagePartBytes(originalPicture.PartName)), "Undo did not refresh the restored picture's eligibility");
            }
            finally { Target(); }
        });
        Check("Pixel crop bounds reject overflowing rectangles and accept exact edges", () =>
        {
            var method = typeof(MainWindow).GetMethod("IsValidCrop", BindingFlags.Static | BindingFlags.NonPublic)!;
            bool Valid(int left, int top, int width, int height) => (bool)method.Invoke(null, [9, 7, left, top, width, height])!;
            Require(Valid(0, 0, 9, 7) && Valid(8, 6, 1, 1)
                && !Valid(8, 6, int.MaxValue, 1) && !Valid(0, 0, 0, 7) && !Valid(-1, 0, 1, 1)
                && !Valid(0, 6, 1, 2), "Crop rectangle edge validation failed");
        });
        Check("Transformed PNG output retains dimensions and pixels", () =>
        {
            var encode = typeof(MainWindow).GetMethod("EncodePicturePng", BindingFlags.Static | BindingFlags.NonPublic)!;
            var read = typeof(MainWindow).GetMethod("ReadTransformFrame", BindingFlags.Static | BindingFlags.NonPublic)!;
            var frame = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null,
                new byte[] { 0, 0, 255, 255, 255, 0, 0, 255 }, 8);
            var portrait = BitmapSource.Create(1, 2, 96, 96, PixelFormats.Bgra32, null,
                new byte[] { 0, 0, 255, 255, 255, 0, 0, 255 }, 4);
            foreach (var (source, transform, width, height, firstBlue) in new (BitmapSource, Transform, int, int, byte)[]
                {
                    (frame, new RotateTransform(90), 1, 2, 0),
                    (frame, new RotateTransform(270), 1, 2, 255),
                    (frame, new ScaleTransform(-1, 1), 2, 1, 255),
                    (portrait, new ScaleTransform(1, -1), 1, 2, 255)
                })
            {
                var bundle = (StoryImageResourceBundle)encode.Invoke(null, [new TransformedBitmap(source, transform), CancellationToken.None])!;
                var record = JsonDocument.Parse(bundle.ToJson());
                using (record)
                {
                    var bytes = Convert.FromBase64String(record.RootElement.GetProperty("images")[0].GetProperty("Data").GetString()!);
                    var result = (BitmapSource)read.Invoke(null, [bytes])!;
                    var pixels = new byte[8];
                    new FormatConvertedBitmap(result, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, width * 4, 0);
                    Require(result.PixelWidth == width && result.PixelHeight == height
                        && pixels.SequenceEqual(new byte[] { firstBlue, 0, (byte)(255 - firstBlue), 255,
                            (byte)(255 - firstBlue), 0, firstBlue, 255 }), "Transform altered pixel order, color, alpha or dimensions");
                }
            }
        });
        Check("Routed file replacement rejects a changed target and commits one Undo on retry", () =>
        {
            var picker = Field<Func<string?>>(window, "_choosePngImportPath");
            try
            {
                var picture = project.ImportAndPlacePicture(StoryImageResourceBundle.FromPng(png), project.Slides[0]);
                Target();
                Call(window, "SetSlide", project.Slides[0], "", picture.Id, -1);
                var before = project.GetPackagePartBytes(picture.PartName);
                Require(Control<Button>(window, "ReplacePictureFromFileButton").IsEnabled, "File replacement was unavailable");
                Set(window, "_choosePngImportPath", new Func<string?>(() =>
                {
                    Call(window, "SetSlide", project.Slides[1], "", null, -1);
                    return filePath;
                }));
                Click("ReplacePictureFromFileButton");
                WaitFor(() => !Field<bool>(window, "_busy"));
                Require(project.Media.Count == 1 && before.SequenceEqual(project.GetPackagePartBytes(picture.PartName)),
                    "Changing the target in the picker committed a replacement");
                Call(window, "SetSlide", project.Slides[0], "", picture.Id, -1);
                Set(window, "_choosePngImportPath", new Func<string?>(() => filePath));
                Click("ReplacePictureFromFileButton");
                WaitFor(() => !Field<bool>(window, "_busy"));
                Require(project.Media.Count == 2 && Field<StoryObject>(window, "_object").Id == picture.Id,
                    "Replacement did not retain the selected picture");
                Click("UndoButton");
                Require(project.Media.Count == 1 && before.SequenceEqual(project.GetPackagePartBytes(picture.PartName)),
                    "Undo did not restore both the picture binding and media inventory");
            }
            finally { Set(window, "_choosePngImportPath", picker); Restore(); }
        });
        Check("Media panel replacement keeps the selected picture and restores its old asset on Undo", () =>
        {
            var bundle = StoryImageResourceBundle.FromPng(png);
            try
            {
                var picture = project.ImportAndPlacePicture(bundle, project.Slides[0]);
                var oldReference = picture.ImagePartName;
                var alternative = project.ImportImageResources(bundle, project.Slides[0]).Single();
                Target();
                Call(window, "SetSlide", project.Slides[0], "", picture.Id, -1);
                var list = Control<ListBox>(window, "MediaList");
                list.SelectedIndex = project.Media.ToList().FindIndex(item => item.PartName == alternative.PartName);
                Layout(window);
                Require(Control<Button>(window, "ReplacePictureMediaButton").IsEnabled, "Picture replacement command was not enabled");
                Click("ReplacePictureMediaButton");
                Require(Field<StoryObject>(window, "_object").Id == picture.Id
                    && project.Slides[0].Objects.Single().ImagePartName == "asset:" + alternative.AssetId
                    && project.Media.Count == 2, "Routed replacement changed selection or media inventory");
                Click("UndoButton");
                Require(project.Slides[0].Objects.Single().ImagePartName == oldReference && project.Media.Count == 2,
                    "Replacement Undo did not restore the original asset");
            }
            finally { Restore(); }
        });
        Check("Selected owned PNG places one real picture with separate exact history", () =>
        {
            Target(); Click("ImportPngFileButton"); WaitFor(() => !Field<bool>(window, "_busy")); Layout(window);
            var mediaBefore = project.Media.Single(); var bytesBefore = project.GetMediaBytes(mediaBefore.PartName)!;
            var button = Control<Button>(window, "AddSelectedMediaPictureButton");
            Require(button.IsEnabled && AutomationProperties.GetName(button).Contains("current slide or layer", StringComparison.Ordinal), "Accessible picture placement was not enabled for the owned PNG");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(window);
            var picture = project.Slides[0].Objects.Single();
            Require(picture.ImagePartName != null && project.GetMediaBytes(picture.ImagePartName)!.SequenceEqual(bytesBefore) && project.Media.Count == 1
                && project.GetMediaBytes(mediaBefore.PartName)!.SequenceEqual(bytesBefore) && Field<StoryObject>(window, "_object").Id == picture.Id,
                "Picture placement changed media ownership/bytes or did not select the new object");
            Click("UndoButton"); Require(project.Slides[0].Objects.Count == 0 && project.Media.Count == 1 && project.CanUndo,
                "Picture Undo removed the pre-existing media or crossed the import boundary");
            Click("RedoButton"); Require(project.Slides[0].Objects.Single().Id == picture.Id && project.Media.Count == 1,
                "Picture Redo changed identity or duplicated media");
            Click("UndoButton"); Click("UndoButton"); Require(project.Media.Count == 0 && !project.CanUndo, "Two-step picture/import Undo boundary was not exact");
        });
        Check("Routed baseline JPEG import normalizes exact decoded pixels to PNG and saves with atomic history", () =>
        {
            using var vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests/portable-image-resources/jpeg-import-vectors.json"), System.Text.Encoding.UTF8));
            var index = 0;
            foreach (var vector in vectors.RootElement.GetProperty("vectors").EnumerateArray().Where(item => item.GetProperty("valid").GetBoolean()
                && (!item.TryGetProperty("preflight_only", out var preflightOnly) || !preflightOnly.GetBoolean())))
            {
                var extension = new[] { ".jpg", ".JPEG", ".jpe", ".jfif" }[index++ % 4];
                var inputPath = Path.Combine(temporary, "source-" + index + extension); var bytes = Convert.FromBase64String(vector.GetProperty("base64").GetString()!);
                File.WriteAllBytes(inputPath, bytes); var sourceHash = Hash(inputPath);
                Set(window, "_choosePngImportPath", new Func<string?>(() => inputPath)); Target();
                Click("ImportPngFileButton"); WaitFor(() => !Field<bool>(window, "_busy")); Layout(window);
                Require(project.Media.Count == 1 && project.Slides.All(slide => slide.Objects.Count == 0)
                    && Control<ListBox>(window, "MediaList").SelectedItem != null && Control<Border>(window, "ErrorBanner").Visibility == Visibility.Collapsed,
                    "JPEG file did not preload exactly one selected image without creating unrelated objects");
                var imported = project.Media.Single(); var normalized = project.GetMediaBytes(imported.PartName)!;
                Require(imported.PartName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && normalized.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
                    && Hash(inputPath) == sourceHash && Hash(fixture) == original, "JPEG source/original project changed, or a JPEG was mislabeled as PNG");
                using var originalStream = new MemoryStream(bytes, false); using var normalizedStream = new MemoryStream(normalized, false);
                var jpegFrame = new JpegBitmapDecoder(originalStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames.Single();
                var pngFrame = new PngBitmapDecoder(normalizedStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames.Single();
                Require(jpegFrame.PixelWidth == pngFrame.PixelWidth && jpegFrame.PixelHeight == pngFrame.PixelHeight, "JPEG normalization changed pixel dimensions");
                var stride = checked(jpegFrame.PixelWidth * 4); var beforePixels = new byte[stride * jpegFrame.PixelHeight]; var afterPixels = new byte[beforePixels.Length];
                new FormatConvertedBitmap(jpegFrame, PixelFormats.Bgra32, null, 0).CopyPixels(beforePixels, stride, 0);
                new FormatConvertedBitmap(pngFrame, PixelFormats.Bgra32, null, 0).CopyPixels(afterPixels, stride, 0);
                Require(beforePixels.SequenceEqual(afterPixels), "JPEG normalization changed decoded pixels");
                var saved = Path.Combine(temporary, "jpeg-saved-" + index + ".story"); project.SaveCopy(saved);
                Require(StoryProject.Open(saved).GetMediaBytes(imported.PartName)!.SequenceEqual(normalized), "Normalized image failed separate save/reopen");
                Click("UndoButton"); Require(project.Media.Count == 0 && !project.CanUndo, "JPEG import was not one complete Undo step");
                Click("RedoButton"); Require(project.GetMediaBytes(imported.PartName)!.SequenceEqual(normalized), "JPEG Redo lost exact normalized bytes"); Restore();
            }
            Require(AutomationProperties.GetName(Control<Button>(window, "ImportPngFileButton")).Contains("JPEG", StringComparison.Ordinal), "Image import command does not name JPEG support");
        });
        Check("Image import states its limits in help text and shows a decoder failure as one short line without changing the package", () =>
        {
            var import = Control<Button>(window, "ImportPngFileButton");
            Require(AutomationProperties.GetName(import).Contains("baseline JPEG", StringComparison.Ordinal)
                && AutomationProperties.GetHelpText(import) is var help && help.Contains("1 MiB", StringComparison.Ordinal) && help.Contains("16 million pixels", StringComparison.Ordinal)
                && help.Contains("original file stays unchanged", StringComparison.Ordinal), "The import command's accessible name or help no longer states the JPEG support and size limits");
            var reader = Field<Func<string, CancellationToken, StoryImageResourceBundle>>(window, "_readImageImport");
            try
            {
                Restore(); Target(); var before = project.GetPackagePartBytes("story/story.xml");
                Set(window, "_choosePngImportPath", new Func<string?>(() => filePath));
                // A Windows imaging failure: long and multi-line, as WIC/COM messages can be.
                Set(window, "_readImageImport", new Func<string, CancellationToken, StoryImageResourceBundle>((_, _) =>
                    throw new System.Runtime.InteropServices.COMException("The image decoder failed.\r\n" + new string('x', 5000) + "\nfinal line", unchecked((int)0x88982F50))));
                Click("ImportPngFileButton"); WaitFor(() => !Field<bool>(window, "_busy")); Layout(window);
                var text = Control<TextBlock>(window, "ErrorText").Text;
                Require(Control<Border>(window, "ErrorBanner").Visibility == Visibility.Visible && text.StartsWith("Windows could not decode this image: The image decoder failed. x", StringComparison.Ordinal)
                    && text.Length <= 300 && !text.Contains('\n') && text.EndsWith("…", StringComparison.Ordinal),
                    $"A decoder failure was not shown as one short line ({text.Length} characters)");
                Require(project.Media.Count == 0 && !project.CanUndo && before.SequenceEqual(project.GetPackagePartBytes("story/story.xml")), "A decoder failure changed the package or history");
                // The editor's own validation message is already specific and passes through unchanged.
                Set(window, "_readImageImport", new Func<string, CancellationToken, StoryImageResourceBundle>((_, _) => throw new NotSupportedException("Choose a JPEG file no larger than 1 MiB.")));
                Click("ImportPngFileButton"); WaitFor(() => !Field<bool>(window, "_busy")); Layout(window);
                Require(Control<TextBlock>(window, "ErrorText").Text == "Choose a JPEG file no larger than 1 MiB.", "The editor's own limit message was rewritten");
            }
            finally { Set(window, "_readImageImport", reader); Control<Border>(window, "ErrorBanner").Visibility = Visibility.Collapsed; Restore(); }
        });
        Check("Malformed and unsupported JPEG inputs leave source package and history untouched", () =>
        {
            using var vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests/portable-image-resources/jpeg-import-vectors.json"), System.Text.Encoding.UTF8));
            var sourcePart = project.GetPackagePartBytes("story/story.xml"); var rejectedPath = Path.Combine(temporary, "rejected.jpg");
            foreach (var vector in vectors.RootElement.GetProperty("vectors").EnumerateArray().Where(item => !item.GetProperty("valid").GetBoolean()))
            {
                var bytes = Convert.FromBase64String(vector.GetProperty("base64").GetString()!); File.WriteAllBytes(rejectedPath, bytes);
                Set(window, "_choosePngImportPath", new Func<string?>(() => rejectedPath)); Target();
                Click("ImportPngFileButton"); WaitFor(() => !Field<bool>(window, "_busy"));
                Require(project.Media.Count == 0 && !project.CanUndo && sourcePart.SequenceEqual(project.GetPackagePartBytes("story/story.xml"))
                    && File.ReadAllBytes(rejectedPath).SequenceEqual(bytes) && Control<Border>(window, "ErrorBanner").Visibility == Visibility.Visible,
                    "Rejected JPEG changed source/package/history or failed to explain rejection: " + vector.GetProperty("name").GetString());
            }
        });
        Check("JPEG decoded output over the PNG bound rejects before adding media", () =>
        {
            using var vector = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests/TramaRamo.ImageResourceChecks/jpeg-output-limit-vector.json"), System.Text.Encoding.UTF8));
            var bytes = Convert.FromBase64String(vector.RootElement.GetProperty("base64").GetString()!);
            Require(StoryJpegImportSnapshot.FromBytes(bytes).Width == 1024, "Output-bound vector did not pass independent input validation");
            var path = Path.Combine(temporary, "output-too-large.jpg"); File.WriteAllBytes(path, bytes); var hash = Hash(path);
            var sourcePart = project.GetPackagePartBytes("story/story.xml"); Set(window, "_choosePngImportPath", new Func<string?>(() => path)); Target();
            Click("ImportPngFileButton"); WaitFor(() => !Field<bool>(window, "_busy"));
            Require(project.Media.Count == 0 && !project.CanUndo && Hash(path) == hash && sourcePart.SequenceEqual(project.GetPackagePartBytes("story/story.xml"))
                && Control<Border>(window, "ErrorBanner").Visibility == Visibility.Visible, "Over-bound decoded output changed project/history/source or silently succeeded");
        });
        Check("A new course carries no images or slide thumbnails (round 82: no bundled template)", () =>
        {
            // Until round 81 new courses came from an embedded Storyline-saved course whose two JPEGs this check imported.
            // Round 82 writes every part of a new course itself, so a new course must hold no image at all.
            var path = Path.Combine(temporary, "new-course-" + Guid.NewGuid().ToString("N") + ".story");
            var created = StoryProject.CreateNew(path, new StoryNewProjectOptions { Title = "No images" });
            using (var archive = ZipFile.OpenRead(path))
                Require(archive.Entries.All(entry => !entry.FullName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) && !entry.FullName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                    && !entry.FullName.StartsWith("story/media/", StringComparison.Ordinal)), "A new course held an image member");
            Require(created.Media.Count == 0 && created.Slides.All(slide => created.GetSlideThumbnail(slide) == null) && Hash(fixture) == original,
                "A new course listed media or a thumbnail, or the source course changed");
        });
        Check("Image cancellation discards late decoder success or failure and preserves a subsequent import", () =>
        {
            var originalReader = Field<Func<string, CancellationToken, StoryImageResourceBundle>>(window, "_readImageImport");
            foreach (var lateFailure in new[] { false, true })
            {
                using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim(); var calls = 0; Task? first = null;
                try
                {
                    Restore(); Target(); Set(window, "_choosePngImportPath", new Func<string?>(() => filePath));
                    Set(window, "_readImageImport", new Func<string, CancellationToken, StoryImageResourceBundle>((path, token) =>
                    {
                        if (Interlocked.Increment(ref calls) != 1) return originalReader(path, token);
                        entered.Set(); release.Wait();
                        if (lateFailure) throw new InvalidDataException("Delayed decoder error after cancellation");
                        return StoryImageResourceBundle.FromPng(png); // Simulates a codec that cannot interrupt an active native call.
                    }));
                    first = (Task)Call(window, "ImportPngFileAsync")!; WaitFor(() => entered.IsSet);
                    var cancel = Control<Button>(window, "CancelBusyButton");
                    Require(Field<bool>(window, "_busy") && cancel.Visibility == Visibility.Visible && AutomationProperties.GetName(cancel) == "Cancel current image import", "Image import did not expose its named cancellation action");
                    if (lateFailure)
                    {
                        using var source = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("StoryCanvas image cancellation key fixture") { Width = 1, Height = 1, WindowStyle = 0 });
                        var key = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, source, Environment.TickCount, System.Windows.Input.Key.Escape)
                            { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent };
                        Call(window, "Window_KeyDown", window, key); Require(key.Handled, "Escape did not route cancellable import through the actual window handler");
                    }
                    else Click("CancelBusyButton");
                    Require(!Field<bool>(window, "_busy") && project.Media.Count == 0 && !project.CanUndo, "Cancel left the editor blocked or committed media");
                    var second = (Task)Call(window, "ImportPngFileAsync")!; WaitFor(() => second.IsCompleted); second.GetAwaiter().GetResult();
                    Require(project.Media.Count == 1 && project.CanUndo, "A subsequent image import could not complete after cancellation");
                    var current = project.Media.Single(); var bytes = project.GetMediaBytes(current.PartName)!;
                    release.Set(); WaitFor(() => first.IsCompleted); first.GetAwaiter().GetResult(); Layout(window);
                    Require(project.Media.Count == 1 && project.GetMediaBytes(current.PartName)!.SequenceEqual(bytes)
                        && !Field<bool>(window, "_busy") && Control<Border>(window, "ErrorBanner").Visibility == Visibility.Collapsed,
                        "A cancelled decoder's late result/error replaced the current image, reblocked the editor or overwrote current UI state");
                    Click("UndoButton"); Require(project.Media.Count == 0 && !project.CanUndo, "Cancelled import introduced an extra history action");
                }
                finally
                {
                    release.Set(); if (first != null) WaitFor(() => first.IsCompleted);
                    Set(window, "_readImageImport", originalReader); Restore();
                }
            }
        });
        Check("Image result cannot mutate a slide that is no longer selected", () =>
        {
            using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim(); Task? pending = null;
            var reader = Field<Func<string, CancellationToken, StoryImageResourceBundle>>(window, "_readImageImport");
            try
            {
                Restore(); Target(); var before = project.GetPackagePartBytes("story/story.xml");
                var targetSlide = project.Slides.Single(slide => slide.PartName == "story/slides/two.xml");
                Set(window, "_choosePngImportPath", new Func<string?>(() => filePath));
                Set(window, "_readImageImport", new Func<string, CancellationToken, StoryImageResourceBundle>((_, _) =>
                { entered.Set(); release.Wait(); return StoryImageResourceBundle.FromPng(png); }));
                pending = (Task)Call(window, "ImportPngFileAsync")!; WaitFor(() => entered.IsSet);
                Call(window, "SetSlide", targetSlide, "", null, -1); release.Set(); WaitFor(() => pending.IsCompleted); pending.GetAwaiter().GetResult();
                Require(project.Media.Count == 0 && !project.CanUndo && before.SequenceEqual(project.GetPackagePartBytes("story/story.xml"))
                    && Field<StorySlide>(window, "_slide").PartName == targetSlide.PartName && Control<Border>(window, "ErrorBanner").Visibility == Visibility.Visible,
                    "A decoder result was applied to an old slide or changed the current selection instead of rejecting without a package edit");
            }
            finally { release.Set(); if (pending != null) WaitFor(() => pending.IsCompleted); Set(window, "_readImageImport", reader); Target(); }
        });
        Check("Import and place discards a file choice if the destination changes in the picker", () =>
        {
            Target();
            var destination = project.Slides.Single(slide => slide.PartName == "story/slides/two.xml");
            var originalPicker = Field<Func<string?>>(window, "_choosePngImportPath");
            try
            {
                Set(window, "_choosePngImportPath", new Func<string?>(() =>
                {
                    Call(window, "SetSlide", destination, "", null, -1);
                    return filePath;
                }));
                Click("ImportAndPlacePictureButton");
                WaitFor(() => !Field<bool>(window, "_busy"));
                Require(project.Media.Count == 0 && !project.CanUndo && project.Slides.All(slide => slide.Objects.Count == 0)
                    && Field<StorySlide>(window, "_slide").Id == destination.Id, "The picker changed the command destination or committed a package edit");
            }
            finally { Set(window, "_choosePngImportPath", originalPicker); Restore(); Target(); }
        });
        Check("Cancelled file picker preserves invalid pending drafts and project state", () =>
        {
            Set(window, "_choosePngImportPath", new Func<string?>(() => null)); Set(window, "_editorDirty", true);
            Click("ImportPngFileButton"); Require(Field<bool>(window, "_editorDirty") && !project.CanUndo && project.Media.Count == 0, "Picker cancellation consumed drafts or imported content"); Set(window, "_editorDirty", false);
        });
        Check("Oversized and corrupt PNG files fail before any package change", () =>
        {
            var bad = Path.Combine(temporary, "invalid.png");
            foreach (var bytes in new[] { new byte[1048577], Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAACElEQVRub3QtemxpYq351UYAAAAASUVORK5CYII="), png[..^1] })
            {
                File.WriteAllBytes(bad, bytes); Set(window, "_choosePngImportPath", new Func<string?>(() => bad)); Click("ImportPngFileButton"); WaitFor(() => !Field<bool>(window, "_busy"));
                Require(project.Media.Count == 0 && !project.CanUndo && Control<Border>(window, "ErrorBanner").Visibility == Visibility.Visible, $"Rejected PNG partly imported or failed to report error (bytes={bytes.Length}, media={project.Media.Count}, undo={project.CanUndo}, error={Control<Border>(window, "ErrorBanner").Visibility})");
            }
        });
        Check("Independent PNG stream vectors preserve valid palette, 16-bit and Adam7 data and reject invalid zlib/filter/length", () =>
        {
            var method = typeof(MainWindow).GetMethod("ReadPngImport", BindingFlags.Static | BindingFlags.NonPublic)!;
            using var vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests/TramaRamo.ImageResourceChecks/png-stream-vectors.json"), System.Text.Encoding.UTF8));
            foreach (var vector in vectors.RootElement.EnumerateArray())
            {
                var path = Path.Combine(temporary, "vector.png"); var bytes = Convert.FromBase64String(vector.GetProperty("base64").GetString()!); File.WriteAllBytes(path, bytes);
                var accepted = false;
                try { var bundle = (StoryImageResourceBundle)method.Invoke(null, [path])!; accepted = bundle.ImageCount == 1; }
                catch (TargetInvocationException error) when (error.InnerException is InvalidDataException or NotSupportedException or IOException) { }
                Require(accepted == vector.GetProperty("valid").GetBoolean() && File.ReadAllBytes(path).SequenceEqual(bytes), "PNG stream result wrong: " + vector.GetProperty("name").GetString());
            }
        });
        Check("Standalone import respects busy and active pointer guards before choosing a file", () =>
        {
            var picks = 0; Set(window, "_choosePngImportPath", new Func<string?>(() => { picks++; return filePath; }));
            foreach (var field in new[] { "_busy", "_dragInProgress", "_marqueeActive" })
            { Set(window, field, true); Call(window, "ImportPngFileAsync"); Set(window, field, false); }
            Require(picks == 0 && !project.CanUndo, "Blocked import opened a picker or changed history"); Call(window, "UpdateChrome");
        });
        Check("Media selection lists mapped locations and the real Open location command selects its object", () =>
        {
            Call(window, "ApplyProject", donor); Call(window, "SetWorkspaceMode", false);
            var list = Control<ListBox>(window, "MediaList"); list.SelectedIndex = 0; Layout(window);
            Require(Control<ListBox>(window, "MediaUsesList").Items.Count == 1 && Control<Button>(window, "OpenMediaUseButton").IsEnabled, "Selected image has no mapped location");
            Call(window, "SetSlide", donor.Slides.Single(s => s.PartName == "story/slides/three.xml"), "", null, -1);
            Click("OpenMediaUseButton"); Layout(window);
            Require(Field<StorySlide>(window, "_slide").PartName == part && Field<StoryObject>(window, "_object").Id == "11111111-1111-4111-8111-111111111111" && !Field<bool>(window, "_storyView"), "Location command navigated to a fallback object or stayed in course view");
        });
        Check("Media location navigation honors draft cancellation and active pointer guards", () =>
        {
            var other = donor.Slides.Single(s => s.PartName == "story/slides/three.xml"); Call(window, "SetSlide", other, "", null, -1);
            Control<TextBox>(window, "SlideNameBox").Text = "Keep this draft"; Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.Cancel));
            Click("OpenMediaUseButton"); Require(Field<StorySlide>(window, "_slide").Id == other.Id && Control<TextBox>(window, "SlideNameBox").Text == "Keep this draft", "Cancelled location navigation discarded a draft");
            Set(window, "_nameDirty", false); Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.No));
            foreach (var flag in new[] { "_busy", "_dragInProgress", "_marqueeActive" })
            { Set(window, flag, true); Call(window, "OpenMediaUse_Click", window, new RoutedEventArgs()); Set(window, flag, false); }
            Require(Field<StorySlide>(window, "_slide").Id == other.Id, "Blocked media navigation changed the slide");
        });
        Check("Empty mapped-use lists disable navigation after opening a project without selected media", () =>
        {
            Target(); Layout(window); Require(Control<ListBox>(window, "MediaUsesList").Items.Count == 0 && !Control<Button>(window, "OpenMediaUseButton").IsEnabled, "Another project's media locations leaked into this workspace");
        });
        Check("Routed caption-track viewer switches tracks, exposes copyable cue text, closes, and shows an empty state", () =>
        {
            // Disposable copy of the fixture with one WebVTT and one SRT track; the fixture without captions supplies the empty state.
            var captioned = Path.Combine(temporary, "captioned.story"); File.Copy(fixture, captioned);
            using (var zip = ZipFile.Open(captioned, ZipArchiveMode.Update))
            {
                void AddCaption(string name, string content) { using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new System.Text.UTF8Encoding(false)); writer.Write(content); }
                AddCaption("story/media/a-track.vtt", "WEBVTT\n\n00:00:01.000 --> 00:00:02.500\nHello there\n\n00:00:03.000 --> 00:00:04.000\nSecond cue\n");
                AddCaption("story/media/b-track.srt", "1\n00:00:05,000 --> 00:00:06,000\nSRT cue\n");
            }
            var captionedHash = Hash(captioned); var captionedProject = StoryProject.Open(captioned);
            Require(captionedProject.GetCaptionCueTrackInventory().Count == 2, "Caption fixture did not produce two supported tracks");
            // The test window is never shown; give it a native handle so the product's Owner = this assignment is valid.
            new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
            var inspect = Field<Button>(window, "InspectCaptionTracksButton");
            var shown = 0; var closed = false; string? failure = null;
            Set(window, "_showCaptionTracksDialog", new Func<CaptionTracksDialog, bool?>(dialog =>
            {
                shown++;
                try
                {
                    dialog.Closed += (_, _) => closed = true; dialog.Show(); Layout(dialog);
                    Require(dialog.Owner == window && dialog.Title == "Caption tracks" && dialog.Tracks.Count == 2 && dialog.TrackSelector.IsEnabled && dialog.TrackSelector.Items.Count == 2 && dialog.TrackSelector.SelectedIndex == 0
                        && AutomationProperties.GetName(dialog.TrackSelector) == "Caption track" && AutomationProperties.GetName(dialog.CueText) == "Caption cues and timestamps"
                        && dialog.CueText.IsReadOnly && dialog.CueText.Visibility == Visibility.Visible && dialog.CueText.IsTabStop && dialog.TrackSelector.Focusable
                        && dialog.CloseButton.IsCancel && !dialog.CloseButton.IsDefault && (string)dialog.CloseButton.Content == "Close", "Caption viewer lost its owner, accessible names, track list, read-only cue text or Escape/Close button");
                    Require(dialog.Heading.Text == "VTT · 2 cues. Track language and media assignment are unavailable." && dialog.CueText.Text.Contains("Hello there", StringComparison.Ordinal)
                        && dialog.CueText.Text.Contains("Second cue", StringComparison.Ordinal) && dialog.CueText.Text.Contains("00:00:01.000", StringComparison.Ordinal) && dialog.CueText.SelectionLength == 0, "First caption track did not show its heading, timestamps and cues");
                    Require(System.Windows.Input.KeyboardNavigation.GetTabIndex(dialog.TrackSelector) < System.Windows.Input.KeyboardNavigation.GetTabIndex(dialog.CueText) && System.Windows.Input.KeyboardNavigation.GetTabIndex(dialog.CueText) < System.Windows.Input.KeyboardNavigation.GetTabIndex(dialog.CloseButton)
                        && dialog.CueText.IsReadOnlyCaretVisible && dialog.CueText.VerticalContentAlignment == VerticalAlignment.Top, "Caption viewer lost visual Tab order, visible read-only caret or top-aligned cue text");
                    var nameSetter = dialog.TrackSelector.ItemContainerStyle?.Setters.OfType<Setter>().SingleOrDefault(setter => setter.Property == AutomationProperties.NameProperty);
                    Require(nameSetter?.Value is System.Windows.Data.Binding { Converter: { } converter } && (string)converter.Convert(dialog.Tracks[0], typeof(string), null!, System.Globalization.CultureInfo.InvariantCulture) == "a-track.vtt, VTT · 2 cues"
                        && CaptionTracksDialog.FormatLabel(dialog.Tracks[1]) == "SRT · 1 cue", "Caption track items are not announced by file name, format and cue count");
                    inspect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Require(shown == 1, "A second caption viewer opened while one was open");
                    dialog.TrackSelector.SelectedIndex = 1; Layout(dialog);
                    Require(dialog.Heading.Text == "SRT · 1 cue. Track language and media assignment are unavailable." && dialog.CueText.Text.Contains("SRT cue", StringComparison.Ordinal)
                        && !dialog.CueText.Text.Contains("Hello there", StringComparison.Ordinal) && dialog.CueText.SelectionLength == 0, "Switching tracks did not replace the heading and cue text");
                    var start = dialog.CueText.Text.IndexOf("SRT cue", StringComparison.Ordinal); dialog.CueText.Select(start, "SRT cue".Length);
                    // Copy availability is checked through the command system so the user's real clipboard is never overwritten.
                    Require(dialog.CueText.SelectedText == "SRT cue" && System.Windows.Input.ApplicationCommands.Copy.CanExecute(null, dialog.CueText), "Selected cue text is not copyable from the read-only viewer");
                    dialog.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                catch (Exception error) { failure = error.Message; if (!closed) dialog.Close(); }
                return null;
            }));
            Call(window, "ApplyProject", captionedProject); Layout(window);
            Require(inspect.IsEnabled && (string)inspect.Content == "Inspect caption tracks…", "Caption viewer command unavailable for an open project");
            inspect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(failure == null, failure ?? ""); Require(shown == 1 && closed, "Routed caption viewer did not open once and close through its Close button");
            Require(!captionedProject.CanUndo && !captionedProject.CanRedo && Hash(captioned) == captionedHash, "Viewing caption tracks changed package bytes or history");
            shown = 0; closed = false; failure = null;
            Set(window, "_showCaptionTracksDialog", new Func<CaptionTracksDialog, bool?>(dialog =>
            {
                shown++;
                try
                {
                    dialog.Closed += (_, _) => closed = true; dialog.Show(); Layout(dialog);
                    Require(dialog.Tracks.Count == 0 && dialog.Heading.Text == "No supported caption cue tracks were found." && !dialog.TrackSelector.IsEnabled && dialog.TrackSelector.SelectedIndex == -1
                        && dialog.CueText.Visibility == Visibility.Collapsed && dialog.CloseButton.IsDefault && dialog.CloseButton.IsCancel && AutomationProperties.GetHelpText(dialog.CloseButton) == CaptionTracksDialog.EmptyMessage, "Caption viewer empty state lost its message, disabled selector, hidden cue text or default Close");
                    dialog.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                catch (Exception error) { failure = error.Message; if (!closed) dialog.Close(); }
                return null;
            }));
            Target(); inspect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(failure == null, failure ?? ""); Require(shown == 1 && closed, "Empty caption viewer did not open and close once through the routed command");
        });
        // Round 12: the real crop dialog, every routed pixel transform, and live announcements.
        var announced = new List<string>();
        Action<LiveTextBlock> listen = block => announced.Add(block.Text);
        var announcedEvent = typeof(LiveTextBlock).GetEvent("Announced", BindingFlags.NonPublic | BindingFlags.Static)!;
        announcedEvent.GetAddMethod(true)!.Invoke(null, [listen]);
        StoryImageResourceBundle TwoPixel()
        {
            var encode = typeof(MainWindow).GetMethod("EncodePicturePng", BindingFlags.Static | BindingFlags.NonPublic)!;
            var bitmap = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 255, 255, 255, 0, 0, 255 }, 8);
            return (StoryImageResourceBundle)encode.Invoke(null, [bitmap, CancellationToken.None])!;
        }
        (int Width, int Height, byte[] Pixels) Decode(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes);
            var frame = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames.Single();
            var pixels = new byte[frame.PixelWidth * frame.PixelHeight * 4];
            new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, frame.PixelWidth * 4, 0);
            return (frame.PixelWidth, frame.PixelHeight, pixels);
        }
        Check("Crop dialog focuses Left, labels every field, announces invalid input and commits the chosen fitted rectangle once", () =>
        {
            var seam = typeof(MainWindow).GetField("_showCropDialog", BindingFlags.Instance | BindingFlags.NonPublic)!;
            string? failure = null; var shown = 0;
            try
            {
                var picture = project.ImportAndPlacePicture(TwoPixel(), project.Slides[0]);
                Target(); Call(window, "SetSlide", project.Slides[0], "", picture.Id, -1);
                var before = project.GetPackagePartBytes(picture.PartName);
                new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
                seam.SetValue(window, new Func<CropPictureDialog, bool?>(dialog =>
                {
                    shown++;
                    try
                    {
                        dialog.Show(); Layout(dialog);
                        Require(dialog.Owner == window && dialog.Title == "Crop picture" && ReferenceEquals(System.Windows.Input.FocusManager.GetFocusedElement(dialog), dialog.LeftInput)
                            && dialog.LeftInput.SelectionLength == dialog.LeftInput.Text.Length, "Crop dialog did not open with Left focused and selected");
                        foreach (var (input, name) in new[] { (dialog.LeftInput, "Left (pixels)"), (dialog.TopInput, "Top (pixels)"), (dialog.WidthInput, "Width (pixels)"), (dialog.HeightInput, "Height (pixels)") })
                        {
                            var label = AutomationProperties.GetLabeledBy(input) as Label;
                            var peerName = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(input).GetName();
                            Require(label != null && ReferenceEquals(label.Target, input) && peerName == name, $"Crop field is announced as \"{peerName}\", expected \"{name}\"");
                        }
                        Require(dialog.WidthInput.Text == "2" && dialog.HeightInput.Text == "1" && dialog.ApplyButton.IsDefault && dialog.CancelButton.IsCancel
                            && AutomationProperties.GetHelpText(dialog.FitFrame).Contains("without stretching", StringComparison.Ordinal), "Crop dialog defaults, default/cancel buttons or fit help are wrong");
                        announced.Clear();
                        dialog.WidthInput.Text = "0"; dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(dialog);
                        Require(dialog.IsVisible && dialog.Result == null && dialog.ValidationText.Text.StartsWith("Enter whole numbers", StringComparison.Ordinal)
                            && announced.Contains(dialog.ValidationText.Text) && ReferenceEquals(System.Windows.Input.FocusManager.GetFocusedElement(dialog), dialog.LeftInput),
                            "Invalid crop input was accepted, not announced, or did not return focus to the first field");
                        dialog.WidthInput.Text = "2"; announced.Clear(); dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(dialog);
                        Require(dialog.IsVisible && dialog.ValidationText.Text.Contains("nothing to crop", StringComparison.Ordinal) && announced.Contains(dialog.ValidationText.Text)
                            && ReferenceEquals(System.Windows.Input.FocusManager.GetFocusedElement(dialog), dialog.WidthInput), "A whole-image crop was accepted silently");
                        dialog.LeftInput.Text = " 1 "; dialog.WidthInput.Text = "1"; dialog.FitFrame.IsChecked = true;
                        dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(window);
                        Require(!dialog.IsVisible && dialog.Result == new Int32Rect(1, 0, 1, 1), "A valid crop did not close the dialog with its rectangle");
                    }
                    catch (Exception error) { failure = error.Message; dialog.Close(); }
                    return true;
                }));
                announced.Clear();
                Click("CropPictureButton"); Layout(window);
                Require(failure == null, failure ?? ""); Require(shown == 1, "Crop dialog did not open exactly once");
                var cropped = project.Slides[0].Objects.Single(o => o.Id == picture.Id); var result = Decode(project.GetMediaBytes(cropped.ImagePartName!)!);
                Require(result.Width == 1 && result.Height == 1 && result.Pixels.SequenceEqual(new byte[] { 255, 0, 0, 255 })
                    && cropped.X == picture.X && cropped.Y == picture.Y && Math.Abs(cropped.Width - cropped.Height) < 0.0001, "The dialog's fitted crop did not reach the package");
                Require(announced.Any(text => text.StartsWith("Cropped the picture and fit its frame", StringComparison.Ordinal)), "The crop result was not announced in the status bar");
                Click("UndoButton");
                Require(project.Media.Count == 1 && before.SequenceEqual(project.GetPackagePartBytes(picture.PartName)), "The dialog crop needed more than one Undo");
                Call(window, "SetSlide", project.Slides[0], "", picture.Id, -1);
                seam.SetValue(window, new Func<CropPictureDialog, bool?>(dialog => { shown++; dialog.Show(); dialog.Close(); return false; }));
                Click("CropPictureButton");
                Require(shown == 2 && project.Media.Count == 1 && before.SequenceEqual(project.GetPackagePartBytes(picture.PartName)), "Cancelling the crop dialog changed the package");
            }
            finally { seam.SetValue(window, null); Restore(); }
        });
        // Round 14: the editor is shown (off screen, never activated) so the IsVisible focus-return paths run.
        Check("Shown editor returns focus to Crop after the crop dialog cancels or commits, and the empty caption viewer focuses Close then returns to Inspect", () =>
        {
            var seam = typeof(MainWindow).GetField("_showCropDialog", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var preferences = Path.Combine(temporary, "focus-preferences"); Directory.CreateDirectory(preferences);
            Set(window, "_getRecoveryPreferenceDirectory", new Func<string>(() => preferences));
            var captionSeam = Field<Func<CaptionTracksDialog, bool?>>(window, "_showCaptionTracksDialog");
            string? failure = null;
            try
            {
                window.ShowActivated = false; window.ShowInTaskbar = false; window.WindowStartupLocation = WindowStartupLocation.Manual; window.Left = -32000; window.Top = -32000;
                window.Show(); Layout(window);
                Require(window.IsVisible, "The editor window could not be shown for the focus check");
                var picture = project.ImportAndPlacePicture(TwoPixel(), project.Slides[0]);
                Target(); Call(window, "SetSlide", project.Slides[0], "", picture.Id, -1); Layout(window);
                var crop = Field<Button>(window, "CropPictureButton"); var before = project.GetPackagePartBytes(picture.PartName);
                // The window is never activated, so UIElement.Focus() can only set logical focus, and only while nothing in the
                // window holds it. Clearing it before each dialog shows which control the product focuses after the dialog closes.
                void ClearFocus() => System.Windows.Input.FocusManager.SetFocusedElement(window, null);
                ClearFocus();
                Require(crop.IsEnabled && System.Windows.Input.FocusManager.GetFocusedElement(window) == null, "Crop is unavailable or logical focus could not be cleared");
                seam.SetValue(window, new Func<CropPictureDialog, bool?>(dialog => { dialog.Show(); Layout(dialog); dialog.Close(); return false; }));
                crop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(window);
                Require(ReferenceEquals(System.Windows.Input.FocusManager.GetFocusedElement(window), crop) && before.SequenceEqual(project.GetPackagePartBytes(picture.PartName)),
                    $"Cancelling the crop dialog did not return focus to Crop, or changed the package (focused {System.Windows.Input.FocusManager.GetFocusedElement(window)?.GetType().Name ?? "none"})");
                ClearFocus();
                seam.SetValue(window, new Func<CropPictureDialog, bool?>(dialog =>
                {
                    try
                    {
                        dialog.Show(); Layout(dialog); dialog.LeftInput.Text = "1"; dialog.WidthInput.Text = "1";
                        dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    catch (Exception error) { failure = error.Message; dialog.Close(); }
                    return true;
                }));
                crop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(window);
                Require(failure == null, failure ?? "");
                Require(!before.SequenceEqual(project.GetPackagePartBytes(picture.PartName)) && ReferenceEquals(System.Windows.Input.FocusManager.GetFocusedElement(window), Field<Button>(window, "CropPictureButton")) && Field<Button>(window, "CropPictureButton").IsEnabled,
                    "A committed crop did not return focus to Crop");
                Restore();
                var inspect = Field<Button>(window, "InspectCaptionTracksButton"); ClearFocus();
                var opened = 0;
                Set(window, "_showCaptionTracksDialog", new Func<CaptionTracksDialog, bool?>(dialog =>
                {
                    opened++;
                    try
                    {
                        dialog.Show(); Layout(dialog);
                        Require(dialog.Tracks.Count == 0 && ReferenceEquals(System.Windows.Input.FocusManager.GetFocusedElement(dialog), dialog.CloseButton) && dialog.CloseButton.IsDefault,
                            "The empty caption viewer did not open with keyboard focus on Close");
                        dialog.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    catch (Exception error) { failure = error.Message; dialog.Close(); }
                    return null;
                }));
                Require(inspect.IsEnabled, "Inspect caption tracks is unavailable for an open project");
                inspect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(window);
                Require(failure == null, failure ?? "");
                Require(opened == 1 && ReferenceEquals(System.Windows.Input.FocusManager.GetFocusedElement(window), inspect), "Closing the caption viewer did not return focus to Inspect caption tracks");
            }
            finally { seam.SetValue(window, null); Set(window, "_showCaptionTracksDialog", captionSeam); window.Hide(); Restore(); }
        });
        // Round 15: one bounded PNG decoder and encoder for import, JPEG normalization, crop, rotate and flip.
        Check("PNG file import and pixel transforms share one bounded PNG decoder, and only the codec file encodes or decodes PNG", () =>
        {
            var appSource = Path.Combine(root, "src/TramaRamo.App");
            foreach (var file in Directory.EnumerateFiles(appSource, "*.cs", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file) == "MainWindow.PngCodec.cs" || file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) || file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)) continue;
                var text = File.ReadAllText(file);
                Require(!text.Contains("new PngBitmapEncoder", StringComparison.Ordinal) && !text.Contains("new PngBitmapDecoder", StringComparison.Ordinal) && !text.Contains("BitmapDecoder.Create", StringComparison.Ordinal),
                    $"{Path.GetFileName(file)} encodes or decodes PNG outside MainWindow.PngCodec.cs");
            }
            var read = typeof(MainWindow).GetMethod("ReadTransformFrame", BindingFlags.Static | BindingFlags.NonPublic)!;
            var import = typeof(MainWindow).GetMethod("ReadPngImport", BindingFlags.Static | BindingFlags.NonPublic)!;
            Exception? Fails(MethodInfo method, object? argument)
            {
                try { method.Invoke(null, [argument]); return null; }
                catch (TargetInvocationException error) when (error.InnerException is InvalidDataException or NotSupportedException or IOException) { return error.InnerException; }
            }
            Require(Fails(read, null) is NotSupportedException && Fails(read, new byte[1048577]) is NotSupportedException, "Pixel transforms accepted a missing or over-limit PNG resource");
            byte[] Gray(int width, int height)
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null, new byte[width * height], width)));
                using var output = new MemoryStream(); encoder.Save(output); return output.ToArray();
            }
            var atLimit = Gray(4000, 4000); var overLimit = Gray(4001, 4000);
            Require(atLimit.Length <= 1048576 && overLimit.Length <= 1048576, "The pixel-limit fixtures are larger than 1 MiB");
            Require(Fails(read, atLimit) == null && Fails(read, overLimit) is NotSupportedException { Message: var transformMessage } && transformMessage.StartsWith("Picture transforms support up to 16 million pixels", StringComparison.Ordinal),
                "Pixel transforms did not accept exactly 16 million pixels and refuse one row more with their own message");
            var overPath = Path.Combine(temporary, "over-pixels.png"); File.WriteAllBytes(overPath, overLimit);
            Require(Fails(import, overPath) is NotSupportedException { Message: var importMessage } && importMessage.StartsWith("PNG file import currently supports images up to 16 million pixels", StringComparison.Ordinal),
                "PNG file import lost its own pixel-limit message");
            using var vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests/TramaRamo.ImageResourceChecks/png-stream-vectors.json"), System.Text.Encoding.UTF8));
            foreach (var vector in vectors.RootElement.EnumerateArray())
            {
                var bytes = Convert.FromBase64String(vector.GetProperty("base64").GetString()!); var path = Path.Combine(temporary, "shared-vector.png"); File.WriteAllBytes(path, bytes);
                var valid = vector.GetProperty("valid").GetBoolean();
                Require((Fails(read, bytes) == null) == valid && (Fails(import, path) == null) == valid, "Import and transforms disagree on PNG stream vector: " + vector.GetProperty("name").GetString());
            }
        });
        Check("A JPEG-bound picture keeps Replace from file but disables crop, rotate and flip", () =>
        {
            using var jpegVectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests/portable-image-resources/jpeg-import-vectors.json"), System.Text.Encoding.UTF8));
            var jpeg = Convert.FromBase64String(jpegVectors.RootElement.GetProperty("vectors")[0].GetProperty("base64").GetString()!);
            const string jpegAsset = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb", jpegMedia = "story/media/photo.jpg";
            var path = Path.Combine(temporary, "jpeg-bound.story"); File.Copy(fixture, path);
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
            {
                void Replace(string name, byte[] bytes) { zip.GetEntry(name)?.Delete(); using var stream = zip.CreateEntry(name).Open(); stream.Write(bytes); }
                byte[] Text(string text) => new System.Text.UTF8Encoding(false).GetBytes(text);
                using (var reader = new StreamReader(zip.GetEntry("story/story.xml")!.Open()))
                {
                    var story = reader.ReadToEnd(); reader.Dispose();
                    Replace("story/story.xml", Text(story.Replace("<mediaLst/>", "<mediaLst><media g='" + jpegAsset + "' type='Jpeg'><md5Checksum><stream>" + Convert.ToHexString(MD5.HashData(jpeg)) + "</stream></md5Checksum></media></mediaLst>", StringComparison.Ordinal)));
                }
                Replace(part, Text("<sld g='s1' name='Photo'><shapeLst><pic g='33333333-3333-4333-8333-333333333333' verG='44444444-4444-4444-8444-444444444444' name='Photo' zOrder='0' state='7' assetG='" + jpegAsset + "'><loc l='10' t='20' r='210' b='120'/></pic></shapeLst></sld>"));
                Replace("story/slides/_rels/one.xml.rels", Text("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='source' Type='media' Target='/" + jpegMedia + "'/></Relationships>"));
                Replace(jpegMedia, jpeg);
                Replace("[Content_Types].xml", Text("<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='xml' ContentType='application/xml'/><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='png' ContentType='image/png'/><Default Extension='jpg' ContentType='image/jpeg'/></Types>"));
            }
            var hash = Hash(path); var jpegProject = StoryProject.Open(path);
            try
            {
                var photo = jpegProject.Slides.Single(slide => slide.PartName == part).Objects.Single();
                Require(photo.ImagePartName != null && jpegProject.GetMediaBytes(photo.ImagePartName)!.SequenceEqual(jpeg), "The JPEG fixture did not map its picture to the JPEG resource");
                Call(window, "ApplyProject", jpegProject); Call(window, "SetWorkspaceMode", false);
                Call(window, "SetSlide", jpegProject.Slides.Single(slide => slide.PartName == part), "", photo.Id, -1); Layout(window);
                Require(Field<StoryObject?>(window, "_object")?.Id == photo.Id, "The JPEG-bound picture was not selected");
                Require(Field<Button>(window, "ReplacePictureFromFileButton").IsEnabled, "A JPEG-bound picture lost Replace from file");
                foreach (var name in new[] { "CropPictureButton", "RotatePictureButton", "RotatePictureCounterclockwiseButton", "FlipPictureButton", "FlipPictureVerticallyButton" })
                    Require(!Field<Button>(window, name).IsEnabled, name + " is enabled for a JPEG-bound picture");
                Require(!jpegProject.CanUndo && Hash(path) == hash, "Selecting the JPEG-bound picture changed the package or history");
            }
            finally { Target(); }
        });
        Check("All four routed pixel transforms are named, keyboard-focusable, exact and undo in one step", () =>
        {
            try
            {
                var picture = project.ImportAndPlacePicture(TwoPixel(), project.Slides[0]);
                Target(); Call(window, "SetSlide", project.Slides[0], "", picture.Id, -1);
                var before = project.GetPackagePartBytes(picture.PartName);
                foreach (var (button, name, width, height, first) in new[]
                {
                    ("RotatePictureButton", "Rotate clockwise", 1, 2, (byte)0),
                    ("RotatePictureCounterclockwiseButton", "Rotate counterclockwise", 1, 2, (byte)255),
                    ("FlipPictureButton", "Flip horizontally", 2, 1, (byte)255),
                    ("FlipPictureVerticallyButton", "Flip vertically", 2, 1, (byte)0)
                })
                {
                    var control = Control<Button>(window, button);
                    Require(control.IsEnabled && control.Focusable && control.IsTabStop && AutomationProperties.GetName(control) == name, $"{name} is not a named keyboard-focusable command");
                    announced.Clear(); Click(button); Layout(window);
                    var changed = project.Slides[0].Objects.Single(o => o.Id == picture.Id); var result = Decode(project.GetMediaBytes(changed.ImagePartName!)!);
                    Require(result.Width == width && result.Height == height && result.Pixels[0] == first && result.Pixels[2] == 255 - first
                        && changed.Width == picture.Width && changed.Height == picture.Height && changed.X == picture.X, $"{name} produced the wrong pixels or moved the frame");
                    Require(announced.Any(text => text.Contains("The picture frame is unchanged", StringComparison.Ordinal)), $"{name} result was not announced");
                    Click("UndoButton");
                    Require(project.Media.Count == 1 && before.SequenceEqual(project.GetPackagePartBytes(picture.PartName)) && project.CanUndo, $"{name} did not undo in exactly one step");
                    Call(window, "SetSlide", project.Slides[0], "", picture.Id, -1);
                }
            }
            finally { Restore(); }
        });
        Check("Status and every dialog validation message are live text that announces its own words", () =>
        {
            var status = Control<LiveTextBlock>(window, "StatusText");
            Require(AutomationProperties.GetLiveSetting(status) == AutomationLiveSetting.Polite && AutomationProperties.GetName(status).Length == 0, "Status bar is not a polite live region announced by its text");
            announced.Clear(); Call(window, "SetStatus", "Announced status", true); Layout(window);
            Call(window, "SetStatus", "Quiet background status", false); Layout(window);
            Require(announced.SequenceEqual(new[] { "Announced status" }), "Status announcements were missing or a quiet update was announced: " + string.Join(" | ", announced));
            var sources = Directory.GetFiles(Path.Combine(root, "src/TramaRamo.App"), "*.cs");
            var plain = sources.SelectMany(file => File.ReadAllLines(file).Select(line => (file, line)))
                .Where(item => System.Text.RegularExpressions.Regex.IsMatch(item.line, @"\bTextBlock\s+(ValidationText|WarningText|StateText|_status)\b.*=\s*new\(\)|\bvar\s+(status|message|validation)\w*\s*=\s*new\s+TextBlock\b")).Select(item => Path.GetFileName(item.file)).ToList();
            var named = sources.SelectMany(file => File.ReadAllLines(file).Select(line => (file, line)))
                .Where(item => System.Text.RegularExpressions.Regex.IsMatch(item.line, @"AutomationProperties\.SetName\((ValidationText|WarningText|StateText|_status)\b")).Select(item => Path.GetFileName(item.file)).ToList();
            Require(plain.Count == 0 && named.Count == 0, "Live message text is a plain TextBlock or has a fixed name in: " + string.Join(", ", plain.Concat(named)));
        });
        Check("File replacement is refused when the picture's image changes while the file picker is open", () =>
        {
            var picker = Field<Func<string?>>(window, "_choosePngImportPath");
            try
            {
                var picture = project.ImportAndPlacePicture(StoryImageResourceBundle.FromPng(png), project.Slides[0]);
                Target(); Call(window, "SetSlide", project.Slides[0], "", picture.Id, -1);
                Set(window, "_choosePngImportPath", new Func<string?>(() =>
                {
                    // Another edit replaces the same picture's image before the file choice returns.
                    project.ImportPictureReplacement(project.Slides[0].Objects.Single(o => o.Id == picture.Id), StoryImageResourceBundle.FromPng(png));
                    Call(window, "RefreshProject", picture.PartName, picture.Id, "", -1); // as every editor action does
                    return filePath;
                }));
                Click("ReplacePictureFromFileButton"); WaitFor(() => !Field<bool>(window, "_busy"));
                var changed = project.Slides[0].Objects.Single(o => o.Id == picture.Id).ImagePartName;
                var mediaAfterPicker = project.Media.Count;
                Require(mediaAfterPicker == 2 && changed != picture.ImagePartName, $"Expected only the in-flight replacement (2 media items, changed binding); found {mediaAfterPicker} media items");
                Click("UndoButton");
                Require(project.Media.Count == 1 && project.Slides[0].Objects.Single(o => o.Id == picture.Id).ImagePartName == picture.ImagePartName,
                    "The stale file replacement was committed on top of the newer image");
            }
            finally { Set(window, "_choosePngImportPath", picker); Restore(); }
        });
        Check("Count messages use the singular noun for one item", () =>
        {
            var of = typeof(MainWindow).Assembly.GetType("TramaRamo.App.Counted")!.GetMethod("Of", BindingFlags.Static | BindingFlags.Public)!;
            string Of(int n, string s, string p) => (string)of.Invoke(null, [n, s, p])!;
            Require(Of(1, "slide", "slides") == "1 slide" && Of(0, "slide", "slides") == "0 slides" && Of(2, "match", "matches") == "2 matches"
                && Of(1, "child", "children") == "1 child", "Counted.Of did not choose the noun by count");
            // Counts that can be 1 must go through Counted.Of; group members and multi-selection are always two or more.
            var raw = Directory.GetFiles(Path.Combine(root, "src/TramaRamo.App"), "*.cs").SelectMany(file => File.ReadAllLines(file).Select((line, i) => (file, line, i)))
                .Where(item => System.Text.RegularExpressions.Regex.IsMatch(item.line, @"\{[^{}""]*\} (slides|objects|matches|images|layers|attributes|children|compatibility notices|explicit descriptions)\b")
                    && !item.line.Contains("objects selected", StringComparison.Ordinal))
                .Select(item => $"{Path.GetFileName(item.file)}:{item.i + 1}").ToList();
            Require(raw.Count == 0, "Count message without a singular form: " + string.Join(", ", raw));
        });
        announcedEvent.GetRemoveMethod(true)!.Invoke(null, [listen]);
        var report = new { timestamp_utc = DateTimeOffset.UtcNow, app_sha256 = Hash(typeof(MainWindow).Assembly.Location), core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = Cases.Count - _failures, failed = _failures, cases = Cases,
            approach = "Actual WPF Copy and Media import controls using isolated clipboard transport, destination/session ownership, action-boundary reads, busy/pointer/draft guards, media list/history/save refresh and client render. OS pointer/key injection and native Storyline acceptance are separate gates." };
        CorpusPaths.WriteAllText(Path.Combine(root, "docs/image-resource-ui-pending-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new System.Text.UTF8Encoding(false));
        if (_failures == 0) Directory.Delete(temporary, true);
        Console.WriteLine(JsonSerializer.Serialize(report)); Set(window, "_allowClose", true); window.Close(); app.Shutdown(); return _failures == 0 ? 0 : 1;
    }
    private static void WaitFor(Func<bool> completed)
    {
        var frame = new DispatcherFrame(); var watch = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) => { if (completed() || watch.Elapsed > TimeSpan.FromSeconds(30)) frame.Continue = false; };
        timer.Start(); try { Dispatcher.PushFrame(frame); } finally { timer.Stop(); }
        Require(completed(), "Asynchronous PNG import did not finish");
    }
    private static void Set(MainWindow window, string name, object value) => typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, value);
    private static T Field<T>(MainWindow window, string name) => (T)typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
    private static object? Call(MainWindow window, string name, params object?[] values) => typeof(MainWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, values);
    private static T Control<T>(MainWindow window, string name) where T : class => (T)window.FindName(name);
    private static void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    private static void Check(string name, Action action) { try { action(); Cases.Add(new { name, passed = true }); } catch (Exception e) { _failures++; Cases.Add(new { name, passed = false, detail = e.ToString(), context = FailureContext() }); } }
    private static object? FailureContext()
    {
        try
        {
            var window = _observedWindow; if (window == null) return null;
            var project = Field<StoryProject?>(window, "_project"); var error = Control<TextBlock>(window, "ErrorText").Text;
            return new { busy = Field<bool>(window, "_busy"), media_count = project?.Media.Count, pending = project?.PendingChanges,
                can_undo = project?.CanUndo, can_redo = project?.CanRedo, selected_slide = Field<StorySlide?>(window, "_slide")?.PartName,
                error_visible = Control<Border>(window, "ErrorBanner").Visibility.ToString(), error_title = Control<TextBlock>(window, "ErrorTitle").Text,
                error_text = error.Length <= 8192 ? error : error[..8192] + " [truncated]" };
        }
        catch (Exception error) { return new { diagnostic_error = error.ToString() }; }
    }
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    private static void Layout(Window window) { var content = (FrameworkElement)window.Content; content.Measure(new Size(window.Width, window.Height)); content.Arrange(new Rect(0, 0, window.Width, window.Height)); content.UpdateLayout(); var frame = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false)); Dispatcher.PushFrame(frame); content.UpdateLayout(); }
    private static void Capture(Window window, int width, int height, string path)
    {
        window.Width = width; window.Height = height; Layout(window); var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var background = new DrawingVisual(); using (var dc = background.RenderOpen()) dc.DrawRectangle(window.Background, null, new Rect(0, 0, width, height)); image.Render(background); image.Render((Visual)window.Content);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(path); png.Save(file);
    }
}
