using System.Windows;
using System.Windows.Controls;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private const string InitialStatePreview = "Initial appearance";
    private string? _statePreviewPart, _statePreviewObjectId, _statePreviewName;
    private string _statePreviewLayer = "";
    private Func<StateTextDialog, bool?> _showStateTextDialog = dialog => dialog.ShowDialog();
    private Func<StateTextStyleDialog, bool?> _showStateTextStyleDialog = dialog => dialog.ShowDialog();
    private Func<StateFillDialog, bool?> _showStateFillDialog = dialog => dialog.ShowDialog();
    private Func<StateRenameDialog, bool?> _showStateRenameDialog = dialog => dialog.ShowDialog();
    private Func<StateDuplicateDialog, bool?> _showStateDuplicateDialog = dialog => dialog.ShowDialog();

    private IReadOnlyList<StoryObject> PreviewStateVisuals(StoryObject item) =>
        _statePreviewPart == item.PartName && _statePreviewLayer == item.LayerId && _statePreviewObjectId == item.Id && _statePreviewName != null
            && item.StatePreviews.TryGetValue(_statePreviewName, out var preview) ? preview : item.StateVisuals;

    private void StatePreview_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (SelectedObjects() is [StoryObject item] && StatePreviewCombo.SelectedItem is string name && name != InitialStatePreview
            && item.StatePreviews.ContainsKey(name))
        {
            _statePreviewPart = item.PartName; _statePreviewLayer = item.LayerId; _statePreviewObjectId = item.Id; _statePreviewName = name;
            StatePreviewHelp.Text = $"Previewing {name} from stored source. The project and initial state are unchanged.";
        }
        else
        {
            _statePreviewPart = _statePreviewObjectId = _statePreviewName = null; _statePreviewLayer = "";
            StatePreviewHelp.Text = "Showing the stored initial appearance. Preview selection does not edit the project.";
        }
        UpdateChrome(); RenderStage(); _ = PrepareSlideImagesAsync();
    }

    private void EditStateText_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _dragInProgress || _marqueeActive || _project == null || _slide == null || _statePreviewName == null
            || SelectedObjects() is not [StoryObject item]) return;
        var project = _project; var part = item.PartName; var layer = item.LayerId; var id = item.Id; var state = _statePreviewName;
        try
        {
            if (!ResolveDrafts()) return;
            var current = FindObject(part, id, layer) ?? throw new InvalidOperationException("The selected object is no longer available.");
            if (!current.StateTexts.TryGetValue(state, out var stateText)) throw new NotSupportedException("The selected state's text source is no longer editable.");
            var dialog = new StateTextDialog(state, stateText.Text); if (IsVisible) dialog.Owner = this;
            if (_showStateTextDialog(dialog) != true || dialog.StateText == null) return;
            project.UpdateObjectStateText(current, state, dialog.StateText);
            RefreshProject(part, id, layer, -1); SetObjectSelection([id], id);
            _statePreviewPart = part; _statePreviewLayer = layer; _statePreviewObjectId = id; _statePreviewName = state;
            UpdateChrome(); RenderStage(); _ = PrepareSlideImagesAsync();
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Updated {state} state text. Other states and the initial state are unchanged; Undo restores the previous label.");
        }
        catch (Exception error) { ShowError("Could not edit state text", error); }
    }

    private void FormatStateText_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _dragInProgress || _marqueeActive || _project == null || _slide == null || _statePreviewName == null
            || SelectedObjects() is not [StoryObject item]) return;
        var project = _project; var part = item.PartName; var layer = item.LayerId; var id = item.Id; var state = _statePreviewName;
        try
        {
            if (!ResolveDrafts()) return;
            var current = FindObject(part, id, layer) ?? throw new InvalidOperationException("The selected object is no longer available.");
            if (!current.StateTexts.TryGetValue(state, out var stateText) || !stateText.CanFormatText)
                throw new NotSupportedException("The selected state's rich-text formatting source is no longer editable.");
            var dialog = new StateTextStyleDialog(state, stateText); if (IsVisible) dialog.Owner = this;
            if (_showStateTextStyleDialog(dialog) != true || dialog.Style == null) return;
            project.UpdateObjectStateTextStyle(current, state, dialog.RunIndex, dialog.Style);
            RefreshProject(part, id, layer, -1); SetObjectSelection([id], id);
            _statePreviewPart = part; _statePreviewLayer = layer; _statePreviewObjectId = id; _statePreviewName = state;
            UpdateChrome(); RenderStage(); _ = PrepareSlideImagesAsync();
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            var target = dialog.RunIndex < 0 ? "all mapped runs" : $"run {dialog.RunIndex + 1}";
            SetStatus($"Formatted {target} in the {state} state. Other states and the initial state are unchanged; Undo restores the previous style.");
        }
        catch (Exception error) { ShowError("Could not format state text", error); }
    }

    private void EditStateFill_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _dragInProgress || _marqueeActive || _project == null || _slide == null || _statePreviewName == null
            || SelectedObjects() is not [StoryObject item]) return;
        var project = _project; var part = item.PartName; var layer = item.LayerId; var id = item.Id; var state = _statePreviewName;
        try
        {
            if (!ResolveDrafts()) return;
            var current = FindObject(part, id, layer) ?? throw new InvalidOperationException("The selected object is no longer available.");
            if (!current.StateAppearances.TryGetValue(state, out var appearance) || !appearance.CanEditSolidFill || appearance.FillColor == null)
                throw new NotSupportedException("The selected state's direct RGB fill is no longer editable.");
            var dialog = new StateFillDialog(state, appearance.FillColor); if (IsVisible) dialog.Owner = this;
            if (_showStateFillDialog(dialog) != true || dialog.FillColor == null) return;
            project.UpdateObjectStateFill(current, state, dialog.FillColor);
            RefreshProject(part, id, layer, -1); SetObjectSelection([id], id);
            _statePreviewPart = part; _statePreviewLayer = layer; _statePreviewObjectId = id; _statePreviewName = state;
            UpdateChrome(); RenderStage(); _ = PrepareSlideImagesAsync();
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Changed {state} state fill. Other states and the initial state are unchanged; Undo restores the previous color.");
        }
        catch (Exception error) { ShowError("Could not change state fill", error); }
    }

    private void StateOrder_Changed(object sender, SelectionChangedEventArgs e) { if (!_loading) UpdateChrome(); }

    private void ReorderState_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _dragInProgress || _marqueeActive || _project == null || _slide == null
            || SelectedObjects() is not [StoryObject item] || StateOrderCombo.SelectedItem is not string stateName
            || sender is not Button { Tag: string raw } || !Enum.TryParse<StoryStateOrder>(raw, out var direction) || !ResolveDrafts()) return;
        var part = _slide.PartName; var id = item.Id; var layer = item.LayerId;
        try
        {
            _project.ReorderObjectState(item, stateName, direction);
            RefreshProject(part, id, layer, -1); SetObjectSelection([id], id); StateOrderCombo.SelectedItem = stateName;
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus(); SetStatus($"Moved {stateName} {direction.ToString().ToLowerInvariant()} in the state list. The complete native state block was preserved; Undo restores its prior position.");
        }
        catch (Exception error) { ShowError("Could not reorder state", error); }
    }

    private void DeleteState_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _dragInProgress || _marqueeActive || _project == null || _slide == null
            || SelectedObjects() is not [StoryObject item] || StateOrderCombo.SelectedItem is not string stateName || !ResolveDrafts()) return;
        var part = item.PartName; var id = item.Id; var layer = item.LayerId;
        try
        {
            _project.DeleteObjectState(item, stateName);
            if (_statePreviewPart == part && _statePreviewLayer == layer && _statePreviewObjectId == id
                && _statePreviewName?.Equals(stateName, StringComparison.OrdinalIgnoreCase) == true)
            { _statePreviewPart = _statePreviewObjectId = _statePreviewName = null; _statePreviewLayer = ""; }
            RefreshProject(part, id, layer, -1); SetObjectSelection([id], id);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Deleted the unreferenced {stateName} state. Its complete stored block was removed in one action; Undo restores it.");
        }
        catch (Exception error) { ShowError("Could not delete state", error); }
    }

    private void DuplicateState_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _dragInProgress || _marqueeActive || _project == null || _slide == null
            || SelectedObjects() is not [StoryObject item] || StateOrderCombo.SelectedItem is not string stateName || !ResolveDrafts()) return;
        var part = item.PartName; var id = item.Id; var layer = item.LayerId;
        try
        {
            if (!_project.CanDuplicateObjectState(item, stateName)) throw new NotSupportedException("Choose one closed, source-backed button state.");
            var dialog = new StateDuplicateDialog(stateName); if (IsVisible) dialog.Owner = this;
            if (_showStateDuplicateDialog(dialog) != true || dialog.StateName == null) return;
            var newName = _project.DuplicateObjectState(item, stateName, dialog.StateName);
            _statePreviewPart = part; _statePreviewLayer = layer; _statePreviewObjectId = id; _statePreviewName = newName;
            RefreshProject(part, id, layer, -1); SetObjectSelection([id], id); StateOrderCombo.SelectedItem = newName;
            UpdateChrome(); RenderStage(); _ = PrepareSlideImagesAsync();
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Duplicated {stateName} as {newName}. Local identities were regenerated and shared resources retained; Undo removes the complete copy.");
        }
        catch (Exception error) { ShowError("Could not duplicate state", error); }
    }

    private void RenameState_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _dragInProgress || _marqueeActive || _project == null || _slide == null
            || SelectedObjects() is not [StoryObject item] || StateOrderCombo.SelectedItem is not string stateName || !ResolveDrafts()) return;
        var part = item.PartName; var id = item.Id; var layer = item.LayerId;
        try
        {
            if (!_project.CanRenameObjectState(item, stateName)) throw new NotSupportedException("Choose one closed custom button state. Built-in state names remain unchanged.");
            var dialog = new StateRenameDialog(stateName); if (IsVisible) dialog.Owner = this;
            if (_showStateRenameDialog(dialog) != true || dialog.StateName == null) return;
            var newName = dialog.StateName;
            _project.RenameObjectState(item, stateName, newName);
            if (_statePreviewPart == part && _statePreviewLayer == layer && _statePreviewObjectId == id
                && _statePreviewName?.Equals(stateName, StringComparison.OrdinalIgnoreCase) == true) _statePreviewName = newName;
            RefreshProject(part, id, layer, -1); SetObjectSelection([id], id); StateOrderCombo.SelectedItem = newName;
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Renamed custom state {stateName} to {newName}. Its artwork and identities were preserved; Undo restores the previous name.");
        }
        catch (Exception error) { ShowError("Could not rename state", error); }
    }
}
