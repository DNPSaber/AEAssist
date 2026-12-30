#!/usr/bin/env node
/**
 * AEAssist4 structured combat log (`combat-log-v1` JSONL) analyzer.
 * Zero npm dependencies; supports `.jsonl` files, log directories, and `.zip` archives.
 */

import { existsSync, mkdirSync, readdirSync, readFileSync, statSync, writeFileSync } from 'node:fs'
import { basename, dirname, extname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { inflateRawSync } from 'node:zlib'

const LEVELS = ['dbg', 'inf', 'wrn', 'err']
const LEVEL_RANK = { dbg: 0, inf: 1, wrn: 2, err: 3 }
const CATEGORIES = ['combat', 'sched', 'plan', 'req', 'target', 'frame', 'enc', 'job', 'acr', 'trust', 'mechanics']

const DEFAULT_GAME_SNAPSHOT_PATH = resolve(dirname(fileURLToPath(import.meta.url)), '..', 'config', 'game-facts-snapshot.json')

const JOB_NAME_TO_CODE = {
  paladin: 'PLD', pld: 'PLD',
  warrior: 'WAR', war: 'WAR',
  darkknight: 'DRK', drk: 'DRK',
  gunbreaker: 'GNB', gnb: 'GNB',
  whitemage: 'WHM', whm: 'WHM',
  scholar: 'SCH', sch: 'SCH',
  astrologian: 'AST', ast: 'AST',
  sage: 'SGE', sge: 'SGE',
  monk: 'MNK', mnk: 'MNK',
  dragoon: 'DRG', drg: 'DRG',
  ninja: 'NIN', nin: 'NIN',
  samurai: 'SAM', sam: 'SAM',
  reaper: 'RPR', rpr: 'RPR',
  viper: 'VPR', vpr: 'VPR',
  bard: 'BRD', brd: 'BRD',
  machinist: 'MCH', mch: 'MCH',
  dancer: 'DNC', dnc: 'DNC',
  blackmage: 'BLM', blm: 'BLM',
  summoner: 'SMN', smn: 'SMN',
  redmage: 'RDM', rdm: 'RDM',
  pictomancer: 'PCT', pct: 'PCT',
  bluemage: 'BLU', blu: 'BLU',
  beastmaster: 'BST', bst: 'BST',
}

// Built-in fallback table for high-value PvE proc chains so diagnostics and unit tests
// work reliably even when config/game-facts-snapshot.json is not present.
const BUILTIN_PROC_SNAPSHOT = {
  schemaVersion: 1,
  actions: {
    16485: { name: 'Kaeshi: Goken', classJob: 'SAM', level: 76, isPvP: false, procStatusId: 3852 },
    16486: { name: 'Kaeshi: Setsugekka', classJob: 'SAM', level: 76, isPvP: false, procStatusId: 4216 },
    36967: { name: 'Tendo Kaeshi Goken', classJob: 'SAM', level: 100, isPvP: false, procStatusId: 4217 },
    36968: { name: 'Tendo Kaeshi Setsugekka', classJob: 'SAM', level: 100, isPvP: false, procStatusId: 4218 },
  },
  statuses: {
    3852: { name: 'Tsubame-gaeshi Ready (Kaeshi: Goken)', classJobCategory: 'SAM', maxStacks: 0, isPvP: false },
    4216: { name: 'Tsubame-gaeshi Ready (Kaeshi: Setsugekka)', classJobCategory: 'SAM', maxStacks: 0, isPvP: false },
    4217: { name: 'Tsubame-gaeshi Ready (Tendo Kaeshi Goken)', classJobCategory: 'SAM', maxStacks: 0, isPvP: false },
    4218: { name: 'Tsubame-gaeshi Ready (Tendo Kaeshi Setsugekka)', classJobCategory: 'SAM', maxStacks: 0, isPvP: false },
  },
  procStatusToActions: {
    3852: [16485],
    4216: [16486],
    4217: [36967],
    4218: [36968],
  },
}

// Deterministic trigger action -> procStatusId chains (for combat logs where player's own
// StatusApplied events are omitted and only sched.submit.ok / sched.attempt casts are logged).
const KNOWN_TRIGGER_ACTION_TO_PROC_STATUS = [
  { triggerActionId: 7488, triggerActionName: 'Tenka Goken', statusId: 3852, jobCode: 'SAM', minLevel: 76 },
  { triggerActionId: 7487, triggerActionName: 'Midare Setsugekka', statusId: 4216, jobCode: 'SAM', minLevel: 76 },
  { triggerActionId: 36965, triggerActionName: 'Tendo Goken', statusId: 4217, jobCode: 'SAM', minLevel: 100 },
  { triggerActionId: 36966, triggerActionName: 'Tendo Setsugekka', statusId: 4218, jobCode: 'SAM', minLevel: 100 },
]

let cachedDefaultSnapshot = undefined

export function loadGameFactsSnapshot(snapshotPath = null) {
  if (!snapshotPath && cachedDefaultSnapshot !== undefined)
    return cachedDefaultSnapshot

  const target = snapshotPath ? resolve(snapshotPath) : DEFAULT_GAME_SNAPSHOT_PATH
  let loaded = null
  if (existsSync(target)) {
    try {
      loaded = JSON.parse(readFileSync(target, 'utf8'))
    } catch {
      loaded = null
    }
  }

  // Merge loaded snapshot over built-in fallback so high-value chains are always covered.
  const merged = {
    loadedFromDisk: Boolean(loaded),
    path: target,
    actions: { ...BUILTIN_PROC_SNAPSHOT.actions, ...(loaded?.actions ?? {}) },
    statuses: { ...BUILTIN_PROC_SNAPSHOT.statuses, ...(loaded?.statuses ?? {}) },
    procStatusToActions: { ...BUILTIN_PROC_SNAPSHOT.procStatusToActions },
  }
  if (loaded?.procStatusToActions && typeof loaded.procStatusToActions === 'object') {
    for (const [sid, aids] of Object.entries(loaded.procStatusToActions)) {
      if (Array.isArray(aids) && aids.length > 0)
        merged.procStatusToActions[sid] = [...new Set(aids.map(Number).filter(Number.isFinite))]
    }
  }

  if (!snapshotPath)
    cachedDefaultSnapshot = merged
  return merged
}

function normalizeJobCode(jobCode, jobId) {
  for (const cand of [jobCode, jobId]) {
    if (!cand) continue
    const key = String(cand).toLowerCase().replace(/[^a-z]/g, '')
    if (JOB_NAME_TO_CODE[key]) return JOB_NAME_TO_CODE[key]
  }
  return null
}

function matchesJobToken(classJobField, jobCode) {
  if (!jobCode || !classJobField) return true
  const tokens = String(classJobField).toUpperCase().split(/[\s,;/|]+/).filter(Boolean)
  return tokens.includes(jobCode)
}

function isStatusGainEvent(ev) {
  const d = ev.d ?? {}
  if (ev.ev === 'enc.event')
    return d.kind === 'StatusApplied'
  return (
    ev.ev === 'status.gain' ||
    ev.ev === 'status.applied' ||
    ev.ev === 'combat.status.gain' ||
    ev.ev === 'frame.status.gain'
  )
}

/**
 * Detects PvE proc chains where the player repeatedly acquires a proc status
 * (or casts a deterministic trigger action) >= minTriggers times during active combat
 * yet submits the corresponding proc action 0 times.
 */
export function detectDroppedProcChains(fight, options = {}) {
  const { meta, events } = fight
  if (!meta?.hadCombat)
    return []

  const minTriggers = Number.isInteger(options.minTriggers) && options.minTriggers > 0 ? options.minTriggers : 2
  const snapshot = options.gameSnapshot ?? loadGameFactsSnapshot(options.gameSnapshotPath ?? null)
  const fightJobCode = normalizeJobCode(meta.jobCode, meta.jobId)

  const startEv = events.find(e => e.ev === 'combat.start')
  const startD = startEv?.d ?? {}
  const explicitPlayerId = startD.playerId ?? startD.selfId ?? startD.playerObjectId ?? null
  const explicitLevel = typeof startD.syncedLevel === 'number'
    ? startD.syncedLevel
    : (typeof startD.playerLevel === 'number' ? startD.playerLevel : (typeof startD.level === 'number' ? startD.level : null))

  // Build eligible PvE proc status -> expected actions map for this fight's job
  const procChainsByStatus = new Map()
  for (const [sidStr, rawActionIds] of Object.entries(snapshot.procStatusToActions || {})) {
    const statusId = Number(sidStr)
    if (!Number.isFinite(statusId) || statusId <= 0 || !Array.isArray(rawActionIds) || rawActionIds.length === 0)
      continue
    const statusMeta = snapshot.statuses?.[sidStr]
    if (statusMeta?.isPvP === true)
      continue

    const eligibleActions = []
    for (const rawAid of rawActionIds) {
      const aid = Number(rawAid)
      if (!Number.isFinite(aid) || aid <= 0) continue
      const actMeta = snapshot.actions?.[String(aid)]
      if (actMeta?.isPvP === true) continue
      if (fightJobCode && actMeta?.classJob && !matchesJobToken(actMeta.classJob, fightJobCode)) continue
      if (explicitLevel !== null && typeof actMeta?.level === 'number' && explicitLevel < actMeta.level) continue
      eligibleActions.push({
        actionId: aid,
        name: actMeta?.name ?? `Action#${aid}`,
        level: actMeta?.level ?? null,
      })
    }

    if (eligibleActions.length === 0)
      continue
    if (fightJobCode && statusMeta?.classJobCategory && !matchesJobToken(statusMeta.classJobCategory, fightJobCode))
      continue

    procChainsByStatus.set(statusId, {
      statusId,
      statusName: statusMeta?.name ?? `Status#${statusId}`,
      expectedActionIds: eligibleActions.map(a => a.actionId),
      expectedActionNames: eligibleActions.map(a => a.name),
      gainEvents: [],
      triggerEvents: [],
      submittedCount: 0,
    })
  }

  if (procChainsByStatus.size === 0)
    return []

  const triggerByActionId = new Map()
  for (const t of KNOWN_TRIGGER_ACTION_TO_PROC_STATUS) {
    if (fightJobCode && t.jobCode !== fightJobCode) continue
    if (explicitLevel !== null && explicitLevel < t.minLevel) continue
    if (!procChainsByStatus.has(t.statusId)) continue
    triggerByActionId.set(t.triggerActionId, t)
  }

  // Track submitted/confirmed actions (deduplicated by attemptSeq) and status gains
  const countedAttemptSeqs = new Set()
  const submittedCountByActionId = new Map()

  const recordActionExecution = (ev, actionId) => {
    submittedCountByActionId.set(actionId, (submittedCountByActionId.get(actionId) ?? 0) + 1)
    const trig = triggerByActionId.get(actionId)
    if (trig && (typeof ev.t !== 'number' || ev.t >= 0)) {
      const chain = procChainsByStatus.get(trig.statusId)
      if (chain) {
        chain.triggerEvents.push({
          seq: ev.seq,
          t: ev.t,
          ev: ev.ev,
          triggerActionId: actionId,
          triggerActionName: trig.triggerActionName,
        })
      }
    }
  }

  for (const ev of events) {
    const d = ev.d ?? {}

    if (ev.ev === 'sched.submit.ok') {
      const aid = Number(d.actionId ?? d.resolvedId ?? d.id)
      if (Number.isFinite(aid) && aid > 0) {
        if (d.attemptSeq !== undefined && d.attemptSeq !== null)
          countedAttemptSeqs.add(String(d.attemptSeq))
        recordActionExecution(ev, aid)
      }
    } else if (ev.ev === 'sched.attempt' && String(d.state ?? '').toLowerCase() === 'confirmed') {
      const seqKey = d.attemptSeq !== undefined && d.attemptSeq !== null ? String(d.attemptSeq) : null
      if (!seqKey || !countedAttemptSeqs.has(seqKey)) {
        const aid = Number(d.actionId ?? d.resolvedId ?? d.id)
        if (Number.isFinite(aid) && aid > 0) {
          if (seqKey) countedAttemptSeqs.add(seqKey)
          recordActionExecution(ev, aid)
        }
      }
    }

    if (isStatusGainEvent(ev) && (typeof ev.t !== 'number' || ev.t >= 0)) {
      if (explicitPlayerId !== null && d.targetId !== undefined && d.targetId !== null && d.targetId !== explicitPlayerId)
        continue
      const sid = Number(d.statusId ?? d.actionId)
      if (!Number.isFinite(sid) || sid <= 0)
        continue
      const chain = procChainsByStatus.get(sid)
      if (chain) {
        chain.gainEvents.push({
          seq: ev.seq,
          t: ev.t,
          ev: ev.ev,
          statusId: sid,
          actorId: d.actorId ?? null,
          targetId: d.targetId ?? null,
        })
      }
    }
  }

  const dropped = []
  for (const chain of procChainsByStatus.values()) {
    let submitted = 0
    for (const aid of chain.expectedActionIds)
      submitted += submittedCountByActionId.get(aid) ?? 0
    chain.submittedCount = submitted

    const gainCount = chain.gainEvents.length
    const triggerCount = chain.triggerEvents.length
    const triggerOrGainCount = Math.max(gainCount, triggerCount)
    if (triggerOrGainCount >= minTriggers && submitted === 0) {
      const sampleEvents = gainCount >= triggerCount ? chain.gainEvents : chain.triggerEvents
      dropped.push({
        statusId: chain.statusId,
        statusName: chain.statusName,
        expectedActionIds: chain.expectedActionIds,
        expectedActionNames: chain.expectedActionNames,
        gainCount,
        triggerCount,
        triggerOrGainCount,
        submittedCount: 0,
        samples: sampleEvents.slice(0, 5),
      })
    }
  }

  dropped.sort((a, b) => (b.triggerOrGainCount - a.triggerOrGainCount) || (a.statusId - b.statusId))
  return dropped
}

// ---------------------------------------------------------------------------
// Pure-JS ZIP Reader (Central Directory + Local File Header, Stored & Deflate)
// ---------------------------------------------------------------------------

/**
 * Reads all `.jsonl` entries from a `.zip` archive buffer.
 * Uses Central Directory sizes so Data Descriptors (flag 0x0008) and ZIP64 headers work seamlessly.
 * @param {Buffer} buf
 * @returns {{ name: string, content: string }[]}
 */
export function readJsonlEntriesFromZipBuffer(buf) {
  if (!Buffer.isBuffer(buf) || buf.length < 22)
    throw new Error('Invalid ZIP buffer: too small')

  const minOffset = Math.max(0, buf.length - 65557)
  let eocdOffset = -1
  for (let i = buf.length - 22; i >= minOffset; i--) {
    if (buf.readUInt32LE(i) === 0x06054b50) {
      const commentLen = buf.readUInt16LE(i + 20)
      if (i + 22 + commentLen === buf.length) {
        eocdOffset = i
        break
      }
      if (eocdOffset === -1)
        eocdOffset = i
    }
  }
  if (eocdOffset === -1)
    throw new Error('Invalid ZIP archive: End of Central Directory not found')

  let totalEntries = buf.readUInt16LE(eocdOffset + 10)
  let cdSize = buf.readUInt32LE(eocdOffset + 12)
  let cdOffset = buf.readUInt32LE(eocdOffset + 16)

  // Check for ZIP64 End of Central Directory Locator (0x07064b50) immediately before EOCD
  if (eocdOffset >= 20 && buf.readUInt32LE(eocdOffset - 20) === 0x07064b50) {
    const z64EocdOffset = Number(buf.readBigUInt64LE(eocdOffset - 12))
    if (z64EocdOffset >= 0 && z64EocdOffset + 56 <= buf.length && buf.readUInt32LE(z64EocdOffset) === 0x06064b50) {
      totalEntries = Number(buf.readBigUInt64LE(z64EocdOffset + 32))
      cdSize = Number(buf.readBigUInt64LE(z64EocdOffset + 40))
      cdOffset = Number(buf.readBigUInt64LE(z64EocdOffset + 48))
    }
  }

  const results = []
  let pos = cdOffset
  const cdEnd = Math.min(buf.length, cdOffset + cdSize)

  for (let idx = 0; idx < totalEntries && pos + 46 <= cdEnd; idx++) {
    const sig = buf.readUInt32LE(pos)
    if (sig !== 0x02014b50)
      throw new Error(`Invalid ZIP Central Directory signature at offset ${pos}`)

    const method = buf.readUInt16LE(pos + 10)
    let compSize = buf.readUInt32LE(pos + 20)
    let uncompSize = buf.readUInt32LE(pos + 24)
    const nameLen = buf.readUInt16LE(pos + 28)
    const extraLen = buf.readUInt16LE(pos + 30)
    const commentLen = buf.readUInt16LE(pos + 32)
    let localHeaderOffset = buf.readUInt32LE(pos + 42)

    const nameStart = pos + 46
    const extraStart = nameStart + nameLen
    const entryName = buf.subarray(nameStart, extraStart).toString('utf8')

    // Parse ZIP64 extended information extra field (0x0001) if any field is 0xFFFFFFFF
    let ePos = extraStart
    const extraEnd = Math.min(buf.length, extraStart + extraLen)
    while (ePos + 4 <= extraEnd) {
      const headerId = buf.readUInt16LE(ePos)
      const dataSize = buf.readUInt16LE(ePos + 2)
      const fieldEnd = Math.min(extraEnd, ePos + 4 + dataSize)
      if (headerId === 0x0001) {
        let zPos = ePos + 4
        if (uncompSize === 0xffffffff && zPos + 8 <= fieldEnd) {
          uncompSize = Number(buf.readBigUInt64LE(zPos))
          zPos += 8
        }
        if (compSize === 0xffffffff && zPos + 8 <= fieldEnd) {
          compSize = Number(buf.readBigUInt64LE(zPos))
          zPos += 8
        }
        if (localHeaderOffset === 0xffffffff && zPos + 8 <= fieldEnd) {
          localHeaderOffset = Number(buf.readBigUInt64LE(zPos))
        }
        break
      }
      ePos = fieldEnd
    }

    pos = extraStart + extraLen + commentLen

    if (entryName.endsWith('/') || !/\.jsonl$/i.test(entryName) || entryName.startsWith('__MACOSX/'))
      continue

    if (localHeaderOffset + 30 > buf.length || buf.readUInt32LE(localHeaderOffset) !== 0x04034b50)
      throw new Error(`Invalid ZIP Local File Header for entry "${entryName}"`)

    const lhNameLen = buf.readUInt16LE(localHeaderOffset + 26)
    const lhExtraLen = buf.readUInt16LE(localHeaderOffset + 28)
    const dataStart = localHeaderOffset + 30 + lhNameLen + lhExtraLen
    const dataEnd = dataStart + compSize
    if (dataEnd > buf.length)
      throw new Error(`Truncated ZIP entry "${entryName}"`)

    const compressed = buf.subarray(dataStart, dataEnd)
    let raw
    if (method === 0) {
      raw = compressed
    } else if (method === 8) {
      raw = inflateRawSync(compressed)
    } else {
      throw new Error(`Unsupported ZIP compression method ${method} for "${entryName}"`)
    }

    let content = raw.toString('utf8')
    if (content.charCodeAt(0) === 0xfeff)
      content = content.slice(1)

    results.push({ name: entryName, content })
  }

  return results
}

// ---------------------------------------------------------------------------
// Input Loader & Fight Parsing
// ---------------------------------------------------------------------------

function parseFilenameMeta(fileName) {
  const base = basename(fileName, '.jsonl')
  // Expected: yyyyMMdd_HHmmss_T{territoryId}_{jobCode}_{seq:D4}
  const match = /^(\d{4})(\d{2})(\d{2})_(\d{2})(\d{2})(\d{2})_T(\d+)_([^_]+)_(\d+)$/i.exec(base)
  if (!match)
    return { fightId: base, fileTimestampMs: 0, territoryId: null, jobCode: null, fileSeq: 0 }

  const [, y, mo, d, h, mi, s, tid, jobCode, seq] = match
  const ts = Date.UTC(Number(y), Number(mo) - 1, Number(d), Number(h), Number(mi), Number(s))
  return {
    fightId: base,
    fileTimestampMs: Number.isFinite(ts) ? ts : 0,
    territoryId: Number(tid),
    jobCode: jobCode.toUpperCase(),
    fileSeq: Number(seq),
  }
}

export function parseCombatLogContent(content, sourceName, mtimeMs = 0) {
  const lines = content.split(/\r?\n/)
  const events = []
  const parseWarnings = []

  for (let i = 0; i < lines.length; i++) {
    const trimmed = lines[i].trim()
    if (!trimmed)
      continue
    try {
      const obj = JSON.parse(trimmed)
      if (obj && typeof obj === 'object')
        events.push(obj)
    } catch (err) {
      parseWarnings.push({ line: i + 1, error: err.message })
    }
  }

  const startEv = events.find(e => e.ev === 'combat.start')
  const endEv = [...events].reverse().find(e => e.ev === 'combat.end')
  const startD = startEv?.d ?? {}
  const endD = endEv?.d ?? {}
  const fileMeta = parseFilenameMeta(sourceName)

  const countsByLevel = { dbg: 0, inf: 0, wrn: 0, err: 0 }
  const countsByCategory = Object.fromEntries(CATEGORIES.map(c => [c, 0]))
  let droppedEventsFromLines = 0

  for (const ev of events) {
    if (ev.ev === 'combat.start' || ev.ev === 'combat.end')
      continue
    if (ev.lvl && countsByLevel[ev.lvl] !== undefined)
      countsByLevel[ev.lvl]++
    if (ev.cat && countsByCategory[ev.cat] !== undefined)
      countsByCategory[ev.cat]++
    if (ev.ev === 'log.dropped' && typeof ev.d?.dropped === 'number')
      droppedEventsFromLines += ev.d.dropped
  }

  const startedAtUtc = startD.startedAtUtc ?? null
  const startedAtMs = startedAtUtc ? Date.parse(startedAtUtc) : 0
  const sortTimestampMs = Number.isFinite(startedAtMs) && startedAtMs > 0
    ? startedAtMs
    : (fileMeta.fileTimestampMs || mtimeMs || 0)

  const firstEvent = events[0]
  const lastEvent = events[events.length - 1]
  const inferredDurationMs = firstEvent && lastEvent
    ? Math.max(0, (lastEvent.m ?? 0) - (firstEvent.m ?? 0))
    : 0

  const durationMs = typeof endD.durationMs === 'number' ? endD.durationMs : inferredDurationMs
  const droppedEvents = typeof endD.droppedEvents === 'number'
    ? Math.max(endD.droppedEvents, droppedEventsFromLines)
    : droppedEventsFromLines

  const meta = {
    sourceName,
    fileName: basename(sourceName),
    fightId: startD.fightId ?? fileMeta.fightId,
    schemaVersion: startD.schemaVersion ?? 1,
    startedAtUtc,
    endedAtUtc: endD.endedAtUtc ?? null,
    sortTimestampMs,
    fileSeq: fileMeta.fileSeq,
    coreVersion: startD.coreVersion ?? null,
    territoryId: startD.territoryId ?? fileMeta.territoryId,
    contentId: startD.contentId ?? null,
    dutyName: startD.dutyName ?? null,
    jobId: startD.jobId ?? null,
    jobCode: startD.jobCode ?? fileMeta.jobCode ?? startD.jobId ?? null,
    rotationKey: startD.rotationKey ?? null,
    rotationName: startD.rotationName ?? null,
    runtimeSessionId: startD.runtimeSessionId ?? null,
    trigger: startD.trigger ?? null,
    encounterTimeline: endD.encounterTimeline ?? startD.encounterTimeline ?? null,
    jobTimeline: endD.jobTimeline ?? startD.jobTimeline ?? null,
    verboseLog: startD.verboseLog ?? null,
    aoeEnabled: typeof startD.aoeEnabled === 'boolean' ? startD.aoeEnabled : null,
    burstEnabled: typeof startD.burstEnabled === 'boolean' ? startD.burstEnabled : null,
    autoMitigation: typeof startD.autoMitigation === 'boolean' ? startD.autoMitigation : null,
    autoInterrupt: typeof startD.autoInterrupt === 'boolean' ? startD.autoInterrupt : null,
    proactiveAttack: typeof startD.proactiveAttack === 'boolean' ? startD.proactiveAttack : null,
    dutyMode: typeof startD.dutyMode === 'string' ? startD.dutyMode : null,
    weatherId: typeof startD.weatherId === 'number' ? startD.weatherId : null,
    endReason: endD.endReason ?? (endEv ? 'unknown' : 'incomplete'),
    hadCombat: typeof endD.hadCombat === 'boolean'
      ? endD.hadCombat
      : events.some(e => typeof e.t === 'number' && e.t >= 0),
    durationMs,
    totalLines: events.length,
    totalEvents: typeof endD.totalEvents === 'number' ? endD.totalEvents : events.length,
    droppedEvents,
    countsByLevel: endD.countsByLevel ?? countsByLevel,
    countsByCategory: endD.countsByCategory ?? countsByCategory,
    observedCountsByLevel: countsByLevel,
    observedCountsByCategory: countsByCategory,
    finalPhaseId: endD.finalPhaseId ?? lastEvent?.phase ?? null,
    finalPhaseElapsedMs: endD.finalPhaseElapsedMs ?? lastEvent?.pt ?? null,
    parseWarnings,
  }

  return { meta, events }
}

/**
 * Loads all fights from a `.jsonl` file, directory (`*.jsonl` or `<dir>/combats/*.jsonl`), or `.zip` archive.
 * Returned array is sorted newest-first.
 */
export function loadCombatLogs(target) {
  const resolved = resolve(target)
  if (!existsSync(resolved))
    throw new Error(`Target path does not exist: ${target}`)

  const st = statSync(resolved)
  const fights = []

  if (st.isFile()) {
    const ext = extname(resolved).toLowerCase()
    if (ext === '.zip') {
      const entries = readJsonlEntriesFromZipBuffer(readFileSync(resolved))
      for (const entry of entries)
        fights.push(parseCombatLogContent(entry.content, entry.name))
    } else if (ext === '.jsonl') {
      let text = readFileSync(resolved, 'utf8')
      if (text.charCodeAt(0) === 0xfeff)
        text = text.slice(1)
      fights.push(parseCombatLogContent(text, basename(resolved), st.mtimeMs))
    } else {
      throw new Error(`Unsupported file extension "${ext}" (expected .jsonl or .zip)`)
    }
  } else if (st.isDirectory()) {
    const candidateDirs = [resolved]
    const combatsSub = join(resolved, 'combats')
    if (existsSync(combatsSub) && statSync(combatsSub).isDirectory())
      candidateDirs.push(combatsSub)

    const seen = new Set()
    for (const dir of candidateDirs) {
      for (const entry of readdirSync(dir, { withFileTypes: true })) {
        if (!entry.isFile() || !/\.jsonl$/i.test(entry.name))
          continue
        const fullPath = join(dir, entry.name)
        if (seen.has(fullPath))
          continue
        seen.add(fullPath)
        const fst = statSync(fullPath)
        let text = readFileSync(fullPath, 'utf8')
        if (text.charCodeAt(0) === 0xfeff)
          text = text.slice(1)
        fights.push(parseCombatLogContent(text, entry.name, fst.mtimeMs))
      }
    }
  } else {
    throw new Error(`Unsupported path type: ${target}`)
  }

  fights.sort((a, b) => {
    if (b.meta.sortTimestampMs !== a.meta.sortTimestampMs)
      return b.meta.sortTimestampMs - a.meta.sortTimestampMs
    if (b.meta.fileSeq !== a.meta.fileSeq)
      return b.meta.fileSeq - a.meta.fileSeq
    return b.meta.fileName.localeCompare(a.meta.fileName)
  })

  return fights
}

export function selectFight(fights, fightIndex = 1) {
  if (fights.length === 0)
    throw new Error('No combat log (.jsonl) files found in target')
  const idx = Number(fightIndex)
  if (!Number.isInteger(idx) || idx < 1 || idx > fights.length)
    throw new Error(`Invalid --fight ${fightIndex}: available range is 1..${fights.length}`)
  return { fight: fights[idx - 1], index: idx }
}

// ---------------------------------------------------------------------------
// Time Parsing & Formatting
// ---------------------------------------------------------------------------

/**
 * Parses time strings: integer/float ms (`1500`, `-3000`), seconds (`12.5s`),
 * milliseconds (`1250ms`), or `m:ss(.xxx)` / `h:mm:ss(.xxx)` (`1:23.4`, `-0:05.0`).
 */
export function parseTimeSpec(raw) {
  if (raw === undefined || raw === null)
    return undefined
  const s = String(raw).trim()
  if (!s)
    throw new Error('Empty time value')

  const sign = s.startsWith('-') ? -1 : 1
  const body = s.startsWith('-') || s.startsWith('+') ? s.slice(1) : s

  if (/^\d+(?:\.\d+)?ms$/i.test(body))
    return Math.round(sign * Number(body.slice(0, -2)))

  if (/^\d+(?:\.\d+)?s$/i.test(body))
    return Math.round(sign * Number(body.slice(0, -1)) * 1000)

  if (body.includes(':')) {
    const parts = body.split(':').map(Number)
    if (parts.some(n => !Number.isFinite(n)))
      throw new Error(`Invalid time notation: "${raw}"`)
    let seconds = 0
    if (parts.length === 2)
      seconds = parts[0] * 60 + parts[1]
    else if (parts.length === 3)
      seconds = parts[0] * 3600 + parts[1] * 60 + parts[2]
    else
      throw new Error(`Invalid time notation: "${raw}"`)
    return Math.round(sign * seconds * 1000)
  }

  const num = Number(s)
  if (!Number.isFinite(num))
    throw new Error(`Invalid time notation: "${raw}"`)
  return Math.round(num)
}

export function formatTimeMs(ms) {
  if (typeof ms !== 'number' || !Number.isFinite(ms))
    return '-'
  const sign = ms < 0 ? '-' : ''
  const abs = Math.abs(Math.round(ms))
  const totalSec = Math.floor(abs / 1000)
  const remMs = abs % 1000
  const mins = Math.floor(totalSec / 60)
  const secs = totalSec % 60
  return `${sign}${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}.${String(remMs).padStart(3, '0')}`
}

export function formatDuration(ms) {
  if (typeof ms !== 'number' || !Number.isFinite(ms))
    return '-'
  if (ms < 1000)
    return `${ms}ms`
  const sec = ms / 1000
  if (sec < 60)
    return `${sec.toFixed(1)}s`
  const mins = Math.floor(sec / 60)
  const rem = sec % 60
  return `${mins}m${rem.toFixed(1).padStart(4, '0')}s`
}

// ---------------------------------------------------------------------------
// Pattern Matching & Formatting Helpers
// ---------------------------------------------------------------------------

function globToRegex(pattern) {
  const escaped = pattern.replace(/[.+^${}()|[\]\\]/g, '\\$&').replace(/\*/g, '.*').replace(/\?/g, '.')
  return new RegExp(`^${escaped}$`, 'i')
}

function matchesGlobOrList(value, csvPattern) {
  if (!csvPattern)
    return true
  const val = String(value ?? '')
  const parts = csvPattern.split(',').map(p => p.trim()).filter(Boolean)
  return parts.some(p => (p.includes('*') || p.includes('?') ? globToRegex(p).test(val) : val.toLowerCase() === p.toLowerCase()))
}

function matchesLevel(lvl, spec) {
  if (!spec)
    return true
  const parts = spec.split(',').map(p => p.trim().toLowerCase()).filter(Boolean)
  return parts.some(p => {
    if (p.endsWith('+') && LEVEL_RANK[p.slice(0, -1)] !== undefined)
      return (LEVEL_RANK[lvl] ?? -1) >= LEVEL_RANK[p.slice(0, -1)]
    return lvl === p
  })
}

function matchesAction(ev, actionFilter) {
  if (!actionFilter)
    return true
  const needle = String(actionFilter).trim().toLowerCase()
  const isNumeric = /^\d+$/.test(needle)
  const d = ev.d
  if (d && typeof d === 'object') {
    const idCandidates = [d.actionId, d.resolvedId, d.id, d.spellId]
    const nameCandidates = [d.actionName, d.name, d.action, d.skill, d.ability, d.command, d.hotkey, d.hotkeyKey]
    for (const c of idCandidates) {
      if (c !== undefined && c !== null && String(c).toLowerCase() === needle)
        return true
    }
    for (const c of nameCandidates) {
      if (c !== undefined && c !== null && String(c).toLowerCase().includes(needle))
        return true
    }
    const serialized = JSON.stringify(d).toLowerCase()
    if (isNumeric ? new RegExp(`\\b${needle}\\b`).test(serialized) : serialized.includes(needle))
      return true
  }
  if (ev.msg) {
    const msgLower = ev.msg.toLowerCase()
    return isNumeric ? new RegExp(`\\b${needle}\\b`).test(msgLower) : msgLower.includes(needle)
  }
  return false
}

function flattenPayload(d, prefix = '', out = []) {
  if (!d || typeof d !== 'object')
    return out
  for (const [k, v] of Object.entries(d)) {
    const key = prefix ? `${prefix}.${k}` : k
    if (v === null || v === undefined) {
      continue
    } else if (Array.isArray(v)) {
      out.push(`${key}=${JSON.stringify(v)}`)
    } else if (typeof v === 'object') {
      flattenPayload(v, key, out)
    } else if (typeof v === 'string') {
      const clean = v.length > 80 ? `${v.slice(0, 77)}...` : v
      out.push(/\s/.test(clean) ? `${key}="${clean}"` : `${key}=${clean}`)
    } else {
      out.push(`${key}=${v}`)
    }
  }
  return out
}

function formatCompactLine(ev, marker = '') {
  const prefix = marker ? `${marker} ` : ''
  const seq = `#${ev.seq ?? '?'}`
  const t = formatTimeMs(ev.t)
  const lvl = ev.lvl ?? '-'
  const cat = ev.cat ?? '-'
  const id = ev.ev ?? '-'
  const phase = ev.phase ? ` [${ev.phase}@${formatTimeMs(ev.pt ?? 0)}]` : ''
  const src = ev.src ? ` (${ev.src})` : ''
  const msg = ev.msg ? ` "${ev.msg}"` : ''
  const dPairs = ev.d ? flattenPayload(ev.d).join(' ') : ''
  const dStr = dPairs ? ` {${dPairs}}` : ''
  return `${prefix}${seq} ${t} ${lvl} ${cat} ${id}${phase}${src}${msg}${dStr}`
}

function renderTable(headers, rows) {
  if (rows.length === 0)
    return ''
  const widths = headers.map((h, i) => Math.max(h.length, ...rows.map(r => String(r[i] ?? '').length)))
  const fmtRow = cols => cols.map((c, i) => String(c ?? '').padEnd(widths[i])).join('  ').trimEnd()
  return [
    fmtRow(headers),
    widths.map(w => '-'.repeat(w)).join('  '),
    ...rows.map(fmtRow),
  ].join('\n')
}

// ---------------------------------------------------------------------------
// Phase Progression & Summary
// ---------------------------------------------------------------------------

export function buildPhaseProgression(fight) {
  const { meta, events } = fight
  const phases = []
  let active = null

  const closeActive = (exitT, exitReason = null) => {
    if (!active)
      return
    active.exitT = exitT
    active.durationMs = typeof exitT === 'number' && typeof active.enterT === 'number'
      ? Math.max(0, exitT - active.enterT)
      : null
    if (exitReason && !active.exitReason)
      active.exitReason = exitReason
    phases.push(active)
    active = null
  }

  for (const ev of events) {
    if (ev.ev === 'enc.phase.enter' || ev.ev === 'enc.phase.transition') {
      const nextPhase = ev.d?.toPhase ?? ev.d?.phaseId ?? ev.d?.phase ?? ev.phase
      if (active && active.phaseId !== nextPhase)
        closeActive(ev.t, ev.d?.reason ?? ev.d?.trigger ?? ev.ev)
      if (!active || active.phaseId !== nextPhase) {
        active = {
          phaseId: nextPhase ?? '(unknown)',
          enterT: ev.t,
          exitT: null,
          durationMs: null,
          trigger: ev.d?.trigger ?? ev.d?.reason ?? ev.ev,
          exitReason: null,
          eventCount: 0,
        }
      }
    } else if (ev.ev === 'enc.phase.reset') {
      closeActive(ev.t, 'reset')
    } else if (ev.phase && (!active || active.phaseId !== ev.phase)) {
      closeActive(ev.t, 'implicit_switch')
      active = {
        phaseId: ev.phase,
        enterT: ev.t,
        exitT: null,
        durationMs: null,
        trigger: 'observed',
        exitReason: null,
        eventCount: 0,
      }
    }

    if (active)
      active.eventCount++
  }

  const lastT = events.length > 0 ? events[events.length - 1].t : 0
  closeActive(lastT, meta.endReason)
  return phases
}

export function buildTrustAnalysis(events) {
  const contexts = []
  const loads = []
  const compiles = []
  const flowProgress = []
  const phaseTransitions = []
  const blackboardKeyCounts = {}
  const blackboardSamples = []
  let blackboardWriteCount = 0
  let blackboardResetCount = 0
  let slotAssignCount = 0
  const slotRebinds = []
  let movePlanCount = 0
  let sprintPlanCount = 0
  const guardFallbacks = []
  const unplannedHits = []
  const unplannedByActionMap = new Map()
  const terrainDiffs = []
  const arenaMismatches = []
  const arenaMismatchKinds = {}
  let eventCount = 0

  for (const ev of events) {
    const isTrust = ev.cat === 'trust'
      || ev.cat === 'mechanics'
      || (typeof ev.ev === 'string' && (ev.ev.startsWith('trust.') || ev.ev.startsWith('enc.bb.') || ev.ev.startsWith('mechanics.')))
    if (!isTrust)
      continue
    eventCount++
    const d = ev.d ?? {}

    switch (ev.ev) {
      case 'trust.context':
      case 'mechanics.context': {
        contexts.push({
          seq: ev.seq ?? null,
          t: ev.t ?? 0,
          phase: ev.phase ?? null,
          dutyKey: d.dutyKey ?? null,
          scriptState: d.scriptState ?? null,
          activeModule: d.activeModule ?? null,
          stageId: d.stageId ?? null,
          controlMovement: typeof d.controlMovement === 'boolean' ? d.controlMovement : null,
          bossEngaged: typeof d.bossEngaged === 'boolean' ? d.bossEngaged : null,
          arenaGateAllows: typeof d.arenaGateAllows === 'boolean' ? d.arenaGateAllows : null,
          arena: d.arena ?? null,
        })
        break
      }
      case 'trust.load':
      case 'mechanics.load': {
        const elapsedMs = typeof d.elapsedMs === 'number' && Number.isFinite(d.elapsedMs) ? d.elapsedMs : 0
        const ok = d.ok !== false && ev.lvl !== 'err' && ev.lvl !== 'wrn'
        loads.push({
          seq: ev.seq ?? null,
          t: ev.t ?? 0,
          packId: d.packId ?? d.moduleId ?? d.id ?? null,
          territoryId: d.territoryId ?? null,
          kind: d.kind ?? null,
          ok,
          elapsedMs,
          error: d.error ?? (ok ? null : ev.msg ?? null),
        })
        break
      }
      case 'trust.compile':
      case 'mechanics.compile': {
        const elapsedMs = typeof d.elapsedMs === 'number' && Number.isFinite(d.elapsedMs) ? d.elapsedMs : 0
        const ok = d.ok !== false && ev.lvl !== 'err'
        compiles.push({
          seq: ev.seq ?? null,
          t: ev.t ?? 0,
          targetId: d.targetId ?? d.id ?? null,
          ok,
          elapsedMs,
          diagnostics: typeof d.diagnostics === 'number' ? d.diagnostics : 0,
          error: d.error ?? (ok ? null : ev.msg ?? null),
        })
        break
      }
      case 'trust.flow.node': {
        flowProgress.push({
          seq: ev.seq ?? null,
          t: ev.t ?? 0,
          phase: ev.phase ?? null,
          nodeId: d.nodeId ?? null,
          nodeKind: d.nodeKind ?? null,
          status: d.status ?? null,
          nextNodeId: d.nextNodeId ?? null,
          reason: d.reason ?? ev.msg ?? null,
        })
        break
      }
      case 'trust.phase':
      case 'mechanics.phase': {
        phaseTransitions.push({
          seq: ev.seq ?? null,
          t: ev.t ?? 0,
          fromPhase: d.fromPhase ?? null,
          toPhase: d.toPhase ?? ev.phase ?? null,
          trigger: d.trigger ?? null,
          phaseElapsedMs: d.phaseElapsedMs ?? ev.pt ?? null,
        })
        break
      }
      case 'trust.bb.write':
      case 'enc.bb.write': {
        blackboardWriteCount++
        const key = String(d.key ?? '(unnamed)')
        blackboardKeyCounts[key] = (blackboardKeyCounts[key] ?? 0) + 1
        if (blackboardSamples.length < 20) {
          blackboardSamples.push({
            seq: ev.seq ?? null,
            t: ev.t ?? 0,
            phase: ev.phase ?? null,
            kind: d.kind ?? null,
            key,
            val: d.val ?? null,
            entityId: d.entityId ?? null,
            runGen: d.runGen ?? null,
          })
        }
        break
      }
      case 'trust.bb.reset':
      case 'enc.bb.reset': {
        blackboardResetCount++
        break
      }
      case 'trust.slot.assign':
      case 'mechanics.slot.assign': {
        slotAssignCount++
        break
      }
      case 'trust.slot.rebind':
      case 'mechanics.slot.rebind': {
        slotRebinds.push({
          seq: ev.seq ?? null,
          t: ev.t ?? 0,
          phase: ev.phase ?? null,
          mechanic: d.mechanic ?? null,
          oldSlot: d.oldSlot ?? null,
          newSlot: d.newSlot ?? null,
          spot: d.spot ?? null,
          reason: d.reason ?? ev.msg ?? null,
        })
        break
      }
      case 'trust.move.plan':
      case 'mechanics.move.plan': {
        movePlanCount++
        break
      }
      case 'trust.sprint.plan':
      case 'mechanics.sprint.plan': {
        sprintPlanCount++
        break
      }
      case 'trust.guard.fallback':
      case 'mechanics.guard.fallback': {
        guardFallbacks.push({
          seq: ev.seq ?? null,
          t: ev.t ?? 0,
          phase: ev.phase ?? null,
          reason: d.reason ?? ev.msg ?? null,
          elapsedMs: typeof d.elapsedMs === 'number' ? d.elapsedMs : 0,
          budgetMs: typeof d.budgetMs === 'number' ? d.budgetMs : 0,
          breaches: typeof d.breaches === 'number' ? d.breaches : 1,
          fallbackLevel: d.fallbackLevel ?? null,
        })
        break
      }
      case 'trust.hit.unplanned':
      case 'mechanics.hit.unplanned': {
        const actionId = Number(d.actionId ?? 0)
        const actionName = d.actionName ?? (actionId > 0 ? `Action#${actionId}` : 'UnknownAction')
        const damage = typeof d.damage === 'number' && Number.isFinite(d.damage) ? d.damage : 0
        const sourceDataId = typeof d.sourceDataId === 'number' ? d.sourceDataId : null
        const mechanicHint = d.mechanicHint ?? ev.msg ?? null
        const coverage = d.coverage ?? null
        const castObj = d.cast && typeof d.cast === 'object' ? d.cast : null
        const solverObj = d.solver && typeof d.solver === 'object' ? d.solver : null
        const hazardsArr = Array.isArray(d.hazards) ? d.hazards : null
        const statusesArr = Array.isArray(d.playerStatuses) ? d.playerStatuses : null
        const hit = {
          seq: ev.seq ?? null,
          t: ev.t ?? 0,
          phase: ev.phase ?? null,
          pt: ev.pt ?? null,
          actionId,
          actionName,
          sourceEntityId: d.sourceEntityId ?? null,
          sourceDataId,
          sourceName: d.sourceName ?? null,
          damage,
          mechanicHint,
          hitKind: d.hitKind ?? null,
          coverage,
          solverState: d.solverState ?? null,
          activeModule: d.activeModule ?? null,
          cast: castObj,
          solver: solverObj,
          arena: d.arena && typeof d.arena === 'object' ? d.arena : null,
          activeHazardCount: typeof d.activeHazardCount === 'number' ? d.activeHazardCount : null,
          matchingHazardCount: typeof d.matchingHazardCount === 'number' ? d.matchingHazardCount : null,
          hazards: hazardsArr,
          playerStatuses: statusesArr,
          playerX: typeof d.playerX === 'number' ? d.playerX : null,
          playerZ: typeof d.playerZ === 'number' ? d.playerZ : null,
        }
        unplannedHits.push(hit)

        const bucket = unplannedByActionMap.get(actionId) ?? {
          actionId,
          actionName,
          count: 0,
          totalDamage: 0,
          maxDamage: 0,
          phases: new Set(),
          sourceDataIds: new Set(),
          mechanicHints: new Set(),
          coverages: new Set(),
          castSummary: null,
          minMatchedSdf: null,
          matchedHazardKind: null,
          lastSolverState: null,
          lastSolverTier: null,
          lastMovementOwner: null,
          samples: [],
        }
        bucket.count++
        bucket.totalDamage += damage
        if (damage > bucket.maxDamage)
          bucket.maxDamage = damage
        if ((!bucket.actionName || bucket.actionName.startsWith('Action#')) && actionName)
          bucket.actionName = actionName
        if (ev.phase)
          bucket.phases.add(ev.phase)
        if (sourceDataId !== null && sourceDataId > 0)
          bucket.sourceDataIds.add(sourceDataId)
        if (mechanicHint)
          bucket.mechanicHints.add(String(mechanicHint))
        if (coverage)
          bucket.coverages.add(String(coverage))
        if (!bucket.castSummary && castObj) {
          bucket.castSummary = {
            castType: castObj.castType ?? null,
            effectRange: castObj.effectRange ?? null,
            xAxis: castObj.xAxis ?? null,
            omenId: castObj.omenId ?? null,
            castTotalMs: castObj.castTotalMs ?? null,
          }
        }
        if (hazardsArr) {
          for (const h of hazardsArr) {
            if (h && Number(h.actionId ?? 0) === actionId && typeof h.sdf === 'number' && Number.isFinite(h.sdf)) {
              if (bucket.minMatchedSdf === null || h.sdf < bucket.minMatchedSdf) {
                bucket.minMatchedSdf = h.sdf
                bucket.matchedHazardKind = h.kind ?? null
              }
            }
          }
        }
        if (hit.solverState)
          bucket.lastSolverState = hit.solverState
        if (solverObj?.tier)
          bucket.lastSolverTier = solverObj.tier
        if (solverObj?.movementOwner)
          bucket.lastMovementOwner = solverObj.movementOwner
        if (bucket.samples.length < 5)
          bucket.samples.push(hit)
        unplannedByActionMap.set(actionId, bucket)
        break
      }
      case 'trust.terrain.diff': {
        terrainDiffs.push({
          seq: ev.seq ?? null,
          t: ev.t ?? 0,
          phase: ev.phase ?? null,
          dutyKey: d.dutyKey ?? null,
          stageId: d.stageId ?? null,
          mapEffects: Array.isArray(d.mapEffects) ? d.mapEffects : (d.mapEffects ?? null),
          disappearedCells: typeof d.disappearedCells === 'number' ? d.disappearedCells : 0,
          disappearedAabb: d.disappearedAabb ?? null,
          restoredCells: typeof d.restoredCells === 'number' ? d.restoredCells : 0,
          restoredAabb: d.restoredAabb ?? null,
          reachableCells: typeof d.reachableCells === 'number' ? d.reachableCells : null,
          disconnectedCells: typeof d.disconnectedCells === 'number' ? d.disconnectedCells : 0,
        })
        break
      }
      case 'trust.arena_mismatch': {
        const kind = d.kind ?? 'unknown'
        arenaMismatchKinds[kind] = (arenaMismatchKinds[kind] ?? 0) + 1
        arenaMismatches.push({
          seq: ev.seq ?? null,
          t: ev.t ?? 0,
          phase: ev.phase ?? null,
          dutyKey: d.dutyKey ?? null,
          stageId: d.stageId ?? null,
          kind,
          durationSec: typeof d.durationSec === 'number' && Number.isFinite(d.durationSec) ? d.durationSec : 0,
          playerX: typeof d.playerX === 'number' ? d.playerX : null,
          playerZ: typeof d.playerZ === 'number' ? d.playerZ : null,
          signedDistanceInside: typeof d.signedDistanceInside === 'number' ? d.signedDistanceInside : null,
          insideBlockedCells: typeof d.insideBlockedCells === 'number' ? d.insideBlockedCells : null,
          arenaKind: d.arenaKind ?? null,
        })
        break
      }
    }
  }

  const byAction = [...unplannedByActionMap.values()]
    .map(b => {
      const phases = [...b.phases]
      const sourceDataIds = [...b.sourceDataIds]
      const mechanicHints = [...b.mechanicHints]
      const coverages = [...b.coverages]
      const phasePart = phases.length > 0 ? ` in phase [${phases.join(', ')}]` : ''
      const sourcePart = sourceDataIds.length > 0 ? ` (sourceDataId=${sourceDataIds.join(',')})` : ''
      const hintPart = mechanicHints.length > 0 ? `; hint="${mechanicHints[0]}"` : ''
      const primaryCoverage = coverages[0] ?? null
      const castPart = b.castSummary
        ? ` [CastType=${b.castSummary.castType ?? '?'}, EffectRange=${b.castSummary.effectRange ?? '?'}, XAxis=${b.castSummary.xAxis ?? '?'}, OmenId=${b.castSummary.omenId ?? '?'}, CastTotalMs=${b.castSummary.castTotalMs ?? '?'}]`
        : ''

      let suggestion
      if (!primaryCoverage) {
        suggestion = `Patch encounter module for actionId ${b.actionId} (${b.actionName})${phasePart}${sourcePart}: add or tighten AOE/mechanic avoidance rule${hintPart}`
      }
      else if (primaryCoverage === 'untracked_has_cast') {
        suggestion = `Add cast hazard for actionId ${b.actionId} (${b.actionName})${phasePart}${sourcePart}${castPart}`
      }
      else if (primaryCoverage === 'untracked_no_cast') {
        suggestion = `Event-driven/uncast hit actionId ${b.actionId} (${b.actionName})${phasePart}${sourcePart}: inspect nearby enc.event (Headmarker/Tether/MapEffect/Status)`
      }
      else if (primaryCoverage === 'script_active_hit_outside') {
        const sdfPart = b.minMatchedSdf !== null ? ` (minSdf=${b.minMatchedSdf.toFixed(3)}y, kind=${b.matchedHazardKind ?? '?'})` : ''
        suggestion = `Geometry/origin/facing/margin mismatch for actionId ${b.actionId} (${b.actionName})${phasePart}${sdfPart}${castPart}`
      }
      else if (primaryCoverage === 'script_owned_not_active') {
        suggestion = `Owned by script but inactive on hit for actionId ${b.actionId} (${b.actionName})${phasePart}: check expiry/gating/trigger condition`
      }
      else if (primaryCoverage === 'script_active_hit_inside' || primaryCoverage === 'auto_active_hit_inside') {
        const statePart = `solverState=${b.lastSolverState ?? '?'}, tier=${b.lastSolverTier ?? '?'}, owner=${b.lastMovementOwner ?? '?'}`
        suggestion = `Hit inside active hazard for actionId ${b.actionId} (${b.actionName})${phasePart} (${statePart}): check dodge timing, unavoidable tier, or movement takeover`
      }
      else {
        suggestion = `Review ${primaryCoverage} for actionId ${b.actionId} (${b.actionName})${phasePart}${sourcePart}${hintPart}`
      }

      return {
        actionId: b.actionId,
        actionName: b.actionName,
        count: b.count,
        totalDamage: b.totalDamage,
        maxDamage: b.maxDamage,
        phases,
        sourceDataIds,
        mechanicHints,
        coverages,
        castSummary: b.castSummary,
        suggestion,
        samples: b.samples,
      }
    })
    .sort((a, b) => (b.count - a.count) || (b.maxDamage - a.maxDamage) || (a.actionId - b.actionId))

  const loadTotalMs = loads.reduce((acc, x) => acc + x.elapsedMs, 0)
  const loadMaxMs = loads.reduce((acc, x) => Math.max(acc, x.elapsedMs), 0)
  const compileTotalMs = compiles.reduce((acc, x) => acc + x.elapsedMs, 0)
  const compileMaxMs = compiles.reduce((acc, x) => Math.max(acc, x.elapsedMs), 0)
  const lastFlow = flowProgress.length > 0 ? flowProgress[flowProgress.length - 1] : null
  const latestContext = contexts.length > 0 ? contexts[contexts.length - 1] : null

  return {
    eventCount,
    contexts,
    latestContext,
    loads: {
      count: loads.length,
      failedCount: loads.filter(x => !x.ok).length,
      totalElapsedMs: Number(loadTotalMs.toFixed(2)),
      maxElapsedMs: Number(loadMaxMs.toFixed(2)),
      items: loads,
    },
    compiles: {
      count: compiles.length,
      failedCount: compiles.filter(x => !x.ok).length,
      totalElapsedMs: Number(compileTotalMs.toFixed(2)),
      maxElapsedMs: Number(compileMaxMs.toFixed(2)),
      items: compiles,
    },
    flowNodes: {
      count: flowProgress.length,
      lastNodeId: lastFlow?.nodeId ?? null,
      lastStatus: lastFlow?.status ?? null,
      progress: flowProgress,
    },
    phases: {
      count: phaseTransitions.length,
      transitions: phaseTransitions,
    },
    blackboard: {
      writeCount: blackboardWriteCount,
      resetCount: blackboardResetCount,
      keyCounts: blackboardKeyCounts,
      samples: blackboardSamples,
    },
    slots: {
      assignCount: slotAssignCount,
      rebindCount: slotRebinds.length,
      rebinds: slotRebinds,
    },
    moves: {
      planCount: movePlanCount,
      sprintPlanCount,
    },
    guardFallbacks: {
      count: guardFallbacks.length,
      maxElapsedMs: Number(guardFallbacks.reduce((acc, x) => Math.max(acc, x.elapsedMs), 0).toFixed(3)),
      maxBreaches: guardFallbacks.reduce((acc, x) => Math.max(acc, x.breaches), 0),
      samples: guardFallbacks,
    },
    unplannedHits: {
      total: unplannedHits.length,
      distinctActions: byAction.length,
      items: unplannedHits,
      byAction,
    },
    terrainDiffs: {
      count: terrainDiffs.length,
      totalDisappearedCells: terrainDiffs.reduce((acc, x) => acc + x.disappearedCells, 0),
      totalRestoredCells: terrainDiffs.reduce((acc, x) => acc + x.restoredCells, 0),
      maxDisconnectedCells: terrainDiffs.reduce((acc, x) => Math.max(acc, x.disconnectedCells), 0),
      items: terrainDiffs,
    },
    arenaMismatches: {
      count: arenaMismatches.length,
      kinds: arenaMismatchKinds,
      maxDurationSec: Number(arenaMismatches.reduce((acc, x) => Math.max(acc, x.durationSec), 0).toFixed(3)),
      items: arenaMismatches,
    },
  }
}

export function buildFightSummary(fight, options = {}) {
  const { meta, events } = fight
  const phases = buildPhaseProgression(fight)

  const actionStats = {
    submitOk: 0,
    submitFail: 0,
    attemptCount: 0,
    castCancel: 0,
    castBlock: 0,
    noDecision: 0,
    opener: 0,
    execGate: 0,
    execNotUsable: 0,
    execResolveMiss: 0,
    burstSuppress: 0,
    schedFault: 0,
    topSubmittedActions: [],
    failReasons: {},
  }
  const planStats = { transition: 0, wait: 0, windowBlocked: 0 }
  const reqStats = {
    manualEnqueue: 0,
    manualDrop: 0,
    accept: 0,
    reject: 0,
    expire: 0,
    cmdFault: 0,
    mitTrigger: 0,
    mitSkip: 0,
    kbTrigger: 0,
  }
  const targetStats = { switchCount: 0, rejectCount: 0, resolveFail: 0, overrideCount: 0, enemyListUnavailable: 0, rejectReasons: {} }
  const frameStats = { skip: 0, eventLoss: 0, gaugeDrop: 0, gaugeAnomaly: 0 }
  const makeToggleSummary = (initial) => ({
    initial: typeof initial === 'boolean' ? initial : null,
    final: typeof initial === 'boolean' ? initial : null,
    everDisabled: initial === false,
    changes: [],
  })
  const toggles = {
    aoeEnabled: makeToggleSummary(meta.aoeEnabled),
    burstEnabled: makeToggleSummary(meta.burstEnabled),
    autoMitigation: makeToggleSummary(meta.autoMitigation),
    autoInterrupt: makeToggleSummary(meta.autoInterrupt),
    proactiveAttack: makeToggleSummary(meta.proactiveAttack),
    dutyMode: {
      initial: meta.dutyMode ?? null,
      final: meta.dutyMode ?? null,
    },
  }
  const toggleByName = {
    aoe: toggles.aoeEnabled,
    burst: toggles.burstEnabled,
    autoMitigation: toggles.autoMitigation,
    autoInterrupt: toggles.autoInterrupt,
    proactiveAttack: toggles.proactiveAttack,
  }
  const timelineStats = {
    encounterTimeline: meta.encounterTimeline,
    jobTimeline: meta.jobTimeline,
    encLoads: [],
    jobLoads: [],
    jobCompiles: [],
    phaseSyncs: 0,
    largeSyncDrifts: 0,
    sensorErrors: 0,
    sensorTrips: 0,
    scriptErrors: 0,
    scriptTrips: 0,
    jobDispatches: 0,
    jobDrops: 0,
    holdBursts: 0,
  }

  const submittedActionCounts = new Map()
  const anomalyBuckets = new Map()

  const addAnomaly = (ev) => {
    const detail = ev.d?.reason ?? ev.d?.code ?? ev.d?.error ?? ev.msg ?? ''
    const key = `${ev.lvl}|${ev.cat}|${ev.ev}|${detail}`
    const existing = anomalyBuckets.get(key)
    if (existing) {
      existing.count++
      existing.lastT = ev.t
    } else {
      anomalyBuckets.set(key, {
        lvl: ev.lvl,
        cat: ev.cat,
        ev: ev.ev,
        detail: String(detail),
        count: 1,
        firstT: ev.t,
        lastT: ev.t,
      })
    }
  }

  for (const ev of events) {
    const d = ev.d ?? {}
    switch (ev.ev) {
      case 'sched.submit.ok': {
        actionStats.submitOk++
        const label = d.actionName ?? d.name ?? d.action ?? (d.actionId !== undefined ? `#${d.actionId}` : null)
        if (label)
          submittedActionCounts.set(String(label), (submittedActionCounts.get(String(label)) ?? 0) + 1)
        break
      }
      case 'sched.submit.fail': {
        actionStats.submitFail++
        const r = String(d.reason ?? d.code ?? ev.msg ?? 'unknown')
        actionStats.failReasons[r] = (actionStats.failReasons[r] ?? 0) + 1
        break
      }
      case 'sched.attempt': actionStats.attemptCount++; break
      case 'sched.cast.cancel': actionStats.castCancel++; break
      case 'sched.cast.block': actionStats.castBlock++; break
      case 'sched.no_decision': actionStats.noDecision++; break
      case 'sched.opener': actionStats.opener++; break
      case 'sched.exec.gate': actionStats.execGate++; break
      case 'sched.exec.not_usable': actionStats.execNotUsable++; break
      case 'sched.exec.resolve_miss': actionStats.execResolveMiss++; break
      case 'sched.burst.suppress': actionStats.burstSuppress++; break
      case 'sched.fault': actionStats.schedFault++; break

      case 'plan.transition': planStats.transition++; break
      case 'plan.wait': planStats.wait++; break
      case 'plan.window_blocked': planStats.windowBlocked++; break

      case 'req.manual.enqueue': reqStats.manualEnqueue++; break
      case 'req.manual.drop': reqStats.manualDrop++; break
      case 'req.accept': reqStats.accept++; break
      case 'req.reject': reqStats.reject++; break
      case 'req.expire': reqStats.expire++; break
      case 'req.cmd.fault': reqStats.cmdFault++; break
      case 'req.mit.trigger': reqStats.mitTrigger++; break
      case 'req.mit.skip': reqStats.mitSkip++; break
      case 'req.kb.trigger': reqStats.kbTrigger++; break

      case 'target.switch': targetStats.switchCount++; break
      case 'target.reject': {
        targetStats.rejectCount++
        const r = String(d.reason ?? d.code ?? ev.msg ?? 'unknown')
        targetStats.rejectReasons[r] = (targetStats.rejectReasons[r] ?? 0) + 1
        break
      }
      case 'target.resolve_fail': targetStats.resolveFail++; break
      case 'target.override': targetStats.overrideCount++; break
      case 'target.enemy_list_unavailable': targetStats.enemyListUnavailable++; break

      case 'frame.skip': frameStats.skip++; break
      case 'frame.event_loss': frameStats.eventLoss++; break
      case 'frame.gauge.drop': frameStats.gaugeDrop++; break
      case 'frame.gauge.anomaly': frameStats.gaugeAnomaly++; break

      case 'enc.load':
        timelineStats.encLoads.push({ t: ev.t, lvl: ev.lvl, msg: ev.msg, ...d })
        if (!timelineStats.encounterTimeline && (d.timeline || d.name || d.id))
          timelineStats.encounterTimeline = d.timeline ?? d.name ?? d.id
        break
      case 'job.load':
        timelineStats.jobLoads.push({ t: ev.t, lvl: ev.lvl, msg: ev.msg, ...d })
        if (!timelineStats.jobTimeline && (d.timeline || d.name || d.id))
          timelineStats.jobTimeline = d.timeline ?? d.name ?? d.id
        break
      case 'job.compile': timelineStats.jobCompiles.push({ t: ev.t, lvl: ev.lvl, msg: ev.msg, ...d }); break
      case 'enc.phase.sync': {
        timelineStats.phaseSyncs++
        const delta = d.deltaMs ?? d.driftMs ?? d.delta
        if (typeof delta === 'number' && Math.abs(delta) > 1000)
          timelineStats.largeSyncDrifts++
        break
      }
      case 'enc.sensor.error': timelineStats.sensorErrors++; break
      case 'enc.sensor.trip': timelineStats.sensorTrips++; break
      case 'job.script.error': timelineStats.scriptErrors++; break
      case 'job.script.trip': timelineStats.scriptTrips++; break
      case 'job.action.dispatch': timelineStats.jobDispatches++; break
      case 'job.action.drop': timelineStats.jobDrops++; break
      case 'job.hold_burst': timelineStats.holdBursts++; break
      case 'combat.heartbeat': {
        for (const [field, tracker] of [
          ['aoeEnabled', toggles.aoeEnabled],
          ['burstEnabled', toggles.burstEnabled],
          ['autoMitigation', toggles.autoMitigation],
        ]) {
          if (typeof d[field] === 'boolean') {
            if (tracker.initial === null)
              tracker.initial = d[field]
            tracker.final = d[field]
            if (d[field] === false)
              tracker.everDisabled = true
          }
        }
        if (typeof d.dutyMode === 'string') {
          if (toggles.dutyMode.initial === null)
            toggles.dutyMode.initial = d.dutyMode
          toggles.dutyMode.final = d.dutyMode
        }
        break
      }
      case 'combat.toggle': {
        if (typeof d.toggle === 'string' && typeof d.value === 'boolean') {
          const tracker = toggleByName[d.toggle]
          if (tracker) {
            if (tracker.initial === null)
              tracker.initial = !d.value
            tracker.final = d.value
            if (d.value === false)
              tracker.everDisabled = true
            tracker.changes.push({ seq: ev.seq, t: ev.t, value: d.value })
          }
        }
        break
      }
    }

    if (
      ev.lvl === 'err' ||
      ev.lvl === 'wrn' ||
      ev.ev === 'log.dropped' ||
      ev.ev.endsWith('.trip') ||
      ev.ev.endsWith('.drop') ||
      ev.ev === 'frame.event_loss'
    ) {
      addAnomaly(ev)
    }
  }

  actionStats.topSubmittedActions = [...submittedActionCounts.entries()]
    .sort((a, b) => b[1] - a[1])
    .slice(0, 10)
    .map(([action, count]) => ({ action, count }))

  const topAnomalies = [...anomalyBuckets.values()]
    .sort((a, b) => (LEVEL_RANK[b.lvl] - LEVEL_RANK[a.lvl]) || (b.count - a.count))
    .slice(0, 15)

  const droppedProcChains = detectDroppedProcChains(fight, options)
  const trustAnalysis = buildTrustAnalysis(events)

  return {
    meta,
    toggles,
    phases,
    timeline: timelineStats,
    actions: actionStats,
    plan: planStats,
    requests: reqStats,
    target: targetStats,
    frame: frameStats,
    trust: trustAnalysis,
    topAnomalies,
    droppedProcChains,
  }
}

// ---------------------------------------------------------------------------
// Query Engine
// ---------------------------------------------------------------------------

export function queryEvents(fight, opts = {}) {
  const {
    cat,
    ev,
    lvl,
    phase,
    from,
    to,
    ptFrom,
    ptTo,
    action,
    src,
    text,
    context = 0,
    limit,
    offset = 0,
  } = opts

  const fromMs = parseTimeSpec(from)
  const toMs = parseTimeSpec(to)
  const ptFromMs = parseTimeSpec(ptFrom)
  const ptToMs = parseTimeSpec(ptTo)
  const textRegex = text ? new RegExp(text, 'i') : null

  const matchedIndices = []
  for (let i = 0; i < fight.events.length; i++) {
    const item = fight.events[i]
    if (cat && !matchesGlobOrList(item.cat, cat)) continue
    if (ev && !matchesGlobOrList(item.ev, ev)) continue
    if (lvl && !matchesLevel(item.lvl, lvl)) continue
    if (phase && !matchesGlobOrList(item.phase ?? '', phase)) continue
    if (fromMs !== undefined && item.t < fromMs) continue
    if (toMs !== undefined && item.t > toMs) continue
    if (ptFromMs !== undefined && (typeof item.pt !== 'number' || item.pt < ptFromMs)) continue
    if (ptToMs !== undefined && (typeof item.pt !== 'number' || item.pt > ptToMs)) continue
    if (src && !matchesGlobOrList(item.src ?? '', src) && !String(item.src ?? '').toLowerCase().includes(src.toLowerCase())) continue
    if (action && !matchesAction(item, action)) continue
    if (textRegex) {
      const hay = `${item.ev ?? ''} ${item.phase ?? ''} ${item.src ?? ''} ${item.msg ?? ''} ${item.d ? JSON.stringify(item.d) : ''}`
      if (!textRegex.test(hay)) continue
    }
    matchedIndices.push(i)
  }

  const ctx = Math.max(0, Number(context) || 0)
  const off = Math.max(0, Number(offset) || 0)
  const lim = limit !== undefined && limit !== null ? Math.max(0, Number(limit)) : null

  const slicedMatches = lim !== null
    ? matchedIndices.slice(off, off + lim)
    : matchedIndices.slice(off)

  if (ctx === 0) {
    return {
      totalMatched: matchedIndices.length,
      items: slicedMatches.map(i => ({ event: fight.events[i], matched: true, index: i })),
    }
  }

  const matchedSet = new Set(slicedMatches)
  const includeSet = new Set()
  for (const idx of slicedMatches) {
    const lo = Math.max(0, idx - ctx)
    const hi = Math.min(fight.events.length - 1, idx + ctx)
    for (let j = lo; j <= hi; j++)
      includeSet.add(j)
  }

  const ordered = [...includeSet].sort((a, b) => a - b)
  return {
    totalMatched: matchedIndices.length,
    items: ordered.map(i => ({ event: fight.events[i], matched: matchedSet.has(i), index: i })),
  }
}

// ---------------------------------------------------------------------------
// Unified Timeline View
// ---------------------------------------------------------------------------

export function buildTimelineView(fight, phaseFilter = null) {
  const phases = buildPhaseProgression(fight)
  const timelineEvents = fight.events.filter(e => {
    const isTimelineCat = e.cat === 'enc' || e.cat === 'job' || e.cat === 'combat'
    const isTimelineReq = e.ev?.startsWith('req.mit.') || e.ev?.startsWith('req.kb.')
    if (!isTimelineCat && !isTimelineReq)
      return false
    if (phaseFilter && !matchesGlobOrList(e.phase ?? '', phaseFilter))
      return false
    return true
  })
  const weatherTransitions = []
  const targetsSeen = []
  for (const e of timelineEvents) {
    const d = e.d ?? {}
    if (e.ev === 'enc.weather') {
      weatherTransitions.push({
        seq: e.seq ?? null,
        t: e.t ?? 0,
        phase: e.phase ?? null,
        pt: e.pt ?? null,
        prev: d.prev ?? null,
        next: d.next ?? null,
      })
    } else if (e.ev === 'enc.target_seen') {
      targetsSeen.push({
        seq: e.seq ?? null,
        t: e.t ?? 0,
        phase: e.phase ?? null,
        pt: e.pt ?? null,
        dataId: d.dataId ?? null,
        bnpcNameId: d.bnpcNameId ?? null,
        name: d.name ?? null,
      })
    }
  }

  return {
    fightId: fight.meta.fightId,
    encounterTimeline: fight.meta.encounterTimeline,
    jobTimeline: fight.meta.jobTimeline,
    initialWeatherId: fight.meta.weatherId ?? null,
    phases,
    weatherTransitions,
    targetsSeen,
    events: timelineEvents,
  }
}

// ---------------------------------------------------------------------------
// Automated Diagnostics Engine
// ---------------------------------------------------------------------------

function isFailureLoadEvent(ev) {
  const d = ev.d ?? {}
  if (ev.lvl === 'err' || ev.lvl === 'wrn')
    return true
  if (d.ok === false || d.success === false || d.rejected === true || d.stale === true)
    return true
  if (typeof d.status === 'string' && /reject|fail|stale|error|invalid/i.test(d.status))
    return true
  if (typeof d.error === 'string' && d.error.length > 0)
    return true
  if (ev.msg && /reject|stale|fail|error|mismatch/i.test(ev.msg))
    return true
  return false
}

function isFailedAttempt(ev) {
  const d = ev.d ?? {}
  if (ev.lvl === 'err' || ev.lvl === 'wrn')
    return true
  if (d.ok === false || d.success === false)
    return true
  if (typeof d.result === 'string' && /fail|reject|cancel|block|error|abort|timeout/i.test(d.result))
    return true
  if (typeof d.outcome === 'string' && /fail|reject|cancel|block|error|abort|timeout/i.test(d.outcome))
    return true
  return false
}

function isGcdSubmission(ev) {
  const d = ev.d ?? {}
  const kind = String(d.kind ?? d.actionKind ?? d.slot ?? '').toLowerCase()
  if (kind)
    return kind === 'gcd'
  if (typeof d.isGcd === 'boolean')
    return d.isGcd
  if (d.isOgcd === true)
    return false
  return true
}

export function diagnoseFight(fight, focus = 'all', options = {}) {
  const validFocuses = new Set(['all', 'acr', 'encounter', 'job', 'trust'])
  if (!validFocuses.has(focus))
    throw new Error(`Invalid --focus "${focus}": expected all|acr|encounter|job|trust`)

  const findings = []
  const { meta, events } = fight

  const addFinding = (finding) => {
    if (focus === 'all' || finding.scopes.includes(focus))
      findings.push(finding)
  }

  // Trackers
  const sensorTrips = []
  const sensorErrors = []
  const scriptTrips = []
  const scriptErrors = []
  const loadRejections = []
  const jobActionDrops = []
  const jobWatchExpires = []
  const largeSyncDrifts = []
  const frameEventLosses = []
  const logDroppedEvents = []
  const frameSkips = []
  const gaugeIssues = []
  const schedSubmitFails = []
  const schedAttemptFails = []
  const schedFaults = []
  const targetRejects = []
  const targetResolveFails = []
  const enemyListUnavailable = []
  const reqDrops = []
  const acrErrors = []
  const acrWarnings = []
  const burstSuppresses = []
  const prolongedHoldBursts = []
  const aoeDisabledSamples = []
  const burstDisabledSamples = []

  const startEv = events.find(e => e.ev === 'combat.start')
  if (meta.aoeEnabled === false)
    aoeDisabledSamples.push({ seq: startEv?.seq ?? 1, t: startEv?.t ?? 0, ev: 'combat.start', aoeEnabled: false })
  if (meta.burstEnabled === false)
    burstDisabledSamples.push({ seq: startEv?.seq ?? 1, t: startEv?.t ?? 0, ev: 'combat.start', burstEnabled: false })

  // Hold burst state tracker (supports both explicit durationMs and paired start/end)
  let holdStartT = null
  let holdReason = null

  // GCD dead-zone state tracker
  const gcdSubmissions = []
  // 每秒桶内记录实测 GCD 时长（取最大值，避免舞步 1s/1.5s 短 GCD 拉低阈值）。
  const gcdDurationSamples = new Map()
  const disabledIntervals = []
  let activeDisableStart = null
  let rotEnabled = null
  let rotPaused = false
  let rotStopped = false

  for (const ev of events) {
    const d = ev.d ?? {}

    // 1. Script & sensor trips/errors
    if (ev.ev === 'enc.sensor.trip') sensorTrips.push(ev)
    else if (ev.ev === 'enc.sensor.error') sensorErrors.push(ev)
    else if (ev.ev === 'job.script.trip') scriptTrips.push(ev)
    else if (ev.ev === 'job.script.error') scriptErrors.push(ev)

    // 2. Stale compiles / load rejections
    if ((ev.ev === 'enc.load' || ev.ev === 'job.load' || ev.ev === 'job.compile') && isFailureLoadEvent(ev))
      loadRejections.push(ev)

    // 3. Dropped dispatches & request drops
    if (ev.ev === 'job.action.drop') jobActionDrops.push(ev)
    if (ev.ev === 'job.watch.expire') jobWatchExpires.push(ev)
    if (ev.ev === 'req.manual.drop' || ev.ev === 'req.cmd.fault') reqDrops.push(ev)

    // 4. Large sync drifts (|deltaMs| > 1000)
    if (ev.ev === 'enc.phase.sync' || ev.ev === 'enc.phase.transition') {
      const delta = d.deltaMs ?? d.driftMs ?? d.delta
      if (typeof delta === 'number' && Math.abs(delta) > 1000)
        largeSyncDrifts.push({ ev, deltaMs: delta })
    }

    // 5. Frame event loss & log dropped
    if (ev.ev === 'frame.event_loss') frameEventLosses.push(ev)
    if (ev.ev === 'log.dropped') logDroppedEvents.push(ev)

    // 6. Frame skip & gauge anomalies
    if (ev.ev === 'frame.skip') frameSkips.push(ev)
    if (ev.ev === 'frame.gauge.drop' || ev.ev === 'frame.gauge.anomaly') gaugeIssues.push(ev)

    // 7. Scheduler failures & faults
    if (ev.ev === 'sched.submit.fail') schedSubmitFails.push(ev)
    if (ev.ev === 'sched.attempt' && isFailedAttempt(ev)) schedAttemptFails.push(ev)
    if (ev.ev === 'sched.fault') schedFaults.push(ev)
    if (ev.ev === 'sched.burst.suppress') burstSuppresses.push(ev)

    // 8. Target rejections & enemy list unavailable
    if (ev.ev === 'target.reject') targetRejects.push(ev)
    if (ev.ev === 'target.resolve_fail') targetResolveFails.push(ev)
    if (ev.ev === 'target.enemy_list_unavailable') enemyListUnavailable.push(ev)

    // 9. Prolonged job.hold_burst > 30000ms
    if (ev.ev === 'job.hold_burst') {
      const explicitDur = d.durationMs ?? d.holdMs
      if (typeof explicitDur === 'number' && explicitDur > 30000) {
        prolongedHoldBursts.push({ startT: ev.t - explicitDur, endT: ev.t, durationMs: explicitDur, reason: d.reason ?? ev.msg ?? null })
      } else if (d.active === true || d.holding === true || d.hold === true) {
        if (holdStartT === null) {
          holdStartT = ev.t
          holdReason = d.reason ?? ev.msg ?? null
        }
      } else if (d.active === false || d.holding === false || d.hold === false) {
        if (holdStartT !== null) {
          const dur = ev.t - holdStartT
          if (dur > 30000)
            prolongedHoldBursts.push({ startT: holdStartT, endT: ev.t, durationMs: dur, reason: holdReason ?? d.reason ?? null })
          holdStartT = null
          holdReason = null
        }
      }
    }

    // 10. ACR errors/warnings
    if (ev.ev === 'acr.log' || ev.cat === 'acr') {
      if (ev.lvl === 'err') acrErrors.push(ev)
      else if (ev.lvl === 'wrn') acrWarnings.push(ev)
    }

    // Track GCD submissions & rotation disable windows for dead-zone detection
    if (ev.ev === 'sched.submit.ok' && ev.t >= 0 && isGcdSubmission(ev))
      gcdSubmissions.push(ev)
    if (ev.ev === 'sched.no_decision' && typeof d.gcdDurMs === 'number' && d.gcdDurMs > 0 && ev.t >= 0) {
      const bucket = Math.floor(ev.t / 1000)
      if (d.gcdDurMs > (gcdDurationSamples.get(bucket) ?? 0))
        gcdDurationSamples.set(bucket, d.gcdDurMs)
    }

    if (ev.ev === 'combat.heartbeat') {
      if (d.aoeEnabled === false && aoeDisabledSamples.length === 0)
        aoeDisabledSamples.push({ seq: ev.seq, t: ev.t, ev: ev.ev, aoeEnabled: false })
      if (d.burstEnabled === false && burstDisabledSamples.length === 0)
        burstDisabledSamples.push({ seq: ev.seq, t: ev.t, ev: ev.ev, burstEnabled: false })
    }

    if (ev.ev === 'combat.toggle') {
      if (d.toggle === 'aoe' && d.value === false)
        aoeDisabledSamples.push({ seq: ev.seq, t: ev.t, ev: ev.ev, toggle: 'aoe', value: false })
      else if (d.toggle === 'burst' && d.value === false)
        burstDisabledSamples.push({ seq: ev.seq, t: ev.t, ev: ev.ev, toggle: 'burst', value: false })

      let rotationStateChanged = false
      if (typeof d.toggle === 'string' && typeof d.value === 'boolean') {
        if (d.toggle === 'enabled') { rotEnabled = d.value; rotationStateChanged = true }
        else if (d.toggle === 'paused') { rotPaused = d.value; rotationStateChanged = true }
        else if (d.toggle === 'stopped') { rotStopped = d.value; rotationStateChanged = true }
      } else {
        if (typeof d.enabled === 'boolean') { rotEnabled = d.enabled; rotationStateChanged = true }
        if (typeof d.paused === 'boolean') { rotPaused = d.paused; rotationStateChanged = true }
        if (typeof d.active === 'boolean') { rotEnabled = d.active; rotationStateChanged = true }
      }

      if (rotationStateChanged) {
        const disabled = rotEnabled === false || rotPaused === true || rotStopped === true
        if (disabled && activeDisableStart === null)
          activeDisableStart = ev.t
        else if (!disabled && activeDisableStart !== null) {
          disabledIntervals.push([activeDisableStart, ev.t])
          activeDisableStart = null
        }
      }
    }
    if (ev.ev === 'sched.exec.gate') {
      const reason = String(d.reason ?? d.gate ?? ev.msg ?? '').toLowerCase()
      if (/dead|between|occupied|disabled|paused/.test(reason))
        disabledIntervals.push([ev.t - 500, ev.t + 1500])
    }
  }

  // Close open hold_burst at combat end
  const lastCombatT = events.length > 0 ? events[events.length - 1].t : 0
  if (holdStartT !== null && lastCombatT - holdStartT > 30000) {
    prolongedHoldBursts.push({
      startT: holdStartT,
      endT: lastCombatT,
      durationMs: lastCombatT - holdStartT,
      reason: holdReason,
    })
  }
  if (activeDisableStart !== null)
    disabledIntervals.push([activeDisableStart, lastCombatT])

  const overlapsDisabled = (a, b) => disabledIntervals.some(([da, db]) => Math.max(a, da) < Math.min(b, db))

  // GCD dead zone：按区间内实测 GCD 时长（+1.5s 余量）判定，至少 3000ms 门槛，避免等级同步/减速造成的长 GCD 误报。
  const maxGcdDurationMs = (fromT, toT) => {
    let max = 0
    const first = Math.floor((fromT - 500) / 1000)
    const last = Math.floor((toT + 500) / 1000)
    for (let second = first; second <= last; second++) {
      const value = gcdDurationSamples.get(second)
      if (value !== undefined && value > max)
        max = value
    }
    return max
  }
  const latestGcdDurationMs = (t) => {
    if (gcdDurationSamples.size === 0)
      return 0
    for (let second = Math.floor(t / 1000); second >= 0; second--) {
      const value = gcdDurationSamples.get(second)
      if (value !== undefined)
        return value
    }
    return 0
  }
  const gcdDeadZones = []
  if (meta.hadCombat && gcdSubmissions.length >= 2) {
    for (let i = 1; i < gcdSubmissions.length; i++) {
      const prev = gcdSubmissions[i - 1]
      const curr = gcdSubmissions[i]
      const gapMs = curr.t - prev.t
      // 区间内没有采样（例如长时间无决策）时沿用之前最近一次的实测 GCD 时长。
      const gcdMs = maxGcdDurationMs(prev.t, curr.t) || latestGcdDurationMs(curr.t)
      const thresholdMs = Math.max(3000, gcdMs + 1500)
      if (gapMs > thresholdMs && !overlapsDisabled(prev.t, curr.t)) {
        gcdDeadZones.push({
          fromT: prev.t,
          toT: curr.t,
          gapMs,
          gcdMs: gcdMs || null,
          thresholdMs,
          phase: curr.phase ?? prev.phase ?? null,
        })
      }
    }
  }

  // Emit structured findings
  if (sensorTrips.length > 0) {
    addFinding({
      id: 'enc_sensor_trip',
      severity: 'error',
      scopes: ['encounter'],
      title: `Encounter sensor circuit breaker tripped (${sensorTrips.length}x)`,
      count: sensorTrips.length,
      samples: sensorTrips.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, src: e.src, msg: e.msg, d: e.d })),
    })
  }
  if (sensorErrors.length > 0) {
    addFinding({
      id: 'enc_sensor_error',
      severity: 'error',
      scopes: ['encounter'],
      title: `Encounter sensor errors (${sensorErrors.length}x)`,
      count: sensorErrors.length,
      samples: sensorErrors.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, src: e.src, msg: e.msg, d: e.d })),
    })
  }
  if (scriptTrips.length > 0) {
    addFinding({
      id: 'job_script_trip',
      severity: 'error',
      scopes: ['job'],
      title: `Job timeline script circuit breaker tripped (${scriptTrips.length}x)`,
      count: scriptTrips.length,
      samples: scriptTrips.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, src: e.src, msg: e.msg, d: e.d })),
    })
  }
  if (scriptErrors.length > 0) {
    addFinding({
      id: 'job_script_error',
      severity: 'error',
      scopes: ['job'],
      title: `Job timeline script errors (${scriptErrors.length}x)`,
      count: scriptErrors.length,
      samples: scriptErrors.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, src: e.src, msg: e.msg, d: e.d })),
    })
  }
  if (loadRejections.length > 0) {
    const hasEnc = loadRejections.some(e => e.cat === 'enc')
    const hasJob = loadRejections.some(e => e.cat === 'job')
    const scopes = []
    if (hasEnc) scopes.push('encounter')
    if (hasJob) scopes.push('job')
    addFinding({
      id: 'timeline_load_or_compile_issue',
      severity: 'error',
      scopes: scopes.length > 0 ? scopes : ['encounter', 'job'],
      title: `Timeline load rejection or stale/failed compile (${loadRejections.length}x)`,
      count: loadRejections.length,
      samples: loadRejections.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, ev: e.ev, msg: e.msg, d: e.d })),
    })
  }
  if (jobActionDrops.length > 0) {
    addFinding({
      id: 'job_action_drop',
      severity: 'warning',
      scopes: ['job'],
      title: `Job timeline action dispatches dropped (${jobActionDrops.length}x)`,
      count: jobActionDrops.length,
      samples: jobActionDrops.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, msg: e.msg, d: e.d })),
    })
  }
  if (jobWatchExpires.length > 0) {
    addFinding({
      id: 'job_watch_expire',
      severity: 'info',
      scopes: ['job'],
      title: `Job timeline watches expired without firing (${jobWatchExpires.length}x)`,
      count: jobWatchExpires.length,
      samples: jobWatchExpires.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, msg: e.msg, d: e.d })),
    })
  }
  if (prolongedHoldBursts.length > 0) {
    addFinding({
      id: 'job_prolonged_hold_burst',
      severity: 'warning',
      scopes: ['job', 'acr'],
      title: `Prolonged job.hold_burst > 30s (${prolongedHoldBursts.length}x)`,
      count: prolongedHoldBursts.length,
      samples: prolongedHoldBursts.slice(0, 5),
    })
  }
  if (largeSyncDrifts.length > 0) {
    addFinding({
      id: 'enc_large_sync_drift',
      severity: 'warning',
      scopes: ['encounter'],
      title: `Large encounter phase sync drift |deltaMs| > 1000ms (${largeSyncDrifts.length}x)`,
      count: largeSyncDrifts.length,
      samples: largeSyncDrifts.slice(0, 5).map(x => ({ seq: x.ev.seq, t: x.ev.t, phase: x.ev.phase, deltaMs: x.deltaMs, d: x.ev.d })),
    })
  }
  if (frameEventLosses.length > 0) {
    addFinding({
      id: 'frame_event_loss',
      severity: 'error',
      scopes: ['acr', 'encounter', 'job'],
      title: `Combat event batch loss detected (${frameEventLosses.length}x)`,
      count: frameEventLosses.length,
      samples: frameEventLosses.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, msg: e.msg, d: e.d })),
    })
  }
  if (meta.droppedEvents > 0 || logDroppedEvents.length > 0) {
    addFinding({
      id: 'combat_log_dropped',
      severity: 'warning',
      scopes: ['acr', 'encounter', 'job'],
      title: `Combat log writer dropped ${meta.droppedEvents} event(s)`,
      count: meta.droppedEvents || logDroppedEvents.length,
      samples: logDroppedEvents.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, d: e.d })),
    })
  }
  if (gcdDeadZones.length > 0) {
    addFinding({
      id: 'gcd_dead_zone',
      severity: 'warning',
      scopes: ['acr'],
      title: `GCD dead zones beyond active GCD window (${gcdDeadZones.length}x, max ${Math.max(...gcdDeadZones.map(z => z.gapMs))}ms)`,
      count: gcdDeadZones.length,
      samples: gcdDeadZones.slice(0, 5),
    })
  }
  if (schedFaults.length > 0) {
    addFinding({
      id: 'sched_fault',
      severity: 'error',
      scopes: ['acr'],
      title: `Scheduler faults (${schedFaults.length}x)`,
      count: schedFaults.length,
      samples: schedFaults.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, msg: e.msg, d: e.d })),
    })
  }
  if (schedSubmitFails.length >= 3 || schedAttemptFails.length >= 3) {
    const total = schedSubmitFails.length + schedAttemptFails.length
    addFinding({
      id: 'sched_repeated_failures',
      severity: 'warning',
      scopes: ['acr'],
      title: `Repeated scheduler submit/attempt failures (${schedSubmitFails.length} submit.fail, ${schedAttemptFails.length} failed attempts)`,
      count: total,
      samples: [...schedSubmitFails, ...schedAttemptFails].slice(0, 5).map(e => ({ seq: e.seq, t: e.t, ev: e.ev, msg: e.msg, d: e.d })),
    })
  }
  if (reqDrops.length > 0) {
    addFinding({
      id: 'req_drops_or_faults',
      severity: 'warning',
      scopes: ['acr', 'job'],
      title: `Manual request drops or command faults (${reqDrops.length}x)`,
      count: reqDrops.length,
      samples: reqDrops.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, ev: e.ev, msg: e.msg, d: e.d })),
    })
  }
  if (targetRejects.length >= 3 || targetResolveFails.length > 0 || enemyListUnavailable.length > 0) {
    const total = targetRejects.length + targetResolveFails.length + enemyListUnavailable.length
    addFinding({
      id: 'target_selection_issues',
      severity: targetRejects.length >= 10 || enemyListUnavailable.length > 0 ? 'warning' : 'info',
      scopes: ['acr'],
      title: `Target selection anomalies (${targetRejects.length} rejects, ${targetResolveFails.length} resolve_fail, ${enemyListUnavailable.length} enemy_list_unavailable)`,
      count: total,
      samples: [...targetRejects, ...targetResolveFails, ...enemyListUnavailable].slice(0, 5).map(e => ({ seq: e.seq, t: e.t, ev: e.ev, d: e.d })),
    })
  }
  if (frameSkips.length > 0 || gaugeIssues.length > 0) {
    addFinding({
      id: 'frame_skip_or_gauge_anomaly',
      severity: gaugeIssues.length > 0 ? 'warning' : 'info',
      scopes: ['acr'],
      title: `Frame skips or gauge anomalies (${frameSkips.length} skips, ${gaugeIssues.length} gauge drop/anomaly)`,
      count: frameSkips.length + gaugeIssues.length,
      samples: [...gaugeIssues, ...frameSkips].slice(0, 5).map(e => ({ seq: e.seq, t: e.t, ev: e.ev, msg: e.msg, d: e.d })),
    })
  }
  if (acrErrors.length > 0) {
    addFinding({
      id: 'acr_errors',
      severity: 'error',
      scopes: ['acr'],
      title: `ACR error log entries (${acrErrors.length}x)`,
      count: acrErrors.length,
      samples: acrErrors.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, src: e.src, msg: e.msg, d: e.d })),
    })
  }
  if (acrWarnings.length > 0) {
    addFinding({
      id: 'acr_warnings',
      severity: 'warning',
      scopes: ['acr'],
      title: `ACR warning log entries (${acrWarnings.length}x)`,
      count: acrWarnings.length,
      samples: acrWarnings.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, src: e.src, msg: e.msg, d: e.d })),
    })
  }
  if (burstSuppresses.length > 0) {
    addFinding({
      id: 'sched_burst_suppress',
      severity: 'info',
      scopes: ['acr', 'job'],
      title: `Burst suppressed (${burstSuppresses.length}x)`,
      count: burstSuppresses.length,
      samples: burstSuppresses.slice(0, 5).map(e => ({ seq: e.seq, t: e.t, src: e.src, msg: e.msg, d: e.d })),
    })
  }
  if (aoeDisabledSamples.length > 0) {
    addFinding({
      id: 'aoe_disabled',
      severity: 'warning',
      scopes: ['acr'],
      title: 'AoE toggle was disabled during fight (skips AoE and splash-damage actions)',
      count: aoeDisabledSamples.length,
      samples: aoeDisabledSamples.slice(0, 5),
    })
  }
  if (burstDisabledSamples.length > 0) {
    addFinding({
      id: 'burst_disabled',
      severity: 'warning',
      scopes: ['acr'],
      title: 'Burst toggle was disabled during fight (skips burst actions and potions)',
      count: burstDisabledSamples.length,
      samples: burstDisabledSamples.slice(0, 5),
    })
  }

  const droppedProcChains = detectDroppedProcChains(fight, options)
  for (const chain of droppedProcChains) {
    const expectedLabel = chain.expectedActionIds
      .map((id, i) => `${chain.expectedActionNames[i] ?? `Action#${id}`}(${id})`)
      .join(', ')
    addFinding({
      id: 'PROC_CHAIN_DROPPED',
      severity: 'warning',
      scopes: ['acr'],
      title: `Proc chain dropped: status ${chain.statusId} (${chain.statusName}) acquired/triggered ${chain.triggerOrGainCount}x with 0 submissions of [${expectedLabel}]`,
      count: chain.triggerOrGainCount,
      statusId: chain.statusId,
      statusName: chain.statusName,
      expectedActionIds: chain.expectedActionIds,
      expectedActionNames: chain.expectedActionNames,
      gainCount: chain.gainCount,
      triggerCount: chain.triggerCount,
      triggerOrGainCount: chain.triggerOrGainCount,
      submittedCount: chain.submittedCount,
      samples: chain.samples,
    })
  }

  // Trust structured diagnostics (focus=trust or all)
  const trustAnalysis = buildTrustAnalysis(events)
  if (trustAnalysis.loads.failedCount > 0 || trustAnalysis.compiles.failedCount > 0) {
    const failedLoads = trustAnalysis.loads.items.filter(x => !x.ok)
    const failedCompiles = trustAnalysis.compiles.items.filter(x => !x.ok)
    addFinding({
      id: 'trust_load_or_compile_failure',
      severity: 'error',
      scopes: ['trust'],
      title: `Trust pack/script load or compile failures (${failedLoads.length} load, ${failedCompiles.length} compile)`,
      count: failedLoads.length + failedCompiles.length,
      samples: [...failedLoads, ...failedCompiles].slice(0, 5),
    })
  }
  if (trustAnalysis.guardFallbacks.count > 0) {
    addFinding({
      id: 'trust_guard_fallback',
      severity: trustAnalysis.guardFallbacks.count >= 3 ? 'error' : 'warning',
      scopes: ['trust'],
      title: `Trust main-thread realtime guard fallback tripped (${trustAnalysis.guardFallbacks.count}x, max ${trustAnalysis.guardFallbacks.maxElapsedMs}ms)`,
      count: trustAnalysis.guardFallbacks.count,
      samples: trustAnalysis.guardFallbacks.samples.slice(0, 5),
    })
  }
  if (trustAnalysis.slots.rebindCount > 0) {
    addFinding({
      id: 'trust_slot_rebind',
      severity: 'warning',
      scopes: ['trust'],
      title: `Trust mechanic slot rebinds (${trustAnalysis.slots.rebindCount}x)`,
      count: trustAnalysis.slots.rebindCount,
      samples: trustAnalysis.slots.rebinds.slice(0, 5),
    })
  }
  if (trustAnalysis.unplannedHits.total > 0) {
    addFinding({
      id: 'trust_hit_unplanned',
      severity: 'error',
      scopes: ['trust'],
      title: `Trust unplanned hits detected (${trustAnalysis.unplannedHits.total}x across ${trustAnalysis.unplannedHits.distinctActions} action(s))`,
      count: trustAnalysis.unplannedHits.total,
      byAction: trustAnalysis.unplannedHits.byAction,
      samples: trustAnalysis.unplannedHits.items.slice(0, 5),
    })
  }
  if (trustAnalysis.arenaMismatches.count > 0) {
    const kindList = Object.keys(trustAnalysis.arenaMismatches.kinds).join(', ') || '-'
    const severe = trustAnalysis.arenaMismatches.items.some(x => x.durationSec >= 1.0)
    addFinding({
      id: 'trust_arena_mismatch',
      severity: severe ? 'error' : 'warning',
      scopes: ['trust'],
      title: `Trust arena bounds mismatch (${trustAnalysis.arenaMismatches.count}x, max ${trustAnalysis.arenaMismatches.maxDurationSec}s, kinds=${kindList})`,
      count: trustAnalysis.arenaMismatches.count,
      suggestion: 'Check encounter script SetCurrentBounds/DefaultBounds/ArenaCutout definitions against live terrain diffs and player position; verify Reset() restores DefaultBounds and phase transitions do not retain stale bounds.',
      samples: trustAnalysis.arenaMismatches.items.slice(0, 5),
    })
  }
  if (focus === 'trust' && trustAnalysis.eventCount > 0) {
    const terrainExtra = (trustAnalysis.terrainDiffs.count > 0 || trustAnalysis.arenaMismatches.count > 0)
      ? ` terrainDiffs=${trustAnalysis.terrainDiffs.count} arenaMismatches=${trustAnalysis.arenaMismatches.count}`
      : ''
    addFinding({
      id: 'trust_summary',
      severity: 'info',
      scopes: ['trust'],
      title: `Trust activity: load=${trustAnalysis.loads.count}(${trustAnalysis.loads.totalElapsedMs}ms) compile=${trustAnalysis.compiles.count}(${trustAnalysis.compiles.totalElapsedMs}ms) flow=${trustAnalysis.flowNodes.count}(last=${trustAnalysis.flowNodes.lastNodeId ?? '-'}) bbWrites=${trustAnalysis.blackboard.writeCount} slots=${trustAnalysis.slots.assignCount}/rebind=${trustAnalysis.slots.rebindCount} moves=${trustAnalysis.moves.planCount} sprint=${trustAnalysis.moves.sprintPlanCount} guardFallback=${trustAnalysis.guardFallbacks.count} unplannedHits=${trustAnalysis.unplannedHits.total}${terrainExtra}`,
      count: trustAnalysis.eventCount,
      samples: trustAnalysis.blackboard.samples.slice(0, 5),
    })
  }

  const sevRank = { error: 3, warning: 2, info: 1 }
  findings.sort((a, b) => (sevRank[b.severity] - sevRank[a.severity]) || (b.count - a.count))

  const counts = {
    error: findings.filter(f => f.severity === 'error').length,
    warning: findings.filter(f => f.severity === 'warning').length,
    info: findings.filter(f => f.severity === 'info').length,
  }
  const status = counts.error > 0 ? 'issues' : (counts.warning > 0 ? 'warnings' : 'healthy')

  const result = {
    fightId: meta.fightId,
    focus,
    status,
    counts,
    findings,
  }
  if (focus === 'trust' || trustAnalysis.eventCount > 0)
    result.trust = trustAnalysis
  return result
}

