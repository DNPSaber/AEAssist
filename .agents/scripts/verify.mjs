#!/usr/bin/env node
// 跨平台版 verify.ps1：按 git 改动推断最小构建/测试集合，完整日志落 artifacts/agent-logs/，屏幕仅输出摘要。
import { execFileSync, spawnSync } from 'node:child_process'
import { existsSync, mkdirSync, readdirSync, readFileSync, statSync, writeFileSync } from 'node:fs'
import { basename, dirname, extname, join, relative, resolve, sep } from 'node:path'
import { fileURLToPath } from 'node:url'

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '../..')
const LOG_DIR = join(ROOT, 'artifacts', 'agent-logs')

const TEST_PROJECTS = {
  host: join(ROOT, 'test', 'AEAssist4.CombatRoutine.Tests', 'AEAssist4.CombatRoutine.Tests.csproj'),
  native: join(ROOT, 'test', 'AEAssist4.NativeLayout.Tests', 'AEAssist4.NativeLayout.Tests.csproj'),
  acr: join(ROOT, 'acr', 'test', 'AEAssist4.CombatRoutine.AcrTests', 'AEAssist4.CombatRoutine.AcrTests.csproj'),
}

const GLOBAL_PATTERN = /(^|\/)(Directory\.Build\.(props|targets)|Directory\.Packages\.props|\.editorconfig|global\.json|NuGet\.config)$/i
const CODE_EXT_PATTERN = /\.(cs|csproj|props|targets|json|resx|xaml)$/i
const UI_COPY_PATTERN = /^(src\/AEAssist4\/Config\/loc\/.*\.json|acr\/src\/[^/]+\/loc\/.*\.json|templates\/.*\/loc\/.*\.json|tools\/check-ui-copy(\.test)?\.mjs)$/

function printHelp() {
  console.log(`Usage: node .agents/scripts/verify.mjs [options]

Options:
  --scope <auto|host|acr|all>  Verification scope (default: auto)
  --project <path>             Target project directory or .csproj (repeatable)
  --class <filter>             xUnit -class filter
  --method <filter>            xUnit -method filter
  --config <Debug|Release>     Build configuration (default: Debug)
  --no-test                    Build only, skip running tests
  --fast                       Skip [Trait("suite","slow")] tests
  --all-tests                  Disable single-job test narrowing
  --shards <n>                 Parallel test shards passed to run-tests.mjs (0 = auto)
  --max-lines <n>              Max error lines printed per failure (default: 25)
  -h, --help                   Show this help message`)
}

function parseArgs(argv) {
  const opts = {
    scope: 'auto',
    projects: [],
    classFilter: '',
    methodFilter: '',
    config: 'Debug',
    noTest: false,
    fast: false,
    allTests: false,
    shards: 0,
    maxLines: 25,
    help: false,
  }
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i]
    switch (arg) {
      case '--scope':
        opts.scope = String(argv[++i] ?? '').trim().toLowerCase()
        break
      case '--project':
        opts.projects.push(String(argv[++i] ?? ''))
        break
      case '--class':
        opts.classFilter = String(argv[++i] ?? '')
        break
      case '--method':
        opts.methodFilter = String(argv[++i] ?? '')
        break
      case '--config':
        opts.config = String(argv[++i] ?? '')
        break
      case '--no-test':
        opts.noTest = true
        break
      case '--fast':
        opts.fast = true
        break
      case '--all-tests':
        opts.allTests = true
        break
      case '--shards':
        opts.shards = Number(argv[++i] ?? 0)
        break
      case '--max-lines':
        opts.maxLines = Number(argv[++i] ?? 25)
        break
      case '-h':
      case '--help':
        opts.help = true
        break
      default:
        throw new Error(`Unknown option: ${arg}`)
    }
  }
  if (!['auto', 'host', 'acr', 'all'].includes(opts.scope)) {
    throw new Error(`Invalid --scope "${opts.scope}". Expected auto|host|acr|all.`)
  }
  if (opts.config !== 'Debug' && opts.config !== 'Release') {
    throw new Error(`Invalid --config "${opts.config}". Expected Debug|Release.`)
  }
  if (!Number.isInteger(opts.shards) || opts.shards < 0) {
    throw new Error('--shards must be a non-negative integer.')
  }
  if (!Number.isInteger(opts.maxLines) || opts.maxLines <= 0) {
    throw new Error('--max-lines must be a positive integer.')
  }
  return opts
}

