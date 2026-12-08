using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

/// <summary>One entry in a Number comparison list, read as words with the symbol, for example "is less than (&lt;)".</summary>
public sealed record NumberComparisonChoice(StoryNumberComparison Comparison)
{
    public string Label => $"{StoryNumberComparisons.Words(Comparison)} ({StoryNumberComparisons.Symbol(Comparison)})";
    public override string ToString() => Label;
    public static IReadOnlyList<NumberComparisonChoice> All { get; } = StoryNumberComparisons.All.Select(item => new NumberComparisonChoice(item)).ToArray();
}

public sealed class NumberConditionDialog : Window
{
    public ComboBox VariableInput { get; } = new() { DisplayMemberPath = "Name", MinWidth = 340 };
    public ComboBox OperatorInput { get; } = new() { DisplayMemberPath = nameof(NumberComparisonChoice.Label), MinWidth = 340 };
    public TextBox LiteralInput { get; } = new() { Text = "0" };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public StoryNumberConditionVariable? Variable { get; private set; }
    public StoryNumberComparison Comparison { get; private set; } = StoryNumberComparison.Equal;
    public double? Literal { get; private set; }

    public NumberConditionDialog(IReadOnlyList<StoryNumberConditionVariable> variables)
    {
        Title = "Add Number condition"; Width = 510; Height = 420; MinWidth = 440; MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        VariableInput.ItemsSource = variables; VariableInput.SelectedItem = variables.FirstOrDefault();
        OperatorInput.ItemsSource = NumberComparisonChoice.All; OperatorInput.SelectedIndex = 0;
        AutomationProperties.SetName(VariableInput, "Number variable for condition");
        AutomationProperties.SetHelpText(VariableInput, "Only closed non-random user Number variables are available.");
        AutomationProperties.SetName(OperatorInput, "Comparison for Number condition");
        AutomationProperties.SetHelpText(OperatorInput, "Equal, not equal, less than, greater than, or either or-equal form.");
        AutomationProperties.SetName(LiteralInput, "Finite literal value for Number condition");
        AutomationProperties.SetHelpText(LiteralInput, "Enter one finite Number using a period for the decimal separator.");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Add Number condition", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "Add one stored condition to the selected direct slide-navigation action. Only the separately opted-in exact relative-navigation preview subset can evaluate it.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 8, 0, 15) });
        body.Children.Add(new TextBlock { Text = "Number variable", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) }); body.Children.Add(VariableInput);
        body.Children.Add(new TextBlock { Text = "Comparison", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 13, 0, 5) }); body.Children.Add(OperatorInput);
        body.Children.Add(new TextBlock { Text = "Literal", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 13, 0, 5) }); body.Children.Add(LiteralInput);
        body.Children.Add(ValidationText);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
        row.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) });
        var add = new Button { Content = "Add condition", IsDefault = true, Padding = new Thickness(14, 7, 14, 7) };
        add.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; row.Children.Add(add); body.Children.Add(row); Content = body;
    }

    public bool TryAccept()
    {
        if (VariableInput.SelectedItem is not StoryNumberConditionVariable variable)
        {
            Variable = null; Literal = null; ValidationText.Text = "Choose a Number variable."; return false;
        }
        if (OperatorInput.SelectedItem is not NumberComparisonChoice choice)
        {
            Variable = null; Literal = null; ValidationText.Text = "Choose a comparison."; return false;
        }
        if (!double.TryParse(LiteralInput.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var literal) || !double.IsFinite(literal))
        {
            Variable = null; Literal = null; ValidationText.Text = "Enter one finite Number using a period for the decimal separator."; return false;
        }
        Variable = variable; Comparison = choice.Comparison; Literal = literal; ValidationText.Text = ""; return true;
    }
}
