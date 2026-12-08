"""Save the Windows-checked candidate while native acceptance remains pending."""
from datetime import datetime, timezone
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
app = root / 'dist/v0.24/app'
sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest().upper()
core_hash = sha(app / 'StoryCanvas.Core.dll')
app_hash = sha(app / 'StoryCanvas.dll')
logs = sorted((root / 'check-results/release-v024').glob('*.run.log'))
if len(logs) != 32:
    raise SystemExit('Expected exactly 32 complete regression logs.')
rows = []
for log in logs:
    result = json.loads(log.read_text(encoding='utf-8-sig'))
    if result.get('failed') != 0 or not isinstance(result.get('passed'), int):
        raise SystemExit('Incomplete or failed suite: ' + log.name)
    for key, expected in [('core_sha256', core_hash), ('app_sha256', app_hash)]:
        if key in result and result[key].upper() != expected:
            raise SystemExit('Final binary mismatch: ' + log.name + '/' + key)
    name = log.name.removesuffix('.run.log')
    projects = list((root / 'tests').rglob(name + '.csproj'))
    if len(projects) != 1:
        raise SystemExit('Ambiguous suite project: ' + name)
    framework = 'net10.0-windows' if name.startswith('StoryCanvas.') else 'net10.0'
    output = projects[0].parent / 'bin/Release' / framework
    assembly = output / (name + '.dll')
    assembly_hash = sha(assembly)
    if 'check_assembly_sha256' in result and result['check_assembly_sha256'].upper() != assembly_hash:
        raise SystemExit('Check assembly mismatch: ' + name)
    deployed_core = output / 'StoryCanvas.Core.dll'
    if deployed_core.exists() and sha(deployed_core) != core_hash:
        raise SystemExit('Suite ran with a different Core: ' + name)
    deployed_app = output / 'StoryCanvas.dll'
    if deployed_app.exists() and sha(deployed_app) != app_hash:
        raise SystemExit('Suite ran with a different App: ' + name)
    if name == 'SaveReliabilityChecks' and not result.get('windows_sharing_executed'):
        raise SystemExit('Windows sharing checks were not executed.')
    rows.append({'suite': name, 'passed': result['passed'], 'failed': 0,
                 'log': log.relative_to(root).as_posix(), 'log_sha256': sha(log),
                 'check_assembly_sha256': assembly_hash})
index = {'version': '0.24.0', 'checkpoint_kind': 'windows-checked-native-pending',
         'timestamp_utc': datetime.now(timezone.utc).isoformat(),
         'core_sha256': core_hash, 'app_sha256': app_hash,
         'total_passed': sum(row['passed'] for row in rows), 'failed': 0,
         'suite_count': len(rows), 'suites': rows,
         'native_state_acceptance_passed': False, 'primary_promotion_allowed': False,
         'limitations': ['Live editor launch approval timed out.',
                         'Fresh native Storyline360 open/separate-save/reopen of new state edits remains pending.',
                         'No runtime playback, assessment or publishing equivalence claim.']}
(root / 'docs/validation-index-v024.json').write_text(json.dumps(index, indent=2), encoding='utf-8')
release = '# StoryCanvas 0.24 Windows checks; native acceptance pending\n\n'
release += f"All {index['total_passed']} checks passed across {len(rows)} suites on Windows/.NET10.0.404. "
release += 'The final published App/Core match the hash-bearing reports and each test deployment. '
release += 'Current evidence is the validation-index-v024.json and release-v024 logs. Historical report suffixes remain for provenance. '
release += 'The tested0.23 primary remains unchanged until fresh native state acceptance and live editor review pass.\n\n'
release += 'Windows validation fixed a state-list validator that confused descendant labels with direct list text. '
release += 'The malformed-source test builder now uses preserving input copies, and WPF checks track the original seed and rich inline text correctly. '
release += 'State selection/order/preview/text/style/direct-RGB-fill scenarios, 32 original projects, source preservation, Undo, Windows locks and prior authoring workflows pass.\n\n'
release += f'Core SHA256: `{core_hash}`\n\nApp SHA256: `{app_hash}`\n\n'
release += '| Suite | Passed |\n| --- | ---: |\n'
release += '\n'.join(f"| {row['suite']} | {row['passed']} |" for row in rows) + '\n'
(root / 'docs/release-0.24-checks.md').write_text(release, encoding='utf-8')
entries = {}
for path in root.rglob('*'):
    if not path.is_file():
        continue
    rel = path.relative_to(root)
    if any(part in {'.dotnet-cli', '.nuget-packages', '.dotnet', '.nuget', 'bin', 'obj', '__pycache__'} for part in rel.parts):
        continue
    if path.suffix.lower() == '.story' or path.name in {'SOURCE_MANIFEST.sha256'}:
        continue
    if rel.parts[0] == 'dist' and not rel.as_posix().startswith('dist/v0.24/app/'):
        continue
    if rel.parts[0] == 'check-results' and len(rel.parts) > 1 and rel.parts[1] not in {'release-v024', 'initial-state-ui'}:
        continue
    entries[rel.as_posix()] = path
out = root.parent / 'StoryCanvas_0.24_WINDOWS_CHECKED_NATIVE_PENDING.zip'
manifest = {name: {'bytes': path.stat().st_size, 'sha256': sha(path)} for name, path in sorted(entries.items())}
with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED) as archive:
    for name, path in sorted(entries.items()):
        archive.write(path, name)
    archive.writestr('CANDIDATE_MANIFEST.json', json.dumps(manifest, indent=2))
with zipfile.ZipFile(out) as archive:
    if archive.testzip() is not None:
        raise SystemExit('Candidate ZIP integrity failed.')
    for name, metadata in manifest.items():
        if hashlib.sha256(archive.read(name)).hexdigest().upper() != metadata['sha256']:
            raise SystemExit('Candidate manifest mismatch: ' + name)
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
print(json.dumps({'file': str(out), 'bytes': out.stat().st_size, 'sha256': sha(out),
                  'checks': index['total_passed'], 'suites': len(rows),
                  'core_sha256': core_hash, 'app_sha256': app_hash,
                  'native_acceptance_pending': True}))
