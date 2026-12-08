using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class GroupBoundsDialog : Window
{
    public TextBox XInput { get; } = new();
    public TextBox YInput { get; } = new();
    public TextBox WidthInput { get; } = new();
    public TextBox HeightInput { get; } = new();
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 9, 0, 0) };
    public Button ApplyButton { get; } = new() { Content = "Apply group bounds", IsDefault = true, MinWidth = 130, Padding = new Thickness(12, 6, 12, 6) };
    public Button CancelButton { get; } = new() { Content = "Cancel", IsCancel = true, MinWidth = 80, Padding = new Thickness(12, 6, 12, 6) };

    public GroupBoundsDialog(StoryGroup group, Action<double, double, double, double> apply)
    {
        ArgumentNullException.ThrowIfNull(group); ArgumentNullException.ThrowIfNull(apply);
        Title = "Resize entire group"; Width = 440; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(246, 244, 238));
        var panel = new StackPanel { Margin = new Thickness(20) }; Content = panel;
        panel.Children.Add(new TextBlock { Text = group.Name, FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock
        {
            Text = $"Set the outer bounds for all {group.MemberIds.Count} members. TramaRamo scales the closed state-free group together and preserves flipped member orientation.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 14)
        });
        var fields = new Grid(); fields.ColumnDefinitions.Add(new ColumnDefinition()); fields.ColumnDefinitions.Add(new ColumnDefinition());
        for (var row = 0; row < 4; row++) fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        AddField("X (px)", XInput, 0, 0, group.X, "Group X position in pixels");
        AddField("Y (px)", YInput, 1, 0, group.Y, "Group Y position in pixels");
        AddField("Width (px)", WidthInput, 0, 2, group.Width, "Group width in pixels");
        AddField("Height (px)", HeightInput, 1, 2, group.Height, "Group height in pixels");
        panel.Children.Add(fields); panel.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(ApplyButton); buttons.Children.Add(CancelButton); panel.Children.Add(buttons);
        ApplyButton.Click += (_, _) =>
        {
            if (!TryValue(XInput, out var x) || !TryValue(YInput, out var y) || !TryValue(WidthInput, out var width) || !TryValue(HeightInput, out var height))
            { Error("Enter finite X, Y, width and height values. Use a decimal point for fractional pixels."); return; }
            if (width <= 0 || height <= 0)
            { Error("Width and height must be greater than zero."); return; }
            try { apply(x, y, width, height); DialogResult = true; }
            catch (Exception error) { Error(error.Message); }
        };
        CancelButton.Click += (_, _) => DialogResult = false;
        Loaded += (_, _) => { XInput.Focus(); XInput.SelectAll(); };

        void AddField(string label, TextBox input, int column, int row, double value, string accessibleName)
        {
            var caption = new Label { Content = label, Target = input, Margin = new Thickness(0, row == 0 ? 0 : 10, column == 0 ? 8 : 0, 0) };
            Grid.SetColumn(caption, column); Grid.SetRow(caption, row); fields.Children.Add(caption);
            input.Text = value.ToString("0.########", CultureInfo.InvariantCulture);
            input.Margin = new Thickness(0, 0, column == 0 ? 8 : 0, 0); Grid.SetColumn(input, column); Grid.SetRow(input, row + 1); fields.Children.Add(input);
            System.Windows.Automation.AutomationProperties.SetName(input, accessibleName);
            System.Windows.Automation.AutomationProperties.SetHelpText(input, "Finite slide pixels from -100000 through 100000; group size must remain positive.");
        }
    }

    private static bool TryValue(TextBox input, out double value) =>
        double.TryParse(input.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private void Error(string message) { ValidationText.Text = message; ValidationText.Visibility = Visibility.Visible; }
}
