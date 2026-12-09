using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using TramaRamo.Core;

namespace TramaRamo.Desktop;

// The cross-platform interface: open a course read-only, show its scenes and slides, and draw the chosen slide on a
// read-only stage (step 2). Opening and viewing never write to the course file.
public sealed class MainWindow : Window
{
    private readonly TreeView _slides = new();
    private readonly StackPanel _details = new() { Spacing = 6, Margin = new Thickness(20) };
    private readonly TextBlock _status = new() { Margin = new Thickness(12, 6), TextWrapping = TextWrapping.Wrap };
    private readonly Button _open = new() { Content = "Open course…" };
    private readonly Button _captions = new() { Content = "Caption tracks…", IsEnabled = false };
    private readonly SlideStage _stage = new();
    private readonly ScrollViewer _stageScroll = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, IsVisible = false };
    private readonly ScaleTransform _stageScale = new(1, 1);
    private readonly ComboBox _layers = new() { MinWidth = 180 };
    private readonly Button _fit = new() { Content = "Fit" }, _actualSize = new() { Content = "100%" }, _zoomOut = new() { Content = "−" }, _zoomIn = new() { Content = "+" };
    private readonly TextBlock _zoomText = new() { VerticalAlignment = VerticalAlignment.Center, MinWidth = 44, Foreground = Palette.Forest };
    private readonly TextBlock _imageNote = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Moss, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _stageBar = new() { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(12, 8), IsVisible = false };
    private StoryProject? _project;
    private StorySlide? _slide;
    private string _layerId = "";
    private bool _dialogOpen, _fitView = true, _fillingLayers;
    private double _zoom = 1;

    // Pictures decoded for the stage, shared by every slide of the open course. As on the WPF stage (security review
    // T-M2 and N1), the decoded pictures of one session share a memory budget; past it a placeholder shows.
    private const long MaxCachedImageBytes = 512L * 1024 * 1024;
    private readonly Dictionary<string, PreviewImage> _images = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _imageLoadGate = new(1, 1);
    private long _cachedImageBytes, _imageLoadSerial;
    private Task _imagesReady = Task.CompletedTask;

    // Test seams, like the WPF app's dialog seams: tests replace the file picker, or how a dialog is shown.
    // A dialog seam receives the real dialog, already owned by this window, and returns its answer
    // (docs/avalonia-dialog-pattern.md). Production shows it modally.
    internal Func<Task<string?>> _pickStoryFile;
    internal Func<CaptionTracksDialog, Task<bool>> _showCaptionTracksDialog;

    public MainWindow()
    {
        Title = "TramaRamo";
        Width = 1100; Height = 720; MinWidth = 640; MinHeight = 420;
        Background = Palette.Cream;
        _pickStoryFile = PickStoryFileAsync;
        _showCaptionTracksDialog = dialog => dialog.ShowModalAsync(this);

        var heading = new TextBlock { Text = "TramaRamo", FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = Palette.Cream, VerticalAlignment = VerticalAlignment.Center };
        var preview = new TextBlock { Text = "Cross-platform preview  |  read-only", Foreground = Palette.Sand, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        _open.Click += async (_, _) => await OpenAsync();
        AutomationProperties.SetHelpText(_open, "Choose a Storyline .story course to view. The course is not changed.");
        _captions.Click += async (_, _) => await InspectCaptionTracksAsync();
        AutomationProperties.SetHelpText(_captions, "View the caption cue tracks stored in the open course.");
        var header = new DockPanel { Background = Palette.Forest, Height = 52, LastChildFill = false };
        var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 0) };
        title.Children.Add(heading); title.Children.Add(preview);
        DockPanel.SetDock(title, Dock.Left); DockPanel.SetDock(_open, Dock.Right); DockPanel.SetDock(_captions, Dock.Right);
        _open.Margin = new Thickness(0, 0, 16, 0); _open.VerticalAlignment = VerticalAlignment.Center;
        _captions.Margin = new Thickness(0, 0, 8, 0); _captions.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(title); header.Children.Add(_open); header.Children.Add(_captions);

        // Status messages are announced by screen readers without moving focus.
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        AutomationProperties.SetHelpText(_status, "Status");
        var statusBar = new Border { Background = Palette.Sand, Child = _status };

        AutomationProperties.SetName(_slides, "Scenes and slides");
        _slides.SelectionChanged += (_, _) => ShowSelection();
        var left = new Border { Background = Brushes.White, BorderBrush = Palette.Sand, BorderThickness = new Thickness(0, 0, 1, 0), Child = _slides };

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("320,4,*") };
        var splitter = new GridSplitter { Background = Palette.Sand, ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(left, 0); Grid.SetColumn(splitter, 1);
        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        BuildStage(right);
        var detailScroll = new ScrollViewer { Content = _details, MaxHeight = 190 };
        Grid.SetRow(detailScroll, 2); right.Children.Add(detailScroll);
        Grid.SetColumn(right, 2);
        body.Children.Add(left); body.Children.Add(splitter); body.Children.Add(right);

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top); DockPanel.SetDock(statusBar, Dock.Bottom);
        root.Children.Add(header); root.Children.Add(statusBar); root.Children.Add(body);
        Content = root;

        // Ctrl+O on Windows, Cmd+O on the Mac.
        var command = Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;
        KeyDown += async (_, e) => { if (e.Key == Key.O && e.KeyModifiers == command) { e.Handled = true; await OpenAsync(); } };

        ShowPlaceholder();
        SetStatus("Open a Storyline course to view its scenes and slides.");
    }

    internal StoryProject? Project => _project;
    internal string StatusText => _status.Text ?? "";
    internal IReadOnlyList<TreeViewItem> SceneItems => (_slides.ItemsSource as IReadOnlyList<TreeViewItem>) ?? [];
    internal void SelectTreeItem(TreeViewItem item) => _slides.SelectedItem = item;
    internal IReadOnlyList<string> DetailLines => _details.Children.OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
    internal Button OpenButton => _open;
    internal Button CaptionTracksButton => _captions;
    internal bool IsDialogOpen => _dialogOpen;
    internal SlideStage Stage => _stage;
    internal bool IsStageShown => _stageScroll.IsVisible;
    internal ComboBox LayerSelector => _layers;
    internal string LayerId => _layerId;
    internal double Zoom => _zoom;
    internal bool IsFitView => _fitView;
    internal Button FitButton => _fit;
    internal Button ActualSizeButton => _actualSize;
    internal Button ZoomInButton => _zoomIn;
    internal Button ZoomOutButton => _zoomOut;
    internal string ImageNote => _imageNote.Text ?? "";
    internal Task ImagesReady => _imagesReady;
    internal IReadOnlyDictionary<string, PreviewImage> Images => _images;

    private void BuildStage(Grid right)
    {
        var layerLabel = new TextBlock { Text = "Layer", VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Forest };
        AutomationProperties.SetName(_layers, "Layer shown on the stage");
        _layers.SelectionChanged += (_, _) => LayerChanged();
        AutomationProperties.SetName(_zoomOut, "Zoom out"); AutomationProperties.SetName(_zoomIn, "Zoom in");
        AutomationProperties.SetHelpText(_fit, "Fit the slide to the window."); AutomationProperties.SetHelpText(_actualSize, "Show the slide at its actual size.");
        _fit.Click += (_, _) => FitStage();
        _actualSize.Click += (_, _) => SetZoom(1);
        _zoomOut.Click += (_, _) => SetZoom(_zoom / 1.2);
        _zoomIn.Click += (_, _) => SetZoom(_zoom * 1.2);
        foreach (var control in new Control[] { layerLabel, _layers, _fit, _actualSize, _zoomOut, _zoomIn, _zoomText, _imageNote }) _stageBar.Children.Add(control);
        _stageBar.Children[2].Margin = new Thickness(12, 0, 0, 0);
        Grid.SetRow(_stageBar, 0); right.Children.Add(_stageBar);

        // The zoom applies to the slide and its border; the zoomed slide sits centered when it is smaller than the view.
        var surface = new Border { Child = _stage, BorderBrush = Palette.Sand, BorderThickness = new Thickness(1) };
        _stageScroll.Content = new LayoutTransformControl
        {
            LayoutTransform = _stageScale, Child = surface, Margin = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        _stageScroll.Background = Palette.Cream;
        _stageScroll.SizeChanged += (_, _) => { if (_fitView && _slide != null) FitStage(); };
        AutomationProperties.SetName(_stageScroll, "Slide");
        Grid.SetRow(_stageScroll, 1); right.Children.Add(_stageScroll);
    }

    private async Task<string?> PickStoryFileAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a Storyline course",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Storyline course") { Patterns = ["*.story"] }]
        });
        return files.Count == 1 ? files[0].TryGetLocalPath() : null;
    }

    internal async Task OpenAsync()
    {
        var path = await _pickStoryFile();
        if (string.IsNullOrEmpty(path)) return;
        await OpenPathAsync(path);
    }

    internal async Task OpenPathAsync(string path)
    {
        _open.IsEnabled = false; _captions.IsEnabled = false;
        SetStatus("Opening " + Path.GetFileName(path) + "…");
        try
        {
            var project = await Task.Run(() => StoryProject.Open(path));
            ClearImages();
            _project = project; _slide = null;
            Title = project.Title + " - TramaRamo";
            FillTree(project);
            var warnings = project.Warnings.Count == 0 ? "" : $" {Counted(project.Warnings.Count, "warning")}.";
            SetStatus($"Opened {project.Title}: {Counted(project.Scenes.Count, "scene")}, {Counted(project.Slides.Count, "slide")}.{warnings}");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException or NotSupportedException)
        {
            SetStatus("Couldn't open " + Path.GetFileName(path) + ": " + ex.Message);
        }
        finally { _open.IsEnabled = true; _captions.IsEnabled = _project != null; }
    }

    // Shows one dialog at a time through its seam, then returns keyboard focus to the control that opened it.
    // Returns default(TResult) without showing anything if another dialog is already open.
    internal async Task<TResult?> RunDialogAsync<TDialog, TResult>(TDialog dialog, Func<TDialog, Task<TResult?>> show, Control? returnFocusTo)
        where TDialog : TramaDialog<TResult>
    {
        if (_dialogOpen) return default;
        _dialogOpen = true;
        try { return await show(dialog); }
        finally
        {
            _dialogOpen = false;
            if (returnFocusTo is { IsEffectivelyEnabled: true }) returnFocusTo.Focus(NavigationMethod.Tab);
        }
    }

    internal async Task InspectCaptionTracksAsync()
    {
        if (_dialogOpen || _project is not { } project) return;
        IReadOnlyList<StoryCaptionCueTrackInventory> tracks;
        try { tracks = await Task.Run(project.GetCaptionCueTrackInventory); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException or NotSupportedException)
        {
            SetStatus("Couldn't read the caption tracks: " + ex.Message);
            return;
        }
        await RunDialogAsync<CaptionTracksDialog, bool>(new CaptionTracksDialog(tracks), _showCaptionTracksDialog, _captions);
    }

    private void FillTree(StoryProject project)
    {
        var scenes = new List<TreeViewItem>();
        foreach (var scene in project.Scenes)
        {
            var sceneItem = new TreeViewItem { Header = scene.IsQuestionBank ? scene.Name + " (question bank)" : scene.Name, Tag = scene, IsExpanded = true };
            foreach (var slide in scene.Slides)
                sceneItem.Items.Add(new TreeViewItem { Header = slide.ToString(), Tag = slide });
            scenes.Add(sceneItem);
        }
        _slides.ItemsSource = scenes;
        ShowPlaceholder();
    }

    private void ShowSelection()
    {
        switch ((_slides.SelectedItem as TreeViewItem)?.Tag)
        {
            case StorySlide slide: ShowSlide(slide); break;
            case StoryScene scene:
                _details.Children.Clear();
                AddHeading(scene.Name);
                AddLine(scene.IsQuestionBank ? "Question bank" : "Scene", Counted(scene.Slides.Count, "slide"));
                break;
            default: ShowPlaceholder(); break;
        }
        if ((_slides.SelectedItem as TreeViewItem)?.Tag is not StorySlide) HideStage();
    }

    private void ShowSlide(StorySlide slide)
    {
        _details.Children.Clear();
        AddHeading(slide.Name);
        AddLine("Scene", slide.SceneName);
        if (_project != null) AddLine("Slide size", $"{_project.CanvasWidth:0} × {_project.CanvasHeight:0}");
        AddLine("Objects", slide.Objects.Count.ToString());
        AddLine("Layers", slide.Layers.Count.ToString());
        AddLine("Triggers", slide.Triggers.Count.ToString());
        AddLine("Background", slide.BackgroundColor);
        AddLine("In the player menu", slide.IsHiddenFromMenu ? "Hidden" : "Shown");
        AddLine("Notes", string.IsNullOrWhiteSpace(slide.Notes) ? "None" : slide.Notes);
        ShowStage(slide);
    }

    private void ShowStage(StorySlide slide)
    {
        if (_project is null) return;
        _slide = slide; _layerId = "";
        _fillingLayers = true;
        try
        {
            _layers.ItemsSource = new[] { "Base layer" }.Concat(slide.Layers.Select(layer => string.IsNullOrWhiteSpace(layer.Name) ? "Untitled layer" : layer.Name)).ToList();
            _layers.SelectedIndex = 0;
            _layers.IsEnabled = slide.Layers.Count > 0;
        }
        finally { _fillingLayers = false; }
        _stageBar.IsVisible = _stageScroll.IsVisible = true;
        RenderStage();
        if (_fitView) FitStage(); else SetZoom(_zoom);
        _imagesReady = PrepareImagesAsync();
    }

    private void HideStage()
    {
        _slide = null; _layerId = "";
        _stage.Children.Clear();
        _stageBar.IsVisible = _stageScroll.IsVisible = false;
    }

    private void LayerChanged()
    {
        if (_fillingLayers || _slide is null || _layers.SelectedIndex < 0) return;
        _layerId = _layers.SelectedIndex == 0 ? "" : _slide.Layers[_layers.SelectedIndex - 1].Id;
        RenderStage();
        _imagesReady = PrepareImagesAsync();
    }

    private void RenderStage()
    {
        if (_project is null || _slide is null) return;
        _stage.Render(_project, _slide, _layerId, part => _images.TryGetValue(part, out var image) ? image : null);
    }

    private void FitStage()
    {
        if (_slide is null) return;
        double width = _stageScroll.Bounds.Width, height = _stageScroll.Bounds.Height;
        if (width <= 50 || height <= 50) { _fitView = true; SetZoom(1, fit: true); return; }
        SetZoom(Math.Min((width - 52) / (_stage.Width + 2), (height - 52) / (_stage.Height + 2)), fit: true);
    }

    private void SetZoom(double scale, bool fit = false)
    {
        if (!double.IsFinite(scale) || scale <= 0) return;
        _fitView = fit; _zoom = Math.Clamp(scale, .05, 4);
        _stageScale.ScaleX = _stageScale.ScaleY = _zoom;
        _zoomText.Text = $"{_zoom * 100:0}%";
        _fit.FontWeight = fit ? FontWeight.Bold : FontWeight.Normal;
    }

    // Decodes the pictures the shown slide and layer need, one at a time off the interface thread, then draws the
    // stage again. A newer slide or a newly opened course supersedes an older request.
    private async Task PrepareImagesAsync()
    {
        if (_project is null || _slide is null) return;
        var project = _project; var slide = _slide; var serial = ++_imageLoadSerial;
        var parts = SlideStage.PictureParts(slide, _layerId).ToArray();
        if (parts.All(_images.ContainsKey)) { _imageNote.Text = ImageSummary(parts); return; }
        _imageNote.Text = "Loading pictures…";
        await _imageLoadGate.WaitAsync();
        try
        {
            if (!ReferenceEquals(_project, project)) return;
            var missing = parts.Where(part => !_images.ContainsKey(part)).ToArray();
            var remaining = Math.Max(0, MaxCachedImageBytes - _cachedImageBytes);
            var loaded = await Task.Run(() =>
            {
                var result = new List<(string Part, PreviewImage Image)>(); long used = 0;
                foreach (var part in missing)
                {
                    PreviewImage image;
                    if (used >= remaining) image = new(null, PreviewImage.OverBudget);
                    else
                    {
                        try { image = PreviewImages.Decode(project.GetMediaBytes(part), project.MediaPartName(part) ?? part); }
                        catch (Exception) { image = new(null, PreviewImage.Unavailable); }
                        if (used + image.Bytes > remaining) { image.Bitmap?.Dispose(); image = new(null, PreviewImage.OverBudget); }
                        else used += image.Bytes;
                    }
                    result.Add((part, image));
                }
                return result;
            });
            if (!ReferenceEquals(_project, project)) { foreach (var entry in loaded) entry.Image.Bitmap?.Dispose(); return; }
            foreach (var (part, decoded) in loaded)
            {
                var image = decoded;
                if (_cachedImageBytes + image.Bytes > MaxCachedImageBytes) { image.Bitmap?.Dispose(); image = new(null, PreviewImage.OverBudget); }
                _cachedImageBytes += image.Bytes;
                _images[part] = image;
            }
            if (serial == _imageLoadSerial && ReferenceEquals(_slide, slide))
            {
                RenderStage();
                _imageNote.Text = ImageSummary(SlideStage.PictureParts(slide, _layerId));
            }
        }
        catch (Exception) { if (serial == _imageLoadSerial) _imageNote.Text = "Pictures couldn't be shown for this slide."; }
        finally { _imageLoadGate.Release(); }
    }

    private string ImageSummary(IEnumerable<string> parts)
    {
        var shown = parts.Select(part => _images.TryGetValue(part, out var image) ? image : null).ToList();
        var missing = shown.Count(image => image?.Bitmap is null);
        return missing == 0 ? "" : $"{Counted(missing, "picture")} shown as a placeholder.";
    }

    private void ClearImages()
    {
        // Take the pictures off the stage before releasing them.
        _imageLoadSerial++;
        HideStage();
        foreach (var image in _images.Values) image.Bitmap?.Dispose();
        _images.Clear(); _cachedImageBytes = 0;
    }

    private void ShowPlaceholder()
    {
        _details.Children.Clear();
        AddLine("", _project == null ? "No course is open." : "Choose a scene or slide on the left.");
    }

    private void AddHeading(string text) =>
        _details.Children.Add(new TextBlock { Text = text, FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Palette.Forest, TextWrapping = TextWrapping.Wrap });

    private void AddLine(string label, string value)
    {
        var row = new SelectableTextBlock { Text = label.Length == 0 ? value : label + ": " + value, TextWrapping = TextWrapping.Wrap, Foreground = Palette.Forest };
        _details.Children.Add(row);
    }

    private void SetStatus(string message)
    {
        _status.Text = message;
        // Raise the live-region event so VoiceOver, Narrator and NVDA read the new message.
        Dispatcher.UIThread.Post(() =>
            ControlAutomationPeer.CreatePeerForElement(_status)?.RaisePropertyChangedEvent(
                AutomationElementIdentifiers.NameProperty, null, message), DispatcherPriority.Background);
    }

    private static string Counted(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";
}
