using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class NewProjectDialog : Window
{
    public TextBox TitleInput { get; } = new() { Text = "Untitled course" };
    public TextBox AuthorInput { get; } = new();
    public TextBox SceneInput { get; } = new() { Text = "Scene 1" };
    public TextBox SlideInput { get; } = new() { Text = "Slide 1" };
    public TextBox WidthInput { get; } = new() { Text = "1280" };
    public TextBox HeightInput { get; } = new() { Text = "720" };
    public ComboBox SizeInput { get; } = new() { ItemsSource = new[] { "Widescreen (1280 × 720)", "Standard (720 × 540)", "Custom size" }, SelectedIndex = 0 };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
    public Button CreateButton { get; } = new() { Content = "Choose file…", Padding = new Thickness(14, 8, 14, 8), IsDefault = true };
    public StoryNewProjectOptions? Options { get; private set; }

    public NewProjectDialog()
    {
        Title = "New project"; Width = 530; Height = 650; MinWidth = 470; MinHeight = 580;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Create a course", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "Start with one blank slide, then add text, shapes and scenes.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12) });
        void Field(string label, Control input)
        { AutomationProperties.SetName(input, label); body.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) }); body.Children.Add(input); }
        Field("Course title", TitleInput); Field("Author (optional)", AuthorInput); Field("First scene", SceneInput); Field("First slide", SlideInput); Field("Slide size", SizeInput);
        var dimensions = new Grid { Margin = new Thickness(0, 7, 0, 0) };
        dimensions.ColumnDefinitions.Add(new ColumnDefinition()); dimensions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) }); dimensions.ColumnDefinitions.Add(new ColumnDefinition());
        void Dimension(string label, TextBox input, int column)
        { AutomationProperties.SetName(input, label); var stack = new StackPanel(); stack.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 4) }); stack.Children.Add(input); Grid.SetColumn(stack, column); dimensions.Children.Add(stack); }
        Dimension("Width (pixels)", WidthInput, 0); Dimension("Height (pixels)", HeightInput, 2); body.Children.Add(dimensions);
        SizeInput.SelectionChanged += (_, _) =>
        {
            if (SizeInput.SelectedIndex == 0) { WidthInput.Text = "1280"; HeightInput.Text = "720"; }
            else if (SizeInput.SelectedIndex == 1) { WidthInput.Text = "720"; HeightInput.Text = "540"; }
        };
        body.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) }; cancel.Click += (_, _) => { if (IsVisible) Close(); };
        CreateButton.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; buttons.Children.Add(cancel); buttons.Children.Add(CreateButton); body.Children.Add(buttons);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    public bool TryAccept()
    {
        try
        {
            if (!int.TryParse(WidthInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var width)
                || !int.TryParse(HeightInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var height))
                throw new ArgumentException("Enter whole numbers for the slide width and height.");
            var options = new StoryNewProjectOptions { Title = TitleInput.Text, Author = AuthorInput.Text, SceneName = SceneInput.Text, SlideName = SlideInput.Text, Width = width, Height = height };
            options.Validate(); Options = options; ValidationText.Text = ""; return true;
        }
        catch (Exception e) when (e is ArgumentException or System.Xml.XmlException)
        { Options = null; ValidationText.Text = e.Message; return false; }
    }
}
