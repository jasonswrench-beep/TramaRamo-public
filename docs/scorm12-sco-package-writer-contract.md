# SCORM 1.2 SCO archive writer — UNTESTED SOURCE

`StoryScorm12Packaging.WriteScoArchive()` accepts only the exact current verified-runtime SCO plan. It freshly renders that plan's dedicated manifest, requires one new external `.zip` destination below an existing real parent and writes through one unpredictable owned sibling staging file.

The archive stores `imsmanifest.xml` first, followed by every exact runtime-output file in verified ordinal order. Entries use no compression, the fixed 1980 timestamp and zero external attributes. The staged archive is independently reopened and checked for exact path order, size and SHA-256; the runtime folder and manifest are freshly reverified before the staging file itself is rehashed and atomically renamed without overwrite. Repeated output is byte-identical. Failure removes only owned staging.

The runtime source is unchanged, and no browser or LMS is launched. The archive is not uploaded or published. Because the official local SCORM 1.2 XSD dependency set is still absent and no conformance/LMS suite has run, this output is deliberately not claimed as a conformant PIF despite its `sco` manifest.

The focused PackageHistory source fixture checks destination/archive/manifest evidence, manifest-first exact entries, exact manifest bytes, repeated byte determinism, existing/forged rejection, source preservation and staging cleanup. Windows compilation, filesystem failure injection, local schema validation and independent browser/LMS tests remain deferred.
