# Slide transition source evidence contract

Status: isolated source only; Windows compilation, editor inspection, corpus inventory and native Storyline comparison are pending.

The transition workflow on printed pages 47–48 (PDF 65–66) of *E-Learning Uncovered: Articulate Storyline 360, 2025 Edition* was reread for this increment. The guide establishes the user workflow but does not define private package tokens, so StoryCanvas deliberately exposes evidence without assigning a transition choice or runtime behavior.

`GetSlideTransitionEvidence()` accepts one current same-project slide with exactly one direct `trans` element in the slide root namespace. The element is bounded to 1,024 XML elements, 256 attributes per element and 65,536 lexical characters. The detached record retains the exact lexical element XML plus direct attribute/child counts.

If the slide root has a `zoomTransDur` attribute, it must be one direct unqualified bounded numeric-looking source token; a missing token is retained as missing. The token is not parsed as milliseconds or assigned to the `trans` element. Qualified/duplicate attributes, duplicate or foreign-namespace transition elements, excessive evidence, foreign/stale slides and malformed source return no evidence.

The Properties panel displays only a compact accessible read-only summary and labels both the element and duration token uninterpreted. Reading does not edit package bytes, history, current selection or preview state.

This contract does not map transition type, direction, subtype, speed, sound, advance timing, next-slide inheritance, player execution or native choice labels. It does not author or execute a transition. Focused source cases cover exact lexical evidence, owner/count/token retention, missing duration, ambiguity rejection, foreign ownership and package/history purity; a routed WPF source case covers the generated blank slide's empty `trans` and `1000` token summary. All remain uncompiled pending Windows.
