#!/usr/bin/env node
// 跨平台版 run-tests.ps1：按历史耗时分片并行运行 xUnit v3 in-process runner，汇总 XML 报告并隔离重试偶发失败。
import { spawn } from 'node:child_process'
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { availableParallelism } from 'node:os'
import { basename, dirname, extname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '../..')

function printHelp() {
  console.log(`Usage: node .agents/scripts/run-tests.mjs --dll <path> [options]

Options:
  --dll <path>               Path to xUnit v3 test assembly .dll (required)
  --shards <n>               Number of parallel shards (0 = auto, min 2, max 8)
  --class <filter>           Class filter (repeatable or comma-separated; single process)
  --method <filter>          Method filter (single process; overrides --class)
  --trait <k=v>              Include trait filter (repeatable)
  --trait-not <k=v>          Exclude trait filter (repeatable)
  --log-dir <dir>            Directory for logs and XML reports (default: artifacts/test-runs)
  --timings-path <path>      Path to timings JSON cache (default: <log-dir>/<asm>.timings.json)
  --no-shard                 Disable sharding and run in a single process
  --min-shard-seconds <n>    Skip sharding when estimated total is below <n>s (default: 20)
  --no-timing-update         Do not overwrite timings cache after run
  --max-failures <n>         Max failure lines printed per shard (default: 20)
  --max-threads <n>          Pass -maxThreads <n> to xUnit v3 runner when > 0
  -h, --help                 Show this help message`)
}

function parseNonNegInt(raw, flag) {
  const value = Number(raw)
  if (!Number.isInteger(value) || value < 0) {
    throw new Error(`${flag} must be a non-negative integer.`)
  }
  return value
}

function parsePosInt(raw, flag) {
  const value = Number(raw)
  if (!Number.isInteger(value) || value <= 0) {
    throw new Error(`${flag} must be a positive integer.`)
  }
  return value
}

function parseArgs(argv) {
  const opts = {
    dll: '',
    shards: 0,
    classes: [],
    method: '',
    traits: [],
    traitsNot: [],
    logDir: 'artifacts/test-runs',
    timingsPath: '',
    noShard: false,
    minShardSeconds: 20,
    noTimingUpdate: false,
    maxFailures: 20,
    maxThreads: 0,
    help: false,
  }
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i]
    switch (arg) {
      case '--dll':
        opts.dll = String(argv[++i] ?? '').trim()
        break
      case '--shards':
        opts.shards = parseNonNegInt(argv[++i], '--shards')
        break
      case '--class':
        for (const item of String(argv[++i] ?? '').split(',')) {
          const trimmed = item.trim()
          if (trimmed) opts.classes.push(trimmed)
        }
        break
      case '--method':
        opts.method = String(argv[++i] ?? '').trim()
        break
      case '--trait': {
        const t = String(argv[++i] ?? '').trim()
        if (t) opts.traits.push(t)
        break
      }
      case '--trait-not': {
        const t = String(argv[++i] ?? '').trim()
        if (t) opts.traitsNot.push(t)
        break
      }
      case '--log-dir':
        opts.logDir = String(argv[++i] ?? '').trim()
        break
      case '--timings-path':
        opts.timingsPath = String(argv[++i] ?? '').trim()
        break
      case '--no-shard':
        opts.noShard = true
        break
      case '--min-shard-seconds':
        opts.minShardSeconds = parseNonNegInt(argv[++i], '--min-shard-seconds')
        break
      case '--no-timing-update':
        opts.noTimingUpdate = true
        break
      case '--max-failures':
        opts.maxFailures = parsePosInt(argv[++i], '--max-failures')
        break
      case '--max-threads':
        opts.maxThreads = parseNonNegInt(argv[++i], '--max-threads')
        break
      case '-h':
      case '--help':
        opts.help = true
        break
      default:
        throw new Error(`Unknown option: ${arg}`)
    }
  }
  if (!opts.help) {
    if (!opts.dll) throw new Error('--dll is required.')
    opts.dll = resolve(ROOT, opts.dll)
    if (!existsSync(opts.dll)) throw new Error(`Test assembly not found: ${opts.dll}`)
    opts.logDir = resolve(ROOT, opts.logDir)
  }
  return opts
}

