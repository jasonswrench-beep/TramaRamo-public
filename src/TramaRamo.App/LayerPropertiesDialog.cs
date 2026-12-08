using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class LayerPropertiesDialog : Window
{
    public TextBox NameInput { get; } = new();
    public TextBox DurationInput { get; } = new();
    public CheckBox HideBaseInput { get; } = new() { Content = "Hide objects on the base slide" };
    public CheckBox HideOthersInput { get; } = new() { Content = "Hide other slide layers" };
    public CheckBox HideEndInput { get; } = new() { Content = "Hide when the layer timeline finishes" };
    public CheckBox PauseInput { get; } = new() { Content = "Pause the base slide timeline" };
    public CheckBox ModalInput { get; } = new() { Content = "Prevent clicks on other layers during playback" };
    public TextBlock SourceEvidenceText { get; } = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0), FontSize = 11, Foreground = Brushes.DimGray };
    public TextBlock TransitionEvidenceText { get; } = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), FontSize = 11, Foreground = Brushes.DimGray };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
    public Button ApplyButton { get; } = new() { Content = "Apply layer properties", IsDefault = true, Padding = new Thickness(14, 8, 14, 8) };
    public StoryLayerProperties? Properties { get; private set; }
    public long? DurationMilliseconds { get; private set; }

    public LayerPropertiesDialog(StoryLayerProperties properties, StoryLayerRevisitSeekEvidence? sourceEvidence = null, long? durationMilliseconds = null,
        StoryLayerTransitionEvidence? transitionEvidence = null)
    {
        Title = "Layer properties"; Width = 510; Height = 485; MinWidth = 440; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        NameInput.Text = properties.Name; HideBaseInput.IsChecked = properties.HideBaseObjects; HideOthersInput.IsChecked = properties.HideOtherLayers;
        HideEndInput.IsChecked = properties.HideWhenFinished; PauseInput.IsChecked = properties.PauseBaseTimeline; ModalInput.IsChecked = properties.PreventBackgroundInteraction;
        AutomationProperties.SetName(NameInput, "Layer name");
        AutomationProperties.SetName(DurationInput, "Layer timeline duration in seconds");
        AutomationProperties.SetHelpText(DurationInput, "Changes only the mapped layer timeline duration. Existing mapped object end times cannot be truncated.");
        DurationInput.IsEnabled = durationMilliseconds.HasValue;
        DurationInput.Text = durationMilliseconds.HasValue
            ? (durationMilliseconds.Value / 1000m).ToString("0.###", CultureInfo.InvariantCulture) : "Unavailable";
        AutomationProperties.SetName(SourceEvidenceText, "Stored layer revisit and seeking source evidence");
        AutomationProperties.SetHelpText(SourceEvidenceText, "Read-only exact source tokens. TramaRamo does not interpret or execute revisit or seeking behavior from these values.");
        SourceEvidenceText.Text = sourceEvidence == null
            ? "Stored revisit/seeking tokens unavailable or outside the closed source contract."
            : $"Stored source tokens: resetMode={sourceEvidence.ResetModeSourceToken}; seek={sourceEvidence.SeekSourceToken} (uninterpreted; reset/resume/seeking behavior is not executed).";
        AutomationProperties.SetName(TransitionEvidenceText, "Stored layer transition source evidence");
        AutomationProperties.SetHelpText(TransitionEvidenceText, "Read-only exact source evidence. TramaRamo does not interpret or execute layer transition behavior.");
        TransitionEvidenceText.Text = transitionEvidence == null
            ? "Stored layer transition source unavailable or outside the closed evidence contract."
            : $"Stored layer transition source: {Counted.Of(transitionEvidence.TransitionAttributeCount, "attribute", "attributes")}, {Counted.Of(transitionEvidence.TransitionChildCount, "child", "children")} (uninterpreted).";
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Layer properties", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "Layer name", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 5) }); body.Children.Add(NameInput);
        body.Children.Add(new TextBlock { Text = "Timeline duration (seconds)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 5) }); body.Children.Add(DurationInput);
        foreach (var option in new[] { HideOthersInput, HideBaseInput, HideEndInput, PauseInput, ModalInput }) { option.Margin = new Thickness(0, 12, 0, 0); body.Children.Add(option); }
        body.Children.Add(SourceEvidenceText);
        body.Children.Add(TransitionEvidenceText);
        body.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) });
        ApplyButton.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; buttons.Children.Add(ApplyButton); body.Children.Add(buttons);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    public bool TryAccept()
    {
        try
        {
            var name = NameInput.Text.Trim(); System.Xml.XmlConvert.VerifyXmlChars(name);
            if (name.Length is < 1 or > 255 || name.Any(char.IsControl)) throw new ArgumentException("Enter a layer name from 1 to 255 characters without control characters.");
            long? duration = null;
            if (DurationInput.IsEnabled)
            {
                if (!decimal.TryParse(DurationInput.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var seconds)
                    || seconds is < 0.001m or > 86400m || seconds * 1000m != decimal.Truncate(seconds * 1000m))
                    throw new ArgumentException("Enter a layer duration from 0.001 through 86400 seconds with no more than millisecond precision.");
                duration = decimal.ToInt64(seconds * 1000m);
            }
            Properties = new() { Name = name, HideOtherLayers = HideOthersInput.IsChecked == true, HideBaseObjects = HideBaseInput.IsChecked == true,
                HideWhenFinished = HideEndInput.IsChecked == true, PauseBaseTimeline = PauseInput.IsChecked == true, PreventBackgroundInteraction = ModalInput.IsChecked == true };
            DurationMilliseconds = duration; ValidationText.Text = ""; return true;
        }
        catch (Exception error) when (error is ArgumentException or System.Xml.XmlException) { Properties = null; DurationMilliseconds = null; ValidationText.Text = error.Message; return false; }
    }
}
