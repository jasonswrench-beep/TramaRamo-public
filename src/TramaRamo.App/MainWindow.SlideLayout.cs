using System.IO;
using System.Windows;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Func<ApplySlideLayoutDialog, bool?> _showApplySlideLayoutDialog = dialog => dialog.ShowDialog();

    private IReadOnlyList<TramaRamo.Core.StoryApplicableSlideLayout> ApplicableLayouts()
    {
        if (_project == null || _slide == null) return [];
        try { return _project.GetApplicableLayoutsForEmptySlide(_slide); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return []; }
    }

    private void RefreshApplyLayoutControl()
    {
        if (ApplyLayoutButton == null || ApplyLayoutHelp == null) return;
        var count = !_busy && !_storyView ? ApplicableLayouts().Count : 0;
        ApplyLayoutButton.IsEnabled = count > 0;
        ApplyLayoutHelp.Text = count > 0
            ? $"{count:N0} other proven same-master {(count == 1 ? "layout is" : "layouts are")} available. Only the explicit layout identity changes."
            : "Apply Layout is available only for a structurally empty slide with another proven layout under the same theme and master.";
    }

    private void ApplyLayout_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null || !ResolveDrafts()) return;
        var project = _project; var part = _slide.PartName; var objectId = _object?.Id; var layer = _layerId; var run = _runIndex;
        try
        {
            var current = project.Slides.SingleOrDefault(slide => slide.PartName == part)
                ?? throw new InvalidOperationException("The selected slide is no longer available.");
            var choices = project.GetApplicableLayoutsForEmptySlide(current);
            var dialog = new ApplySlideLayoutDialog(DisplaySlideName(current), choices); if (IsVisible) dialog.Owner = this;
            if (_showApplySlideLayoutDialog(dialog) != true || dialog.SelectedLayout == null) return;
            var selected = dialog.SelectedLayout;
            if (!project.CanApplyLayoutToEmptySlide(current, selected.LayoutId))
                throw new NotSupportedException("The selected layout is no longer an available sibling of this slide's current layout.");
            project.ApplyLayoutToEmptySlide(current, selected.LayoutId);
            RefreshProject(part, objectId, layer, run);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Applied {selected.LayoutName} to the empty slide as one edit. No content was reset; Undo restores the prior layout identity.");
        }
        catch (Exception error) { ShowError("Could not apply this slide layout", error); }
    }
}