function decodeXmlEntities(text) {
  return text
    .replaceAll('&lt;', '<')
    .replaceAll('&gt;', '>')
    .replaceAll('&quot;', '"')
    .replaceAll('&apos;', "'")
    .replaceAll('&amp;', '&')
}

function parseAttributes(attrText) {
  const attrs = Object.create(null)
  const attrRegex = /([A-Za-z_][\w:.-]*)\s*=\s*(?:"([^"]*)"|'([^']*)')/g
  for (const m of attrText.matchAll(attrRegex)) {
    attrs[m[1]] = decodeXmlEntities(m[2] ?? m[3] ?? '')
  }
  return attrs
}

// 解析 xUnit v3 XML 报告中的 <test> 元素；先剥离 CDATA，避免失败信息或跳过原因干扰属性提取。
function parseXunitXml(xmlPath) {
  if (!existsSync(xmlPath)) return null
  try {
    const raw = readFileSync(xmlPath, 'utf8')
    const stripped = raw.replace(/<!\[CDATA\[[\s\S]*?\]\]>/g, '')
    const tests = []
    const tagRegex = /<test\b([^>]*?)\/?>/g
    for (const m of stripped.matchAll(tagRegex)) {
      const attrs = parseAttributes(m[1])
      const time = Number.parseFloat(attrs.time ?? '0')
      tests.push({
        name: attrs.name ?? '',
        type: attrs.type ?? '',
        method: attrs.method ?? '',
        result: attrs.result ?? '',
        time: Number.isFinite(time) ? time : 0,
      })
    }
    return tests
  } catch {
    return null
  }
}

function isFailResult(result) {
  return result === 'Fail' || result === 'Failed'
}

function isSkipResult(result) {
  return result === 'Skip' || result === 'Skipped'
}

function splitLines(text) {
  return text.split(/\r?\n/).filter(Boolean)
}

function makeStamp() {
  const d = new Date()
  const p = n => String(n).padStart(2, '0')
  return `${p(d.getHours())}${p(d.getMinutes())}${p(d.getSeconds())}`
}

function runRunner(dll, argv) {
  return new Promise(resolveRun => {
    const proc = spawn('dotnet', [dll, ...argv], {
      cwd: ROOT,
      stdio: ['ignore', 'pipe', 'pipe'],
    })
    let stdout = ''
    let stderr = ''
    let settled = false
    const finish = (exitCode, error) => {
      if (settled) return
      settled = true
      if (error) stderr += `\n${error.message}`
      const combined = `${stdout}\n${stderr}`
      resolveRun({
        exitCode: exitCode ?? 1,
        stdout,
        stderr,
        combined,
        lines: splitLines(combined),
      })
    }
    proc.stdout.setEncoding('utf8')
    proc.stderr.setEncoding('utf8')
    proc.stdout.on('data', chunk => { stdout += chunk })
    proc.stderr.on('data', chunk => { stderr += chunk })
    proc.on('error', err => finish(1, err))
    proc.on('close', code => finish(code))
  })
}

function showFailures(lines, maxFailures, extraLogs = []) {
  const fails = [...new Set(lines.filter(l => l.includes('[FAIL]')).map(l => l.trim()))].sort()
  for (const f of fails.slice(0, maxFailures)) console.log(`  ${f}`)
  if (fails.length > maxFailures) console.log(`  ... ${fails.length - maxFailures} more`)
  if (fails.length === 0) {
    const fallback = lines.filter(l => /error CS|Unhandled|Exception/.test(l)).slice(-10)
    for (const l of fallback) console.log(`  ${l}`)
  }
  for (const logPath of extraLogs) {
    if (!existsSync(logPath)) continue
    const tail = splitLines(readFileSync(logPath, 'utf8'))
      .slice(-40)
      .filter(l => /\[FAIL\]|Exception|error|Assert/.test(l))
      .slice(0, 10)
    if (tail.length > 0) {
      console.log(`  -- ${basename(logPath)} --`)
      for (const l of tail) console.log(`  ${l}`)
    }
  }
}

