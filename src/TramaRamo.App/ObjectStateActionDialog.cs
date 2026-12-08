using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

/// <summary>Adds one "Change state when the user clicks" action to the selected object (round 52).</summary>
public sealed class ObjectStateActionDialog : Window
{
    public ComboBox StateInput { get; } = new() { MinWidth = 340 };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public StoryObjectStateChoice? Choice { get; private set; }

    // Round 57: with an existing action the dialog edits it: its choice preselected, titled "Edit Change state click action", button "Save action".
    public ObjectStateActionDialog(string objectName, IReadOnlyList<StoryObjectStateChoice> choices, StoryObjectNumberActionItem? existing = null)
    {
        Title = existing != null ? "Edit Change state click action" : "Add Change state click action"; Width = 510; Height = 330; MinWidth = 440; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        StateInput.ItemsSource = choices; StateInput.SelectedItem = existing == null ? choices.FirstOrDefault() : choices.FirstOrDefault(choice => choice.TargetName == existing.StateTargetName && choice.StateName == existing.StateName) ?? choices.FirstOrDefault();
        AutomationProperties.SetName(StateInput, "Object and state to change to");
        AutomationProperties.SetHelpText(StateInput, "The stored states of objects on this slide, this object included.");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = Title, FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = $"Adds one \"Change state when the user clicks {objectName}\" trigger after the object's existing triggers. The independent preview runs it; Undo removes it.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 8, 0, 15) });
        body.Children.Add(new TextBlock { Text = "Change", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) }); body.Children.Add(StateInput);
        body.Children.Add(ValidationText);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
        row.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) });
        var add = new Button { Content = existing != null ? "Save action" : "Add action", IsDefault = true, Padding = new Thickness(14, 7, 14, 7) };
        add.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; row.Children.Add(add); body.Children.Add(row); Content = body;
    }

    public bool TryAccept()
    {
        Choice = null;
        if (StateInput.SelectedItem is not StoryObjectStateChoice choice) { ValidationText.Text = "Choose an object state."; return false; }
        Choice = choice; ValidationText.Text = ""; return true;
    }
}