// ---------------------------------------------------------------------------
// Self-Contained Single-File Interactive HTML Viewer
// ---------------------------------------------------------------------------

function escapeHtml(s) {
  return String(s ?? '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
}

export function generateHtmlReport(fight) {
  const summary = buildFightSummary(fight)
  const diag = diagnoseFight(fight, 'all')
  const payload = JSON.stringify({
    meta: fight.meta,
    phases: summary.phases,
    trust: summary.trust,
    diagnose: diag,
    events: fight.events,
  }).replace(/<\/script/gi, '<\\/script')

  const { meta } = fight
  const title = `AEAssist4 Combat Log — ${meta.fightId}`
  const togglePill = (label, state) => {
    if (state.final === null)
      return ''
    const text = state.final ? 'ON' : 'OFF'
    const warnStyle = state.everDisabled ? ' style="border-color:var(--wrn);color:var(--wrn)"' : ''
    const suffix = state.changes.length > 0 ? ` (${state.changes.length}x)` : ''
    return `<span class="pill"${warnStyle}>${label}: <b>${text}${suffix}</b></span>`
  }

  return `<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width, initial-scale=1" />
<title>${escapeHtml(title)}</title>
<style>
  :root {
    --bg: #0e1116; --panel: #161b22; --panel-2: #1c222b; --border: #2a323f;
    --text: #e6edf3; --muted: #8b949e; --accent: #58a6ff;
    --dbg: #7d8590; --inf: #3fb950; --wrn: #d29922; --err: #f85149;
  }
  * { box-sizing: border-box; }
  body { margin: 0; font-family: ui-sans-serif, system-ui, -apple-system, sans-serif; background: var(--bg); color: var(--text); font-size: 13px; }
  header { padding: 14px 18px; background: var(--panel); border-bottom: 1px solid var(--border); display: flex; flex-wrap: wrap; gap: 16px; align-items: center; justify-content: space-between; }
  h1 { margin: 0; font-size: 16px; font-weight: 600; }
  .meta-pills { display: flex; flex-wrap: wrap; gap: 8px; }
  .pill { background: var(--panel-2); border: 1px solid var(--border); padding: 3px 8px; border-radius: 6px; font-size: 12px; color: var(--muted); }
  .pill b { color: var(--text); font-weight: 600; }
  .main { padding: 14px 18px; display: flex; flex-direction: column; gap: 12px; }
  .card { background: var(--panel); border: 1px solid var(--border); border-radius: 8px; padding: 12px; }
  .card h2 { margin: 0 0 8px 0; font-size: 13px; color: var(--muted); text-transform: uppercase; letter-spacing: .04em; }
  .diag-list { display: flex; flex-direction: column; gap: 6px; }
  .diag-item { padding: 6px 10px; border-radius: 6px; border-left: 3px solid var(--muted); background: var(--panel-2); display: flex; justify-content: space-between; gap: 12px; }
  .diag-item.error { border-left-color: var(--err); }
  .diag-item.warning { border-left-color: var(--wrn); }
  .diag-item.info { border-left-color: var(--accent); }
  .phase-bar { display: flex; flex-wrap: wrap; gap: 6px; }
  .phase-btn { cursor: pointer; background: var(--panel-2); border: 1px solid var(--border); color: var(--text); border-radius: 6px; padding: 4px 9px; font-size: 12px; }
  .phase-btn.active { border-color: var(--accent); background: rgba(88,166,255,.16); }
  .filters { display: flex; flex-wrap: wrap; gap: 10px; align-items: center; }
  .filter-group { display: flex; gap: 6px; align-items: center; flex-wrap: wrap; }
  input[type=text], select { background: var(--bg); color: var(--text); border: 1px solid var(--border); border-radius: 5px; padding: 5px 8px; font-size: 12px; }
  button.preset { cursor: pointer; background: var(--panel-2); color: var(--text); border: 1px solid var(--border); border-radius: 5px; padding: 4px 8px; font-size: 12px; }
  button.preset:hover { border-color: var(--accent); }
  label.chk { display: inline-flex; align-items: center; gap: 4px; cursor: pointer; user-select: none; padding: 2px 6px; background: var(--panel-2); border-radius: 4px; border: 1px solid var(--border); }
  table { width: 100%; border-collapse: collapse; font-family: ui-monospace, SFMono-Regular, Consolas, monospace; font-size: 12px; }
  th, td { text-align: left; padding: 5px 8px; border-bottom: 1px solid var(--border); vertical-align: top; }
  th { position: sticky; top: 0; background: var(--panel); color: var(--muted); font-weight: 600; z-index: 1; }
  tr.ev-row { cursor: pointer; }
  tr.ev-row:hover { background: var(--panel-2); }
  .lvl-dbg { color: var(--dbg); }
  .lvl-inf { color: var(--inf); }
  .lvl-wrn { color: var(--wrn); font-weight: 600; }
  .lvl-err { color: var(--err); font-weight: 700; }
  .cat-badge { display: inline-block; padding: 1px 5px; border-radius: 4px; background: var(--panel-2); border: 1px solid var(--border); font-size: 11px; }
  pre.payload { margin: 4px 0 0 0; padding: 8px; background: var(--bg); border: 1px solid var(--border); border-radius: 5px; overflow-x: auto; color: #c9d1d9; }
  .pager { display: flex; justify-content: space-between; align-items: center; margin-top: 8px; color: var(--muted); }
</style>
</head>
<body>
<header>
  <div>
    <h1>${escapeHtml(title)}</h1>
    <div style="color:var(--muted);font-size:12px;margin-top:2px;">
      ${escapeHtml(meta.dutyName || `Territory ${meta.territoryId ?? '?'}`)} · ${escapeHtml(meta.jobCode || meta.jobId || '?')} · ${escapeHtml(meta.rotationName || meta.rotationKey || '-')}
    </div>
  </div>
  <div class="meta-pills">
    <span class="pill">Duration: <b>${escapeHtml(formatDuration(meta.durationMs))}</b></span>
    <span class="pill">End: <b>${escapeHtml(meta.endReason)}</b></span>
    <span class="pill">Events: <b>${meta.totalLines}</b></span>
    <span class="pill">Dropped: <b>${meta.droppedEvents}</b></span>
    <span class="pill">Enc: <b>${escapeHtml(meta.encounterTimeline || '-')}</b></span>
    <span class="pill">Job: <b>${escapeHtml(meta.jobTimeline || '-')}</b></span>
    ${togglePill('AoE', summary.toggles.aoeEnabled)}
    ${togglePill('Burst', summary.toggles.burstEnabled)}
  </div>
</header>
<div class="main">
  <div class="card" id="diagCard">
    <h2>Diagnostics (<span id="diagStatus"></span>)</h2>
    <div class="diag-list" id="diagList"></div>
  </div>
  <div class="card" id="trustCard" style="display:none;">
    <h2>Trust Decision Summary &amp; Unplanned Hits</h2>
    <div class="meta-pills" id="trustPills" style="margin-bottom:8px;"></div>
    <div id="trustHitsWrap"></div>
  </div>
  <div class="card">
    <h2>Phases</h2>
    <div class="phase-bar" id="phaseBar"></div>
  </div>
  <div class="card">
    <div class="filters">
      <div class="filter-group" id="lvlFilters"></div>
      <div class="filter-group" id="catFilters"></div>
      <input type="text" id="evInput" placeholder="Event glob (e.g. sched.*,enc.phase.*)" style="width:200px" />
      <input type="text" id="searchInput" placeholder="Search msg / src / payload..." style="width:210px" />
      <input type="text" id="fromInput" placeholder="t from (ms or 1:23.4)" style="width:130px" />
      <input type="text" id="toInput" placeholder="t to" style="width:100px" />
      <button class="preset" data-preset="all">All</button>
      <button class="preset" data-preset="warnerr">Wrn/Err</button>
      <button class="preset" data-preset="timeline">Timeline</button>
      <button class="preset" data-preset="sched">Sched/Plan</button>
      <button class="preset" data-preset="trust">Trust</button>
    </div>
    <div class="pager">
      <span id="matchStats"></span>
      <div>
        <button class="preset" id="prevBtn">Prev</button>
        <span id="pageLabel" style="margin:0 8px;"></span>
        <button class="preset" id="nextBtn">Next</button>
      </div>
    </div>
  </div>
  <div class="card" style="padding:0;overflow:auto;max-height:68vh;">
    <table>
      <thead>
        <tr><th>#</th><th>Time</th><th>Lvl</th><th>Cat</th><th>Event</th><th>Phase@pt</th><th>Src</th><th>Message &amp; Payload</th></tr>
      </thead>
      <tbody id="tbody"></tbody>
    </table>
  </div>
</div>
<script id="combat-data" type="application/json">${payload}</script>
<script>
const DATA = JSON.parse(document.getElementById('combat-data').textContent);
const LEVELS = ['dbg', 'inf', 'wrn', 'err'];
const CATS = ['combat', 'sched', 'plan', 'req', 'target', 'frame', 'enc', 'job', 'acr', 'trust', 'mechanics'];
const state = {
  lvls: new Set(LEVELS),
  cats: new Set(CATS),
  phase: '',
  ev: '',
  search: '',
  from: '',
  to: '',
  page: 0,
  pageSize: 250,
  expandedSeq: new Set(),
};

function fmtTime(ms) {
  if (typeof ms !== 'number') return '-';
  const sign = ms < 0 ? '-' : '';
  const abs = Math.abs(Math.round(ms));
  const s = Math.floor(abs / 1000);
  const rem = abs % 1000;
  return sign + String(Math.floor(s / 60)).padStart(2, '0') + ':' + String(s % 60).padStart(2, '0') + '.' + String(rem).padStart(3, '0');
}

function parseTime(raw) {
  const s = (raw || '').trim();
  if (!s) return null;
  const sign = s.startsWith('-') ? -1 : 1;
  const body = (s.startsWith('-') || s.startsWith('+')) ? s.slice(1) : s;
  if (/^\\d+(?:\\.\\d+)?s$/i.test(body)) return Math.round(sign * Number(body.slice(0, -1)) * 1000);
  if (body.includes(':')) {
    const p = body.split(':').map(Number);
    if (p.some(isNaN)) return null;
    return p.length === 2 ? Math.round(sign * (p[0] * 60 + p[1]) * 1000) : Math.round(sign * (p[0] * 3600 + p[1] * 60 + p[2]) * 1000);
  }
  const n = Number(s);
  return isNaN(n) ? null : Math.round(n);
}

function renderDiagnostics() {
  document.getElementById('diagStatus').textContent = DATA.diagnose.status.toUpperCase();
  const list = document.getElementById('diagList');
  if (!DATA.diagnose.findings.length) {
    list.innerHTML = '<div class="diag-item info"><span>No anomalies detected.</span></div>';
    return;
  }
  list.innerHTML = DATA.diagnose.findings.map(f =>
    '<div class="diag-item ' + f.severity + '"><span><b>[' + f.severity.toUpperCase() + ']</b> ' + esc(f.title) + '</span><span>' + esc(f.scopes.join(', ')) + '</span></div>'
  ).join('');
}

function renderTrustSummary() {
  const card = document.getElementById('trustCard');
  const t = DATA.trust;
  if (!t || !t.eventCount) {
    card.style.display = 'none';
    return;
  }
  card.style.display = '';
  const pill = (k, v, warn) => '<span class="pill"' + (warn ? ' style="border-color:var(--err);color:var(--err)"' : '') + '>' + esc(k) + ': <b>' + esc(v) + '</b></span>';
  const pills = [
    pill('Events', t.eventCount, false),
    pill('Loads', t.loads.count + ' (' + t.loads.totalElapsedMs + 'ms)', t.loads.failedCount > 0),
    pill('Compiles', t.compiles.count + ' (' + t.compiles.totalElapsedMs + 'ms)', t.compiles.failedCount > 0),
    pill('Flow Nodes', t.flowNodes.count + (t.flowNodes.lastNodeId ? ' · ' + t.flowNodes.lastNodeId : ''), false),
    pill('BB Writes', t.blackboard.writeCount, false),
    pill('Slots', t.slots.assignCount + ' assign / ' + t.slots.rebindCount + ' rebind', t.slots.rebindCount > 0),
    pill('Moves/Sprint', t.moves.planCount + ' / ' + t.moves.sprintPlanCount, false),
    pill('Guard Fallback', t.guardFallbacks.count, t.guardFallbacks.count > 0),
    pill('Unplanned Hits', t.unplannedHits.total, t.unplannedHits.total > 0),
  ];
  if (t.terrainDiffs && t.terrainDiffs.count > 0) {
    pills.push(pill('Terrain Diffs', t.terrainDiffs.count + ' (-' + t.terrainDiffs.totalDisappearedCells + '/+' + t.terrainDiffs.totalRestoredCells + ')', t.terrainDiffs.maxDisconnectedCells > 0));
  }
  if (t.arenaMismatches && t.arenaMismatches.count > 0) {
    pills.push(pill('Arena Mismatches', t.arenaMismatches.count + ' (max ' + t.arenaMismatches.maxDurationSec + 's)', true));
  }
  document.getElementById('trustPills').innerHTML = pills.join('');
  const parts = [];
  if (!t.unplannedHits.byAction.length) {
    parts.push('<div style="color:var(--muted);font-size:12px;">No unplanned hits recorded.</div>');
  } else {
    parts.push('<table><thead><tr><th>ActionId</th><th>ActionName</th><th>Count</th><th>MaxDmg</th><th>Coverage</th><th>Phases</th><th>Patch Suggestion</th></tr></thead><tbody>' +
      t.unplannedHits.byAction.map(h =>
        '<tr><td>' + esc(h.actionId) + '</td><td>' + esc(h.actionName) + '</td><td class="lvl-err">' + esc(h.count) + '</td><td>' + esc(h.maxDamage) + '</td><td>' + esc((h.coverages || []).join(', ') || '-') + '</td><td>' + esc((h.phases || []).join(', ') || '-') + '</td><td>' + esc(h.suggestion) + '</td></tr>'
      ).join('') + '</tbody></table>');
  }
  if (t.terrainDiffs && t.terrainDiffs.count > 0) {
    parts.push('<h3 style="margin:10px 0 4px 0;font-size:13px;color:var(--muted);">Dynamic Terrain Diffs (' + esc(t.terrainDiffs.count) + ')</h3>' +
      '<table><thead><tr><th>Time</th><th>Stage</th><th>MapEffects</th><th>Disappeared</th><th>Restored</th><th>Reachable</th><th>Disconnected</th></tr></thead><tbody>' +
      t.terrainDiffs.items.map(td =>
        '<tr><td>' + esc(fmtTime(td.t)) + '</td><td>' + esc(td.stageId || '-') + '</td><td>' + esc(td.mapEffects ? JSON.stringify(td.mapEffects) : '-') + '</td><td>' + esc(td.disappearedCells) + '</td><td>' + esc(td.restoredCells) + '</td><td>' + esc(td.reachableCells ?? '-') + '</td><td' + (td.disconnectedCells > 0 ? ' class="lvl-wrn"' : '') + '>' + esc(td.disconnectedCells) + '</td></tr>'
      ).join('') + '</tbody></table>');
  }
  if (t.arenaMismatches && t.arenaMismatches.count > 0) {
    parts.push('<h3 style="margin:10px 0 4px 0;font-size:13px;color:var(--err);">Arena Bounds Mismatches (' + esc(t.arenaMismatches.count) + ')</h3>' +
      '<table><thead><tr><th>Time</th><th>Stage</th><th>Kind</th><th>Duration(s)</th><th>PlayerXZ</th><th>SignedDist</th><th>BlockedCells</th><th>ArenaKind</th></tr></thead><tbody>' +
      t.arenaMismatches.items.map(am =>
        '<tr><td>' + esc(fmtTime(am.t)) + '</td><td>' + esc(am.stageId || '-') + '</td><td class="lvl-err">' + esc(am.kind) + '</td><td>' + esc(am.durationSec) + '</td><td>' + esc((am.playerX ?? '-') + ', ' + (am.playerZ ?? '-')) + '</td><td>' + esc(am.signedDistanceInside ?? '-') + '</td><td>' + esc(am.insideBlockedCells ?? '-') + '</td><td>' + esc(am.arenaKind || '-') + '</td></tr>'
      ).join('') + '</tbody></table>');
  }
  document.getElementById('trustHitsWrap').innerHTML = parts.join('');
}

function renderPhases() {
  const bar = document.getElementById('phaseBar');
  const btn = (label, val) => {
    const cls = 'phase-btn' + (state.phase === val ? ' active' : '');
    return '<button class="' + cls + '" data-phase="' + esc(val) + '">' + esc(label) + '</button>';
  };
  let html = btn('All Phases (' + DATA.events.length + ')', '');
  for (const p of DATA.phases) {
    html += btn(p.phaseId + ' (' + fmtTime(p.enterT) + ', ' + fmtTime(p.durationMs ?? 0) + ')', p.phaseId);
  }
  bar.innerHTML = html;
  bar.querySelectorAll('button').forEach(b => b.onclick = () => { state.phase = b.dataset.phase; state.page = 0; renderPhases(); renderEvents(); });
}

function renderCheckboxes() {
  const mk = (elId, items, set) => {
    const el = document.getElementById(elId);
    el.innerHTML = items.map(x => '<label class="chk"><input type="checkbox" ' + (set.has(x) ? 'checked' : '') + ' data-v="' + x + '"> ' + x + '</label>').join('');
    el.querySelectorAll('input').forEach(inp => inp.onchange = () => {
      if (inp.checked) set.add(inp.dataset.v); else set.delete(inp.dataset.v);
      state.page = 0;
      renderEvents();
    });
  };
  mk('lvlFilters', LEVELS, state.lvls);
  mk('catFilters', CATS, state.cats);
}

function esc(s) {
  return String(s ?? '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
}

function renderEvents() {
  const fromMs = parseTime(state.from);
  const toMs = parseTime(state.to);
  const evParts = state.ev.split(',').map(s => s.trim()).filter(Boolean).map(p => new RegExp('^' + p.replace(/[.+^$()|[\\]\\\\]/g, '\\\\$&').replace(/\\*/g, '.*') + '$', 'i'));
  const needle = state.search.trim().toLowerCase();

  const filtered = DATA.events.filter(e => {
    if (!state.lvls.has(e.lvl)) return false;
    if (!state.cats.has(e.cat)) return false;
    if (state.phase && e.phase !== state.phase) return false;
    if (fromMs !== null && e.t < fromMs) return false;
    if (toMs !== null && e.t > toMs) return false;
    if (evParts.length && !evParts.some(r => r.test(e.ev || ''))) return false;
    if (needle) {
      const hay = ((e.ev || '') + ' ' + (e.src || '') + ' ' + (e.msg || '') + ' ' + (e.d ? JSON.stringify(e.d) : '')).toLowerCase();
      if (!hay.includes(needle)) return false;
    }
    return true;
  });

  const totalPages = Math.max(1, Math.ceil(filtered.length / state.pageSize));
  if (state.page >= totalPages) state.page = totalPages - 1;
  const start = state.page * state.pageSize;
  const slice = filtered.slice(start, start + state.pageSize);

  document.getElementById('matchStats').textContent = 'Matched ' + filtered.length + ' / ' + DATA.events.length + ' events';
  document.getElementById('pageLabel').textContent = 'Page ' + (state.page + 1) + ' / ' + totalPages;

  const tbody = document.getElementById('tbody');
  tbody.innerHTML = slice.map(e => {
    const summaryD = e.d ? JSON.stringify(e.d) : '';
    const shortD = summaryD.length > 140 ? summaryD.slice(0, 137) + '...' : summaryD;
    const expanded = state.expandedSeq.has(e.seq);
    const detail = (e.msg ? '<div>' + esc(e.msg) + '</div>' : '') +
      (expanded && e.d ? '<pre class="payload">' + esc(JSON.stringify(e.d, null, 2)) + '</pre>' : (shortD ? '<div style="color:var(--muted)">' + esc(shortD) + '</div>' : ''));
    return '<tr class="ev-row" data-seq="' + e.seq + '">' +
      '<td>' + e.seq + '</td>' +
      '<td>' + fmtTime(e.t) + '</td>' +
      '<td class="lvl-' + e.lvl + '">' + e.lvl + '</td>' +
      '<td><span class="cat-badge">' + e.cat + '</span></td>' +
      '<td>' + esc(e.ev) + '</td>' +
      '<td>' + (e.phase ? esc(e.phase) + '@' + fmtTime(e.pt ?? 0) : '-') + '</td>' +
      '<td>' + esc(e.src || '-') + '</td>' +
      '<td>' + detail + '</td></tr>';
  }).join('');

  tbody.querySelectorAll('tr.ev-row').forEach(tr => tr.onclick = () => {
    const seq = Number(tr.dataset.seq);
    if (state.expandedSeq.has(seq)) state.expandedSeq.delete(seq); else state.expandedSeq.add(seq);
    renderEvents();
  });
}

document.getElementById('evInput').oninput = e => { state.ev = e.target.value; state.page = 0; renderEvents(); };
document.getElementById('searchInput').oninput = e => { state.search = e.target.value; state.page = 0; renderEvents(); };
document.getElementById('fromInput').oninput = e => { state.from = e.target.value; state.page = 0; renderEvents(); };
document.getElementById('toInput').oninput = e => { state.to = e.target.value; state.page = 0; renderEvents(); };
document.getElementById('prevBtn').onclick = () => { if (state.page > 0) { state.page--; renderEvents(); } };
document.getElementById('nextBtn').onclick = () => { state.page++; renderEvents(); };

document.querySelectorAll('button[data-preset]').forEach(btn => btn.onclick = () => {
  const p = btn.dataset.preset;
  if (p === 'all') { state.lvls = new Set(LEVELS); state.cats = new Set(CATS); }
  else if (p === 'warnerr') { state.lvls = new Set(['wrn', 'err']); state.cats = new Set(CATS); }
  else if (p === 'timeline') { state.lvls = new Set(LEVELS); state.cats = new Set(['combat', 'enc', 'job', 'req']); }
  else if (p === 'sched') { state.lvls = new Set(LEVELS); state.cats = new Set(['sched', 'plan', 'target']); }
  else if (p === 'trust') { state.lvls = new Set(LEVELS); state.cats = new Set(['trust', 'mechanics', 'enc']); }
  state.page = 0;
  renderCheckboxes();
  renderEvents();
});

renderDiagnostics();
renderTrustSummary();
renderPhases();
renderCheckboxes();
renderEvents();
</script>
</body>
</html>`
}

// ---------------------------------------------------------------------------
// CLI Argument Parser & Command Handlers
// ---------------------------------------------------------------------------

function parseArgs(argv) {
  const positional = []
  const flags = {}
  const booleanFlags = new Set(['json', 'help', 'h'])

  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i]
    if (arg.startsWith('--')) {
      const eq = arg.indexOf('=')
      if (eq !== -1) {
        flags[arg.slice(2, eq)] = arg.slice(eq + 1)
      } else {
        const key = arg.slice(2)
        if (booleanFlags.has(key)) {
          flags[key] = true
        } else if (i + 1 < argv.length) {
          flags[key] = argv[++i]
        } else {
          throw new Error(`Missing value for flag --${key}`)
        }
      }
    } else if (arg === '-h') {
      flags.help = true
    } else {
      positional.push(arg)
    }
  }
  return { positional, flags }
}

