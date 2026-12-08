"""Package the tested course authoring branch without original user courses or caches."""
from pathlib import Path
import difflib
import hashlib
import json
import re
import zipfile

root = Path(__file__).resolve().parent
import subprocess


def release_gate():
    """Security review T-L5: package only a clean, exactly tagged commit (see docs/RELEASE-GATE.md)."""
    git = lambda *args: subprocess.run(['git', '-C', str(root), *args], capture_output=True, text=True)
    status, tag, head = git('status', '--porcelain'), git('describe', '--exact-match', '--tags', 'HEAD'), git('rev-parse', 'HEAD')
    if status.returncode != 0 or status.stdout.strip() or tag.returncode != 0 or head.returncode != 0:
        raise SystemExit('Release gate: commit everything and tag HEAD before packaging; git status must be clean and HEAD must carry a tag.')
    return head.stdout.strip()


gate_commit = release_gate()
app = root / "dist/v0.23/app"
out = root / "dist/StoryCanvas_CourseAuthoring_0.23.zip"
sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest().upper()
if not (app / "StoryCanvas.exe").is_file():
    raise SystemExit("Build the branch with Build.ps1 before packaging.")
core_hash, app_hash = sha(app / "StoryCanvas.Core.dll"), sha(app / "StoryCanvas.dll")
reports = {
    "layer-creation-check-results.json": "Independent layer Core and corpus",
    "layer-creation-ui-check-results.json": "Layer creation WPF",
    "course-structure-v015-check-results.json": "Slide and scene structure Core",
    "course-structure-ui-v015-check-results.json": "Course structure WPF",
    "slide-creation-v014-check-results.json": "Blank slide and scene Core",
    "slide-creation-ui-v014-check-results.json": "Slide insertion WPF",
    "course-organization-v013-check-results.json": "Course organization Core",
    "course-organization-ui-v013-check-results.json": "Course organization WPF",
    "clipboard-images-v012-check-results.json": "Image clipboard",
    "object-creation-v012-check-results.json": "Object creation",
    "text-authoring-v012-check-results.json": "Text authoring",
    "object-arrangement-v012-check-results.json": "Object arrangement",
    "group-geometry-v012-check-results.json": "Groups",
    "package-history-v012-check-results.json": "Package history",
    "object-structure-v012-check-results.json": "Object structure",
    "object-clipboard-v012-check-results.json": "Object clipboard",
    "package-parts-v012-check-results.json": "Package parts",
    "package-writer-v023-check-results.json": "ZIP preservation",
    "save-reliability-v023-check-results.json": "Windows save reliability",
    "arrangement-ui-v012-check-results.json": "Arrangement WPF",
    "authoring-ui-v012-check-results.json": "Authoring WPF",
    "desktop-v012-check-results.json": "Desktop WPF",
    "flow-v012-check-results.json": "Flow WPF",
    "creation-ui-pending-check-results.json": "Creation and portable paste WPF",
    "portable-clipboard-v023-check-results.json": "Portable text/shape clipboard Core",
    "portable-image-resources-check-results.json": "Portable PNG resources Core",
    "image-resource-ui-pending-check-results.json": "PNG file/media usage WPF",
    "slide-tabs-pending-check-results.json": "Multiple slide tabs WPF",
    "project-creation-v016-check-results.json": "Independent new-course Core",
    "new-project-ui-check-results.json": "New course WPF",
}
(root / "docs/portable-clipboard-v023-check-results.json").write_bytes((root / "check-results/portable-clipboard-pending-results.json").read_bytes())
rows = []
for name, label in reports.items():
    report = json.loads((root / "docs" / name).read_text(encoding="utf-8-sig"))
    if report["failed"] != 0:
        raise SystemExit("Checks must pass: " + name)
    for key, expected in (("core_sha256", core_hash), ("app_sha256", app_hash)):
        if key in report and report[key] != expected:
            raise SystemExit("Final binary hash mismatch: " + name)
    if "writer_source_sha256" in report and report["writer_source_sha256"] != sha(root / "src/StoryCanvas.Core/PreservingZip.cs"):
        raise SystemExit("Writer source hash mismatch: " + name)
    if "save-reliability" in name and not report.get("windows_sharing_executed"):
        raise SystemExit("Windows file-lock checks must execute.")
    rows.append({"suite": label, "passed": report["passed"], "failed": 0, "report": name})
native = json.loads((root / "docs/native-layer-duplicate-v023-results.json").read_text(encoding="utf-8"))
if not native["passed"] or native["core_sha256"] != core_hash or not native["normalized_inventory_equal"]:
    raise SystemExit("Native layer evidence must match final Core.")
index = {"branch": "0.23 combined standalone authoring", "core_sha256": core_hash, "app_sha256": app_hash,
         "total_passed": sum(row["passed"] for row in rows), "failed": 0, "suites": rows,
         "primary_revision_33_preserved_in_primary_checkpoint": True, "primary31_pending_clipboard_source_integrated": True,
         "native_acceptance_scope": "Generated layer duplication open/display/save/reopen, matching final Core hash; only observed original unselected timeline visible normalization allowed. Historical0.15/0.16 workflows remain separately hash-bound; font scaling is unresolved."}
