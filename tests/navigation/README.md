# Navigation reference checks

Run `dotnet run --project tests/navigation/NavigationChecks.csproj` from the StoryCanvas directory. Optional arguments replace the five default local project paths. The final verification also supplied the Call Center project as a sixth input.

The check reads ZIP/XML independently of the Core importer, compares every stored navigation trigger and nested `elseTrigger` in package order, checks exact jump references, raw events, conditions, enabled flags, and source/layer/object ownership, and verifies original SHA-256 values remain unchanged. Repeated trigger GUIDs in object states are retained as separate records.

On November 21, 2026, all **4,126 assertions passed** for six actual projects: **379 navigation actions across 154 slides**, plus an eleven-action independent fixture.

| Project | Slides | Navigation actions | Scene routes | Else routes |
| --- | ---: | ---: | ---: | ---: |
| Module 2 | 48 | 143 | 0 | 0 |
| Sample Quiz Module 1 | 14 | 47 | 0 | 0 |
| Sample Quiz Module 6 | 13 | 29 | 2 | 0 |
| SL360 Jeopardy | 22 | 66 | 0 | 0 |
| Battleship | 11 | 28 | 0 | 0 |
| Call Center branched scenario | 46 | 66 | 2 | 1 |

Four Jeopardy actions reference the same absent slide GUID. Two Quiz Module 6 actions reference an absent scene GUID. All six unresolved references remain visible without invented destinations. The Call Center project has no unresolved explicit slide or scene references.

`NavigationLinks` reports stored actions, not simulated playback. Explicit `jumpToSlide/spec` targets come from `data/slide/@jumpG`. Scene targets also support `jumpToSlide/spec` with an empty slide reference and a nonempty `data/scene/@jumpG`. Dual references keep the existing explicit slide interpretation and flag unverified runtime precedence in the summary.

Nested else actions expose `IsElseBranch` and `ParentTriggerId`. `HasConditions` is true because execution depends on the parent condition. The child's raw event is preserved; the summary separately identifies the parent's event. The fixture verifies different true/else targets, inherited ownership, ordering, and missing child event preservation.

`ConditionSummary` describes an independently observed single variable equality using the stored variable name and type. Numeric values, booleans, and quoted text are covered. The Call Center condition reads `Scenario2BestChoice == 5`; its else route reads `Otherwise (parent condition: Scenario2BestChoice == 5)`. Unconditional actions have an empty condition summary. Unknown operators, state conditions, and unverified compound AND/OR grouping read `Condition present (not evaluated)`. Conditions are never executed or compared with current variable values.

`SourceObjectName` and `SourceLayerName` retain the nearest source shape and layer's literal `name` attributes, without inventing names from text, route destinations, or list order.

Relative Next actions expose only a same-scene order candidate, marked `IsTargetInferred`. Previous depends on runtime history and remains unresolved. No edge is generated solely from adjacency, and conditions are never evaluated. Scene entry targets, inherited master triggers and quiz-driven implicit routes remain unresolved by this API.

Latest results: `tests/navigation/navigation-conditions-v04-check-results.json`. The earlier pre-label verification remains in `docs/navigation-v03-check-results.json`.
