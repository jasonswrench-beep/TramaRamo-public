using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

/// <summary>One entry in the Number operation list, such as "Add", "Subtract" or "Set (assign)".</summary>
public sealed record NumberOperationChoice(StoryNumberOperation Operation)
{
    public string Label => Operation == StoryNumberOperation.Assign ? "Set (assign)" : StoryNumberOperations.Verb(Operation);
    public override string ToString() => Label;
    public static IReadOnlyList<NumberOperationChoice> All { get; } = StoryNumberOperations.All.Select(item => new NumberOperationChoice(item)).ToArray();
}

/// <summary>Adds one "Adjust variable when the user clicks" Number action to the selected object (round 38).</summary>
public sealed class ObjectNumberActionDialog : Window
{
    public ComboBox VariableInput { get; } = new() { MinWidth = 340 };
    public ComboBox OperationInput { get; } = new() { DisplayMemberPath = nameof(NumberOperationChoice.Label), MinWidth = 340 };
    public TextBox LiteralInput { get; } = new() { Text = "1" };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public string? VariableName { get; private set; }
    public StoryNumberOperation Operation { get; private set; } = StoryNumberOperation.Add;
    public double? Literal { get; private set; }

    // Round 40: with an existing action the dialog edits it: prefilled, titled "Edit click action", button "Save action".
    // Round 54: with a slide name (and no existing action) the dialog adds a "when the timeline starts" action to that slide.
    public ObjectNumberActionDialog(string objectName, IReadOnlyList<string> variables, StoryObjectNumberActionItem? existing = null, string? slideName = null)
    {
        var editing = existing != null; var start = slideName != null && !editing;
        var phrase = slideName != null ? $"\"Adjust variable when the timeline starts\" trigger on {slideName}" : $"\"Adjust variable when the user clicks {objectName}\" trigger";
        Title = editing ? (slideName != null ? "Edit start action" : "Edit click action") : start ? "Add start action" : "Add click action"; Width = 510; Height = 430; MinWidth = 440; MinHeight = 390;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        VariableInput.ItemsSource = variables;
        VariableInput.SelectedItem = existing == null ? variables.FirstOrDefault() : variables.FirstOrDefault(name => name.Equals(existing.VariableName, StringComparison.OrdinalIgnoreCase));
        OperationInput.ItemsSource = NumberOperationChoice.All;
        OperationInput.SelectedItem = NumberOperationChoice.All.First(choice => choice.Operation == (existing?.Operation ?? StoryNumberOperation.Add));
        if (existing != null) LiteralInput.Text = existing.Literal.ToString("R", CultureInfo.InvariantCulture);
        AutomationProperties.SetName(VariableInput, "Number variable to adjust");
        AutomationProperties.SetHelpText(VariableInput, "Only user Number variables the preview maps are available.");
        AutomationProperties.SetName(OperationInput, "How to adjust the variable");
        AutomationProperties.SetHelpText(OperationInput, "Add the value, subtract it, or set the variable to it.");
        AutomationProperties.SetName(LiteralInput, start ? "Value for the start action" : "Value for the click action");
        AutomationProperties.SetHelpText(LiteralInput, "Enter one finite Number using a period for the decimal separator.");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = Title, FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = start ? $"Adds one \"Adjust variable when the timeline starts\" trigger to {slideName}, after the slide's existing triggers. The independent preview runs it on each visit; Undo removes it." : editing ? $"Changes this {phrase} in place; its position stays. Undo restores it." : $"Adds one \"Adjust variable when the user clicks {objectName}\" trigger after the object's existing triggers. The independent preview runs it; Undo removes it.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 8, 0, 15) });
        body.Children.Add(new TextBlock { Text = "Number variable", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) }); body.Children.Add(VariableInput);
        body.Children.Add(new TextBlock { Text = "Operation", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 13, 0, 5) }); body.Children.Add(OperationInput);
        body.Children.Add(new TextBlock { Text = "Value", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 13, 0, 5) }); body.Children.Add(LiteralInput);
        body.Children.Add(ValidationText);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
        row.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) });
        var add = new Button { Content = editing ? "Save action" : "Add action", IsDefault = true, Padding = new Thickness(14, 7, 14, 7) };
        add.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; row.Children.Add(add); body.Children.Add(row); Content = body;
    }

    public bool TryAccept()
    {
        VariableName = null; Literal = null;
        if (VariableInput.SelectedItem is not string variable) { ValidationText.Text = "Choose a Number variable."; return false; }
        if (OperationInput.SelectedItem is not NumberOperationChoice choice) { ValidationText.Text = "Choose an operation."; return false; }
        if (!double.TryParse(LiteralInput.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var literal) || !double.IsFinite(literal))
        {
            ValidationText.Text = "Enter one finite Number using a period for the decimal separator."; return false;
        }
        VariableName = variable; Operation = choice.Operation; Literal = literal; ValidationText.Text = ""; return true;
    }
}
