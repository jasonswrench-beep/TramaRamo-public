using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using TramaRamo.App;
using TramaRamo.Core;

internal static class AuthoringChecks
{
    private static readonly List<object> Cases = []; private static int _failures;
    [STAThread]
    public static int Main(string[] args)
    {
        var root = Path.GetFullPath(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
        var output = Path.Combine(root, "check-results", "authoring-v012"); Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var xml = XDocument.Load(Path.Combine(root, "src", "TramaRamo.App", "App.xaml"));
        app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", x), xml.Root!.Element(ns + "Application.Resources")!.Elements()).ToString());
        var fixture = Path.Combine(root, "check-results", "text-v012", "fixture.story");
        var project = StoryProject.Open(fixture);
        var window = new MainWindow { Width = 1440, Height = 1000 };
        Call(window, "ApplyProject", project); Call(window, "SetWorkspaceMode", false); Layout(window);
        StoryObject Item(string id) => project.Slides[0].Objects.Single(o => o.Id == id);
        void Select(string id, int scope = -1) { Call(window, "SetSlide", project.Slides[0], "", id, scope); Control<TabControl>(window, "InspectorTabs").SelectedIndex = 1; Layout(window); }
        Check("Button and quiz Normal labels expose whole-object editing and font formatting", () =>
        {
            Select("button");
            Require(Control<TextBox>(window, "TextEditor").IsEnabled && Control<TextBox>(window, "TextEditor").Text == "Start", "Button editor is disabled or wrong");
            Require(Control<Button>(window, "FormatTextButton").IsEnabled, "State label formatting unavailable");
            Require(!Control<TextBox>(window, "WidthBox").IsEnabled && Control<TextBox>(window, "XBox").IsEnabled, "State geometry should permit movement only");
            Select("choice"); Require(Control<TextBox>(window, "TextEditor").Text == "Choice A", "Quiz label editor missing");
        });
        Check("Whole-object text, position and slide name apply as one undo action", () =>
        {
            Select("mixed");
            Control<TextBox>(window, "TextEditor").Text = "Edited whole object\nSecond paragraph";
            Control<TextBox>(window, "XBox").Text = "50"; Control<TextBox>(window, "SlideNameBox").Text = "Edited fixture";
            Control<Button>(window, "ApplyTextButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(Item("mixed").Text.StartsWith("Edited whole") && Item("mixed").X == 10 && project.Slides[0].Name == "Fixture", "Text-only Apply affected other drafts");
            Require(Field<bool>(window, "_boundsDirty") && Field<bool>(window, "_nameDirty"), "Independent draft Apply lost remaining drafts");
            Call(window, "ApplyAll_Click", window, new RoutedEventArgs());
            Require(Item("mixed").X == 50 && project.Slides[0].Name == "Edited fixture", "Apply all did not commit bounds/name");
            project.Undo(); Require(Item("mixed").X == 10 && project.Slides[0].Name == "Fixture" && Item("mixed").Text.StartsWith("Edited whole"), "Undo did not restore both fields together");
            project.Undo(); Call(window, "RefreshProject", null, null, null, null);
            Require(!project.IsDirty && !project.CanUndo, "Two Apply actions did not undo completely");
        });
        Check("Invalid Apply all retains every draft and commits no partial edit", () =>
        {
            Select("mixed"); Control<TextBox>(window, "TextEditor").Text = "Keep this draft"; Control<TextBox>(window, "WidthBox").Text = "-1";
            Call(window, "ApplyAll_Click", window, new RoutedEventArgs());
            Require(!project.IsDirty && Control<TextBox>(window, "TextEditor").Text == "Keep this draft" && Control<TextBox>(window, "WidthBox").Text == "-1", "Invalid combined action lost drafts or committed a partial change");
            Call(window, "DiscardDrafts_Click", window, new RoutedEventArgs());
        });
        Check("Slide alignment and simple-object resize have reversible source-backed geometry", () =>
        {
            Select("mixed");
            Call(window, "AlignObject_Click", new Button { Tag = "right" }, new RoutedEventArgs());
            Require(Item("mixed").X == project.CanvasWidth - Item("mixed").Width, "Right alignment wrong");
            project.Undo(); Call(window, "RefreshProject", null, null, null, null);
            Call(window, "PlaceObject", Item("mixed"), 10d, 20d, 300d, 150d);
            Require(Item("mixed").Width == 300 && Item("mixed").Height == 150, "Resize not committed");
            project.Undo(); Call(window, "RefreshProject", null, null, null, null);
            Select("mixed"); var frame = Control<Canvas>(window, "Stage").Children.OfType<Border>().Single(b => b.Tag is StoryObject o && o.Id == "mixed");
            Require(((Grid)frame.Child).Children.OfType<Thumb>().Single().Visibility == Visibility.Visible, "Selected simple object lacks resize handle");
            Select("button"); frame = Control<Canvas>(window, "Stage").Children.OfType<Border>().Single(b => b.Tag is StoryObject o && o.Id == "button");
            Require(!((Grid)frame.Child).Children.OfType<Thumb>().Any(), "State geometry exposed unsafe resize handle");
        });
        Check("Button label changes immediately reach stage text and remain reversible", () =>
        {
            Select("button"); Control<TextBox>(window, "TextEditor").Text = "BEGIN COURSE";
            Control<Button>(window, "ApplyTextButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(Item("button").Text == "BEGIN COURSE" && Control<TextBox>(window, "TextEditor").Text == "BEGIN COURSE", "Label editor failed to refresh");
            var path = Path.Combine(Path.GetTempPath(), "StoryCanvas-authoring-" + Guid.NewGuid().ToString("N") + ".story"); project.SaveCopy(path);
            Require(StoryProject.Open(path).Slides[0].Objects.Single(o => o.Id == "button").Text == "BEGIN COURSE", "Desktop-edited label failed save/reopen"); File.Delete(path);
            project.Undo(); Call(window, "RefreshProject", null, null, null, null);
            Require(Item("button").Text == "Start", "Desktop button undo failed");
        });
        Check("Find/replace is enabled for loaded projects and plain labels omit unavailable font controls", () =>
        {
            Require(Control<Button>(window, "FindReplaceButton").IsEnabled, "Find/replace unavailable");
            Select("plain"); Require(!Control<Button>(window, "FormatTextButton").IsEnabled && Control<TextBox>(window, "TextEditor").IsEnabled, "Plain label capability mismatch: selected=" + Field<StoryObject>(window, "_object").Id + ", modelFormat=" + Field<StoryObject>(window, "_object").CanFormatText + ", modelEditable=" + Field<StoryObject>(window, "_object").IsEditableText + ", fontEnabled=" + Control<Button>(window, "FormatTextButton").IsEnabled + ", editorEnabled=" + Control<TextBox>(window, "TextEditor").IsEnabled);
        });
        Check("Editor save failure retains applied drafts, undo, destination bytes and retry controls", () =>
        {
            Select("mixed"); Control<TextBox>(window, "TextEditor").Text = "Recover this edited text";
            var sourceHash = Hash(fixture);
            var path = Path.Combine(Path.GetTempPath(), "StoryCanvas-save-retry-" + Guid.NewGuid().ToString("N") + ".story");
            File.WriteAllText(path, "Existing destination", System.Text.Encoding.UTF8); var previousHash = Hash(path);
            bool SaveTo()
            {
                var task = (Task<bool>)Call(window, "SaveProjectCopyAsync", path, true)!;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (!task.IsCompleted && clock.Elapsed.TotalSeconds < 25) Layout(window);
                Require(task.IsCompleted, "Save did not complete within 25 seconds");
                return task.GetAwaiter().GetResult();
            }
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Require(!SaveTo(), "Locked destination unexpectedly saved");
                Require(project.IsDirty && project.CanUndo && Item("mixed").Text == "Recover this edited text", "Failed save lost applied drafts or undo");
                Require(!Field<bool>(window, "_editorDirty") && Control<TextBox>(window, "TextEditor").Text == Item("mixed").Text, "Failed save lost visible editor text");
                Require(!Field<bool>(window, "_busy") && Control<Button>(window, "SaveButton").IsEnabled && Control<FrameworkElement>(window, "WorkspaceRoot").IsEnabled, "Failure left editor or retry disabled");
                Require(Field<string?>(window, "_lastCopyPath") == null && Control<FrameworkElement>(window, "ErrorBanner").Visibility == Visibility.Visible, "Failure recorded success or hid the error");
                Require(Hash(path) == previousHash && Hash(fixture) == sourceHash, "Failed save altered destination or source");
                Layout(window); Capture(window, Path.Combine(output, "save-failure-retained-edits.png"));
            }
            Require(SaveTo(), "Retry after releasing destination lock failed");
            Require(!project.IsDirty && project.CanUndo && Field<string?>(window, "_lastCopyPath") == path, "Successful retry did not commit save state");
            Require(Control<FrameworkElement>(window, "ErrorBanner").Visibility == Visibility.Collapsed, "Successful retry retained stale error");
            Require(StoryProject.Open(path).Slides[0].Objects.Single(o => o.Id == "mixed").Text == "Recover this edited text" && Hash(fixture) == sourceHash, "Retried copy did not retain text or source");
            File.Delete(path); project.Undo(); Call(window, "RefreshProject", null, null, null, null);
            Require(Item("mixed").Text.StartsWith("Bold plain italic"), "Save/retry cleared undo history");
        });
        Check("Real Quiz Module 5 exposes editable state-backed choices and button labels", () =>
        {
            var quiz = StoryProject.Open(CorpusPaths.Resolve(@"{cmm125-2017}\M5\Sample Quiz Module 5.story"));
            Call(window, "ApplyProject", quiz); Call(window, "SetWorkspaceMode", false);
            var slide = quiz.Slides.First(s => s.Objects.Any(o => o.Kind == "radio" && o.IsEditableText)); var choice = slide.Objects.First(o => o.Kind == "radio" && o.IsEditableText);
            Call(window, "SetSlide", slide, "", choice.Id, -1); Control<TabControl>(window, "InspectorTabs").SelectedIndex = 1; Layout(window);
            Require(Control<TextBox>(window, "TextEditor").IsEnabled && Field<int>(window, "_runIndex") == -1, "Actual quiz label editor unavailable");
            if (Call(window, "PrepareSlideImagesAsync") is Task pending)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (!pending.IsCompleted && clock.Elapsed.TotalSeconds < 25) Layout(window);
                Require(pending.IsCompletedSuccessfully, "Embedded image loading failed or timed out"); Layout(window);
            }
            Capture(window, Path.Combine(output, "quiz-label-editor.png"));
        });
        var report = new { timestamp_utc = DateTimeOffset.UtcNow, app_sha256 = Hash(typeof(MainWindow).Assembly.Location), core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = Cases.Count - _failures, failed = _failures, cases = Cases,
            approach = "Actual WPF controls, routed click handlers, project models, package save/reopen and arranged component captures. No OS automation or native Storyline claims." };
        CorpusPaths.WriteAllText(Path.Combine(root, "docs", "authoring-ui-v012-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(report)); Call(window, "_allowClose", true); window.Close(); app.Shutdown(); return _failures > 0 ? 1 : 0;
    }
    private static void Check(string name, Action action) { try { action(); Cases.Add(new { name, passed = true }); } catch (Exception e) { _failures++; Cases.Add(new { name, passed = false, detail = e.ToString() }); } }
    private static void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    private static T Control<T>(MainWindow window, string name) where T : class => (T)window.FindName(name);
    private static T Field<T>(MainWindow window, string name) => (T)typeof(MainWindow).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
    private static object? Call(MainWindow window, string name, params object?[] args)
    {
        if (name.StartsWith('_')) { typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, args[0]); return null; }
        return typeof(MainWindow).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, args);
    }
    private static void Layout(MainWindow window) { var content = (FrameworkElement)window.Content; content.Measure(new Size(window.Width, window.Height)); content.Arrange(new Rect(0, 0, window.Width, window.Height)); content.UpdateLayout(); var frame = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false)); Dispatcher.PushFrame(frame); }
    private static void Capture(MainWindow window, string path)
    {
        var content = (FrameworkElement)window.Content; var image = new RenderTargetBitmap((int)window.Width, (int)window.Height, 96, 96, PixelFormats.Pbgra32); image.Render(content);
        var pixels = new byte[image.PixelWidth * image.PixelHeight * 4]; image.CopyPixels(pixels, image.PixelWidth * 4, 0); Require(pixels.Any(b => b != 0), "Component capture is blank");
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(path); png.Save(file);
    }
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
}
