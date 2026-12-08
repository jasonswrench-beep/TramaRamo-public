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

internal static class SlideCreationUIChecks
{
    private static readonly List<object> Cases = []; private static int _failures;
    [STAThread]
    public static int Main(string[] args)
    {
        var root = Path.GetFullPath(args[0]); var output = Path.Combine(root, "check-results/slide-creation-ui-v014"); Directory.CreateDirectory(output);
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
            Add("story/slides/one.xml", "<sld g='original-slide' name='Original'><shapeLst/></sld>");
            Add("story/theme/theme.xml", "<theme name='Theme'><mstrIdLst><sldId>master</sldId></mstrIdLst></theme>");
            Add("story/theme/_rels/theme.xml.rels", "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='master' Type='slideMaster' Target='../slideMasters/base.xml'/></Relationships>");
            Add("story/slideMasters/base.xml", "<master role='Content' name='Base'><shapeLst/></master>");
            Add("story/slideMasters/_rels/base.xml.rels", "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='layout' Type='slideLayout' Target='../slideLayouts/blank.xml'/></Relationships>");
            Add("story/slideLayouts/blank.xml", "<layout g='55555555-5555-4555-8555-555555555555' internalG='33333333-3333-4333-8333-333333333333' name='Blank' role='Content'><shapeLst/><trigLst/></layout>");
        }
        var original = Hash(fixture); var project = StoryProject.Open(fixture); var window = new MainWindow { Width = 1440, Height = 900 };
        Set(window, "_readObjectClipboard", new Func<string?>(() => null));
        void Show(Func<SlideCreationDialog, bool?> show) => Set(window, "_showSlideCreationDialog", show);
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void AddSlide() => Click(Control<Button>(window, "NewSlideButton"));
        void AddScene() => Click(Control<Button>(window, "NewSceneButton"));
        void Restore() { while (project.CanUndo) project.Undo(); Call(window, "RefreshProject", project.Slides[0].PartName, null, "", -1); Call(window, "SetWorkspaceMode", false); Layout(window); }

