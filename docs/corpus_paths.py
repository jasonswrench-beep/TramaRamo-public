"""Security review T-L4: tracked files name private course folders only by a {label} prefix.

The real folders are in the git-ignored docs/local/corpus-paths.json (or the file named by
TRAMARAMO_CORPUS_PATHS). resolve() turns "{label}\\rest" into a real path; redact() turns real
folders in output text back into labels. Mirrors tests/Shared/CorpusPaths.cs.
"""
from __future__ import annotations

import json
import os
import tempfile
from pathlib import Path

_FILE = Path(__file__).resolve().parent / "local" / "corpus-paths.json"


def _labels() -> dict[str, str]:
    configured = os.environ.get("TRAMARAMO_CORPUS_PATHS")
    source = Path(configured) if configured else _FILE
    if not source.exists():
        raise SystemExit(f"Corpus paths file not found: {source}. It is git-ignored and machine-local.")
    return json.loads(source.read_text(encoding="utf-8"))["labels"]


def resolve(value: str) -> str:
    if not value.startswith("{") or "}" not in value:
        return value
    label, rest = value[1:].split("}", 1)
    roots = {"temp": tempfile.gettempdir(), "user-profile": str(Path.home())}
    roots.update(_labels())
    if label not in roots:
        raise SystemExit(f"Corpus label {{{label}}} is not defined in the local paths file.")
    rest = rest.lstrip("\\/")
    return str(Path(roots[label]) / rest) if rest else roots[label]


def redact(text: str) -> str:
    pairs = [(root, label) for label, root in _labels().items()]
    pairs += [(tempfile.gettempdir(), "temp"), (str(Path.home()), "user-profile")]
    for root, label in sorted(pairs, key=lambda pair: len(pair[0]), reverse=True):
        root = root.rstrip("\\/")
        if len(root) < 4:
            continue
        for form in (root.replace("\\", "\\\\"), root, root.replace("\\", "/")):
            lowered, start, out = text.lower(), 0, []
            needle = form.lower()
            while (index := lowered.find(needle, start)) >= 0:
                out.append(text[start:index] + "{" + label + "}")
                start = index + len(form)
            text = "".join(out) + text[start:]
    return text
