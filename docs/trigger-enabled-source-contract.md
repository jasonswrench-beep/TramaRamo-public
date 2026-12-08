# Direct slide-trigger enabled state — isolated 0.24

This increment continues the guide's trigger management workflow from PDF pages 183–184/printed pages 165–166. Existing stored actions expose an enabled state, and the editor now changes that explicit Boolean only inside the same closed direct base-slide navigation-trigger boundary used for ordering. It does not execute triggers or infer runtime results.

## Closed source boundary

The complete list must satisfy `trigger-ordering-source-contract.md`: direct user-owned navigation triggers with unique GUIDs, mapped nonempty events, explicit `enabled="true"` or `enabled="false"`, unambiguous relative/specific targets, empty conditions, no Else/nesting, and no unknown or explicit ordering fields. Object/layer/state/internal owners and mixed/unmapped lists remain read-only. The current conservative resolver requires at least two direct triggers because this action extends the independently specified ordering list rather than broadening source ownership.

## Exact mutation

Only the selected trigger data element's existing unqualified `enabled` attribute is patched to lowercase `true` or `false`. Identity, display name, event, action/subtype, target, order, condition list, sibling blocks, lexical whitespace, unknown package data and every other part stay source-owned. Applying the current state is a no-op that preserves Redo. One accepted change is one Undo action; Undo restores exact slide bytes and Save Copy/reopen retains the explicit state.

The Triggers pane adds an accessible **Enable/Disable** action, retains selected trigger identity across model refresh, changes its label to the inverse action and resolves drafts before mutation. Unsupported cards remain visible through the existing read-only inspector.

## Deferred validation

A focused Core case covers true/false projection, one-attribute lexical mutation, model refresh, Save Copy/reopen, exact Undo/Redo/no-op and shared invalid-list rejection. The routed WPF scenario now covers accessible button state, dynamic Enable/Disable labeling, selection retention and exact Undo. This runtime has no .NET/Windows toolchain, so source compilation, full regression, actual editor review and disposable Storyline 360 Save As/close/reopen inventory remain **UNTESTED**.
