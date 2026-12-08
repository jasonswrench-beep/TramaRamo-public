using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml;

namespace TramaRamo.App;

public sealed class VariableRenameDialog : Window
{
    public TextBox NameInput { get; } = new();
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
    public string? VariableName { get; private set; }

    public VariableRenameDialog(string currentName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currentName);
        Title = "Rename mapped variable"; Width = 500; Height = 300; MinWidth = 420; MinHeight = 270;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        NameInput.Text = currentName; NameInput.SelectAll(); AutomationProperties.SetName(NameInput, "New mapped variable name");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Rename mapped variable", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "The selected variable must be unused or a Number variable referenced exclusively by exact mapped Number conditions. TramaRamo preserves those GUID references and will not guess or rewrite unknown source.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 10, 0, 12) });
        body.Children.Add(new TextBlock { Text = "New name", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) }); body.Children.Add(NameInput); body.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) });
        var rename = new Button { Content = "Rename variable", IsDefault = true, Padding = new Thickness(14, 8, 14, 8) };
        rename.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; buttons.Children.Add(rename); body.Children.Add(buttons); Content = body;
    }

    public bool TryAccept()
    {
        try
        {
            var value = NameInput.Text.Trim(); XmlConvert.VerifyXmlChars(value);
            if (value.Length is < 1 or > 64 || value[0] is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z')
                || value.Any(character => character is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z') && !char.IsAsciiDigit(character)))
                throw new ArgumentException("Start with a letter and use only letters and numbers, up to 64 characters.");
            VariableName = value; ValidationText.Text = ""; return true;
        }
        catch (Exception error) when (error is ArgumentException or XmlException) { VariableName = null; ValidationText.Text = error.Message; return false; }
    }
}
