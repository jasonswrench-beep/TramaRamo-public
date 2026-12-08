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

internal static class CourseStructureUIChecks
{
    private static readonly List<object> Cases = []; private static int _failures;
    [STAThread]
    public static int Main(string[] args)
    {
        var root = Path.GetFullPath(args[0]); var output = Path.Combine(root, "check-results/course-structure-ui-v015"); Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"; XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var resources = XDocument.Load(Path.Combine(root, "src/TramaRamo.App/App.xaml"));
        app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", x), resources.Root!.Element(ns + "Application.Resources")!.Elements()).ToString());
        var temporary = Path.Combine(Path.GetTempPath(), "StoryCanvasSlideCreationUI", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
        var fixture = Path.Combine(temporary, "source.story");
        using (var zip = ZipFile.Open(fixture, ZipArchiveMode.Create))
        {
            void Add(string part, string text) { using var writer = new StreamWriter(zip.CreateEntry(part).Open(), new System.Text.UTF8Encoding(false)); writer.Write(text); }
            Add("story/story.xml", "<story pG='scene1'><propLst><sz w='960' h='540'/></propLst><sceneLst><scene g='scene1' name='Introduction'><sldIdLst><sldId>r1</sldId></sldIdLst></scene><scene g='empty' name='Empty'><sldIdLst/></scene></sceneLst></story>");
            Add("story/_rels/story.xml.rels", "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='r1' Type='slide' Target='slides/one.xml'/><Relationship Id='theme' Type='theme' Target='theme/theme.xml'/></Relationships>");
            Add("[Content_Types].xml", "<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='xml' ContentType='application/xml'/><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/></Types>");
            Add("story/slides/one.xml", "<sld g='44444444-4444-4444-8444-444444444444' name='Original'><shapeLst/></sld>");
            Add("story/theme/theme.xml", "<theme name='Theme'><mstrIdLst><sldId>master</sldId></mstrIdLst></theme>");
            Add("story/theme/_rels/theme.xml.rels", "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='master' Type='slideMaster' Target='../slideMasters/base.xml'/></Relationships>");
            Add("story/slideMasters/base.xml", "<master role='Content' name='Base'><shapeLst/></master>");
            Add("story/slideMasters/_rels/base.xml.rels", "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='layout' Type='slideLayout' Target='../slideLayouts/blank.xml'/></Relationships>");
            Add("story/slideLayouts/blank.xml", "<layout g='55555555-5555-4555-8555-555555555555' internalG='33333333-3333-4333-8333-333333333333' name='Blank' role='Content'><shapeLst/><trigLst/></layout>");
        }
        var original = Hash(fixture); var project = StoryProject.Open(fixture); var window = new MainWindow { Width = 1440, Height = 900 };
        Set(window, "_readObjectClipboard", new Func<string?>(() => null));
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Show(Func<CourseOrganizationDialog, bool?> show) => Set(window, "_showCourseOrganizationDialog", show);
        void Open() => Click(Control<Button>(window, "OrganizeCourseButton"));
        void Restore() { while (project.CanUndo) project.Undo(); Call(window, "RefreshProject", project.Slides[0].PartName, null, "", -1); Call(window, "SetWorkspaceMode", false); Layout(window); }
        Call(window, "ApplyProject", project); Call(window, "SetWorkspaceMode", false); Layout(window);
        Check("Routed duplicate slide selects the independent copy and refreshes navigation counts", () =>
        {
            string? id = null;
            Show(d => { Require(d.DuplicateSlideButton.IsEnabled && !d.DeleteSlideButton.IsEnabled && !d.DeleteSceneContentsButton.IsEnabled, "Initial capabilities wrong"); Click(d.DuplicateSlideButton); id = ((StorySlide)d.SlidesInput.SelectedItem).Id; Require(id != project.Slides.First().Id && d.NoticeText.Text.StartsWith("Change applied"), "Duplicate failed or selection stale"); d.Close(); return false; });
            Open(); Require(project.Slides.Count == 2 && Control<TextBlock>(window, "ProjectCounts").Text.Contains("2 slides"), "Editor counts stale");
            Call(window, "Undo_Click", window, new RoutedEventArgs()); Require(project.Slides.Count == 1 && !project.CanUndo, "Duplicate not one editor Undo"); Call(window, "Redo_Click", window, new RoutedEventArgs()); Require(project.Slides.Any(s => s.Id == id), "Editor Redo lost copy"); Restore();
        });
        Check("Routed scene duplication retains slide labels and selects the added scene", () =>
        {
            string? id = null;
            Show(d => { Click(d.DuplicateSceneButton); var copy = (StoryScene)d.ScenePicker.SelectedItem; id = copy.Id; Require(copy.Name == "Introduction copy" && copy.Slides.Single().Name == "Original" && d.DeleteSceneContentsButton.IsEnabled, "Scene copy lost labels or selection"); d.Close(); return false; });
            Open(); Require(project.Scenes.Count == 3 && Control<TextBlock>(window, "ProjectCounts").Text.Contains("3 scenes"), "Editor scene count stale"); Call(window, "Undo_Click", window, new RoutedEventArgs()); Require(project.Scenes.Count == 2 && !project.CanUndo, "Scene copy not atomic"); Call(window, "Redo_Click", window, new RoutedEventArgs()); Require(project.Scenes.Any(s => s.Id == id), "Scene Redo lost copy"); Restore();
        });
        Check("Routed slide deletion restores content through editor Undo and survives save/reopen", () =>
        {
            Show(d => { Click(d.DuplicateSlideButton); Require(d.DeleteSlideButton.IsEnabled, "Copy cannot delete"); Click(d.DeleteSlideButton); Require(project.Slides.Count == 1 && ((StorySlide)d.SlidesInput.SelectedItem).Name == "Original", "Deleted selection not repaired"); d.Close(); return false; });
            Open(); var outputPath = Path.Combine(temporary, "deleted-slide.story"); project.SaveCopy(outputPath); Require(StoryProject.Open(outputPath).Slides.Count == 1, "Deleted slide reappeared"); Call(window, "Undo_Click", window, new RoutedEventArgs()); Require(project.Slides.Count == 2, "Delete Undo lost slide"); Restore();
        });
        Check("Routed nonempty scene deletion repairs selection and restores the whole scene", () =>
        {
            Show(d => { Click(d.DuplicateSceneButton); Click(d.DeleteSceneContentsButton); Require(project.Scenes.Count == 2 && ((StoryScene)d.ScenePicker.SelectedItem).Id == "scene1", "Deleted scene retained selection"); d.Close(); return false; });
            Open(); Call(window, "Undo_Click", window, new RoutedEventArgs()); Require(project.Scenes.Count == 3 && project.Slides.Count == 2, "Scene deletion Undo incomplete"); Restore();
        });
        Check("Guarded actions leave source history and a useful explanation on rejected routed input", () =>
        {
            Show(d => { Click(d.DeleteSlideButton); Require(project.Slides.Count == 1 && !project.CanUndo && d.NoticeText.Text.Contains("starting scene"), "Guarded source removed or error hidden"); d.Close(); return false; });
            Open(); Require(!project.IsDirty, "Rejected action dirtied source"); Restore();
        });
        Check("Structure dialog arranges its real controls at minimum width and retains accessible labels", () =>
        {
            var d = new CourseOrganizationDialog(project, "scene1", project.Slides[0].PartName, () => { });
            Capture(d, 620, 730, Path.Combine(output, "course-structure-dialog.png"));
            Require(d.DuplicateSlideButton.ActualWidth > 60 && d.DuplicateSceneButton.ActualWidth > 60 && AutomationProperties.GetName(d.SlidesInput) == "Slides in this scene", "Controls inaccessible or unarranged"); d.Close();
        });
        Require(Hash(fixture) == original, "Original UI fixture changed");
        var report = new { timestamp_utc = DateTimeOffset.UtcNow, app_sha256 = Hash(typeof(MainWindow).Assembly.Location), core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = Cases.Count - _failures, failed = _failures, cases = Cases,
            approach = "Actual WPF toolbar/dialog controls, invalid drafts, destination/position selection, source creation, object authoring, save/reopen, history, accessibility names, minimum-width layout and arranged-client captures. OS pointer injection and native Storyline acceptance remain separate." };
        CorpusPaths.WriteAllText(Path.Combine(root, "docs/course-structure-ui-v015-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new System.Text.UTF8Encoding(false));
        Console.WriteLine(JsonSerializer.Serialize(report)); Set(window, "_allowClose", true); window.Close(); app.Shutdown(); return _failures == 0 ? 0 : 1;
    }
    private static void Set(MainWindow w, string name, object value) => typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(w, value);
    private static T Field<T>(MainWindow w, string name) => (T)typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(w)!;
    private static object? Call(MainWindow w, string name, params object?[] values) => typeof(MainWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(w, values);
    private static T Control<T>(MainWindow w, string name) where T : class => (T)w.FindName(name);
    private static string Hash(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }
    private static void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    private static void Check(string name, Action action) { try { action(); Cases.Add(new { name, passed = true }); } catch (Exception e) { _failures++; Cases.Add(new { name, passed = false, detail = e.ToString() }); } }
    private static void Layout(Window w) { var content = (FrameworkElement)w.Content; content.Measure(new Size(w.Width, w.Height)); content.Arrange(new Rect(0, 0, w.Width, w.Height)); content.UpdateLayout(); var frame = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false)); Dispatcher.PushFrame(frame); content.UpdateLayout(); }
    private static void Capture(Window w, int width, int height, string path)
    {
        w.Width = width; w.Height = height; Layout(w); var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); var background = new DrawingVisual();
        using (var dc = background.RenderOpen()) dc.DrawRectangle(w.Background, null, new Rect(0, 0, width, height)); image.Render(background); image.Render((Visual)w.Content);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(path); encoder.Save(file);
    }
}