function printUsage() {
  console.log(`AEAssist4 Combat Log Analyzer (combat-log-v1)

Usage:
  node tools/combat-log-analyzer.mjs <command> <target> [options]

Targets:
  <file.jsonl> | <directory> | <archive.zip>

Commands:
  list <target> [--json]
  summary <target> [--fight N] [--json]
  query <target> [--fight N] [--cat csv] [--ev csv-or-glob] [--lvl dbg|inf|wrn|err]
        [--phase id] [--from t] [--to t] [--pt-from t] [--pt-to t]
        [--action id-or-name] [--src pat] [--text regex]
        [--context N] [--limit N] [--offset N] [--format compact|table|json|jsonl]
  timeline <target> [--fight N] [--phase id] [--json]
  diagnose <target> [--fight N] [--focus all|acr|encounter|job|trust] [--json]
  audit-trust <target> [--json]
  html <target> [--fight N] [--out path.html]

Time notations (--from, --to, --pt-from, --pt-to):
  ms (1500, -3000) | seconds (12.5s, -5s) | clock (1:23.4, -0:05.0)`)
}

function collectCombatLogFilesRecursive(rootPath, outFiles) {
  for (const entry of readdirSync(rootPath, { withFileTypes: true })) {
    const full = join(rootPath, entry.name)
    if (entry.isDirectory()) {
      collectCombatLogFilesRecursive(full, outFiles)
    } else if (entry.isFile() && /\.(jsonl|zip)$/i.test(entry.name)) {
      outFiles.push(full)
    }
  }
}

