using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class RecoveryTrashDialog : Window
{
    private sealed record Choice(StoryRecoveryQuarantineEntry Entry, string Display)
    {
        public override string ToString() => Display;
    }
    public ListBox CandidateList { get; } = new() { MinHeight = 170 };
    public TextBlock WarningText { get; } = new LiveTextBlock() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) };
    public TextBox EvidenceText { get; } = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MinHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8) };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    public Button RestoreButton { get; } = new() { Content = "Restore selected copy to Recovery", IsDefault = true, IsEnabled = false, Padding = new Thickness(14, 8, 14, 8) };
    public Guid? SelectedRecoveryId { get; private set; }

    public RecoveryTrashDialog(StoryRecoveryQuarantineCatalogResult catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        Title = "Review RecoveryTrash"; Width = 740; Height = 650; MinWidth = 560; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        CandidateList.ItemsSource = catalog.Entries.Select(entry => new Choice(entry,
            $"{entry.CapturedUtc.ToString("u", CultureInfo.InvariantCulture)}  |  {Path.GetFileName(entry.SourcePath)}  |  {entry.PackageSize:N0} bytes  |  {entry.SourceState}")).ToArray();
        CandidateList.DisplayMemberPath = nameof(Choice.Display); CandidateList.SelectedIndex = -1;
        AutomationProperties.SetName(CandidateList, "Recovery copies in recoverable quarantine storage");
        AutomationProperties.SetHelpText(CandidateList, "Select one copy to review. No item is selected or restored automatically.");
        AutomationProperties.SetName(EvidenceText, "Selected RecoveryTrash evidence");
        AutomationProperties.SetName(RestoreButton, "Restore selected quarantined recovery copy");
        AutomationProperties.SetHelpText(RestoreButton, "Moves one selected copy back to its fresh original Recovery location. It does not open, overwrite or delete a project.");
        AutomationProperties.SetLiveSetting(WarningText, AutomationLiveSetting.Polite);
        CandidateList.SelectionChanged += (_, _) => RefreshSelection();

        var body = new Grid { Margin = new Thickness(24) }; body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heading = new StackPanel(); heading.Children.Add(new TextBlock { Text = "Restore a quarantined recovery", FontSize = 22, FontWeight = FontWeights.SemiBold }); heading.Children.Add(new TextBlock { Text = "Select one verified copy. Restore moves it back to its original app-owned Recovery location; it does not open a course, overwrite a project or permanently delete data.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12) });
        if (catalog.Diagnostics.Count > 0) heading.Children.Add(new TextBlock { Text = $"{catalog.Diagnostics.Count:N0} invalid quarantine entr{(catalog.Diagnostics.Count == 1 ? "y was" : "ies were")} ignored.", Foreground = Brushes.DarkGoldenrod, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) }); Grid.SetRow(heading, 0); body.Children.Add(heading);
        var content = new Grid(); content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) }); content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) }); Grid.SetRow(CandidateList, 0); content.Children.Add(CandidateList); Grid.SetRow(WarningText, 1); content.Children.Add(WarningText); Grid.SetRow(EvidenceText, 2); content.Children.Add(EvidenceText); Grid.SetRow(content, 1); body.Children.Add(content);
        var footer = new StackPanel(); footer.Children.Add(ValidationText); var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) }; buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) }); RestoreButton.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; buttons.Children.Add(RestoreButton); footer.Children.Add(buttons); Grid.SetRow(footer, 2); body.Children.Add(footer); Content = body;
        if (catalog.Entries.Count == 0) { WarningText.Text = "No verified recovery copy is currently in RecoveryTrash."; EvidenceText.Text = "Nothing can be restored from recoverable quarantine storage."; }
    }

    private void RefreshSelection()
    {
        SelectedRecoveryId = null; ValidationText.Text = "";
        if (CandidateList.SelectedItem is not Choice choice) { RestoreButton.IsEnabled = false; WarningText.Text = ""; EvidenceText.Text = ""; return; }
        var entry = choice.Entry; RestoreButton.IsEnabled = true; WarningText.Foreground = Brushes.DarkGreen;
        WarningText.Text = "This verified copy will be moved back to its fresh original app-owned Recovery location. It will not be opened or used to replace a project.";
        EvidenceText.Text = $"Captured (UTC): {entry.CapturedUtc.ToString("u", CultureInfo.InvariantCulture)}\nOriginal source: {entry.SourcePath}\nCurrent source state: {entry.SourceState}\nOriginal size: {entry.SourceSize:N0} bytes\nOriginal SHA-256: {entry.SourceSha256}\n\nRecoveryTrash directory: {entry.QuarantineDirectory}\nPackage size: {entry.PackageSize:N0} bytes\nPackage SHA-256: {entry.PackageSha256}";
    }

    public bool TryAccept()
    {
        if (CandidateList.SelectedItem is not Choice choice)
        { SelectedRecoveryId = null; ValidationText.Text = "Select one quarantined recovery copy."; RestoreButton.IsEnabled = false; return false; }
        SelectedRecoveryId = choice.Entry.RecoveryId; ValidationText.Text = ""; return true;
    }
}
