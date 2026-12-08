using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TramaRamo.App;

/// <summary>Adds one "Set a Text variable to another Text variable's value when the user clicks" action (round 44).</summary>
public sealed class ObjectTextActionDialog : Window
{
    public ComboBox VariableInput { get; } = new() { MinWidth = 340 };
    public ComboBox SourceInput { get; } = new() { MinWidth = 340 };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public string? VariableName { get; private set; }
    public string? SourceVariableName { get; private set; }

    // Round 51: with an existing action the dialog edits it: prefilled, titled "Edit Text click action", button "Save action".
    // Round 58: with a slide name the dialog uses "when the timeline starts" wording for that slide.
    public ObjectTextActionDialog(string objectName, IReadOnlyList<string> variables, TramaRamo.Core.StoryObjectNumberActionItem? existing = null, string? slideName = null)
    {
        var kind = slideName != null ? "start" : "click";
        Title = existing != null ? $"Edit Text {kind} action" : $"Add Text {kind} action"; Width = 510; Height = 380; MinWidth = 440; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        VariableInput.ItemsSource = variables; SourceInput.ItemsSource = variables;
        VariableInput.SelectedItem = existing == null ? variables.FirstOrDefault() : variables.FirstOrDefault(name => name.Equals(existing.VariableName, StringComparison.OrdinalIgnoreCase));
        SourceInput.SelectedItem = existing == null ? variables.Skip(1).FirstOrDefault() : variables.FirstOrDefault(name => name.Equals(existing.SourceVariableName, StringComparison.OrdinalIgnoreCase));
        AutomationProperties.SetName(VariableInput, "Text variable to set");
        AutomationProperties.SetHelpText(VariableInput, "Only user Text variables the preview maps are available.");
        AutomationProperties.SetName(SourceInput, "Text variable to copy from");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = Title, FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = slideName != null ? $"Adds one \"Set variable when the timeline starts\" trigger to {slideName} that copies one Text variable's current value into another, after the slide's existing triggers. The independent preview runs it on each visit; Undo removes it." : $"Adds one \"Set variable when the user clicks {objectName}\" trigger that copies one Text variable's current value into another, after the object's existing triggers. The independent preview runs it; Undo removes it.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 8, 0, 15) });
        body.Children.Add(new TextBlock { Text = "Text variable to set", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) }); body.Children.Add(VariableInput);
        body.Children.Add(new TextBlock { Text = "Copy the value of", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 13, 0, 5) }); body.Children.Add(SourceInput);
        body.Children.Add(ValidationText);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
        row.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) });
        var add = new Button { Content = existing != null ? "Save action" : "Add action", IsDefault = true, Padding = new Thickness(14, 7, 14, 7) };
        add.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; row.Children.Add(add); body.Children.Add(row); Content = body;
    }

    public bool TryAccept()
    {
        VariableName = SourceVariableName = null;
        if (VariableInput.SelectedItem is not string variable) { ValidationText.Text = "Choose a Text variable to set."; return false; }
        if (SourceInput.SelectedItem is not string source) { ValidationText.Text = "Choose a Text variable to copy from."; return false; }
        if (string.Equals(variable, source, StringComparison.OrdinalIgnoreCase)) { ValidationText.Text = "Choose two different Text variables."; return false; }
        VariableName = variable; SourceVariableName = source; ValidationText.Text = ""; return true;
    }
}
