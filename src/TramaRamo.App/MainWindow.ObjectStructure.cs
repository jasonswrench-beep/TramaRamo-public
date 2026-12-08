using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace TramaRamo.App;

public partial class MainWindow
{
    private void RefreshObjectStructureControls()
    {
        RefreshImageResourceControls();
        RefreshObjectAccessibilityControl();
        if (DuplicateObjectsButton == null) return;
        var selected = SelectedObjects();
        var ready = !_busy && !_storyView && !_dragInProgress && !_marqueeActive;
        var create = ready && _project?.CanCreateObject(_slide, _layerId) == true;
        NewTextButton.IsEnabled = NewRectangleButton.IsEnabled = NewOvalButton.IsEnabled = NewRoundedRectangleButton.IsEnabled = create;
        DuplicateObjectsButton.IsEnabled = ready && _project?.CanDuplicateObjects(selected) == true;
        DeleteObjectsButton.IsEnabled = ready && _project?.CanDeleteObjects(selected) == true;
        CopyObjectsButton.IsEnabled = ready && _project?.CanDuplicateObjects(selected) == true;
        CutObjectsButton.IsEnabled = CopyObjectsButton.IsEnabled;
        PasteObjectsButton.IsEnabled = ready && _project?.CanPasteObjects(_objectClipboard,_slide,_layerId) == true;
    }

    private void DuplicateObjects_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragInProgress || _marqueeActive || _project == null || _storyView || SelectedObjects().Length == 0 || !ResolveDrafts()) return;
        try
        {
            var added = _project.DuplicateObjects(SelectedObjects());
            ReferenceCheck.IsChecked = false;
            RefreshProject(_slide?.PartName, added.Last().Id, _layerId, -1);
            SetObjectSelection(added.Select(o => o.Id)); Stage.Focus();
            SetStatus($"Duplicated {Counted.Of(added.Count, "object", "objects")}. Undo restores the complete action.");
        }
        catch (Exception error) { RefreshProject(); ShowError("Could not duplicate the selection", error); }
    }

    private void DeleteObjects_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragInProgress || _marqueeActive || _project == null || _storyView || SelectedObjects().Length == 0 || !ResolveDrafts()) return;
        try
        {
            var selected = SelectedObjects(); var count = selected.Length;
            _project.DeleteObjects(selected);
            ReferenceCheck.IsChecked = false; SetObjectSelection([]); RefreshProject(); SetObjectSelection([]); Stage.Focus();
            SetStatus($"Deleted {Counted.Of(count, "object", "objects")}. Undo restores the complete action.");
        }
        catch (Exception error) { RefreshProject(); ShowError("Could not delete the selection", error); }
    }

    private bool HandleObjectStructureKey(Key key, ModifierKeys modifiers, bool objectFocus)
    {
        if (!objectFocus || _storyView || _busy || _dragInProgress || _marqueeActive || _project == null || (modifiers & ModifierKeys.Alt) != 0) return false;
        if (key==Key.V && modifiers==ModifierKeys.Control) { PasteObjects_Click(this,new RoutedEventArgs()); return true; }
        if (SelectedObjects().Length==0) return false;
        if (key==Key.C && modifiers==ModifierKeys.Control) { CopyObjects_Click(this,new RoutedEventArgs()); return true; }
        if (key==Key.X && modifiers==ModifierKeys.Control) { CutObjects_Click(this,new RoutedEventArgs()); return true; }
        if (key == Key.D && modifiers == ModifierKeys.Control)
        {
            DuplicateObjects_Click(this, new RoutedEventArgs()); return true;
        }
        if (key == Key.Delete && modifiers == ModifierKeys.None)
        {
            DeleteObjects_Click(this, new RoutedEventArgs()); return true;
        }
        return false;
    }
}
