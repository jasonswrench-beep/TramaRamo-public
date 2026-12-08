using System.Windows;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Func<SlideCreationDialog, bool?> _showSlideCreationDialog = dialog => dialog.ShowDialog();
    private void NewSlide_Click(object sender, RoutedEventArgs e) => ShowSlideCreation(false);
    private void NewScene_Click(object sender, RoutedEventArgs e) => ShowSlideCreation(true);

    private void ShowSlideCreation(bool newScene)
    {
        if (_busy || _project == null || _dragInProgress || _marqueeActive || !ResolveDrafts()) return;
        try
        {
            var scene = _storyView ? FlowScene(_selectedFlowSceneId) : SceneOfSlide(_slide?.Id);
            var part = _storyView ? FlowSlide(_selectedFlowSlideId)?.PartName : _slide?.PartName;
            var dialog = new SlideCreationDialog(_project, newScene, scene?.Id, part);
            if (IsVisible) dialog.Owner = this;
            _showSlideCreationDialog(dialog);
            if (!dialog.IsCreated || dialog.CreatedSlide == null) return;
            var added = dialog.CreatedSlide;
            ReferenceCheck.IsChecked = false;
            RefreshProject(added.PartName, null, "", -1); SelectFlowSlideForMap(added); SetWorkspaceMode(false);
            InspectorTabs.SelectedItem = ObjectInspectorTab; Stage.Focus(); ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus(newScene ? "Created the scene and its first slide. Add text or shapes in Properties; Undo removes both together."
                : "Added a blank slide. Add text or shapes in Properties; Undo removes the slide.");
        }
        catch (Exception error) { RefreshProject(); ShowError("Could not add this slide", error); }
    }
}
