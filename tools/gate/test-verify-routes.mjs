#!/usr/bin/env node
// S1a/S2 增量路由验证：用 --changed-files 探测参数分别模拟“仅改内容包索引 / 包内 duties 资产 / 预报 / 包内 timeline 旧轴
// （encounter/job）/ 作者规划源 / plans pos-plan / 混合”，真实执行 verify.ps1（Windows PowerShell）与
// verify.mjs（跨平台 Node）的数据检查，断言实际输出的 check 名称（全量迁移后旧运行时根路由已移除）。
//
// 用法：
//   node tools/gate/test-verify-routes.mjs                      # 两个脚本全部样本
//   node tools/gate/test-verify-routes.mjs --script mjs         # 只跑 Node 路由（非 Windows 环境）
//   node tools/gate/test-verify-routes.mjs --only forecast      # 只跑单个样本
//   node tools/gate/test-verify-routes.mjs --out <dir>          # 保存每个样本的完整输出（默认 artifacts/collaboration/s1a/route-probes）
//
// 注意：本脚本在 Windows 上运行 verify.mjs 只验证 Node 路由代码；Linux 实际运行需在 Linux/CI 上执行，
// 不能把本脚本的通过当成 Linux 已运行。
import { spawnSync } from 'node:child_process'
import { existsSync, mkdirSync, writeFileSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '../..')
const PS = join(ROOT, '.agents', 'scripts', 'verify.ps1')
const MJS = join(ROOT, '.agents', 'scripts', 'verify.mjs')

const OLD_SCHEDULES = 'Timeline.Validator --dir Schedules'
const SYNC_CHECK = 'apply-sync-overrides.py --check'
const PACK_DUTY = 'ContentPack validate-pack'
const DUTY_VALIDATE = 'DutyDataGen validate (cached)'
const PACK_TIMELINE = 'Timeline pack validate --level=all'
const FORECAST_L1 = 'Timeline forecast companion L1'
const AXIS_ENCOUNTER = 'Timeline encounter axis L1,L2'
const AXIS_JOB = 'Timeline job axis L1'
const TOOLS_TESTS = 'Timeline tools unit tests'
const POS_AUDIT = 'Timeline pos-plan audit (m10s)'

const SAMPLES = [
  {
    id: 'index',
    files: 'data/packs/_official/pack.json',
    checks: [PACK_DUTY, PACK_TIMELINE],
    route: 'pack=data/packs/_official',
  },
  {
    id: 'duties-asset',
    files: 'data/packs/_official/duties/manifest.json',
    checks: [PACK_DUTY, DUTY_VALIDATE, PACK_TIMELINE],
    route: 'pack=data/packs/_official',
  },
  {
    id: 'duties-script',
    files: 'data/packs/_official/duties/scripts/m10s/M10sEncounterScript.cs',
    checks: [PACK_DUTY, DUTY_VALIDATE, PACK_TIMELINE],
    route: 'pack=data/packs/_official',
  },
  {
    id: 'forecast',
    files: 'data/packs/_official/timeline/encounters/savage/m10s.forecast.json',
    checks: [SYNC_CHECK, PACK_DUTY, PACK_TIMELINE, FORECAST_L1],
    route: 'pack=data/packs/_official forecast=1 axis=1',
  },
  {
    id: 'encounter-axis',
    files: 'data/packs/_official/timeline/encounters/savage/m10s.encounter.json',
    checks: [SYNC_CHECK, PACK_DUTY, PACK_TIMELINE, AXIS_ENCOUNTER],
    route: 'pack=data/packs/_official axis=1',
  },
  {
    id: 'job-axis',
    files: 'data/packs/_official/timeline/jobs/savage/ai.blm/m10s.job.json',
    checks: [PACK_DUTY, PACK_TIMELINE, AXIS_JOB],
    route: 'pack=data/packs/_official axis=1',
  },
  {
    id: 'planning-tool',
    files: 'acr/config/timelines/tools/audit_pos_matrix.py',
    checks: [OLD_SCHEDULES, SYNC_CHECK, TOOLS_TESTS, POS_AUDIT],
    route: 'planning=1',
  },
  {
    id: 'pos-plan',
    files: 'acr/config/timelines/plans/m10s.pos-plan.json',
    checks: [OLD_SCHEDULES, POS_AUDIT],
    route: 'planning=1',
  },
  {
    id: 'mixed-index-plan',
    files: 'data/packs/_official/pack.json,acr/config/timelines/plans/m10s.pos-plan.json',
    checks: [OLD_SCHEDULES, PACK_DUTY, PACK_TIMELINE, POS_AUDIT],
    route: 'pack=data/packs/_official planning=1',
  },
  {
    id: 'docs-only',
    files: 'docs/README.md',
    checks: [],
    route: '',
    docsOnly: true,
  },
]

