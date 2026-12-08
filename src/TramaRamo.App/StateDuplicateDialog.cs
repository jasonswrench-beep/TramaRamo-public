using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TramaRamo.App;

public sealed class StateDuplicateDialog : Window
{
    public TextBox NameInput { get; } = new();
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
    public string? StateName { get; private set; }

    public StateDuplicateDialog(string sourceName)
    {
        Title = "Duplicate state"; Width = 480; Height = 280; MinWidth = 400; MinHeight = 250;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        var suggested = sourceName.Length > 123 ? sourceName[..123] + " copy" : sourceName + " copy";
        NameInput.Text = suggested; NameInput.SelectAll(); AutomationProperties.SetName(NameInput, "New duplicate state name");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Duplicate state", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = $"Copy the complete {sourceName} state under a custom name. Shared style, font and media resources remain shared.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12) });
        body.Children.Add(new TextBlock { Text = "New state name", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) }); body.Children.Add(NameInput); body.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) });
        var duplicate = new Button { Content = "Duplicate state", IsDefault = true, Padding = new Thickness(14, 8, 14, 8) };
        duplicate.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; buttons.Children.Add(duplicate); body.Children.Add(buttons); Content = body;
    }

    public bool TryAccept()
    {
        try
        {
            var value = NameInput.Text.Trim();
            if (value.Length is < 1 or > 128 || value.Any(char.IsControl)) throw new ArgumentException("Enter a custom state name from 1 to 128 visible characters.");
            System.Xml.XmlConvert.VerifyXmlChars(value); StateName = value; ValidationText.Text = ""; return true;
        }
        catch (Exception error) when (error is ArgumentException or System.Xml.XmlException) { StateName = null; ValidationText.Text = error.Message; return false; }
    }
}