/**
 * Batch-audits all combat logs under a file, zip archive, or directory (recursively) for trust risks
 * such as arena mismatches, unplanned hits, and guard fallbacks.
 */
export function auditTrustLogs(target, opts = {}) {
  const resolved = resolve(target)
  if (!existsSync(resolved))
    throw new Error(`Target path does not exist: ${target}`)

  const st = statSync(resolved)
  const fights = []
  if (st.isFile()) {
    fights.push(...loadCombatLogs(resolved))
  } else if (st.isDirectory()) {
    const files = []
    collectCombatLogFilesRecursive(resolved, files)
    files.sort((a, b) => a.localeCompare(b))
    for (const f of files) {
      try {
        fights.push(...loadCombatLogs(f))
      } catch {
        // Skip unreadable or non-combat-log archives inside mixed directories.
      }
    }
  } else {
    throw new Error(`Unsupported path type: ${target}`)
  }

  const summaries = []
  const byDutyMap = new Map()
  let totalArenaMismatches = 0
  let totalUnplannedHits = 0
  let flaggedFights = 0

  for (const fight of fights) {
    const report = diagnoseFight(fight, 'trust', opts)
    const tr = report.trust
    const arenaMismatchCount = tr?.arenaMismatches?.count ?? 0
    const arenaMismatchKinds = tr?.arenaMismatches?.kinds ?? {}
    const unplannedHitCount = tr?.unplannedHits?.total ?? 0
    const unplannedActions = (tr?.unplannedHits?.byAction ?? []).map(a => a.actionId)
    const guardFallbackCount = tr?.guardFallbacks?.count ?? 0
    const terrainDiffCount = tr?.terrainDiffs?.count ?? 0
    const mapEffectCount = fight.events.reduce((acc, ev) => acc + (ev.ev === 'MapEffect' || ev.ev === 'combat.map_effect' || (ev.ev === 'enc.event' && ev.d?.kind === 'MapEffect') ? 1 : 0), 0)
    const riskScore = (arenaMismatchCount * 100) + (unplannedHitCount * 10) + (guardFallbackCount * 2)
    const dutyKey = tr?.latestContext?.dutyKey ?? fight.meta.dutyName ?? (fight.meta.territoryId ? `T${fight.meta.territoryId}` : 'unknown')
    const territoryId = fight.meta.territoryId ?? null

    totalArenaMismatches += arenaMismatchCount
    totalUnplannedHits += unplannedHitCount
    if (riskScore > 0)
      flaggedFights++

    summaries.push({
      fightId: fight.meta.fightId,
      file: fight.meta.sourceName,
      dutyKey,
      territoryId,
      durationMs: fight.meta.durationMs,
      arenaMismatchCount,
      arenaMismatchKinds,
      unplannedHitCount,
      unplannedActions,
      guardFallbackCount,
      terrainDiffCount,
      mapEffectCount,
      riskScore,
      status: report.status,
    })

    const cur = byDutyMap.get(dutyKey) ?? {
      dutyKey,
      territoryId,
      fights: 0,
      flaggedFights: 0,
      arenaMismatchCount: 0,
      unplannedHitCount: 0,
      guardFallbackCount: 0,
      terrainDiffCount: 0,
      mapEffectCount: 0,
      maxRiskScore: 0,
      totalRiskScore: 0,
    }
    cur.fights++
    if (riskScore > 0) cur.flaggedFights++
    cur.arenaMismatchCount += arenaMismatchCount
    cur.unplannedHitCount += unplannedHitCount
    cur.guardFallbackCount += guardFallbackCount
    cur.terrainDiffCount += terrainDiffCount
    cur.mapEffectCount += mapEffectCount
    cur.maxRiskScore = Math.max(cur.maxRiskScore, riskScore)
    cur.totalRiskScore += riskScore
    byDutyMap.set(dutyKey, cur)
  }

  summaries.sort((a, b) => (b.riskScore - a.riskScore) || a.fightId.localeCompare(b.fightId))
  const byDuty = [...byDutyMap.values()].sort((a, b) => (b.totalRiskScore - a.totalRiskScore) || a.dutyKey.localeCompare(b.dutyKey))

  return {
    target: resolved,
    scannedFights: summaries.length,
    flaggedFights,
    totalArenaMismatches,
    totalUnplannedHits,
    byDuty,
    fights: summaries,
  }
}

