using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace TramaRamo.App;

/// <summary>
/// Gives every owned dialog a first keyboard focus inside it. Without this, most dialogs opened with focus on the window
/// itself, so a screen reader read only the title and the first Tab press was needed to reach any control (live UI
/// Automation sweep, round 99). Dialogs that focus a chosen control in their own Loaded handler keep that choice: this
/// runs after them, at Input priority, and acts only when focus is still outside the dialog's controls.
/// </summary>
internal static class DialogFocus
{
    private static bool _registered;

    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));
    }

    private static void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Window window || window.Owner is null) return;
        window.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => FocusFirstControl(window));
    }

    internal static bool FocusFirstControl(Window window)
    {
        if (!window.IsLoaded) return false;
        if (Keyboard.FocusedElement is DependencyObject focused && !ReferenceEquals(focused, window) && Window.GetWindow(focused) == window) return false;
        if (FocusManager.GetFocusedElement(window) is DependencyObject logical && !ReferenceEquals(logical, window)) return false;
        return window.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }
}
