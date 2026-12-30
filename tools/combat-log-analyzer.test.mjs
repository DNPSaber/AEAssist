import assert from 'node:assert/strict'
import { execFileSync } from 'node:child_process'
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { test } from 'node:test'
import { fileURLToPath } from 'node:url'
import { deflateRawSync } from 'node:zlib'
import {
  buildFightSummary,
  buildTimelineView,
  diagnoseFight,
  loadCombatLogs,
  parseTimeSpec,
  queryEvents,
  readJsonlEntriesFromZipBuffer,
} from './combat-log-analyzer.mjs'

const cliPath = fileURLToPath(new URL('./combat-log-analyzer.mjs', import.meta.url))

function makeTempDir(t) {
  const parent = resolve(tmpdir())
  const dir = mkdtempSync(join(parent, 'aeassist-combat-log-'))
  t.after(() => {
    assert.equal(dirname(resolve(dir)), parent)
    rmSync(dir, { recursive: true, force: true })
  })
  return dir
}

function runCliCmd(args) {
  return execFileSync(process.execPath, [cliPath, ...args], {
    encoding: 'utf8',
    windowsHide: true,
    stdio: 'pipe',
  })
}

function crc32(buf) {
  let crc = 0xffffffff
  for (let i = 0; i < buf.length; i++) {
    crc ^= buf[i]
    for (let j = 0; j < 8; j++)
      crc = (crc >>> 1) ^ (crc & 1 ? 0xedb88320 : 0)
  }
  return (crc ^ 0xffffffff) >>> 0
}

/**
 * Builds a real ZIP archive supporting method 0 (stored), method 8 (deflate),
 * and Data Descriptor flag (0x0008) where Local File Header sizes are 0.
 */
function buildZipArchive(entries) {
  const localParts = []
  const centralParts = []
  let offset = 0

  for (const { name, content, method = 8, useDataDescriptor = false } of entries) {
    const nameBuf = Buffer.from(name, 'utf8')
    const rawBuf = Buffer.from(content, 'utf8')
    const compBuf = method === 8 ? deflateRawSync(rawBuf) : rawBuf
    const crc = crc32(rawBuf)
    const flags = 0x0800 | (useDataDescriptor ? 0x0008 : 0)

    const lh = Buffer.alloc(30 + nameBuf.length)
    lh.writeUInt32LE(0x04034b50, 0)
    lh.writeUInt16LE(20, 4)
    lh.writeUInt16LE(flags, 6)
    lh.writeUInt16LE(method, 8)
    lh.writeUInt32LE(useDataDescriptor ? 0 : crc, 14)
    lh.writeUInt32LE(useDataDescriptor ? 0 : compBuf.length, 18)
    lh.writeUInt32LE(useDataDescriptor ? 0 : rawBuf.length, 22)
    lh.writeUInt16LE(nameBuf.length, 26)
    lh.writeUInt16LE(0, 28)
    nameBuf.copy(lh, 30)

    localParts.push(lh, compBuf)
    let entryTotalLen = lh.length + compBuf.length

    if (useDataDescriptor) {
      const dd = Buffer.alloc(16)
      dd.writeUInt32LE(0x08074b50, 0)
      dd.writeUInt32LE(crc, 4)
      dd.writeUInt32LE(compBuf.length, 8)
      dd.writeUInt32LE(rawBuf.length, 12)
      localParts.push(dd)
      entryTotalLen += dd.length
    }

    const ch = Buffer.alloc(46 + nameBuf.length)
    ch.writeUInt32LE(0x02014b50, 0)
    ch.writeUInt16LE(20, 4)
    ch.writeUInt16LE(20, 6)
    ch.writeUInt16LE(flags, 8)
    ch.writeUInt16LE(method, 10)
    ch.writeUInt32LE(crc, 16)
    ch.writeUInt32LE(compBuf.length, 20)
    ch.writeUInt32LE(rawBuf.length, 24)
    ch.writeUInt16LE(nameBuf.length, 28)
    ch.writeUInt16LE(0, 30)
    ch.writeUInt16LE(0, 32)
    ch.writeUInt32LE(offset, 42)
    nameBuf.copy(ch, 46)
    centralParts.push(ch)

    offset += entryTotalLen
  }

  const cdBuf = Buffer.concat(centralParts)
  const eocd = Buffer.alloc(22)
  eocd.writeUInt32LE(0x06054b50, 0)
  eocd.writeUInt16LE(entries.length, 8)
  eocd.writeUInt16LE(entries.length, 10)
  eocd.writeUInt32LE(cdBuf.length, 12)
  eocd.writeUInt32LE(offset, 16)
  eocd.writeUInt16LE(0, 20)

  return Buffer.concat([...localParts, cdBuf, eocd])
}

