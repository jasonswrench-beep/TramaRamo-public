using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class SlideCreationDialog : Window
{
    private readonly StoryProject _project;
    private readonly bool _newScene;
    private readonly string? _currentPart;
    public ComboBox SceneInput { get; } = new() { DisplayMemberPath = "Name" };
    public TextBox SceneNameInput { get; } = new() { Text = "New scene" };
    public TextBox SlideNameInput { get; } = new() { Text = "Untitled slide" };
    public ComboBox LayoutInput { get; } = new() { DisplayMemberPath = "DisplayName" };
    public ComboBox PositionInput { get; } = new();
    public TextBlock ValidationText { get; } = new LiveTextBlock() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Firebrick, Margin = new Thickness(0, 12, 0, 6) };
    public Button CreateButton { get; } = new() { Padding = new Thickness(14, 8, 14, 8), IsDefault = true };
    public bool IsCreated { get; private set; }
    public StorySlide? CreatedSlide { get; private set; }

    public SlideCreationDialog(StoryProject project, bool newScene, string? sceneId, string? currentPart)
    {
        _project = project; _newScene = newScene; _currentPart = currentPart;
        Title = newScene ? "New scene" : "New blank slide"; Width = 530; Height = 560; MinWidth = 480; MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        AutomationProperties.SetName(SceneInput, "Destination scene"); AutomationProperties.SetName(SceneNameInput, "Scene name");
        AutomationProperties.SetName(SlideNameInput, "Slide name"); AutomationProperties.SetName(LayoutInput, "Blank layout"); AutomationProperties.SetName(PositionInput, "Slide position");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = newScene ? "Create a scene" : "Add a blank slide", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = newScene ? "Your scene starts with one new blank slide. Undo removes both together." : "Add a new blank slide, then create its text and shapes in Properties.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 16) });
        void Field(string label, UIElement input) { body.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 5) }); body.Children.Add(input); }
        if (newScene) Field("Scene name", SceneNameInput); else Field("Destination scene", SceneInput);
        Field("Slide name", SlideNameInput); Field("Blank layout", LayoutInput);
        if (!newScene) Field("Insert slide", PositionInput);
        body.Children.Add(new TextBlock { Text = "The slide starts with a white background and no objects or navigation actions.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 13, 0, 0) });
        body.Children.Add(ValidationText);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 8, 14, 8), IsCancel = true, Margin = new Thickness(0, 0, 10, 0) };
        cancel.Click += (_, _) => { if (IsVisible) Close(); }; row.Children.Add(cancel);
        CreateButton.Content = newScene ? "Create scene" : "Add slide"; CreateButton.Click += (_, _) => TryCreate(); row.Children.Add(CreateButton); body.Children.Add(row);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var scenes = project.Scenes.Where(s => project.CanOrganizeScene(s)).ToArray(); SceneInput.ItemsSource = scenes;
        SceneInput.SelectedItem = scenes.FirstOrDefault(s => s.Id == sceneId) ?? scenes.FirstOrDefault();
        LayoutInput.ItemsSource = project.GetBlankSlideLayouts(); LayoutInput.SelectedIndex = LayoutInput.Items.Count > 0 ? 0 : -1;
        SceneInput.SelectionChanged += (_, _) => UpdatePosition(); UpdatePosition();
        if (LayoutInput.Items.Count == 0 || !newScene && scenes.Length == 0)
        {
            CreateButton.IsEnabled = false;
            ValidationText.Text = LayoutInput.Items.Count == 0 ? "This project needs a supported empty content layout before adding a blank slide." : "Choose a regular scene before adding a slide.";
        }
    }

    private void UpdatePosition()
    {
        var scene = SceneInput.SelectedItem as StoryScene;
        var current = scene?.Slides.Any(s => s.PartName == _currentPart) == true;
        PositionInput.ItemsSource = current ? new[] { "End of scene", "Before current slide", "After current slide" } : new[] { "End of scene" };
        PositionInput.SelectedIndex = current ? 2 : 0;
    }

    public bool TryCreate()
    {
        if (IsCreated) return true;
        try
        {
            if (LayoutInput.SelectedItem is not StoryBlankSlideLayout layout) throw new InvalidOperationException("Choose a blank layout.");
            var scene = SceneInput.SelectedItem as StoryScene;
            var index = -1;
            if (!_newScene && PositionInput.SelectedIndex > 0)
            {
                var currentIndex = scene?.Slides.ToList().FindIndex(s => s.PartName == _currentPart) ?? -1;
                if (currentIndex < 0) throw new InvalidOperationException("The current slide is no longer in this scene. Choose a destination again.");
                index = currentIndex + (PositionInput.SelectedIndex == 2 ? 1 : 0);
            }
            var options = new StoryBlankSlideOptions { Name = SlideNameInput.Text, LayoutId = layout.Id, Index = index };
            CreatedSlide = _newScene ? _project.CreateScene(SceneNameInput.Text, options).Slides.Single()
                : _project.CreateBlankSlide(scene ?? throw new InvalidOperationException("Choose a destination scene."), options);
            IsCreated = true;
            if (IsVisible) { DialogResult = true; }
            return true;
        }
        catch (Exception error) { ValidationText.Text = error.Message; return false; }
    }
}
