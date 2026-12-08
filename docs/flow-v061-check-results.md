# Course flow 0.6.1 component checks

Ran 2026-11-22. **18 checks passed; 0 failed.** The actual WPF app was arranged at a 1280 × 800 client area using real resources, navigation models, event handlers and a dispatcher synchronization context. No Windows UI or vendor-app automation was used.

| Check | Result |
| --- | --- |
| Call Center opens in course overview with 19 readable, nonoverlapping scene cards | Passed |
| Course connections use only orthogonal segments and point into their real destination scenes | Passed |
| Default course view shows outgoing routes; incoming and All connections are opt-in | Passed |
| Scene drilldown and Back preserve scene identity and selected slide | Passed |
| Focused slides default to outgoing routes and retain honest external-scene portals | Passed |
| Focused incoming toggle exposes real return routes without cluttering the default view | Passed |
| Forward incoming routes remain forward when their portal is drawn below the target | Passed |
| Explicit route activation selects its exact non-first target slide | Passed |
| Scene-target route activation focuses the scene without guessing an entry slide | Passed |
| Conditional and Else routes expose readable source and condition context | Passed |
| Course search exposes matching slide cards and clearing it restores the overview | Passed |
| Course zoom changes scale while Fit width keeps scene labels readable | Passed |
| View changes retain unapplied slide-name drafts | Passed |
| Course inspection leaves Call Center bytes and edit state unchanged | Passed |
| One-scene M5 quiz opens directly into its 13-slide scene focus | Passed |
| Relative Next route candidates remain clearly labeled as inferred | Passed |
| Selecting and opening a focused slide enters the normal editor | Passed |
| One-scene inspection preserves original quiz bytes and clean edit state | Passed |

Full client-area internal captures are in `work/storycanvas-v061-flow`. The JSON report records exact app/Core hashes, control bounds and diagram measurements. Source hashes must remain unchanged. These checks establish structural readability and route identity, not native pixel equivalence, executed conditions, interaction playback, or compatibility of edited packages with native Storyline.