function makeRichFightJsonl({
  fightId = '20261216_055022_T1238_BRD_0002',
  startedAtUtc = '2026-12-16T05:50:22.0000000Z',
  includeAnomalies = true,
} = {}) {
  const lines = [
    {
      seq: 1, t: -5000, m: 1000, lvl: 'inf', cat: 'combat', ev: 'combat.start', src: 'CombatLogSession',
      d: {
        schemaVersion: 1,
        fightId,
        startedAtUtc,
        coreVersion: '4.2.0',
        territoryId: 1238,
        contentId: 991,
        dutyName: 'M4S Test',
        jobId: 'Bard',
        jobCode: 'BRD',
        rotationKey: 'ai.bard',
        rotationName: 'BardAI',
        runtimeSessionId: 42,
        trigger: 'countdown',
        encounterTimeline: 'm4s.encounter.json',
        jobTimeline: 'm4s.bard.job.json',
        verboseLog: true,
      },
    },
    { seq: 2, t: -4500, m: 1500, f: 10, lvl: 'inf', cat: 'enc', ev: 'enc.load', src: 'CombatTimelineService', d: { ok: true, timeline: 'm4s.encounter.json' } },
    { seq: 3, t: -4400, m: 1600, f: 11, lvl: 'inf', cat: 'job', ev: 'job.load', src: 'CombatTimelineService', d: { ok: true, timeline: 'm4s.bard.job.json' } },
    { seq: 4, t: -200, m: 5800, f: 100, lvl: 'inf', cat: 'combat', ev: 'combat.countdown', src: 'CombatRoutineService', d: { remainingMs: 200 } },
    { seq: 5, t: 0, m: 6000, f: 105, lvl: 'inf', cat: 'enc', ev: 'enc.phase.enter', phase: 'P1', pt: 0, src: 'EncounterPhaseTracker', d: { phaseId: 'P1', trigger: 'combat_start' } },
    { seq: 6, t: 100, m: 6100, f: 106, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', phase: 'P1', pt: 100, src: 'CombatScheduler', d: { actionId: 97, actionName: 'Heavy Shot', kind: 'Gcd' } },
    { seq: 7, t: 2500, m: 8500, f: 150, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', phase: 'P1', pt: 2500, src: 'CombatScheduler', d: { actionId: 101, actionName: 'Raging Strikes', kind: 'Ogcd' } },
    { seq: 8, t: 2600, m: 8600, f: 151, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', phase: 'P1', pt: 2600, src: 'CombatScheduler', d: { actionId: 16495, actionName: 'Burst Shot', kind: 'Gcd' } },
  ]

  if (includeAnomalies) {
    lines.push(
      { seq: 9, t: 5000, m: 11000, f: 200, lvl: 'err', cat: 'enc', ev: 'enc.sensor.trip', phase: 'P1', pt: 5000, src: 'EncounterSensorHost', msg: 'Tripped after 3 errors' },
      { seq: 10, t: 5500, m: 11500, f: 205, lvl: 'err', cat: 'job', ev: 'job.script.error', phase: 'P1', pt: 5500, src: 'TimelineScriptHost', msg: 'NullReferenceException' },
      { seq: 11, t: 6000, m: 12000, f: 210, lvl: 'err', cat: 'job', ev: 'job.compile', phase: 'P1', pt: 6000, src: 'TimelineScriptHost', d: { ok: false, stale: true, error: 'CS0103' } },
      { seq: 12, t: 6500, m: 12500, f: 215, lvl: 'wrn', cat: 'job', ev: 'job.action.drop', phase: 'P1', pt: 6500, src: 'TimelineInterpreter', d: { actionName: 'Troubadour', reason: 'expired' } },
    )
  }

  lines.push(
    { seq: 13, t: 12000, m: 18000, f: 300, lvl: 'inf', cat: 'req', ev: 'req.mit.trigger', phase: 'P1', pt: 12000, src: 'IncomingDamageMitigation', d: { actionId: 7405, actionName: 'Troubadour' } },
    { seq: 14, t: 20000, m: 26000, f: 450, lvl: 'inf', cat: 'enc', ev: 'enc.phase.transition', phase: 'P2', pt: 0, src: 'EncounterPhaseTracker', d: { fromPhase: 'P1', toPhase: 'P2', trigger: 'boss_cast' } },
    { seq: 15, t: 21000, m: 27000, f: 460, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', phase: 'P2', pt: 1000, src: 'CombatScheduler', d: { actionId: 16495, actionName: 'Burst Shot', kind: 'Gcd' } },
  )

  if (includeAnomalies) {
    lines.push(
      { seq: 16, t: 21500, m: 27500, f: 465, lvl: 'wrn', cat: 'enc', ev: 'enc.phase.sync', phase: 'P2', pt: 1500, src: 'EncounterPhaseTracker', d: { deltaMs: 1450 } },
      { seq: 17, t: 22000, m: 28000, f: 470, lvl: 'wrn', cat: 'frame', ev: 'frame.event_loss', phase: 'P2', pt: 2000, src: 'CombatFramePublisher', msg: 'Ring overflow' },
      { seq: 18, t: 22100, m: 28100, f: 471, lvl: 'wrn', cat: 'combat', ev: 'log.dropped', phase: 'P2', pt: 2100, src: 'CombatLogWriter', d: { dropped: 4 } },
      { seq: 19, t: 23000, m: 29000, f: 480, lvl: 'wrn', cat: 'sched', ev: 'sched.submit.fail', phase: 'P2', pt: 3000, src: 'CombatScheduler', d: { code: 'not_usable' } },
      { seq: 20, t: 23100, m: 29100, f: 481, lvl: 'wrn', cat: 'sched', ev: 'sched.submit.fail', phase: 'P2', pt: 3100, src: 'CombatScheduler', d: { code: 'not_usable' } },
      { seq: 21, t: 23200, m: 29200, f: 482, lvl: 'wrn', cat: 'sched', ev: 'sched.submit.fail', phase: 'P2', pt: 3200, src: 'CombatScheduler', d: { code: 'not_usable' } },
      { seq: 22, t: 24000, m: 30000, f: 490, lvl: 'dbg', cat: 'target', ev: 'target.reject', phase: 'P2', pt: 4000, src: 'HostileTargetAdmission', d: { code: 'notHostile' } },
      { seq: 23, t: 24100, m: 30100, f: 491, lvl: 'dbg', cat: 'target', ev: 'target.reject', phase: 'P2', pt: 4100, src: 'HostileTargetAdmission', d: { code: 'notHostile' } },
      { seq: 24, t: 24200, m: 30200, f: 492, lvl: 'dbg', cat: 'target', ev: 'target.reject', phase: 'P2', pt: 4200, src: 'HostileTargetAdmission', d: { code: 'notHostile' } },
      { seq: 25, t: 25000, m: 31000, f: 500, lvl: 'wrn', cat: 'frame', ev: 'frame.gauge.drop', phase: 'P2', pt: 5000, src: 'CombatFramePublisher' },
      { seq: 26, t: 26000, m: 32000, f: 510, lvl: 'inf', cat: 'job', ev: 'job.hold_burst', phase: 'P2', pt: 6000, src: 'TimelineInterpreter', d: { active: true, reason: 'wait_transition' } },
      { seq: 27, t: 60000, m: 66000, f: 800, lvl: 'inf', cat: 'job', ev: 'job.hold_burst', phase: 'P2', pt: 40000, src: 'TimelineInterpreter', d: { active: false } },
      { seq: 28, t: 61000, m: 67000, f: 810, lvl: 'err', cat: 'acr', ev: 'acr.log', phase: 'P2', pt: 41000, src: 'AEAssist.ACR.BardAI', msg: 'Unexpected song state </script> unsafe' },
      { seq: 29, t: 62000, m: 68000, f: 820, lvl: 'inf', cat: 'sched', ev: 'sched.burst.suppress', phase: 'P2', pt: 42000, src: 'CombatScheduler', msg: 'Suppressed by timeline' },
    )
  }

  lines.push(
    { seq: 30, t: 83400, m: 89400, f: 900, lvl: 'inf', cat: 'plan', ev: 'plan.transition', phase: 'P2', pt: 63400, src: 'PlanCoordinator', d: { plan: 'Opener', to: 'Completed' } },
    {
      seq: 31, t: 85000, m: 91000, f: 950, lvl: 'inf', cat: 'combat', ev: 'combat.end', phase: 'P2', pt: 65000, src: 'CombatLogSession',
      d: {
        endedAtUtc: '2026-12-16T05:51:52.0000000Z',
        endReason: 'combat_ended',
        hadCombat: true,
        durationMs: 90000,
        totalEvents: lines.length,
        droppedEvents: includeAnomalies ? 4 : 0,
        countsByLevel: { dbg: 3, inf: 11, wrn: 7, err: 4 },
        countsByCategory: { combat: 2, sched: 8, plan: 1, req: 1, target: 3, frame: 2, enc: 4, job: 5, acr: 1 },
        finalPhaseId: 'P2',
        finalPhaseElapsedMs: 65000,
        encounterTimeline: 'm4s.encounter.json',
        jobTimeline: 'm4s.bard.job.json',
      },
    },
  )

  return lines.map(l => JSON.stringify(l)).join('\n') + '\n'
}

test('parseTimeSpec handles ms, s, and clock notations', () => {
  assert.equal(parseTimeSpec('1500'), 1500)
  assert.equal(parseTimeSpec('-3000'), -3000)
  assert.equal(parseTimeSpec('12.5s'), 12500)
  assert.equal(parseTimeSpec('-5s'), -5000)
  assert.equal(parseTimeSpec('1:23.4'), 83400)
  assert.equal(parseTimeSpec('-0:05.0'), -5000)
  assert.equal(parseTimeSpec('2:00'), 120000)
})

test('ZIP reader extracts stored, deflated, and Data-Descriptor .jsonl entries', () => {
  const fight1 = makeRichFightJsonl({
    fightId: '20261216_050000_T1238_BRD_0001',
    startedAtUtc: '2026-12-16T05:00:00.0000000Z',
    includeAnomalies: false,
  })
  const fight2 = makeRichFightJsonl({
    fightId: '20261216_055022_T1238_BRD_0002',
    startedAtUtc: '2026-12-16T05:50:22.0000000Z',
    includeAnomalies: true,
  })

  const zipBuf = buildZipArchive([
    { name: 'combats/20261216_050000_T1238_BRD_0001.jsonl', content: fight1, method: 0, useDataDescriptor: false },
    { name: 'combats/20261216_055022_T1238_BRD_0002.jsonl', content: fight2, method: 8, useDataDescriptor: true },
    { name: 'Log-20261216.log', content: 'ignored text file', method: 8, useDataDescriptor: false },
  ])

  const entries = readJsonlEntriesFromZipBuffer(zipBuf)
  assert.equal(entries.length, 2)
  assert.equal(entries[0].name, 'combats/20261216_050000_T1238_BRD_0001.jsonl')
  assert.equal(entries[1].name, 'combats/20261216_055022_T1238_BRD_0002.jsonl')
})

test('loader supports single .jsonl, directory/combats/, and .zip newest-first', (t) => {
  const dir = makeTempDir(t)
  const combatsDir = join(dir, 'combats')
  mkdirSync(combatsDir)

  const older = makeRichFightJsonl({
    fightId: '20261216_050000_T1238_BRD_0001',
    startedAtUtc: '2026-12-16T05:00:00.0000000Z',
    includeAnomalies: false,
  })
  const newer = makeRichFightJsonl({
    fightId: '20261216_055022_T1238_BRD_0002',
    startedAtUtc: '2026-12-16T05:50:22.0000000Z',
    includeAnomalies: true,
  })

  const olderPath = join(combatsDir, '20261216_050000_T1238_BRD_0001.jsonl')
  const newerPath = join(combatsDir, '20261216_055022_T1238_BRD_0002.jsonl')
  writeFileSync(olderPath, older, 'utf8')
  writeFileSync(newerPath, newer, 'utf8')

  const zipPath = join(dir, 'pack.zip')
  writeFileSync(zipPath, buildZipArchive([
    { name: 'combats/20261216_050000_T1238_BRD_0001.jsonl', content: older, method: 8, useDataDescriptor: false },
    { name: 'combats/20261216_055022_T1238_BRD_0002.jsonl', content: newer, method: 8, useDataDescriptor: true },
  ]))

  assert.equal(loadCombatLogs(newerPath).length, 1)

  const fromDir = loadCombatLogs(dir)
  assert.equal(fromDir.length, 2)
  assert.equal(fromDir[0].meta.fightId, '20261216_055022_T1238_BRD_0002')
  assert.equal(fromDir[1].meta.fightId, '20261216_050000_T1238_BRD_0001')

  const fromZip = loadCombatLogs(zipPath)
  assert.equal(fromZip.length, 2)
  assert.equal(fromZip[0].meta.fightId, '20261216_055022_T1238_BRD_0002')
})

test('query supports filters, time notations, action matching, and --context windows', (t) => {
  const dir = makeTempDir(t)
  const file = join(dir, '20261216_055022_T1238_BRD_0002.jsonl')
  writeFileSync(file, makeRichFightJsonl(), 'utf8')

  const [fight] = loadCombatLogs(file)

  // Action by name & numeric ID
  const byName = queryEvents(fight, { action: 'Heavy Shot' })
  assert.equal(byName.totalMatched, 1)
  assert.equal(byName.items[0].event.seq, 6)

  const byId = queryEvents(fight, { action: '16495' })
  assert.equal(byId.totalMatched, 2)

  // Time notation & phase filter
  const p2Range = queryEvents(fight, { phase: 'P2', from: '20s', to: '1:24.0', cat: 'plan' })
  assert.equal(p2Range.totalMatched, 1)
  assert.equal(p2Range.items[0].event.ev, 'plan.transition')

  // --pt-from / --pt-to & --text regex
  const ptSlice = queryEvents(fight, { ptFrom: '40s', ptTo: '45s', text: 'unexpected song' })
  assert.equal(ptSlice.totalMatched, 1)
  assert.equal(ptSlice.items[0].event.cat, 'acr')

  // Glob event filter + context
  const withCtx = queryEvents(fight, { ev: 'req.mit.*', context: 1 })
  assert.equal(withCtx.totalMatched, 1)
  assert.equal(withCtx.items.length, 3)
  assert.equal(withCtx.items[1].matched, true)
  assert.equal(withCtx.items[0].matched, false)

  // CLI query jsonl & compact
  const jsonOut = JSON.parse(runCliCmd(['query', file, '--cat', 'sched', '--ev', 'sched.submit.*', '--format', 'json']))
  assert.equal(jsonOut.totalMatched, 7)

  const compactOut = runCliCmd(['query', file, '--ev', 'plan.*', '--context', '1', '--format', 'compact'])
  assert.match(compactOut, /> #30 01:23\.400 inf plan plan\.transition/)
})

test('summary, timeline, diagnose (all/acr/encounter/job), and html CLI work end-to-end', (t) => {
  const dir = makeTempDir(t)
  const zipPath = join(dir, 'logs.zip')
  writeFileSync(zipPath, buildZipArchive([
    {
      name: 'combats/20261216_055022_T1238_BRD_0002.jsonl',
      content: makeRichFightJsonl({ includeAnomalies: true }),
      method: 8,
      useDataDescriptor: true,
    },
    {
      name: 'combats/20261216_050000_T1238_BRD_0001.jsonl',
      content: makeRichFightJsonl({
        fightId: '20261216_050000_T1238_BRD_0001',
        startedAtUtc: '2026-12-16T05:00:00.0000000Z',
        includeAnomalies: false,
      }),
      method: 8,
      useDataDescriptor: false,
    },
  ]))

  // list --json
  const listOut = JSON.parse(runCliCmd(['list', zipPath, '--json']))
  assert.equal(listOut.count, 2)
  assert.equal(listOut.fights[0].index, 1)
  assert.equal(listOut.fights[0].fightId, '20261216_055022_T1238_BRD_0002')

  // summary --fight 1 --json
  const summaryOut = JSON.parse(runCliCmd(['summary', zipPath, '--fight', '1', '--json']))
  assert.equal(summaryOut.phases.length, 2)
  assert.equal(summaryOut.actions.submitOk, 4)
  assert.equal(summaryOut.actions.submitFail, 3)
  assert.equal(summaryOut.timeline.largeSyncDrifts, 1)
  assert.ok(summaryOut.topAnomalies.length > 0)

  // timeline --json
  const tlOut = JSON.parse(runCliCmd(['timeline', zipPath, '--fight', '1', '--phase', 'P1', '--json']))
  assert.ok(tlOut.events.every(e => e.phase === 'P1'))
  assert.ok(tlOut.events.some(e => e.ev === 'req.mit.trigger'))

  // diagnose focuses
  const diagAll = JSON.parse(runCliCmd(['diagnose', zipPath, '--focus', 'all', '--json']))
  assert.equal(diagAll.status, 'issues')
  const idsAll = new Set(diagAll.findings.map(f => f.id))
  for (const expected of [
    'enc_sensor_trip',
    'job_script_error',
    'timeline_load_or_compile_issue',
    'job_action_drop',
    'enc_large_sync_drift',
    'frame_event_loss',
    'combat_log_dropped',
    'gcd_dead_zone',
    'sched_repeated_failures',
    'target_selection_issues',
    'frame_skip_or_gauge_anomaly',
    'job_prolonged_hold_burst',
    'acr_errors',
    'sched_burst_suppress',
  ]) {
    assert.ok(idsAll.has(expected), `Expected finding ${expected}`)
  }

  const diagEnc = diagnoseFight(loadCombatLogs(zipPath)[0], 'encounter')
  assert.ok(diagEnc.findings.every(f => f.scopes.includes('encounter')))
  assert.ok(diagEnc.findings.some(f => f.id === 'enc_sensor_trip'))
  assert.ok(!diagEnc.findings.some(f => f.id === 'acr_errors'))

  const diagJob = diagnoseFight(loadCombatLogs(zipPath)[0], 'job')
  assert.ok(diagJob.findings.every(f => f.scopes.includes('job')))
  assert.ok(diagJob.findings.some(f => f.id === 'job_prolonged_hold_burst'))

  const diagAcr = diagnoseFight(loadCombatLogs(zipPath)[0], 'acr')
  assert.ok(diagAcr.findings.every(f => f.scopes.includes('acr')))
  assert.ok(diagAcr.findings.some(f => f.id === 'gcd_dead_zone'))

  // html generation & </script> escaping
  const htmlPath = join(dir, 'report.html')
  runCliCmd(['html', zipPath, '--fight', '1', '--out', htmlPath])
  const html = readFileSync(htmlPath, 'utf8')
  assert.match(html, /AEAssist4 Combat Log/)
  assert.ok(html.includes('<\\/script> unsafe'))
  assert.ok(!html.includes('Unexpected song state </script>'))

  // Verify healthy fight (#2) produces healthy status
  const diagHealthy = JSON.parse(runCliCmd(['diagnose', zipPath, '--fight', '2', '--json']))
  assert.equal(diagHealthy.counts.error, 0)
})

test('diagnose suppresses GCD dead zone during combat.toggle disabled window and supports .NET ZipFile', (t) => {
  const dir = makeTempDir(t)
  const jsonlPath = join(dir, '20261216_060000_T1238_BRD_0003.jsonl')
  const rows = [
    { seq: 1, t: 0, m: 1000, lvl: 'inf', cat: 'combat', ev: 'combat.start', d: { schemaVersion: 1, fightId: 'toggle_test', startedAtUtc: '2026-12-16T06:00:00Z', territoryId: 1238, jobId: 'Bard', jobCode: 'BRD' } },
    { seq: 2, t: 100, m: 1100, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 97, kind: 'Gcd' } },
    { seq: 3, t: 500, m: 1500, lvl: 'inf', cat: 'combat', ev: 'combat.toggle', d: { enabled: false } },
    { seq: 4, t: 8000, m: 9000, lvl: 'inf', cat: 'combat', ev: 'combat.toggle', d: { enabled: true } },
    { seq: 5, t: 8200, m: 9200, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 97, kind: 'Gcd' } },
    { seq: 6, t: 9000, m: 10000, lvl: 'inf', cat: 'combat', ev: 'combat.end', d: { endReason: 'combat_ended', hadCombat: true, durationMs: 9000 } },
  ]
  writeFileSync(jsonlPath, rows.map(r => JSON.stringify(r)).join('\n') + '\n', 'utf8')

  const [fight] = loadCombatLogs(jsonlPath)
  const diag = diagnoseFight(fight, 'acr')
  assert.equal(diag.findings.some(f => f.id === 'gcd_dead_zone'), false)

  if (process.platform === 'win32') {
    const dotnetZip = join(dir, 'dotnet-optimal.zip')
    execFileSync('powershell', [
      '-NoProfile',
      '-Command',
      `$ErrorActionPreference = 'Stop'; Add-Type -AssemblyName System.IO.Compression; Add-Type -AssemblyName System.IO.Compression.FileSystem; $z = [System.IO.Compression.ZipFile]::Open('${dotnetZip.replace(/'/g, "''")}', 'Create'); [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, '${jsonlPath.replace(/'/g, "''")}', 'combats/20261216_060000_T1238_BRD_0003.jsonl', [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null; $z.Dispose()`,
    ], { windowsHide: true, stdio: 'pipe' })
    const loaded = loadCombatLogs(dotnetZip)
    assert.equal(loaded.length, 1)
    assert.equal(loaded[0].meta.fightId, 'toggle_test')
    assert.equal(loaded[0].events.length, 6)
  }
})

test('diagnose only flags GCD dead zones beyond the observed GCD duration', (t) => {
  const dir = makeTempDir(t)
  const jsonlPath = join(dir, '20261222_165219_T387_SMN_0018.jsonl')
  const rows = [
    { seq: 1, t: 0, m: 1000, lvl: 'inf', cat: 'combat', ev: 'combat.start', d: { schemaVersion: 1, fightId: 'gcd_window', startedAtUtc: '2026-12-22T16:52:19Z', territoryId: 387, jobId: 'Summoner', jobCode: 'SMN' } },
    { seq: 2, t: 0, m: 1000, lvl: 'inf', cat: 'sched', ev: 'sched.no_decision', d: { gcdRemainMs: 0, gcdDurMs: 3450, forMs: 0 } },
    { seq: 3, t: 1000, m: 2000, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 172, kind: 'Gcd' } },
    { seq: 4, t: 4450, m: 5450, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 172, kind: 'Gcd' } },
    { seq: 5, t: 7900, m: 8900, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 172, kind: 'Gcd' } },
    { seq: 6, t: 16000, m: 17000, lvl: 'inf', cat: 'sched', ev: 'sched.no_decision', d: { gcdRemainMs: 0, gcdDurMs: 3450, forMs: 5000 } },
    { seq: 7, t: 16500, m: 17500, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 172, kind: 'Gcd' } },
    { seq: 8, t: 17000, m: 18000, lvl: 'inf', cat: 'combat', ev: 'combat.end', d: { endReason: 'combat_ended', hadCombat: true, durationMs: 17000 } },
  ]
  writeFileSync(jsonlPath, rows.map(r => JSON.stringify(r)).join('\n') + '\n', 'utf8')

  const [fight] = loadCombatLogs(jsonlPath)
  const diag = diagnoseFight(fight, 'acr')
  const finding = diag.findings.find(f => f.id === 'gcd_dead_zone')
  assert.ok(finding)
  assert.equal(finding.count, 1)
  assert.equal(finding.samples[0].fromT, 7900)
  assert.equal(finding.samples[0].toT, 16500)
  assert.equal(finding.samples[0].gcdMs, 3450)
  assert.equal(finding.samples[0].thresholdMs, 4950)
})

