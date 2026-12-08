"""Compare independently decoded authored/native layer content after an observed UI round trip."""
from pathlib import Path
from datetime import datetime, timezone
import hashlib
import json
import xml.etree.ElementTree as ET
import zipfile

root = Path(__file__).resolve().parent
fixture = json.loads((root / 'docs/native-layer-fixture.json').read_text(encoding='utf-8'))
authored = Path(fixture['authored'])
native = authored.with_name('native-layer-duplicate-roundtrip.story')
sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest().upper()
local = lambda e: e.tag.rsplit('}', 1)[-1]

def inventory(path):
    result = []
    with zipfile.ZipFile(path) as archive:
        for name in archive.namelist():
            if not name.startswith('story/slides/') or not name.endswith('.xml'):
                continue
            slide = ET.fromstring(archive.read(name))
            for layer in (e for e in slide.iter() if local(e) == 'sldLayer' and e.get('g') in {fixture['layer_id'], fixture['duplicate_layer_id']}):
                timeline = next(e for e in layer if local(e) == 'tmProps')
                shapes = next(e for e in layer if local(e) == 'shapeLst')
                objects = []
                for obj in shapes:
                    location = next(e for e in obj if local(e) == 'loc')
                    text = next(e.text for e in obj if local(e) == 'plain')
                    context = next(e for e in obj.iter() if local(e) == 'txtTmCtx')
                    objects.append({'id': obj.get('g'), 'text': text, 'bounds': dict(location.attrib),
                                    'timing': {k: context.get(k) for k in ('start', 'dur', 'untilEnd')}})
                base_text = [e.text for child in slide if local(child) == 'shapeLst' for e in child.iter() if local(e) == 'plain']
                result.append({'part': name, 'id': layer.get('g'), 'name': layer.get('name'),
                               'settings': {k: layer.get(k) for k in ('layoutG', 'hideAllInheritable', 'stop', 'hideEnd', 'pause', 'modal', 'seek', 'resetMode', 'presentAs')},
                               'timeline': {k: timeline.get(k) for k in ('g', 'verG', 'min', 'visible', 'hideAll')},
                               'objects': objects, 'base_text': base_text})
    return result

assert sha(authored) == fixture['authored_sha256'], 'Authored source was modified'
before, after = inventory(authored), inventory(native)
assert len(before) == 2 and len(after) == 2
expected_native = json.loads(json.dumps(before))
expected_native[0]['timeline']['visible'] = 'false'
assert expected_native == after, 'Native changed more than the observed unselected-layer editor visibility'
assert before[0]['timeline']['visible'] == 'true' and after[1]['timeline']['visible'] == 'true'

assert before[0]['name'] == 'Updated details' and before[0]['timeline']['min'] == '8500'
assert before[0]['timeline']['hideAll'] == before[0]['settings']['hideAllInheritable'] == 'true'
def layer_order(path):
    with zipfile.ZipFile(path) as archive:
        return [(e.get('g'), e.get('name')) for name in archive.namelist() if name.startswith('story/slides/') and name.endswith('.xml')
                for e in ET.fromstring(archive.read(name)).iter() if local(e) == 'sldLayer']
source_order, native_order = layer_order(authored), layer_order(native)
assert source_order == native_order and [name for _, name in source_order] == ['Updated details', 'Updated details copy', 'Summary']
for path in (authored, native):
    with zipfile.ZipFile(path) as archive:
        assert all(fixture['deleted_layer_id'].lower() not in archive.read(name).decode('utf-8-sig').lower() for name in archive.namelist() if name.endswith(('.xml','.rels')))
assert before[0]['id'] != before[1]['id'] and before[0]['objects'][0]['id'] != before[1]['objects'][0]['id']
assert [{k:v for k,v in obj.items() if k != 'id'} for obj in before[0]['objects']] == [{k:v for k,v in obj.items() if k != 'id'} for obj in before[1]['objects']]
assert before[0]['settings'] == before[1]['settings'] and before[1]['timeline']['min'] == '8500'
report = {'timestamp_utc': datetime.now(timezone.utc).isoformat(), 'core_sha256': fixture['core_sha256'],
          'authored_sha256': sha(authored), 'native_copy_sha256': sha(native), 'passed': True,
          'native_version': 'Articulate Storyline 360 x64 3.130.39111.0',
          'observed_ui': ['Generated course after duplication opened; Summary, Updated details copy, Updated details and Base remained', 'Updated details copy displayed the duplicated text, hid base content and showed00:08.50',
                          'Layer timeline displayed 00:08.50', 'Saved separately, closed, reopened, and selected Updated details again',
                          'Reopened course retained copy/original identities and order; selected copy retained duplicated text, hidden base and00:08.50'],
          'inventory_equal': False, 'normalized_inventory_equal': True, 'inventory': before, 'native_inventory': after, 'editor_visibility_changes': [{'layer_id': fixture['layer_id'], 'authored': 'true', 'native': 'false', 'scope': 'Unselected original after selecting copy in native editor; this does not establish runtime behavior'}], 'duplicate_fresh_identity': True, 'duplicate_content_equal': True, 'deleted_layer_absent': True, 'deleted_layer_id': fixture['deleted_layer_id'], 'source_layer_order': source_order, 'native_layer_order': native_order, 'observed_native_top_to_bottom': ['Summary', 'Updated details copy', 'Updated details', 'Base slide'],
          'limits': 'One generated independent text-layer duplication workflow. Images are separately Core-tested, not native-accepted here. Native adds caches/defaults and rewrites rich font units. No exact font-size, general rendering, playback, triggers, assessment or publishing equivalence.'}
(root / 'docs/native-layer-duplicate-v023-results.json').write_text(json.dumps(report, indent=2), encoding='utf-8')
print(json.dumps({'passed': True, 'authored_unchanged': True, 'normalized_inventory_equal': True, 'core_sha256': fixture['core_sha256']}))
