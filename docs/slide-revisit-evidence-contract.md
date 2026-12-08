# Slide revisit source-evidence contract (isolated 0.24 source, untested)

`GetSlideRevisitModeEvidence()` returns a detached record only for a current same-project slide whose exact mapped root has one direct unqualified `resetMode` attribute. The source token must be 1–32 ASCII characters, begin with a letter and contain only letters, digits, underscore or hyphen. Missing, empty, whitespace-bearing, qualified, duplicate-local, foreign, stale and ambiguously owned source returns no evidence.

The record retains slide part, slide identity/name, scene name and the exact case-sensitive token. It deliberately does not assign a user-facing semantic to any token. In particular, the observed `auto` token is not labeled Automatically Decide, Resume Saved State or Reset to Initial State without retained native source comparisons proving that mapping.

The Slide Properties panel shows the exact token through one accessible read-only text element and labels it uninterpreted. Unsupported source shows an unavailable/closed-contract message. Reading or refreshing the evidence changes no package bytes, model state, history or stored source.

This increment does not author `resetMode`, execute reset/resume/automatic-decision behavior, alter initial/object states, layers, variables, navigation history, preview visits or publication output. Guide printed 50/PDF 68 describes the separate revisit choices, but the source-token-to-choice mapping remains blocked on exact native evidence and Windows comparison.

Focused PackageHistory source covers exact ownership/token retention, missing/invalid/qualified/duplicate/foreign rejection and package/history purity. Focused NewProject WPF source covers accessible explicitly uninterpreted display. Windows compilation, corpus token inventory, actual editor inspection and disposable native choice/source comparison remain required before authoring or `[x]` promotion.