test('summary, diagnose, and html track AoE/Burst toggles and distinguish host toggle payloads', (t) => {
  const dir = makeTempDir(t)
  const jsonlPath = join(dir, '20261217_120000_T339_PLD_0001.jsonl')
  const rows = [
    {
      seq: 1, t: 0, m: 1000, lvl: 'inf', cat: 'combat', ev: 'combat.start',
      d: {
        schemaVersion: 1,
        fightId: 'pld_toggles',
        startedAtUtc: '2026-12-17T12:00:00Z',
        territoryId: 339,
        jobId: 'Paladin',
        jobCode: 'PLD',
        aoeEnabled: false,
        burstEnabled: true,
        autoMitigation: false,
        autoInterrupt: true,
        proactiveAttack: false,
        dutyMode: 'HighEnd',
      },
    },
    { seq: 2, t: 100, m: 1100, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 9, actionName: 'fast-blade', kind: 'Gcd' } },
    { seq: 3, t: 500, m: 1500, lvl: 'inf', cat: 'combat', ev: 'combat.toggle', d: { toggle: 'burst', value: false } },
    { seq: 4, t: 1000, m: 2000, lvl: 'inf', cat: 'combat', ev: 'combat.heartbeat', d: { aoeEnabled: false, burstEnabled: false, autoMitigation: false, dutyMode: 'HighEnd' } },
    // AoE / Burst toggles must NOT suppress real GCD dead zones.
    { seq: 5, t: 5000, m: 6000, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 15, actionName: 'riot-blade', kind: 'Gcd' } },
    // Host stopped/enabled toggles MUST suppress GCD dead zones during stop window.
    { seq: 6, t: 5500, m: 6500, lvl: 'inf', cat: 'combat', ev: 'combat.toggle', d: { toggle: 'stopped', value: true } },
    { seq: 7, t: 5500, m: 6500, lvl: 'inf', cat: 'combat', ev: 'combat.toggle', d: { toggle: 'enabled', value: false } },
    { seq: 8, t: 11000, m: 12000, lvl: 'inf', cat: 'combat', ev: 'combat.toggle', d: { toggle: 'stopped', value: false } },
    { seq: 9, t: 11000, m: 12000, lvl: 'inf', cat: 'combat', ev: 'combat.toggle', d: { toggle: 'enabled', value: true } },
    { seq: 10, t: 11200, m: 12200, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 3539, actionName: 'rage-of-halone', kind: 'Gcd' } },
    { seq: 11, t: 12000, m: 13000, lvl: 'inf', cat: 'combat', ev: 'combat.end', d: { endReason: 'combat_ended', hadCombat: true, durationMs: 12000 } },
  ]
  writeFileSync(jsonlPath, rows.map(r => JSON.stringify(r)).join('\n') + '\n', 'utf8')

  const [fight] = loadCombatLogs(jsonlPath)
  const summary = buildFightSummary(fight)
  assert.equal(summary.toggles.aoeEnabled.initial, false)
  assert.equal(summary.toggles.aoeEnabled.final, false)
  assert.equal(summary.toggles.aoeEnabled.everDisabled, true)
  assert.equal(summary.toggles.burstEnabled.initial, true)
  assert.equal(summary.toggles.burstEnabled.final, false)
  assert.equal(summary.toggles.burstEnabled.everDisabled, true)
  assert.equal(summary.toggles.burstEnabled.changes.length, 1)
  assert.equal(summary.toggles.dutyMode.final, 'HighEnd')

  const summaryText = runCliCmd(['summary', jsonlPath])
  assert.match(summaryText, /Toggles: aoe=off\s+burst=off\(changed:1\)\s+autoMit=off\s+autoInt=on\s+proactive=off\s+dutyMode=HighEnd/)

  const diag = diagnoseFight(fight, 'acr')
  const ids = new Set(diag.findings.map(f => f.id))
  assert.equal(diag.status, 'warnings')
  assert.ok(ids.has('aoe_disabled'))
  assert.ok(ids.has('burst_disabled'))
  assert.ok(ids.has('gcd_dead_zone'))
  const deadZone = diag.findings.find(f => f.id === 'gcd_dead_zone')
  assert.equal(deadZone.count, 1)
  assert.equal(deadZone.samples[0].fromT, 100)
  assert.equal(deadZone.samples[0].toT, 5000)

  const htmlPath = join(dir, 'toggles.html')
  runCliCmd(['html', jsonlPath, '--out', htmlPath])
  const html = readFileSync(htmlPath, 'utf8')
  assert.match(html, /AoE: <b>OFF<\/b>/)
  assert.match(html, /Burst: <b>OFF \(1x\)<\/b>/)
})

