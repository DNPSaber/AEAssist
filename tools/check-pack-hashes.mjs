#!/usr/bin/env node
// Zero-.NET Pack v2 Merkle SHA-256 verifier for data/packs/_official/pack.json (or --pack <dir>).
// Verifies L0 pack.json (aeassist4-content-pack-v2) -> static[] + L1 dutyIndexes[] / dutyBuckets[]
// -> L2 jobShards[], regular file existence, per-file SHA-256, encounterScript group hashes
// (matching ContentPackPathPolicy.ComputeScriptGroupHash), and jobAxis .job.json + folded files[].
import { createHash } from 'node:crypto'
import { existsSync, lstatSync, readFileSync } from 'node:fs'
import { basename, join, resolve, sep } from 'node:path'

const SHA256_RE = /^[0-9a-f]{64}$/
const RESERVED_DEVICE_RE = /^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\..*)?$/i
const EXPECTED_L0_SCHEMA = 'aeassist4-content-pack-v2'
const EXPECTED_L1_DUTY_SCHEMA = 'aeassist4-content-pack-duty-v2'
const EXPECTED_L1_BUCKET_SCHEMA = 'aeassist4-content-pack-bucket-v2'
const EXPECTED_L2_JOB_SCHEMA = 'aeassist4-content-pack-job-shard-v2'
const EXPECTED_SCHEMA_VERSION = 2

const VALID_ROLES = new Set([
  'static',
  'encounterAxis',
  'encounterScript',
  'overworldScript',
  'jobAxis',
  'forecast',
  'flow',
  'flowScript',
  'strategy',
  'waymark',
])

function parseArgs(argv) {
  let packDir = 'data/packs/_official'
  let quiet = false
  let allowUnindexedSource = false
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i]
    if (arg === '--pack') {
      if (i + 1 >= argv.length) {
        console.error('[check-pack-hashes] Missing value for --pack.')
        process.exit(2)
      }
      packDir = argv[++i]
    } else if (arg === '--quiet') {
      quiet = true
    } else if (arg === '--allow-unindexed-source') {
      allowUnindexedSource = true
    } else if (arg === '-h' || arg === '--help') {
      console.log('Usage: node tools/check-pack-hashes.mjs [--pack <dir>] [--quiet] [--allow-unindexed-source]')
      process.exit(0)
    } else {
      console.error(`[check-pack-hashes] Unknown option: ${arg}`)
      process.exit(2)
    }
  }
  return { packDir: resolve(packDir), packArg: packDir, quiet, allowUnindexedSource }
}

function validateRelativePath(relPath) {
  if (typeof relPath !== 'string' || relPath.length === 0) return 'empty path'
  if (/[\x00-\x1f\x7f]/.test(relPath)) return 'control character in path'
  if (relPath.includes('\\')) return 'backslash is forbidden'
  if (relPath.startsWith('/') || /^[A-Za-z]:/.test(relPath)) return 'absolute or drive-qualified path is forbidden'
  if (relPath.includes(':')) return "':' is forbidden"
  const segments = relPath.split('/')
  for (const seg of segments) {
    if (seg.length === 0) return 'empty segment'
    if (seg === '.' || seg === '..') return `disallowed segment '${seg}'`
    if (seg.endsWith('.') || seg.endsWith(' ')) return `trailing dot/space in '${seg}'`
    if (RESERVED_DEVICE_RE.test(seg.replace(/[ .]+$/, ''))) return `reserved device name '${seg}'`
  }
  return null
}

function sha256File(absPath) {
  const hash = createHash('sha256')
  hash.update(readFileSync(absPath))
  return hash.digest('hex')
}

function sha256Text(text) {
  return createHash('sha256').update(text, 'utf8').digest('hex')
}

function ordinalCompare(a, b) {
  return a < b ? -1 : a > b ? 1 : 0
}

