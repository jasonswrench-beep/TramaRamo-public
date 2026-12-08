using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Func<ProjectMetadataDialog, bool?> _showProjectMetadataDialog = dialog => dialog.ShowDialog();
    private Button? _projectMetadataButton;
    private Button ProjectMetadataButton
    {
        get
        {
            if (_projectMetadataButton != null) return _projectMetadataButton;
            _projectMetadataButton = new Button { Name = "ProjectMetadataButton", Content = "Course metadata…", IsEnabled = false, Padding = new Thickness(10, 7, 10, 7) };
            AutomationProperties.SetName(_projectMetadataButton, "Edit stored course title and author");
            AutomationProperties.SetHelpText(_projectMetadataButton, "Available when this file's stored course title and author can be edited safely. Applies as one undoable edit; Save a copy writes a separate project.");
            _projectMetadataButton.ToolTip = "Edit the stored course title and author when this file supports safe changes.";
            _projectMetadataButton.Click += ProjectMetadata_Click;
            if (ReportButton.Parent is Panel row)
            {
                var index = row.Children.IndexOf(ReportButton);
                row.Children.Insert(index < 0 ? row.Children.Count : index, _projectMetadataButton);
            }
            RegisterName(_projectMetadataButton.Name, _projectMetadataButton);
            return _projectMetadataButton;
        }
    }

    private void ProjectMetadata_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragInProgress || _marqueeActive || _project == null) return;
        var project = _project;
        try
        {
            var before = project.GetProjectMetadata();
            var dialog = new ProjectMetadataDialog(before); if (IsVisible) dialog.Owner = this;
            if (_showProjectMetadataDialog(dialog) != true || dialog.Metadata == null) return;
            if (!ReferenceEquals(project, _project) || !ResolveDrafts() || !ReferenceEquals(project, _project)) return;
            if (project.GetProjectMetadata() != before)
                throw new InvalidOperationException("Course metadata changed while the dialog was open. Reopen Course metadata to review the current values.");
            var metadata = dialog.Metadata;
            var part = _slide?.PartName; var objectId = _object?.Id; var layer = _layerId; var run = _runIndex;
            project.UpdateProjectMetadata(metadata.Title, metadata.Author);
            RefreshProject(part, objectId, layer, run);
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus(before.Title == metadata.Title && before.Author == metadata.Author
                ? "Stored course metadata was unchanged. Undo and Redo history were preserved."
                : "Updated stored course title and author as one edit. Undo restores both; Save a copy writes the project.");
        }
        catch (Exception error) { ShowError("Could not edit course metadata", error); }
    }
}
