using System.Windows;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Func<SlideNotesDialog, bool?> _showSlideNotesDialog = dialog => dialog.ShowDialog();

    private void EditNotes_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null || !ResolveDrafts()) return;
        var project = _project; var part = _slide.PartName; var objectId = _object?.Id; var layer = _layerId; var run = _runIndex;
        try
        {
            var current = project.Slides.SingleOrDefault(slide => slide.PartName == part)
                ?? throw new InvalidOperationException("The selected slide is no longer available.");
            if (!project.CanEditSlideNotes(current))
                throw new NotSupportedException("This slide does not have one editable direct plain notes element.");
            var before = current.Notes;
            var dialog = new SlideNotesDialog(DisplaySlideName(current), before); if (IsVisible) dialog.Owner = this;
            if (_showSlideNotesDialog(dialog) != true || dialog.SlideNotes == null) return;
            project.UpdateSlideNotes(current, dialog.SlideNotes);
            RefreshProject(part, objectId, layer, run);
            BottomTabs.SelectedIndex = 2;
            ErrorBanner.Visibility = Visibility.Collapsed;
            NotesBox.Focus();
            SetStatus(dialog.SlideNotes == before
                ? "Slide notes were unchanged. Undo and Redo history were preserved."
                : "Updated the selected slide's plain notes as one edit. Undo restores the prior notes; Save a copy writes the project.");
        }
        catch (Exception error) { ShowError("Could not edit slide notes", error); }
    }
}
