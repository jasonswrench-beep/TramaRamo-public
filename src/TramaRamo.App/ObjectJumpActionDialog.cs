using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

/// <summary>Adds one "Jump to slide when the user clicks" action to the selected object (round 45).</summary>
public sealed class ObjectJumpActionDialog : Window
{
    public ComboBox DestinationInput { get; } = new() { MinWidth = 340 };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public StoryObjectJumpChoice? Choice { get; private set; }

    // Round 57: with an existing action the dialog edits it: its choice preselected, titled "Edit Jump to slide click action", button "Save action".
    public ObjectJumpActionDialog(string objectName, IReadOnlyList<StoryObjectJumpChoice> choices, StoryObjectNumberActionItem? existing = null)
    {
        Title = existing != null ? "Edit Jump to slide click action" : "Add Jump to slide click action"; Width = 510; Height = 330; MinWidth = 440; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        DestinationInput.ItemsSource = choices; DestinationInput.SelectedItem = existing == null ? choices.FirstOrDefault() : choices.FirstOrDefault(choice => choice.Kind == existing.JumpKind && choice.DestinationSlideName == existing.JumpDestination) ?? choices.FirstOrDefault();
        AutomationProperties.SetName(DestinationInput, "Slide to jump to");
        AutomationProperties.SetHelpText(DestinationInput, "The next or previous slide of this scene, or any slide of a regular scene.");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = Title, FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = $"Adds one \"Jump to slide when the user clicks {objectName}\" trigger after the object's existing triggers. Storyline runs nothing listed after a jump. The independent preview runs it; Undo removes it.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 8, 0, 15) });
        body.Children.Add(new TextBlock { Text = "Jump to", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) }); body.Children.Add(DestinationInput);
        body.Children.Add(ValidationText);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
        row.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) });
        var add = new Button { Content = existing != null ? "Save action" : "Add action", IsDefault = true, Padding = new Thickness(14, 7, 14, 7) };
        add.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; row.Children.Add(add); body.Children.Add(row); Content = body;
    }

    public bool TryAccept()
    {
        Choice = null;
        if (DestinationInput.SelectedItem is not StoryObjectJumpChoice choice) { ValidationText.Text = "Choose a slide to jump to."; return false; }
        Choice = choice; ValidationText.Text = ""; return true;
    }
}
