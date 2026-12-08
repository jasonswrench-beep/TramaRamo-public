# StoryCanvas 0.3 package regression checks

The November 21, 2026 pass checked 33 readable original projects in the two previously bounded source folders. Thirty ZIP/XML projects passed; three older OLE containers were explicitly rejected as unsupported. There were zero failures or suite errors.

Each supported project was opened, copied without changes byte for byte, edited, saved, reopened, and checked for preserved untouched package records and relationships. Undo and redo passed. Geometry and slide renaming were also checked. The original source hashes remained unchanged. The fixture suite covered CP437 archive names, multiline plain labels, and six malformed inputs.

The thirty-fourth original, Module 1 - CA.story, was held open and locked by native Storyline during this pass. It was excluded rather than treated as an importer-format failure. It passed the earlier 0.2 suite. The newly supplied Call Center branching example was not part of these two bounded source folders and was also locked during the native interface inspection; no importer result is claimed for that file here.

Independent navigation tests compare actual stored trigger references and preserve unresolved destinations. Computed text mirror tests cover exact style preservation through save/reopen and Undo/Redo. Desktop and rendering checks are documented separately. Package-level success does not certify native rendering, interaction playback, or native Storyline acceptance.

Machine-readable results are in `corpus-v03-check-results.json`.

After the final layer/state rendering and navigation fixes, the exact published Core assembly received another bounded pass across the 33 readable originals plus the owned Call Center copy. All 31 ZIP projects opened and saved byte-identical no-change copies; the three OLE files were rejected as expected. This final pass sampled a text/geometry/name round trip on Call Center, and all 34 tested source hashes remained unchanged. There were zero failures. See `final-open-v03-check-results.json`. The earlier pass above supplies the broader text-edit sampling across the original thirty ZIP projects.
