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

internal static class CourseOrganizationUIChecks
{
    private static readonly List<object> Cases = []; private static int _failures;
    [STAThread]
    public static int Main(string[] args)
    {
        var root = Path.GetFullPath(args[0]); var output = Path.Combine(root, "check-results/course-organization-ui-v013"); Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"; XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var xml = XDocument.Load(Path.Combine(root, "src/TramaRamo.App/App.xaml"));
        app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", x), xml.Root!.Element(ns + "Application.Resources")!.Elements()).ToString());
        var temporary = Path.Combine(Path.GetTempPath(), "StoryCanvasCourseOrganizationUI", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
        var fixture = Path.Combine(temporary, "source.story");
        using (var zip = ZipFile.Open(fixture, ZipArchiveMode.Create))
        {
            void Add(string part, string text) { using var w = new StreamWriter(zip.CreateEntry(part).Open(), new System.Text.UTF8Encoding(false)); w.Write(text); }
            Add("story/story.xml", "<story pG='scene1'><propLst><sz w='720' h='540'/></propLst><sceneLst><scene g='scene1' name='Alpha'><sldIdLst><sldId>r1</sldId><sldId>r2</sldId></sldIdLst></scene><scene g='scene2' name='Beta'><sldIdLst><sldId>r3</sldId></sldIdLst></scene><scene g='empty' name='Empty'><sldIdLst/></scene></sceneLst></story>");
            Add("story/_rels/story.xml.rels", "<Relationships><Relationship Id='r1' Type='slide' Target='slides/one.xml'/><Relationship Id='r2' Type='slide' Target='slides/two.xml'/><Relationship Id='r3' Type='slide' Target='slides/three.xml'/></Relationships>");
            foreach (var (part, id, name) in new[] { ("one", "s1", "Introduction"), ("two", "s2", "Learning activity"), ("three", "s3", "Assessment") })
                Add("story/slides/" + part + ".xml", "<sld g='" + id + "' name='" + name + "'><shapeLst/></sld>");
        }
        var original = Hash(fixture); var project = StoryProject.Open(fixture); var window = new MainWindow { Width = 1440, Height = 900 };
        Set(window, "_readObjectClipboard", new Func<string?>(() => null));
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Show(Func<CourseOrganizationDialog, bool?> show) => Set(window, "_showCourseOrganizationDialog", show);
        void Open() => Click(Control<Button>(window, "OrganizeCourseButton"));
        void Restore() { while (project.CanUndo) project.Undo(); Call(window, "RefreshProject", null, null, "", null); Call(window, "SetWorkspaceMode", false); Layout(window); }
        Check("Actual toolbar action respects project, busy and active-drag guards", () =>
        {
            var opened = 0; Show(d => { opened++; d.Close(); return false; }); Require(!Control<Button>(window, "OrganizeCourseButton").IsEnabled, "No-project button enabled");
            Call(window, "OrganizeCourse_Click", window, new RoutedEventArgs()); Require(opened == 0, "No-project handler opened dialog");
            Call(window, "ApplyProject", project); Call(window, "SetWorkspaceMode", false); Layout(window); Require(Control<Button>(window, "OrganizeCourseButton").IsEnabled, "Loaded project action disabled");
            Call(window, "SetBusy", true, "Testing", "", false); Require(!Control<Button>(window, "OrganizeCourseButton").IsEnabled, "Busy button enabled"); Call(window, "OrganizeCourse_Click", window, new RoutedEventArgs()); Call(window, "SetBusy", false, "", "", false);
            Set(window, "_dragInProgress", true); Call(window, "OrganizeCourse_Click", window, new RoutedEventArgs()); Set(window, "_dragInProgress", false); Require(opened == 0 && !project.CanUndo, "Guard allowed mutation");
        });
        Check("Routed rename refreshes editor navigation and supports editor Undo/Redo", () =>
        {
            Show(d => { Require(d.ScenePicker.SelectedItem is StoryScene { Id: "scene1" }, "Dialog did not adopt current scene"); d.SceneNameInput.Text = "Revised introduction"; Click(d.RenameSceneButton); Require(d.NoticeText.Text.StartsWith("Change applied"), "Rename failed"); d.Close(); return false; });
            Open(); Layout(window); Require(project.Scenes[0].Name == "Revised introduction", "Source did not change");
            Require(Control<ComboBox>(window, "SceneCombo").Items.Cast<StoryScene>().Any(s => s.Name == "Revised introduction"), "Editor scene selector stale");
            Call(window, "Undo_Click", window, new RoutedEventArgs()); Require(project.Scenes[0].Name == "Alpha" && !project.CanUndo, "Editor Undo failed"); Call(window, "Redo_Click", window, new RoutedEventArgs()); Require(project.Scenes[0].Name == "Revised introduction", "Editor Redo failed"); Restore();
        });
        Check("Invalid scene-name drafts remain visible and can be corrected once", () =>
        {
            Show(d => { d.SceneNameInput.Text = "   "; Click(d.RenameSceneButton); Require(d.SceneNameInput.Text == "   " && !project.CanUndo && d.NoticeText.Text.Contains("scene name"), "Invalid draft changed content or disappeared"); d.SceneNameInput.Text = "Corrected"; Click(d.RenameSceneButton); Require(project.Scenes[0].Name == "Corrected", "Retry failed"); d.Close(); return false; });
            Open(); Require(project.Scenes.Count == 3, "Retry duplicated scene"); Restore();
        });
        Check("Scene and slide order controls retain selection and change source order", () =>
        {
            Show(d =>
            {
                d.SlidesInput.SelectedIndex = 1; Click(d.SlideEarlierButton); Require(project.Scenes[0].Slides[0].Id == "s2" && ((StorySlide)d.SlidesInput.SelectedItem).Id == "s2", "Slide move lost selection/order");
                Click(d.SceneLaterButton); Require(project.Scenes[1].Id == "scene1" && ((StoryScene)d.ScenePicker.SelectedItem).Id == "scene1", "Scene reorder lost selection/order"); d.Close(); return false;
            }); Open(); Restore();
        });
        Check("Starting scene and cross-scene movement use actual dialog commands", () =>
        {
            Show(d =>
            {
                d.ScenePicker.SelectedItem = d.ScenePicker.Items.Cast<StoryScene>().Single(s => s.Id == "scene2"); Click(d.StartingSceneButton); Require(project.StartingSceneId == "scene2" && !d.StartingSceneButton.IsEnabled, "Start command failed");
                d.ScenePicker.SelectedItem = d.ScenePicker.Items.Cast<StoryScene>().Single(s => s.Id == "scene1"); d.SlidesInput.SelectedIndex = 1;
                d.DestinationPicker.SelectedItem = d.DestinationPicker.Items.Cast<StoryScene>().Single(s => s.Id == "scene2"); Click(d.MoveSlideButton);
                Require(project.Scenes.Single(s => s.Id == "scene2").Slides.Last().Id == "s2" && ((StoryScene)d.ScenePicker.SelectedItem).Id == "scene2" && ((StorySlide)d.SlidesInput.SelectedItem).Id == "s2", "Cross-scene destination/selection wrong"); d.Close(); return false;
            }); Open(); Restore();
        });
        Check("New-scene command refreshes counts and selects the moved source slide", () =>
        {
            Show(d => { d.SlidesInput.SelectedIndex = 1; d.NewSceneNameInput.Text = "Activity scene"; Click(d.SplitSceneButton); Require(project.Scenes.Count == 4 && ((StoryScene)d.ScenePicker.SelectedItem).Name == "Activity scene" && ((StorySlide)d.SlidesInput.SelectedItem).Id == "s2", "New scene command failed"); d.Close(); return false; });
            Open(); Require(Control<TextBlock>(window, "ProjectCounts").Text.Contains("4 scenes"), "Sidebar scene count stale"); var saved = Path.Combine(temporary, "organized.story"); project.SaveCopy(saved); Require(StoryProject.Open(saved).Scenes.Last().Slides.Single().Id == "s2", "Editor organization did not reopen");
            Call(window, "Undo_Click", window, new RoutedEventArgs()); Require(project.Scenes.Count == 3 && !project.CanUndo, "New scene was not one Undo"); Restore();
        });
        Check("Empty-scene deletion and close-without-change preserve source history", () =>
        {
            Show(d => { d.ScenePicker.SelectedItem = d.ScenePicker.Items.Cast<StoryScene>().Single(s => s.Id == "empty"); Require(d.DeleteSceneButton.IsEnabled && !d.StartingSceneButton.IsEnabled, "Empty-scene affordances wrong"); Click(d.DeleteSceneButton); Require(project.Scenes.Count == 2 && d.ScenePicker.Items.Count == 2, "Empty scene not deleted"); d.Close(); return false; }); Open(); Restore();
            Show(d => { d.Close(); return false; }); Open(); Require(!project.CanUndo, "Closing created history");
        });
        Check("Dialog fields expose accessible names and full layout at minimum width", () =>
        {
            var dialog = new CourseOrganizationDialog(project, "scene1", "story/slides/two.xml", () => { });
            Require(AutomationProperties.GetName(dialog.ScenePicker) == "Scene" && AutomationProperties.GetName(dialog.SceneNameInput) == "Scene name" && AutomationProperties.GetName(dialog.SlidesInput) == "Slides in this scene" && AutomationProperties.GetName(dialog.DestinationPicker) == "Destination scene" && AutomationProperties.GetName(dialog.NewSceneNameInput) == "New scene name", "Organization fields lack accessible names");
            Capture(dialog, 680, 730, Path.Combine(output, "course-organization-dialog.png"));
            Require(dialog.ScenePicker.ActualWidth > 250 && dialog.SlidesInput.ActualHeight >= 130 && dialog.SplitSceneButton.ActualWidth > 100, "Controls not arranged"); dialog.Close();
            Capture(window, 1440, 900, Path.Combine(output, "course-organization-editor.png"));
        });
        Require(Hash(fixture) == original, "Original source fixture changed");
        var report = new { timestamp_utc = DateTimeOffset.UtcNow, app_sha256 = Hash(typeof(MainWindow).Assembly.Location), core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = Cases.Count - _failures, failed = _failures, cases = Cases,
            approach = "Actual routed WPF toolbar/dialog commands, navigation/count refresh, selection/history/save/reopen, accessible field names and arranged-client renders. OS pointer/key injection and native Storyline acceptance are separate gates." };
        CorpusPaths.WriteAllText(Path.Combine(root, "docs/course-organization-ui-v013-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new System.Text.UTF8Encoding(false));
        Console.WriteLine(JsonSerializer.Serialize(report)); Set(window, "_allowClose", true); window.Close(); app.Shutdown(); return _failures == 0 ? 0 : 1;
    }
    private static void Set(MainWindow window, string name, object value) => typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, value);
    private static object? Call(MainWindow window, string name, params object?[] values) => typeof(MainWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, values);
    private static T Control<T>(MainWindow window, string name) where T : class => (T)window.FindName(name);
    private static void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    private static void Check(string name, Action action) { try { action(); Cases.Add(new { name, passed = true }); } catch (Exception e) { _failures++; Cases.Add(new { name, passed = false, detail = e.ToString() }); } }
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    private static void Layout(Window window) { var content = (FrameworkElement)window.Content; content.Measure(new Size(window.Width, window.Height)); content.Arrange(new Rect(0, 0, window.Width, window.Height)); content.UpdateLayout(); var frame = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false)); Dispatcher.PushFrame(frame); content.UpdateLayout(); }
    private static void Capture(Window window, int width, int height, string path)
    {
        window.Width = width; window.Height = height; Layout(window); var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var background = new DrawingVisual(); using (var dc = background.RenderOpen()) dc.DrawRectangle(window.Background, null, new Rect(0, 0, width, height)); image.Render(background); image.Render((Visual)window.Content);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(path); png.Save(file);
    }
}
