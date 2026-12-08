using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class VariableDefaultDialog : Window
{
    public TextBox ValueInput { get; } = new();
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
    public string? DefaultValue { get; private set; }
    private readonly string _dataType;

    public VariableDefaultDialog(StoryVariable variable)
    {
        ArgumentNullException.ThrowIfNull(variable); _dataType = variable.DataType.ToLowerInvariant();
        Title = "Edit variable default"; Width = 500; Height = 320; MinWidth = 420; MinHeight = 285;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        ValueInput.Text = variable.Value; ValueInput.SelectAll(); AutomationProperties.SetName(ValueInput, $"Default value for {variable.Name}");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Edit variable default", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = variable.Name, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) });
        body.Children.Add(new TextBlock { Text = "Type: " + DisplayType(_dataType) + ". The variable name, type, identities and references remain unchanged.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 0, 0, 12) });
        body.Children.Add(new TextBlock { Text = "Default value", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) }); body.Children.Add(ValueInput); body.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) });
        var apply = new Button { Content = "Apply default", IsDefault = true, Padding = new Thickness(14, 8, 14, 8) };
        apply.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; buttons.Children.Add(apply); body.Children.Add(buttons); Content = body;
    }

    private static string DisplayType(string value) => value switch { "bool" or "boolean" => "True/False", "number" or "num" => "Number", "string" or "text" => "Text", _ => value };

    public bool TryAccept()
    {
        try
        {
            var value = ValueInput.Text; XmlConvert.VerifyXmlChars(value);
            DefaultValue = _dataType switch
            {
                "string" or "text" when value.Length <= 4096 => value,
                "string" or "text" => throw new ArgumentException("Text defaults can contain up to 4096 characters."),
                "bool" or "boolean" when value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) => "true",
                "bool" or "boolean" when value.Trim().Equals("false", StringComparison.OrdinalIgnoreCase) => "false",
                "bool" or "boolean" => throw new ArgumentException("A True/False variable default must be true or false."),
                "number" or "num" when TryNumber(value, out var number) => number.ToString("R", CultureInfo.InvariantCulture),
                "number" or "num" => throw new ArgumentException("Enter a finite number."),
                _ => throw new NotSupportedException("This variable data type is read-only.")
            };
            ValidationText.Text = ""; return true;
        }
        catch (Exception error) when (error is ArgumentException or XmlException or NotSupportedException) { DefaultValue = null; ValidationText.Text = error.Message; return false; }
    }

    private static bool TryNumber(string value, out double number) =>
        (double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out number)
            || double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number)) && double.IsFinite(number);
}
