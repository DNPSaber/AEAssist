import json, os, shutil, sys, re

CAT = {'savage': 'savage', 'extreme': 'extreme', 'ultimate': 'ultimate'}


def category(slug):
    if slug.startswith('ex'):
        return 'extreme'
    if re.match(r'^m\d+s(-p2)?$', slug):
        return 'savage'
    return 'ultimate'


def main():
    src_dir = 'artifacts/timeline-gen/final'
    dst_root = 'data/packs/_official/timeline/encounters'
    for name in sorted(os.listdir(src_dir)):
        if not name.endswith('.encounter.json'):
            continue
        slug = name.replace('.encounter.json', '')
        if slug.endswith('-p2'):
            continue  # 作为 M12S 合并输入，不单独分发
        cat = category(slug)
        dst = os.path.join(dst_root, cat, name)
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        shutil.copy2(os.path.join(src_dir, name), dst)
        print('STAGE', dst)


if __name__ == '__main__':
    main()