test('diagnose emits PROC_CHAIN_DROPPED when proc status is acquired >=2x with 0 submissions and stays clean when fired', (t) => {
  const dir = makeTempDir(t)

  // Case 1: Positive detection via repeated StatusApplied (3852 -> 16485 Kaeshi: Goken) with 0 submissions
  const droppedPath = join(dir, '20261218_044235_T1193_SAM_0001.jsonl')
  const droppedRows = [
    { seq: 1, t: 0, m: 1000, lvl: 'inf', cat: 'combat', ev: 'combat.start', d: { schemaVersion: 1, fightId: 'sam_proc_dropped', startedAtUtc: '2026-12-18T04:42:35Z', territoryId: 1193, jobId: 'Samurai', jobCode: 'SAM' } },
    { seq: 2, t: 2000, m: 3000, lvl: 'dbg', cat: 'enc', ev: 'enc.event', d: { kind: 'StatusApplied', actorId: 100, targetId: 100, actionId: 3852 } },
    { seq: 3, t: 4000, m: 5000, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 7482, action: 'kasha', kind: 'Gcd' } },
    { seq: 4, t: 10000, m: 11000, lvl: 'dbg', cat: 'enc', ev: 'enc.event', d: { kind: 'StatusApplied', actorId: 100, targetId: 100, actionId: 3852 } },
    { seq: 5, t: 12000, m: 13000, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 7481, action: 'gekko', kind: 'Gcd' } },
    { seq: 6, t: 15000, m: 16000, lvl: 'inf', cat: 'combat', ev: 'combat.end', d: { endReason: 'combat_ended', hadCombat: true, durationMs: 15000 } },
  ]
  writeFileSync(droppedPath, droppedRows.map(r => JSON.stringify(r)).join('\n') + '\n', 'utf8')

  const [droppedFight] = loadCombatLogs(droppedPath)
  const diagDropped = diagnoseFight(droppedFight, 'acr')
  const procFinding = diagDropped.findings.find(f => f.id === 'PROC_CHAIN_DROPPED')
  assert.ok(procFinding, 'Expected PROC_CHAIN_DROPPED finding when proc status 3852 is gained 2x with 0 Kaeshi: Goken casts')
  assert.equal(procFinding.statusId, 3852)
  assert.deepEqual(procFinding.expectedActionIds, [16485])
  assert.equal(procFinding.gainCount, 2)
  assert.equal(procFinding.triggerOrGainCount, 2)
  assert.equal(procFinding.submittedCount, 0)

  const summaryDropped = buildFightSummary(droppedFight)
  assert.equal(summaryDropped.droppedProcChains.length, 1)
  assert.equal(summaryDropped.droppedProcChains[0].statusId, 3852)

  // Case 2: Positive detection via deterministic trigger action (Tenka Goken 7488 -> 3852 -> 16485)
  const triggerOnlyPath = join(dir, '20261218_044300_T1193_SAM_0002.jsonl')
  const triggerOnlyRows = [
    { seq: 1, t: 0, m: 1000, lvl: 'inf', cat: 'combat', ev: 'combat.start', d: { schemaVersion: 1, fightId: 'sam_trigger_dropped', startedAtUtc: '2026-12-18T04:43:00Z', territoryId: 1193, jobId: 'Samurai', jobCode: 'SAM' } },
    { seq: 2, t: 2000, m: 3000, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 7488, action: 'tenka-goken', kind: 'Gcd', attemptSeq: 1 } },
    { seq: 3, t: 2500, m: 3500, lvl: 'dbg', cat: 'sched', ev: 'sched.attempt', d: { state: 'Confirmed', actionId: 7488, action: 'tenka-goken', attemptSeq: 1 } },
    { seq: 4, t: 8000, m: 9000, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 7488, action: 'tenka-goken', kind: 'Gcd', attemptSeq: 2 } },
    { seq: 5, t: 8500, m: 9500, lvl: 'dbg', cat: 'sched', ev: 'sched.attempt', d: { state: 'Confirmed', actionId: 7488, action: 'tenka-goken', attemptSeq: 2 } },
    { seq: 6, t: 12000, m: 13000, lvl: 'inf', cat: 'combat', ev: 'combat.end', d: { endReason: 'combat_ended', hadCombat: true, durationMs: 12000 } },
  ]
  writeFileSync(triggerOnlyPath, triggerOnlyRows.map(r => JSON.stringify(r)).join('\n') + '\n', 'utf8')

  const [triggerFight] = loadCombatLogs(triggerOnlyPath)
  const diagTrigger = diagnoseFight(triggerFight, 'acr')
  const trigFinding = diagTrigger.findings.find(f => f.id === 'PROC_CHAIN_DROPPED')
  assert.ok(trigFinding, 'Expected PROC_CHAIN_DROPPED finding when Tenka Goken is cast 2x with 0 Kaeshi: Goken')
  assert.equal(trigFinding.statusId, 3852)
  assert.equal(trigFinding.triggerCount, 2)
  assert.equal(trigFinding.submittedCount, 0)

  // Case 3: Clean negative case — proc status acquired >=2x and corresponding proc action IS submitted
  const cleanPath = join(dir, '20261218_044400_T1193_SAM_0003.jsonl')
  const cleanRows = [
    { seq: 1, t: 0, m: 1000, lvl: 'inf', cat: 'combat', ev: 'combat.start', d: { schemaVersion: 1, fightId: 'sam_proc_clean', startedAtUtc: '2026-12-18T04:44:00Z', territoryId: 1193, jobId: 'Samurai', jobCode: 'SAM' } },
    { seq: 2, t: 2000, m: 3000, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 7488, action: 'tenka-goken', kind: 'Gcd', attemptSeq: 10 } },
    { seq: 3, t: 2100, m: 3100, lvl: 'dbg', cat: 'enc', ev: 'enc.event', d: { kind: 'StatusApplied', actorId: 100, targetId: 100, actionId: 3852 } },
    { seq: 4, t: 4000, m: 5000, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 16485, action: 'kaeshi-goken', kind: 'Gcd', attemptSeq: 11 } },
    { seq: 5, t: 10000, m: 11000, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 7488, action: 'tenka-goken', kind: 'Gcd', attemptSeq: 12 } },
    { seq: 6, t: 10100, m: 11100, lvl: 'dbg', cat: 'enc', ev: 'enc.event', d: { kind: 'StatusApplied', actorId: 100, targetId: 100, actionId: 3852 } },
    { seq: 7, t: 12000, m: 13000, lvl: 'inf', cat: 'sched', ev: 'sched.submit.ok', d: { actionId: 16485, action: 'kaeshi-goken', kind: 'Gcd', attemptSeq: 13 } },
    { seq: 8, t: 15000, m: 16000, lvl: 'inf', cat: 'combat', ev: 'combat.end', d: { endReason: 'combat_ended', hadCombat: true, durationMs: 15000 } },
  ]
  writeFileSync(cleanPath, cleanRows.map(r => JSON.stringify(r)).join('\n') + '\n', 'utf8')

  const [cleanFight] = loadCombatLogs(cleanPath)
  const diagClean = diagnoseFight(cleanFight, 'acr')
  assert.equal(diagClean.findings.some(f => f.id === 'PROC_CHAIN_DROPPED'), false)

  // Case 4: Custom --game-snapshot path detects non-builtin job proc chain
  const customSnapPath = join(dir, 'custom-snapshot.json')
  writeFileSync(customSnapPath, JSON.stringify({
    schemaVersion: 1,
    actions: { 99901: { name: 'Custom Proc Finisher', classJob: 'BRD', level: 80, isPvP: false, procStatusId: 9991 } },
    statuses: { 9991: { name: 'Custom Ready', classJobCategory: 'BRD', maxStacks: 0, isPvP: false } },
    procStatusToActions: { 9991: [99901] },
  }), 'utf8')
  const customLogPath = join(dir, '20261218_044500_T1193_BRD_0004.jsonl')
  const customRows = [
    { seq: 1, t: 0, m: 1000, lvl: 'inf', cat: 'combat', ev: 'combat.start', d: { schemaVersion: 1, fightId: 'brd_custom_proc', startedAtUtc: '2026-12-18T04:45:00Z', territoryId: 1193, jobId: 'Bard', jobCode: 'BRD' } },
    { seq: 2, t: 1000, m: 2000, lvl: 'dbg', cat: 'enc', ev: 'enc.event', d: { kind: 'StatusApplied', actorId: 1, targetId: 1, actionId: 9991 } },
    { seq: 3, t: 5000, m: 6000, lvl: 'dbg', cat: 'enc', ev: 'enc.event', d: { kind: 'StatusApplied', actorId: 1, targetId: 1, actionId: 9991 } },
    { seq: 4, t: 9000, m: 10000, lvl: 'inf', cat: 'combat', ev: 'combat.end', d: { endReason: 'combat_ended', hadCombat: true, durationMs: 9000 } },
  ]
  writeFileSync(customLogPath, customRows.map(r => JSON.stringify(r)).join('\n') + '\n', 'utf8')
  const cliOut = JSON.parse(runCliCmd(['diagnose', customLogPath, '--focus', 'acr', '--game-snapshot', customSnapPath, '--json']))
  const customFinding = cliOut.findings.find(f => f.id === 'PROC_CHAIN_DROPPED')
  assert.ok(customFinding)
  assert.equal(customFinding.statusId, 9991)
  assert.deepEqual(customFinding.expectedActionIds, [99901])
})

