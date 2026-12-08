"""Inventory Jason's explicitly supplied .story corpus without modifying it."""
from __future__ import annotations

from collections import Counter
import hashlib
import importlib.util
import json
from pathlib import Path
import sys
import xml.etree.ElementTree as ET
import zipfile

from corpus_paths import redact, resolve  # docs/corpus_paths.py; real folders in git-ignored docs/local/

SOURCE = Path(resolve("{cmm125-2017}"))
DESTINATION = Path(__file__).resolve().parent
INSPECTOR = DESTINATION.parents[1] / "work" / "storyline-inspection" / "analyze_story.py"


def digest(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def main() -> None:
    spec = importlib.util.spec_from_file_location("story_readonly_inspector", INSPECTOR)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    rows = []
    for path in sorted(SOURCE.rglob("*.story")):
        before = digest(path)
        with path.open("rb") as stream:
            signature = stream.read(8).hex()
        row = {"path": str(path), "relative_path": str(path.relative_to(SOURCE)),
               "size_bytes": path.stat().st_size, "sha256": before, "signature_hex": signature}
        if zipfile.is_zipfile(path):
            row["container"] = "ZIP"
            try:
                result = module.inspect(path)
                row.update({"app_version": result["app_metadata"].get("AppVersion"),
                            "zip_members": result["zip_entries"], "slide_parts": result["slide_parts"],
                            "scenes": len(result["scenes"]), "variables": len(result["variables"]),
                            "media_parts": result["media_parts"], "slide_records": result["slide_totals"],
                            "trigger_actions": result["action_counts"], "trigger_events": result["event_counts"],
                            "feature_declarations": result["features"],
                            "xml_parse_issues": [issue for issue in result["xml_parse_issues"] if issue["reason"] != "Unparsed embedded text document"],
                            "embedded_text_inspector_notes": [issue for issue in result["xml_parse_issues"] if issue["reason"] == "Unparsed embedded text document"],
                            "missing_relationships": result["dangling_relationships"],
                            "external_relationships": result["external_relationship_count"],
                            "member_crc_reads": result["crc_checks"]})
                formats = Counter()
                text_owners = Counter()
                elements = Counter()
                with zipfile.ZipFile(path) as package:
                    for name in package.namelist():
                        if not name.startswith("story/slides/") or "/_rels/" in name or not name.endswith(".xml"):
                            continue
                        root = ET.fromstring(package.read(name))
                        for element in root.iter():
                            elements[element.tag.rsplit("}", 1)[-1]] += 1
                            text = element.find("text")
                            if text is not None and text.text:
                                text_owners[element.tag.rsplit("}", 1)[-1]] += 1
                                try:
                                    formats[ET.fromstring(text.text).tag.rsplit("}", 1)[-1]] += 1
                                except ET.ParseError:
                                    formats["unparsed-markup" if text.text.lstrip().startswith("<") else "plain-string"] += 1
                row["embedded_text_document_roots"] = dict(formats)
                row["embedded_text_owner_types"] = dict(text_owners)
                row["observed_object_element_counts"] = {name: elements[name] for name in
                    ("textBox", "pic", "shape", "group", "radio", "check", "button", "table", "video", "audio") if elements[name]}
                row["inspection"] = "readable"
            except Exception as error:
                row["inspection"] = "failed"
                row["error"] = f"{type(error).__name__}: {error}"
        else:
            row["container"] = "OLE compound" if signature == "d0cf11e0a1b11ae1" else "unknown"
            row["inspection"] = "unsupported legacy container"
        row["source_unchanged"] = digest(path) == before
        if not row["source_unchanged"]:
            raise RuntimeError(f"Source changed during inspection: {path}")
        rows.append(row)
        print(json.dumps({"file": row["relative_path"], "container": row["container"],
                          "inspection": row["inspection"], "slides": row.get("slide_parts")}, ensure_ascii=False))
    summary = {"root": str(SOURCE), "inspection_date": "2026-11-21", "files": len(rows),
               "containers": dict(Counter(r["container"] for r in rows)),
               "versions": dict(Counter(r.get("app_version", "legacy/unknown") for r in rows)),
               "all_sources_unchanged": all(r["source_unchanged"] for r in rows),
               "native_storyline_reopen": "not yet verified", "projects": rows}
    (DESTINATION / "corpus-inventory.json").write_text(redact(json.dumps(summary, indent=2, ensure_ascii=False) + "\n"), encoding="utf-8")
    output = ["# Initial .story compatibility corpus", "", "Source folder explicitly supplied by Jason Wrench:",
              "", f"`{SOURCE}`", "", "Inspected November 21, 2026. Inputs were read-only; before/after SHA-256 checks matched for every file.",
              "", "This is stored-format evidence. Native reopening, playback, and publishing in Storyline remain unverified.",
              "", "| Project | Container | Declared version | Slides | Scenes | Layer nodes | Triggers |", "| --- | --- | --- | ---: | ---: | ---: | ---: |"]
    for row in rows:
        counts = row.get("slide_records", {})
        output.append("| " + " | ".join([row["relative_path"].replace("|", "\\|"), row["container"],
            row.get("app_version", "Not decoded"), str(row.get("slide_parts", "—")), str(row.get("scenes", "—")),
            str(counts.get("actual_layer_nodes", "—")), str(counts.get("triggers", "—"))]) + " |")
    text_forms = sum((Counter(row.get("embedded_text_document_roots", {})) for row in rows), Counter())
    output += ["", "## Text and legacy coverage", "", f"Across slide parts, the corpus contains {text_forms.get('Document', 0):,} escaped inner XML `Document` values and {text_forms.get('plain-string', 0):,} direct plain-string text values. A direct string such as a feedback button's label is not a malformed XML document. The reader should preserve or explicitly handle both forms.",
               "", "Text occurs in text boxes, rectangles, feedback text boxes, radio buttons, ordinary buttons, feedback buttons, rounded rectangles/callouts, text-entry controls, and result buttons. Limiting discovery to `textBox` misses substantial course content.",
               "", "## Supported starting scope", "", "ZIP-based Storyline projects are the 0.1 reader/writer target. OLE compound legacy projects, including Storyline 1 backups, must produce an explicit unsupported-format message. They must not be treated as corrupt ZIP files or silently converted.",
               "", "All listed counts describe stored XML, including repeated state and layer variants. They are not a rendered object inventory or proof of behavioral support.",
               "", "The JSON inventory records original hashes, feature declarations, object/text representations, parse issues, relationship checks, and versions. A readable package is not yet a demonstrated lossless authoring round trip.", ""]
    (DESTINATION / "corpus-compatibility.md").write_text(redact("\n".join(output)), encoding="utf-8")
    print(json.dumps({key: value for key, value in summary.items() if key != "projects"}, indent=2))


if __name__ == "__main__":
    main()
