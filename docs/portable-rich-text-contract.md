# Explicit rich-text portability — UNTESTED SOURCE

This increment extends the isolated cross-project source saved in revision 18. It does not modify or promote tested StoryCanvas 0.12. Windows/.NET are unavailable, so all compilation, Core, editor, native acceptance and OS clipboard checks remain deferred. No recorded passing counts were increased.

## Closed supported text graph

The existing independent outer text-box/basic-shape declaration contract remains checked against the shared factory writer, including geometry, timeline GUIDs, source flags, explicit colors, accessibility, empty state/interaction records and absence of project references. The only expanded source fields are the proven text/fmtText/plain mirrors and their explicit resize font fallback.

An embedded text document must be unqualified Document > Content > Block, with exactly one leading paragraph Style and one or more Span children. Paragraph Style has only a literal Justification of Left/Center/Right/Justify. Each Span has only its Text attribute and one Style. Run styles require FontFamily, FontSize, FontIsBold, FontIsItalic and ForegroundColor. Optional FontIsUnderline, FontIsStrikeout and Elevation=Normal are mapped. All flags must be True/False. Fonts use the existing fixed named-system-font list, sizes are finite 1–500 (the renderer's mapped range), and colors are literal #RRGGBB or #AARRGGBB. Every run is checked, including later spans and blank paragraphs.

Unknown attributes/elements, namespaces, comments, processing instructions, lists, hyperlinks, embedded media, theme tokens, arbitrary/custom font ownership, inherited style expressions, unmapped elevation and DTDs reject the entire batch. Both rich mirrors must independently satisfy the schema and match semantically after ignoring formatting-only XML whitespace. The plain mirror must match rich text under the existing newline normalization. Whitespace inside Span.Text remains content. Original source/payload strings are retained for outer-declaration proof; unknown data is never removed to make a source eligible.

Both embedded documents count toward one 100,000-record budget across the selected payload, counting elements and attributes. This supplements the existing 8 MiB serialized UTF-8 envelope, 1,000-object and source XML record limits. Successful immutable snapshot proofs use weak-key caching, so editor eligibility and Paste do not repeatedly parse the same large graph or retain old clipboard payloads indefinitely. Target ownership, IDs/names/order/geometry remain freshly planned for each paste.

## Resulting behavior

Foreign paste can retain supported mixed fonts/sizes/colors, bold, italic, underline and strikeout, run boundaries, Unicode, empty paragraphs and explicit alignment after actual supported text edits. Known omitted optional flags from the independent factory schema become explicit False/False/Normal in the destination, preventing destination defaults from supplying them. Materializing those known fields can serialize the destination rich XML differently; the source bytes and snapshot remain unchanged. The matching plain mirror and resize font fallback are retained. Native font availability, glyph fidelity and semantics outside this closed contract remain unverified.

The destination still owns new object/version/timing GUIDs, numeric IDs, unique names, namespace/canvas context and atomic history. No new media/font/theme registry parts or content types are needed by this dependency-free contract. Image/resource transfer between projects is still guarded.

## Deferred checks and continuation

Eight additional Core scenarios were written, bringing the pending portable suite to 18 unrun scenarios. They cover actual API style edits, mixed runs after whole-text editing, save/reopen and exact Undo/Redo, source independence, Unicode/empty paragraphs/CRLF/alignment, explicit defaults and re-transfer, rejection in later spans, mismatched mirrors with Redo preservation the aggregate embedded record budget below the envelope byte cap and immutable formatting after later donor/recipient edits. The existing pending WPF cross-project case now uses edited styled text and checks the resulting run styles before capturing the editor.

Run Validate-Pending.ps1 under a bounded lease when Windows returns, then all original creation, text, clipboard/image, package, writer, Windows save and WPF suites. Review actual editor text/glyphs and compare final binary hashes with new reports before promotion. Do not claim a tested checkpoint from static source comparisons. If Windows stays absent, continue the next genuine dependency: bounded self-contained image/media registry snapshots, collision-safe asset/part names, relationship URI remapping and target content types, then scene/slide/project authoring. Preserve unknown/native/group/state/OS clipboard limits separately.

Guide read this increment: printed 53–59 (PDF 71–77), source-versus-destination formatting, text editing, named fonts, text color and character formatting, paragraphs and text-box behavior. Paragraph/bullet authoring, a full Paste Special UI and modern-text upgrades remain separate work. The guide supplies the workflow; the closed XML contract is based on the program's existing source writer/parser and text-style editing code.
