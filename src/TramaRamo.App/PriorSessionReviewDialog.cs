using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class PriorSessionReviewDialog : Window
{
    public TextBlock SummaryText { get; } = new() { TextWrapping = TextWrapping.Wrap };
    public TextBlock StateText { get; } = new LiveTextBlock() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 8) };
    public TextBox EvidenceText { get; } = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MinHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(9) };
    public Button ReviewButton { get; } = new() { Content = "Review recoverable copies", IsDefault = true, Padding = new Thickness(14, 8, 14, 8) };
    public bool ReviewRecoveries { get; private set; }

    public PriorSessionReviewDialog(StoryPriorSessionMarkerEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        Title = "Prior session review"; Width = 700; Height = 570; MinWidth = 540; MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        SummaryText.Text = "A marker from a prior TramaRamo session remains. This does not prove that the application stopped unexpectedly. Review the recorded evidence before choosing whether to inspect recoverable copies.";
        StateText.Text = evidence.SourceState switch
        {
            StoryRecoverySourceState.Matching => "Recorded source state: Matching. The original source still matches the marker evidence.",
            StoryRecoverySourceState.Changed => "Recorded source state: Changed. The original source now differs from the marker evidence.",
            _ => "Recorded source state: Missing. The original source path is not currently available."
        };
        StateText.Foreground = evidence.SourceState == StoryRecoverySourceState.Matching ? Brushes.DarkGreen : Brushes.Firebrick;
        EvidenceText.Text = $"Session started (UTC): {evidence.StartedUtc.ToString("u", CultureInfo.InvariantCulture)}\nSession identity: {evidence.SessionId:D}\nMarker: {evidence.MarkerPath}\nMarker size: {evidence.MarkerSize:N0} bytes\nMarker SHA-256: {evidence.MarkerSha256}\n\nOriginal source: {evidence.SourcePath}\nSource state: {evidence.SourceState}\nSource size: {evidence.SourceSize:N0} bytes\nSource SHA-256: {evidence.SourceSha256}";
        AutomationProperties.SetName(SummaryText, "Prior-session marker explanation");
        AutomationProperties.SetHelpText(StateText, "Recorded source state"); // not Name: a live region is announced by its name, which must stay its text
        AutomationProperties.SetLiveSetting(StateText, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(EvidenceText, "Prior-session marker and source evidence");
        AutomationProperties.SetName(ReviewButton, "Review recoverable project copies");

        var body = new Grid { Margin = new Thickness(24) }; body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heading = new StackPanel(); heading.Children.Add(new TextBlock { Text = "Review prior-session evidence", FontSize = 22, FontWeight = FontWeights.SemiBold }); heading.Children.Add(SummaryText); heading.Children.Add(StateText); Grid.SetRow(heading, 0); body.Children.Add(heading); Grid.SetRow(EvidenceText, 1); body.Children.Add(EvidenceText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) }; var close = new Button { Content = "Close", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) }; buttons.Children.Add(close); ReviewButton.Click += (_, _) => { if (TryReview() && IsVisible) DialogResult = true; }; buttons.Children.Add(ReviewButton); Grid.SetRow(buttons, 2); body.Children.Add(buttons); Content = body;
    }

    public bool TryReview() { ReviewRecoveries = true; return true; }
}
