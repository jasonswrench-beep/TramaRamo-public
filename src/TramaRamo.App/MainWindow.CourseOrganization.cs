using System.Windows;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Func<CourseOrganizationDialog, bool?> _showCourseOrganizationDialog = dialog => dialog.ShowDialog();

    private void OrganizeCourse_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _project == null || _dragInProgress || _marqueeActive || !ResolveDrafts()) return;
        var project = _project;
        var sceneId = _storyView ? _selectedFlowSceneId : project.Scenes.FirstOrDefault(s => s.Slides.Any(sl => sl.PartName == _slide?.PartName))?.Id;
        var part = _storyView ? FlowSlide(_selectedFlowSlideId)?.PartName : _slide?.PartName;
        var dialog = new CourseOrganizationDialog(project, sceneId, part, () =>
        {
            RefreshProject(_slide?.PartName, _object?.Id, _layerId);
            RenderStoryMap();
        });
        if (IsVisible) dialog.Owner = this;
        _showCourseOrganizationDialog(dialog);
        UpdateChrome();
    }
}