function toRel(absPath) {
  return relative(ROOT, absPath).split(sep).join('/')
}

function normKey(absPath) {
  return process.platform === 'win32' ? absPath.toLowerCase() : absPath
}

function timestamp() {
  const d = new Date()
  const p = n => String(n).padStart(2, '0')
  return `${d.getFullYear()}${p(d.getMonth() + 1)}${p(d.getDate())}-${p(d.getHours())}${p(d.getMinutes())}${p(d.getSeconds())}`
}

function gitLines(args) {
  try {
    const out = execFileSync('git', args, {
      cwd: ROOT,
      encoding: 'utf8',
      stdio: ['ignore', 'pipe', 'pipe'],
    }).trim()
    return out ? out.split(/\r?\n/).filter(Boolean) : []
  } catch {
    return []
  }
}

function loadProjectGraph() {
  const listed = new Set([
    ...gitLines(['ls-files', '*.csproj']),
    ...gitLines(['ls-files', '--others', '--exclude-standard', '--', '*.csproj']),
  ])
  const allProj = [...listed]
    .map(p => resolve(ROOT, p))
    .filter(p => existsSync(p))
    .sort()

  const refs = new Map()
  const projRegex = /<ProjectReference\b[^>]*\bInclude\s*=\s*"([^"]+)"/gi
  for (const proj of allProj) {
    const xml = readFileSync(proj, 'utf8')
    const dir = dirname(proj)
    const edges = []
    for (const match of xml.matchAll(projRegex)) {
      const normalized = match[1].replaceAll('\\', '/')
      edges.push(resolve(dir, normalized))
    }
    refs.set(normKey(proj), edges)
  }

  function closure(startProj) {
    const seen = new Set()
    const stack = [resolve(startProj)]
    while (stack.length > 0) {
      const curr = stack.pop()
      const key = normKey(curr)
      if (seen.has(key)) continue
      seen.add(key)
      for (const next of refs.get(key) ?? []) {
        stack.push(next)
      }
    }
    return seen
  }

  return { allProj, closure }
}

function owningProject(relFile) {
  let dir = dirname(resolve(ROOT, relFile))
  while (dir.length >= ROOT.length) {
    if (existsSync(dir) && statSync(dir).isDirectory()) {
      const csproj = readdirSync(dir).find(name => name.endsWith('.csproj'))
      if (csproj) return join(dir, csproj)
    }
    if (dir === ROOT) break
    const parent = dirname(dir)
    if (parent === dir) break
    dir = parent
  }
  return null
}

function resolveProjectArg(input) {
  const abs = resolve(ROOT, input)
  if (!existsSync(abs)) {
    throw new Error(`Project path not found: ${input}`)
  }
  if (statSync(abs).isDirectory()) {
    const csproj = readdirSync(abs).find(name => name.endsWith('.csproj'))
    if (!csproj) throw new Error(`No .csproj found in directory: ${input}`)
    return join(abs, csproj)
  }
  return abs
}

function runDotnet(args) {
  const res = spawnSync('dotnet', args, {
    cwd: ROOT,
    encoding: 'utf8',
    stdio: 'pipe',
    maxBuffer: 64 * 1024 * 1024,
  })
  const combined = `${res.stdout ?? ''}\n${res.stderr ?? ''}`
  return { status: res.status ?? 1, lines: combined.split(/\r?\n/).filter(Boolean), raw: combined }
}

