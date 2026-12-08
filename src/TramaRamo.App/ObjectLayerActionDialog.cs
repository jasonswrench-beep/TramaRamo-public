using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

/// <summary>Adds one "Show layer when the user clicks" action to the selected object (round 49).</summary>
public sealed class ObjectLayerActionDialog : Window
{
    public ComboBox LayerInput { get; } = new() { MinWidth = 340 };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public StoryObjectLayerChoice? Choice { get; private set; }

    // Round 57: with an existing action the dialog edits it: its choice preselected, titled "Edit Show layer click action", button "Save action".
    public ObjectLayerActionDialog(string objectName, IReadOnlyList<StoryObjectLayerChoice> choices, StoryObjectNumberActionItem? existing = null)
    {
        Title = existing != null ? "Edit Show layer click action" : "Add Show layer click action"; Width = 510; Height = 330; MinWidth = 440; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        LayerInput.ItemsSource = choices; LayerInput.SelectedItem = existing == null ? choices.FirstOrDefault() : choices.FirstOrDefault(choice => choice.LayerName == existing.LayerName) ?? choices.FirstOrDefault();
        AutomationProperties.SetName(LayerInput, "Layer to show");
        AutomationProperties.SetHelpText(LayerInput, "The regular layers of this slide that this object does not already show.");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = Title, FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = $"Adds one \"Show layer when the user clicks {objectName}\" trigger after the object's existing triggers. The independent preview shows the layer after the object's variable actions; Undo removes it.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 8, 0, 15) });
        body.Children.Add(new TextBlock { Text = "Layer", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) }); body.Children.Add(LayerInput);
        body.Children.Add(ValidationText);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
        row.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) });
        var add = new Button { Content = existing != null ? "Save action" : "Add action", IsDefault = true, Padding = new Thickness(14, 7, 14, 7) };
        add.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; row.Children.Add(add); body.Children.Add(row); Content = body;
    }

    public bool TryAccept()
    {
        Choice = null;
        if (LayerInput.SelectedItem is not StoryObjectLayerChoice choice) { ValidationText.Text = "Choose a layer to show."; return false; }
        Choice = choice; ValidationText.Text = ""; return true;
    }
}