function checkWithinRoot(packRoot, relPath, expectDirectory = false) {
  const relErr = validateRelativePath(relPath)
  if (relErr) return { error: relErr }
  const abs = resolve(packRoot, ...relPath.split('/'))
  const prefix = packRoot.endsWith(sep) ? packRoot : packRoot + sep
  if (!abs.startsWith(prefix)) return { error: 'resolved path escapes pack root' }
  let cursor = packRoot
  for (const seg of relPath.split('/')) {
    cursor = join(cursor, seg)
    if (!existsSync(cursor)) return { error: expectDirectory ? 'directory not found' : 'file not found', missing: true, abs }
    const st = lstatSync(cursor)
    if (st.isSymbolicLink()) return { error: `symlink rejected at '${seg}'` }
  }
  const st = lstatSync(abs)
  if (expectDirectory) {
    if (!st.isDirectory()) return { error: 'path is not a directory' }
  } else if (!st.isFile()) {
    return { error: 'path is not a regular file' }
  }
  return { abs }
}

function dirnamePosix(relPath) {
  const idx = relPath.lastIndexOf('/')
  return idx > 0 ? relPath.slice(0, idx) : ''
}

function formatEntry(sourceLabel, index, entry, relPath) {
  const dutyKey = entry?.dutyKey ?? '?'
  const role = entry?.role ?? '?'
  const variant = entry?.variant ?? '?'
  const prefix = sourceLabel ? `${sourceLabel} ` : ''
  return `${prefix}entries[${index}] (${dutyKey}/${role}/${variant}) path='${relPath}'`
}

const opts = parseArgs(process.argv.slice(2))
const packJsonPath = join(opts.packDir, 'pack.json')
if (!existsSync(packJsonPath)) {
  if (opts.allowUnindexedSource) {
    const dutiesDir = join(opts.packDir, 'duties')
    const globalDir = join(opts.packDir, 'global')
    const isOfficialDir = basename(opts.packDir).toLowerCase() === '_official'
    if (!existsSync(dutiesDir) || (isOfficialDir && !existsSync(globalDir))) {
      console.error(`[check-pack-hashes] pack.json not found and source roots missing under: ${opts.packDir}`)
      process.exit(2)
    }
    if (!opts.quiet) {
      console.log(`[check-pack-hashes] skipped (unindexed source): ${opts.packArg} (pack.json absent; index will be generated at build/stage time)`)
    }
    process.exit(0)
  }
  console.error(`[check-pack-hashes] pack.json not found: ${packJsonPath}`)
  process.exit(2)
}

let doc
try {
  doc = JSON.parse(readFileSync(packJsonPath, 'utf8'))
} catch (err) {
  console.error(`[check-pack-hashes] Failed to parse pack.json: ${err.message}`)
  process.exit(2)
}

if (!doc || typeof doc !== 'object') {
  console.error('[check-pack-hashes] pack.json root must be an object.')
  process.exit(2)
}
if (doc.schema !== EXPECTED_L0_SCHEMA || doc.schemaVersion !== EXPECTED_SCHEMA_VERSION) {
  console.error(`[check-pack-hashes] Unsupported pack.json schema '${doc.schema}' v${doc.schemaVersion} (expected '${EXPECTED_L0_SCHEMA}' v${EXPECTED_SCHEMA_VERSION}).`)
  process.exit(2)
}
if (!Array.isArray(doc.static) || !Array.isArray(doc.dutyIndexes) || !Array.isArray(doc.dutyBuckets)) {
  console.error('[check-pack-hashes] pack.json must contain static[], dutyIndexes[], and dutyBuckets[] arrays.')
  process.exit(2)
}

const packId = typeof doc.packId === 'string' ? doc.packId : ''
const sourceId = typeof doc.sourceId === 'string' && doc.sourceId.length > 0 ? doc.sourceId : packId

const errors = []
let verifiedFiles = 0
let totalEntries = 0
let dutyIndexCount = 0
let bucketCount = 0
let jobShardCount = 0

const isOfficialPack = packId === '_official' && doc.origin === 'official'

