using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Xml.Linq;
using TramaRamo.App;
using TramaRamo.Core;

internal static class FlowChecks
{
    private static string _root = "", _output = "";
    private static readonly List<Case> Cases = [];
    private static readonly List<object> Measurements = [];
    private static readonly List<string> Captures = [];
    private static readonly string Quiz = CorpusPaths.Resolve(@"{cmm125-2017}\M5\Sample Quiz Module 5.story");

    [STAThread]
    public static int Main(string[] args)
    {
        _root = System.IO.Path.GetFullPath(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
        _output = System.IO.Path.Combine(_root, "work", "storycanvas-v012-flow"); Directory.CreateDirectory(_output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        try { Resources(app); CallCenter(); SingleSceneQuiz(); }
        catch (Exception error) { Cases.Add(new("Harness initialization", false, error.ToString())); }
        var report = new
        {
            timestamp_utc = DateTimeOffset.UtcNow, app_sha256 = Hash(typeof(MainWindow).Assembly.Location), core_sha256 = Hash(typeof(StoryProject).Assembly.Location),
            passed = Cases.Count(x => x.Passed), failed = Cases.Count(x => !x.Passed), checks = Cases, measurements = Measurements, internal_captures = Captures,
            approach = "In-process actual WPF components at 1280 x 800 client area, normal dispatcher context, real event handlers and navigation models. No native OS or vendor-app automation.",
            limitations = "Structural readability and routing checks do not certify pixel equivalence, native Storyline layout coordinates, executed route conditions, playback or native package acceptance. Scene destinations retain unresolved entry-slide semantics."
        };
        var docs = System.IO.Path.Combine(_root, "docs");
        CorpusPaths.WriteAllText(System.IO.Path.Combine(docs, "flow-v012-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        CorpusPaths.WriteAllText(System.IO.Path.Combine(docs, "flow-v012-check-results.md"), $"# Course flow 0.6.1 component checks\n\nRan {DateTime.UtcNow:yyyy-MM-dd}. **{report.passed} checks passed; {report.failed} failed.** The actual WPF app was arranged at a 1280 × 800 client area using real resources, navigation models, event handlers and a dispatcher synchronization context. No Windows UI or vendor-app automation was used.\n\n| Check | Result |\n| --- | --- |\n" + string.Join("\n", Cases.Select(x => $"| {x.Name} | {(x.Passed ? "Passed" : "FAILED: " + x.Detail.Split('\n')[0].Replace("|", "/"))} |")) + "\n\nFull client-area internal captures are in `work/storycanvas-v012-flow`. The JSON report records exact app/Core hashes, control bounds and diagram measurements. Source hashes must remain unchanged. These checks establish structural readability and route identity, not native pixel equivalence, executed conditions, interaction playback, or compatibility of edited packages with native Storyline.\n");
        Console.WriteLine(JsonSerializer.Serialize(new { report.passed, report.failed, errors = Cases.Where(x => !x.Passed), captures = Captures }));
        app.Shutdown(); return report.failed == 0 ? 0 : 1;
    }

    private static void CallCenter()
    {
        var source = CorpusFixture(_root, "call-center-source.story");
        var before = Hash(source); var project = StoryProject.Open(source); var window = NewWindow(project);
        try
        {
            Check("Call Center opens in course overview with 19 readable, nonoverlapping scene cards", () =>
            {
                Require(project.Scenes.Count(x => !x.IsQuestionBank) == 19 && project.Slides.Count == 46, "Unexpected Call Center sample structure");
                Require(Field<string?>(window, "_focusedSceneId") is null, "Multi-scene project did not open at course overview");
                var cards = SceneButtons(window).ToArray(); Require(cards.Length == 19, "Scene overview does not represent every scene");
                var canvas = Control<Canvas>(window, "StoryMapPanel"); var scale = Control<ScaleTransform>(window, "MapScale").ScaleX;
                var boxes = cards.Select(x => Bounds(x, canvas)).ToArray();
                for (var i = 0; i < boxes.Length; i++)
                {
                    Require(boxes[i].Width * scale >= 140 && boxes[i].Height * scale >= 55, "Scene card is too small to inspect");
                    for (var j = i + 1; j < boxes.Length; j++) Require(!boxes[i].IntersectsWith(boxes[j]), "Scene cards overlap");
                    var tag = cards[i].Tag; var scene = project.Scenes.Single(x => x.Id == Property<string>(tag, "SceneId"));
                    var title = Descendants(cards[i]).OfType<TextBlock>().FirstOrDefault(x => x.Text.Contains(scene.Name, StringComparison.Ordinal));
                    Require(title != null && title.FontSize * scale >= 10.5, "Scene title becomes too small at the initial zoom");
                }
                var scroll = Control<ScrollViewer>(window, "StoryMapScroll");
                Require(canvas.Width * scale <= scroll.ViewportWidth * 1.6, "Overview still spreads scenes across an excessively wide strip");
                Measurements.Add(new { view = "call-center-overview", scenes = cards.Length, map_width = canvas.Width, map_height = canvas.Height, scale, viewport_width = scroll.ViewportWidth, cards = boxes.Select(Box).ToArray() });
                Capture(window, "call-center-course-overview");
            });
            Check("Course connections use only orthogonal segments and point into their real destination scenes", () =>
            {
                var connections = ConnectionPaths(window).ToArray(); Require(connections.Length > 0, "Overview has no route connections");
                ValidateOrthogonal(connections);
                foreach (var path in connections)
                {
                    var links = ConnectionLinks(path).ToArray(); Require(links.Length > 0, "Connection lost its stored route identities");
                    var target = DestinationScene(project, links[0]); Require(target != null, "Connection has an unresolved destination");
                    var targetCard = SceneButtons(window).Single(x => Property<string>(x.Tag, "SceneId") == target!.Id);
                    var targetBox = Bounds(targetCard, Control<Canvas>(window, "StoryMapPanel"));
                    var points = Points(path).ToArray(); var end = points[^1]; var start = points[0];
                    Require(DistanceToRect(end, targetBox) <= 14, "Connection does not end beside its destination scene card");
                    Require((end - Center(targetBox)).Length < (start - Center(targetBox)).Length, "Connection direction is reversed");
                    Require(Control<Canvas>(window, "StoryMapPanel").Children.OfType<Polygon>().Any(x => Equals(x.Tag, path.Tag) && x.Points.Any(p => (p - end).Length <= 3)), "Connection has no corresponding arrow tip at its destination endpoint");
                }
            });
            Check("Default course view shows outgoing routes; incoming and All connections are opt-in", () =>
            {
                var selected = project.Scenes.Single(x => x.Id == project.StartingSceneId);
                SceneButton(window, selected.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); Layout(window);
                Require(Control<CheckBox>(window, "ShowAllRoutesCheck").IsChecked != true, "All connections should be opt-in by default");
                Require(Control<CheckBox>(window, "ShowIncomingRoutesCheck").IsChecked != true, "Incoming routes should be opt-in by default");
                var focused = ConnectionPaths(window).ToArray();
                Require(focused.All(x => ConnectionLinks(x).All(l => SourceScene(project, l)?.Id == selected.Id)), "Default map includes incoming or unrelated scene edges");
                Control<CheckBox>(window, "ShowIncomingRoutesCheck").IsChecked = true; Pump(); Layout(window);
                var incoming = ConnectionPaths(window).ToArray();
                Require(incoming.Length > focused.Length && incoming.All(x => ConnectionLinks(x).All(l => SourceScene(project, l)?.Id == selected.Id || DestinationScene(project, l)?.Id == selected.Id)), "Incoming toggle did not reveal only the selected scene's incident routes");
                ValidateOrthogonal(incoming);
                ValidateCourseTargets(window, project, incoming);
                Control<CheckBox>(window, "ShowIncomingRoutesCheck").IsChecked = false; Pump(); Layout(window);
                Require(ConnectionPaths(window).Count() == focused.Length, "Disabling incoming did not restore the clean default");
                Control<CheckBox>(window, "ShowAllRoutesCheck").IsChecked = true; Pump(); Layout(window);
                var all = ConnectionPaths(window).ToArray(); Require(all.Length > focused.Length, "All connections did not reveal additional graph edges"); ValidateOrthogonal(all); ValidateCourseTargets(window, project, all);
                Measurements.Add(new { view = "connection-filter", outgoing_edges = focused.Length, incoming_enabled_edges = incoming.Length, all_edges = all.Length });
                Capture(window, "call-center-all-connections");
                Control<CheckBox>(window, "ShowAllRoutesCheck").IsChecked = false; Pump();
            });
            Check("Scene drilldown and Back preserve scene identity and selected slide", () =>
            {
                var scene = project.Scenes.Single(x => x.Name == "0 - Menu");
                var oldSlide = CurrentSlide(window)?.Id;
                SceneButton(window, scene.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); Click(window, "FocusSelectedSceneButton"); Pump(); Layout(window);
                Require(Field<string?>(window, "_focusedSceneId") == scene.Id, "Scene slides did not focus the selected scene");
                Require(Control<Button>(window, "BackToCourseButton").Visibility == Visibility.Visible, "Focused scene has no Back control");
                Require(SlideButtons(window).Count() == scene.Slides.Count, "Focused scene does not show only its own slide cards");
                Capture(window, "call-center-menu-scene-focus");
                Click(window, "BackToCourseButton"); Pump();
                Require(Field<string?>(window, "_focusedSceneId") is null && SceneButtons(window).Count() == 19, "Back did not restore the scene overview");
                Require(CurrentSlide(window)?.Id == oldSlide, "Scene drilldown guessed a different entry slide");
            });
            Check("Focused slides default to outgoing routes and retain honest external-scene portals", () =>
            {
                var scene = project.Scenes.Single(x => x.Name == "0 - Menu");
                Call(window, "FocusFlowScene", scene.Id); Pump(); Layout(window);
                var menu = scene.Slides.Single(x => x.Name == "Main Menu");
                SlideButtons(window).Single(x => SlideTag(x)?.Id == menu.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); Layout(window);
                var paths = ConnectionPaths(window).ToArray(); Require(paths.Length > 0, "Selected slide did not reveal incident routes");
                ValidateOrthogonal(paths);
                Require(paths.All(x => ConnectionLinks(x).All(l => l.SourceSlideId == menu.Id)), "Focused map includes incoming or unrelated slide routes by default");
                var portal = Descendants(Control<Canvas>(window, "StoryMapPanel")).OfType<Button>().FirstOrDefault(x => x.Tag?.GetType().Name == "FlowPortalTag" && Property<string>(x.Tag, "Kind") == "Scene destination");
                Require(portal != null && portal.Tag.GetType().GetProperty("SlideId")!.GetValue(portal.Tag) == null, "Scene portal invents a fixed entry slide");
                var key = Property<string>(portal!.Tag, "Key"); var target = Bounds(portal, Control<Canvas>(window, "StoryMapPanel"));
                var path = paths.Single(x => Property<string>(x.Tag, "TargetNodeId") == key);
                Require(DistanceToRect(Points(path).Last(), target) <= 14, "Scene portal route does not reach its displayed destination");
                Capture(window, "call-center-menu-selected-slide");
            });
            Check("Focused incoming toggle exposes real return routes without cluttering the default view", () =>
            {
                var menu = project.Scenes.Single(x => x.Name == "0 - Menu").Slides.Single(x => x.Name == "Main Menu");
                var outgoing = ConnectionPaths(window).Count();
                Require(VisualText(Control<StackPanel>(window, "FlowRoutePanel")).Contains("Incoming routes", StringComparison.OrdinalIgnoreCase), "Incoming routes are unavailable in the sidebar while their diagram edges are hidden");
                Require(!Descendants(Control<Canvas>(window, "StoryMapPanel")).OfType<Button>().Any(x => x.Tag?.GetType().Name == "FlowPortalTag" && Property<string>(x.Tag, "Kind") == "Incoming slide"), "Default focus draws incoming portals");
                Control<CheckBox>(window, "ShowIncomingRoutesCheck").IsChecked = true; Pump(); Layout(window);
                var paths = ConnectionPaths(window).ToArray(); Require(paths.Length > outgoing, "Focused incoming toggle did not reveal incoming routes");
                var returning = paths.First(x => ConnectionLinks(x).Any(l => l.TargetSlideId == menu.Id && SourceScene(project, l)?.Name.StartsWith("7 - End 1", StringComparison.Ordinal) == true));
                Require(Property<string>(returning.Tag, "Classification") == "Return / loop", "Stored ending-to-menu return lost its return classification");
                ValidateOrthogonal(paths);
                Capture(window, "call-center-menu-incoming-enabled");
                Control<CheckBox>(window, "ShowIncomingRoutesCheck").IsChecked = false; Pump(); Layout(window);
                Require(ConnectionPaths(window).Count() == outgoing, "Disabling focused incoming did not restore outgoing-only routes");
            });
            Check("Forward incoming routes remain forward when their portal is drawn below the target", () =>
            {
                var scene = project.Scenes.Single(x => x.Name == "2 - Greeting"); var greeting = scene.Slides.Single();
                Call(window, "FocusFlowScene", scene.Id); Pump();
                SlideButtons(window).Single(x => SlideTag(x)?.Id == greeting.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump();
                Control<CheckBox>(window, "ShowIncomingRoutesCheck").IsChecked = true; Pump(); Layout(window);
                var forward = ConnectionPaths(window).Single(x => ConnectionLinks(x).Any(l => l.TargetSlideId == greeting.Id && SourceScene(project, l)?.Name == "1 - Intro"));
                Require(Property<string>(forward.Tag, "Classification") != "Return / loop", "Forward Intro-to-Greeting route was called a return based on its drawn portal position");
                var points = Points(forward).ToArray();
                Require(points[0].Y > points[^1].Y, "Regression case does not exercise an incoming portal drawn below its target");
                Require(Property<string>(forward.Tag, "SourceNodeId").StartsWith("from:", StringComparison.Ordinal), "Incoming route did not retain its external source identity");
                ValidateOrthogonal([forward]);
                Capture(window, "call-center-forward-incoming-portal");
                Control<CheckBox>(window, "ShowIncomingRoutesCheck").IsChecked = false; Pump();
            });
            Check("Explicit route activation selects its exact non-first target slide", () =>
            {
                var link = project.NavigationLinks.First(x => x.IsEnabled && !x.IsInternal && x.Kind == "Slide" && x.TargetSlideId != null && DestinationScene(project, x) is StoryScene target && target.Slides[0].Id != x.TargetSlideId);
                SelectSource(window, project, link); var route = RouteButton(window, link); route.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); Layout(window);
                Require(CurrentSlide(window)?.Id == link.TargetSlideId, "Route activation selected a scene's first slide instead of its explicit target");
                Capture(window, "call-center-explicit-route-target");
            });
            Check("Scene-target route activation focuses the scene without guessing an entry slide", () =>
            {
                var link = project.NavigationLinks.First(x => x.IsEnabled && !x.IsInternal && x.Kind == "Scene" && DestinationScene(project, x) != null);
                SelectSource(window, project, link); var beforeSlide = CurrentSlide(window)?.Id;
                RouteButton(window, link).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); Layout(window);
                Require(Field<string?>(window, "_focusedSceneId") == link.TargetReference, "Scene route did not focus its exact target scene");
                Require(CurrentSlide(window)?.Id == beforeSlide && link.TargetSlideId == null, "Scene activation invented an entry slide");
            });
            Check("Conditional and Else routes expose readable source and condition context", () =>
            {
                var conditional = project.NavigationLinks.First(x => x.IsEnabled && !x.IsInternal && x.HasConditions && !x.IsElseBranch);
                Require(conditional.ConditionSummary.Length > 0, "Navigation model has no condition description");
                SelectSource(window, project, conditional);
                var text = VisualText(RouteButton(window, conditional));
                Require(text.Contains(conditional.ConditionSummary, StringComparison.OrdinalIgnoreCase), "Route card omits its condition description");
                if (conditional.SourceObjectName.Length > 0) Require(text.Contains(conditional.SourceObjectName, StringComparison.OrdinalIgnoreCase), "Route card omits the source object name");
                var otherwise = project.NavigationLinks.Single(x => x.IsElseBranch && x.ParentTriggerId == conditional.TriggerId);
                var otherwiseText = VisualText(RouteButton(window, otherwise));
                Require(otherwiseText.Contains("Else", StringComparison.OrdinalIgnoreCase) || otherwiseText.Contains("Otherwise", StringComparison.OrdinalIgnoreCase), "Else route is not clearly labeled");
                Capture(window, "call-center-conditional-routes");
            });
            Check("Course search exposes matching slide cards and clearing it restores the overview", () =>
            {
                Call(window, "ShowCourseFlow"); Pump(); Control<TextBox>(window, "SearchBox").Text = "Main Menu"; WaitSearch(window); Layout(window);
                var matches = SlideButtons(window).Select(SlideTag).Where(x => x is not null).ToArray();
                Require(matches.Length > 0 && matches.Length < project.Slides.Count && matches.Any(x => x!.Name == "Main Menu"), "Course search did not expose Main Menu among its matching slides");
                Require(matches.All(x => x!.Name.Contains("Main Menu", StringComparison.OrdinalIgnoreCase) || x.Objects.Any(o => o.Text.Contains("Main Menu", StringComparison.OrdinalIgnoreCase))), "Course search includes slides with no matching source content");
                Control<TextBox>(window, "SearchBox").Text = ""; WaitSearch(window); Layout(window);
                Require(SceneButtons(window).Count() == 19, "Clearing search did not restore all scenes");
            });
            Check("Course zoom changes scale while Fit width keeps scene labels readable", () =>
            {
                var scale = Control<ScaleTransform>(window, "MapScale").ScaleX;
                Call(window, "MapZoomIn_Click", window, new RoutedEventArgs()); Layout(window);
                Require(Control<ScaleTransform>(window, "MapScale").ScaleX > scale, "Zoom did not change course-map scale");
                Call(window, "MapFit_Click", window, new RoutedEventArgs()); Layout(window);
                Require(Control<ScaleTransform>(window, "MapScale").ScaleX >= .55, "Fit width made the diagram excessively small");
            });
            Check("View changes retain unapplied slide-name drafts", () =>
            {
                Click(window, "SlideViewTab"); var original = Control<TextBox>(window, "SlideNameBox").Text;
                Control<TextBox>(window, "SlideNameBox").Text = original + " draft";
                Click(window, "StoryViewTab"); Click(window, "SlideViewTab"); Pump();
                Require(Field<bool>(window, "_nameDirty") && Control<TextBox>(window, "SlideNameBox").Text == original + " draft", "Changing view discarded an unapplied draft");
                Call(window, "DiscardDrafts_Click", window, new RoutedEventArgs());
            });
            Check("Course inspection leaves Call Center bytes and edit state unchanged", () => Require(before == Hash(source) && !project.IsDirty, "Call Center source or edit state changed"));
        }
        finally { SetField(window, "_allowClose", true); window.Close(); Pump(); }
    }

    private static void SingleSceneQuiz()
    {
        var before = Hash(Quiz); var project = StoryProject.Open(Quiz); var window = NewWindow(project);
        try
        {
            Check("One-scene M5 quiz opens directly into its 13-slide scene focus", () =>
            {
                var scene = project.Scenes.Single(x => !x.IsQuestionBank);
                Require(Field<string?>(window, "_focusedSceneId") == scene.Id && SlideButtons(window).Count() == 13, "Single-scene course did not open at its slide flow");
                ValidateOrthogonal(ConnectionPaths(window));
                Capture(window, "m5-single-scene-flow");
            });
            Check("Relative Next route candidates remain clearly labeled as inferred", () =>
            {
                var next = project.NavigationLinks.First(x => x.IsEnabled && !x.IsInternal && x.Kind == "Next" && x.TargetSlideId != null);
                var source = project.Slides.Single(x => x.Id == next.SourceSlideId);
                var button = SlideButtons(window).Single(x => SlideTag(x)?.Id == source.Id);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump();
                var route = RouteButton(window, next); var text = VisualText(route);
                Require(text.Contains("Next", StringComparison.OrdinalIgnoreCase) && (text.Contains("candidate", StringComparison.OrdinalIgnoreCase) || text.Contains("inferred", StringComparison.OrdinalIgnoreCase)), "Next candidate is presented as an exact destination");
            });
            Check("Selecting and opening a focused slide enters the normal editor", () =>
            {
                var target = project.Slides[3]; var button = SlideButtons(window).Single(x => SlideTag(x)?.Id == target.Id);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = System.Windows.Controls.Control.MouseDoubleClickEvent });
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump();
                Require(CurrentSlide(window)?.Id == target.Id && Control<Grid>(window, "SlideEditor").Visibility == Visibility.Visible, "Focused slide did not open in the editor");
                Click(window, "StoryViewTab"); Pump();
                Require(Field<string?>(window, "_focusedSceneId") == project.Scenes.Single(x => !x.IsQuestionBank).Id, "Returning from slide view lost scene focus");
            });
            Check("One-scene inspection preserves original quiz bytes and clean edit state", () => Require(before == Hash(Quiz) && !project.IsDirty, "Quiz source changed"));
        }
        finally { SetField(window, "_allowClose", true); window.Close(); Pump(); }
    }

    private static MainWindow NewWindow(StoryProject project) { var window = new MainWindow { Width = 1280, Height = 800 }; Call(window, "ApplyProject", project); Pump(); Layout(window); return window; }
    private static void SelectSource(MainWindow window, StoryProject project, StoryNavigationLink link) { Click(window, "StoryViewTab"); Call(window, "ShowCourseFlow"); Pump(); Call(window, "SelectFlowScene", SourceScene(project, link)!.Id, false); Pump(); Layout(window); }
    private static StoryScene? SourceScene(StoryProject p, StoryNavigationLink l) => p.Scenes.FirstOrDefault(x => x.Slides.Any(s => s.Id == l.SourceSlideId));
    private static StoryScene? DestinationScene(StoryProject p, StoryNavigationLink l) => l.Kind == "Scene" ? p.Scenes.FirstOrDefault(x => x.Id == l.TargetReference) : p.Scenes.FirstOrDefault(x => x.Slides.Any(s => s.Id == l.TargetSlideId));
    private static IEnumerable<Button> SceneButtons(MainWindow w) => Descendants(Control<Canvas>(w, "StoryMapPanel")).OfType<Button>().Where(x => x.Tag?.GetType().Name == "FlowSceneTag");
    private static Button SceneButton(MainWindow w, string id) => SceneButtons(w).Single(x => Property<string>(x.Tag, "SceneId") == id);
    private static StorySlide? SlideTag(Button b) => b.Tag as StorySlide;
    private static IEnumerable<Button> SlideButtons(MainWindow w) => Descendants(Control<Canvas>(w, "StoryMapPanel")).OfType<Button>().Where(x => SlideTag(x) != null);
    private static IEnumerable<System.Windows.Shapes.Path> ConnectionPaths(MainWindow w) => Control<Canvas>(w, "StoryMapPanel").Children.OfType<System.Windows.Shapes.Path>().Where(x => x.Tag?.GetType().Name == "FlowConnectionTag");
    private static IEnumerable<StoryNavigationLink> ConnectionLinks(System.Windows.Shapes.Path p) => Property<IEnumerable<StoryNavigationLink>>(p.Tag, "Links");
    private static Button RouteButton(MainWindow w, StoryNavigationLink link) => Descendants(Control<StackPanel>(w, "FlowRoutePanel")).OfType<Button>().Single(x => x.Tag?.GetType().Name == "FlowRouteCardTag" && Property<StoryNavigationLink>(x.Tag, "Link") == link);
    private static IEnumerable<Point> Points(System.Windows.Shapes.Path path)
    {
        Require(path.Data is PathGeometry, "Route is not an inspectable path geometry");
        foreach (var figure in ((PathGeometry)path.Data).Figures) { yield return figure.StartPoint; foreach (var segment in figure.Segments) { if (segment is LineSegment line) yield return line.Point; else if (segment is PolyLineSegment poly) foreach (var point in poly.Points) yield return point; else throw new InvalidOperationException("Course route contains a curved segment: " + segment.GetType().Name); } }
    }
    private static void ValidateOrthogonal(IEnumerable<System.Windows.Shapes.Path> paths) { foreach (var path in paths) { var points = Points(path).ToArray(); Require(points.Length >= 2, "Connection has no line"); for (var i = 1; i < points.Length; i++) Require(Math.Abs(points[i].X - points[i - 1].X) < .01 || Math.Abs(points[i].Y - points[i - 1].Y) < .01, "Connection contains a diagonal segment"); } }
    private static void ValidateCourseTargets(MainWindow window, StoryProject project, IEnumerable<System.Windows.Shapes.Path> paths)
    {
        var canvas = Control<Canvas>(window, "StoryMapPanel");
        foreach (var path in paths)
        {
            var link = ConnectionLinks(path).First(); var destination = DestinationScene(project, link) ?? throw new InvalidOperationException("Drawn course route has no stored destination");
            Require(Property<string>(path.Tag, "TargetSceneId") == destination.Id && Property<string>(path.Tag, "SourceSceneId") == SourceScene(project, link)?.Id, "Drawn route metadata changed its source/destination scene");
            var target = Bounds(SceneButton(window, destination.Id), canvas); var points = Points(path).ToArray(); var end = points[^1];
            Require(DistanceToRect(end, target) <= 14 && (end - Center(target)).Length < (points[0] - Center(target)).Length, "Drawn course route points away from its stored destination");
            Require(canvas.Children.OfType<Polygon>().Any(x => Equals(x.Tag, path.Tag) && x.Points.Any(p => (p - end).Length <= 3)), "Course route arrowhead is not at its target endpoint");
        }
    }
    private static Point Center(Rect r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);
    private static double DistanceToRect(Point p, Rect r) { var dx = Math.Max(r.Left - p.X, Math.Max(0, p.X - r.Right)); var dy = Math.Max(r.Top - p.Y, Math.Max(0, p.Y - r.Bottom)); return Math.Sqrt(dx * dx + dy * dy); }
    private static string VisualText(DependencyObject root) => string.Join(" ", Descendants(root).OfType<TextBlock>().Select(x => new TextRange(x.ContentStart, x.ContentEnd).Text.Trim()));
    private static T Property<T>(object? target, string name) => (T)(target?.GetType().GetProperty(name)?.GetValue(target) ?? throw new InvalidOperationException("Missing metadata property " + name));
    private static void Resources(Application app) { XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation", x = "http://schemas.microsoft.com/winfx/2006/xaml"; var xml = XDocument.Load(System.IO.Path.Combine(_root, "src", "TramaRamo.App", "App.xaml")); app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", x), xml.Root!.Element(ns + "Application.Resources")!.Elements()).ToString()); }
    private static void Layout(MainWindow w) { var content = (FrameworkElement)w.Content; content.Measure(new Size(1280, 800)); content.Arrange(new Rect(0, 0, 1280, 800)); content.UpdateLayout(); Pump(); content.UpdateLayout(); }
    private static void Capture(MainWindow w, string name) { Layout(w); var image = new RenderTargetBitmap(1280, 800, 96, 96, PixelFormats.Pbgra32); var background = new DrawingVisual(); using (var drawing = background.RenderOpen()) drawing.DrawRectangle(w.Background, null, new Rect(0, 0, 1280, 800)); image.Render(background); image.Render((Visual)w.Content); var path = System.IO.Path.Combine(_output, name + ".png"); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image)); using (var output = File.Create(path)) png.Save(output); Captures.Add(path); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject p) { for (var i = 0; i < VisualTreeHelper.GetChildrenCount(p); i++) { var child = VisualTreeHelper.GetChild(p, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static Rect Bounds(FrameworkElement e, FrameworkElement root) => e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize));
    private static object Box(Rect r) => new { x = r.X, y = r.Y, width = r.Width, height = r.Height };
    private static void Click(MainWindow w, string name) { Control<Button>(w, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); }
    private static T Control<T>(MainWindow w, string name) where T : class => w.FindName(name) as T ?? throw new InvalidOperationException("Missing " + name);
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
    private static void SetField(object target, string name, object value) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
    private static StorySlide? CurrentSlide(MainWindow w) => Field<StorySlide?>(w, "_slide");
    private static object? Call(object target, string name, params object?[] args) { try { return target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single(x => x.Name == name).Invoke(target, args); } catch (TargetInvocationException e) { throw e.InnerException ?? e; } }
    private static void WaitSearch(MainWindow w) { var timer = Field<DispatcherTimer>(w, "_searchDebounce"); var clock = Stopwatch.StartNew(); while (timer.IsEnabled && clock.Elapsed.TotalSeconds < 5) { Pump(); Thread.Sleep(5); } Require(!timer.IsEnabled, "Search debounce did not complete"); Pump(); }
    private static void Pump() { var frame = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false)); Dispatcher.PushFrame(frame); }
    private static string Hash(string path) { using var input = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(input)); }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Check(string name, Action action) { try { action(); Cases.Add(new(name, true, "Passed")); } catch (Exception error) { Cases.Add(new(name, false, error.ToString())); } }
    private sealed record Case(string Name, bool Passed, string Detail);
    private static string CorpusFixture(string root, string filename)
    {
        using var report = JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(root, "docs/corpus-v05-check-results.json"), System.Text.Encoding.UTF8));
        return report.RootElement.GetProperty("cases").EnumerateArray().Select(c => CorpusPaths.Resolve(c.GetProperty("File").GetString()!)).Single(p => System.IO.Path.GetFileName(p).Equals(filename, StringComparison.OrdinalIgnoreCase));
    }
}
