using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

/// <summary>One entry in the True/False value list, read as its word.</summary>
public sealed record TrueFalseValueChoice(bool Value)
{
    public string Label => Value ? "True" : "False";
    public override string ToString() => Label;
    public static IReadOnlyList<TrueFalseValueChoice> All { get; } = [new(true), new(false)];
}

/// <summary>
/// Round 75: adds or edits one "True/False variable equals True or False" trigger condition. With a join list it also asks
/// whether the new condition joins the trigger's others with AND or OR.
/// </summary>
public sealed class TrueFalseConditionDialog : Window
{
    public ComboBox VariableInput { get; } = new() { DisplayMemberPath = "Name", MinWidth = 340 };
    public ComboBox ValueInput { get; } = new() { DisplayMemberPath = nameof(TrueFalseValueChoice.Label), MinWidth = 340 };
    public ComboBox JoinInput { get; } = new() { MinWidth = 340 };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public StoryTrueFalseConditionVariable? Variable { get; private set; }
    public bool Value { get; private set; } = true;
    public StoryConditionJoin Join { get; private set; } = StoryConditionJoin.And;

    public TrueFalseConditionDialog(IReadOnlyList<StoryTrueFalseConditionVariable> variables, string title,
        StoryNumberEqualsConditionItem? existing = null, IReadOnlyList<StoryConditionJoin>? joins = null)
    {
        Title = title; Width = 510; Height = joins is { Count: > 0 } ? 440 : 380; MinWidth = 440; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        VariableInput.ItemsSource = variables;
        VariableInput.SelectedItem = variables.FirstOrDefault(variable => existing != null && variable.Id.Equals(existing.VariableId, StringComparison.OrdinalIgnoreCase))
            ?? variables.FirstOrDefault();
        ValueInput.ItemsSource = TrueFalseValueChoice.All; ValueInput.SelectedIndex = existing?.TrueFalseValue == false ? 1 : 0;
        AutomationProperties.SetName(VariableInput, "True/False variable for condition");
        AutomationProperties.SetHelpText(VariableInput, "Only closed non-random user True/False variables are available.");
        AutomationProperties.SetName(ValueInput, "Value the True/False variable must have");
        AutomationProperties.SetHelpText(ValueInput, "The condition holds when the variable equals this value.");
        AutomationProperties.SetName(JoinInput, "How the new condition joins the trigger's other conditions");
        AutomationProperties.SetHelpText(JoinInput, "AND: the trigger runs only when all its conditions hold. OR: it runs when any one holds.");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = existing == null
                ? "Add one stored condition to the selected direct slide-navigation action: it holds when the variable equals the value."
                : "Change which variable the stored condition tests, or the value it must have. Its identities and trigger stay unchanged.",
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 8, 0, 15) });
        body.Children.Add(new TextBlock { Text = "True/False variable", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) }); body.Children.Add(VariableInput);
        body.Children.Add(new TextBlock { Text = "Must equal", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 13, 0, 5) }); body.Children.Add(ValueInput);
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
        if (VariableInput.SelectedItem is not StoryTrueFalseConditionVariable variable)
        {
            Variable = null; ValidationText.Text = "Choose a True/False variable."; return false;
        }
        if (ValueInput.SelectedItem is not TrueFalseValueChoice choice)
        {
            Variable = null; ValidationText.Text = "Choose True or False."; return false;
        }
        Variable = variable; Value = choice.Value;
        Join = JoinInput.SelectedItem as string == "OR" ? StoryConditionJoin.Or : StoryConditionJoin.And;
        ValidationText.Text = ""; return true;
    }
}
