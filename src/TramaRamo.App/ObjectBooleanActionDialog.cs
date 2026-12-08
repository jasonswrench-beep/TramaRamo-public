using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TramaRamo.App;

/// <summary>Adds one "Set a True/False variable when the user clicks" action to the selected object (round 41).</summary>
public sealed class ObjectBooleanActionDialog : Window
{
    public ComboBox VariableInput { get; } = new() { MinWidth = 340 };
    public ComboBox ValueInput { get; } = new() { MinWidth = 340 };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public string? VariableName { get; private set; }
    public bool Value { get; private set; } = true;

    // Round 51: with an existing action the dialog edits it: prefilled, titled "Edit True/False click action", button "Save action".
    // Round 54: with a slide name (and no existing action) the dialog adds a "when the timeline starts" action to that slide.
    public ObjectBooleanActionDialog(string objectName, IReadOnlyList<string> variables, TramaRamo.Core.StoryObjectNumberActionItem? existing = null, string? slideName = null)
    {
        var start = slideName != null && existing == null;
        Title = existing != null ? (slideName != null ? "Edit True/False start action" : "Edit True/False click action") : start ? "Add True/False start action" : "Add True/False click action"; Width = 510; Height = 360; MinWidth = 440; MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        VariableInput.ItemsSource = variables;
        VariableInput.SelectedItem = existing == null ? variables.FirstOrDefault() : variables.FirstOrDefault(name => name.Equals(existing.VariableName, StringComparison.OrdinalIgnoreCase));
        ValueInput.ItemsSource = new[] { "True", "False" }; ValueInput.SelectedIndex = existing?.BooleanValue == false ? 1 : 0;
        AutomationProperties.SetName(VariableInput, "True/False variable to set");
        AutomationProperties.SetHelpText(VariableInput, "Only user True/False variables the preview maps are available.");
        AutomationProperties.SetName(ValueInput, "Value to set");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = Title, FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = slideName != null ? $"Adds one \"Set variable when the timeline starts\" trigger to {slideName}, after the slide's existing triggers. The independent preview runs it on each visit; Undo removes it." : $"Adds one \"Set variable when the user clicks {objectName}\" trigger after the object's existing triggers. The independent preview runs it; Undo removes it.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 8, 0, 15) });
        body.Children.Add(new TextBlock { Text = "True/False variable", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) }); body.Children.Add(VariableInput);
        body.Children.Add(new TextBlock { Text = "Value", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 13, 0, 5) }); body.Children.Add(ValueInput);
        body.Children.Add(ValidationText);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
        row.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) });
        var add = new Button { Content = existing != null ? "Save action" : "Add action", IsDefault = true, Padding = new Thickness(14, 7, 14, 7) };
        add.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; row.Children.Add(add); body.Children.Add(row); Content = body;
    }

    public bool TryAccept()
    {
        VariableName = null;
        if (VariableInput.SelectedItem is not string variable) { ValidationText.Text = "Choose a True/False variable."; return false; }
        if (ValueInput.SelectedItem is not string value) { ValidationText.Text = "Choose True or False."; return false; }
        VariableName = variable; Value = value == "True"; ValidationText.Text = ""; return true;
    }
}
