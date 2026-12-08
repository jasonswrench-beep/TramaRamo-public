using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

/// <summary>One entry in a variable list of the comparison dialog, read with its type, for example "Score (Number)".</summary>
public sealed record ComparisonVariableChoice(StoryComparisonVariable Variable)
{
    public string Label => Variable.Name + " (" + (Variable.Type switch
    {
        StoryConditionVariableType.Number => "Number",
        StoryConditionVariableType.TrueFalse => "True/False",
        _ => "Text"
    }) + ")";
    public override string ToString() => Label;
}

/// <summary>
/// Round 78: adds or edits one trigger condition that compares a variable with another variable of the same type, the
/// way Storyline's Trigger Wizard does when "value" is switched to "variable". The operator list follows the first
/// variable's type (six Number comparisons, four Text comparisons, or equality for True/False), and the second list
/// offers only the other variables of that type. With a join list it also asks whether the new condition joins the
/// trigger's others with AND or OR.
/// </summary>
public sealed class VariableComparisonDialog : Window
{
    private readonly Func<string, IReadOnlyList<StoryComparisonVariable>> _partners;
    public ComboBox VariableInput { get; } = new() { DisplayMemberPath = nameof(ComparisonVariableChoice.Label), MinWidth = 340 };
    public ComboBox ComparisonInput { get; } = new() { DisplayMemberPath = nameof(StoryComparisonOperator.Label), MinWidth = 340 };
    public ComboBox OtherVariableInput { get; } = new() { DisplayMemberPath = nameof(ComparisonVariableChoice.Label), MinWidth = 340 };
    public ComboBox JoinInput { get; } = new() { MinWidth = 340 };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public StoryComparisonVariable? Variable { get; private set; }
    public StoryComparisonVariable? OtherVariable { get; private set; }
    public string Token { get; private set; } = "eq";
    public StoryConditionJoin Join { get; private set; } = StoryConditionJoin.And;

    public VariableComparisonDialog(IReadOnlyList<StoryComparisonVariable> variables, Func<string, IReadOnlyList<StoryComparisonVariable>> partners, string title,
        StoryNumberEqualsConditionItem? existing = null, IReadOnlyList<StoryConditionJoin>? joins = null)
    {
        _partners = partners;
        Title = title; Width = 510; Height = joins is { Count: > 0 } ? 510 : 450; MinWidth = 440; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        var choices = variables.Select(variable => new ComparisonVariableChoice(variable)).ToArray();
        VariableInput.ItemsSource = choices;
        VariableInput.SelectedItem = choices.FirstOrDefault(choice => existing != null && choice.Variable.Id.Equals(existing.VariableId, StringComparison.OrdinalIgnoreCase))
            ?? choices.FirstOrDefault();
        RefreshDependentLists(existing?.OperatorToken, existing?.OtherVariableId);
        VariableInput.SelectionChanged += (_, _) => RefreshDependentLists((ComparisonInput.SelectedItem as StoryComparisonOperator)?.Token,
            (OtherVariableInput.SelectedItem as ComparisonVariableChoice)?.Variable.Id);
        AutomationProperties.SetName(VariableInput, "Variable for comparison");
        AutomationProperties.SetHelpText(VariableInput, "Only closed non-random user variables that have another variable of the same type are available.");
        AutomationProperties.SetName(ComparisonInput, "How the two variables are compared");
        AutomationProperties.SetHelpText(ComparisonInput, "The comparisons offered for the first variable's type.");
        AutomationProperties.SetName(OtherVariableInput, "Variable to compare with");
        AutomationProperties.SetHelpText(OtherVariableInput, "Only the other variables of the same type are available.");
        AutomationProperties.SetName(JoinInput, "How the new condition joins the trigger's other conditions");
        AutomationProperties.SetHelpText(JoinInput, "AND: the trigger runs only when all its conditions hold. OR: it runs when any one holds.");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = existing == null
                ? "Add one stored condition to the selected direct slide-navigation action: it compares a variable with another variable of the same type."
                : "Change which variables the stored condition compares, or how. Its identities, join and trigger stay unchanged.",
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 8, 0, 15) });
        body.Children.Add(new TextBlock { Text = "Variable", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) }); body.Children.Add(VariableInput);
        body.Children.Add(new TextBlock { Text = "Comparison", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 13, 0, 5) }); body.Children.Add(ComparisonInput);
        body.Children.Add(new TextBlock { Text = "Compare with variable", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 13, 0, 5) }); body.Children.Add(OtherVariableInput);
        if (joins is { Count: > 0 })
        {
            JoinInput.ItemsSource = joins.Select(join => join == StoryConditionJoin.Or ? "OR" : "AND").ToArray(); JoinInput.SelectedIndex = 0;
            body.Children.Add(new TextBlock { Text = "Join with the trigger's other conditions", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 13, 0, 5) });
            body.Children.Add(JoinInput);
        }
        body.Children.Add(ValidationText);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
        row.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) });
        var accept = new Button { Content = existing == null ? "Add condition" : "Save condition", IsDefault = true, Padding = new Thickness(14, 7, 14, 7) };
        accept.Click += (_, _) => { if (TryAccept() && IsVisible) { try { DialogResult = true; } catch (InvalidOperationException) { Close(); } } };
        row.Children.Add(accept); body.Children.Add(row); Content = body;
    }

    // The operator and partner lists follow the first variable's type; a prior choice is kept when it is still offered.
    private void RefreshDependentLists(string? token, string? otherId)
    {
        if (VariableInput.SelectedItem is not ComparisonVariableChoice selected)
        {
            ComparisonInput.ItemsSource = Array.Empty<StoryComparisonOperator>(); OtherVariableInput.ItemsSource = Array.Empty<ComparisonVariableChoice>(); return;
        }
        var operators = StoryVariableComparisons.Operators(selected.Variable.Type);
        ComparisonInput.ItemsSource = operators;
        ComparisonInput.SelectedItem = operators.FirstOrDefault(choice => choice.Token == token) ?? operators[0];
        var partners = _partners(selected.Variable.Id).Select(variable => new ComparisonVariableChoice(variable)).ToArray();
        OtherVariableInput.ItemsSource = partners;
        OtherVariableInput.SelectedItem = partners.FirstOrDefault(choice => choice.Variable.Id.Equals(otherId, StringComparison.OrdinalIgnoreCase)) ?? partners.FirstOrDefault();
    }

    public bool TryAccept()
    {
        Variable = OtherVariable = null;
        if (VariableInput.SelectedItem is not ComparisonVariableChoice variable) { ValidationText.Text = "Choose a variable."; return false; }
        if (ComparisonInput.SelectedItem is not StoryComparisonOperator comparison || !StoryVariableComparisons.IsOperator(variable.Variable.Type, comparison.Token))
        { ValidationText.Text = "Choose a comparison."; return false; }
        if (OtherVariableInput.SelectedItem is not ComparisonVariableChoice other || other.Variable.Type != variable.Variable.Type
            || other.Variable.Id.Equals(variable.Variable.Id, StringComparison.OrdinalIgnoreCase))
        { ValidationText.Text = "Choose another variable of the same type to compare with."; return false; }
        Variable = variable.Variable; OtherVariable = other.Variable; Token = comparison.Token;
        Join = JoinInput.SelectedItem as string == "OR" ? StoryConditionJoin.Or : StoryConditionJoin.And;
        ValidationText.Text = ""; return true;
    }
}