function verifyLeafEntry(entry, index, sourceLabel, allowedRoles, isOverworldBucket = false, siblings = []) {
  totalEntries++
  if (!entry || typeof entry !== 'object') {
    errors.push(`${sourceLabel} entries[${index}]: entry must be an object`)
    return
  }
  const relPath = typeof entry.path === 'string' ? entry.path : ''
  const role = typeof entry.role === 'string' ? entry.role : ''
  const dutyKey = typeof entry.dutyKey === 'string' ? entry.dutyKey : ''
  const lbl = formatEntry(sourceLabel, index, entry, relPath)

  if (!VALID_ROLES.has(role)) {
    errors.push(`${lbl}: unsupported role '${role}'`)
    return
  }
  if (allowedRoles && !allowedRoles.has(role)) {
    errors.push(`${lbl}: role '${role}' is not allowed in ${sourceLabel}`)
    return
  }
  if (entry.root !== 'bundle') {
    errors.push(`${lbl}: root must be 'bundle', got '${entry.root}'`)
    return
  }
  if (typeof entry.sha256 !== 'string' || !SHA256_RE.test(entry.sha256)) {
    errors.push(`${lbl}: invalid sha256 '${entry.sha256}'`)
    return
  }

  const isOfficialOverworldRegistry = isOfficialPack
    && role === 'static'
    && dutyKey === '@global'
    && entry.variant === 'overworld/registry'
    && relPath === 'global/overworld/overworld.json'
  const isOfficialOverworldScript = isOfficialPack
    && isOverworldBucket
    && role === 'overworldScript'
    && relPath === `global/overworld/scripts/${dutyKey}`

  if (role === 'static') {
    if (!relPath.startsWith('global/') || (relPath.startsWith('global/overworld/') && !isOfficialOverworldRegistry)) {
      errors.push(`${lbl}: static path must be under 'global/' (only official static:overworld/registry may reference global/overworld/overworld.json)`)
      return
    }
  } else if (role === 'overworldScript') {
    if (!isOfficialOverworldScript) {
      errors.push(`${lbl}: overworldScript is allowed only in official bucket-overworld at 'global/overworld/scripts/${dutyKey}'`)
      return
    }
  } else {
    if (!relPath.startsWith('duties/')) {
      errors.push(`${lbl}: non-static entry path must start with 'duties/'`)
      return
    }
  }

  // Explicit 3-branch Pack v2 hash rule:
  //   1. encounterScript / overworldScript -> directory + ComputeScriptGroupHash(files[])
  //   2. jobAxis                           -> .job.json file sha256 + per-file sha256 for folded files[]
  //   3. all other roles                   -> single regular file sha256
  if (role === 'encounterScript' || role === 'overworldScript') {
    const dirChecked = checkWithinRoot(opts.packDir, relPath, true)
    if (dirChecked.error) {
      errors.push(`${lbl}: ${dirChecked.error}`)
      return
    }
    if (!Array.isArray(entry.files) || entry.files.length === 0) {
      errors.push(`${lbl}: ${role} requires non-empty files[]`)
      return
    }
    let groupOk = true
    const seen = new Set()
    for (const file of entry.files) {
      if (!file || typeof file.path !== 'string' || typeof file.sha256 !== 'string') {
        errors.push(`${lbl}: malformed files[] entry`)
        groupOk = false
        continue
      }
      if (seen.has(file.path)) {
        errors.push(`${formatEntry(sourceLabel, index, entry, file.path)}: duplicate files[] entry`)
        groupOk = false
        continue
      }
      seen.add(file.path)
      if (!file.path.startsWith(relPath + '/')) {
        errors.push(`${formatEntry(sourceLabel, index, entry, file.path)}: file is outside script directory '${relPath}'`)
        groupOk = false
        continue
      }
      if (!SHA256_RE.test(file.sha256)) {
        errors.push(`${formatEntry(sourceLabel, index, entry, file.path)}: invalid file sha256 '${file.sha256}'`)
        groupOk = false
        continue
      }
      const checked = checkWithinRoot(opts.packDir, file.path, false)
      if (checked.error) {
        errors.push(`${formatEntry(sourceLabel, index, entry, file.path)}: ${checked.error}`)
        groupOk = false
        continue
      }
      const actual = sha256File(checked.abs)
      if (actual !== file.sha256) {
        errors.push(`${formatEntry(sourceLabel, index, entry, file.path)}: sha256 mismatch (expected ${file.sha256}, actual ${actual})`)
        groupOk = false
        continue
      }
      verifiedFiles++
    }
    if (groupOk) {
      const sorted = [...entry.files].sort((a, b) => ordinalCompare(a.path, b.path))
      const payload = sorted.map(f => `${f.path}\0${f.sha256}\n`).join('')
      const actualGroupHash = sha256Text(payload)
      if (actualGroupHash !== entry.sha256) {
        errors.push(`${lbl}: group sha256 mismatch (expected ${entry.sha256}, actual ${actualGroupHash})`)
      }
    }
    return
  }

  if (role === 'jobAxis') {
    const jobChecked = checkWithinRoot(opts.packDir, relPath, false)
    if (jobChecked.error) {
      errors.push(`${lbl}: ${jobChecked.error}`)
      return
    }
    const actualJobHash = sha256File(jobChecked.abs)
    if (actualJobHash !== entry.sha256) {
      errors.push(`${lbl}: sha256 mismatch (expected ${entry.sha256}, actual ${actualJobHash})`)
    } else {
      verifiedFiles++
    }

    if (!Array.isArray(entry.files) || entry.files.length === 0) {
      errors.push(`${lbl}: jobAxis requires non-empty folded files[]`)
      return
    }
    const jobDirPrefix = dirnamePosix(relPath) + '/'
    const seen = new Set()
    for (const file of entry.files) {
      if (!file || typeof file.path !== 'string' || typeof file.sha256 !== 'string') {
        errors.push(`${lbl}: malformed jobAxis files[] entry`)
        continue
      }
      if (seen.has(file.path)) {
        errors.push(`${formatEntry(sourceLabel, index, entry, file.path)}: duplicate jobAxis files[] entry`)
        continue
      }
      seen.add(file.path)
      if (!file.path.startsWith(jobDirPrefix) || !file.path.toLowerCase().endsWith('.cs')) {
        errors.push(`${formatEntry(sourceLabel, index, entry, file.path)}: jobAxis script must be a .cs file inside '${jobDirPrefix}'`)
        continue
      }
      if (!SHA256_RE.test(file.sha256)) {
        errors.push(`${formatEntry(sourceLabel, index, entry, file.path)}: invalid file sha256 '${file.sha256}'`)
        continue
      }
      const checked = checkWithinRoot(opts.packDir, file.path, false)
      if (checked.error) {
        errors.push(`${formatEntry(sourceLabel, index, entry, file.path)}: ${checked.error}`)
        continue
      }
      const actual = sha256File(checked.abs)
      if (actual !== file.sha256) {
        errors.push(`${formatEntry(sourceLabel, index, entry, file.path)}: sha256 mismatch (expected ${file.sha256}, actual ${actual})`)
        continue
      }
      verifiedFiles++
    }
    return
  }

  const checked = checkWithinRoot(opts.packDir, relPath, false)
  if (checked.error) {
    errors.push(`${lbl}: ${checked.error}`)
    return
  }
  const actual = sha256File(checked.abs)
  if (actual !== entry.sha256) {
    errors.push(`${lbl}: sha256 mismatch (expected ${entry.sha256}, actual ${actual})`)
    return
  }
  if (role === 'forecast') {
    checkForecastEntry(lbl, relPath, entry, dutyKey, allowedRoles, siblings, checked)
  }
  verifiedFiles++
}

