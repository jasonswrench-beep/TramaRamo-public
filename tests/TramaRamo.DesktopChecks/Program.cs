using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using TramaRamo.App;
using TramaRamo.Core;

internal static class DesktopChecks
{
    private static readonly List<CheckResult> Results = [];
    private static readonly List<string> Captures = [];
    private static readonly List<object> Layouts = [];
    private static string _root = "", _captureRoot = "";

    [STAThread]
    public static int Main(string[] args)
    {
        _root = Path.GetFullPath(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
        _captureRoot = Path.Combine(_root, "work", "storycanvas-v012");
        Directory.CreateDirectory(_captureRoot);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        try
        {
            LoadRealResources(app);
            CheckAssessment();
            CheckMultipleScenes();
            CheckSceneRoutes();
            CheckCallCenter();
        }
        catch (Exception error) { Results.Add(new("Harness initialization", false, Unwrap(error).ToString())); }
        var report = new
        {
            timestamp_utc = DateTimeOffset.UtcNow,
            runtime = Environment.Version.ToString(),
            app_sha256 = Hash(typeof(MainWindow).Assembly.Location), core_sha256 = Hash(typeof(StoryProject).Assembly.Location),
            approach = "In-process WPF component checks using the actual app XAML/resources and event handlers. No OS UI automation or vendor-app control. Windows remain unshown; captures are arranged client areas.",
            size = "1280 x 800 client area at 96 DPI",
            assembly_sha256 = Hash(typeof(MainWindow).Assembly.Location),
            core_assembly_sha256 = Hash(typeof(StoryProject).Assembly.Location),
            passed = Results.Count(x => x.Passed), failed = Results.Count(x => !x.Passed),
            checks = Results, layout_bounds = Layouts, internal_captures = Captures,
            limitations = new[] { "Native mouse double-click, modal Apply/Discard/Cancel dialogs, file pickers, native save/open, physical monitor DPI, and native Storyline acceptance are not automated by this harness.", "Stored thumbnails do not update after text edits; stage rendering remains approximate." }
        };
        var docs = Path.Combine(_root, "docs");
        CorpusPaths.WriteAllText(Path.Combine(docs, "desktop-v012-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        CorpusPaths.WriteAllText(Path.Combine(docs, "desktop-v012-check-results.md"), Markdown(report.passed, report.failed));
        Console.WriteLine(JsonSerializer.Serialize(new { report.passed, report.failed, captures = Captures, errors = Results.Where(x => !x.Passed) }));
        app.Shutdown();
        return report.failed == 0 ? 0 : 1;
    }

    private static void CheckAssessment()
    {
        var source = CorpusFixture(_root, "T&D Skill Assessment.story");
        var before = Hash(source);
        var project = StoryProject.Open(source);
        var window = NewWindow(project);
        try
        {
            Check("Assessment source loads as 22 slides and four authored layers", () => Require(project.Slides.Count == 22 && project.Slides.Sum(x => x.Layers.Count) == 4, "Unexpected project structure"));
            Check("Opening presents the course map with scene cards", () =>
            {
                Require(Control<Grid>(window, "StoryOverview").Visibility == Visibility.Visible, "Course map is not visible");
                Require(Control<Grid>(window, "SlideEditor").Visibility == Visibility.Collapsed, "Slide editor should initially be collapsed");
                Require(MapButtons(window).Count() == project.Slides.Count, "Not all slides have map cards");
                Capture(window, "assessment-story-view");
            });

            var target = project.Slides.First(x => x.Layers.Count > 0);
            Check("Selecting a map card retains Story View and updates selected slide", () =>
            {
                SelectMapCard(window, project, target);
                Require(CurrentSlide(window)?.Id == target.Id, "Map card selection did not update the active slide");
                Require(Control<Grid>(window, "StoryOverview").Visibility == Visibility.Visible, "Single selection unexpectedly entered Slide View");
                Require(Control<TextBlock>(window, "MapSlideTitle").Text.Contains(target.Name), "Slide properties did not follow selection");
            });
            Check("Open-slide tab enters the editor with left thumbnails and right layers", () =>
            {
                Click(window, "SlideViewTab"); Pump(); Layout(window);
                Require(Control<Grid>(window, "SlideEditor").Visibility == Visibility.Visible, "Slide editor did not open");
                Require(Control<Border>(window, "NavigationPane").Visibility == Visibility.Visible, "Slide thumbnail pane is hidden");
                Require(Control<Grid>(window, "SlideLayersPane").Visibility == Visibility.Visible, "Slide layers pane is hidden");
                Require(Control<ListBox>(window, "LayerList").Items.Count == target.Layers.Count + 1, "Layer list misses base or authored layers");
                var root = (FrameworkElement)window.Content;
                var nav = Bounds(Control<Border>(window, "NavigationPane"), root);
                var stage = Bounds(Control<Grid>(window, "SlideEditor"), root);
                var layers = Bounds(Control<Grid>(window, "SlideLayersPane"), root);
                var bottom = Bounds(Control<TabControl>(window, "BottomTabs"), root);
                Require(nav.Width >= 150 && nav.Right <= stage.Left + 5, "Thumbnail strip is not to the left of the stage");
                Require(layers.Left >= stage.Right - 5 && layers.Width >= 250, "Layers are not to the right of the stage");
                Require(bottom.Height >= 120 && bottom.Top > stage.Top, "Timeline tabs are not below the stage");
                Layouts.Add(new { view = "assessment-slide-view", navigation = Box(nav), editor = Box(stage), layers = Box(layers), bottom = Box(bottom) });
                LoadImages(window); Capture(window, "assessment-slide-view");
            });
            Check("Map double-click event enters Slide View after the normal Click event", () =>
            {
                Click(window, "StoryViewTab"); Pump();
                var button = MapButton(window, project, target);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = System.Windows.Controls.Control.MouseDoubleClickEvent });
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump();
                Require(CurrentSlide(window)?.Id == target.Id && Control<Grid>(window, "SlideEditor").Visibility == Visibility.Visible, "Double-click did not enter Slide View");
            });
            Check("Visible layer list selects the actual authored layer", () =>
            {
                var layers = Control<ListBox>(window, "LayerList");
                layers.SelectedItem = layers.Items.Cast<object>().Single(item => (string)item.GetType().GetProperty("Id")!.GetValue(item)! == target.Layers[0].Id); Pump();
                Require(Field<string>(window, "_layerId") == target.Layers[0].Id, "Layer selection did not update the active layer");
                var selected = CurrentSlide(window)!;
                Require(Control<ListBox>(window, "ObjectList").Items.Count == selected.Layers[0].Objects.Count, "Object inspection does not reflect selected layer");
                layers.SelectedItem = layers.Items.Cast<object>().Single(item => (string)item.GetType().GetProperty("Id")!.GetValue(item)! == ""); Pump();
            });
            Check("Timeline, States, and Notes are functional shared bottom tabs", () =>
            {
                var tabs = Control<TabControl>(window, "BottomTabs");
                Require(tabs.Items.Cast<TabItem>().Select(x => x.Header?.ToString()).SequenceEqual(new[] { "Timeline", "States", "Notes" }), "Unexpected bottom tabs");
                tabs.SelectedIndex = 1; Layout(window);
                Require(Control<TextBlock>(window, "StatesObjectHeading").Text.Length > 0, "States heading is blank");
                tabs.SelectedIndex = 2; Layout(window);
                Require(Control<TextBox>(window, "NotesBox").Text == CurrentSlide(window)!.Notes, "Notes do not match the selected slide");
                tabs.SelectedIndex = 0; Layout(window);
                Require(Control<Grid>(window, "TimelineGrid").Children.Count > 0, "Timeline has no rendered content");
            });
            Check("Return to course map preserves the selected slide", () =>
            {
                Click(window, "StoryViewTab"); Pump();
                Require(CurrentSlide(window)?.Id == target.Id, "Selected slide changed on return");
                Require(Control<Grid>(window, "StoryOverview").Visibility == Visibility.Visible, "Course map did not return");
                Require(Control<Border>(window, "NavigationPane").Visibility == Visibility.Collapsed, "Thumbnail strip should be hidden in map view");
                Click(window, "SlideViewTab"); Pump();
            });
            Check("Switching view tabs retains unapplied editor drafts", () =>
            {
                var original = Control<TextBox>(window, "SlideNameBox").Text;
                Control<TextBox>(window, "SlideNameBox").Text = original + " draft";
                Click(window, "StoryViewTab"); Pump(); Click(window, "SlideViewTab"); Pump();
                Require(Field<bool>(window, "_nameDirty") && Control<TextBox>(window, "SlideNameBox").Text == original + " draft", "Changing view lost an unapplied draft");
                Call(window, "DiscardDrafts_Click", window, new RoutedEventArgs());
            });

            var editable = project.Slides.SelectMany(x => x.Objects.Select(o => (Slide: x, Object: o)))
                .First(x => x.Object.IsEditableText && x.Object.CanEditBounds && x.Object.TextRuns.Any(r => r.Text.Length > 0));
            Call(window, "SetSlide", editable.Slide, "", editable.Object.Id, editable.Object.TextRuns.First(x => x.Text.Length > 0).Index);
            Check("Simultaneous text, geometry, and name drafts retain independent Apply actions", () =>
            {
                var originalRun = editable.Object.TextRuns.First(x => x.Text.Length > 0);
                Control<TextBox>(window, "TextEditor").Text = originalRun.Text + " [desktop check]";
                Control<TextBox>(window, "XBox").Text = (editable.Object.X + 3).ToString(System.Globalization.CultureInfo.InvariantCulture);
                Control<TextBox>(window, "SlideNameBox").Text = editable.Slide.Name + " check";
                Require(Field<bool>(window, "_editorDirty") && Field<bool>(window, "_boundsDirty") && Field<bool>(window, "_nameDirty"), "Not all drafts were detected");
                Call(window, "ApplyBounds_Click", window, new RoutedEventArgs());
                Require(!Field<bool>(window, "_boundsDirty") && Field<bool>(window, "_editorDirty") && Field<bool>(window, "_nameDirty"), "Applying geometry lost another draft");
                Call(window, "ApplyText_Click", window, new RoutedEventArgs());
                Require(!Field<bool>(window, "_editorDirty") && Field<bool>(window, "_nameDirty"), "Applying text lost the name draft");
                Call(window, "Rename_Click", window, new RoutedEventArgs());
                Require(!Field<bool>(window, "_nameDirty") && project.IsDirty, "Applying name did not commit edits");
            });
            Check("Invalid geometry is rejected and retained, then Discard clears the error", () =>
            {
                Control<TextBox>(window, "WidthBox").Text = "0";
                Call(window, "ApplyBounds_Click", window, new RoutedEventArgs());
                Require(Control<Border>(window, "ErrorBanner").Visibility == Visibility.Visible && Field<bool>(window, "_boundsDirty"), "Invalid draft was not retained with a readable error");
                Call(window, "DiscardDrafts_Click", window, new RoutedEventArgs());
                Require(!Field<bool>(window, "_boundsDirty") && Control<Border>(window, "ErrorBanner").Visibility == Visibility.Collapsed, "Discard did not clear draft and error");
                Require(project.IsDirty, "Discard lost already applied edits");
            });
            Check("Component checks leave the opened source bytes unchanged", () => Require(Hash(source) == before, "Source hash changed"));
        }
        finally { SetField(window, "_allowClose", true); window.Close(); Pump(); }
    }

    private static void CheckMultipleScenes()
    {
        var source = CorpusPaths.Resolve(@"{articulate-projects}\Understanding the 7th Edition of APA Style.story");
        var before = Hash(source);
        var project = StoryProject.Open(source);
        var window = NewWindow(project);
        try
        {
            Check("APA course map represents seven scenes and 195 slides", () =>
            {
                Require(project.Scenes.Count(x => !x.IsQuestionBank) == 7 && project.Slides.Count == 195, $"Unexpected APA structure: {project.Scenes.Count} scenes, {project.Slides.Count} slides");
                Require(Control<ComboBox>(window, "SceneCombo").Items.Count == 7 && MapButtons(window).Count() == 7, "Not all scene/slide cards appear in the map");
                Call(window, "MapFit_Click", window, new RoutedEventArgs()); Layout(window);
                Capture(window, "apa-story-view");
            });
            Check("Course-map zoom and Fit width retain a scrollable multi-scene map", () =>
            {
                var original = Field<double>(window, "_mapZoom");
                Call(window, "MapZoomIn_Click", window, new RoutedEventArgs()); Layout(window);
                Require(Field<double>(window, "_mapZoom") > original, "Map zoom did not increase");
                Call(window, "MapFit_Click", window, new RoutedEventArgs()); Layout(window);
                var scale = Field<double>(window, "_mapZoom");
                var canvas = Control<Canvas>(window, "StoryMapPanel");
                var scroll = Control<ScrollViewer>(window, "StoryMapScroll");
                Require(scale >= .2 && scale <= 1 && canvas.Width * scale < scroll.ViewportWidth, "Fit width did not fit scene columns");
                Require(scroll.ScrollableHeight > 0, "Fit width unexpectedly removed vertical course scrolling");
            });
            Check("Scene selector changes the slide thumbnail strip and selected slide", () =>
            {
                Click(window, "SlideViewTab"); Pump();
                var combo = Control<ComboBox>(window, "SceneCombo");
                combo.SelectedItem = project.Scenes[1]; Pump();
                var visible = Control<TreeView>(window, "SlideTree").Items.Cast<TreeViewItem>().Where(x => x.Visibility == Visibility.Visible).ToArray();
                Require(visible.Length == 1 && Equals(visible[0].Tag, project.Scenes[1].Id), "Scene selector did not filter the thumbnail strip");
                Require(visible[0].Items.Count == project.Scenes[1].Slides.Count, "Scene strip has the wrong slide count");
                ((TreeViewItem)visible[0].Items[0]).IsSelected = true; Pump();
                Require(CurrentSlide(window)?.Id == project.Scenes[1].Slides[0].Id, "Selecting a thumbnail did not open the correct slide");
            });
            Check("Search filters the course map and supports filtered slide navigation", () =>
            {
                Click(window, "StoryViewTab"); Pump();
                var query = "Page Number Page 1 of 1";
                Control<TextBox>(window, "SearchBox").Text = query;
                PumpUntil(() => Control<TextBlock>(window, "SearchSummary").Text.Contains("match"), 4000);
                var match = project.Slides.Single(x => x.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || x.Objects.Any(o => o.Text.Contains(query, StringComparison.OrdinalIgnoreCase)));
                SelectMapCard(window, project, match); Pump();
                Require(CurrentSlide(window)?.Id == match.Id, "Filtered card selection did not navigate");
                Click(window, "SlideViewTab"); Pump(); LoadImages(window); Layout(window);
                Require(CurrentSlide(window)?.Index == 66, "Filtered result was not expected screen-capture slide 66");
                Require(Control<Canvas>(window, "Stage").Children.Count > 0, "Selected slide stage is blank");
                Capture(window, "apa-filtered-slide-view");
                Control<TextBox>(window, "SearchBox").Text = "";
                Call(window, "RebuildSlideTree", CurrentSlide(window)!.PartName); Pump();
            });
            Check("APA source bytes remain unchanged", () => Require(Hash(source) == before, "Source hash changed"));
        }
        finally { SetField(window, "_allowClose", true); window.Close(); Pump(); }
    }

    private static MainWindow NewWindow(StoryProject project)
    {
        var window = new MainWindow { Width = 1280, Height = 800 };
        Call(window, "ApplyProject", project); Pump(); Layout(window);
        return window;
    }

    private static void CheckSceneRoutes()
    {
        var fixture = Path.Combine(_captureRoot, "scene-routes-" + Guid.NewGuid().ToString("N") + ".story");
        try
        {
            using (var archive = ZipFile.Open(fixture, ZipArchiveMode.Create))
            {
                void Add(string name, string xml)
                { using var writer = new StreamWriter(archive.CreateEntry(name).Open()); writer.Write(xml); }
                XElement Trigger(string id, string action, string slide, string scene) => new("trig", new XAttribute("g", id), new XAttribute("type", "user"),
                    new XElement("data", new XAttribute("action", action), new XAttribute("actSubType", "spec"), new XAttribute("event", "OnClick"), new XAttribute("enabled", "true"),
                        new XElement("slide", slide.Length > 0 ? new XAttribute("jumpG", slide) : null), new XElement("scene", scene.Length > 0 ? new XAttribute("jumpG", scene) : null)),
                    new XElement("condLst", id == "scene-via-slide-action" ? new XElement("cond", new XAttribute("value", "true")) : null));
                Add("story/story.xml", "<story pG='source-scene'><sceneLst><scene g='source-scene' name='Source scene'><sldIdLst><sldId>sourceRel</sldId></sldIdLst></scene><scene g='target-scene' name='Destination scene' primaryId='different-primary-slide'><sldIdLst><sldId>firstRel</sldId><sldId>primaryRel</sldId></sldIdLst></scene></sceneLst></story>");
                Add("story/_rels/story.xml.rels", "<Relationships><Relationship Id='sourceRel' Target='/story/slides/source.xml'/><Relationship Id='firstRel' Target='/story/slides/first.xml'/><Relationship Id='primaryRel' Target='/story/slides/primary.xml'/></Relationships>");
                var source = new XElement("sld", new XAttribute("g", "source-slide"), new XAttribute("name", "Choose a destination"),
                    new XElement("trigLst", Trigger("scene-via-slide-action", "jumpToSlide", "", "target-scene"),
                        Trigger("direct-scene-action", "jumpToScene", "", "target-scene"),
                        Trigger("unknown-scene", "jumpToSlide", "", "missing-scene"),
                        Trigger("explicit-slide", "jumpToSlide", "first-stored-slide", "")));
                Add("story/slides/source.xml", source.ToString(SaveOptions.DisableFormatting));
                Add("story/slides/first.xml", "<sld g='first-stored-slide' name='First stored slide'/>");
                Add("story/slides/primary.xml", "<sld g='different-primary-slide' name='Different primary reference'/>");
            }
            var before = Hash(fixture);
            var project = StoryProject.Open(fixture);
            var window = NewWindow(project);
            try
            {
                Check("Scene jump variants retain scene identity without guessing an entry slide", () =>
                {
                    var sceneLinks = project.NavigationLinks.Where(x => x.TriggerId is "scene-via-slide-action" or "direct-scene-action").ToArray();
                    Require(sceneLinks.Length == 2 && sceneLinks.All(x => x.Kind == "Scene" && x.TargetReference == "target-scene" && x.TargetSlideId is null && !x.IsTargetInferred), "Scene targets were converted into fixed slide destinations");
                    Require(sceneLinks.Single(x => x.TriggerId == "scene-via-slide-action").HasConditions, "Conditional scene target lost its condition marker");
                });
                // The former all-slide Bezier layout was replaced by the
                // focused orthogonal flow map. TramaRamo.FlowChecks validates
                // the current route geometry and scene-target behavior.
                Check("Unknown scene targets remain unresolved without an invented map edge", () =>
                {
                    var link = project.NavigationLinks.Single(x => x.TriggerId == "unknown-scene");
                    Require(link.Kind == "Scene" && link.TargetReference == "missing-scene" && link.TargetSlideId is null, "Unknown scene identity was lost");
                    Require(!Control<Canvas>(window, "StoryMapPanel").Children.OfType<System.Windows.Shapes.Path>().Any(x => x.Tag is StoryNavigationLink l && l.TriggerId == "unknown-scene"), "Unknown scene was drawn as a guessed edge");
                    var exact = project.NavigationLinks.Single(x => x.TriggerId == "explicit-slide");
                    Require(exact.Kind == "Slide" && exact.TargetSlideId == "first-stored-slide", "Explicit slide route changed while adding scene support");
                    Require(!project.IsDirty && before == Hash(fixture), "Route inspection changed project bytes or edit state");
                });
            }
            finally { SetField(window, "_allowClose", true); window.Close(); Pump(); }
        }
        finally { if (File.Exists(fixture)) File.Delete(fixture); }
    }

    private static void CheckCallCenter()
    {
        var source = CorpusFixture(_root, "call-center-source.story");
        if (!File.Exists(source)) return;
        var before = Hash(source);
        int sourceScenes, sourceSlides;
        using (var archive = ZipFile.OpenRead(source))
        {
            using var document = archive.GetEntry("story/story.xml")!.Open();
            sourceScenes = XDocument.Load(document).Root!.Elements().Single(x => x.Name.LocalName == "sceneLst").Elements().Count(x => x.Name.LocalName == "scene");
            sourceSlides = archive.Entries.Count(x => x.FullName.StartsWith("story/slides/", StringComparison.Ordinal) && x.FullName.EndsWith(".xml", StringComparison.Ordinal) && !x.FullName.Contains("/_rels/", StringComparison.Ordinal));
        }
        var project = StoryProject.Open(source);
        var window = NewWindow(project);
        try
        {
            Check("Call Center course map exposes all 19 scenes and 46 slide cards", () =>
            {
                Require(sourceScenes == 19 && sourceSlides == 46, "Unexpected raw Call Center sample structure");
                Require(project.Scenes.Count(x => !x.IsQuestionBank) == sourceScenes && project.Slides.Count == sourceSlides, "Core scene/slide count differs from raw package");
                Require(Control<ComboBox>(window, "SceneCombo").Items.Count == sourceScenes && MapButtons(window).Count() == sourceScenes, "Course map omits scene or slide cards");
                Call(window, "MapFit_Click", window, new RoutedEventArgs()); Layout(window);
                Capture(window, "call-center-story-view");
            });
            var menu = project.Slides.Single(x => x.Id == "dff9ac25-a9ec-496e-a10b-813453eb5de5");
            Check("Call Center Main Menu opens from its map card with three authored layers", () =>
            {
                SelectMapCard(window, project, menu); Click(window, "SlideViewTab"); Pump(); LoadImages(window); Layout(window);
                Require(CurrentSlide(window)?.Id == menu.Id && Control<Grid>(window, "SlideEditor").Visibility == Visibility.Visible, "Main Menu did not open in Slide View");
                Require(Control<ListBox>(window, "LayerList").Items.Count == 4, "Main Menu should expose base plus three scenario layers");
                Capture(window, "call-center-main-menu");
            });
            Check("Call Center Scenario 2 layer selects and renders its own authored objects", () =>
            {
                const string layerId = "e2f7db14-5c78-4db4-896a-b9ac7fd3314f";
                var layers = Control<ListBox>(window, "LayerList");
                layers.SelectedItem = layers.Items.Cast<object>().Single(x => x.GetType().GetProperty("Id")!.GetValue(x)?.ToString() == layerId);
                Pump(); LoadImages(window); Layout(window);
                Require(Field<string>(window, "_layerId") == layerId, "Scenario 2 layer selection did not take effect");
                Require(Control<ListBox>(window, "ObjectList").Items.Count == menu.Layers.Single(x => x.Id == layerId).Objects.Count && Control<ListBox>(window, "ObjectList").Items.Count > 0, "Layer object inspector does not reflect Scenario 2");
                Require(Control<Canvas>(window, "Stage").Children.Count > 0, "Scenario 2 rendered no stage content");
                Capture(window, "call-center-scenario-2");
                Require(!project.IsDirty && before == Hash(source), "Call Center inspection changed source bytes or edit state");
            });
            Check("Call Center Scenario 2 hides the base objects and displays its heading once", () =>
            {
                var stage = Control<Canvas>(window, "Stage");
                var selected = menu.Layers.Single(x => x.Id == "e2f7db14-5c78-4db4-896a-b9ac7fd3314f");
                Require(selected.HideBaseObjects, "Source hideAllInheritable flag was not exposed");
                var baseIds = menu.Objects.Concat(menu.InheritedObjects).Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
                Require(!stage.Children.OfType<Border>().Any(x => x.Tag is StoryObject o && baseIds.Contains(o.Id)), "Base-slide objects remain visible beneath the layer");
                var titles = Descendants(stage).OfType<TextBlock>().Select(BlockText).Count(x => x == "The Frustrated Store Referral");
                Require(titles == 1, $"Expected one Scenario 2 heading, found {titles}");
            });
            Check("Call Center PLAY button renders its selected blue pill state inside the owning frame", () =>
            {
                var stage = Control<Canvas>(window, "Stage");
                var button = stage.Children.OfType<Border>().Single(x => x.Tag is StoryObject o && o.Id == "cb42af6a-9ffd-422d-8700-073f57c6a68e");
                var state = Descendants(button).OfType<Border>().Single(x => x.Tag is StoryObject o && o.Id == "b5654d8c-b9a2-4f91-80c6-2c6aa4a29de0");
                Require(Descendants(state).OfType<TextBlock>().Select(BlockText).Count(x => x == "PLAY") == 1, "Selected state did not render the authored PLAY text");
                Require(!Descendants(state).OfType<TextBlock>().Select(BlockText).Any(x => x.Contains("COMING SOON", StringComparison.Ordinal)), "Stale formatted-text cache replaced the authored state text");
                Require(Descendants(state).OfType<System.Windows.Shapes.Rectangle>().Any(x => x.Fill is SolidColorBrush brush && brush.Color == Color.FromRgb(0x18, 0x88, 0xE7) && x.RadiusX > 0 && x.RadiusY > 0), "Blue pill geometry was not rendered");
                Require(Descendants(state).OfType<TextBlock>().SelectMany(x => x.Inlines.OfType<Run>()).Any(x => x.Text == "PLAY" && x.Foreground is SolidColorBrush brush && brush.Color == Colors.White), "PLAY text is not rendered in the authored white color");
                var relative = Bounds(state, button);
                Require(relative.Left >= -.1 && relative.Top >= -.1 && relative.Right <= button.ActualWidth + .1 && relative.Bottom <= button.ActualHeight + .1, "State visual was not positioned inside its owning button frame");
                Require(before == Hash(source) && !project.IsDirty, "Rendering the selected state changed source data");
            });
        }
        finally { SetField(window, "_allowClose", true); window.Close(); Pump(); }
    }
    private static void LoadRealResources(Application app)
    {
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var xml = XDocument.Load(Path.Combine(_root, "src", "TramaRamo.App", "App.xaml"));
        var resources = xml.Root!.Element(ns + "Application.Resources")!;
        var dictionary = new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", x), resources.Elements());
        app.Resources = (ResourceDictionary)XamlReader.Parse(dictionary.ToString());
    }
    private static IEnumerable<Button> MapButtons(MainWindow window) => Descendants(Control<Canvas>(window, "StoryMapPanel")).OfType<Button>();
    private static Button MapButton(MainWindow window, StoryProject project, StorySlide slide)
    {
        var scene = project.Scenes.Single(x => x.Slides.Any(s => s.Id == slide.Id));
        Call(window, "FocusFlowScene", scene.Id); Layout(window);
        var sceneIndex = project.Scenes.Where(x => !x.IsQuestionBank).ToList().IndexOf(scene) + 1;
        var slideIndex = scene.Slides.ToList().FindIndex(x => x.Id == slide.Id) + 1;
        var number = scene.IsQuestionBank ? $"Q{slideIndex}" : $"{sceneIndex}.{slideIndex}";
        var display = string.IsNullOrWhiteSpace(slide.Name) ? "Untitled slide" : slide.Name;
        return MapButtons(window).Single(x => AutomationProperties.GetName(x) == $"{number} {display}");
    }
    private static void SelectMapCard(MainWindow window, StoryProject project, StorySlide slide) { MapButton(window, project, slide).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var descendant in Descendants(child)) yield return descendant; }
    }
    private static void Layout(MainWindow window)
    {
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(1280, 800)); root.Arrange(new Rect(0, 0, 1280, 800)); root.UpdateLayout();
        Pump(); root.UpdateLayout();
    }
    private static void LoadImages(MainWindow window)
    {
        if (Call(window, "PrepareSlideImagesAsync") is Task pending) PumpUntil(() => pending.IsCompleted, 25000);
        Layout(window);
    }
    private static void Capture(MainWindow window, string name)
    {
        Layout(window);
        var bitmap = new RenderTargetBitmap(1280, 800, 96, 96, PixelFormats.Pbgra32);
        var background = new DrawingVisual();
        using (var drawing = background.RenderOpen()) drawing.DrawRectangle(window.Background, null, new Rect(0, 0, 1280, 800));
        bitmap.Render(background);
        bitmap.Render((Visual)window.Content);
        var path = Path.Combine(_captureRoot, name + ".png");
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var output = File.Create(path)) encoder.Save(output);
        Captures.Add(path);
    }
    private static void Click(MainWindow w, string name) { Control<Button>(w, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); }
    private static T Control<T>(MainWindow w, string name) where T : class => w.FindName(name) as T ?? throw new Exception("Missing " + name);
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void SetField(object target, string name, object value) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
    private static StorySlide? CurrentSlide(MainWindow w) => Field<StorySlide?>(w, "_slide");
    private static object? Call(object target, string method, params object?[] args)
    {
        var member = target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Single(x => x.Name == method);
        try { return member.Invoke(target, args); } catch (TargetInvocationException error) { throw error.InnerException ?? error; }
    }
    private static Rect Bounds(FrameworkElement e, FrameworkElement root) => e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize));
    private static string BlockText(TextBlock block) => new TextRange(block.ContentStart, block.ContentEnd).Text.Trim();
    private static object Box(Rect r) => new { x = r.X, y = r.Y, width = r.Width, height = r.Height };
    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
    private static void PumpUntil(Func<bool> done, int milliseconds)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.ElapsedMilliseconds < milliseconds) { Pump(); Thread.Sleep(5); }
        Require(done(), "Timed out waiting for the WPF operation"); Pump();
    }
    private static void Check(string name, Action action)
    {
        try { action(); Results.Add(new(name, true, "Passed")); }
        catch (Exception error) { Results.Add(new(name, false, Unwrap(error).ToString())); }
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static Exception Unwrap(Exception e) => e is TargetInvocationException t && t.InnerException is not null ? Unwrap(t.InnerException) : e;
    private static string Hash(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }
    private sealed record CheckResult(string Name, bool Passed, string Detail);
    private static string Markdown(int passed, int failed) => "# StoryCanvas 0.3 desktop component checks\n\n" +
        $"Ran on {DateTime.UtcNow:yyyy-MM-dd}. {passed} checks passed; {failed} failed. The harness arranges the actual desktop app's client area at 1280 × 800 using its real XAML resources. It invokes its real selection and editor handlers in-process. It does not automate Windows or the vendor app. Original source hashes are checked.\n\n" +
        "| Check | Result |\n| --- | --- |\n" + string.Join("\n", Results.Select(x => $"| {x.Name} | {(x.Passed ? "Passed" : "FAILED: " + x.Detail.Split('\n')[0].Replace("|", "/"))} |")) +
        "\n\nInternal captures in `work/storycanvas-v03` show the actual course map and slide editor, including an assessment layer slide, the seven-scene APA map, the filtered APA screen-capture slide, and a synthetic two-scene route example. When the local Call Center copy is present, checks also cover its 19 scenes, 46 slides, Main Menu, and Scenario 2 layer. The fixture deliberately gives the target scene different first-stored and primary-reference slides. Scene links must end at its header, and unknown scene identities must remain unresolved. Captures are development evidence and are not bundled as deliverables.\n\n" +
        "The component checks do not cover native mouse double-click, modal Apply/Discard/Cancel dialogs, file pickers, physical monitor DPI, native save/open, or acceptance by Storyline. Stored thumbnails remain original references; stage rendering is approximate. Machine-readable details and exact control bounds are in `desktop-v012-check-results.json`.\n";
    private static string CorpusFixture(string root, string filename)
    {
        using var report = JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(root, "docs/corpus-v05-check-results.json"), System.Text.Encoding.UTF8));
        return report.RootElement.GetProperty("cases").EnumerateArray().Select(c => CorpusPaths.Resolve(c.GetProperty("File").GetString()!)).Single(p => System.IO.Path.GetFileName(p).Equals(filename, StringComparison.OrdinalIgnoreCase));
    }
}