test('diagnose --focus trust parses trust.context, emits coverage-specific suggestions, and keeps legacy compatibility', (t) => {
  const dir = makeTempDir(t)
  const logPath = join(dir, '20261225_020000_T1314_BLM_0001.jsonl')
  const rows = [
    { seq: 1, t: 0, m: 1000, lvl: 'inf', cat: 'combat', ev: 'combat.start', d: { schemaVersion: 1, fightId: 'trust_forensics', startedAtUtc: '2026-12-25T02:00:00Z', territoryId: 1314, jobId: 'BlackMage', jobCode: 'BLM' } },
    { seq: 2, t: 100, m: 1100, lvl: 'inf', cat: 'trust', ev: 'trust.context', d: { dutyKey: 'd12mistwake', scriptState: 'Loaded', activeModule: 'D123ThundergustGriffinModule', stageId: 'P1', controlMovement: true, bossEngaged: true, arenaGateAllows: true, arena: { kind: 'Circle', cx: 281, cz: -620, p1: 20 } } },
    { seq: 3, t: 2000, m: 3000, lvl: 'wrn', cat: 'trust', ev: 'trust.hit.unplanned', d: { actionId: 45297, actionName: 'Thunderbolt', sourceEntityId: 100, sourceDataId: 19046, damage: 98000, coverage: 'untracked_has_cast', cast: { castType: 4, effectRange: 92, xAxis: 6, omenId: 101, castTotalMs: 5500 }, playerX: 281, playerZ: -620 } },
    { seq: 4, t: 3000, m: 4000, lvl: 'wrn', cat: 'trust', ev: 'trust.hit.unplanned', d: { actionId: 45337, actionName: 'ThunderclapConcerto', sourceEntityId: 101, sourceDataId: 19063, damage: 99000, coverage: 'script_active_hit_outside', hazards: [{ id: 1, actionId: 45337, kind: 'Cone', sdf: 1.25 }], playerX: 281, playerZ: -285 } },
    { seq: 5, t: 4000, m: 5000, lvl: 'wrn', cat: 'trust', ev: 'trust.hit.unplanned', d: { actionId: 45304, actionName: 'ElectrogeneticForce', sourceEntityId: 102, sourceDataId: 19046, damage: 162000, coverage: 'script_owned_not_active', playerX: 268, playerZ: -620 } },
    { seq: 6, t: 5000, m: 6000, lvl: 'wrn', cat: 'trust', ev: 'trust.hit.unplanned', d: { actionId: 45302, actionName: 'Rush', sourceEntityId: 103, sourceDataId: 19046, damage: 109000, coverage: 'script_active_hit_inside', solverState: 'moving_not_arrived', solver: { tier: 'L0Analytic', movementOwner: 'MicroSolver' }, playerX: 280, playerZ: -621 } },
    { seq: 7, t: 6000, m: 7000, lvl: 'wrn', cat: 'trust', ev: 'trust.hit.unplanned', d: { actionId: 99999, actionName: 'LegacyHit', sourceEntityId: 104, sourceDataId: 1234, damage: 5000, mechanicHint: 'tier=L0Stay', playerX: 0, playerZ: 0 } },
    { seq: 8, t: 7000, m: 8000, lvl: 'wrn', cat: 'trust', ev: 'trust.hit.unplanned', d: { actionId: 88888, actionName: 'UncastHit', sourceEntityId: 105, sourceDataId: 1235, damage: 12000, coverage: 'untracked_no_cast', playerX: 0, playerZ: 0 } },
    { seq: 9, t: 8000, m: 9000, lvl: 'inf', cat: 'combat', ev: 'combat.end', d: { endReason: 'combat_ended', hadCombat: true, durationMs: 8000 } },
  ]
  writeFileSync(logPath, rows.map(r => JSON.stringify(r)).join('\n') + '\n', 'utf8')

  const diag = JSON.parse(runCliCmd(['diagnose', logPath, '--focus', 'trust', '--json']))
  assert.equal(diag.trust.contexts.length, 1)
  assert.equal(diag.trust.latestContext.activeModule, 'D123ThundergustGriffinModule')
  assert.equal(diag.trust.latestContext.arena.kind, 'Circle')

  const byId = new Map(diag.trust.unplannedHits.byAction.map(h => [h.actionId, h]))
  assert.match(byId.get(45297).suggestion, /Add cast hazard.*CastType=4, EffectRange=92, XAxis=6, OmenId=101, CastTotalMs=5500/)
  assert.match(byId.get(45337).suggestion, /Geometry\/origin\/facing\/margin mismatch.*minSdf=1\.250y, kind=Cone/)
  assert.match(byId.get(45304).suggestion, /Owned by script but inactive on hit/)
  assert.match(byId.get(45302).suggestion, /Hit inside active hazard.*solverState=moving_not_arrived, tier=L0Analytic, owner=MicroSolver/)
  assert.match(byId.get(88888).suggestion, /Event-driven\/uncast hit.*enc\.event/)
  assert.match(byId.get(99999).suggestion, /^Patch encounter module for actionId 99999 \(LegacyHit\)/)

  const cliText = runCliCmd(['diagnose', logPath, '--focus', 'trust'])
  assert.match(cliText, /Trust Context: dutyKey=d12mistwake\s+scriptState=Loaded\s+activeModule=D123ThundergustGriffinModule/)
  assert.match(cliText, /Coverage/)
  assert.doesNotMatch(cliText, /Trust Dynamic Terrain Diffs/)
  assert.doesNotMatch(cliText, /Trust Arena Bounds Mismatches/)
})

