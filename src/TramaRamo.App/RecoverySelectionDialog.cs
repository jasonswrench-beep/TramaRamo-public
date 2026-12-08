using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class RecoverySelectionDialog : Window
{
    private sealed record Choice(StoryRecoverySelectionItem Item, string Display)
    {
        public override string ToString() => Display;
    }
    public ListBox CandidateList { get; } = new() { MinHeight = 150 };
    public TextBlock WarningText { get; } = new LiveTextBlock() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) };
    public TextBox EvidenceText { get; } = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MinHeight = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8) };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    public Button ChooseButton { get; } = new() { Content = "Choose restore location…", IsDefault = true, IsEnabled = false, Padding = new Thickness(14, 8, 14, 8) };
    public Button ReviewOldCopiesButton { get; } = new() { Content = "Review old copies…", Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) };
    public Guid? SelectedRecoveryId { get; private set; }
    public bool ReviewOldCopiesRequested { get; private set; }

    public RecoverySelectionDialog(StoryRecoverySelectionSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        Title = "TramaRamo recovery"; Width = 720; Height = 650; MinWidth = 560; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        CandidateList.ItemsSource = session.Items.Select(item => new Choice(item,
            $"{item.CapturedUtc.ToString("u", CultureInfo.InvariantCulture)}  |  {Path.GetFileName(item.SourcePath)}  |  {item.SourceState}")).ToArray();
        CandidateList.DisplayMemberPath = nameof(Choice.Display); CandidateList.SelectedIndex = -1;
        AutomationProperties.SetName(CandidateList, "Recoverable project copies");
        AutomationProperties.SetName(EvidenceText, "Selected recovery evidence");
        AutomationProperties.SetName(ChooseButton, "Choose a new filename for the selected recovery");
        AutomationProperties.SetName(ReviewOldCopiesButton, "Review redundant older recovery copies");
        AutomationProperties.SetHelpText(ReviewOldCopiesButton, "Opens a conservative review where one explicitly selected redundant recovery can be moved into recoverable storage. Nothing is permanently deleted.");
        AutomationProperties.SetLiveSetting(WarningText, AutomationLiveSetting.Polite);
        CandidateList.SelectionChanged += (_, _) => RefreshSelection();

        var body = new Grid { Margin = new Thickness(24) };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heading = new StackPanel();
        heading.Children.Add(new TextBlock { Text = "Recover a separate project copy", FontSize = 22, FontWeight = FontWeights.SemiBold });
        heading.Children.Add(new TextBlock { Text = "Select one verified snapshot. TramaRamo will ask for a new .story filename and will not replace or open the original.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12) });
        if (session.Diagnostics.Count > 0) heading.Children.Add(new TextBlock { Text = $"{session.Diagnostics.Count:N0} invalid recovery entr{(session.Diagnostics.Count == 1 ? "y was" : "ies were")} ignored.", Foreground = Brushes.DarkGoldenrod, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        Grid.SetRow(heading, 0); body.Children.Add(heading);
        var content = new Grid(); content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) }); content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
        Grid.SetRow(CandidateList, 0); content.Children.Add(CandidateList); Grid.SetRow(WarningText, 1); content.Children.Add(WarningText); Grid.SetRow(EvidenceText, 2); content.Children.Add(EvidenceText); Grid.SetRow(content, 1); body.Children.Add(content);
        var footer = new StackPanel(); footer.Children.Add(ValidationText); var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        ReviewOldCopiesButton.Click += (_, _) => { if (TryReviewOldCopies() && IsVisible) DialogResult = true; }; buttons.Children.Add(ReviewOldCopiesButton); var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) }; buttons.Children.Add(cancel); ChooseButton.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; buttons.Children.Add(ChooseButton); footer.Children.Add(buttons); Grid.SetRow(footer, 2); body.Children.Add(footer); Content = body;
        if (session.Items.Count == 0) { WarningText.Text = "No valid recovery snapshots are available."; EvidenceText.Text = "Nothing can be restored from this catalog."; }
    }

    private void RefreshSelection()
    {
        SelectedRecoveryId = null; ValidationText.Text = "";
        if (CandidateList.SelectedItem is not Choice choice) { ChooseButton.IsEnabled = false; return; }
        var item = choice.Item; ChooseButton.IsEnabled = true;
        WarningText.Foreground = item.SourceState == StoryRecoverySourceState.Matching ? Brushes.DarkGreen : Brushes.Firebrick;
        WarningText.Text = item.SourceState switch
        {
            StoryRecoverySourceState.Matching => "The original source still matches the snapshot record. Recovery will still create a separate copy.",
            StoryRecoverySourceState.Changed => "The original source has changed. Recovery will preserve it and create a separate copy.",
            _ => "The original source is missing. Recovery will create a separate copy at the location you choose."
        };
        EvidenceText.Text = $"Captured (UTC): {item.CapturedUtc.ToString("u", CultureInfo.InvariantCulture)}\n"
            + $"Original source: {item.SourcePath}\nOriginal state: {item.SourceState}\nOriginal size: {item.SourceSize:N0} bytes\nOriginal SHA-256: {item.SourceSha256}\n\n"
            + $"Recovery directory: {item.RecoveryDirectory}\nPackage size: {item.PackageSize:N0} bytes\nPackage SHA-256: {item.PackageSha256}";
    }

    public bool TryAccept()
    {
        if (CandidateList.SelectedItem is not Choice choice)
        { SelectedRecoveryId = null; ValidationText.Text = "Select one recovery snapshot."; ChooseButton.IsEnabled = false; return false; }
        ReviewOldCopiesRequested = false; SelectedRecoveryId = choice.Item.RecoveryId; ValidationText.Text = ""; return true;
    }

    public bool TryReviewOldCopies()
    {
        SelectedRecoveryId = null; ReviewOldCopiesRequested = true; ValidationText.Text = ""; return true;
    }
}
