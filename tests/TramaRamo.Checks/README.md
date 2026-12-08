# Independent compatibility checks

Run from the `StoryCanvas` source directory:

```powershell
$env:DOTNET_CLI_HOME = Join-Path (Get-Location) '.dotnet-cli'
dotnet run --project tests/TramaRamo.Checks -- --corpus "{cmm125-2017}" --output work/check-results
```

The checker uses only the .NET standard library and the Core project. It opens original projects read-only, writes separate generated test files, checks every input hash again, and removes only the exact output files it created unless `--keep` is supplied. JSON reports remain in the chosen output directory. No source project is overwritten.

Checks include a byte-identical no-change save, refusing to save over the source, an editable text run containing Unicode and XML-sensitive characters, reopening that result through the independent reader, preserving every untouched compressed ZIP record and central record except its offset, preserving internal relationships, undo/redo, slide rename and object bounds, and clear rejection of legacy/malformed inputs. Dirty-state checks use the last saved state; returning to the opened source after saving an edited copy still must produce the exact original bytes. `--limit N` and `--max-edits N` bound the run. Individual `.story` paths can also be passed directly.

These checks do **not** establish native Articulate Storyline reopening, visual fidelity, playback, publishing, scoring, or LMS behavior. Those are separate verification gates. Old OLE compound `.story` files are expected to be explicitly rejected in version 0.1.

One generated regression additionally checks non-UTF8 CP437 slide/media filenames through opening, deferred media reads, text editing, and saved reopening. The same small fixture verifies direct plain-string labels as single editable runs, including a multiline save/reopen, and clear rejection of incomplete object geometry. It contains synthetic content only.

For the 0.2 expanded corpus, discover only the two authorized directories and skip content hashes already covered by the initial corpus:

```powershell
python docs/expanded-project-discover.py
dotnet run --project tests/TramaRamo.Checks -- --expanded --discovery docs/expanded-project-discovery.json --output check-results/expanded-v02-final --report docs/expanded-project-check-results.json
```

The deeper run independently reads ZIP/XML scene and question-bank ownership/order, slides, base/layer objects, text forms and package relationships; verifies media access against independently decoded hashes; samples multiple multiline text runs across available object kinds/layers/spans; and verifies unrelated raw package preservation plus multi-edit undo/redo. It also checks selected layout typography, theme font resolution, mirrored image bounds, groups and question banks from concrete source examples. `--limit N` bounds a diagnostic run; omit it for the complete set of new projects. Reports store text hashes and object/run identities rather than full course text.

The regular 0.2 regression covers all projects, including previous content hashes:

```powershell
dotnet run --project tests/TramaRamo.Checks -- --corpus "{articulate-projects}" --corpus "{cmm125}" --output check-results/corpus-v02-all
```

For a narrow asset follow-up without repeating a suite, `--probe-asset SOURCE ASSET_ID EXPECTED_MD5 REPORT_JSON` verifies that the Core reader resolves the bytes, matches the independently inspected source checksum and leaves the source file unchanged. It does not validate the native preview codec.
