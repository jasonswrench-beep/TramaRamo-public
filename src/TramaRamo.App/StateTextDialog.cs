using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TramaRamo.App;

public sealed class StateTextDialog : Window
{
    // Hides UIElement.TextInput (a routed event) on purpose: callers and tests use this name for the text box.
    public new TextBox TextInput { get; } = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
    public Button ApplyButton { get; } = new() { Content = "Apply state text", IsDefault = true, Padding = new Thickness(14, 8, 14, 8) };
    public string? StateText { get; private set; }

    public StateTextDialog(string stateName, string text)
    {
        Title = "Edit state text"; Width = 520; Height = 410; MinWidth = 440; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        TextInput.Text = text; AutomationProperties.SetName(TextInput, $"{stateName} state text");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = $"Edit {stateName} state text", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "This changes only the selected stored state. Normal, sibling states and the object's initial state stay unchanged.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12) });
        body.Children.Add(TextInput); body.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) });
        ApplyButton.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; buttons.Children.Add(ApplyButton); body.Children.Add(buttons);
        Content = body;
    }

    public bool TryAccept()
    {
        try
        {
            if (TextInput.Text.Length > 1_000_000) throw new ArgumentException("Text is limited to one million characters per state.");
            System.Xml.XmlConvert.VerifyXmlChars(TextInput.Text);
            StateText = TextInput.Text; ValidationText.Text = ""; return true;
        }
        catch (Exception error) when (error is ArgumentException or System.Xml.XmlException)
        { StateText = null; ValidationText.Text = error.Message; return false; }
    }
}