export function runCli(argv) {
  const { positional, flags } = parseArgs(argv)
  const cmd = positional[0]
  if (!cmd || cmd === 'help' || flags.help) {
    printUsage()
    return 0
  }

  const target = positional[1]
  if (!target)
    throw new Error(`Missing <target> argument for "${cmd}"`)

  if (cmd === 'audit-trust') {
    const diagOpts = flags['game-snapshot'] ? { gameSnapshotPath: flags['game-snapshot'] } : {}
    const audit = auditTrustLogs(target, diagOpts)
    if (flags.json) {
      console.log(JSON.stringify(audit, null, 2))
      return 0
    }
    console.log(`=== Audit Trust: ${audit.target} | scanned=${audit.scannedFights} | flagged=${audit.flaggedFights} | arenaMismatch=${audit.totalArenaMismatches} | unplannedHits=${audit.totalUnplannedHits} ===`)
    const flagged = audit.fights.filter(f => f.riskScore > 0)
    if (flagged.length === 0) {
      console.log('No trust risks detected.')
      return 0
    }
    console.log(renderTable(
      ['Risk', 'Duty', 'Territory', 'ArenaMismatch', 'UnplannedHit', 'GuardFallback', 'TerrainDiff', 'MapEffect', 'Fight'],
      flagged.map(f => [
        f.riskScore,
        f.dutyKey,
        f.territoryId ?? '-',
        f.arenaMismatchCount,
        f.unplannedHitCount,
        f.guardFallbackCount,
        f.terrainDiffCount,
        f.mapEffectCount,
        f.file,
      ]),
    ))
    return 0
  }

  const fights = loadCombatLogs(target)

  if (cmd === 'list') {
    const items = fights.map((f, i) => ({
      index: i + 1,
      file: f.meta.sourceName,
      fightId: f.meta.fightId,
      startedAtUtc: f.meta.startedAtUtc,
      territoryId: f.meta.territoryId,
      dutyName: f.meta.dutyName,
      jobId: f.meta.jobId,
      jobCode: f.meta.jobCode,
      rotationKey: f.meta.rotationKey,
      rotationName: f.meta.rotationName,
      trigger: f.meta.trigger,
      durationMs: f.meta.durationMs,
      endReason: f.meta.endReason,
      hadCombat: f.meta.hadCombat,
      totalEvents: f.meta.totalEvents,
      droppedEvents: f.meta.droppedEvents,
      errors: f.meta.countsByLevel?.err ?? 0,
      warnings: f.meta.countsByLevel?.wrn ?? 0,
      encounterTimeline: f.meta.encounterTimeline,
      jobTimeline: f.meta.jobTimeline,
    }))

    if (flags.json) {
      console.log(JSON.stringify({ target, count: items.length, fights: items }, null, 2))
    } else if (items.length === 0) {
      console.log(`No combat logs found in ${target}`)
    } else {
      const rows = items.map(it => [
        it.index,
        it.startedAtUtc ?? '-',
        it.jobCode ?? it.jobId ?? '-',
        it.dutyName ? `${it.dutyName} (T${it.territoryId ?? '?'})` : `T${it.territoryId ?? '?'}`,
        formatDuration(it.durationMs),
        it.endReason,
        it.totalEvents,
        `${it.errors}/${it.warnings}`,
        it.file,
      ])
      console.log(renderTable(['#', 'Started (UTC)', 'Job', 'Duty', 'Dur', 'End', 'Events', 'Err/Wrn', 'File'], rows))
    }
    return 0
  }

  const { fight } = selectFight(fights, flags.fight ?? 1)

  if (cmd === 'summary') {
    const diagOpts = flags['game-snapshot'] ? { gameSnapshotPath: flags['game-snapshot'] } : {}
    const s = buildFightSummary(fight, diagOpts)
    if (flags.json) {
      console.log(JSON.stringify(s, null, 2))
      return 0
    }
    const m = s.meta
    console.log(`=== Fight: ${m.fightId} (${m.sourceName}) ===`)
    console.log(`Started: ${m.startedAtUtc ?? '-'}  Ended: ${m.endedAtUtc ?? '-'}  Duration: ${formatDuration(m.durationMs)}  EndReason: ${m.endReason}  HadCombat: ${m.hadCombat}`)
    console.log(`Duty: ${m.dutyName ?? '-'} (T${m.territoryId ?? '?'} / C${m.contentId ?? '-'})  Job: ${m.jobId ?? '-'} (${m.jobCode ?? '-'})  Rotation: ${m.rotationName ?? m.rotationKey ?? '-'}`)
    console.log(`Trigger: ${m.trigger ?? '-'}  Core: ${m.coreVersion ?? '-'}  Session: ${m.runtimeSessionId ?? '-'}  Verbose: ${m.verboseLog ?? '-'}`)
    const fmtToggle = (t) => {
      if (t.final === null) return '-'
      const label = t.final ? 'on' : 'off'
      return t.changes.length > 0 ? `${label}(changed:${t.changes.length})` : label
    }
    console.log(`Toggles: aoe=${fmtToggle(s.toggles.aoeEnabled)}  burst=${fmtToggle(s.toggles.burstEnabled)}  autoMit=${fmtToggle(s.toggles.autoMitigation)}  autoInt=${fmtToggle(s.toggles.autoInterrupt)}  proactive=${fmtToggle(s.toggles.proactiveAttack)}  dutyMode=${s.toggles.dutyMode.final ?? '-'}`)
    console.log(`Timelines: enc=${s.timeline.encounterTimeline ?? '-'}  job=${s.timeline.jobTimeline ?? '-'}  syncs=${s.timeline.phaseSyncs} (drift>1s=${s.timeline.largeSyncDrifts})  sensorErr/Trip=${s.timeline.sensorErrors}/${s.timeline.sensorTrips}  scriptErr/Trip=${s.timeline.scriptErrors}/${s.timeline.scriptTrips}  jobDispatch/Drop=${s.timeline.jobDispatches}/${s.timeline.jobDrops}`)
    console.log(`Counts: lines=${m.totalLines}  events=${m.totalEvents}  dropped=${m.droppedEvents}  lvl=${JSON.stringify(m.countsByLevel)}  cat=${JSON.stringify(m.countsByCategory)}`)
    console.log(`Sched: ok=${s.actions.submitOk} fail=${s.actions.submitFail} attempt=${s.actions.attemptCount} cancel=${s.actions.castCancel} block=${s.actions.castBlock} noDec=${s.actions.noDecision} opener=${s.actions.opener} burstSuppress=${s.actions.burstSuppress} fault=${s.actions.schedFault}`)
    console.log(`Plan: transition=${s.plan.transition} wait=${s.plan.wait} windowBlocked=${s.plan.windowBlocked}  |  Req: accept=${s.requests.accept} reject=${s.requests.reject} expire=${s.requests.expire} mit=${s.requests.mitTrigger}/${s.requests.mitSkip} kb=${s.requests.kbTrigger}`)
    console.log(`Target: switch=${s.target.switchCount} reject=${s.target.rejectCount} resolveFail=${s.target.resolveFail} enemyListUnavail=${s.target.enemyListUnavailable}  |  Frame: skip=${s.frame.skip} eventLoss=${s.frame.eventLoss} gaugeDrop=${s.frame.gaugeDrop} gaugeAnomaly=${s.frame.gaugeAnomaly}`)
    if (s.trust?.eventCount > 0) {
      const tr = s.trust
      const terrainPart = (tr.terrainDiffs?.count > 0 || tr.arenaMismatches?.count > 0)
        ? ` terrainDiff=${tr.terrainDiffs.count} arenaMismatch=${tr.arenaMismatches.count}`
        : ''
      console.log(`Trust: events=${tr.eventCount} load=${tr.loads.count}(${tr.loads.totalElapsedMs}ms) compile=${tr.compiles.count}(${tr.compiles.totalElapsedMs}ms) flow=${tr.flowNodes.count}(last=${tr.flowNodes.lastNodeId ?? '-'}) bbWrites=${tr.blackboard.writeCount} slot=${tr.slots.assignCount}/rebind=${tr.slots.rebindCount} move=${tr.moves.planCount} sprint=${tr.moves.sprintPlanCount} guardFallback=${tr.guardFallbacks.count} unplannedHits=${tr.unplannedHits.total}${terrainPart}`)
    }

    if (s.phases.length > 0) {
      console.log('\n--- Phases ---')
      console.log(renderTable(
        ['Phase', 'Enter', 'Exit', 'Duration', 'Trigger', 'Events'],
        s.phases.map(p => [p.phaseId, formatTimeMs(p.enterT), formatTimeMs(p.exitT), formatDuration(p.durationMs), p.trigger ?? '-', p.eventCount]),
      ))
    }

    if (s.topAnomalies.length > 0) {
      console.log('\n--- Top Errors / Warnings / Drops / Trips ---')
      console.log(renderTable(
        ['Lvl', 'Cat', 'Event', 'Count', 'First', 'Last', 'Detail'],
        s.topAnomalies.map(a => [a.lvl, a.cat, a.ev, a.count, formatTimeMs(a.firstT), formatTimeMs(a.lastT), a.detail || '-']),
      ))
    }

    if (s.droppedProcChains?.length > 0) {
      console.log('\n--- Dropped Proc Chains (PROC_CHAIN_DROPPED) ---')
      console.log(renderTable(
        ['StatusId', 'StatusName', 'ExpectedActions', 'Triggered/Gained', 'Submitted'],
        s.droppedProcChains.map(c => [
          c.statusId,
          c.statusName,
          c.expectedActionIds.map((id, i) => `${c.expectedActionNames[i]}(${id})`).join(', '),
          c.triggerOrGainCount,
          c.submittedCount,
        ]),
      ))
    }
    return 0
  }

  if (cmd === 'query') {
    const format = (flags.format ?? 'compact').toLowerCase()
    if (!['compact', 'table', 'json', 'jsonl'].includes(format))
      throw new Error(`Invalid --format "${format}": expected compact|table|json|jsonl`)

    const res = queryEvents(fight, {
      cat: flags.cat,
      ev: flags.ev,
      lvl: flags.lvl,
      phase: flags.phase,
      from: flags.from,
      to: flags.to,
      ptFrom: flags['pt-from'],
      ptTo: flags['pt-to'],
      action: flags.action,
      src: flags.src,
      text: flags.text,
      context: flags.context,
      limit: flags.limit,
      offset: flags.offset,
    })

    if (format === 'json') {
      console.log(JSON.stringify({
        fightId: fight.meta.fightId,
        totalMatched: res.totalMatched,
        returned: res.items.length,
        events: res.items.map(x => x.event),
      }, null, 2))
    } else if (format === 'jsonl') {
      for (const item of res.items)
        console.log(JSON.stringify(item.event))
    } else if (format === 'table') {
      if (res.items.length === 0) {
        console.log('No matching events.')
      } else {
        console.log(renderTable(
          ['#', 'Time', 'Lvl', 'Cat', 'Event', 'Phase@pt', 'Src', 'Detail'],
          res.items.map(({ event: e, matched }) => [
            `${matched ? '>' : ' '}#${e.seq ?? '?'}`,
            formatTimeMs(e.t),
            e.lvl ?? '-',
            e.cat ?? '-',
            e.ev ?? '-',
            e.phase ? `${e.phase}@${formatTimeMs(e.pt ?? 0)}` : '-',
            e.src ?? '-',
            [e.msg, e.d ? JSON.stringify(e.d) : ''].filter(Boolean).join(' '),
          ]),
        ))
      }
    } else {
      const hasContext = Number(flags.context) > 0
      let prevIdx = -1
      for (const { event: e, matched, index } of res.items) {
        if (hasContext && prevIdx !== -1 && index > prevIdx + 1)
          console.log('---')
        console.log(formatCompactLine(e, hasContext ? (matched ? '>' : ' ') : ''))
        prevIdx = index
      }
    }
    return 0
  }

  if (cmd === 'timeline') {
    const view = buildTimelineView(fight, flags.phase ?? null)
    if (flags.json) {
      console.log(JSON.stringify(view, null, 2))
      return 0
    }
    const weatherTag = view.initialWeatherId != null ? ` | weather=${view.initialWeatherId}` : ''
    console.log(`=== Timeline: ${view.fightId} | enc=${view.encounterTimeline ?? '-'} | job=${view.jobTimeline ?? '-'}${weatherTag} ===`)
    if (view.phases.length > 0) {
      console.log(renderTable(
        ['Phase', 'Enter', 'Exit', 'Duration', 'Trigger'],
        view.phases.map(p => [p.phaseId, formatTimeMs(p.enterT), formatTimeMs(p.exitT), formatDuration(p.durationMs), p.trigger ?? '-']),
      ))
      console.log('')
    }
    if (view.weatherTransitions.length > 0) {
      console.log('Weather Transitions:')
      console.log(renderTable(
        ['Time', 'Phase', 'PhaseT', 'Prev', 'Next'],
        view.weatherTransitions.map(w => [
          formatTimeMs(w.t),
          w.phase ?? '-',
          w.phase ? formatTimeMs(w.pt ?? 0) : '-',
          w.prev ?? '-',
          w.next ?? '-',
        ]),
      ))
      console.log('')
    }
    if (view.targetsSeen.length > 0) {
      console.log('Targets Seen:')
      console.log(renderTable(
        ['Time', 'Phase', 'DataId', 'BNpcNameId', 'Name'],
        view.targetsSeen.map(t => [
          formatTimeMs(t.t),
          t.phase ?? '-',
          t.dataId ?? '-',
          t.bnpcNameId ?? '-',
          t.name ?? '-',
        ]),
      ))
      console.log('')
    }
    for (const e of view.events)
      console.log(formatCompactLine(e))
    return 0
  }

  if (cmd === 'diagnose') {
    const focus = (flags.focus ?? 'all').toLowerCase()
    const diagOpts = flags['game-snapshot'] ? { gameSnapshotPath: flags['game-snapshot'] } : {}
    const report = diagnoseFight(fight, focus, diagOpts)
    if (flags.json) {
      console.log(JSON.stringify(report, null, 2))
      return 0
    }
    console.log(`=== Diagnose: ${report.fightId} | focus=${report.focus} | status=${report.status} (err=${report.counts.error}, wrn=${report.counts.warning}, inf=${report.counts.info}) ===`)
    if (report.trust && (focus === 'trust' || report.trust.eventCount > 0)) {
      const tr = report.trust
      const terrainPart = (tr.terrainDiffs?.count > 0 || tr.arenaMismatches?.count > 0)
        ? `  terrainDiff=${tr.terrainDiffs.count}  arenaMismatch=${tr.arenaMismatches.count}`
        : ''
      console.log(`Trust: events=${tr.eventCount}  load=${tr.loads.count}(${tr.loads.totalElapsedMs}ms, fail=${tr.loads.failedCount})  compile=${tr.compiles.count}(${tr.compiles.totalElapsedMs}ms, fail=${tr.compiles.failedCount})  flow=${tr.flowNodes.count}(last=${tr.flowNodes.lastNodeId ?? '-'})  bbWrites=${tr.blackboard.writeCount}  slots=${tr.slots.assignCount}(rebind=${tr.slots.rebindCount})  moves=${tr.moves.planCount}  sprint=${tr.moves.sprintPlanCount}  guardFallback=${tr.guardFallbacks.count}  unplannedHits=${tr.unplannedHits.total}${terrainPart}`)
      if (tr.latestContext) {
        const ctx = tr.latestContext
        const arenaKind = ctx.arena?.kind ?? '-'
        console.log(`Trust Context: dutyKey=${ctx.dutyKey ?? '-'}  scriptState=${ctx.scriptState ?? '-'}  activeModule=${ctx.activeModule ?? '-'}  stage=${ctx.stageId ?? '-'}  controlMove=${ctx.controlMovement ?? '-'}  bossEngaged=${ctx.bossEngaged ?? '-'}  arena=${arenaKind}`)
      }
      if (tr.unplannedHits.byAction.length > 0) {
        console.log('\n--- Trust Unplanned Hits (Grouped by ActionId) ---')
        console.log(renderTable(
          ['ActionId', 'ActionName', 'Count', 'MaxDmg', 'Coverage', 'Phases', 'Suggestion'],
          tr.unplannedHits.byAction.map(h => [
            h.actionId,
            h.actionName,
            h.count,
            h.maxDamage,
            (h.coverages || []).join(', ') || '-',
            h.phases.join(', ') || '-',
            h.suggestion,
          ]),
        ))
      }
      if (tr.terrainDiffs?.count > 0) {
        console.log('\n--- Trust Dynamic Terrain Diffs ---')
        console.log(renderTable(
          ['Time', 'Stage', 'MapEffects', 'Disappeared', 'Restored', 'Reachable', 'Disconnected'],
          tr.terrainDiffs.items.map(td => [
            formatTimeMs(td.t),
            td.stageId ?? '-',
            td.mapEffects ? JSON.stringify(td.mapEffects) : '-',
            td.disappearedCells,
            td.restoredCells,
            td.reachableCells ?? '-',
            td.disconnectedCells,
          ]),
        ))
      }
      if (tr.arenaMismatches?.count > 0) {
        console.log('\n--- Trust Arena Bounds Mismatches ---')
        console.log(renderTable(
          ['Time', 'Stage', 'Kind', 'DurationSec', 'PlayerXZ', 'SignedDist', 'BlockedCells', 'ArenaKind'],
          tr.arenaMismatches.items.map(am => [
            formatTimeMs(am.t),
            am.stageId ?? '-',
            am.kind,
            am.durationSec,
            `${am.playerX ?? '-'}, ${am.playerZ ?? '-'}`,
            am.signedDistanceInside ?? '-',
            am.insideBlockedCells ?? '-',
            am.arenaKind ?? '-',
          ]),
        ))
      }
    }
    if (report.findings.length === 0) {
      console.log('No issues detected.')
      return 0
    }
    for (const f of report.findings) {
      console.log(`\n[${f.severity.toUpperCase()}] ${f.id} (${f.scopes.join(',')}) — ${f.title}`)
      for (const s of f.samples)
        console.log(`  sample: ${JSON.stringify(s)}`)
    }
    return 0
  }

  if (cmd === 'html') {
    const outPath = resolve(flags.out ?? `${fight.meta.fightId}.html`)
    const outDir = dirname(outPath)
    if (!existsSync(outDir))
      mkdirSync(outDir, { recursive: true })
    writeFileSync(outPath, generateHtmlReport(fight), 'utf8')
    console.log(outPath)
    return 0
  }

  throw new Error(`Unknown command "${cmd}". Run with --help for usage.`)
}

const isMain = process.argv[1] && resolve(process.argv[1]) === resolve(fileURLToPath(import.meta.url))
if (isMain) {
  try {
    process.exitCode = runCli(process.argv.slice(2))
  } catch (err) {
    console.error(`Error: ${err.message}`)
    process.exitCode = 1
  }
}
