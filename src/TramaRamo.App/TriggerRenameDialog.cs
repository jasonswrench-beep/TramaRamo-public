using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TramaRamo.App;

public sealed class TriggerRenameDialog : Window
{
    public TextBox NameInput { get; } = new() { MinWidth = 340 };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public string? TriggerName { get; private set; }

    public TriggerRenameDialog(string currentName)
    {
        Title = "Rename trigger"; Width = 480; Height = 250; MinWidth = 430; MinHeight = 225;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        NameInput.Text = currentName; AutomationProperties.SetName(NameInput, "New trigger display name");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Rename trigger", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "This changes only the selected action's stored display name. Its event, action, target, order and identity stay unchanged.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 14) });
        body.Children.Add(NameInput); body.Children.Add(ValidationText);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        row.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) });
        var rename = new Button { Content = "Rename", IsDefault = true, Padding = new Thickness(14, 7, 14, 7) }; rename.Click += (_, _) => TryAccept(); row.Children.Add(rename); body.Children.Add(row);
        Content = body; Loaded += (_, _) => { NameInput.Focus(); NameInput.SelectAll(); };
    }

    public bool TryAccept()
    {
        var value = NameInput.Text.Trim();
        if (value.Length is < 1 or > 255 || value.Any(char.IsControl)) { ValidationText.Text = "Enter 1 to 255 characters without control characters."; return false; }
        try { System.Xml.XmlConvert.VerifyXmlChars(value); }
        catch (Exception error) when (error is ArgumentException or System.Xml.XmlException) { ValidationText.Text = error.Message; return false; }
        TriggerName = value; if (IsVisible) DialogResult = true; return true;
    }
}
