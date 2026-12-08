"""Read-only discovery within the two explicitly authorized project folders."""
from pathlib import Path
import hashlib
import json
import zipfile
import xml.etree.ElementTree as ET

HERE = Path(__file__).resolve().parent
from corpus_paths import redact, resolve  # docs/corpus_paths.py; real folders in git-ignored docs/local/

ROOTS = [Path(resolve("{articulate-projects}")), Path(resolve("{cmm125}"))]
prior = json.loads((HERE / "corpus-check-results.json").read_text(encoding="utf-8"))
tested = {row["OriginalSha256"].lower() for row in prior["cases"]}
projects, errors, seen = [], [], set()
paths = sorted({path for root in ROOTS if root.exists() for path in root.rglob("*.story")}, key=lambda value: str(value).casefold())
for path in paths:
    try:
        with path.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        skip = "previously-tested" if digest in tested else "duplicate-new-content" if digest in seen else None
        with path.open("rb") as stream:
            signature = stream.read(8)
        container = "ZIP" if zipfile.is_zipfile(path) else "OLE compound" if signature.startswith(bytes.fromhex("d0cf11e0")) else "unknown"
        version = "legacy/unknown"
        if container == "ZIP":
            with zipfile.ZipFile(path) as package:
                app = ET.fromstring(package.read("docProps/app.xml"))
                version = next((node.text for node in app.iter() if node.tag.rsplit("}", 1)[-1] == "AppVersion"), "Unknown")
        projects.append({"path": str(path), "size_bytes": path.stat().st_size, "sha256": digest, "skip_reason": skip, "container": container, "app_version": version})
        seen.add(digest)
    except Exception as error:
        errors.append({"path": str(path), "error": str(error)})
report = {"roots": [{"root": str(root), "exists": root.exists()} for root in ROOTS], "files": len(paths), "unique_hashes": len(seen), "previously_tested_files": sum(row["skip_reason"] == "previously-tested" for row in projects), "duplicate_new_files": sum(row["skip_reason"] == "duplicate-new-content" for row in projects), "new_unique_projects": sum(row["skip_reason"] is None for row in projects), "errors": errors, "projects": projects}
(HERE / "expanded-project-discovery.json").write_text(redact(json.dumps(report, indent=2) + "\n"), encoding="utf-8")
(HERE / "expanded-project-inputs.txt").write_text(redact("\n".join(row["path"] for row in projects if row["skip_reason"] is None) + "\n"), encoding="utf-8")
print(json.dumps({key: value for key, value in report.items() if key != "projects"}, indent=2))
