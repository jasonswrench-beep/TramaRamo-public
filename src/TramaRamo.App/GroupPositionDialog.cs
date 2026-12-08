using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class GroupPositionDialog : Window
{
    public TextBox XInput { get; } = new();
    public TextBox YInput { get; } = new();
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 9, 0, 0) };
    public Button ApplyButton { get; } = new() { Content = "Move group", IsDefault = true, MinWidth = 100, Padding = new Thickness(12, 6, 12, 6) };
    public Button CancelButton { get; } = new() { Content = "Cancel", IsCancel = true, MinWidth = 80, Padding = new Thickness(12, 6, 12, 6) };

    public GroupPositionDialog(StoryGroup group, Action<double, double> apply)
    {
        ArgumentNullException.ThrowIfNull(group); ArgumentNullException.ThrowIfNull(apply);
        Title = "Position entire group"; Width = 390; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(246, 244, 238));
        var panel = new StackPanel { Margin = new Thickness(20) }; Content = panel;
        panel.Children.Add(new TextBlock { Text = group.Name, FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = $"Move all {group.MemberIds.Count} members together. X and Y measure pixels from the slide's top-left corner.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 14) });
        var fields = new Grid(); fields.ColumnDefinitions.Add(new ColumnDefinition()); fields.ColumnDefinitions.Add(new ColumnDefinition());
        fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var xLabel = new Label { Content = "X (px)", Target = XInput }; var yLabel = new Label { Content = "Y (px)", Target = YInput }; Grid.SetColumn(yLabel, 1);
        fields.Children.Add(xLabel); fields.Children.Add(yLabel);
        XInput.Text = group.X.ToString("0.########", CultureInfo.InvariantCulture); YInput.Text = group.Y.ToString("0.########", CultureInfo.InvariantCulture);
        XInput.Margin = new Thickness(0, 0, 8, 0); Grid.SetRow(XInput, 1); Grid.SetColumn(YInput, 1); Grid.SetRow(YInput, 1);
        System.Windows.Automation.AutomationProperties.SetName(XInput, "Group X position in pixels");
        System.Windows.Automation.AutomationProperties.SetName(YInput, "Group Y position in pixels");
        fields.Children.Add(XInput); fields.Children.Add(YInput); panel.Children.Add(fields); panel.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(ApplyButton); buttons.Children.Add(CancelButton); panel.Children.Add(buttons);
        ApplyButton.Click += (_, _) =>
        {
            if (!double.TryParse(XInput.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || !double.TryParse(YInput.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) || !double.IsFinite(x) || !double.IsFinite(y))
            { Error("Enter finite X and Y positions. Use a decimal point for fractional pixels."); return; }
            try { apply(x, y); DialogResult = true; }
            catch (Exception error) { Error(error.Message); }
        };
        CancelButton.Click += (_, _) => DialogResult = false;
        Loaded += (_, _) => { XInput.Focus(); XInput.SelectAll(); };
    }

    private void Error(string message) { ValidationText.Text = message; ValidationText.Visibility = Visibility.Visible; }
}
