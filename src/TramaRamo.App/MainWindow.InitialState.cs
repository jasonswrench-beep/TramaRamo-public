using System.Windows;
using System.Windows.Controls;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private void ApplyInitialState_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragInProgress || _marqueeActive || _storyView || _project == null || _slide == null || SelectedObjects().Length == 0) return;
        if (InitialStateCombo.SelectedItem is not string state) return;
        var project = _project; var part = _slide.PartName; var id = _object?.Id; var layer = _layerId; var selected = SelectedObjects().Select(o => o.Id).ToArray();
        try
        {
            if (!ResolveDrafts()) return;
            var current = project.Slides.Single(s => s.PartName == part); var objects = ObjectsOnLayer(current, layer).Where(o => selected.Contains(o.Id)).ToArray();
            if (objects.Length != selected.Length) throw new InvalidOperationException("The selected objects changed while resolving drafts.");
            project.SetInitialState(objects, state);
            RefreshProject(part, id, layer, -1); SetObjectSelection(selected, id); ErrorBanner.Visibility = Visibility.Collapsed;
            Stage.Focus(); SetStatus($"Applied initial {state} state. Owned state artwork remains unchanged; Undo restores the previous state.");
        }
        catch (Exception error) { ShowError("Could not edit initial state", error); }
    }
}
