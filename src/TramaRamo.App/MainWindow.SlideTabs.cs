using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    // Workspace state only. Closing a tab never deletes source or marks a save.
    private sealed record SlideTabView(string Layer, string? Object, int Run);
    private readonly List<string> _openSlideParts = [];
    private readonly Dictionary<string, SlideTabView> _slideTabViews = new(StringComparer.Ordinal);
    private string? _activeSlideTab;
    private bool _syncingSlideTabs, _resettingSlideTabs;

    private void ResetOpenSlideTabs()
    {
        _resettingSlideTabs = true;
        _openSlideParts.Clear(); _slideTabViews.Clear(); _activeSlideTab = null;
        if (OpenSlideTabs != null) OpenSlideTabs.Children.Clear();
    }

    private void RememberSlideTabView()
    {
        if (!_storyView && _slide != null && _activeSlideTab == _slide.PartName && _openSlideParts.Contains(_slide.PartName))
            _slideTabViews[_slide.PartName] = new(_layerId, _object?.Id, _runIndex);
    }

    private void TrackOpenSlideTab(string part, bool openNew = false)
    {
        if (_resettingSlideTabs || _project?.Slides.Any(s => s.PartName == part) != true) return;
        if (!_openSlideParts.Contains(part))
        {
            var slot = _activeSlideTab == null ? -1 : _openSlideParts.IndexOf(_activeSlideTab);
            // Navigation in the scene strip replaces the active view, as in the guide.
            if (!openNew && slot >= 0) { _slideTabViews.Remove(_openSlideParts[slot]); _openSlideParts[slot] = part; }
            else _openSlideParts.Add(part);
        }
        _activeSlideTab = part;
    }

    private void RefreshOpenSlideTabs()
    {
        if (OpenSlideTabs == null || _syncingSlideTabs) return;
        _syncingSlideTabs = true;
        try
        {
            var valid = _project?.Slides.Select(s => s.PartName).ToHashSet(StringComparer.Ordinal) ?? [];
            _openSlideParts.RemoveAll(p => !valid.Contains(p));
            foreach (var key in _slideTabViews.Keys.Where(p => !valid.Contains(p)).ToArray()) _slideTabViews.Remove(key);
            if (_activeSlideTab != null && !valid.Contains(_activeSlideTab)) _activeSlideTab = null;
            if (!_storyView && _slide != null) TrackOpenSlideTab(_slide.PartName);
            OpenSlideTabs.Children.Clear();
            SlideViewTab.Visibility = _openSlideParts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var part in _openSlideParts)
            {
                var slide = _project!.Slides.Single(s => s.PartName == part);
                var label = $"{SlideNumber(slide)}  {Shorten(DisplaySlideName(slide), 30)}{(slide.IsChanged ? " *" : "")}";
                var active = !_storyView && part == _activeSlideTab;
                var panel = new StackPanel { Orientation = Orientation.Horizontal };
                var select = new Button { Content = label, Tag = part, ToolTip = DisplaySlideName(slide), Padding = new Thickness(12, 5, 5, 5),
                    Margin = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = active ? Teal : Ink, IsEnabled = !_busy };
                AutomationProperties.SetName(select, "Open slide " + DisplaySlideName(slide));
                select.Click += (_, _) => ActivateSlideTab(part);
                var close = new Button { Content = "×", Tag = part, ToolTip = "Close slide tab", Padding = new Thickness(5, 3, 8, 3),
                    Margin = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, IsEnabled = !_busy };
                AutomationProperties.SetName(close, "Close slide tab " + DisplaySlideName(slide));
                close.Click += (_, _) => CloseSlideTab(part, false);
                var menu = new ContextMenu();
                var closeItem = new MenuItem { Header = "Close tab", IsEnabled = !_busy }; closeItem.Click += (_, _) => CloseSlideTab(part, false);
                var others = new MenuItem { Header = "Close other tabs", IsEnabled = !_busy }; others.Click += (_, _) => CloseSlideTab(part, true);
                menu.Items.Add(closeItem); menu.Items.Add(others);
                panel.Children.Add(select); panel.Children.Add(close);
                OpenSlideTabs.Children.Add(new Border { Child = panel, Background = active ? Brushes.White : Brushes.Transparent, ContextMenu = menu });
            }
        }
        finally { _syncingSlideTabs = false; }
    }

    private void OpenFocusedSlideTab(string part)
    {
        _slideTabViews.TryGetValue(part, out var view);
        TrackOpenSlideTab(part, true);
        if (view != null && _project?.Slides.SingleOrDefault(s => s.PartName == part) is StorySlide slide)
            SetSlide(slide, view.Layer, view.Object, view.Run);
        SetWorkspaceMode(false);
    }

    private void ActivateSlideTab(string part)
    {
        if (_busy || _dragInProgress || _marqueeActive || !_openSlideParts.Contains(part)) return;
        QueueNavigation(() =>
        {
            if (_busy || _dragInProgress || _marqueeActive || !_openSlideParts.Contains(part) || !ResolveDrafts()) return;
            var slide = _project?.Slides.SingleOrDefault(s => s.PartName == part);
            if (slide == null) { RefreshOpenSlideTabs(); return; }
            RememberSlideTabView();
            _activeSlideTab = part;
            _slideTabViews.TryGetValue(part, out var view);
            SetSlide(slide, view?.Layer ?? "", view?.Object, view?.Run ?? 0);
            RestoreSelectionVisuals(); SetWorkspaceMode(false);
        });
    }

    private void CloseSlideTab(string part, bool others)
    {
        if (_busy || _dragInProgress || _marqueeActive || !_openSlideParts.Contains(part)) return;
        QueueNavigation(() =>
        {
            if (_busy || _dragInProgress || _marqueeActive || !_openSlideParts.Contains(part)) return;
            string[] removing = others ? _openSlideParts.Where(p => p != part).ToArray() : [part];
            if (removing.Length == 0) return;
            if (_slide != null && removing.Contains(_slide.PartName) && !ResolveDrafts()) return;
            RememberSlideTabView();
            var position = _activeSlideTab == null ? 0 : Math.Max(0, _openSlideParts.IndexOf(_activeSlideTab));
            var activeRemoved = _activeSlideTab != null && removing.Contains(_activeSlideTab);
            foreach (var key in removing) { _openSlideParts.Remove(key); _slideTabViews.Remove(key); }
            if (activeRemoved)
            {
                _activeSlideTab = _openSlideParts.Count == 0 ? null : _openSlideParts[Math.Min(position, _openSlideParts.Count - 1)];
                if (_activeSlideTab != null)
                {
                    var slide = _project!.Slides.Single(s => s.PartName == _activeSlideTab);
                    _slideTabViews.TryGetValue(_activeSlideTab, out var view);
                    SetSlide(slide, view?.Layer ?? "", view?.Object, view?.Run ?? 0); RestoreSelectionVisuals();
                }
                else SetWorkspaceMode(true);
            }
            RefreshOpenSlideTabs();
        });
    }
}
