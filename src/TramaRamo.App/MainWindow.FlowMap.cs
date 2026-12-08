using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed record FlowSceneTag(string SceneId, int? Depth, bool IsUnconnected);
public sealed record FlowConnectionTag(string SourceSceneId, string TargetSceneId,
    IReadOnlyList<StoryNavigationLink> Links, string Classification)
{
    public string SourceNodeId { get; init; } = SourceSceneId;
    public string TargetNodeId { get; init; } = TargetSceneId;
}
public sealed record FlowRouteCardTag(StoryNavigationLink Link, string SourceLabel, string DestinationLabel, bool CanNavigate);
public sealed record FlowPortalTag(string Key, string Label, string Kind, string? SlideId, string? SceneId)
{
    public override string ToString() => Label;
}

public partial class MainWindow
{
    private string? _focusedSceneId, _selectedFlowSceneId, _selectedFlowSlideId;
    private StoryProject? _flowProject;
    private bool _renderingFlow;
    private readonly Dictionary<string, Border> _sceneCards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _flowDepths = new(StringComparer.OrdinalIgnoreCase);
    private sealed record SceneEdge(StoryScene Source, StoryScene Target, StoryNavigationLink[] Links);
    private sealed record Portal(FlowPortalTag Tag, StoryNavigationLink Link, bool Incoming);
    private const double FlowNodeWidth = 218, FlowNodeHeight = 128, FlowColumnStep = 266, FlowRowStep = 178;

    private void InitializeFlowWorkspace()
    {
        _flowProject = _project;
        var regular = _project?.Scenes.Where(s => !s.IsQuestionBank).ToArray() ?? [];
        var start = regular.FirstOrDefault(s => s.Id.Equals(_project?.StartingSceneId, StringComparison.OrdinalIgnoreCase)) ?? regular.FirstOrDefault();
        _selectedFlowSceneId = start?.Id;
        _selectedFlowSlideId = null;
        _focusedSceneId = regular.Length == 1 ? regular[0].Id : null;
        ShowAllRoutesCheck.IsChecked = false;
        ShowIncomingRoutesCheck.IsChecked = false;
    }

    private StoryScene? FlowScene(string? id) => id is null ? null : _project?.Scenes.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    private StorySlide? FlowSlide(string? id) => id is null ? null : _project?.Slides.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    private StoryScene? SceneOfSlide(string? slideId) => slideId is null ? null : _project?.Scenes.FirstOrDefault(s => s.Slides.Any(slide => slide.Id.Equals(slideId, StringComparison.OrdinalIgnoreCase)));
    private StoryScene? RouteTargetScene(StoryNavigationLink link) => link.Kind == "Scene" ? FlowScene(link.TargetReference) : SceneOfSlide(link.TargetSlideId);
    private StoryNavigationLink[] FlowLinks() => _project?.NavigationLinks.Where(l => l.IsEnabled && !l.IsInternal).ToArray() ?? [];

    private string FlowWorkspaceHeading() => SearchBox.Text.Trim().Length > 0 ? "Story View | Search results"
        : FlowScene(_focusedSceneId) is StoryScene scene ? "Story View | " + scene.Name : "Story View | Course flow";

    private void AdoptEditorSelectionForMap()
    {
        if (_slide is not null) SelectFlowSlideForMap(_slide);
    }

    private void SelectFlowSlideForMap(StorySlide? slide)
    {
        if (slide is null) return;
        var scene = SceneOfSlide(slide.Id);
        _selectedFlowSlideId = slide.Id; _selectedFlowSceneId = scene?.Id;
        if (_focusedSceneId is not null && scene is not null) _focusedSceneId = scene.Id;
    }

    private void CourseFlow_Click(object sender, RoutedEventArgs e) => ShowCourseFlow();
    private void ShowCourseFlow()
    {
        QueueNavigation(() =>
        {
            _focusedSceneId = null; _selectedFlowSlideId = null;
            if (SearchBox.Text.Length > 0)
            {
                var previous = _loading; _loading = true; SearchBox.Text = ""; _loading = previous;
                RebuildSlideTree();
            }
            else RenderStoryMap();
        });
    }

    private void FocusFlowScene(string sceneId) => SelectFlowScene(sceneId, true);
    private void SelectFlowScene(string sceneId, bool focus)
    {
        QueueNavigation(() =>
        {
            var scene = FlowScene(sceneId); if (scene is null) return;
            _selectedFlowSceneId = scene.Id; _selectedFlowSlideId = null;
            if (focus) _focusedSceneId = scene.Id;
            if (SearchBox.Text.Length > 0)
            {
                var previous = _loading; _loading = true; SearchBox.Text = ""; _loading = previous;
                RebuildSlideTree();
            }
            else RenderStoryMap();
            InspectorTabs.SelectedItem = SlideInspectorTab;
            if (focus)
            {
                StoryMapScroll.ScrollToHorizontalOffset(0); StoryMapScroll.ScrollToVerticalOffset(0);
            }
            else if (_sceneCards.TryGetValue(scene.Id, out var card))
                Dispatcher.BeginInvoke(new Action(() => card.BringIntoView()), DispatcherPriority.Loaded);
        });
    }

