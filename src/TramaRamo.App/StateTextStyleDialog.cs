using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class StateTextStyleDialog : Window
{
    private sealed record TargetChoice(int Index, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly IReadOnlyList<StoryTextRun> _runs;
    public ComboBox TargetInput { get; } = new();
    public ComboBox FontFamilyInput { get; } = new() { IsEditable = true };
    public TextBox FontSizeInput { get; } = new();
    public CheckBox BoldInput { get; } = new() { Content = "Bold", IsThreeState = true };
    public CheckBox ItalicInput { get; } = new() { Content = "Italic", IsThreeState = true };
    public CheckBox UnderlineInput { get; } = new() { Content = "Underline", IsThreeState = true };
    public CheckBox StrikeoutInput { get; } = new() { Content = "Strikethrough", IsThreeState = true };
    public TextBox ColorInput { get; } = new();
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
    public Button ApplyButton { get; } = new() { Content = "Apply state formatting", IsDefault = true, Padding = new Thickness(14, 8, 14, 8) };
    // Hides FrameworkElement.Style on purpose: this is the accepted text style, and callers and tests use this name.
    public new StoryTextStyle? Style { get; private set; }
    public int RunIndex { get; private set; } = -1;

    public StateTextStyleDialog(string stateName, StoryStateText text)
    {
        Title = "Format state text"; Width = 520; Height = 600; MinWidth = 440; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        _runs = text.TextRuns;
        FontFamilyInput.ItemsSource = Fonts.SystemFontFamilies.Select(family => family.Source).OrderBy(value => value).ToArray();
        TargetInput.ItemsSource = new[] { new TargetChoice(-1, "All mapped runs") }.Concat(_runs.Select(run =>
            new TargetChoice(run.Index, $"Run {run.Index + 1}: {(run.Text.Length > 48 ? run.Text[..48] + "…" : run.Text)}"))).ToArray();
        TargetInput.SelectedIndex = 0;
        TargetInput.SelectionChanged += (_, _) => LoadTargetValues();
        LoadTargetValues();
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = $"Format {stateName} state text", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "Formatting applies only to this stored state. Choose all mapped runs or one exact run; leave a mixed field blank or indeterminate to preserve it.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12) });
        void Field(string label, Control input)
        { AutomationProperties.SetName(input, label); body.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) }); body.Children.Add(input); }
        Field("Apply state text formatting to", TargetInput);
        Field("State text font family", FontFamilyInput); Field("State text font size in points", FontSizeInput);
        foreach (var option in new[] { BoldInput, ItalicInput, UnderlineInput, StrikeoutInput }) { option.Margin = new Thickness(0, 7, 0, 0); body.Children.Add(option); }
        Field("State text color (#RRGGBB or #AARRGGBB)", ColorInput); body.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) });
        ApplyButton.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; buttons.Children.Add(ApplyButton); body.Children.Add(buttons);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private void LoadTargetValues()
    {
        var choice = TargetInput.SelectedItem as TargetChoice;
        var runs = choice is { Index: >= 0 } ? _runs.Where(run => run.Index == choice.Index).ToArray() : _runs.ToArray();
        string CommonString(Func<StoryTextRun, string> property) => runs.Select(property).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() is [var value] ? value : "";
        double? CommonNumber(Func<StoryTextRun, double> property) => runs.Select(property).Distinct().ToArray() is [var value] ? value : null;
        bool? CommonBool(Func<StoryTextRun, bool> property) => runs.Select(property).Distinct().ToArray() is [var value] ? value : null;
        FontFamilyInput.Text = CommonString(run => run.FontFamily);
        FontSizeInput.Text = CommonNumber(run => run.FontSize)?.ToString(CultureInfo.CurrentCulture) ?? "";
        BoldInput.IsChecked = CommonBool(run => run.Bold); ItalicInput.IsChecked = CommonBool(run => run.Italic);
        UnderlineInput.IsChecked = CommonBool(run => run.Underline); StrikeoutInput.IsChecked = CommonBool(run => run.Strikeout);
        ColorInput.Text = CommonString(run => run.Color);
    }

    public bool TryAccept()
    {
        try
        {
            if (TargetInput.SelectedItem is not TargetChoice target || target.Index < -1 || (target.Index >= 0 && _runs.All(run => run.Index != target.Index)))
                throw new ArgumentException("Choose all mapped runs or one available state text run.");
            var family = string.IsNullOrWhiteSpace(FontFamilyInput.Text) ? null : FontFamilyInput.Text.Trim();
            if (family != null && family.Length > 250) throw new ArgumentException("Enter a font family from 1 to 250 characters.");
            if (family != null) System.Xml.XmlConvert.VerifyXmlChars(family);
            double? size = null;
            if (!string.IsNullOrWhiteSpace(FontSizeInput.Text))
            {
                if (!double.TryParse(FontSizeInput.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var parsed) || !double.IsFinite(parsed))
                    throw new ArgumentException("Enter a valid font size or leave the field blank to preserve mixed sizes.");
                if (parsed is < 1 or > 1000) throw new ArgumentException("Font size must be from 1 to 1000 points.");
                size = parsed;
            }
            var color = string.IsNullOrWhiteSpace(ColorInput.Text) ? null : ColorInput.Text.Trim();
            if (color != null && (!color.StartsWith('#') || color.Length is not (7 or 9) || !color.AsSpan(1).ToArray().All(Uri.IsHexDigit)))
                throw new ArgumentException("Use a text color in #RRGGBB or #AARRGGBB form, or leave it blank to preserve mixed colors.");
            Style = new(family, size, BoldInput.IsChecked, ItalicInput.IsChecked, UnderlineInput.IsChecked, StrikeoutInput.IsChecked, color);
            RunIndex = target.Index;
            ValidationText.Text = ""; return true;
        }
        catch (Exception error) when (error is ArgumentException or System.Xml.XmlException) { Style = null; ValidationText.Text = error.Message; return false; }
    }
}
