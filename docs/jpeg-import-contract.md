# Explicit JPEG import as PNG

Status: `[~]` isolated source from verified checkpoint 267; not compiled or Windows-tested. Native JPEG clipboard/package ownership remains separate. No existing `.story`, JPEG input, tested report or app binary was modified.

## Actual action

The existing Media tab file-import command now accepts PNG and a closed baseline JFIF JPEG subset (`.jpg`, `.jpeg`, `.jpe`, `.jfif`). PNG keeps the existing reader/validation. JPEG is read under a held read-only, read-sharing file handle, captured as an immutable detached snapshot, fully preflighted, decoded on Windows, copied as opaque BGRA32 pixels, normalized to a new metadata-free 96-DPI bitmap, and encoded as PNG. That PNG passes the existing container and decompressed-scanline validation, then enters the unchanged PNG media/relationship/content-type transaction as one Undo step. Media is selected after import; this preloads media and does not invent a picture object or native JPEG declaration. The original JPEG bytes and filename remain unchanged.

## Closed input and output

Input is at most 1 MiB, dimensions at most 16,384 per side and 16 million pixels. The admitted format is JFIF 1.01/1.02, square pixel density, one 8-bit baseline frame, grayscale or ordered YCbCr 4:4:4/4:2:2/4:2:0, self-contained nonzero 8-bit quantization tables, two bounded Huffman table identities per class, and one complete scan. Core verifies table code space/symbol categories, selected table/component ownership, every MCU/block, coefficient runs, entropy byte stuffing, one-bit padding and the exact final end marker. It does not perform inverse DCT or return decoded pixels. WPF must independently decode the one frame, agree with dimensions and return every opaque pixel before encoding.

Progressive/lossless/arithmetic/CMYK, restart intervals, multiple scans/frames, non-square pixels, EXIF/orientation, ICC/Adobe/other application data and JFIF extensions are outside this first contract. Bounded opaque comments are accepted and dropped during explicit PNG normalization. Refusal preserves the file and course. This is a supported subset, not a general JPEG validity claim.

The encoded PNG is also capped at 1 MiB. A bounded seekable output stream refuses oversized writes/length/position before unbounded output accumulates; an encoder-wrapped limit failure retains a useful bound error. No package edit happens until all input, decode and output gates succeed. Existing PNG resource envelopes, media declaration type, cross-project transport, names/IDs and unknown package data stay on their proven path. Direct native JPEG resource clipboard transfer is not implemented by this conversion.

## Evidence and next checks

Three initial Core cases cover detached byte/hash/dimension ownership, rejection and PNG bypass/input limits. Three initial WPF cases cover routed pixel comparison, Save Copy/reopen, Undo/Redo/original hashes; rejection without a partial edit; and decoded output over the PNG bound. The additions have not run here; no continuation suite total is claimed.

## Immediate continuation: cancellation and late results

Image import now exposes a named **Cancel image import** command and allows closing the window through that same cancellation path. A cancelled operation releases the UI immediately; its worker may finish an active native codec call, but its result/error cannot alter media, Undo or a newer operation. Each reader/token is captured before dispatch; the operation serial and current project/slide are rechecked before mutation. Each operation disposes only its own token source. Existing PNG imports use the same commit guard while retaining their original reader.

The JPEG snapshot API retains its original one-argument/method-group signature and adds a token overload. Cancellation checks bound the header/MCU traversal; Windows conversion checks the token around native decode/copy and on encoder stream operations. A new Core case checks cancellation, source immutability and API compatibility. A deterministic WPF gate holds an old decoder until after cancellation and a subsequent successful import, then releases both a late success and a late failure; it requires exactly one current media/history action and unchanged current UI. Four additional Core/four WPF checks are authored. Execution remains deferred.

## Continued entropy and retained-byte review

DC amplitudes are now decoded into separate component predictors, bounded by this import policy to `-2048..2047`; repeated differences cannot accumulate outside that range before Windows decoding. A mismatched zero/nonzero thumbnail dimension also rejects. The constructed DC-bound positive independently decodes with Pillow but is preflight-only; preflight is distinct from Windows codec admission.

Two real retained JPEG byte assets in the unchanged embedded blank template also have dedicated Core and routed WPF cases: `docProps/thumbnail.jpg` (720×540, 6,747 bytes, SHA-256 `00BC63A225B63FDEE3D101C7D9B17E36532FA896DA1B6F8C2AC0F2463EF6C89D`) and `story/media/R5yCcQegbvAP.jpg` (300×225, 1,767 bytes, SHA-256 `6D640B681C29BF824756CA6B2D97BC4B6C5C3A9B8CCF9428168BF72EAC615310`). Both independently decode with Pillow and use baseline frame/table markers. Tests extract only small owned temporary inputs, require unchanged template/source hashes and exercise normalization/Undo. The template contains no matching direct media registry declaration for these retained bytes, so this is byte/codec evidence, not a new native JPEG object/clipboard ownership mapping. Five additional Core/five WPF checks are authored; all continuation C#/Windows execution remains queued.

Checkpoint 268 retained 37 initial vectors. The inventory has since expanded as described below. A deterministic 293,832-byte JPEG independently decodes/encodes with Pillow to a 3,542,188-byte PNG; Windows output behavior still requires the WPF case. Fixture verification is not a C# test result. Windows compilation, codec behavior, actual picker/media/error layout, accessibility and disposable native separate-save/reopen remain queued for this continuation.

Workflow roadmap: *E-Learning Uncovered: Articulate Storyline 360, 2025 Edition*, printed 71–72 (PDF 89–90), picture-from-file and media-library preloading. Binary syntax references: [ITU-T T.81](https://www.w3.org/Graphics/JPEG/itu-t81) and [JFIF 1.02](https://www.w3.org/Graphics/JPEG/jfif.pdf). Project-specific limits and admitted subset are StoryCanvas policy, not requirements imposed on every JPEG file.

## Comment and keyboard continuation

Continued after checkpoint 270: bounded opaque comments are accepted without interpreting them and omitted from the fresh raw-bitmap PNG. Exact 256-header and over-bound fixtures exercise the now-reachable header budget. The current inventory has 43 vectors: nine positive preflight fixtures (eight routed Windows import expectations and one preflight-only), plus 34 negative fixtures. Every positive independently decoded with Pillow. Cancel also supports Escape, takes focus when visible, and returns focus to media or the import control after completion; actual keyboard/focus/AT review remains pending.

The incoming Windows baseline now has a measured PortableImageResource result of 58/0 and ImageResource UI result of 15/0. This source adds five checks to each suite, but no new runtime suite total or combined aggregate is inferred. Earlier literal call-site counts were corrected because parameterized checks execute more than one case per source call. The newer continuation remains uncompiled.

Continued after reconciled checkpoint 271: a sixth WPF case holds a decoder while the selected slide changes, then requires rejection without media/history edits or selection replacement. Failed image checks now retain the original stack plus bounded read-only media/history/selection/busy and actual app error-banner evidence, so a codec failure can be diagnosed without weakening assertions. The import command also exposes its format/output limits and cancellation boundary through accessible help text. Five Core/six WPF additions are queued; no new suite total is inferred.

Fresh independent fixture checks after the Windows rebase verified all 43 vector SHA-256 values, decoded nine positive preflight inputs and both actual template JPEGs with Pillow, and reconfirmed the oversized normalized-output fixture. Exact inputs and results are in `jpeg-fixture-verification-20261125.json`; this is fixture evidence, not C# or Windows codec execution.
