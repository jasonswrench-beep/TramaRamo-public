using System.Windows;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Func<NewLayerDialog, bool?> _showNewLayerDialog = dialog => dialog.ShowDialog();
    private Func<LayerPropertiesDialog, bool?> _showLayerPropertiesDialog = dialog => dialog.ShowDialog();

    private void DuplicateLayer_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragInProgress || _marqueeActive || _storyView || _project == null || _slide == null || string.IsNullOrEmpty(_layerId)) return;
        var project = _project; var part = _slide.PartName; var id = _layerId;
        try
        {
            if (!ResolveDrafts()) return;
            var added = project.DuplicateLayer(project.Slides.Single(s => s.PartName == part), id);
            RefreshProject(part, "", added.Id, -1); SetWorkspaceMode(false); ReferenceCheck.IsChecked = false;
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus(); SetStatus($"Duplicated layer as {added.Name}. Undo removes its content and layer together.");
        }
        catch (Exception error) { ShowError("Could not duplicate this layer", error); }
    }

    private void DeleteEmptyLayer_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragInProgress || _marqueeActive || _storyView || _project == null || _slide == null || string.IsNullOrEmpty(_layerId)) return;
        var project = _project; var part = _slide.PartName; var id = _layerId;
        try
        {
            if (!ResolveDrafts()) return;
            project.DeleteEmptyLayer(project.Slides.Single(s => s.PartName == part), id);
            RefreshProject(part, "", "", -1); SetWorkspaceMode(false); ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus("Deleted the empty layer. Undo restores its identity and settings.");
        }
        catch (Exception error) { ShowError("Could not delete this empty layer", error); }
    }

    private void ReorderLayer_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragInProgress || _marqueeActive || _storyView || _project == null || _slide == null || string.IsNullOrEmpty(_layerId)) return;
        var project = _project; var part = _slide.PartName; var id = _layerId;
        try
        {
            if (sender is not System.Windows.Controls.Button { Tag: string direction } || direction is not ("up" or "down")) return;
            var currentIndex = _slide.Layers.ToList().FindIndex(l => l.Id == id);
            var next = currentIndex + (direction == "up" ? 1 : -1);
            if (currentIndex < 0 || next < 0 || next >= _slide.Layers.Count || !ResolveDrafts()) return;
            var slide = project.Slides.Single(s => s.PartName == part);
            project.ReorderLayer(slide, id, next);
            RefreshProject(part, "", id, -1); SetWorkspaceMode(false); ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus("Changed layer order. Undo restores the previous order.");
        }
        catch (Exception error) { ShowError("Could not reorder this layer", error); }
    }

    private void LayerProperties_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragInProgress || _marqueeActive || _storyView || _project == null || _slide == null || string.IsNullOrEmpty(_layerId)) return;
        var project = _project; var part = _slide.PartName; var id = _layerId;
        try
        {
            var currentBeforeDialog = project.Slides.Single(s => s.PartName == part);
            var duration = project.CanEditLayerTimelineDuration(currentBeforeDialog, id) ? project.GetLayerTimelineDuration(currentBeforeDialog, id) : (long?)null;
            var dialog = new LayerPropertiesDialog(project.GetLayerProperties(currentBeforeDialog, id), project.GetLayerRevisitSeekEvidence(currentBeforeDialog, id), duration,
                project.GetLayerTransitionEvidence(currentBeforeDialog, id)); if (IsVisible) dialog.Owner = this;
            if (_showLayerPropertiesDialog(dialog) != true || dialog.Properties is not { } properties || !ResolveDrafts()) return;
            project.RunTransaction(() =>
            {
                var slide = project.Slides.Single(s => s.PartName == part);
                project.SetLayerProperties(slide, id, properties);
                if (dialog.DurationMilliseconds is { } requestedDuration)
                {
                    slide = project.Slides.Single(s => s.PartName == part);
                    project.SetLayerTimelineDuration(slide, id, requestedDuration);
                }
            });
            RefreshProject(part, "", id, -1); SetWorkspaceMode(false); ReferenceCheck.IsChecked = false;
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Applied properties{(dialog.DurationMilliseconds.HasValue ? " and timeline duration" : "")} for layer {properties.Name}. Undo restores the previous settings as one action.");
        }
        catch (Exception error) { ShowError("Could not edit this layer", error); }
    }

    private void NewLayer_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragInProgress || _marqueeActive || _storyView || _project == null || _slide == null) return;
        var project = _project; var part = _slide.PartName;
        try
        {
            var dialog = new NewLayerDialog(project.GetBlankLayerLayouts()); if (IsVisible) dialog.Owner = this;
            if (_showNewLayerDialog(dialog) != true || dialog.Options is not { } options || !ResolveDrafts()) return;
            var slide = project.Slides.Single(s => s.PartName == part);
            var layer = project.CreateLayer(slide, options);
            RefreshProject(part, "", layer.Id, -1); SetWorkspaceMode(false); ReferenceCheck.IsChecked = false;
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Created layer {layer.Name}. Add its text and shapes in Properties. Undo removes the new layer.");
        }
        catch (Exception error) { ShowError("Could not create this layer", error); }
    }
}
