# Unified preview event-batch plan (isolated 0.24, UNTESTED)

This increment prevents navigation and transient Number actions from independently consuming the same preview observations. `StoryPreviewBatchPlanner` is pure: it snapshots neither a live queue nor mutable project state. A caller supplies one ordered observation list, relative-navigation rules, Number Add Literal rules, optional prior Number state and one combined action budget.

The planner runs the existing closed evaluators over the same observation snapshot. It then merges navigation decisions and Number changes by event sequence and source-order value. Actions on the same event must have distinct source-order values, and nonempty rule identities must be unique across action types. The combined action count, rather than each evaluator's count alone, must fit the explicit 1–1,024 budget. Any ownership, ordering, type, finite-math, cycle, identity or budget failure rejects before a plan is returned.

The result contains detached observation, navigation, Number-state/change and unified ordered-action snapshots. Pure planning does not drain `StoryPreviewSession`, navigate, change a variable default, patch package bytes or add Undo history.

`StoryPreviewSession.DispatchBatch` is the atomic transient consumer. It plans against a copy of the pending queue and current detached Number state. Planning errors or competing navigation destinations leave the queue, playhead, navigation history and Number state unchanged. After all validation succeeds, it resolves the optional destination before committing, clears the observed queue once, replaces transient Number values with the detached result and applies at most one ordinary paused/zero-time navigation (which queues the destination TimelineStart). The returned dispatch log reports drained observations, navigation/Number action counts, destination, values and unified action order. Stored project defaults and Undo history remain unchanged.

Stored variable-action projection remains unavailable because the retained native example is object-owned `OnClick`; object click ownership has not yet been closed.

Focused source cases cover Number-before-navigation source order on one TimelineEnd observation, continued detached Number state, cross-action order/identity collisions, combined-budget rejection, successful drain/navigation, rejection retention and unchanged project/package history. Windows compilation remains deferred.
