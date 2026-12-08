using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private void FormatText_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _selectedObjectIds.Count != 1 || _object?.IsEditableText != true || _project == null || !ResolveDrafts()) return;
        var item = _object!; var index = _runIndex;
        var run = item.TextRuns.FirstOrDefault(r => r.Index == index) ?? item.TextRuns.First();
        var dialog = new Window { Owner = this, Title = "Format text", Width = 420, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, Background = System.Windows.Media.Brushes.White };
        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock { Text = index < 0 ? "Format all text in this object" : $"Format run {index + 1}", FontSize = 19, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = item.TextSource, Margin = new Thickness(0, 5, 0, 12) });
        panel.Children.Add(new TextBlock { Text = "Font family" });
        var family = new ComboBox { IsEditable = true, Text = run.FontFamily, ItemsSource = System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(f => f).ToArray(), Margin = new Thickness(0, 4, 0, 10) }; panel.Children.Add(family);
        panel.Children.Add(new TextBlock { Text = "Size (points)" });
        var size = new TextBox { Text = run.FontSize.ToString(CultureInfo.CurrentCulture), Margin = new Thickness(0, 4, 0, 10) }; panel.Children.Add(size);
        CheckBox Toggle(string label, Func<StoryTextRun, bool> property)
        {
            var values = item.TextRuns.Where(r => index < 0 || r.Index == index).Select(property).Distinct().ToArray();
            var toggle = new CheckBox { Content = label, IsThreeState = index < 0, IsChecked = values.Length == 1 ? values[0] : null, Margin = new Thickness(0, 3, 0, 3) }; panel.Children.Add(toggle); return toggle;
        }
        var bold = Toggle("Bold", r => r.Bold); var italic = Toggle("Italic", r => r.Italic);
        var underline = Toggle("Underline", r => r.Underline); var strike = Toggle("Strikethrough", r => r.Strikeout);
        panel.Children.Add(new TextBlock { Text = "Text color (#RRGGBB or #AARRGGBB)", Margin = new Thickness(0, 10, 0, 4) });
        var color = new TextBox { Text = run.Color }; panel.Children.Add(color);
        var help = new TextBlock { Text = "Only changed fields are applied. An indeterminate check keeps mixed formatting. State-specific styles remain independent.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 8) }; panel.Children.Add(help);
        var apply = new Button { Content = "Apply formatting", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) }; panel.Children.Add(apply);
        apply.Click += (_, _) =>
        {
            try
            {
                if (!double.TryParse(size.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var points) || !double.IsFinite(points)) throw new ArgumentException("Enter a valid font size.");
                bool? Changed(CheckBox toggle, Func<StoryTextRun, bool> property) => item.TextRuns.Where(r => index < 0 || r.Index == index).All(r => property(r) == toggle.IsChecked) ? null : toggle.IsChecked;
                var style = new StoryTextStyle(family.Text == run.FontFamily ? null : family.Text, points == run.FontSize ? null : points,
                    Changed(bold, r => r.Bold), Changed(italic, r => r.Italic), Changed(underline, r => r.Underline), Changed(strike, r => r.Strikeout), color.Text == run.Color ? null : color.Text);
                _project.UpdateTextStyle(item, index, style); ReferenceCheck.IsChecked = false;
                RefreshProject(_slide?.PartName, item.Id, item.LayerId, index); dialog.Close(); SetStatus("Text formatting applied. Undo restores the previous style.");
            }
            catch (Exception error) { help.Text = error.Message; }
        };
        dialog.Content = panel; dialog.ShowDialog();
    }
}
