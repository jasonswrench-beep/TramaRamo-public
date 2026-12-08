# Initial .story compatibility corpus

Source folder explicitly supplied by Jason Wrench:

`{cmm125-2017}`

Inspected November 21, 2026. Inputs were read-only; before/after SHA-256 checks matched for every file.

This is stored-format evidence. Native reopening, playback, and publishing in Storyline remain unverified.

| Project | Container | Declared version | Slides | Scenes | Layer nodes | Triggers |
| --- | --- | --- | ---: | ---: | ---: | ---: |
| Graphics\Games\e-learning-battleship-game.story | ZIP | 2.7.1509.1408 | 11 | 1 | 3 | 164 |
| Graphics\Games\GetBananas-JeanetteBrooks\GetTheBananas-JeanetteBrooks - SL1 Backup.story | OLE compound | Not decoded | — | — | — | — |
| Graphics\Games\GetBananas-JeanetteBrooks\GetTheBananas-JeanetteBrooks.story | ZIP | 3.9.13567.0 | 38 | 4 | 218 | 482 |
| Graphics\Games\multiple_dots.story | ZIP | 2.10.1607.1221 | 6 | 1 | 12 | 104 |
| Graphics\Games\multiplechoice - SL2 Backup.story | ZIP | 2.9.1605.1919 | 8 | 1 | 2 | 24 |
| Graphics\Games\multiplechoice.story | ZIP | 3.9.13567.0 | 8 | 1 | 2 | 24 |
| Graphics\Games\PirateWars-Saglam - SL1 Backup.story | OLE compound | Not decoded | — | — | — | — |
| Graphics\Games\PirateWars-Saglam.story | ZIP | 3.9.13567.0 | 4 | 1 | 6 | 22 |
| Graphics\Games\RandomDiceGameDownload-DianaMyers.story | ZIP | 2.11.1609.3020 | 65 | 2 | 8 | 566 |
| Graphics\Games\scoreboard-results-template.story | ZIP | 2.4.1501.717 | 7 | 1 | 2 | 47 |
| Graphics\Games\shootout - SL2 Backup.story | ZIP | 2.10.1607.1221 | 12 | 1 | 3 | 154 |
| Graphics\Games\shootout.story | ZIP | 3.9.13567.0 | 12 | 1 | 3 | 154 |
| Graphics\Games\SL360-JEOPARDY.story | ZIP | 3.3.9986.0 | 22 | 5 | 2 | 254 |
| Graphics\Games\TriviaTemplate-TimSlade.story | OLE compound | Not decoded | — | — | — | — |
| M1\Module 1 - CA.story | ZIP | 3.8.13281.0 | 37 | 1 | 0 | 112 |
| M1\Sample Quiz Module 1.story | ZIP | 3.8.13281.0 | 14 | 1 | 3 | 124 |
| M2\Module 2 Storyline.story | ZIP | 3.9.13567.0 | 48 | 1 | 0 | 143 |
| M2\Sample Quiz Module 2.story | ZIP | 3.9.13567.0 | 22 | 5 | 2 | 254 |
| M3\Module 3 Storyline.story | ZIP | 3.9.13510.0 | 56 | 1 | 0 | 168 |
| M3\Sample Quiz Module 3.story | ZIP | 3.9.13567.0 | 12 | 1 | 3 | 154 |
| M4\Module 4 Storyline.story | ZIP | 3.9.13567.0 | 43 | 1 | 0 | 128 |
| M4\Sample Quiz Module 4.story | ZIP | 3.9.13567.0 | 8 | 1 | 2 | 38 |
| M5\Module 5 Storyline.story | ZIP | 3.9.13510.0 | 42 | 1 | 0 | 126 |
| M5\Sample Quiz Module 5.story | ZIP | 3.10.13923.0 | 13 | 1 | 2 | 61 |
| M6\Module 6 Storyline.story | ZIP | 3.9.13510.0 | 48 | 1 | 0 | 144 |
| M6\Sample Quiz Module 6.story | ZIP | 3.10.13923.0 | 13 | 1 | 0 | 65 |
| M7\Module 7 Storyline.story | ZIP | 3.9.13567.0 | 56 | 1 | 0 | 168 |
| M7\Sample Quiz Module 7.story | ZIP | 3.10.13923.0 | 8 | 1 | 2 | 24 |
| M8\Module 8 Storyline.story | ZIP | 3.9.13510.0 | 24 | 1 | 0 | 72 |
| M8\Sample Quiz Module 8.story | ZIP | 3.10.13923.0 | 7 | 1 | 3 | 31 |

## Text and legacy coverage

Across slide parts, the corpus contains 3,804 escaped inner XML `Document` values and 362 direct plain-string text values. A direct string such as a feedback button's label is not a malformed XML document. The reader should preserve or explicitly handle both forms.

Text occurs in text boxes, rectangles, feedback text boxes, radio buttons, ordinary buttons, feedback buttons, rounded rectangles/callouts, text-entry controls, and result buttons. Limiting discovery to `textBox` misses substantial course content.

## Supported starting scope

ZIP-based Storyline projects are the 0.1 reader/writer target. OLE compound legacy projects, including Storyline 1 backups, must produce an explicit unsupported-format message. They must not be treated as corrupt ZIP files or silently converted.

All listed counts describe stored XML, including repeated state and layer variants. They are not a rendered object inventory or proof of behavioral support.

The JSON inventory records original hashes, feature declarations, object/text representations, parse issues, relationship checks, and versions. A readable package is not yet a demonstrated lossless authoring round trip.
