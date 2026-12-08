using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private static string NormalizeText(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    private void FindReplace_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _project == null || !ResolveDrafts()) return;
        var dialog = new Window { Owner = this, Title = "Find and replace text", Width = 690, Height = 590, MinWidth = 540, MinHeight = 420,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = System.Windows.Media.Brushes.White };
        var panel = new DockPanel { Margin = new Thickness(20) };
        var top = new StackPanel(); DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
        top.Children.Add(new TextBlock { Text = "Find in slide and layer objects", FontSize = 20, FontWeight = FontWeights.SemiBold });
        TextBox Labelled(string label, TextBox box, double spaceAbove)
        {
            // A Label with Target gives the field its spoken name and an Alt access key.
            var caption = new Label { Content = label, Target = box, Padding = new Thickness(0, spaceAbove, 0, 4) };
            System.Windows.Automation.AutomationProperties.SetLabeledBy(box, caption);
            top.Children.Add(caption); top.Children.Add(box); return box;
        }
        var find = Labelled("_Find", new TextBox { Text = SearchBox.Text }, 14);
        var replacement = Labelled("_Replace with", new TextBox(), 10);
        var matchCase = new CheckBox { Content = "Match case", Margin = new Thickness(0, 10, 0, 10) }; top.Children.Add(matchCase);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) }; top.Children.Add(actions);
        var search = new Button { Content = "Find all", IsDefault = true }; actions.Children.Add(search); // Enter in a field runs Find all
        var replace = new Button { Content = "Replace all", Margin = new Thickness(8, 0, 0, 0), IsEnabled = false }; actions.Children.Add(replace);
        var open = new Button { Content = "Open selected", Margin = new Thickness(8, 0, 0, 0), IsEnabled = false }; actions.Children.Add(open);
        var status = new LiveTextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) }; // match counts and errors are announced
        DockPanel.SetDock(status, Dock.Bottom); panel.Children.Add(status);
        var results = new ListBox { HorizontalContentAlignment = HorizontalAlignment.Stretch }; panel.Children.Add(results);
        System.Windows.Automation.AutomationProperties.SetName(results, "Matches");
        void Search()
        {
            results.Items.Clear(); replace.IsEnabled = false; open.IsEnabled = false;
            if (string.IsNullOrWhiteSpace(find.Text)) { status.Text = "Enter the text to find."; return; }
            try
            {
                var matches = _project.FindText(find.Text, matchCase.IsChecked == true);
                foreach (var match in matches)
                    results.Items.Add(new ListBoxItem { Tag = match, Content = new TextBlock { Text = $"{match.SlideName} / {match.ObjectName}{(match.CanReplace ? "" : " (read-only)")}\n{match.Excerpt}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3) } });
                replace.IsEnabled = matches.Any(m => m.CanReplace);
                status.Text = $"{Counted.Of(matches.Count, "match", "matches")}; {matches.Count(m => !m.CanReplace)} read-only. Replacement keeps surrounding styles and is one undo action.";
            }
            catch (Exception error) { status.Text = error.Message; }
        }
        void Open()
        {
            if (results.SelectedItem is not ListBoxItem { Tag: StoryTextMatch match }) return;
            var slide = _project.Slides.Single(s => s.PartName == match.SlidePartName);
            dialog.Close(); SetSlide(slide, match.LayerId, match.ObjectId, -1); SetWorkspaceMode(false);
            InspectorTabs.SelectedIndex = 1; TextEditor.Focus(); TextEditor.Select(match.Start, match.Length); RestoreSelectionVisuals();
        }
        search.Click += (_, _) => Search();
        find.TextChanged += (_, _) => { replace.IsEnabled = false; status.Text = "Choose Find all to refresh matches."; };
        matchCase.Checked += (_, _) => replace.IsEnabled = false; matchCase.Unchecked += (_, _) => replace.IsEnabled = false;
        results.SelectionChanged += (_, _) => open.IsEnabled = results.SelectedItem != null;
        results.MouseDoubleClick += (_, _) => Open(); open.Click += (_, _) => Open();
        replace.Click += (_, _) =>
        {
            try
            {
                var result = _project.ReplaceText(find.Text, replacement.Text, matchCase.IsChecked == true);
                ReferenceCheck.IsChecked = false; RefreshProject(); Search();
                status.Text = $"Replaced {Counted.Of(result.Replaced, "match", "matches")} in {Counted.Of(result.ObjectsChanged, "object", "objects")}; {Counted.Of(result.ReadOnlyMatches, "read-only match", "read-only matches")} skipped. Undo restores the entire replacement.";
                SetStatus(status.Text);
            }
            catch (Exception error) { status.Text = "Replacement rolled back: " + error.Message; }
        };
        dialog.Content = panel; dialog.Loaded += (_, _) => { find.Focus(); find.SelectAll(); if (!string.IsNullOrWhiteSpace(find.Text)) Search(); };
        dialog.ShowDialog();
    }
}