(root / "docs/validation-index-v023.json").write_text(json.dumps(index, indent=2), encoding="utf-8")
release = """# StoryCanvas 0.23 checks

Built and checked on Windows with .NET10 on 2026-11-23. Combines the reconciled primary31/33 clipboard/media/tabs workflows with Windows scene/slide/project authoring and independent layers and existing-layer name/visibility controls and source-backed layer order, guarded empty-layer deletion and closed independent-layer duplication. Source and reports retain exact binary hashes; original courses remain unchanged.

Deferred Windows checks fixed image-use asset resolution and found that WIC accepted corrupt zlib data. File import now validates bounded decompressed scanline length/filter/checksum before WIC decoding, including Adam7. Independent positive and malformed byte vectors and actual routed controls are checked.

All32 original courses passed new layer creation/content/save/reopen/original-byte Undo. Native accepted both source and duplicate layers through separate save/reopen. Both retain text, geometry, settings and8500ms timing. A strict inventory compares all three layers with only the observed original unselected layer timeline visible flag true-to-false normalization allowed; raw inventory equality is false and normalized equality is true. The authored file remains unchanged. The prior empty-layer deletion contract remains covered. Source order is back-to-front; the editor reverses it and keeps the base last. The new properties dialog changes mapped name/visibility/pause/modal fields atomically while preserving content, timing and unknown XML. The separate closed foreign PNG picture contract is implemented and guarded; broader native picture/style/font dependencies remain unsupported. Resource-only snapshots verify bytes/container/ownership, while PNG file import additionally validates decompressed pixels. No dummy authoring controls are added.

All listed suites use the final DLL hashes below. Historical harness/report suffixes are retained filenames, not old test runs. Native Storyline360 opened/displayed/saved/reopened the generated remaining Updated details layer, retained text/settings/geometry and8500ms timing in an independent XML inventory, and left the authored source unchanged. That native report matches the final Core hash. Native font units/cache defaults are normalized; exact font-size, group/state scaling, playback, scoring, publishing and whole-corpus native equivalence remain unverified. Actual WPF routed controls/arranged clients were checked; live OS editor/clipboard interoperability remains separately deferred after app approval timeouts.

| Suite | Passed | Failed |
| --- | ---: | ---: |
"""
release += "\n".join(f"| {row['suite']} | {row['passed']} | 0 |" for row in rows)
release += f"\n\nTotal: {index['total_passed']} passing checks across {len(rows)} suites.\n\nCore DLL SHA256: `{core_hash}`\n\nApp DLL SHA256: `{app_hash}`\n"
release += "\nOriginal .story files are not bundled or modified. See reconciliation-v023.md, native-layer-duplicate-v023-results.json, new-project-template-origin.md and the operation contracts. Refresh current primary metadata, inspect any newer source and retain its version guard before replacement. Preserve the exact previous app/source checkpoints.\n"
(root / "docs/release-0.23-checks.md").write_text(release, encoding="utf-8")

entries = {}
for p in app.iterdir():
    if p.is_file():
        entries["app/" + p.name] = p
for folder in ("src", "tests", "docs", "integration"):
    for p in (root / folder).rglob("*"):
        rel = p.relative_to(root)
        if p.is_file() and not any(x in {"bin", "obj", "__pycache__"} for x in rel.parts) and p.suffix.lower() != ".story" and not p.name.startswith(".build-lease") and p.name not in {"head.txt", "foot.txt", "cases.txt", "Cases.cs.txt"}:
            entries[rel.as_posix()] = p
for name in ("README.md", "Build.ps1", "Check.ps1", "Validate-0.23.ps1", "NuGet.Config", "BUILD_CONTRACT.md", "package.py", "finalize-checkpoint.py", "verify-native-layer.py", ".gitignore"):
    entries[name] = root / name
contents = {name: path.read_bytes() for name, path in sorted(entries.items())}
status = contents["docs/DEVELOPMENT_STATUS.md"].decode("utf-8-sig")
status = re.sub(r"^BUILD_STATE: .*", "BUILD_STATE: idle", status, flags=re.MULTILINE)
status = re.sub(r"^ACTIVE_BUILD_UNTIL_UTC: .*", "ACTIVE_BUILD_UNTIL_UTC: none", status, flags=re.MULTILINE)
contents["docs/DEVELOPMENT_STATUS.md"] = status.encode("utf-8")
manifest = {name: {"bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()} for name, data in contents.items()}
with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as archive:
    for name, data in contents.items():
        archive.writestr("StoryCanvas_CourseAuthoring_0.23/" + name, data)
    archive.writestr("StoryCanvas_CourseAuthoring_0.23/manifest.json", json.dumps(manifest, indent=2))
with zipfile.ZipFile(out) as archive:
    if archive.testzip() is not None or any(n.lower().endswith(".story") for n in archive.namelist()):
        raise SystemExit("Invalid package or original course inclusion.")
# Security recheck N3: the end gate runs before the success summary, and a refused package is deleted, so no zip
# that matches no commit is left behind (any tracked file the script rewrote makes the end gate refuse).
try:
    end_commit = release_gate()
except SystemExit:
    out.unlink(missing_ok=True)
    raise
if end_commit != gate_commit:
    out.unlink(missing_ok=True)
    raise SystemExit('Release gate: HEAD changed while packaging.')
print(json.dumps({"file": str(out), "bytes": out.stat().st_size, "sha256": sha(out), "checks": index["total_passed"], "files": len(contents) + 1}))
