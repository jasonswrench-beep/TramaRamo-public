using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private void AlignObject_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string alignment } || !Enum.TryParse<StoryAlignment>(alignment, true, out var mode)) return;
        ArrangeSelection(() => _project!.AlignObjects(SelectedObjects(), mode, SelectedObjects().Length == 1 || AlignToSlideCheck.IsChecked == true ? StoryAlignmentReference.Slide : StoryAlignmentReference.Selection));
    }

    private void PlaceObject(StoryObject item, double x, double y, double width, double height)
    {
        if (_project == null) return;
        try
        {
            _project.UpdateBounds(item, x, y, width, height); ReferenceCheck.IsChecked = false;
            RefreshProject(_slide?.PartName, item.Id, item.LayerId, _runIndex);
            Stage.Focus(); SetStatus("Object placement applied. Save a copy to write your changes.");
        }
        catch (Exception error) { RefreshProject(_slide?.PartName, item.Id); ShowError("Could not place this object", error); }
    }

    private bool NudgeObject(Key key, bool largeStep)
    {
        if (_storyView || _project?.CanMoveObjects(SelectedObjects()) != true || ReferenceCheck.IsChecked == true || HasDrafts || _dragInProgress) return false;
        if (!Stage.IsKeyboardFocusWithin) return false;
        if (key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return false;
        var step = largeStep ? 10 : 1;
        var dx = key == Key.Left ? -step : key == Key.Right ? step : 0;
        var dy = key == Key.Up ? -step : key == Key.Down ? step : 0;
        ArrangeSelection(() => _project!.MoveObjects(SelectedObjects(), dx, dy));
        return true;
    }

    private void AddResizeHandle(Grid content, Border frame, StoryObject item)
    {
        if (!item.CanResizeBounds || item.Rotation != 0) return;
        var handle = new Thumb { Width = 11, Height = 11, Background = Teal, BorderBrush = Brushes.White, BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Cursor = Cursors.SizeNWSE,
            Visibility = Visibility.Collapsed, ToolTip = "Drag to resize; hold Shift to keep proportions", Tag = "resize" };
        System.Windows.Automation.AutomationProperties.SetName(handle, "Resize selected object");
        var width = item.Width; var height = item.Height;
        var origin = new Point(); var resizing = false;
        handle.DragStarted += (_, _) =>
        {
            if (_busy || HasDrafts || ReferenceCheck.IsChecked == true || _selectedObjectIds.Count != 1) { handle.CancelDrag(); return; }
            origin = Mouse.GetPosition(Stage); width = item.Width; height = item.Height; resizing = true; _dragInProgress = true;
        };
        handle.DragDelta += (_, _) =>
        {
            if (!resizing) return;
            var point = Mouse.GetPosition(Stage);
            width = Math.Clamp(item.Width + point.X - origin.X, 1, 100000); height = Math.Clamp(item.Height + point.Y - origin.Y, 1, 100000);
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) height = Math.Clamp(width * item.Height / item.Width, 1, 100000);
            frame.Width = width; frame.Height = height;
        };
        handle.DragCompleted += (_, e) =>
        {
            if (!resizing) return;
            resizing = false; _dragInProgress = false;
            if (e.Canceled) { RefreshProject(_slide?.PartName, item.Id); return; }
            PlaceObject(item, item.X, item.Y, width, height);
        };
        content.Children.Add(handle);
    }

    private void ArrangeSelection(Action action)
    {
        if (_busy || _project == null || SelectedObjects().Length == 0 || !ResolveDrafts()) return;
        try
        {
            action(); ReferenceCheck.IsChecked = false; RefreshProject(); Stage.Focus();
            SetStatus($"Arrangement applied to {_selectedObjectIds.Count} selected objects. Undo restores the entire action.");
        }
        catch (Exception error) { RefreshProject(); ShowError("Could not arrange the selection", error); }
    }

    private void DistributeObjects_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<StoryDistribution>(tag, true, out var direction))
            ArrangeSelection(() => _project!.DistributeObjects(SelectedObjects(), direction));
    }

    private void MatchObjectSize_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<StoryMatchSize>(tag, true, out var dimension))
            ArrangeSelection(() => _project!.MatchObjectSize(SelectedObjects(), dimension));
    }

    private void OrderObjects_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && Enum.TryParse<StoryObjectOrder>(tag, true, out var order)) ChangeSelectionOrder(order);
    }
    private void ChangeSelectionOrder(StoryObjectOrder order) => ArrangeSelection(() => _project!.ReorderObjects(SelectedObjects(), order));
}
