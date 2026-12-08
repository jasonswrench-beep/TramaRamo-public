using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class VariableCreationDialog : Window
{
    public TextBox NameInput { get; } = new() { Text = "NewVariable" };
    public ComboBox TypeInput { get; } = new() { ItemsSource = new[] { "Text", "Number", "True/False" }, SelectedIndex = 0 };
    public TextBox DefaultInput { get; } = new();
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public StoryNewVariableOptions? Options { get; private set; }

    public VariableCreationDialog()
    {
        Title = "New variable"; Width = 500; Height = 390; MinWidth = 440; MinHeight = 350;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        AutomationProperties.SetName(NameInput, "New variable name"); AutomationProperties.SetName(TypeInput, "New variable type"); AutomationProperties.SetName(DefaultInput, "New variable default value");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "New project variable", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "Create an independent Text, Number or True/False value. Triggers and conditions are not created automatically.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 14) });
        void Field(string label, UIElement input) { body.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) }); body.Children.Add(input); }
        Field("Name", NameInput); Field("Type", TypeInput); Field("Default value", DefaultInput); body.Children.Add(ValidationText);
        TypeInput.SelectionChanged += (_, _) => DefaultInput.Text = TypeInput.SelectedIndex switch { 1 => "0", 2 => "false", _ => "" };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        row.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) });
        var create = new Button { Content = "Create variable", IsDefault = true, Padding = new Thickness(14, 7, 14, 7) }; create.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; row.Children.Add(create); body.Children.Add(row);
        Content = body; Loaded += (_, _) => { NameInput.Focus(); NameInput.SelectAll(); };
    }

    public bool TryAccept()
    {
        try
        {
            var name = NameInput.Text.Trim(); XmlConvert.VerifyXmlChars(name);
            if (name.Length is < 1 or > 64 || name[0] is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z')
                || name.Any(character => character is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z') && !char.IsAsciiDigit(character)))
                throw new ArgumentException("Start with a letter and use only letters and numbers, up to 64 characters.");
            var type = TypeInput.SelectedIndex switch { 0 => StoryVariableType.Text, 1 => StoryVariableType.Number, 2 => StoryVariableType.TrueFalse, _ => throw new ArgumentException("Choose Text, Number or True/False.") };
            var value = DefaultInput.Text; XmlConvert.VerifyXmlChars(value);
            value = type switch
            {
                StoryVariableType.Text when value.Length <= 4096 => value,
                StoryVariableType.Text => throw new ArgumentException("Text defaults can contain up to 4096 characters."),
                StoryVariableType.Number when double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) => number.ToString("R", CultureInfo.InvariantCulture),
                StoryVariableType.Number => throw new ArgumentException("Enter a finite number using a period for the decimal separator."),
                StoryVariableType.TrueFalse when value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) => "true",
                StoryVariableType.TrueFalse when value.Trim().Equals("false", StringComparison.OrdinalIgnoreCase) => "false",
                _ => throw new ArgumentException("A True/False default must be true or false.")
            };
            Options = new StoryNewVariableOptions { Name = name, Type = type, DefaultValue = value }; ValidationText.Text = ""; return true;
        }
        catch (Exception error) when (error is ArgumentException or XmlException) { Options = null; ValidationText.Text = error.Message; return false; }
    }
}
