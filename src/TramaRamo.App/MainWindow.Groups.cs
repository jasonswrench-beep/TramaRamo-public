using System.Windows;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private StoryGroup? ContainingGroup() => _project != null && _object != null ? _project.FindContainingGroup(_object) : null;

    private void RefreshGroupControls()
    {
        var group = ContainingGroup();
        GroupSelectionPanel.Visibility = group == null ? Visibility.Collapsed : Visibility.Visible;
        SelectGroupButton.IsEnabled = !_busy && group?.CanMove == true;
        PositionGroupButton.IsEnabled = !_busy && group?.CanMove == true;
        ResizeGroupButton.IsEnabled = !_busy && group != null && _project?.CanResizeGroup(group) == true;
        GroupSelectionText.Text = group == null ? "" : $"{group.Name} | {group.MemberIds.Count} group members";
        GroupMovementHelp.Text = group == null ? "" : group.MemberIds.All(_selectedObjectIds.Contains)
            ? "Complete group selected. Drag a selected member or use arrow keys to move it together."
            : "Select the entire group to move its members and group bounds together.";
    }

    private void SelectGroup_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _project == null || !ResolveDrafts()) return;
        var group = ContainingGroup();
        if (group?.CanMove != true) return;
        SetObjectSelection(group.MemberIds, _object?.Id); Stage.Focus();
        SetStatus($"Selected {group.Name}: {group.MemberIds.Count} members. Drag or use arrow keys to move the whole group; Undo restores the entire move.");
    }

    private void PositionGroup_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _project == null || !ResolveDrafts()) return;
        var group = ContainingGroup(); if (group?.CanMove != true) return;
        var project = _project;
        var dialog = new GroupPositionDialog(group, (x, y) => project.UpdateGroupPosition(group, x, y)) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        ReferenceCheck.IsChecked = false; RefreshProject(); Stage.Focus();
        SetStatus("Group position applied. Undo restores the entire move; save a copy to write your changes.");
    }

    private void ResizeGroup_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _project == null || !ResolveDrafts()) return;
        var group = ContainingGroup(); if (group == null || !_project.CanResizeGroup(group)) return;
        var project = _project;
        var dialog = new GroupBoundsDialog(group, (x, y, width, height) => project.UpdateGroupBounds(group, x, y, width, height)) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        ReferenceCheck.IsChecked = false; RefreshProject(); Stage.Focus();
        SetStatus("State-free group bounds applied. Undo restores every nested member and group bound; save a copy to write your changes.");
    }
}
