using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class ApplySlideLayoutDialog : Window
{
    public ComboBox LayoutInput { get; } = new() { DisplayMemberPath = nameof(StoryApplicableSlideLayout.LayoutName) };
    public TextBlock OwnershipText { get; } = new() { Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 0) };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
    public Button ApplyButton { get; } = new() { Content = "Apply selected layout", IsDefault = true, Padding = new Thickness(14, 8, 14, 8) };
    public StoryApplicableSlideLayout? SelectedLayout { get; private set; }

    public ApplySlideLayoutDialog(string slideName, IReadOnlyList<StoryApplicableSlideLayout> layouts)
    {
        Title = "Apply layout"; Width = 540; Height = 355; MinWidth = 430; MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        LayoutInput.ItemsSource = layouts; LayoutInput.SelectedIndex = layouts.Count > 0 ? 0 : -1;
        AutomationProperties.SetName(LayoutInput, "Same-master layout for empty slide");
        AutomationProperties.SetHelpText(LayoutInput, "Only uniquely owned sibling layouts from this slide's current theme and master are listed.");
        LayoutInput.SelectionChanged += (_, _) => RefreshOwnership();

        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Apply layout", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock
        {
            Text = $"{slideName}\nChoose another layout for this structurally empty slide. This changes only its explicit layout identity; it does not reset content or reconcile placeholders.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 14)
        });
        body.Children.Add(new TextBlock { Text = "Layout", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) });
        body.Children.Add(LayoutInput); body.Children.Add(OwnershipText); body.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) });
        ApplyButton.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; };
        buttons.Children.Add(ApplyButton); body.Children.Add(buttons); Content = body;
        RefreshOwnership(); ApplyButton.IsEnabled = layouts.Count > 0;
        if (layouts.Count == 0) ValidationText.Text = "No other proven layout is available under this slide's current theme and master.";
    }

    private void RefreshOwnership()
    {
        OwnershipText.Text = LayoutInput.SelectedItem is StoryApplicableSlideLayout layout
            ? $"Master: {Display(layout.MasterName)} | Theme: {Display(layout.ThemeName)}"
            : "No same-master layout selected.";
    }

    public bool TryAccept()
    {
        if (LayoutInput.SelectedItem is not StoryApplicableSlideLayout layout)
        {
            SelectedLayout = null; ValidationText.Text = "Choose one of the proven same-master layouts."; return false;
        }
        SelectedLayout = layout; ValidationText.Text = ""; return true;
    }

    private static string Display(string value) => string.IsNullOrWhiteSpace(value) ? "Unnamed" : value;
}
