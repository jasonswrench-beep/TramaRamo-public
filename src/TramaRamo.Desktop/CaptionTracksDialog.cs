using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using TramaRamo.Core;

namespace TramaRamo.Desktop;

// Read-only viewer for the package caption cue tracks Core returns (StoryProject.GetCaptionCueTrackInventory), ported
// from the WPF CaptionTracksDialog. It shows package parts, timestamps and cue text only; track language and media
// assignment stay unmapped. It never changes the course. A viewer has no answer, so its result is always false.
// Controls are public so headless checks can drive the real dialog.
public sealed class CaptionTracksDialog : TramaDialog<bool>
{
    public const string EmptyMessage = "No supported caption cue tracks were found.";
    public const string UnmappedMessage = "Package caption resources. Track language and media assignment are unavailable.";

    public IReadOnlyList<StoryCaptionCueTrackInventory> Tracks { get; }
    public TextBlock Heading { get; } = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), Foreground = Palette.Forest };
    public ComboBox TrackSelector { get; } = new() { HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 8) };
    public TextBox CueText { get; } = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top };
    public Button CloseButton { get; } = new() { Content = "Close", IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };

    public CaptionTracksDialog(IReadOnlyList<StoryCaptionCueTrackInventory> tracks)
    {
        Tracks = tracks ?? throw new ArgumentNullException(nameof(tracks));
        Title = "Caption tracks"; Width = 680; Height = 480; MinWidth = 360; MinHeight = 240;
        var panel = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
        Content = panel;

        Heading.Text = tracks.Count == 0 ? EmptyMessage : UnmappedMessage;
        DockPanel.SetDock(Heading, Dock.Top);
        panel.Children.Add(Heading);

        // Each item's visible text is also what a screen reader reads: file name, format and cue count.
        TrackSelector.ItemsSource = tracks.Select(TrackLabel).ToList();
        TrackSelector.IsEnabled = tracks.Count > 0;
        TrackSelector.IsVisible = tracks.Count > 0;
        AutomationProperties.SetName(TrackSelector, "Caption track");
        DockPanel.SetDock(TrackSelector, Dock.Top);
        panel.Children.Add(TrackSelector);

        CloseButton.IsDefault = tracks.Count == 0;
        if (tracks.Count == 0) AutomationProperties.SetHelpText(CloseButton, EmptyMessage);
        CloseButton.Click += (_, _) => Cancel();
        DockPanel.SetDock(CloseButton, Dock.Bottom);
        panel.Children.Add(CloseButton);

        CueText.IsVisible = tracks.Count > 0;
        AutomationProperties.SetName(CueText, "Caption cues and timestamps");
        panel.Children.Add(CueText);

        TrackSelector.SelectionChanged += (_, _) => ShowSelectedTrack();
        TrackSelector.SelectedIndex = tracks.Count > 0 ? 0 : -1;
    }

    protected override Control? InitialFocus => Tracks.Count > 0 ? TrackSelector : CloseButton;

    private void ShowSelectedTrack()
    {
        var index = TrackSelector.SelectedIndex;
        if (index < 0 || index >= Tracks.Count) return;
        var selected = Tracks[index];
        Heading.Text = $"{FormatLabel(selected)}. Track language and media assignment are unavailable.";
        CueText.Text = selected.FormatTranscript();
        CueText.CaretIndex = 0;
    }

    // Short spoken and visible summary of one track, for example "VTT · 3 cues". Same wording as the WPF dialog.
    public static string FormatLabel(StoryCaptionCueTrackInventory track) =>
        $"{track.FormatExtension.TrimStart('.').ToUpperInvariant()} · {track.Cues.Count} {(track.Cues.Count == 1 ? "cue" : "cues")}";

    public static string TrackLabel(StoryCaptionCueTrackInventory track) =>
        $"{Path.GetFileName(track.PartName)}, {FormatLabel(track)}";
}