test('diagnose --focus trust parses trust.terrain.diff and trust.arena_mismatch with advice and HTML output', (t) => {
  const dir = makeTempDir(t)
  const logPath = join(dir, '20261225_090000_T1295_PLD_0001.jsonl')
  const rows = [
    { seq: 1, t: 0, m: 1000, lvl: 'inf', cat: 'combat', ev: 'combat.start', d: { schemaVersion: 1, fightId: 'terrain_arena_test', startedAtUtc: '2026-12-25T09:00:00Z', territoryId: 1295, jobId: 'Paladin', jobCode: 'PLD' } },
    {
      seq: 2, t: 12000, m: 13000, lvl: 'inf', cat: 'trust', ev: 'trust.terrain.diff', phase: 'P2',
      d: {
        dutyKey: 't_x6fe_1295',
        stageId: 'P2',
        mapEffects: [{ index: 4, state: 2 }],
        disappearedCells: 18,
        disappearedAabb: { minX: -12, maxX: 12, minZ: 4, maxZ: 20 },
        restoredCells: 4,
        restoredAabb: { minX: -4, maxX: 4, minZ: -4, maxZ: 0 },
        reachableCells: 420,
        disconnectedCells: 6,
      },
    },
    {
      seq: 3, t: 15500, m: 16500, lvl: 'wrn', cat: 'trust', ev: 'trust.arena_mismatch', phase: 'P2',
      d: {
        dutyKey: 't_x6fe_1295',
        stageId: 'P2',
        kind: 'player_outside_bounds',
        durationSec: 1.75,
        playerX: 10.5,
        playerZ: 18.2,
        signedDistanceInside: -3.4,
        insideBlockedCells: 2,
        arenaKind: 'Rect',
      },
    },
    { seq: 4, t: 20000, m: 21000, lvl: 'inf', cat: 'combat', ev: 'combat.end', d: { endReason: 'combat_ended', hadCombat: true, durationMs: 20000 } },
  ]
  writeFileSync(logPath, rows.map(r => JSON.stringify(r)).join('\n') + '\n', 'utf8')

  const diag = JSON.parse(runCliCmd(['diagnose', logPath, '--focus', 'trust', '--json']))
  assert.equal(diag.trust.terrainDiffs.count, 1)
  assert.equal(diag.trust.terrainDiffs.totalDisappearedCells, 18)
  assert.equal(diag.trust.terrainDiffs.totalRestoredCells, 4)
  assert.equal(diag.trust.terrainDiffs.maxDisconnectedCells, 6)
  assert.deepEqual(diag.trust.terrainDiffs.items[0].disappearedAabb, { minX: -12, maxX: 12, minZ: 4, maxZ: 20 })
  assert.deepEqual(diag.trust.terrainDiffs.items[0].restoredAabb, { minX: -4, maxX: 4, minZ: -4, maxZ: 0 })
  assert.equal(diag.trust.terrainDiffs.items[0].reachableCells, 420)
  assert.equal(diag.trust.terrainDiffs.items[0].disconnectedCells, 6)

  assert.equal(diag.trust.arenaMismatches.count, 1)
  assert.equal(diag.trust.arenaMismatches.maxDurationSec, 1.75)
  assert.equal(diag.trust.arenaMismatches.kinds.player_outside_bounds, 1)
  assert.equal(diag.trust.arenaMismatches.items[0].signedDistanceInside, -3.4)
  assert.equal(diag.trust.arenaMismatches.items[0].insideBlockedCells, 2)
  assert.equal(diag.trust.arenaMismatches.items[0].arenaKind, 'Rect')

  const mismatchFinding = diag.findings.find(f => f.id === 'trust_arena_mismatch')
  assert.ok(mismatchFinding)
  assert.equal(mismatchFinding.severity, 'error')
  assert.match(mismatchFinding.suggestion, /SetCurrentBounds|DefaultBounds|ArenaCutout/)

  const cliText = runCliCmd(['diagnose', logPath, '--focus', 'trust'])
  assert.match(cliText, /Trust Dynamic Terrain Diffs/)
  assert.match(cliText, /Trust Arena Bounds Mismatches/)
  assert.match(cliText, /player_outside_bounds/)

  const htmlPath = join(dir, 'terrain.html')
  runCliCmd(['html', logPath, '--out', htmlPath])
  const html = readFileSync(htmlPath, 'utf8')
  assert.match(html, /Dynamic Terrain Diffs/)
  assert.match(html, /Arena Bounds Mismatches/)
  assert.match(html, /"terrainDiffs":\{"count":1/)
  assert.match(html, /"arenaMismatches":\{"count":1/)
  assert.match(html, /player_outside_bounds/)
})

test('audit-trust recursively aggregates arena mismatches and unplanned hits ranked by riskScore', (t) => {
  const dir = mkdtempSync(join(tmpdir(), 'ae4-audit-trust-'))
  t.after(() => rmSync(dir, { recursive: true, force: true }))
  const sub = join(dir, 'nested')
  mkdirSync(sub, { recursive: true })

  const highRiskPath = join(dir, '20261230_120000_T1085_MCH_0001.jsonl')
  writeFileSync(highRiskPath, [
    { seq: 1, t: -1000, m: 0, lvl: 'inf', cat: 'combat', ev: 'combat.start', d: { fightId: 'f-high', territoryId: 1085, dutyName: 'p7nagdistis' } },
    { seq: 2, t: 5000, m: 6000, lvl: 'inf', cat: 'trust', ev: 'trust.context', d: { dutyKey: 'p7nagdistis', stageId: 'P1' } },
    { seq: 3, t: 7000, m: 8000, lvl: 'wrn', cat: 'trust', ev: 'trust.arena_mismatch', d: { dutyKey: 'p7nagdistis', kind: 'script_outside_but_floor_solid', durationSec: 1.8 } },
    { seq: 4, t: 9000, m: 10000, lvl: 'wrn', cat: 'trust', ev: 'trust.hit.unplanned', d: { actionId: 30717, damage: 45000, coverage: 'avoided_miss' } },
    { seq: 5, t: 11000, m: 12000, lvl: 'inf', cat: 'combat', ev: 'combat.map_effect', d: { index: 0, state: 131073 } },
    { seq: 6, t: 15000, m: 16000, lvl: 'inf', cat: 'combat', ev: 'combat.end', d: { endReason: 'combat_ended', hadCombat: true, durationMs: 15000 } },
  ].map(r => JSON.stringify(r)).join('\n') + '\n', 'utf8')

  const cleanPath = join(sub, '20261230_121000_T995_PLD_0002.jsonl')
  writeFileSync(cleanPath, [
    { seq: 1, t: -1000, m: 0, lvl: 'inf', cat: 'combat', ev: 'combat.start', d: { fightId: 'f-clean', territoryId: 995, dutyName: 't_k5fa_995' } },
    { seq: 2, t: 10000, m: 11000, lvl: 'inf', cat: 'combat', ev: 'combat.end', d: { endReason: 'combat_ended', hadCombat: true, durationMs: 10000 } },
  ].map(r => JSON.stringify(r)).join('\n') + '\n', 'utf8')

  const report = JSON.parse(runCliCmd(['audit-trust', dir, '--json']))
  assert.equal(report.scannedFights, 2)
  assert.equal(report.flaggedFights, 1)
  assert.equal(report.totalArenaMismatches, 1)
  assert.equal(report.totalUnplannedHits, 1)
  assert.equal(report.fights[0].fightId, 'f-high')
  assert.equal(report.fights[0].dutyKey, 'p7nagdistis')
  assert.equal(report.fights[0].riskScore, 110)
  assert.equal(report.fights[0].mapEffectCount, 1)
  assert.equal(report.fights[1].fightId, 'f-clean')
  assert.equal(report.fights[1].riskScore, 0)
  assert.equal(report.byDuty[0].dutyKey, 'p7nagdistis')

  const textOut = runCliCmd(['audit-trust', dir])
  assert.match(textOut, /Audit Trust:/)
  assert.match(textOut, /p7nagdistis/)
  assert.match(textOut, /110/)
})
