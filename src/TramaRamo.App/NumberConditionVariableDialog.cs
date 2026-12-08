using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class NumberConditionVariableDialog : Window
{
    public ComboBox VariableInput { get; } = new() { DisplayMemberPath = nameof(StoryNumberConditionVariable.Name) };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    public StoryNumberConditionVariable? Variable { get; private set; }

    public NumberConditionVariableDialog(IReadOnlyList<StoryNumberConditionVariable> variables, StoryNumberEqualsConditionItem condition)
    {
        ArgumentNullException.ThrowIfNull(variables); ArgumentNullException.ThrowIfNull(condition);
        Title = "Change Number condition variable"; Width = 520; Height = 320; MinWidth = 450; MinHeight = 285;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        VariableInput.ItemsSource = variables;
        VariableInput.SelectedItem = variables.FirstOrDefault(item => item.Id.Equals(condition.VariableId, StringComparison.OrdinalIgnoreCase));
        AutomationProperties.SetName(VariableInput, "Number variable for selected Number condition");
        AutomationProperties.SetHelpText(VariableInput, "Retargets only the stored variable reference. The condition identities, comparison, literal and trigger remain unchanged.");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Change condition variable", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "Number variable", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 5) });
        body.Children.Add(VariableInput);
        body.Children.Add(new TextBlock { Text = $"The stored literal remains {condition.Literal.ToString("R", CultureInfo.InvariantCulture)}. Only another eligible non-random user Number variable can be selected.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 9, 0, 0) });
        body.Children.Add(ValidationText);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
        row.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) });
        var apply = new Button { Content = "Apply variable", IsDefault = true, Padding = new Thickness(14, 7, 14, 7) };
        apply.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; row.Children.Add(apply); body.Children.Add(row); Content = body;
    }

    public bool TryAccept()
    {
        if (VariableInput.SelectedItem is not StoryNumberConditionVariable variable)
        {
            Variable = null; ValidationText.Text = "Choose one eligible Number variable."; return false;
        }
        Variable = variable; ValidationText.Text = ""; return true;
    }
}
