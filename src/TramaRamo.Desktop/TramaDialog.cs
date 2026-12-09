using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace TramaRamo.Desktop;

// The one dialog pattern of the cross-platform interface. See docs/avalonia-dialog-pattern.md.
//
// WPF's ShowDialog() blocks and returns bool?; Avalonia's ShowDialog(owner) returns a Task. Every TramaRamo dialog
// therefore derives from TramaDialog<TResult> and reports its answer through Completion, whichever way it was shown:
//   - the app shows it modally with ShowModalAsync(owner);
//   - a headless check shows it with Show(owner), drives its public controls, and awaits Completion.
// Both paths end in the same OnClosed, so a check exercises the dialog's own Accept/Cancel code, not a copy of it.
// Cancelled means default(TResult): use a reference or nullable result type, so "cancelled" is never a real answer.
public abstract class TramaDialog<TResult> : Window
{
    private readonly TaskCompletionSource<TResult?> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TResult? _result;
    private bool _accepted;

    protected TramaDialog()
    {
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Palette.Cream;
        // After the dialog's own Opened handlers, at input priority: the counterpart of the WPF app's DialogFocus.
        Opened += (_, _) => Dispatcher.UIThread.Post(FocusInitialControl, DispatcherPriority.Input);
    }

    // The dialog's answer: the accepted result, or default(TResult) when it was cancelled or closed.
    public Task<TResult?> Completion => _completion.Task;

    // True once Accept ran; lets checks tell "accepted default" from "cancelled" if a dialog ever needs it.
    public bool WasAccepted => _accepted;

    // The control that gets keyboard focus when the dialog opens. Null means the first control in tab order.
    protected virtual Control? InitialFocus => null;

    // Shows the dialog modally over owner and returns its answer. This is the production path.
    public Task<TResult?> ShowModalAsync(Window owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _ = ShowDialog(owner);
        return Completion;
    }

    protected void Accept(TResult result)
    {
        _result = result;
        _accepted = true;
        Close(result);
    }

    public void Cancel() => Close();

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _completion.TrySetResult(_accepted ? _result : default);
    }

    internal void FocusInitialControl()
    {
        if (!IsVisible || FocusManager is not { } focus) return;
        // A control the dialog already focused itself keeps focus.
        if (focus.GetFocusedElement() is Visual focused && !ReferenceEquals(focused, this) && TopLevel.GetTopLevel(focused) == this) return;
        IInputElement? target = InitialFocus is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } chosen ? chosen : focus.FindFirstFocusableElement();
        (target as InputElement)?.Focus(NavigationMethod.Tab);
    }

    internal IInputElement? FocusedElement => FocusManager?.GetFocusedElement();
}
