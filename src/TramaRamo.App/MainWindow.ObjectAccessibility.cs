using System.Windows;
using System.Windows.Controls;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private sealed record ObjectAccessibilityChoice(string Display, StoryAccessibilityInclusion Inclusion)
    {
        public override string ToString() => Display;
    }
    private static readonly ObjectAccessibilityChoice[] ObjectAccessibilityChoices =
    [
        new("Included in accessible output", StoryAccessibilityInclusion.Included),
        new("Decorative / excluded", StoryAccessibilityInclusion.Excluded)
    ];

    private void RefreshObjectAccessibilityControl()
    {
        if (ObjectAccessibilityCombo == null || ApplyObjectAccessibilityButton == null || ObjectAccessibilityHelp == null) return;
        if (ObjectAccessibilityCombo.ItemsSource == null) ObjectAccessibilityCombo.ItemsSource = ObjectAccessibilityChoices;
        var selected = SelectedObjects();
        var inclusion = StoryAccessibilityInclusion.Unspecified;
        var editable = !_busy && !_storyView && !_dragInProgress && !_marqueeActive && !HasDrafts
            && selected.Length == 1 && _project?.TryGetObjectAccessibilityInclusion(selected[0], out inclusion) == true;
        var loading = _loading; _loading = true;
        ObjectAccessibilityCombo.SelectedItem = editable && inclusion != StoryAccessibilityInclusion.Unspecified
            ? ObjectAccessibilityChoices.Single(choice => choice.Inclusion == inclusion) : null;
        _loading = loading;
        ObjectAccessibilityCombo.IsEnabled = editable;
        ObjectAccessibilityHelp.Text = editable
            ? inclusion == StoryAccessibilityInclusion.Unspecified
                ? "No direct inclusion value is stored. Choose Included or Decorative explicitly before accessible HTML export. Labels, descriptions and focus order are unchanged."
                : inclusion == StoryAccessibilityInclusion.Included
                    ? "This direct object is included. The action changes only its existing inclusion flag; labels, descriptions and focus order are unchanged."
                    : "This direct object is decorative/excluded. The action changes only its existing inclusion flag; labels, descriptions and focus order are unchanged."
            : "Select one unique independent direct slide or layer object with closed accessibility ownership and resolve any editor drafts.";
        RefreshObjectAccessibilityApplyState(editable, editable ? inclusion : StoryAccessibilityInclusion.Unspecified);
    }

    private void RefreshObjectAccessibilityApplyState()
    {
        var selected = SelectedObjects();
        var inclusion = StoryAccessibilityInclusion.Unspecified;
        var editable = !_busy && !_storyView && !_dragInProgress && !_marqueeActive && !HasDrafts
            && selected.Length == 1 && _project?.TryGetObjectAccessibilityInclusion(selected[0], out inclusion) == true;
        RefreshObjectAccessibilityApplyState(editable, editable ? inclusion : StoryAccessibilityInclusion.Unspecified);
    }

    private void RefreshObjectAccessibilityApplyState(bool editable, StoryAccessibilityInclusion current)
    {
        var choice = ObjectAccessibilityCombo.SelectedItem as ObjectAccessibilityChoice;
        ApplyObjectAccessibilityButton.IsEnabled = editable && choice != null && choice.Inclusion != current;
    }

    private void ObjectAccessibility_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) RefreshObjectAccessibilityApplyState();
    }

    private void ApplyObjectAccessibility_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null
            || ObjectAccessibilityCombo.SelectedItem is not ObjectAccessibilityChoice choice) return;
        if (!ResolveDrafts()) { RefreshObjectAccessibilityControl(); return; }
        var selected = SelectedObjects();
        if (selected.Length != 1) { RefreshObjectAccessibilityControl(); return; }
        var project = _project; var item = selected[0]; var part = item.PartName; var objectId = item.Id;
        var layer = item.LayerId; var run = _runIndex;
        try
        {
            if (!project.TryGetObjectAccessibilityInclusion(item, out var current))
                throw new NotSupportedException("This object no longer has one closed direct accessibility owner.");
            if (current == choice.Inclusion) { RefreshObjectAccessibilityControl(); return; }
            project.SetObjectAccessibilityInclusion(item, choice.Inclusion);
            RefreshProject(part, objectId, layer, run);
            ErrorBanner.Visibility = Visibility.Collapsed; ObjectAccessibilityCombo.Focus();
            SetStatus(choice.Inclusion == StoryAccessibilityInclusion.Included
                ? "Included this direct object in accessible output. Only its source inclusion flag changed; Undo restores the exact prior source."
                : "Marked this direct object decorative/excluded. Only its source inclusion flag changed; Undo restores the exact prior source.");
        }
        catch (Exception error)
        {
            RefreshProject(part, objectId, layer, run);
            ShowError("Could not change object accessibility inclusion", error);
        }
    }
}
