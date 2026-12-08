using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

/// <summary>One entry in the Text comparison list, read as the words Storyline's Trigger Wizard shows.</summary>
public sealed record TextComparisonChoice(StoryTextComparison Comparison)
{
    public string Label => StoryTextComparisons.Label(Comparison);
    public override string ToString() => Label;
    public static IReadOnlyList<TextComparisonChoice> All { get; } = StoryTextComparisons.All.Select(comparison => new TextComparisonChoice(comparison)).ToArray();
}

/// <summary>
/// Round 77: adds or edits one "Text variable compared with a text" trigger condition: equal or not equal, optionally
/// ignoring case. With a join list it also asks whether the new condition joins the trigger's others with AND or OR.
/// </summary>
public sealed class TextConditionDialog : Window
{
    public ComboBox VariableInput { get; } = new() { DisplayMemberPath = "Name", MinWidth = 340 };
    public ComboBox ComparisonInput { get; } = new() { DisplayMemberPath = nameof(TextComparisonChoice.Label), MinWidth = 340 };
    public TextBox ConditionTextInput { get; } = new() { MinWidth = 340, MaxLength = StoryProject.MaxConditionTextLength, AcceptsReturn = false, AcceptsTab = false };
    public ComboBox JoinInput { get; } = new() { MinWidth = 340 };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public StoryTextConditionVariable? Variable { get; private set; }
    public StoryTextComparison Comparison { get; private set; } = StoryTextComparison.Equal;
    public string Text { get; private set; } = "";
    public StoryConditionJoin Join { get; private set; } = StoryConditionJoin.And;

    public TextConditionDialog(IReadOnlyList<StoryTextConditionVariable> variables, string title,
        StoryNumberEqualsConditionItem? existing = null, IReadOnlyList<StoryConditionJoin>? joins = null)
    {
        Title = title; Width = 510; Height = joins is { Count: > 0 } ? 510 : 450; MinWidth = 440; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        VariableInput.ItemsSource = variables;
        VariableInput.SelectedItem = variables.FirstOrDefault(variable => existing != null && variable.Id.Equals(existing.VariableId, StringComparison.OrdinalIgnoreCase))
            ?? variables.FirstOrDefault();
        ComparisonInput.ItemsSource = TextComparisonChoice.All;
        ComparisonInput.SelectedIndex = existing?.TextOperator is { } current ? StoryTextComparisons.All.ToList().IndexOf(current) : 0;
        ConditionTextInput.Text = existing?.TextValue ?? "";
        AutomationProperties.SetName(VariableInput, "Text variable for condition");
        AutomationProperties.SetHelpText(VariableInput, "Only closed non-random user Text variables are available.");
        AutomationProperties.SetName(ComparisonInput, "How the variable is compared with the text");
        AutomationProperties.SetHelpText(ComparisonInput, "Equal or not equal; the ignore-case forms treat capital and small letters alike.");
        AutomationProperties.SetName(ConditionTextInput, "Text to compare with");
        AutomationProperties.SetHelpText(ConditionTextInput, $"One line of at most {StoryProject.MaxConditionTextLength} characters. Leave it empty to compare with blank text.");
        AutomationProperties.SetName(JoinInput, "How the new condition joins the trigger's other conditions");
        AutomationProperties.SetHelpText(JoinInput, "AND: the trigger runs only when all its conditions hold. OR: it runs when any one holds.");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = existing == null
                ? "Add one stored condition to the selected direct slide-navigation action: it compares a Text variable with the text."
                : "Change which variable the stored condition tests, how it compares, or the text. Its identities and trigger stay unchanged.",
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 8, 0, 15) });
        body.Children.Add(new TextBlock { Text = "Text variable", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) }); body.Children.Add(VariableInput);
        body.Children.Add(new TextBlock { Text = "Comparison", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 13, 0, 5) }); body.Children.Add(ComparisonInput);
        body.Children.Add(new TextBlock { Text = "Text (empty means blank)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 13, 0, 5) }); body.Children.Add(ConditionTextInput);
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

    public bool TryAccept()
    {
        Variable = null;
        if (VariableInput.SelectedItem is not StoryTextConditionVariable variable) { ValidationText.Text = "Choose a Text variable."; return false; }
        if (ComparisonInput.SelectedItem is not TextComparisonChoice choice) { ValidationText.Text = "Choose a comparison."; return false; }
        var text = ConditionTextInput.Text ?? "";
        if (!StoryProject.IsValidConditionText(text))
        {
            ValidationText.Text = $"Enter one line of at most {StoryProject.MaxConditionTextLength} characters without tabs or other control characters.";
            return false;
        }
        Variable = variable; Comparison = choice.Comparison; Text = text;
        Join = JoinInput.SelectedItem as string == "OR" ? StoryConditionJoin.Or : StoryConditionJoin.And;
        ValidationText.Text = ""; return true;
    }
}