function packBins(items, count) {
  const sorted = [...items].sort((a, b) => b.load - a.load)
  const bins = Array.from({ length: count }, () => ({ units: [], load: 0 }))
  for (const item of sorted) {
    let minIdx = 0
    for (let i = 1; i < bins.length; i++) {
      if (bins[i].load < bins[minIdx].load) minIdx = i
    }
    bins[minIdx].units.push(...item.units)
    bins[minIdx].load += item.load
  }
  return bins.filter(b => b.units.length > 0)
}

function loadTimings(timingsPath) {
  const classLoad = new Map()
  const methodLoad = new Map()
  const derivedClassLoad = new Map()
  let rawObj = null
  if (!existsSync(timingsPath)) {
    return { cached: false, rawObj, classLoad, methodLoad }
  }
  try {
    rawObj = JSON.parse(readFileSync(timingsPath, 'utf8'))
    if (!rawObj || typeof rawObj !== 'object') {
      return { cached: false, rawObj: null, classLoad, methodLoad }
    }
    for (const [key, val] of Object.entries(rawObj)) {
      if (!val || typeof val !== 'object') continue
      const t = Number(val.time ?? 0)
      const time = Number.isFinite(t) ? t : 0
      const c = String(val.class ?? '')
      const m = String(val.method ?? '')
      if (!m) {
        const cls = c || key
        if (cls) classLoad.set(cls, (classLoad.get(cls) ?? 0) + time)
      } else {
        methodLoad.set(m, (methodLoad.get(m) ?? 0) + time)
        // 仅在缺少类级汇总时，从方法全名推导类耗时，兼容旧缓存里被截断的 class 字段。
        const idx = m.lastIndexOf('.')
        const derivedCls = idx > 0 ? m.slice(0, idx) : c
        if (derivedCls) derivedClassLoad.set(derivedCls, (derivedClassLoad.get(derivedCls) ?? 0) + time)
      }
    }
    for (const [dc, dt] of derivedClassLoad.entries()) {
      if (!classLoad.has(dc)) classLoad.set(dc, dt)
    }
    return { cached: true, rawObj, classLoad, methodLoad }
  } catch {
    return { cached: false, rawObj: null, classLoad, methodLoad }
  }
}

function writeTimings(timingsPath, newTimings, prevCache, traitFiltered) {
  try {
    const byClass = new Map()
    const byMethod = new Map()
    const methodClass = new Map()
    for (const e of newTimings.values()) {
      if (e.class) byClass.set(e.class, (byClass.get(e.class) ?? 0) + e.time)
      if (e.method) {
        byMethod.set(e.method, (byMethod.get(e.method) ?? 0) + e.time)
        if (e.class) methodClass.set(e.method, e.class)
      }
    }

    const out = {}
    // 带 trait 过滤（如 --trait-not suite=slow）时保留未跑到的历史耗时，避免覆盖慢用例数据。
    if (traitFiltered && prevCache.cached && prevCache.rawObj) {
      for (const [key, val] of Object.entries(prevCache.rawObj)) {
        if (!val || typeof val !== 'object') continue
        const t = Number(val.time ?? 0)
        const time = Number.isFinite(t) ? t : 0
        const m = String(val.method ?? '')
        if (!m) {
          const c = val.class ? String(val.class) : key
          if (c && !byClass.has(c)) out[c] = { class: c, method: '', name: c, time }
        } else if (!byMethod.has(m)) {
          const idx = m.lastIndexOf('.')
          const cls = idx > 0 ? m.slice(0, idx) : String(val.class ?? '')
          out[m] = { class: cls, method: m, name: m, time }
        }
      }
    }

    for (const [c, time] of byClass.entries()) {
      out[c] = { class: c, method: '', name: c, time }
    }
    for (const [m, time] of byMethod.entries()) {
      const idx = m.lastIndexOf('.')
      const cls = methodClass.get(m) ?? (idx > 0 ? m.slice(0, idx) : m)
      out[m] = { class: cls, method: m, name: m, time }
    }

    writeFileSync(timingsPath, `${JSON.stringify(out, null, 2)}\n`, 'utf8')
  } catch (err) {
    console.warn(`Warning: Failed to write timings cache '${timingsPath}': ${err.message}`)
  }
}

