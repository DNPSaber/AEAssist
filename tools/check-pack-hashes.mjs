#!/usr/bin/env node
// Zero-.NET content pack SHA-256 verifier for data/packs/_official/pack.json (or --pack <dir>).
// Verifies root entries, optional shards (existence, shard sha256, schema, entryCount, shard entries),
// regular file existence, per-file SHA-256, and script group aggregate hashes
// matching ContentPackPathPolicy.ComputeScriptGroupHash (path\0sha256\n ordered by UTF-16 code units).
import { createHash } from 'node:crypto'
import { existsSync, lstatSync, readFileSync } from 'node:fs'
import { join, resolve, sep } from 'node:path'

const SHA256_RE = /^[0-9a-f]{64}$/
const RESERVED_DEVICE_RE = /^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\..*)?$/i
const EXPECTED_SHARD_SCHEMA = 'aeassist4-content-pack-shard-v1'
const EXPECTED_SHARD_SCHEMA_VERSION = 1

function parseArgs(argv) {
  let packDir = 'data/packs/_official'
  let quiet = false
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
    } else if (arg === '-h' || arg === '--help') {
      console.log('Usage: node tools/check-pack-hashes.mjs [--pack <dir>] [--quiet]')
      process.exit(0)
    } else {
      console.error(`[check-pack-hashes] Unknown option: ${arg}`)
      process.exit(2)
    }
  }
  return { packDir: resolve(packDir), packArg: packDir, quiet }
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

function checkWithinRoot(packRoot, relPath) {
  const relErr = validateRelativePath(relPath)
  if (relErr) return { error: relErr }
  const abs = resolve(packRoot, ...relPath.split('/'))
  const prefix = packRoot.endsWith(sep) ? packRoot : packRoot + sep
  if (!abs.startsWith(prefix)) return { error: 'resolved path escapes pack root' }
  let cursor = packRoot
  for (const seg of relPath.split('/')) {
    cursor = join(cursor, seg)
    if (!existsSync(cursor)) return { error: 'file not found', missing: true, abs }
    const st = lstatSync(cursor)
    if (st.isSymbolicLink()) return { error: `symlink rejected at '${seg}'` }
  }
  const st = lstatSync(abs)
  if (!st.isFile()) return { error: 'path is not a regular file' }
  return { abs }
}

function formatEntry(sourceLabel, index, entry, relPath) {
  const dutyKey = entry?.dutyKey ?? '?'
  const role = entry?.role ?? '?'
  const variant = entry?.variant ?? '?'
  const prefix = sourceLabel ? `shard=${sourceLabel} ` : ''
  return `${prefix}entries[${index}] (${dutyKey}/${role}/${variant}) path='${relPath}'`
}

