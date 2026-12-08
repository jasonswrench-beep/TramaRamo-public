# StoryCanvas 0.5 release checks

The final published app and Core DLLs match the exact hashes recorded by the passing reports below.

| Suite | Passed | Failed |
| --- | ---: | ---: |
| text-authoring-v05-check-results.json | 44 | 0 |
| authoring-ui-v05-check-results.json | 7 | 0 |
| desktop-v05-check-results.json | 24 | 0 |
| flow-v05-check-results.json | 18 | 0 |

The text suite samples 179 edited objects including 83 Normal-state labels across 32 ZIP/XML projects. Its focused fixtures cover formatting, paragraph insertion/removal, clearing/restoring labels, Unicode/XML characters, matching versus custom state labels, whole-text then run editing, find/replace, validation, foreign-model rejection, atomic rollback and undo/redo. The standard package suite covers all 35 current inputs: 32 ZIP/XML projects passed; three legacy OLE containers were rejected with an explanatory message. It verifies byte-identical no-change saves, source-overwrite refusal, raw untouched records, relationships, edit/reopen and unchanged original hashes.

Desktop checks now follow the scene-focused map introduced in 0.4. Former all-slide-map assertions were replaced by scene-overview/focus navigation; the newer flow suite checks explicit destinations, scene identity, optional connections and orthogonal routes. Historical 0.3 reports remain preserved. The authoring suite also verifies selection remains on the requested object after delayed navigation events.

An arranged client-area capture was reviewed for the Quiz Module 5 label editor after embedded images loaded. It exposed a toolbar text-encoding defect which was corrected. Pointer-based dragging and keyboard focus have not received an independent native desktop interaction pass. The in-process checks exercise the actual controls and placement methods, rather than claiming native pointer/device equivalence.

Native Storyline launch timed out during the compatibility attempt, before a project was opened. No native acceptance, native pixel equivalence, scoring, interaction playback or publishing claim is made. Basic resize applies only to supported simple objects; state/group geometry stays restricted until coordinated transformations are implemented.
