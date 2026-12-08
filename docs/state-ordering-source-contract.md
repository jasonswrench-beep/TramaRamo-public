# Existing state ordering contract — isolated0.24

The guide's printed page 151/PDF page 169 describes dragging an existing state to a new position in the States panel. This increment implements that exact list-management action for one mapped button, radio control or checkbox without creating or reserializing state content.

The source contract first applies the closed existing-state validation in `initial-state-source-contract.md`: current project and slide/layer ownership, one independent top-level control, unique GUID state identities and names, one uniquely resolved GUID `defG` root per state, a first Normal state, no parent group, no source lock and no qualified shadow metadata. A state list with explicit `zOrder`, `index` or `order` attributes is rejected because moving its XML blocks alone could leave a second ordering mechanism stale.

Earlier/Later swaps exact lexical state-element fragments into existing source slots. The operation does not serialize a state, allocate an identity, rewrite artwork, alter `initState`, touch triggers/resources or move inter-element whitespace/comments. Normal stays in the first slot; Hidden is automatic and is never represented as a reorderable block. One move is one package-history action, and Undo restores the exact original part bytes.

This is not state creation, duplication, rename, delete, reset, state-artwork editing or trigger execution. Those actions require separately mapped identity/reference/inheritance rules. The corrected source, routed controls, save/reopen checks and native block inventory remain **UNTESTED** until Windows/.NET/WPF and Storyline 360 access return.
