using System.IO;
using System.Windows;
using Microsoft.Win32;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Func<NewProjectDialog, bool?> _showNewProjectDialog = dialog => dialog.ShowDialog();
    private Func<string, string?>? _pickNewProjectPath = null;
    private Func<MessageBoxResult>? _askLeaveConfirmation = null;
    private async void NewProject_Click(object sender, RoutedEventArgs e) => await NewProjectAsync();

    private async Task NewProjectAsync()
    {
        if (_busy || _dragInProgress || _marqueeActive) return;
        var dialog = new NewProjectDialog(); if (IsVisible) dialog.Owner = this;
        if (_showNewProjectDialog(dialog) != true || dialog.Options is not { } options) return;
        var filename = new string(options.Title.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
        string? path;
        if (_pickNewProjectPath != null) path = _pickNewProjectPath(filename);
        else
        {
            var picker = new SaveFileDialog { Title = "Create a new course file", FileName = filename + ".story", DefaultExt = ".story", AddExtension = true,
                Filter = "Storyline project (*.story)|*.story", CheckPathExists = true, OverwritePrompt = false };
            path = picker.ShowDialog(this) == true ? picker.FileName : null;
        }
        if (path == null || !await ConfirmLeaveAsync()) return;
        SetBusy(true, "Creating your course", "Preparing the first scene and blank slide."); ErrorBanner.Visibility = Visibility.Collapsed;
        try
        {
            var project = await Task.Run(() => StoryProject.CreateNew(path, options));
            ApplyProject(project); SetWorkspaceMode(false); InspectorTabs.SelectedItem = ObjectInspectorTab;
            ReferenceCheck.IsChecked = false; Stage.Focus();
            SetStatus("Created your course. Add text or shapes in Properties, or add another slide or scene.");
        }
        catch (Exception error) { ShowError("Could not create this course", error, path); }
        finally { SetBusy(false); }
    }
}