function appendTraitArgs(argv, opts) {
  for (const t of opts.traits) argv.push('-trait', t)
  for (const t of opts.traitsNot) argv.push('-trait-', t)
}

async function runTargeted(opts, asm, runDir) {
  const xmlPath = join(runDir, 'single.xml')
  const logPath = join(runDir, 'single.log')
  const argv = ['-noColor', '-xml', xmlPath]
  if (opts.method) {
    if (opts.classes.length > 0) {
      console.warn('Warning: Both --class and --method specified; xUnit filters intersect unexpectedly, using --method only.')
    }
    argv.push('-method', opts.method)
  } else {
    for (const c of opts.classes) argv.push('-class', c)
  }
  appendTraitArgs(argv, opts)
  if (opts.maxThreads > 0) argv.push('-maxThreads', String(opts.maxThreads))

  const start = Date.now()
  const res = await runRunner(opts.dll, argv)
  const secs = Math.round((Date.now() - start) / 1000)
  writeFileSync(logPath, res.lines.join('\n'), 'utf8')

  if (res.exitCode !== 0) {
    showFailures(res.lines, opts.maxFailures)
  }

  const parsed = parseXunitXml(xmlPath)
  let summary = ''
  if (parsed !== null) {
    const total = parsed.length
    const failed = parsed.filter(t => isFailResult(t.result)).length
    const skipped = parsed.filter(t => isSkipResult(t.result)).length
    summary = `Total: ${total}, Failed: ${failed}, Skipped: ${skipped}`
  } else {
    const fallback = [...res.lines].reverse().find(l => /\bTotal:\s+\d+/.test(l))
    summary = fallback ? fallback.trim() : `exit=${res.exitCode}`
  }

  const ok = res.exitCode === 0
  console.log(`test  ${asm}  ${ok ? 'ok' : 'FAILED'}  ${secs}s  ${summary}`)
  process.exitCode = res.exitCode
}