const FORECAST_LIVE_CAST_BUCKETS = ['cast', 'area', 'damage', 'knockback']
const FORECAST_LIVE_CAST_FIELDS = new Set(['contentHash', ...FORECAST_LIVE_CAST_BUCKETS])

function computeForecastContentHash(liveCasts) {
  if (!liveCasts || typeof liveCasts !== 'object' || Array.isArray(liveCasts)) {
    return { hash: null, error: 'liveCasts must be an object' }
  }
  for (const key of Object.keys(liveCasts)) {
    if (!FORECAST_LIVE_CAST_FIELDS.has(key)) {
      return { hash: null, error: `unknown liveCasts field '${key}'` }
    }
  }
  const seen = new Set()
  const sorted = {}
  for (const bucket of FORECAST_LIVE_CAST_BUCKETS) {
    const raw = liveCasts[bucket]
    if (raw === undefined) {
      sorted[bucket] = []
      continue
    }
    if (!Array.isArray(raw)) {
      return { hash: null, error: `liveCasts.${bucket} must be an array of action IDs` }
    }
    const ids = []
    for (const v of raw) {
      if (!Number.isInteger(v) || v < 1 || v > 0xFFFFFFFF) {
        return { hash: null, error: `liveCasts.${bucket} contains invalid action ID '${String(v)}'` }
      }
      if (seen.has(v)) {
        return { hash: null, error: `liveCasts.${bucket} contains duplicate or cross-bucket action ID ${v}` }
      }
      seen.add(v)
      ids.push(v)
    }
    ids.sort((a, b) => a - b)
    sorted[bucket] = ids
  }
  const payload = `{"cast":[${sorted.cast.join(',')}],"area":[${sorted.area.join(',')}],"damage":[${sorted.damage.join(',')}],"knockback":[${sorted.knockback.join(',')}]}`
  return { hash: createHash('sha256').update(payload, 'utf8').digest('hex'), error: null }
}

