import glob, json, os, re
from pathlib import Path

TOOLS_DIR = Path(__file__).resolve().parent
AUTHOR_DIR = TOOLS_DIR.parent
REPO_ROOT = TOOLS_DIR.parents[3]

DUTIES = str(REPO_ROOT / 'data' / 'packs' / '_official' / 'duties')
OUT = str(AUTHOR_DIR / 'reports')
LUMINA = REPO_ROOT / 'artifacts' / 'timeline-gen' / 'lumina.json'

JOB_CN = {
    'ai.war': '战士', 'ai.pld': '骑士', 'ai.whm': '白魔法师', 'ai.sch': '学者',
    'ai.bard': '诗人', 'ai.mch': '机工士', 'ai.sam': '武士', 'ai.blm': '黑魔法师',
}
ORDER = ['ai.war', 'ai.pld', 'ai.whm', 'ai.sch', 'ai.sam', 'ai.bard', 'ai.mch', 'ai.blm']


def mmss(ms):
    ms = max(0, int(ms or 0))
    return f'{ms // 60000}:{ms % 60000 // 1000:02d}'


def skill_names():
    names = {}
    try:
        with open(LUMINA, encoding='utf-8') as f:
            for k, v in json.load(f).get('actions', {}).items():
                names[k] = v.get('name') or ''
    except FileNotFoundError:
        pass
    return names


def render(enc_path):
    base = os.path.basename(enc_path)
    if base == 'encounter.json':
        slug = os.path.basename(os.path.dirname(os.path.dirname(enc_path)))
    else:
        slug = base.replace('.encounter.json', '')
    with open(enc_path, encoding='utf-8') as f:
        enc = json.load(f)
    names = skill_names()
    ev_by_id = {}
    for ph in enc['schedule']['phaseGraph']['phases']:
        for ev in ph.get('events') or []:
            ev_by_id[ev['id']] = ev

    lines = [f"# {enc['title']}（{slug}）职业对策轴", '']
    lines.append(f"- 版本：{enc.get('patch')}　区域 {enc.get('zone')}　副本 ID {enc.get('territoryId')}")
    lines.append(f"- 时长：{mmss(enc['schedule']['lengthMs'])}　事件：{len(ev_by_id)}")
    lines.append('- 数据：FFLogs 采样 + 国服游戏数据补全；自动排轴初稿，人工复核后可用 `deploy` 下发。')
    lines.append('')
    lines.append('| 段 | 时间 | 机制 | 读条 | 威胁 |')
    lines.append('|---|---|---|---|---|')
    for ev in sorted(ev_by_id.values(), key=lambda e: e.get('offsetMs') or 0):
        nm = ev.get('name') or names.get(str(ev.get('actionId')), '') or '?'
        lines.append(f"| {ev.get('phaseId') or 'p1'} | {mmss(ev.get('offsetMs'))} | {nm} | {ev.get('castMs') or 0}ms | {ev.get('severity') or '-'} |")
    lines.append('')

    for acr in ORDER:
        job_path = os.path.join(DUTIES, slug, 'timeline', 'jobs', acr, f'{slug}.job.json')
        if not os.path.exists(job_path):
            continue
        with open(job_path, encoding='utf-8') as f:
            job = json.load(f)
        lines.append(f"## {JOB_CN.get(acr, acr)}（{acr}）")
        lines.append('')
        lines.append(f"- 减伤条目 {len(job.get('mitigationPlan') or [])}，爆发窗口 {len((job.get('burstPlan') or {}).get('windows') or [])}")
        lines.append('')
        lines.append('| 时间 | 减伤 | 提前量 | 触发机制 |')
        lines.append('|---|---|---|---|')
        for m in job.get('mitigationPlan') or []:
            ev = ev_by_id.get(m.get('eventId') or '') or {}
            nm = ev.get('name') or names.get(str(ev.get('actionId')), '') or m.get('eventId') or ''
            lines.append(f"| {mmss(m.get('offsetMs'))} | {m.get('command')} | {int(m.get('leadMs') or 0) / 1000:.1f}s | {nm} |")
        lines.append('')
        wins = (job.get('burstPlan') or {}).get('windows') or []
        allowed = [w for w in wins if w.get('mode') == 'allowed']
        if allowed:
            spans = '、'.join(f"{mmss(w.get('startMs'))}–{mmss(w.get('endMs'))}" for w in allowed)
            lines.append(f"爆发/药水窗口：{spans}")
        guide = f"guides/{acr}.md"
        if (AUTHOR_DIR / guide).exists():
            lines.append('')
            lines.append(f"职业攻略：[{guide}](../{guide})")
        lines.append('')
    return slug, '\n'.join(lines)


def main():
    os.makedirs(OUT, exist_ok=True)
    for enc_path in sorted(glob.glob(os.path.join(DUTIES, '*', 'timeline', 'encounter.json'))):
        slug, text = render(enc_path.replace('/', os.sep))
        out = os.path.join(OUT, f'{slug}.md')
        with open(out, 'w', encoding='utf-8') as f:
            f.write(text)
        print('RENDER', out)


if __name__ == '__main__':
    main()
