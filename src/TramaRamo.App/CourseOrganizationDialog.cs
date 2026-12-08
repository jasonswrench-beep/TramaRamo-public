using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class CourseOrganizationDialog : Window
{
    private readonly StoryProject _project;
    private readonly Action _changed;
    private bool _refreshing;
    public ComboBox ScenePicker { get; } = new() { DisplayMemberPath = "Name", MinWidth = 300 };
    public TextBox SceneNameInput { get; } = new();
    public ListBox SlidesInput { get; } = new() { DisplayMemberPath = "Name", MinHeight = 130, MaxHeight = 230 };
    public ComboBox DestinationPicker { get; } = new() { DisplayMemberPath = "Name", MinWidth = 250 };
    public TextBox NewSceneNameInput { get; } = new() { Text = "New scene", MinWidth = 200 };
    public TextBlock NoticeText { get; } = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 8) };
    public Button RenameSceneButton { get; } = Command("Rename scene");
    public Button SceneEarlierButton { get; } = Command("Scene earlier");
    public Button SceneLaterButton { get; } = Command("Scene later");
    public Button StartingSceneButton { get; } = Command("Set starting scene");
    public Button DeleteSceneButton { get; } = Command("Delete empty scene");
    public Button SlideEarlierButton { get; } = Command("Slide earlier");
    public Button SlideLaterButton { get; } = Command("Slide later");
    public Button MoveSlideButton { get; } = Command("Move slide to scene");
    public Button SplitSceneButton { get; } = Command("New scene from slide");
    public Button DuplicateSlideButton { get; } = Command("Duplicate slide");
    public Button DeleteSlideButton { get; } = Command("Delete slide");
    public Button DuplicateSceneButton { get; } = Command("Duplicate scene");
    public Button DeleteSceneContentsButton { get; } = Command("Delete scene and slides");

    private StoryScene? SelectedScene => ScenePicker.SelectedItem as StoryScene;
    private StorySlide? SelectedSlide => SlidesInput.SelectedItem as StorySlide;

    public CourseOrganizationDialog(StoryProject project, string? sceneId, string? slidePart, Action changed)
    {
        _project = project; _changed = changed;
        Title = "Scenes and slides"; Width = 700; Height = 730; MinWidth = 620; MinHeight = 650;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        AutomationProperties.SetName(ScenePicker, "Scene");
        AutomationProperties.SetName(SceneNameInput, "Scene name");
        AutomationProperties.SetName(SlidesInput, "Slides in this scene");
        AutomationProperties.SetName(DestinationPicker, "Destination scene");
        AutomationProperties.SetName(NewSceneNameInput, "New scene name");
        var body = new StackPanel { Margin = new Thickness(22) };
        body.Children.Add(new TextBlock { Text = "Organize your course", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "Each change is one Undo action. Reordering slides can change the destination of Next and Previous navigation.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 15) });
        body.Children.Add(Label("Scene")); body.Children.Add(ScenePicker);
        body.Children.Add(Label("Scene name")); body.Children.Add(SceneNameInput);
        body.Children.Add(Row(RenameSceneButton, SceneEarlierButton, SceneLaterButton));
        body.Children.Add(Row(StartingSceneButton, DeleteSceneButton));
        body.Children.Add(Row(DuplicateSceneButton, DeleteSceneContentsButton));
        body.Children.Add(Label("Slides in this scene")); body.Children.Add(SlidesInput);
        body.Children.Add(Row(SlideEarlierButton, SlideLaterButton));
        body.Children.Add(Row(DuplicateSlideButton, DeleteSlideButton));
        body.Children.Add(Label("Destination scene")); body.Children.Add(Row(DestinationPicker, MoveSlideButton));
        body.Children.Add(Label("Create a scene using the selected slide")); body.Children.Add(Row(NewSceneNameInput, SplitSceneButton));
        body.Children.Add(NoticeText);
        var close = Command("Done"); close.IsCancel = true; close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Click += (_, _) => { if (IsVisible) Close(); }; body.Children.Add(close);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        ScenePicker.SelectionChanged += (_, _) => { if (!_refreshing) RefreshSlides(); };
        SlidesInput.SelectionChanged += (_, _) => { if (!_refreshing) UpdateButtons(); };
        DestinationPicker.SelectionChanged += (_, _) => { if (!_refreshing) UpdateButtons(); };
        RenameSceneButton.Click += (_, _) => Run(() => _project.RenameScene(RequiredScene(), SceneNameInput.Text));
        SceneEarlierButton.Click += (_, _) => ReorderScene(-1);
        SceneLaterButton.Click += (_, _) => ReorderScene(1);
        StartingSceneButton.Click += (_, _) => Run(() => _project.SetStartingScene(RequiredScene()));
        DeleteSceneButton.Click += (_, _) => Run(() => _project.DeleteEmptyScene(RequiredScene()));
        SlideEarlierButton.Click += (_, _) => ReorderSlide(-1);
        SlideLaterButton.Click += (_, _) => ReorderSlide(1);
        MoveSlideButton.Click += (_, _) =>
        {
            var target = DestinationPicker.SelectedItem as StoryScene;
            if (target != null) Run(() => _project.MoveSlide(RequiredSlide(), target), target.Id, SelectedSlide?.PartName);
        };
        SplitSceneButton.Click += (_, _) =>
        {
            var slide = SelectedSlide;
            Run(() => _project.CreateSceneFromSlide(RequiredSlide(), NewSceneNameInput.Text), selectMovedSlide: slide?.PartName);
        };
        DuplicateSlideButton.Click += (_, _) =>
        {
            StorySlide? added = null;
            Run(() => added = _project.DuplicateSlide(RequiredSlide()), selection: () => (null, added?.PartName));
        };
        DuplicateSceneButton.Click += (_, _) =>
        {
            StoryScene? added = null;
            Run(() => added = _project.DuplicateScene(RequiredScene()), selection: () => (added?.Id, added?.Slides.FirstOrDefault()?.PartName));
        };
        DeleteSlideButton.Click += (_, _) => Run(() => _project.DeleteSlide(RequiredSlide()));
        DeleteSceneContentsButton.Click += (_, _) => Run(() => _project.DeleteScene(RequiredScene()));
        Refresh(sceneId, slidePart);
    }

    private static Button Command(string text) => new() { Content = text, Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 5, 7, 2) };
    private static TextBlock Label(string text) => new() { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 11, 0, 5) };
    private static WrapPanel Row(params UIElement[] controls) { var row = new WrapPanel(); foreach (var control in controls) row.Children.Add(control); return row; }
    private StoryScene RequiredScene() => SelectedScene ?? throw new InvalidOperationException("Choose a scene.");
    private StorySlide RequiredSlide() => SelectedSlide ?? throw new InvalidOperationException("Choose a slide.");

    private void Run(Action action, string? targetSceneId = null, string? selectMovedSlide = null, Func<(string? SceneId, string? Part)>? selection = null)
    {
        var sceneId = SelectedScene?.Id; var part = SelectedSlide?.PartName;
        try
        {
            action();
            if (selection != null) { var chosen = selection(); targetSceneId = chosen.SceneId; selectMovedSlide = chosen.Part; }
            if (selectMovedSlide != null) targetSceneId = _project.Scenes.FirstOrDefault(s => s.Slides.Any(sl => sl.PartName == selectMovedSlide))?.Id;
            Refresh(targetSceneId ?? sceneId, selectMovedSlide ?? part);
            _changed();
            NoticeText.Foreground = new SolidColorBrush(Color.FromRgb(19, 110, 90));
            NoticeText.Text = "Change applied. Undo is available in the editor after closing this dialog.";
        }
        catch (Exception error)
        {
            NoticeText.Foreground = Brushes.Firebrick; NoticeText.Text = error.Message;
        }
    }

    private void ReorderScene(int offset)
    {
        if (SelectedScene is not StoryScene scene) return;
        var scenes = _project.Scenes.Where(s => !s.IsQuestionBank && s.Id != "unassigned").ToList();
        Run(() => _project.ReorderScene(scene, scenes.FindIndex(s => s.Id == scene.Id) + offset));
    }

    private void ReorderSlide(int offset)
    {
        if (SelectedSlide is not StorySlide slide || SelectedScene is not StoryScene scene) return;
        Run(() => _project.MoveSlide(slide, scene, scene.Slides.ToList().FindIndex(s => s.PartName == slide.PartName) + offset));
    }

    private void Refresh(string? sceneId, string? part)
    {
        _refreshing = true;
        try
        {
            var scenes = _project.Scenes.Where(s => _project.CanOrganizeScene(s)).ToArray();
            ScenePicker.ItemsSource = scenes;
            ScenePicker.SelectedItem = scenes.FirstOrDefault(s => s.Id == sceneId) ?? scenes.FirstOrDefault();
            DestinationPicker.ItemsSource = scenes;
        }
        finally { _refreshing = false; }
        RefreshSlides(part);
        if (ScenePicker.Items.Count == 0) NoticeText.Text = "This project's scene references are not yet mapped for organization.";
    }

    private void RefreshSlides(string? part = null)
    {
        _refreshing = true;
        try
        {
            var scene = SelectedScene;
            SceneNameInput.Text = scene?.Name ?? "";
            SlidesInput.ItemsSource = scene?.Slides;
            SlidesInput.SelectedItem = scene?.Slides.FirstOrDefault(s => s.PartName == part) ?? scene?.Slides.FirstOrDefault();
            DestinationPicker.SelectedItem = _project.Scenes.FirstOrDefault(s => s.Id != scene?.Id && DestinationPicker.Items.Contains(s));
        }
        finally { _refreshing = false; }
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var scene = SelectedScene; var slide = SelectedSlide; var scenes = ScenePicker.Items.Cast<StoryScene>().ToArray();
        var sceneIndex = Array.FindIndex(scenes, s => s.Id == scene?.Id);
        var slideIndex = scene?.Slides.ToList().FindIndex(s => s.PartName == slide?.PartName) ?? -1;
        RenameSceneButton.IsEnabled = SceneNameInput.IsEnabled = scene != null;
        SceneEarlierButton.IsEnabled = sceneIndex > 0; SceneLaterButton.IsEnabled = sceneIndex >= 0 && sceneIndex < scenes.Length - 1;
        StartingSceneButton.IsEnabled = scene?.Slides.Count > 0 && !scene.Id.Equals(_project.StartingSceneId, StringComparison.OrdinalIgnoreCase);
        DeleteSceneButton.IsEnabled = scene?.Slides.Count == 0 && scenes.Length > 1 && !scene.Id.Equals(_project.StartingSceneId, StringComparison.OrdinalIgnoreCase);
        SlideEarlierButton.IsEnabled = slideIndex > 0; SlideLaterButton.IsEnabled = slideIndex >= 0 && slideIndex < scene!.Slides.Count - 1;
        MoveSlideButton.IsEnabled = slide != null && DestinationPicker.SelectedItem is StoryScene destination && destination.Id != scene?.Id;
        SplitSceneButton.IsEnabled = slide != null;
        DuplicateSlideButton.IsEnabled = _project.CanDuplicateSlide(slide);
        DuplicateSlideButton.ToolTip = DuplicateSlideButton.IsEnabled ? "Create an independent content slide after this slide." : "Select a mapped content slide without triggers, layers, states or groups.";
        DeleteSlideButton.IsEnabled = _project.CanDeleteSlide(slide);
        DeleteSlideButton.ToolTip = DeleteSlideButton.IsEnabled ? "Remove this slide. Undo restores it with its content." : "Keep the starting scene usable and remove references to this slide before deleting it.";
        DuplicateSceneButton.IsEnabled = _project.CanDuplicateScene(scene);
        DuplicateSceneButton.ToolTip = DuplicateSceneButton.IsEnabled ? "Copy this scene and its supported slides as one Undo action." : "Every slide must support independent duplication.";
        DeleteSceneContentsButton.IsEnabled = scene?.Slides.Count > 0 && _project.CanDeleteScene(scene);
        DeleteSceneContentsButton.ToolTip = DeleteSceneContentsButton.IsEnabled ? "Remove this scene and its slides. Undo restores them together." : "Choose another starting scene and remove outside references first.";
    }
}
