import glob, json, os, re
from pathlib import Path

TOOLS_DIR = Path(__file__).resolve().parent
AUTHOR_DIR = TOOLS_DIR.parent
REPO_ROOT = TOOLS_DIR.parents[3]
GUIDES = str(AUTHOR_DIR / 'guides')
DUTIES = str(REPO_ROOT / 'data' / 'packs' / '_official' / 'duties')
ACR_ALIASES = {'ai.brd': 'ai.bard'}


def guide_sources(md_path):
    with open(md_path, encoding='utf-8') as f:
        text = f.read()
    idx = text.find('## 参考来源')
    section = text[idx:] if idx >= 0 else text
    urls = []
    for url in re.findall(r'\]\((https?://[^)\s]+)\)', section):
        if url not in urls:
            urls.append(url)
    return urls


def main():
    guides = sorted(glob.glob(os.path.join(GUIDES, 'ai.*.md')))
    applied = 0
    for md in guides:
        raw_acr = os.path.basename(md)[:-3]
        acr = ACR_ALIASES.get(raw_acr, raw_acr)
        urls = guide_sources(md)
        rel = os.path.relpath(md, REPO_ROOT).replace('\\', '/')
        for job_path in glob.glob(os.path.join(DUTIES, '*', 'timeline', 'jobs', acr, '*.job.json')):
            with open(job_path, encoding='utf-8') as f:
                doc = json.load(f)
            ev = [e for e in doc.get('evidence', []) if e.get('kind') != 'job-guide']
            ev.append({
                'kind': 'job-guide',
                'claim': f'Mitigation/burst advice cross-checked against public job guides; see {rel}.',
                'sources': urls,
                'metrics': None,
            })
            doc['evidence'] = ev
            with open(job_path, 'w', encoding='utf-8') as f:
                json.dump(doc, f, ensure_ascii=False, indent=2)
            applied += 1
    print(f'APPLY guides={len(guides)} jobs={applied}')


if __name__ == '__main__':
    main()
