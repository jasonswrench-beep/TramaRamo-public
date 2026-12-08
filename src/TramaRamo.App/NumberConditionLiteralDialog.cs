using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

/// <summary>Edits the comparison and literal of one stored Number condition. The variable and trigger stay unchanged.</summary>
public sealed class NumberConditionLiteralDialog : Window
{
    public ComboBox OperatorInput { get; } = new() { DisplayMemberPath = nameof(NumberComparisonChoice.Label) };
    public TextBox LiteralInput { get; } = new();
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public StoryNumberComparison Comparison { get; private set; }
    public double? Literal { get; private set; }

    public NumberConditionLiteralDialog(StoryNumberEqualsConditionItem condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        Title = "Edit Number condition"; Width = 500; Height = 380; MinWidth = 430; MinHeight = 345;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        Comparison = condition.Operator;
        OperatorInput.ItemsSource = NumberComparisonChoice.All;
        OperatorInput.SelectedItem = NumberComparisonChoice.All.Single(choice => choice.Comparison == condition.Operator);
        LiteralInput.Text = condition.Literal.ToString("R", CultureInfo.InvariantCulture); LiteralInput.SelectAll();
        AutomationProperties.SetName(OperatorInput, $"Comparison for {condition.VariableName}");
        AutomationProperties.SetHelpText(OperatorInput, "Equal, not equal, less than, greater than, or either or-equal form.");
        AutomationProperties.SetName(LiteralInput, $"Finite comparison literal for {condition.VariableName}");
        AutomationProperties.SetHelpText(LiteralInput, "Changes only the stored comparison and finite literal. The variable and trigger remain unchanged.");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Edit Number condition", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = condition.VariableName, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 5) });
        body.Children.Add(OperatorInput);
        body.Children.Add(new TextBlock { Text = "Literal", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 5) });
        body.Children.Add(LiteralInput);
        body.Children.Add(new TextBlock { Text = "Only the stored comparison and finite literal change. The separately opted-in exact relative-navigation preview subset can evaluate this condition.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 9, 0, 0) });
        body.Children.Add(ValidationText);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
        row.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) });
        var apply = new Button { Content = "Apply condition", IsDefault = true, Padding = new Thickness(14, 7, 14, 7) };
        apply.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; row.Children.Add(apply); body.Children.Add(row); Content = body;
    }

    public bool TryAccept()
    {
        if (OperatorInput.SelectedItem is not NumberComparisonChoice choice)
        {
            Literal = null; ValidationText.Text = "Choose a comparison."; return false;
        }
        if (!double.TryParse(LiteralInput.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var literal) || !double.IsFinite(literal))
        {
            Literal = null; ValidationText.Text = "Enter one finite Number using a period for the decimal separator."; return false;
        }
        Comparison = choice.Comparison; Literal = literal; ValidationText.Text = ""; return true;
    }
}
