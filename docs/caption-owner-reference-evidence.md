# Native caption-to-media reference: retained evidence (read-only inspection, 2026-11-25)

Copied from the Windows validation folder (`C:\Dev\StoryCanvas-validation\2026-11-25-checkpoint-295\native-caption-evidence\`), which also holds `caption-references.json` and `caption-owner-chain.json`.

The checklist asks for this before any caption binding or playback work: "locate the exact native object-to-caption reference". I inspected the courses that `docs/corpus-v05-check-results.json` lists. Every archive was opened read-only, nothing was extracted to disk, and each course's SHA-256 and modification time were identical before and after.

## Scope

- 35 course paths are listed, and all 35 were inspected. Two of them are stored JSON-escaped (`T&D Skill Assessment*.story`), so they were inspected after unescaping; they contain no caption members (`caption-references-ampersand-paths.json`).
- 3 of the 35 are not readable ZIP archives (`End of Central Directory record could not be found`): two `SL1 Backup` files and `TriviaTemplate-TimSlade.story`.
- Only **one** course contains caption members: `call-center-source.story`, under `{chatgpt-workspace}\{project}\work\storycanvas-v03` folder. It holds 11 `.vtt` members under `story/media/` and no `.srt`, `.sbv` or `.sub` members. All of the evidence below comes from that one course.

## The reference chain (verified for 11 of 11 tracks)

```
story/slides/<slide>.xml
  <sound g="…" assetG="…">              the captioned object (all 11 are audio objects)
    <sndProps … ccG="G" />              closed-caption reference: a GUID, not a relationship id or file name
story/story.xml   (mediaLst)
  <media g="G" type="Vtt" displayName="Slide 3.vtt" bytes="1657" …>
    <md5Checksum><stream>m</stream><source>m</source></md5Checksum>
story/media/<random>.vtt                the only .vtt member whose MD5 equals m; its length equals @bytes
story/slides/_rels/<slide>.xml.rels
  <Relationship Id="R…" Type="media" Target="/story/media/<random>.vtt" />   from the same slide
```

Cross-checks (all true for every track; details in `caption-owner-chain.json`):

- Each `ccG` value resolves to exactly one `story.xml` `<media type="Vtt">` entry.
- That entry's `md5Checksum/stream` matches exactly one `.vtt` member, and the 11 tracks match 11 distinct members.
- The entry's `@bytes` equals the member's length.
- The slide that holds the `ccG` also has a `media`-type relationship whose target is that same member.
- The same `<media g="G" type="Vtt">` entry also appears in `story/theme/theme.xml`, a duplicated mediaLst.

## What is not established

- **No direct name link.** No XML element anywhere references the `.vtt` relationship Id, and no element or text node names the member file (`caption-references.json`: `elements_referencing_relationship_id` and `elements_referencing_file_name` are empty for all 11). The path from `ccG` to the member is the MD5 content hash plus `@bytes`, plus the slide relationship that only proves the slide uses the file. Any writer that edits caption bytes must keep `md5Checksum/stream`, `md5Checksum/source`, `@bytes` and both mediaLst copies consistent. Native Storyline behavior on a mismatch is untested.
- **Video.** Every captioned object here is a `<sound>` with `<sndProps ccG>`. No video carries a caption in the retained evidence, so the video element and attribute (for example a `vidProps`-style `ccG`) are unverified.
- **Audio source of the `<sound>` objects.** The `assetG` values did not resolve against `media/@g` in `story.xml` with this query. How the audio asset is keyed is a separate question; it does not affect the caption chain.
- **Other fields.** `displayName` is an authoring file name, not a language tag. Language, default-track and player-visibility semantics are not present on these elements. `useCnt="0"` appears on caption media even though the track is in use, so do not treat it as reference evidence. `origFile` and `source` hold absolute paths from the original author's machine; they are redacted here and must be preserved unchanged.
- **Size of the sample.** It is one course with 11 tracks, all in one format.

## Implication for the next source step

A read-only owner projection is justified for `<sound>/<sndProps @ccG>` → `story.xml` `<media type="Vtt" g=ccG>` → the unique `.vtt` member by MD5 and `@bytes`, cross-checked by the same-slide `media` relationship. It should report "unresolved" (and never guess) when:

- the GUID is missing;
- MD5 or bytes disagree, or several members match;
- the slide relationship is absent;
- the two mediaLst copies disagree.

Video ownership, language, binding edits and playback stay out of scope until native evidence with a captioned video exists.

## Projection (added 2026-11-26)

`StoryProject.GetCaptionOwnerProjection()` (`src/StoryCanvas.Core/StoryCaptionOwnerProjection.cs`) implements the chain above read-only. Each `<sound>` with a `<sndProps ccG>` yields one record: resolved (member part, declared bytes and MD5, same-slide relationship Id) or unresolved with one reason (`MissingCaptionId`, `NoMediaEntry`, `AmbiguousMediaEntry`, `NotCaptionMedia`, `InvalidChecksumOrSize`, `NoContentMatch`, `AmbiguousContentMatch`, `SizeMismatch`, `MissingSlideRelationship`, `MediaListMismatch`). An absent theme copy is not treated as a disagreement; a present copy must be a single, XML-identical entry. The PackageHistory case covers the resolved chain and every reason. On a disposable copy of `call-center-source.story` all 11 tracks resolve to the same members and relationship Ids as the manual evidence (`round2-native-owner-probe/probe.log` in the validation folder); the original was unchanged.

## Limits

- My earlier sessions' modification-time checks read paths with the same regex, which does not unescape `&`, so they skipped these two files. The hash checks against `docs/corpus-inventory.json` were not affected. Unescape the paths before reusing this list.
- `scripts/inspect-caption-references.ps1` produced `caption-references.json`. `caption-owner-chain.json` came from the inline cross-check recorded in the session log.