        Check("New-slide/scene toolbar commands honor project, busy and active-drag guards", () =>
        {
            var opened = 0; Show(d => { opened++; d.Close(); return false; });
            Require(!Control<Button>(window, "NewSlideButton").IsEnabled && !Control<Button>(window, "NewSceneButton").IsEnabled, "Empty workspace exposes insertion");
            Call(window, "NewSlide_Click", window, new RoutedEventArgs()); Require(opened == 0, "No-project handler opened dialog");
            Call(window, "ApplyProject", project); Call(window, "SetWorkspaceMode", false); Layout(window); Require(Control<Button>(window, "NewSlideButton").IsEnabled, "Loaded source cannot insert");
            Call(window, "SetBusy", true, "Testing", "", false); Require(!Control<Button>(window, "NewSlideButton").IsEnabled && !Control<Button>(window, "NewSceneButton").IsEnabled, "Busy insertion enabled"); Call(window, "NewScene_Click", window, new RoutedEventArgs()); Call(window, "SetBusy", false, "", "", false);
            Set(window, "_dragInProgress", true); Call(window, "NewSlide_Click", window, new RoutedEventArgs()); Set(window, "_dragInProgress", false); Require(opened == 0 && !project.CanUndo, "Guard allowed mutation");
        });
        Check("Routed slide insertion opens selected editable blank content with refreshed counts", () =>
        {
            Show(d => { Require(d.LayoutInput.Items.Count == 1 && ((StoryBlankSlideLayout)d.LayoutInput.SelectedItem).DisplayName == "Blank | Base", "Owned blank layout not offered"); d.SlideNameInput.Text = "New learning slide"; Require(d.TryCreate(), d.ValidationText.Text); d.Close(); return true; });
            AddSlide(); Layout(window); var added = project.Slides.Single(s => s.Name == "New learning slide");
            Require(Field<StorySlide>(window, "_slide").Id == added.Id && !Field<bool>(window, "_storyView") && Field<StoryObject?>(window, "_object") == null, "New blank slide not selected/empty");
            Require(Control<TextBlock>(window, "ProjectCounts").Text.Contains("2 slides") && Control<Button>(window, "NewTextButton").IsEnabled, "Counts or content creation controls stale");
            Set(window, "_showCreationDialog", new Func<ObjectCreationDialog, bool?>(d => { d.ContentInput.Text = "Editable new slide"; return d.TryCreate(); })); Click(Control<Button>(window, "NewTextButton"));
            Require(project.Slides.Single(s => s.Id == added.Id).Objects.Single().Text == "Editable new slide" && Control<TextBox>(window, "TextEditor").IsEnabled, "New slide content not editable");
            var saved = Path.Combine(temporary, "edited.story"); project.SaveCopy(saved); Require(StoryProject.Open(saved).Slides.Single(s => s.Id == added.Id).Objects.Single().Text == "Editable new slide", "Editor save/reopen failed");
            Call(window, "Undo_Click", window, new RoutedEventArgs()); Call(window, "Undo_Click", window, new RoutedEventArgs()); Require(project.Slides.Count == 1 && !project.CanUndo, "Editor Undo left new slide/content");
            Call(window, "Redo_Click", window, new RoutedEventArgs()); Require(project.Slides.Any(s => s.Id == added.Id), "Editor Redo lost slide identity"); Restore();
        });
        Check("New-scene action from Story View creates and selects its first slide atomically", () =>
        {
            Call(window, "SetWorkspaceMode", true);
            Show(d => { d.SceneNameInput.Text = "New unit"; d.SlideNameInput.Text = "Unit opener"; Require(d.TryCreate() && d.TryCreate(), d.ValidationText.Text); d.Close(); return true; });
            AddScene(); var created = project.Scenes.Single(s => s.Name == "New unit"); var added = created.Slides.Single();
            Require(project.Scenes.Count == 3 && project.Slides.Count == 2 && Field<StorySlide>(window, "_slide").Id == added.Id && !Field<bool>(window, "_storyView"), "Scene action duplicated content or left selection stale");
            Require(Control<TextBlock>(window, "ProjectCounts").Text.Contains("3 scenes"), "Scene count not refreshed");
            Call(window, "Undo_Click", window, new RoutedEventArgs()); Require(project.Scenes.Count == 2 && project.Slides.Count == 1 && !project.CanUndo, "New scene/slide not one editor Undo"); Restore();
        });
        Check("Invalid insertion drafts retain fields and retry without duplicate creation", () =>
        {
            Show(d => { d.SlideNameInput.Text = "   "; Require(!d.TryCreate() && !project.CanUndo && d.SlideNameInput.Text == "   ", "Invalid draft changed source or vanished"); d.SlideNameInput.Text = "Corrected"; Require(d.TryCreate() && d.TryCreate(), d.ValidationText.Text); d.Close(); return true; });
            AddSlide(); Require(project.Slides.Count == 2 && project.Slides.Count(s => s.Name == "Corrected") == 1, "Retry duplicated slide"); Restore();
            Show(d => { d.SceneNameInput.Text = ""; d.SlideNameInput.Text = "Retained title"; Require(!d.TryCreate() && d.SlideNameInput.Text == "Retained title" && !project.CanUndo, "Invalid scene draft lost title/history"); d.Close(); return false; }); AddScene(); Require(!project.CanUndo, "Cancel applied invalid scene");
        });
        Check("Destination scene and insertion position are applied to the selected source", () =>
        {
            Show(d => { d.SceneInput.SelectedItem = d.SceneInput.Items.Cast<StoryScene>().Single(s => s.Id == "empty"); Require(d.PositionInput.Items.Count == 1, "Foreign current slide offered in empty destination"); d.SlideNameInput.Text = "Empty destination"; Require(d.TryCreate(), d.ValidationText.Text); d.Close(); return true; }); AddSlide();
            Require(project.Scenes.Single(s => s.Id == "empty").Slides.Single().Name == "Empty destination", "Insertion crossed destination ownership"); Restore();
            Show(d => { d.PositionInput.SelectedIndex = 1; d.SlideNameInput.Text = "Before original"; Require(d.TryCreate(), d.ValidationText.Text); d.Close(); return true; }); AddSlide(); Require(project.Scenes[0].Slides.First().Name == "Before original", "Before-current position ignored"); Restore();
        });
        Check("Cancel preserves existing Redo and package contents", () =>
        {
            project.RenameSlide(project.Slides[0], "Redo"); project.Undo(); Call(window, "RefreshProject", null, null, "", -1);
            Show(d => { d.Close(); return false; }); AddSlide(); AddScene(); Require(project.CanRedo && !project.CanUndo && project.Slides.Count == 1, "Cancel changed history"); project.Redo(); Require(project.Slides[0].Name == "Redo", "Cancel lost Redo"); Restore();
        });
        Check("Unsupported layouts show an explanation and cannot mutate source", () =>
        {
            var noLayout = StoryProject.Open(fixture);
            noLayout.ApplyPackageChanges(new Dictionary<string, byte[]> { ["story/theme/theme.xml"] = System.Text.Encoding.UTF8.GetBytes("<theme><mstrIdLst/></theme>") }, new Dictionary<string, byte[]>(), []);
            var prior = noLayout.PendingChanges; var dialog = new SlideCreationDialog(noLayout, true, null, null);
            Require(!dialog.CreateButton.IsEnabled && dialog.ValidationText.Text.Contains("empty content layout") && !dialog.TryCreate() && noLayout.PendingChanges == prior && noLayout.Slides.Count == 1, "Unsupported layout exposed a dummy creation command"); dialog.Close();
        });
        Check("Insertion fields expose accessible names and toolbar fits the minimum editor width", () =>
        {
            var dialog = new SlideCreationDialog(project, false, "scene1", "story/slides/one.xml");
            Require(AutomationProperties.GetName(dialog.SceneInput) == "Destination scene" && AutomationProperties.GetName(dialog.SlideNameInput) == "Slide name" && AutomationProperties.GetName(dialog.LayoutInput) == "Blank layout" && AutomationProperties.GetName(dialog.PositionInput) == "Slide position", "Insertion fields lack accessible names");
            Capture(dialog, 520, 560, Path.Combine(output, "new-slide-dialog.png")); Require(dialog.SlideNameInput.ActualWidth > 300 && dialog.CreateButton.ActualWidth > 60, "Insertion fields not arranged"); dialog.Close();
            var sceneDialog = new SlideCreationDialog(project, true, "scene1", null); Require(AutomationProperties.GetName(sceneDialog.SceneNameInput) == "Scene name", "Scene-name field has no accessible label"); Capture(sceneDialog, 520, 560, Path.Combine(output, "new-scene-dialog.png")); sceneDialog.Close();
            window.Width = 1080; Layout(window); var button = Control<Button>(window, "NewSceneButton"); var right = button.TransformToAncestor((Visual)window.Content).Transform(new Point(button.ActualWidth, 0)).X; Require(right < 1080 && button.ActualHeight > 20, "Insertion toolbar clipped at minimum width"); window.Width = 1440; Layout(window);
        });
        Check("New slide can render real authored content in the editor", () =>
        {
            Show(d => { d.SlideNameInput.Text = "A new authoring canvas"; return d.TryCreate(); }); AddSlide();
            Set(window, "_showCreationDialog", new Func<ObjectCreationDialog, bool?>(d => { d.ContentInput.Text = "Build your next learning activity here."; return d.TryCreate(); })); Click(Control<Button>(window, "NewTextButton"));
            Capture(window, 1440, 900, Path.Combine(output, "new-slide-editor.png")); Require(Control<Canvas>(window, "Stage").Children.OfType<Border>().Any(b => b.Tag is StoryObject), "New source object not rendered on stage"); Restore();
        });

        Require(Hash(fixture) == original, "Original UI fixture changed");
        var report = new { timestamp_utc = DateTimeOffset.UtcNow, app_sha256 = Hash(typeof(MainWindow).Assembly.Location), core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = Cases.Count - _failures, failed = _failures, cases = Cases,
            approach = "Actual WPF toolbar/dialog controls, invalid drafts, destination/position selection, source creation, object authoring, save/reopen, history, accessibility names, minimum-width layout and arranged-client captures. OS pointer injection and native Storyline acceptance remain separate." };
        CorpusPaths.WriteAllText(Path.Combine(root, "docs/slide-creation-ui-v014-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new System.Text.UTF8Encoding(false));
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
