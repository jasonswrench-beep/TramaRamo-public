# StoryCanvas 0.1 integration contract

Working title only. Independent Windows desktop application; keep separate from OpenStage. No Articulate runtime DLLs or copied application code. Existing .story ZIP/XML projects are the core format.

Core namespace `StoryCanvas.Core`:

- `StoryProject.Open(string path)`, properties `FilePath`, `Title`, `AppVersion`, `CanvasWidth`, `CanvasHeight`, `IsDirty`, `PendingChanges`, `EntryCount`, `Scenes`, `Slides`, `Variables`, `Media`, `Warnings`.
- `StoryProject.SaveCopy(string destination, bool overwrite = false)`; refuses the original path. A no-change save is byte identical. `UpdateTextRun(StoryObject item, int runIndex, string text)`, `RenameSlide(StorySlide slide, string name)`, `UpdateBounds(StoryObject item, double x, double y, double width, double height)`, `Undo()`, `Redo()`, `CanUndo`, `CanRedo`. Rebuild `Slides` or re-select by `Id` after changes if needed. `GetMediaBytes(string partName)` and `GetSlideThumbnail(StorySlide slide)` return `byte[]?`.
- `StoryScene`: `Id`, `Name`, `Slides`.
- `StorySlide`: `Id`, `PartName`, `Name`, `SceneName`, `Index` (1-based), `Notes`, `Objects`, `Layers`, `Triggers`, `IsChanged`.
- `StoryLayer`: `Id`, `Name`, `Objects`, `Triggers`; Layers excludes the base slide.
- `StoryObject`: `Id`, `Name`, `Kind`, `PartName`, `LayerId`, `X`, `Y`, `Width`, `Height`, `Text`, `TextRuns`, `ImagePartName`, `StartMs`, `DurationMs`, `StateNames`, `IsEditableText`.
- `StoryTextRun`: `Index`, `Text`, `FontFamily`, `FontSize`, `Bold`, `Italic`.
- `StoryTrigger`: `Name`, `Event`, `Action`, `Summary`.
- `StoryVariable`: `Name`, `DataType`, `Value`, `Kind`.
- `StoryMedia`: `PartName`, `Name`, `Size`.

Collections are `IReadOnlyList<T>`; string properties are non-null except ImagePartName. Edit methods take object/slide instances from this project. Inputs are validated; exceptions explain unsupported content. Rendering in 0.1 is approximate and must say so. Stored thumbnails can be viewed as original references; they are stale after edits. Native .story reopen verification remains a separate gate.

Package writer contract: static `PreservingZip.WriteCopy(string source, string destination, IReadOnlyDictionary<string, byte[]> replacements, bool overwrite = false)` under `StoryCanvas.Core`. Preserve raw compressed records and central metadata for untouched parts; adjust offsets only. Atomic output; never overwrite input. ZIP64 edits can fail explicitly. No-change copy preserves every byte.

Ownership: parent owns project/parser/mutation engine and solution integration; package agent owns PreservingZip.cs and its low-level checks; desktop agent owns StoryCanvas.App (including csproj and App.xaml); corpus agent owns corpus inventory/docs and independent checker scaffolding in tests. Do not modify other owners' files.

## 0.5 additions

The current build owns all source areas; the early multi-agent ownership split above is historical. Text mutation resolves an explicit owning source element and rejects foreign/inherited models. `UpdateText` edits supported whole objects; `UpdateTextStyle` applies a `StoryTextStyle` to one run or all runs (-1). `FindText` and `ReplaceText` use slide/layer/object identities and report read-only matches. `RunTransaction` combines authoring actions into one undo step and restores edits/history on failure. `CanResizeBounds` separates supported simple resizing from state-artwork movement. Unknown package members and untouched containing XML remain preserved; changed embedded rich-text documents may gain a new paragraph/span topology.

## 0.6 arrangement additions

`MoveObjects`, `AlignObjects`, `DistributeObjects`, `MatchObjectSize` and `ReorderObjects` accept explicit same-project, same-slide/layer selections. Models are reacquired by owned identity before planning changes. Geometry is validated for the entire selection before a single lexical transaction commits. Stacking edits only supported top-level `zOrder` attributes, preserving selected/unselected relative order and nested child metadata. `CanReorder` reflects both object and container support. Group/state geometry and structural creation remain out of scope of these APIs. Source z-order results are verified independently; native acceptance is not certified.

## 0.6.1 save reliability

`PreservingZip.WriteCopy` preserves its primary write/promotion exception when deleting its owned temporary file fails with an I/O or access error. Missing temporary files are harmless; unexpected programming errors still propagate. A locked temporary may remain for later cleanup. The editor's asynchronous save boundary retains applied edits and Undo on failure and commits its saved-copy state only after success. Real Windows destination/temporary locks and the editor retry path are covered by focused checks. Provider-specific cloud-sync behavior and native package acceptance remain separate gates.


