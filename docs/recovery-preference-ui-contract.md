# Persistent recovery preference UI — UNTESTED SOURCE

The status bar now exposes separate accessible controls for **Recovery snapshots** and **Remember recovery choice**. The remember control explains that only the preference is stored and course content is never stored or opened by that action. Recovery remains off when no valid remembered choice exists.

On first window load, the editor reads the strict Core preference store once. Invalid content fails closed and is reported without rewriting it. A valid remembered enabled value enters the existing coordinator route: verified recovery copies stay under StoryCanvas application data, one write is serialized at a time and the source project is never overwritten or opened. A remembered disabled value leaves recovery off.

Changing either control persists only when the preference subsystem has loaded. Clearing **Remember recovery choice** stores remember/automatic false but deliberately leaves an already-enabled current session running until the user turns recovery off or closes the app. Closing stops the live coordinator without rewriting the retained preference, so an explicitly remembered enabled choice can apply next time.

Preference read/write failures uncheck the remember control and surface a status message without changing the open course, source bytes, recovery snapshots, dirty state or Undo history. Focused WPF source covers accessible labels/help, default-off behavior, remembered startup, explicit clearing, timer state and exact course/source/history preservation. Windows compilation, focus/AT review, timer failure injection and actual restart validation remain deferred.
