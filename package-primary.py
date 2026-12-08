"""Promote a hash-checked branch while retaining exact prior primary and tested source."""
from pathlib import Path
import hashlib
import json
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
project = root.parents[2]
sha = lambda b: hashlib.sha256(b).hexdigest().upper()
anchors = {
    'StoryCanvas_CourseAuthoring_0.19.zip': (project / 'work/layer-authoring-0.19/source/dist/StoryCanvas_CourseAuthoring_0.19.zip', '62CF9E840A32BBE6DD16F5497759690772D235DF9FA4C1AF5A4A985DE56810C9'),
    'StoryCanvas_CourseAuthoring_0.20.zip': (project / 'work/layer-controls-0.20/source/dist/StoryCanvas_CourseAuthoring_0.20.zip', '236792763C3CC448E9AD6B593E04FB571B15C3382CED144BB9968674FC1E5763'),
    'StoryCanvas_Desktop_0.12_rev33.zip': (project / 'work/primary-revision33/StoryCanvas_Desktop_0.12.zip', 'B362896037B5DA98C713833DDC5FD1F805B1448F5C6CD797AE92FA54EDA12E54'),
    'StoryCanvas_CourseAuthoring_0.17.zip': (project / 'work/reconciled-0.17/source/dist/StoryCanvas_CourseAuthoring_0.17.zip', 'ABB1860989477F0EA58C50E6490AD57B5145DE27316E602CAFD936C4072E21ED'),
}
anchors.update({
 'StoryCanvas_CourseAuthoring_0.21.zip': (project / 'work/layer-order-0.21/source/dist/StoryCanvas_CourseAuthoring_0.21.zip', '0C56A7F1F630A9FC82A1DF66BD085F5F98484219507C4E783CE9732B2DD16B45'),
 'StoryCanvas_CourseAuthoring_0.22.zip': (project / 'work/empty-layer-delete-0.22/source/dist/StoryCanvas_CourseAuthoring_0.22.zip', 'BAF5D01070FAA317B4474BC515EE47F2AC88898E4687145313577081E675CF3F'),
})
entries = {}
branch = root / 'dist/StoryCanvas_CourseAuthoring_0.23.zip'
with zipfile.ZipFile(branch) as archive:
    for name in archive.namelist():
        relative = name.split('/', 1)[1]
        if relative != 'manifest.json':
            entries[relative] = archive.read(name)
for name, (path, expected) in anchors.items():
    data = path.read_bytes()
    assert sha(data) == expected, 'Preserved checkpoint changed: ' + name
    entries['checkpoints/' + name] = data
lease = json.loads((project / 'work/new-project-lease.json').read_text(encoding='utf-8'))
assert lease['owner'] == 'windows-reconciliation-0.18-20261123T0357Z' and lease['state'] == 'active'
entries['docs/build-lease.json'] = json.dumps(lease, indent=2).encode('utf-8')
status = (root / 'docs/DEVELOPMENT_STATUS.md').read_bytes()
entries['docs/DEVELOPMENT_STATUS.md'] = status
entries['package-primary.py'] = Path(__file__).read_bytes()
entries['checkpoints/README.md'] = b'''# Preserved checkpoints\n\nThe exact primary revision33 archive preserves tested0.12, all pending source and unknown data, and the archived superseded revision15 prototype. The exact saved0.17 archive preserves the last separately saved tested app/source checkpoint. Do not reapply superseded pending alternatives. Primary34 was a lease-only update; its active lease is superseded by the current root lease. Root0.23 is the reconciled tested continuation; exact0.21 and0.22 archives preserve the intervening tested increments.\n'''
out = root / 'dist/StoryCanvas_Desktop_0.23.zip'
manifest = {name: {'bytes': len(data), 'sha256': sha(data)} for name, data in sorted(entries.items())}
with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED) as archive:
    for name, data in sorted(entries.items()):
        archive.writestr('StoryCanvas_0.23/' + name, data)
    archive.writestr('StoryCanvas_0.23/manifest.json', json.dumps(manifest, indent=2))
with zipfile.ZipFile(out) as archive:
    assert archive.testzip() is None
    for name, item in manifest.items():
        assert sha(archive.read('StoryCanvas_0.23/' + name)) == item['sha256']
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
print(json.dumps({'file': str(out), 'bytes': out.stat().st_size, 'sha256': sha(out.read_bytes()), 'preserved_anchors': list(anchors), 'files': len(entries) + 1}))
