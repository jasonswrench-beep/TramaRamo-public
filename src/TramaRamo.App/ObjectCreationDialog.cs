using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class ObjectCreationDialog : Window
{
    public TextBox NameInput { get; } = new();
    public TextBox ContentInput { get; } = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 100, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    public TextBox XInput { get; } = new() { Text = "40" };
    public TextBox YInput { get; } = new() { Text = "40" };
    public TextBox WidthInput { get; } = new() { Text = "320" };
    public TextBox HeightInput { get; } = new() { Text = "80" };
    public CheckBox DecorativeInput { get; } = new() { Content = "Decorative (omit from accessible output)", Margin = new Thickness(0, 12, 0, 4) };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Firebrick, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
    public Button AddButton { get; } = new() { Content = "Add to slide", IsDefault = true, Padding = new Thickness(15, 7, 15, 7) };
    public Button CancelButton { get; } = new() { Content = "Cancel", IsCancel = true, Padding = new Thickness(15, 7, 15, 7) };
    public bool IsCreated { get; private set; }
    private readonly StoryNewObjectType _type;
    private readonly Action<StoryObjectCreationOptions> _create;

    public ObjectCreationDialog(StoryNewObjectType type, Action<StoryObjectCreationOptions> create)
    {
        _type = type; _create = create;
        Title = "Add " + (type == StoryNewObjectType.TextBox ? "text box" : type == StoryNewObjectType.RoundedRectangle ? "rounded rectangle" : type.ToString().ToLowerInvariant());
        Width = 490; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(246, 244, 238));
        var panel = new StackPanel { Margin = new Thickness(20) }; Content = panel;
        panel.Children.Add(new TextBlock { Text = Title, FontSize = 19, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = "Position and size are measured in slide pixels.", Margin = new Thickness(0, 6, 0, 12) });
        void Field(string label, TextBox input)
        {
            panel.Children.Add(new Label { Content = label, Target = input, Padding = new Thickness(0, 4, 0, 3) });
            System.Windows.Automation.AutomationProperties.SetName(input, label); panel.Children.Add(input);
        }
        Field("Object name (optional)", NameInput); Field("Text", ContentInput);
        ContentInput.Text = type == StoryNewObjectType.TextBox ? "New text" : "";
        DecorativeInput.IsChecked = type != StoryNewObjectType.TextBox;
        ContentInput.TextChanged += (_, _) => { if (!string.IsNullOrWhiteSpace(ContentInput.Text)) DecorativeInput.IsChecked = false; };
        var fields = new UniformGrid { Columns = 2, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var (label, input) in new[] { ("X (px)", XInput), ("Y (px)", YInput), ("Width (px)", WidthInput), ("Height (px)", HeightInput) })
        {
            var cell = new StackPanel { Margin = new Thickness(0, 0, 8, 7) };
            cell.Children.Add(new Label { Content = label, Target = input, Padding = new Thickness(0, 0, 0, 3) });
            System.Windows.Automation.AutomationProperties.SetName(input, label); cell.Children.Add(input); fields.Children.Add(cell);
        }
        panel.Children.Add(fields); panel.Children.Add(DecorativeInput); panel.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(AddButton); buttons.Children.Add(CancelButton); panel.Children.Add(buttons);
        AddButton.Click += (_, _) => { if (TryCreate()) DialogResult = true; };
        CancelButton.Click += (_, _) => DialogResult = false;
        Loaded += (_, _) => { ContentInput.Focus(); ContentInput.SelectAll(); };
    }

    public bool TryCreate()
    {
        if (IsCreated) return true;
        try
        {
            double Value(TextBox input) => double.TryParse(input.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
                ? value : throw new ArgumentException("Enter finite positions and sizes, using a decimal point for fractional pixels.");
            _create(new StoryObjectCreationOptions { Type = _type, Name = NameInput.Text, Text = ContentInput.Text, X = Value(XInput), Y = Value(YInput),
                Width = Value(WidthInput), Height = Value(HeightInput), IsDecorative = DecorativeInput.IsChecked == true });
            IsCreated = true; AddButton.IsEnabled = false; ValidationText.Visibility = Visibility.Collapsed; return true;
        }
        catch (Exception error) { ValidationText.Text = error.Message; ValidationText.Visibility = Visibility.Visible; return false; }
    }
}
