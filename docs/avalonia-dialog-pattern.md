# Dialogs in the cross-platform interface (Avalonia)

Settled 2026-12-08, before any WPF dialog is ported. Code: `src/TramaRamo.Desktop/TramaDialog.cs`. First user:
`CaptionTracksDialog`. Checks: `tests/TramaRamo.DesktopShellChecks` ("Dialog pattern: ..." and "Caption tracks: ...").

## Why a new pattern

WPF's `ShowDialog()` blocks and returns `bool?`. The WPF app's test seams are private `Func<TDialog, bool?>` fields that
tests set by reflection; tests call `dialog.Show()` and the dialog falls back to `Close()`, because setting a modal
`DialogResult` throws there. Avalonia's `ShowDialog(owner)` returns a `Task` instead and doesn't block, so the WPF
shape doesn't carry over.

## The pattern

1. **Every dialog derives from `TramaDialog<TResult>`.** Its answer is `Completion` (a `Task<TResult?>`):
   - `Accept(result)` closes the dialog with that answer.
   - `Cancel()`, the Escape key (a button with `IsCancel = true`) or closing the window give `default(TResult)`.
   - Use a reference or nullable result type, so "cancelled" is never a real answer. A viewer with no answer uses
     `bool` and always returns `false`.
   - `Completion` is set in `OnClosed`, so every way of closing reports exactly once.
2. **One seam per dialog, typed `Func<TDialog, Task<TResult>>`, as an `internal` field on the window.** The default is
   `dialog => dialog.ShowModalAsync(this)`. Checks reach the field through `InternalsVisibleTo`, not reflection.
   The seam receives the real dialog; a check shows it with `Show(owner)`, drives its public controls and returns
   `dialog.Completion`. Production and checks therefore run the dialog's own Accept and Cancel code.
3. **The window opens dialogs through `RunDialogAsync(dialog, seam, returnFocusTo)`.**
   - One dialog at a time: while one is open, a second request returns `default` and shows nothing.
   - When the dialog closes, keyboard focus goes back to the control that opened it.
4. **First focus.** After `Opened`, at input priority, the dialog focuses `InitialFocus` (override it) or the first
   control in tab order, unless the dialog already focused a control itself. This is the counterpart of the WPF app's
   `DialogFocus` (round 99), so a screen reader starts on a control, not the window title.
5. **Default and cancel buttons.** Use `IsDefault` (Enter) and `IsCancel` (Escape) on buttons as in WPF; the checks
   press both keys through Avalonia.Headless.
6. **Work outside the UI thread.** Read Core data before showing the dialog (`await Task.Run(...)`), and report read
   errors in the status line instead of opening an empty dialog.

## Porting a WPF dialog

- Keep the public control properties and message constants, so the WPF check's assertions port almost word for word.
- Replace `IsCancel`/`IsDefault` Close handlers with `Cancel()` and `Accept(...)`.
- Replace `Loaded += ... Focus()` with an `InitialFocus` override.
- Replace WPF `AutomationProperties.LabeledBy` with `AutomationProperties.SetName`/`SetLabeledBy` as Avalonia offers.
  Keep the rule that live status text never gets a fixed name.
- Port the dialog's check into `tests/TramaRamo.DesktopShellChecks` (or a per-feature headless project) in the same
  change.

## Headless checks: always wait for the whole body

`HeadlessUnitTestSession.Dispatch` has no overload for an async body without a result. `Dispatch(async () => ...)`
binds to `Dispatch<Task>(Func<Task>)` and completes at the body's first `await`, so any failure after that is lost.
The checks run every body through `OnUi`, which returns a value and so binds to `Dispatch<int>(Func<Task<int>>)`, which
waits. A planted failure after an `await` passes silently with the old form and fails with `OnUi`; the logs are in
round12-dialog-pattern-* in the validation folder.
