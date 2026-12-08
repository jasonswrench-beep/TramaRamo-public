from pathlib import Path
import json
r=Path(__file__).resolve().parent
report=json.loads((r/'docs/validation-index-v022.json').read_text(encoding='utf-8'))
assert report['failed']==0
print(json.dumps({'checkpoint':'0.22','passed':report['total_passed'],'documentation':'See DEVELOPMENT_STATUS.md and layer-properties-contract.md'}))