function parseArgs(argv) {
  const opts = { script: 'both', only: '', out: join(ROOT, 'artifacts', 'collaboration', 's2', 'route-probes') }
  for (let i = 0; i < argv.length; i++) {
    if (argv[i] === '--script') opts.script = String(argv[++i] ?? 'both')
    else if (argv[i] === '--only') opts.only = String(argv[++i] ?? '')
    else if (argv[i] === '--out') opts.out = resolve(ROOT, String(argv[++i] ?? ''))
    else if (argv[i] === '-h' || argv[i] === '--help') {
      console.log('Usage: node tools/gate/test-verify-routes.mjs [--script both|ps|mjs] [--only <id>] [--out <dir>]')
      process.exit(0)
    } else {
      console.error(`Unknown option: ${argv[i]}`)
      process.exit(2)
    }
  }
  if (!['both', 'ps', 'mjs'].includes(opts.script)) {
    console.error('--script must be both|ps|mjs')
    process.exit(2)
  }
  return opts
}

function runScript(script, files) {
  let res
  if (script === 'ps') {
    res = spawnSync('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', PS, '-ChangedFiles', files, '-MaxLines', '6'], {
      cwd: ROOT,
      encoding: 'utf8',
      stdio: 'pipe',
      maxBuffer: 64 * 1024 * 1024,
    })
  } else {
    res = spawnSync(process.execPath, [MJS, '--changed-files', files, '--max-lines', '6'], {
      cwd: ROOT,
      encoding: 'utf8',
      stdio: 'pipe',
      maxBuffer: 64 * 1024 * 1024,
    })
  }
  const output = `${res.stdout ?? ''}\n${res.stderr ?? ''}`
  const checks = []
  for (const line of output.split(/\r?\n/)) {
    const m = line.match(/^check (.+?)\s{2,}(ok|FAIL)\s+\d+s/)
    if (m) checks.push({ label: m[1].trim(), ok: m[2] === 'ok' })
  }
  return { status: res.status ?? 1, output, checks }
}

function sameSet(a, b) {
  return a.length === b.length && a.every(x => b.includes(x))
}

const opts = parseArgs(process.argv.slice(2))
const samples = opts.only ? SAMPLES.filter(s => s.id === opts.only) : SAMPLES
if (samples.length === 0) {
  console.error(`Unknown sample: ${opts.only}. Known: ${SAMPLES.map(s => s.id).join(', ')}`)
  process.exit(2)
}
mkdirSync(opts.out, { recursive: true })

const failures = []
const perSample = new Map()

for (const sample of samples) {
  perSample.set(sample.id, {})
  for (const script of ['ps', 'mjs']) {
    if (opts.script !== 'both' && opts.script !== script) continue
    if (script === 'ps' && !existsSync(PS)) {
      console.log(`SKIP [${sample.id}] verify.ps1 not found`)
      continue
    }
    const result = runScript(script, sample.files)
    const logName = `${sample.id}.${script}.log`
    writeFileSync(join(opts.out, logName), result.output, 'utf8')
    perSample.get(sample.id)[script] = result

    const labels = result.checks.map(c => c.label)
    const problems = []
    if (result.status !== 0) problems.push(`exit=${result.status}`)
    if (result.checks.some(c => !c.ok)) problems.push(`failing checks: ${result.checks.filter(c => !c.ok).map(c => c.label).join(', ')}`)
    if (!sameSet(labels, sample.checks) || labels.length !== sample.checks.length) {
      const missing = sample.checks.filter(c => !labels.includes(c))
      const unexpected = labels.filter(c => !sample.checks.includes(c))
      if (missing.length) problems.push(`missing checks: ${missing.join(', ')}`)
      if (unexpected.length) problems.push(`unexpected checks: ${unexpected.join(', ')}`)
      if (!missing.length && !unexpected.length) problems.push(`duplicate checks: ${labels.join(', ')}`)
    }
    if (sample.route) {
      const routeLine = result.output.split(/\r?\n/).find(l => l.startsWith('verify: route '))
      if (routeLine !== `verify: route ${sample.route}`) problems.push(`route line mismatch: ${JSON.stringify(routeLine ?? null)}`)
    }
    if (sample.docsOnly && !result.output.includes('no C# project affected')) {
      problems.push('docs-only sample did not short-circuit to "no C# project affected"')
    }
    if (problems.length > 0) failures.push({ sample: sample.id, script, problems, output: result.output })
    const verdict = problems.length === 0 ? 'ok' : 'FAIL'
    console.log(`route ${verdict.padEnd(4)} [${sample.id}] ${script} checks=[${labels.join(' | ')}]`)
  }
  const psResult = perSample.get(sample.id).ps
  const mjsResult = perSample.get(sample.id).mjs
  if (psResult && mjsResult) {
    const psLabels = psResult.checks.map(c => c.label).sort()
    const mjsLabels = mjsResult.checks.map(c => c.label).sort()
    if (!sameSet(psLabels, mjsLabels)) {
      failures.push({ sample: sample.id, script: 'parity', problems: [`ps=[${psLabels.join(', ')}] mjs=[${mjsLabels.join(', ')}]`], output: '' })
      console.log(`route FAIL [${sample.id}] ps/mjs check sets differ`)
    }
  }
}

if (failures.length > 0) {
  console.error('\nRoute verification FAILED:')
  for (const f of failures) {
    console.error(`- [${f.sample}] ${f.script}: ${f.problems.join('; ')}`)
    if (f.output) {
      for (const line of f.output.split(/\r?\n/).filter(Boolean).slice(-20)) console.error(`    ${line}`)
    }
  }
  process.exit(1)
}
console.log(`\nRoute verification PASSED (${samples.length} samples, script=${opts.script}, logs=${opts.out})`)
