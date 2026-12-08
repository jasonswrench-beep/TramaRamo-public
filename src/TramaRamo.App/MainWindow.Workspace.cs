using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private bool _storyView = true, _syncingWorkspace;
    private double _navigationWidth = 195;
    private double _mapZoom = .8;
    private StoryProject? _thumbnailProject;
    private readonly Dictionary<string, BitmapSource?> _thumbnails = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Border> _mapCards = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _slideNumbers = new(StringComparer.Ordinal);

    private void StoryView_Click(object sender, RoutedEventArgs e) => SetWorkspaceMode(true);
    private void SlideView_Click(object sender, RoutedEventArgs e)
    {
        if (_slide is not null) SetWorkspaceMode(false);
    }

    private void SetWorkspaceMode(bool storyView)
    {
        if (NavigationColumn is null) return;
        if (!_storyView && NavigationColumn.ActualWidth > 50) _navigationWidth = NavigationColumn.ActualWidth;
        var enteringMap = storyView && !_storyView;
        if (enteringMap) RememberSlideTabView();
        _storyView = storyView;
        if (enteringMap) AdoptEditorSelectionForMap();
        if (!storyView && _slide != null) TrackOpenSlideTab(_slide.PartName);
        NavigationColumn.Width = new GridLength(storyView ? 0 : _navigationWidth);
        NavigationSplitColumn.Width = new GridLength(storyView ? 0 : 4);
        NavigationPane.Visibility = NavigationSplitter.Visibility = storyView ? Visibility.Collapsed : Visibility.Visible;
        StoryOverview.Visibility = storyView ? Visibility.Visible : Visibility.Collapsed;
        SlideEditor.Visibility = storyView ? Visibility.Collapsed : Visibility.Visible;
        StoryPropertiesPane.Visibility = Visibility.Collapsed;
        TriggerInspectorPane.Visibility = storyView ? Visibility.Collapsed : Visibility.Visible;
        FlowRoutesPane.Visibility = storyView ? Visibility.Visible : Visibility.Collapsed;
        InspectorLowerRow.Height = new GridLength(storyView ? 0 : 220);
        InspectorSplitterRow.Height = new GridLength(storyView ? 0 : 4);
        SlideLayersPane.Visibility = storyView ? Visibility.Collapsed : Visibility.Visible;
        StoryViewTab.Background = storyView ? Brushes.White : Brushes.Transparent;
        StoryViewTab.Foreground = storyView ? Teal : Ink;
        SlideViewTab.Background = storyView ? Brushes.Transparent : Brushes.White;
        SlideViewTab.Foreground = storyView ? Ink : Teal;
        WorkspaceHint.Text = storyView ? "Scene flow and slide focus" : "Slide workspace";
        if (storyView && _project is not null) RenderStoryMap();
        if (storyView) InspectorTabs.SelectedItem = SlideInspectorTab;
        SyncWorkspaceSelection();
        if (storyView && _slide is not null && _mapCards.TryGetValue(_slide.PartName, out var card))
            Dispatcher.BeginInvoke(new Action(() => card.BringIntoView()), DispatcherPriority.Loaded);
        if (!storyView && _fitView) Dispatcher.BeginInvoke(new Action(FitStage), DispatcherPriority.Loaded);
        RefreshObjectStructureControls();
    }

    private void RefreshWorkspaceNavigation(string? selectedPart)
    {
        if (_project is null) return;
        if (!ReferenceEquals(_thumbnailProject, _project))
        {
            _thumbnailProject = _project; _thumbnails.Clear();
            InitializeFlowWorkspace();
            SetMapZoom(1);
        }
        _slideNumbers.Clear();
        var sceneIndex = 0;
        foreach (var scene in _project.Scenes)
        {
            if (!scene.IsQuestionBank) sceneIndex++;
            for (var i = 0; i < scene.Slides.Count; i++)
                _slideNumbers[scene.Slides[i].PartName] = scene.IsQuestionBank ? $"Q{i + 1}" : $"{sceneIndex}.{i + 1}";
        }
        _syncingWorkspace = true;
        try
        {
            var selectedSceneId = SceneCombo.SelectedItem is StoryScene old ? old.Id : null;
            SceneCombo.ItemsSource = _project.Scenes.Where(s => s.Slides.Count > 0).ToArray();
            SceneCombo.SelectedItem = _project.Scenes.FirstOrDefault(s => s.Id == selectedSceneId)
                ?? _project.Scenes.FirstOrDefault(s => s.Slides.Any(x => x.PartName == selectedPart))
                ?? _project.Scenes.FirstOrDefault(s => s.Slides.Count > 0);
            foreach (var pair in _slideItems)
            {
                if (pair.Value.Tag is not StorySlide slide) continue;
                pair.Value.Header = ThumbnailCaption(slide, 135, small: true);
                pair.Value.Padding = new Thickness(2, 5, 2, 8);
            }
            FilterSceneStrip();
            RenderStoryMap();
        }
        finally { _syncingWorkspace = false; }
        SyncWorkspaceSelection();
    }

    private string SlideNumber(StorySlide slide) => _slideNumbers.TryGetValue(slide.PartName, out var number) ? number : slide.Index.ToString();

    private BitmapSource? Thumbnail(StorySlide slide)
    {
        if (_project is null) return null;
        if (_thumbnails.TryGetValue(slide.PartName, out var cached)) return cached;
        var image = Bitmap(_project.GetSlideThumbnail(slide));
        _thumbnails[slide.PartName] = image;
        return image;
    }

    private FrameworkElement ThumbnailCaption(StorySlide slide, double width, bool small)
    {
        var panel = new StackPanel { Width = width };
        var ratio = _project is null || _project.CanvasWidth <= 0 ? .5625 : Math.Clamp(_project.CanvasHeight / _project.CanvasWidth, .35, 1.5);
        var thumbnail = new Grid { Width = width, Height = width * ratio, Background = Brushes.White };
        if (Thumbnail(slide) is BitmapSource image)
            thumbnail.Children.Add(new Image { Source = image, Stretch = Stretch.Uniform });
        else thumbnail.Children.Add(new TextBlock { Text = "No stored preview", FontSize = 10, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center });
        panel.Children.Add(new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(209, 201, 184)), BorderThickness = new Thickness(1), Child = thumbnail });
        panel.Children.Add(new TextBlock { Text = $"{SlideNumber(slide)}  {DisplaySlideName(slide)}{(slide.IsChanged ? " *" : "")}", FontSize = small ? 10 : 11,
            TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = small ? 29 : 32, Margin = new Thickness(0, 5, 0, 0), Foreground = Ink });
        return panel;
    }

    private void RenderStoryMap() => RenderFlowMap();

    private void SelectMapSlide(string part, bool open)
    {
        QueueNavigation(() =>
        {
            if (_slide?.PartName != part)
            {
                if (!ResolveDrafts()) { RestoreSelectionVisuals(); return; }
                var slide = _project?.Slides.FirstOrDefault(s => s.PartName == part);
                if (slide is null) return;
                SetSlide(slide, "", "", 0); RestoreSelectionVisuals();
            }
            SelectFlowSlideForMap(_slide);
            if (open) OpenFocusedSlideTab(part);
            else { RenderStoryMap(); InspectorTabs.SelectedItem = SlideInspectorTab; }
        });
    }

    private void SyncWorkspaceSelection()
    {
        if (SlideViewTab is null || _syncingWorkspace) return;
        _syncingWorkspace = true;
        try
        {
            SlideViewTab.Content = _slide is null ? "Slide view" : $"{SlideNumber(_slide)}  {Shorten(DisplaySlideName(_slide), 36)}";
            SlideHeading.Text = _storyView ? FlowWorkspaceHeading() : _slide is null ? "Slide workspace" : $"{SlideNumber(_slide)}  {DisplaySlideName(_slide)}";
            foreach (var pair in _mapCards) pair.Value.BorderBrush = pair.Key == (_storyView ? FlowSlide(_selectedFlowSlideId)?.PartName : _slide?.PartName) ? Teal : new SolidColorBrush(Color.FromRgb(211, 203, 185));
            var layers = LayerCombo.Items.Cast<LayerChoice>().Reverse().ToArray();
            LayerList.ItemsSource = layers;
            LayerList.SelectedItem = layers.FirstOrDefault(x => x.Id == _layerId);
            if (_slide is not null)
            {
                MapSlideTitle.Text = $"{SlideNumber(_slide)}  {DisplaySlideName(_slide)}";
                MapSlideDetails.Text = $"{_slide.SceneName}\n{Counted.Of(_slide.Objects.Count, "object", "objects")} | {Counted.Of(_slide.Layers.Count, "layer", "layers")}\n{_slide.Triggers.Count:N0} slide triggers";
                var scene = _project?.Scenes.FirstOrDefault(x => x.Slides.Any(s => s.PartName == _slide.PartName));
                if (scene is not null && ((StoryScene?)SceneCombo.SelectedItem)?.Id != scene.Id)
                    SceneCombo.SelectedItem = scene;
            }
            FilterSceneStrip();
        }
        finally { _syncingWorkspace = false; }
        RefreshOpenSlideTabs();
        UpdateFlowSidebar();
    }

    private void Scene_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _syncingWorkspace) return;
        FilterSceneStrip();
    }
    private void FilterSceneStrip()
    {
        var selectedId = (SceneCombo.SelectedItem as StoryScene)?.Id;
        var search = SearchBox.Text.Trim().Length > 0;
        foreach (TreeViewItem scene in SlideTree.Items)
        {
            scene.Visibility = search || selectedId is null || Equals(scene.Tag, selectedId) ? Visibility.Visible : Visibility.Collapsed;
            scene.IsExpanded = true;
        }
    }

    private void LayerList_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _syncingWorkspace || LayerList.SelectedItem is not LayerChoice choice) return;
        LayerCombo.SelectedItem = LayerCombo.Items.Cast<LayerChoice>().FirstOrDefault(x => x.Id == choice.Id);
    }
    private void Variables_Click(object sender, RoutedEventArgs e) => InspectorTabs.SelectedItem = DataInspectorTab;

    private void RenderStateCards()
    {
        if (StateCards is null) return;
        StateCards.Children.Clear();
        StatesObjectHeading.Text = _object is null ? "Select an object to inspect its states" : $"States for {(_object.Name.Length > 0 ? _object.Name : _object.Kind)}";
        if (_object is null) return;
        foreach (var state in _object.StateNames.Prepend("Normal").Distinct(StringComparer.OrdinalIgnoreCase))
            StateCards.Children.Add(new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(211, 203, 185)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromRgb(246, 244, 238)), Padding = new Thickness(18, 13, 18, 13), Margin = new Thickness(0, 0, 9, 9), Child = new TextBlock { Text = state, FontSize = 12, Foreground = Ink } });
    }

    private void SetMapZoom(double scale)
    {
        if (_project is null || !double.IsFinite(scale)) return;
        _mapZoom = Math.Clamp(scale, .2, 2);
        MapScale.ScaleX = MapScale.ScaleY = _mapZoom;
        MapZoomText.Text = $"{_mapZoom * 100:0}%";
    }
    private void FitStoryMap()
    {
        if (_project is null || StoryMapScroll.ActualWidth <= 50) return;
        SetMapZoom(Math.Min(1, (StoryMapScroll.ActualWidth - 72) / Math.Max(1, StoryMapPanel.Width)));
        StoryMapScroll.ScrollToHorizontalOffset(0);
    }
    private void MapZoomIn_Click(object sender, RoutedEventArgs e) => SetMapZoom(_mapZoom * 1.2);
    private void MapZoomOut_Click(object sender, RoutedEventArgs e) => SetMapZoom(_mapZoom / 1.2);
    private void MapFit_Click(object sender, RoutedEventArgs e) => FitStoryMap();
    private void MapActualSize_Click(object sender, RoutedEventArgs e) => SetMapZoom(1);
    private void StoryMap_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        e.Handled = true; SetMapZoom(_mapZoom * (e.Delta > 0 ? 1.15 : 1 / 1.15));
    }
}