const opts = parseArgs(process.argv.slice(2))
const packJsonPath = join(opts.packDir, 'pack.json')
if (!existsSync(packJsonPath)) {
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

if (!doc || typeof doc !== 'object' || !Array.isArray(doc.entries)) {
  console.error('[check-pack-hashes] pack.json must contain an entries array.')
  process.exit(2)
}

const errors = []
let verifiedFiles = 0
let totalEntries = 0
let shardCount = 0

function verifyEntries(entries, sourceLabel) {
  for (let i = 0; i < entries.length; i++) {
    totalEntries++
    const entry = entries[i]
    if (!entry || typeof entry !== 'object') {
      errors.push(`${sourceLabel ? `shard=${sourceLabel} ` : ''}entries[${i}]: entry must be an object`)
      continue
    }
    if (entry.root !== 'bundle') {
      errors.push(`${formatEntry(sourceLabel, i, entry, entry.path)}: root must be 'bundle', got '${entry.root}'`)
      continue
    }
    if (typeof entry.sha256 !== 'string' || !SHA256_RE.test(entry.sha256)) {
      errors.push(`${formatEntry(sourceLabel, i, entry, entry.path)}: invalid sha256 '${entry.sha256}'`)
      continue
    }

    if (Array.isArray(entry.files) && entry.files.length > 0) {
      const dirErr = validateRelativePath(entry.path)
      if (dirErr) {
        errors.push(`${formatEntry(sourceLabel, i, entry, entry.path)}: ${dirErr}`)
        continue
      }
      const groupDir = resolve(opts.packDir, ...entry.path.split('/'))
      if (!existsSync(groupDir) || !lstatSync(groupDir).isDirectory()) {
        errors.push(`${formatEntry(sourceLabel, i, entry, entry.path)}: script directory not found`)
        continue
      }
      let groupOk = true
      const seen = new Set()
      for (const file of entry.files) {
        if (!file || typeof file.path !== 'string' || typeof file.sha256 !== 'string') {
          errors.push(`${formatEntry(sourceLabel, i, entry, entry.path)}: malformed files[] entry`)
          groupOk = false
          continue
        }
        if (seen.has(file.path)) {
          errors.push(`${formatEntry(sourceLabel, i, entry, file.path)}: duplicate files[] entry`)
          groupOk = false
          continue
        }
        seen.add(file.path)
        if (!file.path.startsWith(entry.path + '/')) {
          errors.push(`${formatEntry(sourceLabel, i, entry, file.path)}: file is outside script directory '${entry.path}'`)
          groupOk = false
          continue
        }
        if (!SHA256_RE.test(file.sha256)) {
          errors.push(`${formatEntry(sourceLabel, i, entry, file.path)}: invalid file sha256 '${file.sha256}'`)
          groupOk = false
          continue
        }
        const checked = checkWithinRoot(opts.packDir, file.path)
        if (checked.error) {
          errors.push(`${formatEntry(sourceLabel, i, entry, file.path)}: ${checked.error}`)
          groupOk = false
          continue
        }
        const actual = sha256File(checked.abs)
        if (actual !== file.sha256) {
          errors.push(`${formatEntry(sourceLabel, i, entry, file.path)}: sha256 mismatch (expected ${file.sha256}, actual ${actual})`)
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
          errors.push(`${formatEntry(sourceLabel, i, entry, entry.path)}: group sha256 mismatch (expected ${entry.sha256}, actual ${actualGroupHash})`)
        }
      }
    } else {
      const checked = checkWithinRoot(opts.packDir, entry.path)
      if (checked.error) {
        errors.push(`${formatEntry(sourceLabel, i, entry, entry.path)}: ${checked.error}`)
        continue
      }
      const actual = sha256File(checked.abs)
      if (actual !== entry.sha256) {
        errors.push(`${formatEntry(sourceLabel, i, entry, entry.path)}: sha256 mismatch (expected ${entry.sha256}, actual ${actual})`)
        continue
      }
      verifiedFiles++
    }
  }
}

verifyEntries(doc.entries, '')

if (doc.shards !== undefined) {
  if (!Array.isArray(doc.shards)) {
    errors.push('pack.json shards must be an array when present')
  } else {
    const packId = typeof doc.packId === 'string' ? doc.packId : ''
    const sourceId = typeof doc.sourceId === 'string' && doc.sourceId.length > 0 ? doc.sourceId : packId
    const seenIds = new Set()
    const seenPaths = new Set()
    for (let s = 0; s < doc.shards.length; s++) {
      const shard = doc.shards[s]
      if (!shard || typeof shard !== 'object') {
        errors.push(`shards[${s}]: shard descriptor must be an object`)
        continue
      }
      const id = typeof shard.id === 'string' ? shard.id : ''
      const shardPath = typeof shard.path === 'string' ? shard.path : ''
      const sha256 = typeof shard.sha256 === 'string' ? shard.sha256 : ''
      const entryCount = shard.entryCount
      const label = `shards[${s}] (${id || '?'}) path='${shardPath}'`

      if (!id) {
        errors.push(`${label}: shard id is required`)
        continue
      }
      if (seenIds.has(id.toLowerCase())) {
        errors.push(`${label}: duplicate shard id '${id}'`)
        continue
      }
      seenIds.add(id.toLowerCase())

      if (!shardPath.startsWith('shards/')) {
        errors.push(`${label}: shard path must start with 'shards/'`)
        continue
      }
      if (seenPaths.has(shardPath.toLowerCase())) {
        errors.push(`${label}: duplicate shard path '${shardPath}'`)
        continue
      }
      seenPaths.add(shardPath.toLowerCase())

      if (!SHA256_RE.test(sha256)) {
        errors.push(`${label}: invalid shard sha256 '${sha256}'`)
        continue
      }
      if (!Number.isInteger(entryCount) || entryCount < 0) {
        errors.push(`${label}: shard entryCount must be a non-negative integer`)
        continue
      }

      const checked = checkWithinRoot(opts.packDir, shardPath)
      if (checked.error) {
        errors.push(`${label}: ${checked.error}`)
        continue
      }
      const actualShardHash = sha256File(checked.abs)
      if (actualShardHash !== sha256) {
        errors.push(`${label}: shard sha256 mismatch (expected ${sha256}, actual ${actualShardHash})`)
        continue
      }

      let shardDoc
      try {
        shardDoc = JSON.parse(readFileSync(checked.abs, 'utf8'))
      } catch (err) {
        errors.push(`${label}: failed to parse shard JSON: ${err.message}`)
        continue
      }
      if (!shardDoc || typeof shardDoc !== 'object' || !Array.isArray(shardDoc.entries)) {
        errors.push(`${label}: shard JSON must contain an entries array`)
        continue
      }
      if (shardDoc.schema !== EXPECTED_SHARD_SCHEMA || shardDoc.schemaVersion !== EXPECTED_SHARD_SCHEMA_VERSION) {
        errors.push(`${label}: unsupported shard schema '${shardDoc.schema}' v${shardDoc.schemaVersion}`)
        continue
      }
      if (shardDoc.packId !== packId) {
        errors.push(`${label}: shard packId '${shardDoc.packId}' does not match pack '${packId}'`)
        continue
      }
      if (String(shardDoc.sourceId ?? '').toLowerCase() !== sourceId.toLowerCase()) {
        errors.push(`${label}: shard sourceId '${shardDoc.sourceId}' does not match pack sourceId '${sourceId}'`)
        continue
      }
      if (shardDoc.shardId !== id) {
        errors.push(`${label}: shard shardId '${shardDoc.shardId}' does not match descriptor id '${id}'`)
        continue
      }
      if (shardDoc.entries.length !== entryCount) {
        errors.push(`${label}: shard entryCount mismatch (declared ${entryCount}, actual ${shardDoc.entries.length})`)
        continue
      }

      shardCount++
      verifiedFiles++
      verifyEntries(shardDoc.entries, id)
    }
  }
}

if (errors.length > 0) {
  console.error(`[check-pack-hashes] FAILED: ${errors.length} error(s) in ${opts.packArg}:`)
  for (const e of errors.slice(0, 50)) console.error(`  ERR: ${e}`)
  if (errors.length > 50) console.error(`  ... and ${errors.length - 50} more errors`)
  process.exit(1)
}

if (!opts.quiet) {
  const shardSuffix = shardCount > 0 ? `, ${shardCount} shards` : ''
  console.log(`[check-pack-hashes] ok: ${opts.packArg} (${totalEntries} entries${shardSuffix}, ${verifiedFiles} files verified)`)
}
