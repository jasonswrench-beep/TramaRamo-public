using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class RecoveryCleanupDialog : Window
{
    private sealed record Choice(StoryRecoveryRetentionItem Item, string Display)
    {
        public override string ToString() => Display;
    }
    public ListBox CandidateList { get; } = new() { MinHeight = 150 };
    public TextBlock PolicyText { get; } = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12) };
    public TextBlock WarningText { get; } = new LiveTextBlock() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) };
    public TextBox EvidenceText { get; } = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MinHeight = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8) };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    public Button QuarantineButton { get; } = new() { Content = "Move selected copy to RecoveryTrash", IsDefault = true, IsEnabled = false, Padding = new Thickness(14, 8, 14, 8) };
    public Button ReviewTrashButton { get; } = new() { Content = "Review RecoveryTrash…", Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) };
    public Guid? SelectedRecoveryId { get; private set; }
    public bool ReviewTrashRequested { get; private set; }

    public RecoveryCleanupDialog(StoryRecoveryRetentionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Title = "Review old recovery copies"; Width = 760; Height = 680; MinWidth = 580; MinHeight = 540;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        var choices = plan.Items.Where(item => item.Disposition == StoryRecoveryRetentionDisposition.ReviewForCleanup)
            .Select(item => new Choice(item, $"{item.CapturedUtc.ToString("u", CultureInfo.InvariantCulture)}  |  {Path.GetFileName(item.SourcePath)}  |  {item.PackageSize:N0} bytes"))
            .ToArray();
        CandidateList.ItemsSource = choices; CandidateList.DisplayMemberPath = nameof(Choice.Display); CandidateList.SelectedIndex = -1;
        PolicyText.Text = $"Policy evaluated {plan.EvaluatedUtc.ToString("u", CultureInfo.InvariantCulture)}: retain the {plan.KeepNewestPerSource:N0} newest copies for each exact source and every copy less than {plan.MinimumAge.TotalDays:N0} days old. Only older redundant copies whose original source still matches can appear below.";
        AutomationProperties.SetName(PolicyText, "Recovery retention policy");
        AutomationProperties.SetName(CandidateList, "Redundant older recovery copies eligible for quarantine");
        AutomationProperties.SetHelpText(CandidateList, "Select one copy to review. No item is selected automatically.");
        AutomationProperties.SetName(EvidenceText, "Selected recovery quarantine evidence");
        AutomationProperties.SetName(QuarantineButton, "Move selected recovery copy to recoverable quarantine storage");
        AutomationProperties.SetHelpText(QuarantineButton, "Moves one selected copy to app-owned RecoveryTrash storage. It does not permanently delete the copy.");
        AutomationProperties.SetName(ReviewTrashButton, "Review recovery copies already in RecoveryTrash");
        AutomationProperties.SetHelpText(ReviewTrashButton, "Opens a separate explicit review of recoverable quarantined copies. It does not restore or delete anything by itself.");
        AutomationProperties.SetLiveSetting(WarningText, AutomationLiveSetting.Polite);
        CandidateList.SelectionChanged += (_, _) => RefreshSelection();

        var body = new Grid { Margin = new Thickness(24) };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heading = new StackPanel();
        heading.Children.Add(new TextBlock { Text = "Review before moving one old copy", FontSize = 22, FontWeight = FontWeights.SemiBold });
        heading.Children.Add(new TextBlock { Text = "Nothing is permanently deleted. TramaRamo can move one explicitly selected redundant recovery into app-owned RecoveryTrash storage, where its exact evidence remains recoverable.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        heading.Children.Add(PolicyText); Grid.SetRow(heading, 0); body.Children.Add(heading);
        var content = new Grid(); content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) }); content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
        Grid.SetRow(CandidateList, 0); content.Children.Add(CandidateList); Grid.SetRow(WarningText, 1); content.Children.Add(WarningText); Grid.SetRow(EvidenceText, 2); content.Children.Add(EvidenceText); Grid.SetRow(content, 1); body.Children.Add(content);
        var footer = new StackPanel(); footer.Children.Add(ValidationText); var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        ReviewTrashButton.Click += (_, _) => { if (TryReviewTrash() && IsVisible) DialogResult = true; }; buttons.Children.Add(ReviewTrashButton); var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) }; buttons.Children.Add(cancel); QuarantineButton.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; buttons.Children.Add(QuarantineButton); footer.Children.Add(buttons); Grid.SetRow(footer, 2); body.Children.Add(footer); Content = body;
        if (choices.Length == 0) { WarningText.Text = "No recovery copy meets this conservative review policy."; EvidenceText.Text = "Nothing can be moved to RecoveryTrash from this retention plan."; }
    }

    private void RefreshSelection()
    {
        SelectedRecoveryId = null; ValidationText.Text = "";
        if (CandidateList.SelectedItem is not Choice choice) { QuarantineButton.IsEnabled = false; WarningText.Text = ""; EvidenceText.Text = ""; return; }
        var item = choice.Item; QuarantineButton.IsEnabled = true; WarningText.Foreground = Brushes.DarkGoldenrod;
        WarningText.Text = "This exact recovery is older and redundant, and its original source still matches. Moving it changes only its storage location; it does not delete the copy or alter the source project.";
        EvidenceText.Text = $"Captured (UTC): {item.CapturedUtc.ToString("u", CultureInfo.InvariantCulture)}\nOriginal source: {item.SourcePath}\nOriginal state: {item.SourceState}\nOriginal size: {item.SourceSize:N0} bytes\nOriginal SHA-256: {item.SourceSha256}\n\nRecovery directory: {item.RecoveryDirectory}\nPackage size: {item.PackageSize:N0} bytes\nPackage SHA-256: {item.PackageSha256}\nRetention reason: {item.Reasons}";
    }

    public bool TryAccept()
    {
        if (CandidateList.SelectedItem is not Choice choice)
        { SelectedRecoveryId = null; ValidationText.Text = "Select one redundant older recovery copy."; QuarantineButton.IsEnabled = false; return false; }
        ReviewTrashRequested = false; SelectedRecoveryId = choice.Item.RecoveryId; ValidationText.Text = ""; return true;
    }

    public bool TryReviewTrash()
    {
        SelectedRecoveryId = null; ReviewTrashRequested = true; ValidationText.Text = ""; return true;
    }
}
