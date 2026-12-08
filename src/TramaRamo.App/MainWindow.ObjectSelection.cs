using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private readonly List<string> _selectedObjectIds = [];
    private string? _selectionSlidePart;
    private string _selectionLayer = "";
    private bool _applyingObjectSelection;
    private string? _timelineAnchorId;
    private bool _marqueeActive, _marqueeAdd;
    private Point _marqueeOrigin;
    private Rectangle? _marquee;
    private string[] _marqueeBefore = [];

    private StoryObject[] SelectedObjects() => _selectedObjectIds.Select(id => CurrentObjects().FirstOrDefault(o => o.Id == id)).OfType<StoryObject>().ToArray();
    private bool IsObjectSelected(StoryObject item) => _selectionSlidePart == item.PartName && _selectionLayer == item.LayerId && _selectedObjectIds.Contains(item.Id);

    private void SetSingleSelectionIds(StoryObject? item)
    {
        if (_selectionSlidePart != _slide?.PartName || _selectionLayer != _layerId) _timelineAnchorId = null;
        _selectedObjectIds.Clear(); if (item != null) _selectedObjectIds.Add(item.Id);
        _selectionSlidePart = _slide?.PartName; _selectionLayer = _layerId;
    }

    private void SetObjectSelection(IEnumerable<string> ids, string? primaryId = null)
    {
        var available = CurrentObjects().Select(o => o.Id).ToHashSet();
        var selected = ids.Where(available.Contains).Distinct().ToArray();
        primaryId = selected.Contains(primaryId) ? primaryId : selected.LastOrDefault();
        if (primaryId != null) selected = selected.Where(id => id != primaryId).Append(primaryId).ToArray();
        _selectedObjectIds.Clear(); _selectedObjectIds.AddRange(selected);
        _selectionSlidePart = _slide?.PartName; _selectionLayer = _layerId;
        var primary = CurrentObjects().FirstOrDefault(o => o.Id == primaryId);
        _applyingObjectSelection = true;
        try { SetObject(primary, _runIndex); }
        finally { _applyingObjectSelection = false; }
        SyncObjectListSelection(); UpdateStageSelection(); RenderTimeline(); UpdateChrome();
    }

    private void SyncObjectListSelection()
    {
        var current = ObjectList.SelectedItems.Cast<ObjectChoice>().Select(choice => choice.Item.Id).ToArray();
        if (current.Length == _selectedObjectIds.Count && current.All(_selectedObjectIds.Contains)) return;
        var previous = _loading; _loading = true;
        try
        {
            ObjectList.SelectedItems.Clear();
            foreach (var id in _selectedObjectIds)
                if (ObjectList.Items.Cast<ObjectChoice>().FirstOrDefault(c => c.Item.Id == id) is ObjectChoice choice) ObjectList.SelectedItems.Add(choice);
        }
        finally { _loading = previous; }
    }

    private void RefreshSelectionInspector()
    {
        var selected = SelectedObjects(); var multiple = selected.Length > 1;
        IndividualGeometryPanel.Visibility = TextPropertiesPanel.Visibility = multiple ? Visibility.Collapsed : Visibility.Visible;
        ArrangementExpander.IsExpanded = multiple;
        SelectionSummary.Text = selected.Length == 0 ? "No objects selected" : $"{selected.Length} selected | Ctrl/Shift-click to add";
        RefreshGroupControls();
        if (!multiple) return;
        var previous = _loading; _loading = true;
        try
        {
            ObjectTitle.Text = $"{selected.Length} objects selected";
            ObjectKind.Text = $"Last selected: {_object?.Name}. Select one object to edit its text or exact bounds.";
            XBox.IsEnabled = YBox.IsEnabled = WidthBox.IsEnabled = HeightBox.IsEnabled = false;
            RunCombo.IsEnabled = TextEditor.IsEnabled = false;
            BoundsHelp.Text = _project?.CanMoveObjects(selected) == true ? "Drag any selected object to move the selection. Complete source groups move with their member geometry." : "This selection includes incomplete groups or read-only geometry. Select an entire supported group to move it together.";
            EditHelp.Text = "Select one object to edit or format text.";
        }
        finally { _loading = previous; }
    }

    private void SelectStageObject(string id, ModifierKeys modifiers, bool preserveSelected = false)
    {
        if (_busy || !ResolveDrafts()) return;
        var additive = (modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;
        var ids = _selectedObjectIds.ToList();
        if (additive)
        {
            if (ids.Contains(id)) ids.Remove(id); else ids.Add(id);
        }
        else if (!preserveSelected || !ids.Contains(id)) ids = [id];
        SetObjectSelection(ids, ids.Contains(id) ? id : ids.LastOrDefault());
    }

    private void SelectAllObjects_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _slide == null || !ResolveDrafts()) return;
        SetObjectSelection(CurrentObjects().Where(o => !o.IsInherited && !o.IsVisualContainer).Select(o => o.Id)); Stage.Focus();
    }

    private void ClearObjectSelection_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || !ResolveDrafts()) return;
        SetObjectSelection([]); Stage.Focus();
    }

    private bool ObjectKeyboardFocus() => Stage.IsKeyboardFocusWithin || ObjectList.IsKeyboardFocusWithin;

    private void SelectTimelineObject(string id, ModifierKeys modifiers)
    {
        if ((modifiers & ModifierKeys.Shift) == 0)
        {
            _timelineAnchorId = id; SelectStageObject(id, modifiers); return;
        }
        if (_busy || !ResolveDrafts()) return;
        var objects = CurrentObjects();
        var ids = objects.Select(o => o.Id).ToArray();
        var start = Array.IndexOf(ids, _timelineAnchorId ?? _object?.Id ?? id);
        var end = Array.IndexOf(ids, id);
        if (start < 0 || end < 0) { _timelineAnchorId = id; SelectStageObject(id, ModifierKeys.None); return; }
        var range = ids.Skip(Math.Min(start, end)).Take(Math.Abs(end - start) + 1);
        SetObjectSelection(((modifiers & ModifierKeys.Control) != 0 ? _selectedObjectIds.ToArray() : []).Concat(range), id);
    }

    private void StageSelection_Down(object sender, MouseButtonEventArgs e)
    {
        if (_busy || _slide == null || ReferenceCheck.IsChecked == true || !ReferenceEquals(e.OriginalSource, Stage)) return;
        if (!ResolveDrafts()) { e.Handled = true; return; }
        _marqueeOrigin = e.GetPosition(Stage); _marqueeBefore = _selectedObjectIds.ToArray();
        _marqueeAdd = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;
        _marqueeActive = Stage.CaptureMouse(); Stage.Focus();
        if (_marqueeActive)
        {
            _marquee = new Rectangle { Stroke = Teal, StrokeThickness = 1, Fill = new SolidColorBrush(Color.FromArgb(24, 47, 59, 51)), IsHitTestVisible = false };
            Canvas.SetLeft(_marquee, _marqueeOrigin.X); Canvas.SetTop(_marquee, _marqueeOrigin.Y); Panel.SetZIndex(_marquee, int.MaxValue); Stage.Children.Add(_marquee);
        }
        e.Handled = true;
    }

    private void StageSelection_Move(object sender, MouseEventArgs e)
    {
        if (!_marqueeActive || _marquee == null) return;
        var rect = new Rect(_marqueeOrigin, e.GetPosition(Stage));
        Canvas.SetLeft(_marquee, rect.Left); Canvas.SetTop(_marquee, rect.Top); _marquee.Width = rect.Width; _marquee.Height = rect.Height;
        e.Handled = true;
    }

    private void StageSelection_Up(object sender, MouseButtonEventArgs e)
    {
        if (!_marqueeActive) return;
        var rect = new Rect(_marqueeOrigin, e.GetPosition(Stage));
        _marqueeActive = false; if (_marquee != null) Stage.Children.Remove(_marquee); _marquee = null; Stage.ReleaseMouseCapture();
        var ids = rect.Width + rect.Height < 4 ? [] : ObjectsInsideSelection(rect);
        SetObjectSelection((_marqueeAdd ? _marqueeBefore : []).Concat(ids)); e.Handled = true;
        RenderStage();
    }

    private string[] ObjectsInsideSelection(Rect selection) => _stageItems.Where(entry => entry.Item.LayerId == _layerId && !entry.Item.IsInherited && !entry.Item.IsVisualContainer)
        .Where(entry =>
        {
            var item = entry.Item;
            var bounds = new Rect(item.X, item.Y, item.Width, item.Height);
            if (Math.Abs(item.Rotation) > .00000001) bounds = new RotateTransform(item.Rotation, item.X + item.Width / 2, item.Y + item.Height / 2).TransformBounds(bounds);
            return selection.Contains(bounds);
        }).Select(entry => entry.Item.Id).ToArray();

    private void StageSelection_LostCapture(object sender, MouseEventArgs e)
    {
        if (!_marqueeActive) return;
        _marqueeActive = false; if (_marquee != null) Stage.Children.Remove(_marquee); _marquee = null;
    }
}