function main() {
  const startAll = Date.now()
  const opts = parseArgs(process.argv.slice(2))
  if (opts.help) {
    printHelp()
    return
  }

  if (process.platform !== 'win32' && !process.env.DALAMUD_HOME) {
    const cachedDll = join(ROOT, 'artifacts', 'dalamud-dev', 'Dalamud.dll')
    if (!existsSync(cachedDll)) {
      console.error('Missing Dalamud dev assemblies at artifacts/dalamud-dev/.')
      console.error('Run: node tools/setup-dalamud-dev.mjs [--region cn|global]')
      process.exitCode = 1
      return
    }
  }

  mkdirSync(LOG_DIR, { recursive: true })
  const stamp = timestamp()
  const { allProj, closure } = loadProjectGraph()
  const closures = {
    host: closure(TEST_PROJECTS.host),
    acr: closure(TEST_PROJECTS.acr),
  }

  const changedProjMap = new Map()
  const changedFiles = []
  let isGlobal = false

  if (opts.projects.length > 0) {
    for (const p of opts.projects) {
      const resolved = resolveProjectArg(p)
      changedProjMap.set(normKey(resolved), resolved)
    }
  } else if (opts.scope === 'auto') {
    const files = [...new Set([
      ...gitLines(['diff', '--name-only', 'HEAD']),
      ...gitLines(['ls-files', '--others', '--exclude-standard']),
    ])].sort()
    changedFiles.push(...files)
    for (const f of files) {
      if (GLOBAL_PATTERN.test(f) || f.startsWith('src/AEAssist4.Analyzers/')) {
        isGlobal = true
        continue
      }
      if (!CODE_EXT_PATTERN.test(f)) continue
      const owner = owningProject(f)
      if (owner) changedProjMap.set(normKey(owner), owner)
    }
  }

  const changedProj = [...changedProjMap.values()]
  const runTests = []
  const addTest = key => {
    if (!runTests.includes(key)) runTests.push(key)
  }

  if (isGlobal || opts.scope === 'all') {
    addTest('host')
    addTest('native')
    addTest('acr')
  } else if (opts.scope === 'host') {
    addTest('host')
    if (!opts.classFilter && !opts.methodFilter) addTest('native')
  } else if (opts.scope === 'acr') {
    addTest('acr')
  } else {
    for (const key of ['host', 'native', 'acr']) {
      for (const proj of changedProj) {
        if (closures[key].has(normKey(proj))) {
          addTest(key)
          break
        }
      }
    }
  }

  const knownJobs = new Map()
  for (const proj of allProj) {
    const m = toRel(proj).match(/^acr\/src\/AEAssist\.ACR\.([A-Za-z]+)AI\//)
    if (m) knownJobs.set(m[1].toLowerCase(), m[1])
  }

  let jobHint = null
  let hostOnlyJobs = false
  if (!opts.allTests && !opts.classFilter && !isGlobal && changedProj.length > 0) {
    const jobs = new Map()
    let scoped = true
    let jobsProj = false
    let acrTestsProj = false
    let otherHostProj = false

    for (const proj of changedProj) {
      const rel = toRel(proj)
      const acrMatch = rel.match(/^acr\/src\/AEAssist\.ACR\.([A-Za-z]+)AI[/.]/)
      if (acrMatch) {
        jobs.set(acrMatch[1].toLowerCase(), acrMatch[1])
      } else if (rel === 'src/AEAssist4.Jobs/AEAssist4.Jobs.csproj') {
        jobsProj = true
      } else if (rel === 'acr/test/AEAssist4.CombatRoutine.AcrTests/AEAssist4.CombatRoutine.AcrTests.csproj') {
        acrTestsProj = true
      } else {
        scoped = false
        if (closures.host.has(normKey(proj))) otherHostProj = true
        break
      }
    }

    if (scoped && jobsProj) {
      const jobFiles = changedFiles.filter(f => f.startsWith('src/AEAssist4.Jobs/') && CODE_EXT_PATTERN.test(f))
      if (jobFiles.length === 0) scoped = false
      for (const f of jobFiles) {
        const m = f.match(/^src\/AEAssist4\.Jobs\/([A-Za-z]+)\//)
        if (m && knownJobs.has(m[1].toLowerCase())) {
          const name = knownJobs.get(m[1].toLowerCase())
          jobs.set(name.toLowerCase(), name)
        } else {
          scoped = false
          break
        }
      }
    }

    if (scoped && acrTestsProj) {
      const acrTestFiles = changedFiles.filter(
        f => f.startsWith('acr/test/AEAssist4.CombatRoutine.AcrTests/') && CODE_EXT_PATTERN.test(f),
      )
      if (acrTestFiles.length === 0) scoped = false
      for (const f of acrTestFiles) {
        const m1 = f.match(
          /^acr\/test\/AEAssist4\.CombatRoutine\.AcrTests\/(?:([A-Za-z]+)\/)?([A-Za-z]+)(?:CombatRun|StrategyBenchmark|PriorityRule|ControlAndDefensive|TimelineIntegration)[^/]*Tests(?:\.[^/]+)?\.cs$/,
        )
        const m2 = f.match(/^acr\/test\/AEAssist4\.CombatRoutine\.AcrTests\/(?:.+\/)?([^/]*Tests(?:\.[^/]+)?\.cs)$/)
        if (m1 && knownJobs.has(m1[2].toLowerCase())) {
          const name = knownJobs.get(m1[2].toLowerCase())
          jobs.set(name.toLowerCase(), name)
        } else if (m2) {
          const fname = m2[1].toLowerCase()
          const matched = [...knownJobs.entries()].filter(([k]) => fname.includes(k))
          if (matched.length === 1) {
            jobs.set(matched[0][0], matched[0][1])
          } else {
            scoped = false
            break
          }
        } else {
          scoped = false
          break
        }
      }
    }

    if (scoped && jobs.size === 1) {
      jobHint = [...jobs.values()][0]
      hostOnlyJobs = jobsProj && !otherHostProj
    }
  }

  const buildList = []
  const buildSet = new Set()
  const addBuild = proj => {
    const key = normKey(proj)
    if (!buildSet.has(key)) {
      buildSet.add(key)
      buildList.push(proj)
    }
  }

  if (opts.noTest && changedProj.length > 0 && !isGlobal && opts.scope === 'auto') {
    for (const p of changedProj) addBuild(p)
    runTests.length = 0
  }
  for (const key of runTests) addBuild(TEST_PROJECTS[key])
  for (const proj of changedProj) {
    const covered = runTests.some(key => closures[key].has(normKey(proj)))
    if (!covered) addBuild(proj)
  }

  const runUiCopy = opts.scope === 'all' || changedFiles.some(f => UI_COPY_PATTERN.test(f))
  if (runUiCopy) {
    const res = spawnSync(process.execPath, [join(ROOT, 'tools', 'check-ui-copy.mjs')], {
      cwd: ROOT,
      encoding: 'utf8',
      stdio: 'pipe',
    })
    const lines = `${res.stdout ?? ''}\n${res.stderr ?? ''}`.split(/\r?\n/).filter(Boolean)
    if (res.status !== 0) {
      for (const l of lines.slice(0, opts.maxLines)) console.log(l)
      process.exitCode = res.status ?? 1
      return
    }
    if (lines.length > 0) console.log(lines[lines.length - 1])
  }

  if (buildList.length === 0) {
    console.log('verify: no C# project affected by current changes (docs/config only). Nothing to build.')
    console.log('hint : --scope host|acr|all or --project <dir> to force.')
    return
  }

  console.log(
    `verify: config=${opts.config} build=[${buildList.map(p => basename(p, extname(p))).join(', ')}] test=[${opts.noTest ? 'skipped' : runTests.join(', ')}]`,
  )

  const needsRestore = isGlobal || changedFiles.some(f => /(\.csproj|Directory\.Build\.(props|targets)|Directory\.Packages\.props|global\.json|NuGet\.config)$/i.test(f))
  let failed = false

  for (const proj of buildList) {
    const name = basename(proj, extname(proj))
    const logPath = join(LOG_DIR, `${stamp}-build-${name}.log`)
    const sw = Date.now()
    const baseArgs = [
      'build',
      proj,
      '-c',
      opts.config,
      '-p:Platform=x64',
      '-nologo',
      '-v:q',
      '-clp:NoSummary',
      `-flp:logfile=${logPath};verbosity=normal`,
    ]
    const assetsPath = join(dirname(proj), 'obj', 'project.assets.json')
    const useNoRestore = !needsRestore && existsSync(assetsPath)
    let res = runDotnet(useNoRestore ? [...baseArgs, '--no-restore'] : baseArgs)
    if (res.status !== 0 && useNoRestore && res.raw.includes('NETSDK1004')) {
      console.log(`note : ${name} assets missing/stale (NETSDK1004), retrying with restore`)
      res = runDotnet(baseArgs)
    }
    const elapsed = Math.round((Date.now() - sw) / 1000)
    const errs = [...new Set(
      res.lines
        .filter(l => l.includes(': error '))
        .map(l => l.replace(/\s+\[[^\]]+\.csproj[^\]]*\]$/, '').trim()),
    )].sort()
    const ok = res.status === 0
    console.log(`build ${name.padEnd(48)} ${ok ? 'ok  ' : 'FAIL'} ${String(elapsed).padStart(4)}s${errs.length ? `  errors=${errs.length}` : ''}`)
    if (!ok) {
      failed = true
      const rootPrefix = `${ROOT}${sep}`
      for (const e of errs.slice(0, opts.maxLines)) {
        console.log(`  ${e.replaceAll(rootPrefix, '')}`)
      }
      if (errs.length > opts.maxLines) console.log(`  ... ${errs.length - opts.maxLines} more`)
      if (errs.length === 0) {
        for (const l of res.lines.slice(-10)) console.log(`  ${l}`)
      }
      console.log(`  log: ${toRel(logPath)}`)
      break
    }
  }

  if (failed || opts.noTest || runTests.length === 0) {
    const totalSec = Math.round((Date.now() - startAll) / 1000)
    console.log(`verify: ${failed ? 'BUILD FAILED' : 'build ok'} in ${totalSec}s`)
    process.exitCode = failed ? 1 : 0
    return
  }

  const runTestsScript = join(ROOT, '.agents', 'scripts', 'run-tests.mjs')
  for (const key of runTests) {
    const proj = TEST_PROJECTS[key]
    const name = basename(proj, extname(proj))
    const dll = join(dirname(proj), 'bin', 'x64', opts.config, `${name}.dll`)
    const logPath = join(LOG_DIR, `${stamp}-test-${name}.log`)
    const runnerArgs = [runTestsScript, '--dll', dll, '--max-failures', String(opts.maxLines)]

    if (opts.shards > 0) runnerArgs.push('--shards', String(opts.shards))
    if (opts.config === 'Release') runnerArgs.push('--no-timing-update')

    if (opts.methodFilter) {
      runnerArgs.push('--method', opts.methodFilter)
    } else if (opts.classFilter) {
      for (const c of opts.classFilter.split(',').map(s => s.trim()).filter(Boolean)) {
        runnerArgs.push('--class', c)
      }
    } else if (key === 'host' && hostOnlyJobs && jobHint) {
      const hostJobClasses = [
        '*JobCatalogTests',
        '*JobFactsBoundaryTests',
        '*JobGaugeMappingTests',
        '*JobSimulationHooksTests',
        '*GameFactsSnapshotTests',
      ]
      for (const c of hostJobClasses) runnerArgs.push('--class', c)
      console.log(`note : narrowed host suite to ${hostJobClasses.join(',')} (only src/AEAssist4.Jobs/${jobHint}/ changed; --all-tests to override)`)
    } else if (key === 'acr' && jobHint) {
      runnerArgs.push('--class', `*${jobHint}*`)
      console.log(`note : narrowed ACR suite to *${jobHint}* (only that job changed; --all-tests to override)`)
    }

    if (opts.fast) runnerArgs.push('--trait-not', 'suite=slow')

    const sw = Date.now()
    const nodeRes = spawnSync(process.execPath, runnerArgs, {
      cwd: ROOT,
      encoding: 'utf8',
      stdio: 'pipe',
      maxBuffer: 64 * 1024 * 1024,
    })
    const combined = `${nodeRes.stdout ?? ''}\n${nodeRes.stderr ?? ''}`
    const lines = combined.split(/\r?\n/).filter(Boolean)
    const status = nodeRes.status ?? 1
    const elapsed = Math.round((Date.now() - sw) / 1000)
    writeFileSync(logPath, combined, 'utf8')

    const summaryLine = [...lines].reverse().find(l => l.startsWith('test  '))
    const retryLines = lines.filter(l => l.includes('isolated retry:'))
    const ok = status === 0
    if (summaryLine) {
      console.log(summaryLine)
    } else {
      console.log(`test  ${name.padEnd(48)} ${ok ? 'ok  ' : 'FAIL'} ${String(elapsed).padStart(4)}s  exit=${status}`)
    }
    for (const rl of retryLines) console.log(rl)
    if (!ok) {
      failed = true
      const detailLines = lines.filter(l => !l.startsWith('test  ') && !l.includes('isolated retry:'))
      for (const d of detailLines.slice(0, opts.maxLines)) console.log(`  ${d.trimEnd()}`)
      if (detailLines.length > opts.maxLines) console.log(`  ... ${detailLines.length - opts.maxLines} more`)
      console.log(`  log: ${toRel(logPath)}`)
    }
  }

  const totalSec = Math.round((Date.now() - startAll) / 1000)
  console.log(`verify: ${failed ? 'FAILED' : 'all green'} in ${totalSec}s`)
  process.exitCode = failed ? 1 : 0
}

try {
  main()
} catch (err) {
  console.error(err.message)
  process.exitCode = 1
}
