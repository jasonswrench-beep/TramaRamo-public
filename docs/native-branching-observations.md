# Native branching scenario observations

Observed November 21, 2026, in the user's already open Storyline 3 application: `Call_Center_Branched_Scenario_-_No_Music.story`. This is a second native reference, in addition to the linear Module 1 project inspected in Storyline 360.

## Observed workspace and behavior

- The scene selector lists 19 regular scenes, including Slide Templates, plus Question Bank 1. The status bar's slide count is scoped to the current scene; it is not a reliable total-project slide count.
- Story View lays out scenes in two dimensions with cross-scene routes and return connections. At the observed overview scale, Menu appears above Intro, followed by Greeting, then Customer Story. This differs from the scene selector's serialized numbering, which lists Customer Story before Greeting.
- A Slide Templates scene contains several thumbnail columns. A vertical list for every scene therefore does not reproduce every native within-scene arrangement.
- Opening Main Menu from its map card displays the left scene selector and thumbnail strip, central stage, bottom Timeline/States/Notes, and right Triggers above Slide Layers.
- Main Menu has Scenario 1, Scenario 2, and Scenario 3 layers. Its three base-layer buttons show those layers, rather than immediately jumping to separate slides.
- Scenario 1 displays The Serial Returner and a Coming Soon button. Its other scenario buttons show the alternate layers.
- Scenario 2 displays The Frustrated Store Referral. Its Play Button has a native trigger displayed as Jump to the Intro scene, when the user clicks.
- Intro's first slide resets Scenario2BestChoice to 0 at timeline start, has a timed motion-path action, and advances to its second slide through a Next button.
- The Greeting slide presents three response options. All three jump to the same destination, 3.1 Audio 3. Option 3 also adds 1 to Scenario2BestChoice before its jump. Different choices therefore need not correspond to different graph destinations; ordered variable actions matter.
- The scene list includes seven named ending scenes. This inspection did not run the complete scenario or validate its scoring and ending conditions.

The native dialog was used to set Slide View to 50% and Story View to 33% for inspection. These are view changes. No text, geometry, trigger, variable, layer property, or project content was edited, and no Save command was used. The observed native undo state remained Can't Undo before the final overview changes. Storyline 3 was left in Story View.

## File and layout limits

The local example is `{downloads}\Call_Center_Branched_Scenario_-_No_Music.story` (13,126,494 bytes). An ordinary read while Storyline 3 had it open returned a sharing/access error. The visual review is complete; importer testing requires the native application to release its file lock. No lock bypass was attempted.

A separate bounded metadata inspection of 30 readable ZIP projects, covering 61 regular scenes, found no saved scene coordinates in the selected scene metadata, summary, or view-properties parts. Native arrangement may be computed from links. This evidence does not establish that native positions are author-saved, nor does it prove that no other project versions store positions elsewhere.

StoryCanvas 0.3 keeps scene columns as its current map layout. Its explicit cross-scene navigation must connect to the known destination scene header, without guessing that the scene enters its first slide. Reproducing native two-dimensional branch arrangement and within-scene branching remains further work. Layer actions, variable actions, conditions, and ordered execution also require a separate interaction engine; a navigation map alone does not provide native playback equivalence.

## Importer checks after the native project was closed

The user closed the project and released the lock. The now-readable file was 13,126,506 bytes, twelve bytes larger than its earlier filesystem listing while open. This later saved file defines the test baseline: SHA-256 `a6e32aa862a3da1522c8963be2c8ad408623be62b63b677bfe746264bd908909`. An owned byte-identical copy was used for the package and desktop checks. Its source hash stayed unchanged during those checks.

| Stored content | Parsed count |
| --- | ---: |
| Regular scenes | 19 |
| Empty question banks | 1 |
| Slides | 46 |
| Authored layers | 6 |
| Variables | 38 |
| Embedded media | 146 |
| Object states | 346 |
| Navigation actions, including Else | 66 |

The source identifies version 3.83.31444.0 and a 960 × 540 canvas. Fifty-eight explicit slide targets and two scene references resolve. Six Next actions retain their inferred relative targets. One conditional action includes an Else action; both alternatives are now represented, with their parent relationship retained. A navigation route is not an evaluated playback result.

The package checker passed byte-identical no-change copying, text edit/save/reopen, untouched-member preservation, Undo/Redo, slide renaming, and geometry edits. These results are in `call-center-v03-check-results.json`. Independent navigation results and exact source references are in `navigation-v03-check-results.json` and `call-center-structure.json`.

The visual comparison also identified two concrete rendering defects: Scenario 2 explicitly hides base objects, and its Play button stores its visible text/fill in the selected Normal state. Rendering now respects the hide-base flag and uses read-only state artwork inside the authored button frame. It does not add state editing or interactive playback.
