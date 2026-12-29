"""离线检查副本基准。只读取固定样本缓存，绝不从待测时间轴合成施法。

从仓库根目录运行；参数见 --help。缓存可平铺，也可按日志段分目录。
"""
import argparse
import json
from pathlib import Path
import subprocess
import tempfile


TOOLS = Path(__file__).resolve().parent
REPO_ROOT = TOOLS.parents[3]
BASE = REPO_ROOT / 'data' / 'packs' / '_official' / 'duties'
SETS = {'training': 'fights', 'holdout': 'holdout', 'confirmation': 'confirmation'}


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def cache_dir(root, slug):
    return root / slug if (root / slug).is_dir() else root


def replay(args, slug, encounter, oracle, cache, group):
    data = read(oracle)
    drops = {0}
    if not args.normal_only:
        drops.update(b['cast'] for b in data['boundaries'] if b.get('cast') and not b.get('retirement'))
    for action in sorted(drops):
        report = args.out / f'{slug}.{group}.{action}.json'
        subprocess.run(['dotnet', args.cli, 'replay-encounter', '--encounter', encounter,
                        '--oracle', oracle, '--cache-dir', cache, '--set', group,
                        '--drop-first-cast', str(action), '--json', report], check=True)


def joined_casts(first, second, index):
    # 两段不是同一场。只拼接真实 NPC 读条序列以检查连续路径；不推断中场耗时或击杀成绩。
    stream = dict(reportCode='Joined', fightId=index, encounterId=104, startTime=0,
                  endTime=0, kill=True, actors=[], events=[])
    for sample, encounter_id in ((first, 104), (second, 105)):
        if not sample['kill'] or sample['encounterId'] != encounter_id:
            raise ValueError('Expected a kill of M12S 104 followed by 105')
        actors = {}
        for actor in sample['actors']:
            if actor['id'] > 0 and actor['type'] in ('NPC', 'Boss'):
                new_id = len(stream['actors']) + 1
                actors[actor['id']] = new_id
                stream['actors'].append(dict(actor, id=new_id))
        for event in sample['events']:
            if (event['type'] == 'begincast' and event['sourceID'] in actors
                    and sample['startTime'] <= event['timestamp'] <= sample['endTime']):
                stream['events'].append(dict(event, sourceID=actors[event['sourceID']], targetID=None,
                                             timestamp=stream['endTime'] + event['timestamp'] - sample['startTime']))
        stream['endTime'] += sample['endTime'] - sample['startTime']
    return stream


def continuous(args, encounter, first_path, group):
    first = read(first_path)
    second = read(first_path.with_name('m12s-p2.replay.json'))
    key = SETS[group]
    with tempfile.TemporaryDirectory() as temp:
        root = Path(temp)
        pairs = zip(first[key], second[key], strict=True)
        samples = []
        for index, (left, right) in enumerate(pairs, 1):
            a = read(cache_dir(args.cache_dir, 'm12s') / (left + '.json'))
            b = read(cache_dir(args.cache_dir, 'm12s-p2') / (right + '.json'))
            if left != f"{a['reportCode']}_{a['fightId']}" or right != f"{b['reportCode']}_{b['fightId']}":
                raise ValueError('Mismatched cache key')
            samples.append(f'Joined_{index}')
            (root / (samples[-1] + '.json')).write_text(json.dumps(joined_casts(a, b, index)), encoding='utf-8')
        oracle = dict(encounterId=104, fights=[], dataIds={}, boundaries=first['boundaries'] + second['boundaries'][1:])
        oracle[key] = samples
        path = root / 'joined.replay.json'
        path.write_text(json.dumps(oracle), encoding='utf-8')
        replay(args, 'm12s-joined', encounter, path, root, group)


def find_replay_spec(part):
    matches = sorted((TOOLS / 'specs').glob(f'*/{part}.replay.json'))
    if not matches and part == 'dsw2':
        matches = sorted((TOOLS / 'specs').glob('*/dsr.replay.json'))
    if not matches:
        raise FileNotFoundError(f'Replay spec not found for {part}')
    return matches[0]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--cache-dir', type=Path, required=True)
    parser.add_argument('--cli', type=Path, default=Path('Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll'))
    parser.add_argument('--out', type=Path, default=Path('artifacts/timeline-gen/replays'))
    parser.add_argument('--set', choices=SETS, action='append', dest='groups')
    parser.add_argument('--normal-only', action='store_true', help='只跑正常轨迹，不逐一屏蔽主读条')
    parser.add_argument('--joined-only', action='store_true', help='仅检查 M12S 连续路径')
    parser.add_argument('slugs', nargs='*', help='默认为全部；m12s 包含检查点与拼接验证')
    args = parser.parse_args()
    files = {p.parents[1].name: p for p in BASE.glob('*/timeline/encounter.json')}
    selected = args.slugs or (['m12s'] if args.joined_only else sorted(files))
    if args.joined_only and selected != ['m12s']:
        parser.error('--joined-only requires m12s')
    executed = False
    for slug in selected:
        if slug not in files:
            parser.error('Unknown encounter: ' + slug)
        encounter = files[slug]
        for part in ([slug, 'm12s-p2'] if slug == 'm12s' else [slug]):
            path = find_replay_spec(part)
            data = read(path)
            cache_slug = 'dsr' if part == 'dsw2' and not (args.cache_dir / 'dsw2').is_dir() and (args.cache_dir / 'dsr').is_dir() else part
            for group in args.groups or SETS:
                if not data.get(SETS[group]):
                    continue
                executed = True
                if not args.joined_only:
                    replay(args, part, encounter, path, cache_dir(args.cache_dir, cache_slug), group)
                if part == 'm12s':
                    continuous(args, encounter, path, group)
    if not executed:
        parser.error('No replay samples matched the selection')


if __name__ == '__main__':
    main()