function checkForecastEntry(lbl, relPath, entry, dutyKey, allowedRoles, siblings, checked) {
  try {
    const forecast = JSON.parse(readFileSync(checked.abs, 'utf8'))
    if (forecast.dutyKey !== dutyKey || forecast.encounterId !== entry.encounterId ||
        entry.variant !== entry.encounterId || forecast.encounterHash !== entry.encounterHash) {
      errors.push(lbl + ': forecast identity does not match its index')
    }
    const scriptOnly = entry.encounterId === 'ecs-' + dutyKey
    if (allowedRoles === L1_BUCKET_ROLES && !scriptOnly) {
      errors.push(lbl + ': only script-bound forecasts are valid in a bucket')
    }
    if (scriptOnly || forecast.liveCasts) {
      const script = siblings.find(e => e?.role === 'encounterScript' && e.dutyKey === dutyKey && e.variant === 'main')
      const computed = forecast.liveCasts ? computeForecastContentHash(forecast.liveCasts) : null
      if (!script) {
        errors.push(lbl + ': forecast requires a matching encounter script')
      } else if (computed?.error) {
        errors.push(`${lbl}: invalid forecast ${computed.error}`)
      } else if (!computed?.hash || !SHA256_RE.test(forecast.liveCasts?.contentHash) || forecast.liveCasts.contentHash.toLowerCase() !== computed.hash) {
        errors.push(lbl + ': forecast liveCasts.contentHash mismatch')
      } else if (scriptOnly && (entry.encounterHash !== computed.hash.slice(0, 16) ||
          entry.territoryId !== script.territoryId || relPath !== 'duties/' + dutyKey + '/timeline/forecast.json' ||
          forecast.windows?.length !== 0 || forecast.coverage?.length !== 0)) {
        errors.push(lbl + ': invalid script-only forecast binding')
      }
    }
  } catch (error) {
    errors.push(lbl + ': invalid forecast JSON: ' + error.message)
  }
}

function loadVerifiedJson(relPath, expectedSha, label) {
  if (!SHA256_RE.test(expectedSha)) {
    errors.push(`${label}: invalid sha256 '${expectedSha}'`)
    return null
  }
  const checked = checkWithinRoot(opts.packDir, relPath, false)
  if (checked.error) {
    errors.push(`${label}: ${checked.error}`)
    return null
  }
  const actualHash = sha256File(checked.abs)
  if (actualHash !== expectedSha) {
    errors.push(`${label}: sha256 mismatch (expected ${expectedSha}, actual ${actualHash})`)
    return null
  }
  verifiedFiles++
  try {
    const parsed = JSON.parse(readFileSync(checked.abs, 'utf8'))
    if (!parsed || typeof parsed !== 'object') {
      errors.push(`${label}: JSON root must be an object`)
      return null
    }
    return parsed
  } catch (err) {
    errors.push(`${label}: failed to parse JSON: ${err.message}`)
    return null
  }
}

const STATIC_ROLES = new Set(['static'])
const L1_DUTY_ROLES = new Set(['encounterAxis', 'encounterScript', 'forecast', 'flow', 'flowScript', 'strategy', 'waymark'])
const L1_BUCKET_ROLES = new Set(['encounterScript', 'forecast', 'flow', 'flowScript', 'strategy', 'waymark'])
const L1_OVERWORLD_BUCKET_ROLES = new Set(['overworldScript'])
const L2_JOB_ROLES = new Set(['jobAxis'])

// 1. Verify L0 static[] entries.
for (let i = 0; i < doc.static.length; i++) {
  const entry = doc.static[i]
  if (entry?.dutyKey !== '@global') {
    errors.push(`static[${i}]: static entry dutyKey must be '@global', got '${entry?.dutyKey}'`)
  }
  verifyLeafEntry(entry, i, 'static', STATIC_ROLES)
}

