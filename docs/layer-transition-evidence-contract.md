# Layer transition source evidence contract

Status: isolated source only; Windows compilation, Layer Properties inspection, corpus inventory and native Storyline comparison are pending.

The layer workflow on printed pages 119–124 (PDF 137–142) and transition workflow on printed pages 47–48 (PDF 65–66) of *E-Learning Uncovered: Articulate Storyline 360, 2025 Edition* were reviewed alongside the retained native layer observation containing a direct empty `trans` element. Neither source establishes private token semantics, so this increment remains read-only evidence.

`GetLayerTransitionEvidence()` resolves one current mapped layer by exact slide/layer ownership and accepts exactly one direct `trans` element in that layer's namespace. It retains exact lexical XML plus direct attribute/child counts under the same 1,024-element, 256-attributes-per-element and 65,536-character bounds as slide evidence. Missing, duplicate, foreign-namespace, excessive, foreign or stale source returns no evidence without mutation.

Layer Properties displays a separate accessible explicitly uninterpreted summary alongside the existing revisit/seeking tokens and duration field. It does not assign a transition type, duration, direction, sound, entrance/exit behavior or player effect. Reading and displaying evidence change no layer properties, package bytes or history.

Focused PackageHistory source covers exact owner/XML/counts, missing/duplicate/foreign-namespace/oversized rejection and package/history purity. Focused WPF source covers the existing new-layer empty transition evidence, accessible name/help and the uninterpreted boundary. All remain uncompiled pending Windows.
