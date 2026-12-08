using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

/// <summary>Adds or edits one "Hide layer when the user clicks" action on the selected object (round 72): its own layer or a named one.</summary>
public sealed class ObjectHideLayerActionDialog : Window
{
    public ComboBox LayerInput { get; } = new() { MinWidth = 340 };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public StoryObjectHideLayerChoice? Choice { get; private set; }

    public ObjectHideLayerActionDialog(string objectName, IReadOnlyList<StoryObjectHideLayerChoice> choices, StoryObjectNumberActionItem? existing = null)
    {
        Title = existing != null ? "Edit Hide layer click action" : "Add Hide layer click action"; Width = 510; Height = 330; MinWidth = 440; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        LayerInput.ItemsSource = choices;
        LayerInput.SelectedItem = existing == null ? choices.FirstOrDefault()
            : choices.FirstOrDefault(choice => choice.LayerId.Equals(existing.LayerId, StringComparison.OrdinalIgnoreCase)) ?? choices.FirstOrDefault();
        AutomationProperties.SetName(LayerInput, "Layer to hide");
        AutomationProperties.SetHelpText(LayerInput, "This object's own layer, or another regular layer of this slide that this object does not already hide.");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = Title, FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = existing != null
                ? $"Changes only which layer this trigger of {objectName} hides. Undo restores it."
                : $"Adds one \"Hide layer when the user clicks {objectName}\" trigger after the object's existing triggers. The independent preview hides the layer; Undo removes it.",
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 8, 0, 15) });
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
        if (LayerInput.SelectedItem is not StoryObjectHideLayerChoice choice) { ValidationText.Text = "Choose a layer to hide."; return false; }
        Choice = choice; ValidationText.Text = ""; return true;
    }
}