    private void FlowConnections_Changed(object sender, RoutedEventArgs e)
    {
        if (!_renderingFlow && _project is not null && _storyView) RenderStoryMap();
    }
    private void FocusSelectedScene_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedFlowSceneId is not null) FocusFlowScene(_selectedFlowSceneId);
    }
    private void OpenFlowSlide_Click(object sender, RoutedEventArgs e)
    {
        if (FlowSlide(_selectedFlowSlideId) is StorySlide slide) SelectMapSlide(slide.PartName, true);
    }

    private void ActivateFlowRoute(StoryNavigationLink link)
    {
        if (!link.IsEnabled || link.IsInternal) return;
        if (link.Kind == "Scene")
        {
            if (FlowScene(link.TargetReference) is StoryScene scene) FocusFlowScene(scene.Id);
        }
        else if (link.TargetSlideId is not null && FlowSlide(link.TargetSlideId) is StorySlide slide)
            SelectMapSlide(slide.PartName, true);
    }

    // The Story View card says whether a stored preview exists: a slide without one shows "No stored preview" on the card.
    private static string FlowCardToolTip(string title, bool hasPreview, bool changed) =>
        $"{title}\n{(hasPreview ? "Saved preview" + (changed ? " captured before edits" : "") : "No stored preview")}. Select to inspect; double-click to edit.";

    private void RenderFlowMap()
    {
        if (_project is null || _renderingFlow) return;
        _renderingFlow = true;
        try
        {
            if (!ReferenceEquals(_flowProject, _project)) InitializeFlowWorkspace();
            StoryMapPanel.Children.Clear(); _mapCards.Clear(); _sceneCards.Clear();
            var query = SearchBox.Text.Trim();
            var focused = FlowScene(_focusedSceneId);
            BackToCourseButton.Visibility = focused is not null || query.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowAllRoutesCheck.Visibility = focused is null && query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (query.Length > 0) RenderFlowSearch(query);
            else if (focused is not null) RenderSceneFocus(focused);
            else RenderCourseFlow();
            SlideHeading.Text = FlowWorkspaceHeading();
            SyncWorkspaceSelection();
            UpdateFlowSidebar();
        }
        finally { _renderingFlow = false; }
    }

    private SceneEdge[] SceneEdges(StoryNavigationLink[] links)
    {
        return links.Select(link => (Link: link, Source: SceneOfSlide(link.SourceSlideId), Target: RouteTargetScene(link)))
            .Where(x => x.Source is not null && x.Target is not null && !x.Source.Id.Equals(x.Target.Id, StringComparison.OrdinalIgnoreCase))
            .GroupBy(x => (x.Source!.Id, x.Target!.Id))
            .Select(group => new SceneEdge(group.First().Source!, group.First().Target!, group.Select(x => x.Link).ToArray())).ToArray();
    }

    private void BuildFlowDepths(StoryScene[] scenes, SceneEdge[] edges)
    {
        _flowDepths.Clear();
        var start = FlowScene(_project?.StartingSceneId) ?? scenes.FirstOrDefault(s => !s.IsQuestionBank) ?? scenes.FirstOrDefault();
        if (start is null) return;
        var queue = new Queue<StoryScene>(); _flowDepths[start.Id] = 0; queue.Enqueue(start);
        while (queue.TryDequeue(out var current))
        {
            foreach (var next in edges.Where(edge => edge.Source.Id.Equals(current.Id, StringComparison.OrdinalIgnoreCase))
                .Select(edge => edge.Target).OrderBy(scene => Array.FindIndex(scenes, s => s.Id == scene.Id)))
                if (_flowDepths.TryAdd(next.Id, _flowDepths[current.Id] + 1)) queue.Enqueue(next);
        }
    }

    private void RenderCourseFlow()
    {
        var links = FlowLinks();
        var scenes = _project!.Scenes.Where(s => !s.IsQuestionBank || s.Slides.Count > 0).ToArray();
        var edges = SceneEdges(links); BuildFlowDepths(scenes, edges);
        if (FlowScene(_selectedFlowSceneId) is null) _selectedFlowSceneId = FlowScene(_project.StartingSceneId)?.Id ?? scenes.FirstOrDefault()?.Id;
        FlowMapTitle.Text = "Course flow";
        FlowMapSubtitle.Text = ShowIncomingRoutesCheck.IsChecked == true ? "Selected scene incoming and outgoing connections. Double-click for slides. Layout derived from stored routes."
            : "Outgoing connections are shown; incoming routes remain in the sidebar. Double-click for slides. Layout derived from stored routes.";
        var positions = new Dictionary<string, Rect>(StringComparer.OrdinalIgnoreCase);
        var maxDepth = _flowDepths.Values.DefaultIfEmpty(0).Max();
        var y = 26.0;
        for (var firstDepth = 0; firstDepth <= maxDepth; firstDepth += 3)
        {
            var blockRows = 1;
            for (var offset = 0; offset < 3; offset++)
            {
                var depth = firstDepth + offset;
                var bucket = scenes.Where(scene => _flowDepths.TryGetValue(scene.Id, out var value) && value == depth).ToArray();
                blockRows = Math.Max(blockRows, bucket.Length);
                for (var row = 0; row < bucket.Length; row++) positions[bucket[row].Id] = new Rect(offset * FlowColumnStep, y + row * FlowRowStep, FlowNodeWidth, FlowNodeHeight);
            }
            y += blockRows * FlowRowStep + 28;
        }
        var unconnected = scenes.Where(scene => !_flowDepths.ContainsKey(scene.Id)).ToArray();
        if (unconnected.Length > 0)
        {
            AddCanvasHeading("Unconnected scenes", "No stored route from the starting scene", 0, y);
            y += 52;
            for (var i = 0; i < unconnected.Length; i++) positions[unconnected[i].Id] = new Rect(i % 3 * FlowColumnStep, y + i / 3 * FlowRowStep, FlowNodeWidth, FlowNodeHeight);
            y += Math.Ceiling(unconnected.Length / 3.0) * FlowRowStep;
        }
        StoryMapPanel.Width = (scenes.Length <= 1 ? FlowNodeWidth : scenes.Length == 2 ? FlowColumnStep + FlowNodeWidth : 2 * FlowColumnStep + FlowNodeWidth) + 64;
        StoryMapPanel.Height = Math.Max(FlowNodeHeight + 40, y + 12);
        foreach (var edge in edges)
        {
            var outgoingSelected = edge.Source.Id.Equals(_selectedFlowSceneId, StringComparison.OrdinalIgnoreCase);
            var incomingSelected = edge.Target.Id.Equals(_selectedFlowSceneId, StringComparison.OrdinalIgnoreCase);
            var selected = outgoingSelected || incomingSelected;
            if (!outgoingSelected && !(incomingSelected && ShowIncomingRoutesCheck.IsChecked == true) && ShowAllRoutesCheck.IsChecked != true) continue;
            if (!positions.TryGetValue(edge.Source.Id, out var from) || !positions.TryGetValue(edge.Target.Id, out var to)) continue;
            var returning = _flowDepths.TryGetValue(edge.Source.Id, out var sourceDepth) && _flowDepths.TryGetValue(edge.Target.Id, out var targetDepth) && targetDepth <= sourceDepth;
            DrawFlowConnection(from, to, new(edge.Source.Id, edge.Target.Id, edge.Links, returning ? "Return / loop" : "Forward"), selected);
        }
        foreach (var scene in scenes)
        {
            if (!positions.TryGetValue(scene.Id, out var position)) continue;
            var depth = _flowDepths.TryGetValue(scene.Id, out var value) ? (int?)value : null;
            var outgoing = edges.Where(edge => edge.Source.Id.Equals(scene.Id, StringComparison.OrdinalIgnoreCase)).ToArray();
            var incoming = edges.Count(edge => edge.Target.Id.Equals(scene.Id, StringComparison.OrdinalIgnoreCase));
            var isStart = scene.Id.Equals(_project.StartingSceneId, StringComparison.OrdinalIgnoreCase);
            var terminal = depth is not null && outgoing.Length == 0;
            var card = new Border { Width = FlowNodeWidth, Height = FlowNodeHeight, Padding = new Thickness(13), CornerRadius = new CornerRadius(5),
                Background = Brushes.White, BorderBrush = scene.Id.Equals(_selectedFlowSceneId, StringComparison.OrdinalIgnoreCase) ? Teal : new SolidColorBrush(Color.FromRgb(211, 203, 185)), BorderThickness = new Thickness(scene.Id.Equals(_selectedFlowSceneId, StringComparison.OrdinalIgnoreCase) ? 2 : 1),
                Child = new StackPanel { Children = {
                    new TextBlock { Text = isStart ? "START" : depth is null ? "UNCONNECTED" : terminal ? "END OF STORED FLOW" : $"STEP {depth + 1}", Foreground = isStart ? Teal : terminal ? new SolidColorBrush(Color.FromRgb(77, 128, 82)) : Muted, FontSize = 9, FontWeight = FontWeights.Bold },
                    new TextBlock { Text = scene.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxHeight = 43, Margin = new Thickness(0, 6, 0, 8) },
                    new TextBlock { Text = $"{Counted.Of(scene.Slides.Count, "slide", "slides")} | {incoming} incoming | {outgoing.Length} onward", FontSize = 10, Foreground = Muted },
                    new TextBlock { Text = terminal ? "No onward scene route stored" : "Double-click to explore slides", FontSize = 9, Foreground = Muted, Margin = new Thickness(0, 5, 0, 0) }
                } } };
            var button = new Button { Content = card, Tag = new FlowSceneTag(scene.Id, depth, depth is null), Padding = new Thickness(0), Margin = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                ToolTip = $"{scene.Name}\n{Counted.Of(scene.Slides.Count, "slide", "slides")}. Select to inspect routes; double-click to explore slides.\nPositions are derived from stored connections, not saved author positions." };
            AutomationProperties.SetName(button, "Scene " + scene.Name);
            AttachSceneEvents(button, scene.Id);
            Canvas.SetLeft(button, position.X); Canvas.SetTop(button, position.Y); StoryMapPanel.Children.Add(button); _sceneCards[scene.Id] = card;
        }
    }

    private void AttachSceneEvents(Button button, string sceneId)
    {
        var suppressRelease = false;
        button.Click += (_, _) => { if (suppressRelease) { suppressRelease = false; return; } SelectFlowScene(sceneId, false); };
        button.MouseDoubleClick += (_, e) => { suppressRelease = true; e.Handled = true; SelectFlowScene(sceneId, true); };
        button.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; SelectFlowScene(sceneId, true); } };
    }

    private void RenderFlowSearch(string query)
    {
        var matches = _project!.Scenes.SelectMany(scene => scene.Slides.Where(slide => Contains(scene.Name, query) || Contains(slide.Name, query)
            || Contains(slide.Index.ToString(), query) || slide.Objects.Any(item => Contains(item.Text, query)))).ToArray();
        FlowMapTitle.Text = $"Search results | {Counted.Of(matches.Length, "slide", "slides")}";
        FlowMapSubtitle.Text = "Select a slide to inspect its routes. Double-click to open it. Thumbnails are saved previews.";
        RenderSlideGrid(matches, null);
    }

    private void RenderSceneFocus(StoryScene scene)
    {
        var allScenes = _project!.Scenes.Where(s => !s.IsQuestionBank || s.Slides.Count > 0).ToArray();
        BuildFlowDepths(allScenes, SceneEdges(FlowLinks()));
        FlowMapTitle.Text = scene.Name;
        FlowMapSubtitle.Text = "Select a slide to follow its routes. Double-click to edit. Saved previews may predate edits.";
        RenderSlideGrid(scene.Slides.ToArray(), scene);
    }

    private void RenderSlideGrid(StorySlide[] slides, StoryScene? scene)
    {
        var ratio = _project!.CanvasWidth > 0 ? Math.Clamp(_project.CanvasHeight / _project.CanvasWidth, .35, 1.5) : .5625;
        var height = 190 * ratio + 82;
        var step = height + 52;
        var positions = new Dictionary<string, Rect>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < slides.Length; i++) positions[slides[i].Id] = new Rect(i % 3 * FlowColumnStep, 15 + i / 3 * step, FlowNodeWidth, height);
        var links = FlowLinks();
        var selected = slides.FirstOrDefault(slide => slide.Id.Equals(_selectedFlowSlideId, StringComparison.OrdinalIgnoreCase));
        var incident = selected is null ? [] : links.Where(link => link.SourceSlideId.Equals(selected.Id, StringComparison.OrdinalIgnoreCase)
            || ShowIncomingRoutesCheck.IsChecked == true && link.TargetSlideId?.Equals(selected.Id, StringComparison.OrdinalIgnoreCase) == true).ToArray();
        var portals = new Dictionary<string, Portal>(StringComparer.OrdinalIgnoreCase);
        var edges = new List<(string Source, string Target, StoryNavigationLink Link)>();
        foreach (var link in incident)
        {
            var sourceKey = link.SourceSlideId;
            if (!positions.ContainsKey(sourceKey) && FlowSlide(sourceKey) is StorySlide fromSlide)
            {
                sourceKey = "from:" + fromSlide.Id;
                portals.TryAdd(sourceKey, new(new(sourceKey, fromSlide.SceneName + " / " + DisplaySlideName(fromSlide), "Incoming slide", fromSlide.Id, SceneOfSlide(fromSlide.Id)?.Id), link, true));
            }
            string? targetKey = link.TargetSlideId;
            if (link.Kind == "Scene" && FlowScene(link.TargetReference) is StoryScene targetScene)
            {
                targetKey = "scene:" + targetScene.Id;
                portals.TryAdd(targetKey, new(new(targetKey, targetScene.Name, "Scene destination", null, targetScene.Id), link, false));
            }
            else if (targetKey is not null && !positions.ContainsKey(targetKey) && FlowSlide(targetKey) is StorySlide targetSlide)
            {
                targetKey = "slide:" + targetSlide.Id;
                portals.TryAdd(targetKey, new(new(targetKey, targetSlide.SceneName + " / " + DisplaySlideName(targetSlide), "Slide destination", targetSlide.Id, SceneOfSlide(targetSlide.Id)?.Id), link, false));
            }
            if (targetKey is not null && (positions.ContainsKey(sourceKey) || portals.ContainsKey(sourceKey)) && (positions.ContainsKey(targetKey) || portals.ContainsKey(targetKey)))
                edges.Add((sourceKey, targetKey, link));
        }
        var gridHeight = 15 + Math.Ceiling(slides.Length / 3.0) * step;
        if (portals.Count > 0)
        {
            AddCanvasHeading("Connected destinations", "Outside this scene; scene entry remains a scene target", 0, gridHeight + 8);
            var portalIndex = 0;
            foreach (var (key, portal) in portals)
            {
                positions[key] = new Rect(portalIndex % 3 * FlowColumnStep, gridHeight + 60 + portalIndex / 3 * 130, FlowNodeWidth, 98);
                portalIndex++;
            }
        }
        foreach (var group in edges.GroupBy(edge => (edge.Source, edge.Target)))
        {
            if (!positions.TryGetValue(group.Key.Source, out var from) || !positions.TryGetValue(group.Key.Target, out var to)) continue;
            var edgeLinks = group.Select(edge => edge.Link).ToArray();
            var returning = edgeLinks.Any(IsFlowReturn);
            DrawFlowConnection(from, to, new(SceneOfSlide(edgeLinks[0].SourceSlideId)?.Id ?? "", RouteTargetScene(edgeLinks[0])?.Id ?? "", edgeLinks,
                returning ? "Return / loop" : edgeLinks.Any(link => link.IsTargetInferred) ? "Next candidate" : "Forward")
                { SourceNodeId = group.Key.Source, TargetNodeId = group.Key.Target }, true);
        }
        foreach (var slide in slides)
        {
            var rect = positions[slide.Id];
            var content = new StackPanel(); content.Children.Add(ThumbnailCaption(slide, 190, false));
            content.Children.Add(new TextBlock { Text = $"{links.Count(link => link.SourceSlideId.Equals(slide.Id, StringComparison.OrdinalIgnoreCase))} outgoing routes", Foreground = Muted, FontSize = 9, Margin = new Thickness(0, 7, 0, 0) });
            var card = new Border { Width = rect.Width, Height = rect.Height, Padding = new Thickness(11, 9, 11, 9), Background = Brushes.White, BorderBrush = slide.Id.Equals(_selectedFlowSlideId, StringComparison.OrdinalIgnoreCase) ? Teal : new SolidColorBrush(Color.FromRgb(211, 203, 185)), BorderThickness = new Thickness(slide.Id.Equals(_selectedFlowSlideId, StringComparison.OrdinalIgnoreCase) ? 2 : 1), CornerRadius = new CornerRadius(4), Child = content };
            var button = new Button { Content = card, Tag = slide, Padding = new Thickness(0), Margin = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, ToolTip = FlowCardToolTip($"{SlideNumber(slide)} {DisplaySlideName(slide)}", Thumbnail(slide) is not null, slide.IsChanged) };
            AutomationProperties.SetName(button, $"{SlideNumber(slide)} {DisplaySlideName(slide)}");
            var suppressRelease = false;
            button.Click += (_, _) => { if (suppressRelease) { suppressRelease = false; return; } SelectMapSlide(slide.PartName, false); };
            button.MouseDoubleClick += (_, e) => { suppressRelease = true; e.Handled = true; SelectMapSlide(slide.PartName, true); };
            button.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; SelectMapSlide(slide.PartName, true); } };
            Canvas.SetLeft(button, rect.X); Canvas.SetTop(button, rect.Y); StoryMapPanel.Children.Add(button); _mapCards[slide.PartName] = card;
        }
        foreach (var (key, portal) in portals)
        {
            var rect = positions[key];
            var card = new Border { Width = rect.Width, Height = rect.Height, Padding = new Thickness(12), Background = new SolidColorBrush(Color.FromRgb(242, 239, 230)), BorderBrush = new SolidColorBrush(Color.FromRgb(146, 179, 193)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Child = new StackPanel { Children = {
                new TextBlock { Text = portal.Tag.Kind.ToUpperInvariant(), FontSize = 9, Foreground = Teal, FontWeight = FontWeights.Bold },
                new TextBlock { Text = portal.Tag.Label, FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxHeight = 36, Margin = new Thickness(0, 6, 0, 3) },
                new TextBlock { Text = portal.Tag.Kind == "Scene destination" ? "Explore scene (entry slide not assumed)" : portal.Incoming ? "Explore source scene" : "Open destination slide", FontSize = 9, Foreground = Muted, TextWrapping = TextWrapping.Wrap }
            } } };
            var button = new Button { Tag = portal.Tag, Content = card, Padding = new Thickness(0), Margin = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent };
            button.Click += (_, _) => { if (portal.Incoming && portal.Tag.SceneId is string sourceScene) FocusFlowScene(sourceScene); else ActivateFlowRoute(portal.Link); };
            AutomationProperties.SetName(button, portal.Tag.Kind + " " + portal.Tag.Label);
            Canvas.SetLeft(button, rect.X); Canvas.SetTop(button, rect.Y); StoryMapPanel.Children.Add(button);
        }
        var count = slides.Length + portals.Count;
        StoryMapPanel.Width = (count <= 1 ? FlowNodeWidth : count == 2 ? FlowColumnStep + FlowNodeWidth : 2 * FlowColumnStep + FlowNodeWidth) + 64;
        StoryMapPanel.Height = portals.Count == 0 ? Math.Max(height + 30, gridHeight) : gridHeight + 60 + Math.Ceiling(portals.Count / 3.0) * 130;
    }

    private bool IsFlowReturn(StoryNavigationLink link)
    {
        var sourceScene = SceneOfSlide(link.SourceSlideId); var targetScene = RouteTargetScene(link);
        if (sourceScene is null || targetScene is null) return false;
        if (sourceScene.Id.Equals(targetScene.Id, StringComparison.OrdinalIgnoreCase))
        {
            if (link.Kind == "Scene") return true; // Explicit re-entry into the same scene.
            var source = FlowSlide(link.SourceSlideId); var target = FlowSlide(link.TargetSlideId);
            return source is not null && target is not null && target.Index <= source.Index;
        }
        return _flowDepths.TryGetValue(sourceScene.Id, out var sourceDepth) && _flowDepths.TryGetValue(targetScene.Id, out var targetDepth)
            && targetDepth <= sourceDepth;
    }

    private void DrawFlowConnection(Rect from, Rect to, FlowConnectionTag tag, bool selected)
    {
        var returning = tag.Classification == "Return / loop";
        Point[] points;
        if (returning)
        {
            var start = new Point(from.Right, from.Top + from.Height * .45);
            var end = new Point(to.Right, to.Top + to.Height * .55);
            var gutter = Math.Max(from.Right, to.Right) + 24;
            points = [start, new(gutter, start.Y), new(gutter, end.Y), end];
        }
        else if (Math.Abs(to.Top - from.Top) >= Math.Min(from.Height, to.Height) + 10)
        {
            var downward = to.Top > from.Top;
            var start = new Point(from.Left + from.Width / 2, downward ? from.Bottom : from.Top);
            var end = new Point(to.Left + to.Width / 2, downward ? to.Top : to.Bottom);
            var mid = (start.Y + end.Y) / 2;
            points = [start, new(start.X, mid), new(end.X, mid), end];
        }
        else
        {
            var rightward = to.Left > from.Left;
            var start = new Point(rightward ? from.Right : from.Left, from.Top + from.Height / 2);
            var end = new Point(rightward ? to.Left : to.Right, to.Top + to.Height / 2);
            var mid = (start.X + end.X) / 2;
            points = [start, new(mid, start.Y), new(mid, end.Y), end];
        }
        var color = returning ? Color.FromRgb(132, 104, 161) : tag.Links.Any(link => link.IsElseBranch) ? Color.FromRgb(153, 100, 138)
            : tag.Links.Any(link => link.HasConditions) ? Color.FromRgb(173, 116, 39) : Color.FromRgb(47, 59, 51);
        var brush = new SolidColorBrush(color);
        var path = new System.Windows.Shapes.Path { Data = new PathGeometry([new PathFigure(points[0], [new PolyLineSegment(points.Skip(1), true)], false)]), Tag = tag,
            Stroke = brush, StrokeThickness = selected ? 2 : 1.2, Opacity = selected ? 1 : .17, ToolTip = string.Join("\n", tag.Links.Select(HumanRoute)), IsHitTestVisible = selected };
        if (returning || tag.Links.Any(link => link.IsTargetInferred)) path.StrokeDashArray = new DoubleCollection([4, 3]);
        StoryMapPanel.Children.Add(path);
        var endPoint = points[^1]; var prior = points.Reverse().Skip(1).FirstOrDefault(point => point != endPoint);
        var delta = endPoint - prior; var direction = delta.Length > 0 ? delta / delta.Length : new Vector(1, 0); var normal = new Vector(-direction.Y, direction.X);
        StoryMapPanel.Children.Add(new Polygon { Fill = brush, Tag = tag, Opacity = selected ? 1 : .17, IsHitTestVisible = false,
            Points = new PointCollection([endPoint, endPoint - direction * 7 + normal * 3, endPoint - direction * 7 - normal * 3]) });
        if (!selected) return;
        var label = returning ? "Return / loop" : tag.Links.Count > 1 ? $"{tag.Links.Count} routes" : tag.Links[0].IsElseBranch ? "Otherwise" : tag.Links[0].HasConditions ? "Conditional" : tag.Links[0].IsTargetInferred ? "Next candidate" : "";
        if (label.Length == 0) return;
        var longest = Enumerable.Range(0, points.Length - 1).OrderByDescending(i => (points[i + 1] - points[i]).Length).First();
        var center = new Point((points[longest].X + points[longest + 1].X) / 2, (points[longest].Y + points[longest + 1].Y) / 2);
        var badge = new Border { Background = new SolidColorBrush(Color.FromRgb(251, 250, 246)), BorderBrush = brush, BorderThickness = new Thickness(.6), CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 2, 5, 2), IsHitTestVisible = false,
            Child = new TextBlock { Text = label, FontSize = 9, Foreground = brush } };
        badge.Measure(new Size(130, 25)); Canvas.SetLeft(badge, center.X - badge.DesiredSize.Width / 2); Canvas.SetTop(badge, center.Y - badge.DesiredSize.Height / 2); StoryMapPanel.Children.Add(badge);
    }

    private void AddCanvasHeading(string title, string subtitle, double x, double y)
    {
        var heading = new StackPanel { Children = { new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold }, new TextBlock { Text = subtitle, FontSize = 10, Foreground = Muted, Margin = new Thickness(0, 3, 0, 0) } } };
        Canvas.SetLeft(heading, x); Canvas.SetTop(heading, y); StoryMapPanel.Children.Add(heading);
    }

    private string SourceLabel(StoryNavigationLink link)
    {
        var slide = FlowSlide(link.SourceSlideId);
        var label = slide is null ? "Unknown source slide" : slide.SceneName + " / " + SlideNumber(slide) + " " + DisplaySlideName(slide);
        var layer = slide?.Layers.FirstOrDefault(l => l.Id == link.LayerId);
        var item = (layer?.Objects ?? slide?.Objects ?? []).FirstOrDefault(o => o.Id == link.ObjectId);
        if (link.SourceLayerName.Length > 0) label += " / " + link.SourceLayerName;
        else if (layer is not null) label += " / " + layer.Name;
        var objectLabel = link.SourceObjectName.Length > 0 ? link.SourceObjectName : item is not null ? string.IsNullOrWhiteSpace(item.Name) ? item.Kind : item.Name : "";
        var caption = item?.Text.Replace('\r', ' ').Replace('\n', ' ').Trim() ?? "";
        if (caption.Length > 0 && !objectLabel.Contains(caption, StringComparison.OrdinalIgnoreCase)) objectLabel += ": " + Shorten(caption, 58);
        if (objectLabel.Length > 0) label += " / " + objectLabel;
        return label;
    }

    private string DestinationLabel(StoryNavigationLink link)
    {
        if (link.Kind == "Scene") return FlowScene(link.TargetReference) is StoryScene scene ? "Scene: " + scene.Name + " (entry not assumed)" : "Unresolved scene destination";
        if (FlowSlide(link.TargetSlideId) is StorySlide slide)
            return (link.IsTargetInferred ? "Next candidate: " : "Slide: ") + slide.SceneName + " / " + SlideNumber(slide) + " " + DisplaySlideName(slide);
        return link.Kind == "Previous" ? "Previous slide (runtime history)" : link.Kind == "Next" ? "Next slide (destination unresolved)" : "Unresolved destination";
    }
    private string HumanRoute(StoryNavigationLink link) => SourceLabel(link) + " -> " + DestinationLabel(link) + (link.IsElseBranch ? " | Otherwise" : link.HasConditions ? " | Conditional" : "");

    private void UpdateFlowSidebar()
    {
        if (_project is null || FlowRoutePanel is null) return;
        FlowRoutePanel.Children.Clear();
        var selectedSlide = (_focusedSceneId is not null || SearchBox.Text.Trim().Length > 0) ? FlowSlide(_selectedFlowSlideId) : null;
        var selectedScene = FlowScene(selectedSlide is null ? _selectedFlowSceneId : SceneOfSlide(selectedSlide.Id)?.Id);
        var links = FlowLinks();
        var sourceIds = selectedSlide is not null ? new HashSet<string>([selectedSlide.Id], StringComparer.OrdinalIgnoreCase)
            : (selectedScene?.Slides.Select(s => s.Id) ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var outgoing = links.Where(link => sourceIds.Contains(link.SourceSlideId)).ToArray();
        var incoming = links.Where(link => !sourceIds.Contains(link.SourceSlideId) && (selectedSlide is not null
            ? link.TargetSlideId?.Equals(selectedSlide.Id, StringComparison.OrdinalIgnoreCase) == true
            : selectedScene is not null && RouteTargetScene(link)?.Id.Equals(selectedScene.Id, StringComparison.OrdinalIgnoreCase) == true)).ToArray();
        FlowRouteHeading.Text = selectedSlide is not null ? SlideNumber(selectedSlide) + " " + DisplaySlideName(selectedSlide) : selectedScene?.Name ?? "Select a scene";
        FlowRouteSummary.Text = $"{outgoing.Length} outgoing | {incoming.Length} incoming\nStored routes; conditions are not evaluated.";
        FocusSelectedSceneButton.Visibility = _focusedSceneId is null && selectedScene is not null ? Visibility.Visible : Visibility.Collapsed;
        OpenFlowSlideButton.Visibility = selectedSlide is not null ? Visibility.Visible : Visibility.Collapsed;
        if (selectedSlide is null && _focusedSceneId is not null)
            FlowRoutePanel.Children.Add(Hint("Select a slide to highlight only its connections. Scene destinations open the scene without assuming an entry slide."));
        FlowRoutePanel.Children.Add(RouteSectionHeading("Outgoing routes"));
        if (outgoing.Length == 0) FlowRoutePanel.Children.Add(Hint("No outgoing navigation triggers are stored for this selection."));
        foreach (var link in outgoing) FlowRoutePanel.Children.Add(RouteCard(link));
        FlowRoutePanel.Children.Add(RouteSectionHeading("Incoming routes"));
        if (incoming.Length == 0) FlowRoutePanel.Children.Add(Hint("No incoming stored routes were found."));
        foreach (var group in incoming.GroupBy(link => SceneOfSlide(link.SourceSlideId)?.Name ?? "Unknown scene"))
        {
            var cards = new StackPanel(); foreach (var link in group) cards.Children.Add(RouteCard(link));
            FlowRoutePanel.Children.Add(new Expander { Header = $"{group.Key} | {Counted.Of(group.Count(), "route", "routes")}", Content = cards, IsExpanded = incoming.Length <= 3, Margin = new Thickness(0, 3, 0, 7), FontSize = 11 });
        }
    }

    private static TextBlock RouteSectionHeading(string title) => new() { Text = title, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 8) };
    private Button RouteCard(StoryNavigationLink link)
    {
        var source = SourceLabel(link); var destination = DestinationLabel(link);
        var canNavigate = link.Kind == "Scene" ? FlowScene(link.TargetReference) is not null : FlowSlide(link.TargetSlideId) is not null;
        var explanation = link.IsElseBranch ? "Otherwise (parent condition not met)" : link.HasConditions ? "Conditional (not evaluated)" : "No condition stored";
        if (link.ConditionSummary.Length > 0) explanation = link.ConditionSummary;
        if (link.IsTargetInferred) explanation += " | scene-order candidate";
        var content = new StackPanel { Children = {
            new TextBlock { Text = source, FontSize = 10, Foreground = Muted, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = destination, FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 5) },
            new TextBlock { Text = (string.IsNullOrWhiteSpace(link.Event) ? link.IsElseBranch ? "Parent event" : "Stored event" : link.Event) + " | " + explanation, FontSize = 10, Foreground = link.HasConditions ? new SolidColorBrush(Color.FromRgb(154, 100, 33)) : Muted, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = canNavigate ? link.Kind == "Scene" ? "Explore scene >" : link.IsTargetInferred ? "Inspect Next candidate >" : "Open destination >" : "Destination cannot be resolved", FontSize = 10, Foreground = Teal, Margin = new Thickness(0, 6, 0, 0) }
        } };
        var button = new Button { Content = content, Tag = new FlowRouteCardTag(link, source, destination, canNavigate), Cursor = canNavigate ? Cursors.Hand : Cursors.Arrow,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 8), Background = Brushes.White, ToolTip = link.Summary };
        AutomationProperties.SetName(button, source + " to " + destination);
        button.Click += (_, _) => ActivateFlowRoute(link);
        return button;
    }
}
