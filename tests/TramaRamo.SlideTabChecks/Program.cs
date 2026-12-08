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

internal static class SlideTabUIChecks
{
    private static readonly List<object> Cases = []; private static int _failures;
    [STAThread]
    public static int Main(string[] args)
    {
        var root = Path.GetFullPath(args[0]); var output = Path.Combine(root, "check-results/slide-tabs-pending"); Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"; XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var xml = XDocument.Load(Path.Combine(root, "src/TramaRamo.App/App.xaml"));
        app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", x), xml.Root!.Element(ns + "Application.Resources")!.Elements()).ToString());
        var temporary = Path.Combine(Path.GetTempPath(), "StoryCanvasSlideTabUI", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
        var fixture = Path.Combine(temporary, "source.story");
        using (var zip = ZipFile.Open(fixture, ZipArchiveMode.Create))
        {
            void Add(string part, string text) { using var w = new StreamWriter(zip.CreateEntry(part).Open(), new System.Text.UTF8Encoding(false)); w.Write(text); }
            Add("story/story.xml", "<story pG='scene1'><propLst><sz w='720' h='540'/></propLst><sceneLst><scene g='scene1' name='Alpha'><sldIdLst><sldId>r1</sldId><sldId>r2</sldId></sldIdLst></scene><scene g='scene2' name='Beta'><sldIdLst><sldId>r3</sldId></sldIdLst></scene><scene g='empty' name='Empty'><sldIdLst/></scene></sceneLst></story>");
            Add("story/_rels/story.xml.rels", "<Relationships><Relationship Id='r1' Type='slide' Target='slides/one.xml'/><Relationship Id='r2' Type='slide' Target='slides/two.xml'/><Relationship Id='r3' Type='slide' Target='slides/three.xml'/></Relationships>");
            foreach (var (part, id, name) in new[] { ("one", "s1", "Introduction"), ("two", "s2", "Learning activity"), ("three", "s3", "Assessment") })
                Add("story/slides/" + part + ".xml", "<sld g='" + id + "' name='" + name + "'><shapeLst/><sldLayerLst><sldLayer g='layer' name='Details'><shapeLst/></sldLayer></sldLayerLst></sld>");
        }
        var original = Hash(fixture); var project = StoryProject.Open(fixture); var window = new MainWindow { Width = 1440, Height = 900 };
        Set(window, "_readObjectClipboard", new Func<string?>(() => null));
        Call(window, "ApplyProject", project); Call(window, "SetWorkspaceMode", false); Layout(window);
        string Part(string stem) => "story/slides/" + stem + ".xml";
        List<string> Tabs() => (List<string>)typeof(MainWindow).GetField("_openSlideParts", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        string Current() => ((StorySlide)typeof(MainWindow).GetField("_slide", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!).PartName;
        void OpenTab(string stem) { Call(window, "SetWorkspaceMode", true); Call(window, "SelectMapSlide", Part(stem), true); Layout(window); }
        void SelectTab(string stem) { Call(window, "ActivateSlideTab", Part(stem)); Layout(window); }
        void CloseTab(string stem, bool others = false) { Call(window, "CloseSlideTab", Part(stem), others); Layout(window); }
        void Reset() { Set(window, "_nameDirty", false); while (project.CanUndo) project.Undo(); Call(window, "ApplyProject", project); Call(window, "SetWorkspaceMode", false); Layout(window); }
        Check("Story View opening keeps independent tabs and does not create project history", () =>
        {
            OpenTab("two"); OpenTab("three");
            Require(Tabs().SequenceEqual(new[] { Part("one"), Part("two"), Part("three") }) && Current() == Part("three"), "Opening replaced a previous tab");
            Require(!project.CanUndo && !project.IsDirty && project.Slides.Count == 3, "Opening tabs mutated source");
            OpenTab("two"); Require(Tabs().Count == 3 && Current() == Part("two"), "Reopening created duplicate tab"); Reset();
        });
        Check("Scene-strip navigation replaces active tab and selecting an existing tab does not duplicate it", () =>
        {
            OpenTab("two");
            Call(window, "SlideTree_Changed", window, new RoutedPropertyChangedEventArgs<object>(null!, new TreeViewItem { Tag = project.Slides.Single(s => s.PartName == Part("three")) })); Layout(window);
            Require(Tabs().SequenceEqual(new[] { Part("one"), Part("three") }), "Scene strip did not replace active slot");
            SelectTab("one"); Require(Current() == Part("one") && Tabs().Count == 2, "Existing tab not selected"); Reset();
        });
        Check("Tab activation restores owned layer and selected object after model refresh", () =>
        {
            var selected = project.CreateObject(project.Slides[0], new StoryObjectCreationOptions { Text = "Layer label" }, "layer");
            Call(window, "RefreshProject", Part("one"), selected.Id, "layer", -1); OpenTab("two"); SelectTab("one");
            Require((string)typeof(MainWindow).GetField("_layerId", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)! == "layer"
                && ((StoryObject)typeof(MainWindow).GetField("_object", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!).Id == selected.Id, "Tab lost its owned view context");
            SelectTab("two"); Call(window, "SetWorkspaceMode", true); Call(window, "SelectMapSlide", Part("one"), false); Layout(window);
            SelectTab("two"); SelectTab("one");
            Require((string)typeof(MainWindow).GetField("_layerId", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)! == "layer", "Story View focus overwrote the tab view");
            OpenTab("one"); Require((string)typeof(MainWindow).GetField("_layerId", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)! == "layer", "Story View reopen did not restore an existing tab");
            project.RenameScene(project.Scenes[0], "Refresh context"); Call(window, "RefreshProject", null, null, null, null); SelectTab("two"); SelectTab("one");
            Require(((StoryObject)typeof(MainWindow).GetField("_object", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!).Id == selected.Id, "Model refresh left a stale object identity"); Reset();
        });
        Check("Closing inactive and final tabs preserves applied edits and one-step history", () =>
        {
            OpenTab("two"); project.RenameScene(project.Scenes[0], "Applied scene"); Call(window, "RefreshProject", null, null, "", null);
            CloseTab("one"); Require(Tabs().SequenceEqual(new[] { Part("two") }) && Current() == Part("two") && project.IsDirty && project.CanUndo, "Close deleted or saved content");
            CloseTab("two"); Require(Tabs().Count == 0 && (bool)typeof(MainWindow).GetField("_storyView", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)! && project.Slides.Count == 3 && project.IsDirty, "Last close deleted source or reopened itself");
            var saved = Path.Combine(temporary, "closed-tabs.story"); project.SaveCopy(saved); Require(StoryProject.Open(saved).Scenes[0].Name == "Applied scene", "Closed-tab edits were lost");
            project.Undo(); Require(!project.CanUndo && project.Scenes[0].Name == "Alpha", "Closing changed history"); Reset();
        });
        Check("Close Other Tabs keeps the requested tab and focuses it when the old active tab closes", () =>
        {
            OpenTab("two"); OpenTab("three"); CloseTab("two", true);
            Require(Tabs().SequenceEqual(new[] { Part("two") }) && Current() == Part("two") && !project.CanUndo, "Close other tabs selected wrong survivor"); Reset();
        });
        Check("Unapplied draft Cancel prevents tab activation and closing without losing input", () =>
        {
            OpenTab("two"); Control<TextBox>(window, "SlideNameBox").Text = "Pending name";
            Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.Cancel));
            SelectTab("one"); CloseTab("two");
            Require(Current() == Part("two") && Tabs().Count == 2 && Control<TextBox>(window, "SlideNameBox").Text == "Pending name" && !project.CanUndo, "Cancel lost draft/tab/source");
            Set(window, "_nameDirty", false); Reset();
        });
        Check("Draft Apply on closing commits exactly once while draft Discard does not change source", () =>
        {
            OpenTab("two"); Control<TextBox>(window, "SlideNameBox").Text = "Applied before close";
            Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.Yes)); CloseTab("two");
            Require(project.Slides.Single(s => s.PartName == Part("two")).Name == "Applied before close" && Tabs().Count == 1 && project.CanUndo, "Applied draft did not survive close");
            project.Undo(); Require(!project.CanUndo, "Apply-close added multiple history entries"); Reset();
            OpenTab("two"); Control<TextBox>(window, "SlideNameBox").Text = "Discard on switch";
            Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.No)); SelectTab("one");
            Require(Current() == Part("one") && project.Slides.Single(s => s.PartName == Part("two")).Name == "Learning activity" && !project.CanUndo, "Discard changed source"); Reset();
        });
        Check("Busy and active pointer guards block navigation and close, with accessible controls", () =>
        {
            OpenTab("two"); Call(window, "SetBusy", true, "Test", "", false);
            var buttons = Control<StackPanel>(window, "OpenSlideTabs").Children.Cast<Border>().SelectMany(b => ((StackPanel)b.Child).Children.Cast<Button>()).ToArray();
            Require(buttons.Length == 4 && buttons.All(b => !b.IsEnabled && AutomationProperties.GetName(b).Length > 0), "Busy/accessibility tab controls wrong");
            CloseTab("two"); SelectTab("one"); Require(Current() == Part("two") && Tabs().Count == 2, "Busy action changed tabs"); Call(window, "SetBusy", false, "", "", false);
            foreach (var field in new[] { "_dragInProgress", "_marqueeActive" }) { Set(window, field, true); CloseTab("two"); SelectTab("one"); Set(window, field, false); Require(Current() == Part("two") && Tabs().Count == 2, "Active pointer action changed tabs"); }
            Reset();
        });
        Check("Source rename and Undo refresh open labels without adding duplicate tabs", () =>
        {
            OpenTab("two"); Control<TextBox>(window, "SlideNameBox").Text = "Revised slide"; Call(window, "Rename_Click", window, new RoutedEventArgs()); Layout(window);
            string Labels() => string.Join("|", Control<StackPanel>(window, "OpenSlideTabs").Children.Cast<Border>().Select(b => ((Button)((StackPanel)b.Child).Children[0]).Content));
            Require(Labels().Contains("Revised slide") && Tabs().Count == 2, "Rename left stale tab label"); Call(window, "Undo_Click", window, new RoutedEventArgs()); Layout(window);
            Require(Labels().Contains("Learning activity") && Tabs().Count == 2, "Undo left stale tab label"); Reset();
        });
        Check("Project replacement clears open tabs even when part paths and source IDs match", () =>
        {
            OpenTab("two"); OpenTab("three"); var reopened = StoryProject.Open(fixture); Call(window, "ApplyProject", reopened); Layout(window);
            Require(Tabs().Count == 0 && Control<StackPanel>(window, "OpenSlideTabs").Children.Count == 0, "New project inherited old tabs");
            Call(window, "SetWorkspaceMode", false); Require(Tabs().SequenceEqual(new[] { Part("one") }), "New project did not open independent first view"); Reset();
        });
        Check("Routed tab buttons select and close the intended source; minimum window layout renders", () =>
        {
            OpenTab("two");
            var panel = (StackPanel)((Border)Control<StackPanel>(window, "OpenSlideTabs").Children[0]).Child;
            ((Button)panel.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(window); Require(Current() == Part("one"), "Select button is not wired");
            panel = (StackPanel)((Border)Control<StackPanel>(window, "OpenSlideTabs").Children[1]).Child;
            ((Button)panel.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(window); Require(Tabs().Count == 1 && project.Slides.Count == 3, "Close button deleted source");
            Capture(window, 1080, 700, Path.Combine(output, "slide-tabs-minimum.png")); Reset();
        });
        Require(Hash(fixture) == original, "Original source fixture changed");
        var report = new { timestamp_utc = DateTimeOffset.UtcNow, app_sha256 = Hash(typeof(MainWindow).Assembly.Location), core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = Cases.Count - _failures, failed = _failures, cases = Cases,
            approach = "Actual WPF slide-tab buttons, queued navigation, view restoration, draft Apply/Discard/Cancel, close/close-others, source/history/save independence, accessible names and minimum-window client render. OS pointer/key injection and native Storyline acceptance are separate gates." };
        CorpusPaths.WriteAllText(Path.Combine(root, "docs/slide-tabs-pending-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new System.Text.UTF8Encoding(false));
        if (_failures == 0) Directory.Delete(temporary, true);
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
