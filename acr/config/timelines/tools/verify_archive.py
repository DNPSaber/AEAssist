import glob, json, os, subprocess, sys

CLI = 'Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll'
CAP = 'Output/Release/TimelineSkills/capabilities'
DUTIES = 'data/packs/_official/duties'


def run(cmd):
    return subprocess.run(cmd, capture_output=True, text=True)


def main():
    failures = []
    total = 0
    for enc in sorted(glob.glob(os.path.join(DUTIES, '*', 'timeline', 'encounter.json'))):
        slug = os.path.basename(os.path.dirname(os.path.dirname(enc)))
        r = run(['dotnet', CLI, 'validate', '--level=L2', '--encounter', enc])
        total += 1
        if 'PASS' not in (r.stdout or ''):
            failures.append(f'{enc}: {r.stdout.strip()[-200:]}')
        job_paths = sorted(glob.glob(os.path.join(DUTIES, slug, 'timeline', 'jobs', '*', f'{slug}.job.json')))
        if len(job_paths) != 21:
            failures.append(f'{slug}: expected 21 job axes, found {len(job_paths)}')
        for job in job_paths:
            total += 1
            r = run(['dotnet', CLI, 'validate', '--level=L1,L2,L3,L4', '--encounter', enc, '--job', job, '--capabilities', CAP])
            if 'PASS' not in (r.stdout or ''):
                failures.append(f'{job}: {(r.stdout or "").strip()[-260:]}')
    print(f'ARCHIVE checks={total} failures={len(failures)}')
    for f in failures:
        print(' FAIL', f)
    return 0 if not failures else 1


if __name__ == '__main__':
    sys.exit(main())