async function main() {
  const opts = parseArgs(process.argv.slice(2))
  if (opts.help) {
    printHelp()
    return
  }

  const asm = basename(opts.dll, extname(opts.dll))
  mkdirSync(opts.logDir, { recursive: true })
  const timingsPath = opts.timingsPath ? resolve(ROOT, opts.timingsPath) : join(opts.logDir, `${asm}.timings.json`)
  const runDir = join(opts.logDir, `${asm}-${makeStamp()}`)
  mkdirSync(runDir, { recursive: true })

  if (opts.classes.length > 0 || opts.method || opts.noShard) {
    await runTargeted(opts, asm, runDir)
    return
  }

  const prevCache = loadTimings(timingsPath)
  const cpu = availableParallelism()
  let n = opts.shards > 0 ? opts.shards : Math.min(8, Math.max(2, cpu))

  const listArgs = ['-list', 'classes', '-noColor']
  appendTraitArgs(listArgs, opts)
  const listRes = await runRunner(opts.dll, listArgs)
  if (listRes.exitCode !== 0 && listRes.stderr.trim()) {
    console.warn(`Warning: -list classes stderr: ${listRes.stderr.trim()}`)
  }

  const classes = []
  for (const line of splitLines(listRes.stdout)) {
    if (/^(test|Total|  )/.test(line)) continue
    const t = line.trim()
    if (/^(class|Class)$/.test(t)) continue
    if (/^[A-Za-z_][\w.+]*$/.test(t)) classes.push(t)
  }
  if (classes.length === 0) {
    console.log(`test  ${asm}  no test classes found`)
    process.exitCode = 1
    return
  }

  let totalEst = 0
  for (const c of classes) {
    totalEst += prevCache.classLoad.get(c) ?? 0.5
  }
  if (totalEst < opts.minShardSeconds) n = 1
  const target = Math.max(2, totalEst / n)

  const pool = []
  const dedicated = []
  for (const c of classes) {
    const load = prevCache.classLoad.get(c) ?? 0.5
    const prefix = `${c}.`
    const cachedMethods = [...prevCache.methodLoad.keys()].filter(m => m.startsWith(prefix))
    if (n > 1 && load > Math.max(0.85 * target, 8) && cachedMethods.length >= 4) {
      dedicated.push({ load, name: c, units: [{ kind: 'class', name: c }] })
    } else {
      pool.push({ load, units: [{ kind: 'class', name: c }] })
    }
  }

  let bins = []
  if (dedicated.length > 0) {
    // 查询专用类当前的真实方法列表，避免新增方法漏跑或已删除方法导致过滤失败。
    const mArgs = ['-list', 'methods', '-noColor']
    for (const d of dedicated) mArgs.push('-class', d.name)
    appendTraitArgs(mArgs, opts)
    const mRes = await runRunner(opts.dll, mArgs)
    if (mRes.exitCode !== 0 && mRes.stderr.trim()) {
      console.warn(`Warning: -list methods stderr: ${mRes.stderr.trim()}`)
    }
    const methodSet = new Set()
    for (const line of splitLines(mRes.stdout)) {
      const t = line.trim()
      if (/^[A-Za-z_][\w.+]*\.[A-Za-z_]\w*$/.test(t)) methodSet.add(t)
    }

    const dedicatedItems = []
    let dedicatedLoad = 0
    if (methodSet.size > 0) {
      for (const m of [...methodSet].sort()) {
        const ml = prevCache.methodLoad.get(m) ?? 0.5
        dedicatedLoad += ml
        dedicatedItems.push({ load: ml, units: [{ kind: 'method', name: m }] })
      }
    } else {
      for (const d of dedicated) {
        const prefix = `${d.name}.`
        for (const m of prevCache.methodLoad.keys()) {
          if (!m.startsWith(prefix)) continue
          const ml = prevCache.methodLoad.get(m) ?? 0.5
          dedicatedLoad += ml
          dedicatedItems.push({ load: ml, units: [{ kind: 'method', name: m }] })
        }
      }
    }

    const poolLoad = pool.reduce((sum, item) => sum + item.load, 0)
    if (pool.length === 0) {
      const dShards = Math.min(n, Math.max(1, dedicatedItems.length))
      bins = bins.concat(packBins(dedicatedItems, dShards))
    } else {
      // 在总分片数 n 内求最优分配 (dShards, pShards)，最小化 max(dedicatedLoad/d, poolLoad/p)。
      const maxD = Math.min(n - 1, Math.max(1, dedicatedItems.length))
      let bestD = 1
      let bestMax = Number.POSITIVE_INFINITY
      for (let dTry = 1; dTry <= maxD; dTry++) {
        const pTry = Math.min(pool.length, Math.max(1, n - dTry))
        const estMax = Math.max(dedicatedLoad / dTry, poolLoad / pTry)
        if (estMax < bestMax) {
          bestMax = estMax
          bestD = dTry
        }
      }
      bins = bins.concat(packBins(dedicatedItems, bestD))
      bins = bins.concat(packBins(pool, Math.max(1, n - bestD)))
    }
  } else if (pool.length > 0) {
    bins = packBins(pool, n)
  }

  bins.forEach((b, idx) => { b.index = idx })

  const startAll = Date.now()
  const shardResults = await Promise.all(bins.map(async bin => {
    const label = String(bin.index).padStart(2, '0')
    const xmlPath = join(runDir, `shard-${label}.xml`)
    const logPath = join(runDir, `shard-${label}.log`)
    const argv = ['-noColor', '-xml', xmlPath]
    for (const u of bin.units) {
      argv.push(u.kind === 'class' ? '-class' : '-method', u.name)
    }
    appendTraitArgs(argv, opts)
    if (opts.maxThreads > 0) argv.push('-maxThreads', String(opts.maxThreads))
    const res = await runRunner(opts.dll, argv)
    writeFileSync(logPath, res.lines.join('\n'), 'utf8')
    return { index: bin.index, logPath, xmlPath, lines: res.lines, exitCode: res.exitCode, failed: [], noReport: false }
  }))
  const wall = Math.round((Date.now() - startAll) / 1000)

  const traitFiltered = opts.traits.length > 0 || opts.traitsNot.length > 0
  let total = 0
  let failed = 0
  let skipped = 0
  const failedNames = new Set()
  const broken = []
  const newTimings = new Map()

  for (const r of shardResults) {
    let cases = 0
    let fails = 0
    const parsed = parseXunitXml(r.xmlPath)
    if (parsed !== null) {
      for (const t of parsed) {
        cases++
        const full = t.type && t.method ? `${t.type}.${t.method}` : t.type
        const key = t.type && t.method ? `${t.type}|${t.method}|${t.name}` : `${t.type}|${t.name}`
        newTimings.set(key, {
          class: t.type,
          method: t.method ? `${t.type}.${t.method}` : '',
          name: full,
          time: t.time,
        })
        if (isFailResult(t.result)) {
          fails++
          r.failed.push(t.name)
          failedNames.add(`${full}|${t.name}`)
        } else if (isSkipResult(t.result)) {
          skipped++
        }
      }
      total += cases
      failed += fails
    }
    const emptyOk = traitFiltered && r.exitCode === 0 && existsSync(r.xmlPath)
    if ((cases === 0 && !emptyOk) || (r.exitCode !== 0 && fails === 0)) {
      r.noReport = true
      broken.push(r)
    }
  }

  for (const r of shardResults) {
    if (r.failed.length > 0 || r.noReport) {
      console.log(`  -- shard ${r.index} (exit ${r.exitCode}) --`)
      showFailures(r.lines, opts.maxFailures, [r.logPath])
    }
  }

  let retryRan = false
  let retryStill = 0
  if (failedNames.size > 0) {
    // xUnit v3 的 -method 要求完整 Namespace.Class.Method。
    const methods = [...new Set([...failedNames].map(s => s.split('|')[0]).filter(Boolean))].sort()
    if (methods.length > 0) {
      retryRan = true
      const retryXml = join(runDir, 'retry.xml')
      const retryLog = join(runDir, 'retry.log')
      const retryArgs = ['-noColor', '-xml', retryXml]
      for (const m of methods) retryArgs.push('-method', m)
      if (opts.maxThreads > 0) retryArgs.push('-maxThreads', String(opts.maxThreads))

      const retryStart = Date.now()
      const retryRes = await runRunner(opts.dll, retryArgs)
      const retrySecs = Math.round((Date.now() - retryStart) / 1000)
      writeFileSync(retryLog, retryRes.lines.join('\n'), 'utf8')

      let retryCases = 0
      let retryFailed = 0
      const retryParsed = parseXunitXml(retryXml)
      if (retryParsed !== null) {
        retryCases = retryParsed.length
        retryFailed = retryParsed.filter(t => isFailResult(t.result)).length
      } else if (retryRes.exitCode !== 0) {
        retryFailed = methods.length
      }
      if (retryCases === 0 && retryFailed === 0) retryFailed = Math.max(1, methods.length)
      if (retryFailed > 0) showFailures(retryRes.lines, opts.maxFailures, [retryLog])
      console.log(`      isolated retry: ${retryCases} case(s) in ${methods.length} method(s) -> failed ${retryFailed} (${retrySecs}s)`)
      retryStill = retryFailed
    }
  }

  if (!opts.noTimingUpdate) {
    writeTimings(timingsPath, newTimings, prevCache, traitFiltered)
  }

  const failsTotal = retryRan ? retryStill : failed
  const retried = failedNames.size > 0 && retryStill === 0 ? `, ${failedNames.size} retried on isolated rerun` : ''
  if (broken.length > 0) {
    console.log(`test  ${asm}  BROKEN  ${broken.length} shard(s) without report`)
    process.exitCode = 1
    return
  }
  if (failsTotal > 0 || (retryRan && retryStill > 0)) {
    console.log(`test  ${asm}  FAILED  ${wall}s  Total: ${total}, Failed: ${failsTotal}, Skipped: ${skipped}`)
    process.exitCode = 1
    return
  }
  console.log(`test  ${asm}  ok  ${wall}s  Total: ${total}, Failed: 0, Skipped: ${skipped}${retried} (${bins.length} shards)`)
  process.exitCode = 0
}

main().catch(err => {
  console.error(err.message)
  process.exitCode = 1
})
