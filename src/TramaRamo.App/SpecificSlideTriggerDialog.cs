using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class SpecificSlideTriggerDialog : Window
{
    public ComboBox DestinationInput { get; } = new() { DisplayMemberPath = "Name", MinWidth = 360 };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public StorySlide? Destination { get; private set; }

    public SpecificSlideTriggerDialog(IReadOnlyList<StorySlide> destinations, StorySlide? current)
    {
        Title = "Add slide jump"; Width = 500; Height = 270; MinWidth = 440; MinHeight = 240;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        AutomationProperties.SetName(DestinationInput, "Destination slide for timeline-end jump");
        DestinationInput.ItemsSource = destinations; DestinationInput.SelectedItem = destinations.FirstOrDefault(slide => slide.Id != current?.Id) ?? destinations.FirstOrDefault();
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Jump to slide", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "Add an enabled unconditional action that runs when this base slide's timeline ends. The destination must be a regular slide in this project.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 14) });
        body.Children.Add(new TextBlock { Text = "Destination", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) }); body.Children.Add(DestinationInput);
        body.Children.Add(ValidationText);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        row.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) });
        var add = new Button { Content = "Add jump", IsDefault = true, Padding = new Thickness(14, 7, 14, 7) }; add.Click += (_, _) => TryAccept(); row.Children.Add(add); body.Children.Add(row);
        Content = body;
    }

    public bool TryAccept()
    {
        if (DestinationInput.SelectedItem is not StorySlide destination) { ValidationText.Text = "Choose a destination slide."; return false; }
        Destination = destination; if (IsVisible) DialogResult = true; return true;
    }
}
