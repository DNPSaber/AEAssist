import json, sys
from pathlib import Path

TOOLS_DIR = Path(__file__).resolve().parent
AUTHOR_DIR = TOOLS_DIR.parent
REPO_ROOT = TOOLS_DIR.parents[3]
GEN_DIR = REPO_ROOT / 'artifacts' / 'timeline-gen'

sys.path.insert(0, str(TOOLS_DIR))
import finalize as F


def load_json(p):
    with open(p, encoding='utf-8') as f:
        return json.load(f)


def main():
    fights_path = AUTHOR_DIR / 'fights.json'
    if not fights_path.exists():
        fights_path = GEN_DIR / 'fights.json'
    fights = {f['slug']: f for f in load_json(fights_path)['fights']}
    meta = dict(fights['m12s'])
    lumina_path = GEN_DIR / 'lumina.json'
    acts = load_json(lumina_path).get('actions', {}) if lumina_path.exists() else {}
    F.acts_global.update(acts)

    p1 = F.finalize(load_json(GEN_DIR / 'drafts' / 'm12s.encounter.json'), meta, acts)
    p2 = F.finalize(load_json(GEN_DIR / 'drafts' / 'm12s-p2.encounter.json'), meta, acts)

    off = p1['schedule']['lengthMs']
    p1_phase = p1['schedule']['phaseGraph']['phases'][0]
    p2_phase = p2['schedule']['phaseGraph']['phases'][0]
    for ev in p2_phase.get('events', []):
        ev['offsetMs'] = (ev.get('offsetMs') or 0) + off
        old = ev.get('id', '')
        ev['id'] = old.replace('p1_', 'p2_', 1) if old.startswith('p1_') else 'p2_' + old
        p1_phase['events'].append(ev)
    for sp in p2_phase.get('syncPoints', []) or []:
        sp['expectedOffsetMs'] = (sp.get('expectedOffsetMs') or 0) + off
        p1_phase.setdefault('syncPoints', []).append(sp)

    p1_phase['events'].sort(key=lambda e: (e.get('offsetMs') or 0, e.get('actionId') or 0))
    p1['schedule']['lengthMs'] = off + p2['schedule']['lengthMs']
    p1['id'] = 'm12s'
    p1['title'] = meta['title']
    p1['evidence'].append({
        'kind': 'phase-merge',
        'claim': f"Merged FFLogs phase-2 fight (encounter 105) after phase-1 clear; phase-2 events offset by {off}ms (phase-1 length).",
        'metrics': {'phase1LengthMs': off, 'phase2LengthMs': p2['schedule']['lengthMs'], 'mergedEvents': len(p1_phase['events'])},
    })
    p1['unresolved'] = [u for u in p1.get('unresolved', []) + p2.get('unresolved', [])
                        if u.get('kind') == 'downtime-source']
    out = GEN_DIR / 'final' / 'm12s.encounter.json'
    out.parent.mkdir(parents=True, exist_ok=True)
    with open(out, 'w', encoding='utf-8') as f:
        json.dump(p1, f, ensure_ascii=False, indent=2)
    print(f'MERGED {out} events={len(p1_phase["events"])} length={p1["schedule"]["lengthMs"]}')


if __name__ == '__main__':
    main()