const seenDutyKeys = new Set()
const seenIndexPaths = new Set()

// 2. Verify L0 dutyIndexes[] -> L1 duty index -> L2 jobShards[].
for (let i = 0; i < doc.dutyIndexes.length; i++) {
  const desc = doc.dutyIndexes[i]
  if (!desc || typeof desc !== 'object') {
    errors.push(`dutyIndexes[${i}]: descriptor must be an object`)
    continue
  }
  const dutyKey = typeof desc.dutyKey === 'string' ? desc.dutyKey : ''
  const relPath = typeof desc.path === 'string' ? desc.path : ''
  const sha256 = typeof desc.sha256 === 'string' ? desc.sha256 : ''
  const entryCount = desc.entryCount
  const declaredJobShards = desc.jobShardCount
  const label = `dutyIndexes[${i}] (${dutyKey || '?'}) path='${relPath}'`

  if (!dutyKey) {
    errors.push(`${label}: dutyKey is required`)
    continue
  }
  if (seenDutyKeys.has(dutyKey.toLowerCase())) {
    errors.push(`${label}: duplicate dutyKey '${dutyKey}'`)
    continue
  }
  seenDutyKeys.add(dutyKey.toLowerCase())

  const expectedPath = `index/duties/${dutyKey}.index.json`
  if (relPath !== expectedPath) {
    errors.push(`${label}: path must equal '${expectedPath}'`)
    continue
  }
  if (seenIndexPaths.has(relPath.toLowerCase())) {
    errors.push(`${label}: duplicate index path '${relPath}'`)
    continue
  }
  seenIndexPaths.add(relPath.toLowerCase())

  if (!Number.isInteger(entryCount) || entryCount < 0) {
    errors.push(`${label}: entryCount must be a non-negative integer`)
    continue
  }
  if (!Number.isInteger(declaredJobShards) || declaredJobShards < 0) {
    errors.push(`${label}: jobShardCount must be a non-negative integer`)
    continue
  }

  const l1 = loadVerifiedJson(relPath, sha256, label)
  if (!l1) continue

  if (l1.schema !== EXPECTED_L1_DUTY_SCHEMA || l1.schemaVersion !== EXPECTED_SCHEMA_VERSION) {
    errors.push(`${label}: unsupported L1 duty schema '${l1.schema}' v${l1.schemaVersion}`)
    continue
  }
  if (l1.packId !== packId) {
    errors.push(`${label}: packId '${l1.packId}' does not match pack '${packId}'`)
  }
  if (String(l1.sourceId ?? '').toLowerCase() !== sourceId.toLowerCase()) {
    errors.push(`${label}: sourceId '${l1.sourceId}' does not match pack sourceId '${sourceId}'`)
  }
  if (l1.dutyKey !== dutyKey) {
    errors.push(`${label}: dutyKey '${l1.dutyKey}' does not match descriptor '${dutyKey}'`)
  }
  if (!Array.isArray(l1.entries)) {
    errors.push(`${label}: L1 entries must be an array`)
    continue
  }
  if (l1.entries.length !== entryCount) {
    errors.push(`${label}: entryCount mismatch (declared ${entryCount}, actual ${l1.entries.length})`)
  }
  if (!Array.isArray(l1.jobShards)) {
    errors.push(`${label}: L1 jobShards must be an array`)
    continue
  }
  if (l1.jobShards.length !== declaredJobShards) {
    errors.push(`${label}: jobShardCount mismatch (declared ${declaredJobShards}, actual ${l1.jobShards.length})`)
  }

  dutyIndexCount++
  for (let e = 0; e < l1.entries.length; e++) {
    const entry = l1.entries[e]
    if (entry && typeof entry === 'object' && entry.dutyKey !== dutyKey) {
      errors.push(`duty=${dutyKey} entries[${e}]: entry dutyKey '${entry.dutyKey}' does not match '${dutyKey}'`)
    }
    verifyLeafEntry(entry, e, `duty=${dutyKey}`, L1_DUTY_ROLES, false, l1.entries)
  }

  const seenAcrIds = new Set()
  for (let j = 0; j < l1.jobShards.length; j++) {
    const shard = l1.jobShards[j]
    if (!shard || typeof shard !== 'object') {
      errors.push(`duty=${dutyKey} jobShards[${j}]: descriptor must be an object`)
      continue
    }
    const acrId = typeof shard.acrId === 'string' ? shard.acrId : ''
    const shardPath = typeof shard.path === 'string' ? shard.path : ''
    const shardSha = typeof shard.sha256 === 'string' ? shard.sha256 : ''
    const shardCount = shard.entryCount
    const shardLabel = `duty=${dutyKey} jobShards[${j}] (${acrId || '?'}) path='${shardPath}'`

    if (!acrId) {
      errors.push(`${shardLabel}: acrId is required`)
      continue
    }
    if (seenAcrIds.has(acrId.toLowerCase())) {
      errors.push(`${shardLabel}: duplicate acrId '${acrId}'`)
      continue
    }
    seenAcrIds.add(acrId.toLowerCase())

    const expectedShardPath = `index/timeline/${dutyKey}/${acrId}.shard.json`
    if (shardPath !== expectedShardPath) {
      errors.push(`${shardLabel}: path must equal '${expectedShardPath}'`)
      continue
    }
    if (seenIndexPaths.has(shardPath.toLowerCase())) {
      errors.push(`${shardLabel}: duplicate shard path '${shardPath}'`)
      continue
    }
    seenIndexPaths.add(shardPath.toLowerCase())

    if (!Number.isInteger(shardCount) || shardCount < 0) {
      errors.push(`${shardLabel}: entryCount must be a non-negative integer`)
      continue
    }

    const l2 = loadVerifiedJson(shardPath, shardSha, shardLabel)
    if (!l2) continue

    if (l2.schema !== EXPECTED_L2_JOB_SCHEMA || l2.schemaVersion !== EXPECTED_SCHEMA_VERSION) {
      errors.push(`${shardLabel}: unsupported L2 job shard schema '${l2.schema}' v${l2.schemaVersion}`)
      continue
    }
    if (l2.packId !== packId) {
      errors.push(`${shardLabel}: packId '${l2.packId}' does not match pack '${packId}'`)
    }
    if (String(l2.sourceId ?? '').toLowerCase() !== sourceId.toLowerCase()) {
      errors.push(`${shardLabel}: sourceId '${l2.sourceId}' does not match pack sourceId '${sourceId}'`)
    }
    if (l2.dutyKey !== dutyKey) {
      errors.push(`${shardLabel}: dutyKey '${l2.dutyKey}' does not match '${dutyKey}'`)
    }
    if (l2.acrId !== acrId) {
      errors.push(`${shardLabel}: acrId '${l2.acrId}' does not match '${acrId}'`)
    }
    if (!Array.isArray(l2.entries)) {
      errors.push(`${shardLabel}: L2 entries must be an array`)
      continue
    }
    if (l2.entries.length !== shardCount) {
      errors.push(`${shardLabel}: entryCount mismatch (declared ${shardCount}, actual ${l2.entries.length})`)
    }

    jobShardCount++
    for (let e = 0; e < l2.entries.length; e++) {
      const entry = l2.entries[e]
      if (entry && typeof entry === 'object') {
        if (entry.dutyKey !== dutyKey) {
          errors.push(`jobShard=${dutyKey}/${acrId} entries[${e}]: entry dutyKey '${entry.dutyKey}' does not match '${dutyKey}'`)
        }
        if (String(entry.acrId ?? '').toLowerCase() !== acrId.toLowerCase()) {
          errors.push(`jobShard=${dutyKey}/${acrId} entries[${e}]: entry acrId '${entry.acrId}' does not match '${acrId}'`)
        }
      }
      verifyLeafEntry(entry, e, `jobShard=${dutyKey}/${acrId}`, L2_JOB_ROLES)
    }
  }
}

