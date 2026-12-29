import json, os, re, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

TOOLS_DIR = Path(__file__).resolve().parent
REPO_ROOT = TOOLS_DIR.parents[3]
FIXJOB = TOOLS_DIR / 'fixjob.py'
PROFILES_DIR = REPO_ROOT / 'acr' / 'config' / 'job-profiles'

CLI = str(REPO_ROOT / 'Output' / 'Tools' / 'Timeline.Validator' / 'AEAssist4.Timeline.Validator.dll')
CAP = str(REPO_ROOT / 'Output' / 'Release' / 'TimelineSkills' / 'capabilities')
PROFILES = [
    ('warrior', 'ai.war', 'WAR'),
    ('paladin', 'ai.pld', 'PLD'),
    ('whitemage', 'ai.whm', 'WHM'),
    ('scholar', 'ai.sch', 'SCH'),
    ('bard', 'ai.bard', 'BRD'),
    ('machinist', 'ai.mch', 'MCH'),
    ('samurai', 'ai.sam', 'SAM'),
    ('blackmage', 'ai.blm', 'BLM'),
]
WORK = str(REPO_ROOT / 'artifacts' / 'timeline-gen' / 'jobs-work')
REPORT = str(REPO_ROOT / 'artifacts' / 'timeline-gen' / 'reports' / 'jobs.json')
DUTIES_DIR = str(REPO_ROOT / 'data' / 'packs' / '_official' / 'duties')


def category(slug):
    if slug.startswith('ex'):
        return 'extreme'
    if re.match(r'^m\d+s$', slug):
        return 'savage'
    return 'ultimate'


def run(cmd):
    return subprocess.run(cmd, capture_output=True, text=True)


def validate_status(enc, job, profile):
    rep = job + '.l3report.json'
    run(['dotnet', CLI, 'validate', '--level=L3', '--encounter', enc, '--job', job,
         '--profile', str(PROFILES_DIR / f'{profile}.json'),
         '--capabilities', CAP, '--json', rep])
    try:
        with open(rep, encoding='utf-8') as f:
            data = json.load(f)
    except Exception:
        return {'passed': False, 'errors': ['report-missing']}
    return {
        'passed': bool(data.get('passed')),
        'errors': [f"{fd.get('code')} {str(fd.get('detail'))[:160]}" for fd in data.get('findings', [])],
    }


def strip_unverified_evidence(enc_path):
    with open(enc_path, encoding='utf-8') as f:
        doc = json.load(f)
    for e in doc.get('evidence', []):
        if e.get('kind') == 'post-processing':
            e['kind'] = 'generation-post-processing'
    # 生成器的证据链保留，但去掉 FFL 采样路径中的本机绝对路径
    txt = json.dumps(doc, ensure_ascii=False)
    txt = re.sub(r'[A-Za-z]:\\\\[^"]*', '', txt)
    with open(enc_path, 'w', encoding='utf-8') as f:
        json.dump(json.loads(txt), f, ensure_ascii=False, indent=2)


def one(enc, profile, acr, label):
    base = os.path.basename(enc)
    if base == 'encounter.json':
        slug = os.path.basename(os.path.dirname(os.path.dirname(enc)))
    else:
        slug = base.replace('.encounter.json', '')
    dst = os.path.join(DUTIES_DIR, slug, 'timeline', 'jobs', acr, f'{slug}.job.json')
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    tmp = os.path.join(WORK, f'{slug}.{acr}.job.json')
    os.makedirs(WORK, exist_ok=True)
    r = run(['dotnet', CLI, 'generate-job', '--encounter-file', enc,
             '--profile', str(PROFILES_DIR / f'{profile}.json'), '--out', tmp])
    if r.returncode != 0:
        return {'slug': slug, 'acr': acr, 'status': 'generate-failed', 'detail': r.stderr[-300:]}
    r = run([sys.executable, str(FIXJOB), enc, tmp, profile])
    if r.returncode != 0:
        return {'slug': slug, 'acr': acr, 'status': 'fixjob-failed', 'detail': (r.stderr or r.stdout)[-300:]}
    status = validate_status(enc, tmp, profile)
    if not status['passed']:
        r = run([sys.executable, str(FIXJOB), enc, tmp, profile])
        if r.returncode != 0:
            return {'slug': slug, 'acr': acr, 'status': 'fixjob-failed', 'detail': (r.stderr or r.stdout)[-300:]}
        status = validate_status(enc, tmp, profile)
    if not status['passed']:
        return {'slug': slug, 'acr': acr, 'status': 'invalid', 'detail': status['errors'][:4]}
    os.replace(tmp, dst)
    with open(tmp + '.l3report.json', encoding='utf-8') as f:
        data = json.load(f)
    counts = {lvl['level']: lvl['errorCount'] for lvl in data.get('levels', [])}
    return {'slug': slug, 'acr': acr, 'status': 'ok', 'path': dst, 'levelErrors': counts}


def main():
    encounters = sorted(sys.argv[1:])
    pairs = [(e, p, a, l) for e in encounters for (p, a, l) in PROFILES]
    os.makedirs(os.path.dirname(REPORT), exist_ok=True)
    results = []
    with ThreadPoolExecutor(max_workers=6) as pool:
        futures = [pool.submit(one, *pair) for pair in pairs]
        for fut in futures:
            res = fut.result()
            results.append(res)
            print(f"{res['status']:16s} {res['slug']:28s} {res['acr']}", flush=True)
    with open(REPORT, 'w', encoding='utf-8') as f:
        json.dump(results, f, ensure_ascii=False, indent=2)
    ok = sum(1 for r in results if r['status'] == 'ok')
    print(f'JOBS total={len(results)} ok={ok} failed={len(results)-ok}')
    for r in results:
        if r['status'] != 'ok':
            print(' FAIL', r['slug'], r['acr'], r.get('detail'))
    return 0 if ok == len(results) else 1


if __name__ == '__main__':
    sys.exit(main())
