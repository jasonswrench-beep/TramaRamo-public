using System.Windows;
using System.Windows.Controls;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Func<ObjectCreationDialog, bool?> _showCreationDialog = dialog => dialog.ShowDialog();

    private void CreateObject_Click(object sender, RoutedEventArgs e)
    {
        if (!ClipboardActionReady() || sender is not Button { Tag: string tag } || !Enum.TryParse<StoryNewObjectType>(tag, out var type)
            || _project?.CanCreateObject(_slide, _layerId) != true || !ResolveDrafts()) return;
        try
        {
            StoryObject? added = null;
            var project = _project; var slide = _slide!; var layer = _layerId;
            var dialog = new ObjectCreationDialog(type, options => added = project.CreateObject(slide, options, layer));
            if (IsVisible) dialog.Owner = this;
            _showCreationDialog(dialog);
            if (!dialog.IsCreated || added == null) return;
            ReferenceCheck.IsChecked = false; RefreshProject(slide.PartName, added.Id, layer, -1); SetObjectSelection([added.Id]);
            InspectorTabs.SelectedItem = ObjectInspectorTab; Stage.Focus(); ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus($"Added {added.Name}. Edit its text or placement in Properties; Undo removes the whole object.");
        }
        catch (Exception error) { RefreshProject(); ShowError("Could not add this object", error); }
    }
}
