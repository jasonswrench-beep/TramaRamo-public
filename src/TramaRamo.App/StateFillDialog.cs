using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TramaRamo.App;

public sealed class StateFillDialog : Window
{
    public TextBox ColorInput { get; } = new();
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
    public Button ApplyButton { get; } = new() { Content = "Apply state fill", IsDefault = true, Padding = new Thickness(14, 8, 14, 8) };
    public string? FillColor { get; private set; }

    public StateFillDialog(string stateName, string color)
    {
        Title = "Change state fill"; Width = 470; Height = 310; MinWidth = 400; MinHeight = 280;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        ColorInput.Text = color;
        AutomationProperties.SetName(ColorInput, "State fill color in hexadecimal RGB");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = $"Change {stateName} state fill", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "This changes only the selected state's existing direct RGB solid fill. Theme colors, gradients, images and transparency modifiers remain read-only.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 14) });
        body.Children.Add(new TextBlock { Text = "Fill color (#RRGGBB)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 4) });
        body.Children.Add(ColorInput); body.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) });
        ApplyButton.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; buttons.Children.Add(ApplyButton); body.Children.Add(buttons);
        Content = body;
    }

    public bool TryAccept()
    {
        var value = ColorInput.Text.Trim();
        if (value.Length != 7 || value[0] != '#' || !value.AsSpan(1).ToArray().All(Uri.IsHexDigit))
        { FillColor = null; ValidationText.Text = "Use a fill color in #RRGGBB form."; return false; }
        FillColor = "#" + value[1..].ToUpperInvariant(); ValidationText.Text = ""; return true;
    }
}
