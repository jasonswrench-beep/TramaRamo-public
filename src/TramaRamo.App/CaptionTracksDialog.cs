using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using TramaRamo.Core;

namespace TramaRamo.App;

/// <summary>
/// Read-only viewer for the exact package caption cue tracks returned by <see cref="StoryProject.GetCaptionCueTrackInventory"/>.
/// It shows package parts, timestamps and cue text only; track language and media assignment stay unmapped, and it never
/// changes package bytes or Undo/Redo history. Controls are exposed so routed fixtures can drive the real dialog.
/// </summary>
public sealed class CaptionTracksDialog : Window
{
    public const string EmptyMessage = "No supported caption cue tracks were found.";
    public const string UnmappedMessage = "Package caption resources. Track language and media assignment are unavailable.";

    public IReadOnlyList<StoryCaptionCueTrackInventory> Tracks { get; }
    public TextBlock Heading { get; } = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    public ComboBox TrackSelector { get; } = new() { DisplayMemberPath = nameof(StoryCaptionCueTrackInventory.PartName), Margin = new Thickness(0, 0, 0, 8) };
    public TextBox CueText { get; } = new()
    {
        IsReadOnly = true, IsReadOnlyCaretVisible = true, TextWrapping = TextWrapping.Wrap,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top
    };
    public Button CloseButton { get; } = new() { Content = "Close", IsCancel = true, Margin = new Thickness(0, 8, 0, 0) };

    public CaptionTracksDialog(IReadOnlyList<StoryCaptionCueTrackInventory> tracks)
    {
        Tracks = tracks ?? throw new ArgumentNullException(nameof(tracks));
        Title = "Caption tracks"; Width = 680; Height = 480; MinWidth = 360; MinHeight = 240;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
        Content = panel;

        Heading.Text = tracks.Count == 0 ? EmptyMessage : UnmappedMessage;
        DockPanel.SetDock(Heading, Dock.Top);
        panel.Children.Add(Heading);

        TrackSelector.ItemsSource = tracks;
        TrackSelector.IsEnabled = tracks.Count > 0;
        AutomationProperties.SetName(TrackSelector, "Caption track");
        var itemStyle = new Style(typeof(ComboBoxItem));
        itemStyle.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding { Converter = TrackLabelConverter.Instance }));
        TrackSelector.ItemContainerStyle = itemStyle;
        KeyboardNavigation.SetTabIndex(TrackSelector, 0);
        DockPanel.SetDock(TrackSelector, Dock.Top);
        panel.Children.Add(TrackSelector);

        CloseButton.IsDefault = tracks.Count == 0;
        if (tracks.Count == 0) AutomationProperties.SetHelpText(CloseButton, EmptyMessage);
        KeyboardNavigation.SetTabIndex(CloseButton, 2);
        CloseButton.Click += (_, _) => Close();
        DockPanel.SetDock(CloseButton, Dock.Bottom);
        panel.Children.Add(CloseButton);

        CueText.Visibility = tracks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(CueText, "Caption cues and timestamps");
        KeyboardNavigation.SetTabIndex(CueText, 1);
        panel.Children.Add(CueText);

        TrackSelector.SelectionChanged += (_, _) => ShowSelectedTrack();
        TrackSelector.SelectedIndex = tracks.Count > 0 ? 0 : -1;
        Loaded += (_, _) => { if (tracks.Count > 0) TrackSelector.Focus(); else CloseButton.Focus(); };
    }

    private void ShowSelectedTrack()
    {
        if (TrackSelector.SelectedItem is not StoryCaptionCueTrackInventory selected) return;
        Heading.Text = $"{FormatLabel(selected)}. Track language and media assignment are unavailable.";
        CueText.Text = selected.FormatTranscript();
        CueText.Select(0, 0);
        CueText.ScrollToHome();
    }

    /// <summary>Short spoken and visible summary of one track, for example "VTT · 3 cues".</summary>
    public static string FormatLabel(StoryCaptionCueTrackInventory track) =>
        $"{track.FormatExtension.TrimStart('.').ToUpperInvariant()} · {track.Cues.Count} {(track.Cues.Count == 1 ? "cue" : "cues")}";

    private sealed class TrackLabelConverter : IValueConverter
    {
        public static readonly TrackLabelConverter Instance = new();
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is StoryCaptionCueTrackInventory track ? $"{System.IO.Path.GetFileName(track.PartName)}, {FormatLabel(track)}" : "";
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
