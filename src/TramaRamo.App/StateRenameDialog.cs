using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TramaRamo.App;

public sealed class StateRenameDialog : Window
{
    public TextBox NameInput { get; } = new();
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
    public string? StateName { get; private set; }

    public StateRenameDialog(string currentName)
    {
        Title = "Rename custom state"; Width = 480; Height = 260; MinWidth = 400; MinHeight = 230;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        NameInput.Text = currentName; NameInput.SelectAll(); AutomationProperties.SetName(NameInput, "New custom state name");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Rename custom state", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "Only custom state names are supported. Built-in state names stay unchanged so their automatic behavior remains intact.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12) });
        body.Children.Add(new TextBlock { Text = "New state name", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) }); body.Children.Add(NameInput); body.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) });
        var rename = new Button { Content = "Rename state", IsDefault = true, Padding = new Thickness(14, 8, 14, 8) };
        rename.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; buttons.Children.Add(rename); body.Children.Add(buttons); Content = body;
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