// 3. Verify L0 dutyBuckets[] -> L1 bucket index.
const seenBucketIds = new Set()
for (let i = 0; i < doc.dutyBuckets.length; i++) {
  const desc = doc.dutyBuckets[i]
  if (!desc || typeof desc !== 'object') {
    errors.push(`dutyBuckets[${i}]: descriptor must be an object`)
    continue
  }
  const id = typeof desc.id === 'string' ? desc.id : ''
  const expansion = typeof desc.expansion === 'string' ? desc.expansion : ''
  const relPath = typeof desc.path === 'string' ? desc.path : ''
  const sha256 = typeof desc.sha256 === 'string' ? desc.sha256 : ''
  const entryCount = desc.entryCount
  const label = `dutyBuckets[${i}] (${id || '?'}) path='${relPath}'`

  if (!id || !expansion) {
    errors.push(`${label}: id and expansion are required`)
    continue
  }
  if (seenBucketIds.has(id.toLowerCase())) {
    errors.push(`${label}: duplicate bucket id '${id}'`)
    continue
  }
  seenBucketIds.add(id.toLowerCase())

  const expectedPath = `index/duties/bucket-${expansion}.index.json`
  if (relPath !== expectedPath) {
    errors.push(`${label}: path must equal '${expectedPath}'`)
    continue
  }
  if (seenIndexPaths.has(relPath.toLowerCase())) {
    errors.push(`${label}: duplicate index path '${relPath}'`)
    continue
  }
  seenIndexPaths.add(relPath.toLowerCase())

  if (!Number.isInteger(entryCount) || entryCount < 0) {
    errors.push(`${label}: entryCount must be a non-negative integer`)
    continue
  }

  if (Array.isArray(desc.dutyKeys)) {
    for (const dk of desc.dutyKeys) {
      if (typeof dk === 'string' && dk.length > 0) {
        if (seenDutyKeys.has(dk.toLowerCase())) {
          errors.push(`${label}: dutyKey '${dk}' appears in multiple L1 indexes/buckets`)
        } else {
          seenDutyKeys.add(dk.toLowerCase())
        }
      }
    }
  }

  const bucket = loadVerifiedJson(relPath, sha256, label)
  if (!bucket) continue

  if (bucket.schema !== EXPECTED_L1_BUCKET_SCHEMA || bucket.schemaVersion !== EXPECTED_SCHEMA_VERSION) {
    errors.push(`${label}: unsupported L1 bucket schema '${bucket.schema}' v${bucket.schemaVersion}`)
    continue
  }
  if (bucket.packId !== packId) {
    errors.push(`${label}: packId '${bucket.packId}' does not match pack '${packId}'`)
  }
  if (String(bucket.sourceId ?? '').toLowerCase() !== sourceId.toLowerCase()) {
    errors.push(`${label}: sourceId '${bucket.sourceId}' does not match pack sourceId '${sourceId}'`)
  }
  if (bucket.bucketId !== id) {
    errors.push(`${label}: bucketId '${bucket.bucketId}' does not match descriptor '${id}'`)
  }
  if (bucket.expansion !== expansion) {
    errors.push(`${label}: expansion '${bucket.expansion}' does not match descriptor '${expansion}'`)
  }
  if (!Array.isArray(bucket.entries)) {
    errors.push(`${label}: bucket entries must be an array`)
    continue
  }
  if (bucket.entries.length !== entryCount) {
    errors.push(`${label}: entryCount mismatch (declared ${entryCount}, actual ${bucket.entries.length})`)
  }

  const isOverworldBucket = expansion === 'overworld'
  if (isOverworldBucket && !isOfficialPack) {
    errors.push(`${label}: bucket-overworld is only allowed in official '_official' pack`)
    continue
  }

  bucketCount++
  const allowedBucketRoles = isOverworldBucket ? L1_OVERWORLD_BUCKET_ROLES : L1_BUCKET_ROLES
  for (let e = 0; e < bucket.entries.length; e++) {
    verifyLeafEntry(bucket.entries[e], e, `bucket=${id}`, allowedBucketRoles, isOverworldBucket, bucket.entries)
  }
}

if (errors.length > 0) {
  console.error(`[check-pack-hashes] FAILED: ${errors.length} error(s) in ${opts.packArg}:`)
  for (const e of errors.slice(0, 50)) console.error(`  ERR: ${e}`)
  if (errors.length > 50) console.error(`  ... and ${errors.length - 50} more errors`)
  process.exit(1)
}

if (!opts.quiet) {
  console.log(`[check-pack-hashes] ok: ${opts.packArg} (${totalEntries} entries, ${dutyIndexCount} dutyIndexes, ${bucketCount} buckets, ${jobShardCount} jobShards, ${verifiedFiles} files verified)`)
}