## 0.7 source groups and geometry ownership

StorySlide.Groups and StoryLayer.Groups describe existing top-level source groups. StoryGroup carries owned identity, bounds, complete leaf MemberIds, CanMove and UnsupportedReason. FindContainingGroup resolves supported root ownership for a current object. CanMoveObjects preflights a complete selection; MoveObjects translates supported complete groups and independent objects atomically. UpdateGroupPosition resolves stale group models before translating every owned loc rectangle. Local state artwork remains unchanged. Existing numeric geometry flags gain only the applicable UserDefinedLocation/UserDefinedSize bit. Group creation, scaling and ungrouping remain outside this contract.


## 0.7.1 package-part writer

PreservingZip.WriteCopy retains the replacement-only overload and adds a replacements/additions/removals overload. It validates all changes before committing an atomic destination copy. Added names are safe relative forward-slash UTF-8 paths with deterministic Deflate records. Removal is exact/nonrecursive. Unchanged compressed records and unknown archive bytes remain preserved; ZIP32 count/offset/size and per-part limits apply. The writer does not repair relationship/content-type graphs. Cleanup only deletes a temporary file successfully created by this save. In-memory structural XML history is not yet implemented.


## 0.8 in-memory structural package history

StoryProject.GetPackagePartBytes returns detached current bytes. ApplyPackageChanges accepts explicit replacements/additions/removals, validates and refreshes models before committing one snapshot. Full-part versions are private immutable byte arrays shared by history; lexical edits rebase on the effective version. Undo/Redo, RunTransaction and SaveCopy include both forms. The original source catalog remains immutable, and all-Undo saves preserve original archive bytes. Known package/scene references and content types are checked, but native schema, triggers and unknown embedded reference semantics remain caller-owned. See docs/package-editing-contract.md. Never expose generic package edits as a dummy creation command.


## 0.9 source-backed object duplication/deletion

CanDuplicateObjects/CanDeleteObjects preflight structural eligibility. Delete performs a final whole-XML reference check before committing. DuplicateObjects regenerates owned nonzero object/version/timeline GUIDs, remaps exact selected owned attribute references, preserves shared assets and unknown XML, offsets source geometry and assigns stable new stacking values. DeleteObjects removes exact independent declarations and retains resources. Both use one structural snapshot and preserve source encoding/BOM. LexicalXml has span-based fragment append/removal and namespace-aware attribute patches. Read docs/object-structure-contract.md before extending ownership/types; native acceptance and opaque non-XML references remain separate gates.


## 0.10 object clipboard

StoryObjectClipboard is an immutable selected-object snapshot. CopyObjects captures bounded namespace-sealed fragments without editing history; ToJson/ReadObjectClipboard use a versioned bounded private format. CanPasteObjects/PasteObjects resolve an owned target slide/layer and use the same source clone planner as Duplicate. Text/shape cross-slide/layer transfer works within one project session; resources remain source-part-bound. Cut writes the transport inside RunTransaction so source/history recover on a write failure. Default transport is WPF Clipboard/DataObject; component tests use an isolated transport and fault injection. See docs/object-clipboard-contract.md before expanding resources, sessions or native interoperability.


## 0.11 independent factories

`CanCreateObject(slide, layerId)` reports mapped insertion eligibility without requiring selection. `CreateObject(slide, StoryObjectCreationOptions, layerId)` supports TextBox, Rectangle, RoundedRectangle and Oval. It creates new GUID-owned object/timeline declarations and explicit rich/formatted/plain text, geometry, appearance and acc metadata; it does not duplicate existing artwork. The common insertion-target resolver remains shared with clipboard paste. Each creation is one structural/history transaction; invalid input and failed outer transactions preserve source, saved state and Redo. See docs/object-creation-contract.md.

When Windows is unavailable, the user authorizes continuing isolated source implementation with Windows tests deferred. Untested source must be marked honestly and kept distinct from the last tested app/report checkpoint. This is not a reason to rerun or repeat already-completed milestones.


## 0.12 image relationships

Copy captures optional image resource bindings in the existing versioned selected-object envelope. Mapped image assets can paste onto other slides/layers in the same open project; source/global media are reused, target relationships are explicitly added/reused, and objects plus links share atomic history. Current resource bytes/declarations are checked against the snapshot, and unknown literal/embedded resource references remain source-part-bound. Fresh target URIs encode reserved characters; existing relationship source bytes and encoding remain lexical-preserved. Cross-project import is separate work. See docs/clipboard-image-transfer-contract.md.
