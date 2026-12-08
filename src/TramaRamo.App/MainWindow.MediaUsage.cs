using System.Windows;
using System.Windows.Controls;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private sealed record MediaUseChoice(StoryMediaUse Item)
    {
        public string Display => $"{Item.SceneName} / {Item.SlideName}\n{Item.LayerName} / {Item.ObjectName} ({Item.Scope})";
        public override string ToString() => Display.Replace("\n", ", ");
    }

    private void MediaList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    { if (!_loading) { RefreshMediaUsage(); RefreshImageResourceControls(); } }

    private void MediaUsesList_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshMediaUseControls();

    private void RefreshMediaUseControls()
    {
        if (OpenMediaUseButton != null)
            OpenMediaUseButton.IsEnabled = !_busy && !_dragInProgress && !_marqueeActive && _project != null && MediaUsesList?.SelectedItem is MediaUseChoice;
    }

    private void RefreshMediaUsage()
    {
        if (MediaUsesList == null || MediaUsesSummary == null) return;
        var previous = (MediaUsesList.SelectedItem as MediaUseChoice)?.Item;
        var media = (MediaList.SelectedItem as MediaChoice)?.Item;
        MediaUseChoice[] uses = _project == null || media == null || !_project.Media.Any(m => m.PartName == media.PartName) ? [] : _project.FindMediaUses(media.PartName).Select(u => new MediaUseChoice(u)).ToArray();
        MediaUsesList.ItemsSource = uses;
        MediaUsesList.SelectedItem = uses.FirstOrDefault(u => previous != null && u.Item.SlidePartName == previous.SlidePartName && u.Item.LayerId == previous.LayerId && u.Item.ObjectId == previous.ObjectId && u.Item.Scope == previous.Scope) ?? uses.FirstOrDefault();
        MediaUsesSummary.Text = media == null ? "Select media to find mapped image uses." : $"{uses.Length:N0} mapped image uses";
        RefreshMediaUseControls();
    }

    private void OpenMediaUse_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragInProgress || _marqueeActive || _project == null || MediaUsesList.SelectedItem is not MediaUseChoice choice || !ResolveDrafts()) return;
        var selected = choice.Item;
        if (!_project.Media.Any(m => m.PartName == selected.MediaPartName)) { RefreshMediaUsage(); SetStatus("That media resource is no longer present."); return; }
        // Re-resolve after draft application/history changes; never navigate a
        // stale row to another object's fallback selection.
        var current = _project.FindMediaUses(selected.MediaPartName).FirstOrDefault(u => u.SlidePartName == selected.SlidePartName && u.LayerId == selected.LayerId && u.ObjectId == selected.ObjectId && u.Scope == selected.Scope);
        if (current == null) { RefreshMediaUsage(); SetStatus("That media use changed. Choose a current location."); return; }
        var slide = _project.Slides.Single(s => s.PartName == current.SlidePartName && s.Id == current.SlideId);
        ReferenceCheck.IsChecked = false; SetSlide(slide, current.LayerId, current.CanSelectObject ? current.ObjectId : "", -1); SetWorkspaceMode(false);
        if (!current.CanSelectObject) ClearObjectSelection_Click(this, new RoutedEventArgs());
        Stage.Focus(); SetStatus($"Opened {current.SlideName} / {current.LayerName}: {current.ObjectName}.");
    }
}
