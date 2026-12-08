# Object arrangement checks

Build this project serially and run its executable with the StoryCanvas directory argument. Add `--fixtures-only` for focused synthetic tests; without it the suite also uses the 32 supported source paths in docs/corpus-v05-check-results.json. Test outputs stay in check-results and do not replace originals.

Checks validate atomic batch movement, selection/slide alignment, even edge gaps, last-selected dimension matching, four stacking commands, relative order, grouped child preservation, mirrored bounds, rotated-object guards, foreign/mixed/duplicate/read-only rejection, no-op history, rollback/redo, independent raw XML positions/order, save/reopen and exact starting-package restoration. These do not establish native Storyline acceptance or interaction playback.

Large corpus copies use a temporary run directory and are deleted after successful checks; small focused fixtures remain under check-results for desktop component tests.
