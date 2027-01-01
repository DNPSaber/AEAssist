import { state, $, showToast, MAX_REPLAY_UPLOAD_BYTES, apiWrite, formatMs, escapeHtml, replaySource } from './studio-shared.js';
import { stopPlayback, syncScrubber, jumpReplayToMs, redrawReplayCanvas, bindPlayer, durationMs } from './studio-player.js';
import { tr } from './studio-i18n.js';
import { exportFixture, chooseRange, showIncident, renderDiagJumpList, updateDiagCounts } from './studio-review.js';

function resetReplayState() {
  stopPlayback();
  state.replay.playheadMs = 0;
  state.replay.mode = '';
  state.replay.title = '';
  $('replay-stage-title').textContent = tr('replay.canvasTitle');
  $('replay-meta-pills').replaceChildren();
  $('replay-scorecard').replaceChildren();
  state.replay.durationMs = 0;
  state.replay.review = [];
  state.replay.solverDecisions = [];
  state.replay.frames = [];
  state.replay.frameIdx = 0;
  state.replay.unplannedHits = [];
  state.replay.guardFallbacks = [];
  state.replay.slotRebinds = [];
  state.replay.landmarks = [];
  state.replay.anomalies = [];
  state.replay.gantt = null;
  state.replay.waymarks = null;
  state.replay.highlightHit = null;
}

export async function loadLatestReplay() {
  const revision = ++state.replay.revision;
  const { ok, data } = await apiWrite('POST', '/api/replay/latest', {});
  if (revision !== state.replay.revision) return;
  if (!ok) {
    showToast(data?.errorCode === 'STUDIO-NO-COMPLETED-LOG' ? tr('replay.noLog') : data?.error || tr('replay.noLog'), 'error');
    return;
  }
  state.replay.rawText = '';
  state.replay.rawKind = 'combatlog';
  state.replay.inputPath = data.inputPath;
  applyParsedCombatLog(data.log);
}

async function handleReplayFileText(name, text) {
  const revision = ++state.replay.revision;
  state.replay.inputPath = null;
  state.replay.inputDuration = 0;
  resetReplayState();
  updateDiagCounts();
  renderDiagJumpList();
  syncScrubber();
  redrawReplayCanvas();
  state.replay.rawText = text;
  if (name.toLowerCase().endsWith('.jsonl') || (text.includes('"ev"') && text.includes('"seq"') && text.includes('\n'))) {
    state.replay.rawKind = 'combatlog';
    const { ok, data } = await apiWrite('POST', '/api/parse-combat-log', { jsonlContent: text });
    if (revision !== state.replay.revision) return;
    if (!ok) {
      showToast(data.error || 'Parse combat-log failed', 'error');
      return;
    }
    applyParsedCombatLog(data);
    showToast(`Parsed ${data.metadata.totalLines} lines (${data.frames.length} frames)`, 'success');
  } else {
    let parsed;
    try {
      parsed = JSON.parse(text);
    } catch (err) {
      showToast(`Invalid JSON file: ${err?.message || err}`, 'error');
      return;
    }
    if (Array.isArray(parsed?.frames)) {
      state.replay.rawKind = 'trace';
      applyReplayTrace(parsed);
      showToast(`Loaded replay-trace (${parsed.frames.length} frames)`, 'success');
    } else {
      state.replay.rawKind = 'fflogs';
      await previewFflogs();
    }
  }
}

async function previewFflogs() {
  const revision = ++state.replay.revision;
  const { ok, data } = await apiWrite('POST', '/api/replay/tape', {
    ...replaySource(), partyPosition: $('replay-position').value,
  });
  if (revision !== state.replay.revision) return;
  if (!ok) return showToast(data?.error || 'FFLogs preview failed', 'error');
  resetReplayState();
  const tape = data.trace;
  Object.assign(state.replay, {
    mode: 'tape', title: data.dutyName || 'FFLogs', frames: tape.frames,
    durationMs: tape.durationMs, inputDuration: tape.durationMs,
    gantt: { mode: 'tape', phaseTrack: tape.phaseTrack, castTrack: tape.castTrack, damageTrack: tape.damageTrack },
  });
  if (tape.partyPosition && [...$('replay-position').options].some(o => o.value === tape.partyPosition))
    $('replay-position').value = tape.partyPosition;
  $('replay-stage-title').textContent = state.replay.title;
  $('replay-meta-pills').textContent = 'T:' + data.territoryId + ' · ' + formatMs(tape.durationMs);
  renderScorecard([
    { k: tr('axis.phases'), v: tape.phaseTrack.length },
    { k: tr('replay.castTrack'), v: tape.castTrack.length },
    { k: tr('replay.damageTrack'), v: tape.damageTrack.length },
    { k: tr('replay.frames'), v: tape.frames.length },
  ]);
  updateDiagCounts();
  renderDiagJumpList();
  syncScrubber();
  redrawReplayCanvas();
}

function applyParsedCombatLog(data) {
  resetReplayState();
  state.replay.mode = 'log';
  state.replay.frames = data.frames || [];
  state.replay.review = data.review || [];
  state.replay.solverDecisions = data.solverDecisions || [];
  state.replay.durationMs = data.metadata?.durationMs || 0;
  state.replay.inputDuration = durationMs();
  state.replay.anomalies = state.replay.review.map(item => ({ ...item, severity: 'fatal' }));
  state.replay.gantt = {
    mode: 'log',
    solver: state.replay.solverDecisions.map(d => ({ startMs: d.atMs, endMs: d.atMs + 350 })),
    ...Object.fromEntries(['unplanned-hit', 'gcd-gap', 'interruption'].map(kind => [
      kind, state.replay.review.filter(item => item.kind === kind).map(item => ({
        startMs: item.atMs, endMs: item.endMs || item.atMs + 300, highlight: true,
      })),
    ])),
  };
  if (data.metadata?.partyPosition && [...$('replay-position').options].some(o => o.value === data.metadata.partyPosition))
    $('replay-position').value = data.metadata.partyPosition;
  state.replay.unplannedHits = data.unplannedHits || [];
  state.replay.guardFallbacks = data.guardFallbacks || [];
  state.replay.slotRebinds = data.slotRebinds || [];
  state.replay.landmarks = data.landmarks || [];

  $('replay-module-key').value = data.metadata?.moduleKey || '';

  $('replay-stage-title').textContent = state.replay.title = data.metadata?.dutyName || data.metadata?.fightId || 'Combat Log';
  $('replay-meta-pills').innerHTML = `
    <span class="meta-pill">T:${data.metadata?.territoryId || 0}</span>
    <span class="meta-pill">${data.metadata?.trustEventCount || 0} Trust Events</span>
    <span class="meta-pill">${formatMs(data.metadata?.durationMs || 0)}</span>`;

  renderScorecard([
    { k: 'Unplanned Hits', v: state.replay.unplannedHits.length, bad: state.replay.unplannedHits.length > 0 },
    { k: 'Guard Fallbacks', v: state.replay.guardFallbacks.length, bad: state.replay.guardFallbacks.length > 0 },
    { k: 'Slot Rebinds', v: state.replay.slotRebinds.length },
    { k: 'BB Landmarks', v: state.replay.landmarks.length },
    { k: tr('replay.frames'), v: state.replay.frames.length },
  ]);

  updateDiagCounts();
  renderDiagJumpList();
  if (state.replay.review.length) showIncident(state.replay.review[0], 'review');
  else {
    chooseRange(0);
    syncScrubber();
    redrawReplayCanvas();
  }
}

function applyReplayTrace(trace, comparison = null) {
  resetReplayState();
  state.replay.frames = trace.frames || [];
  state.replay.mode = 'simulation';
  $('replay-stage-title').textContent = state.replay.title = trace.moduleKey || trace.fightKey || tr('replay.canvasTitle');
  state.replay.unplannedHits = (trace.hitEvents || []).filter(h => h.wasHit && !h.isUnavoidable).map((h, i) => ({
    seq: i + 1,
    atMs: h.atMs,
    phase: h.phase,
    actionId: h.actionId,
    actionName: h.actionName || `Action#${h.actionId}`,
    damage: 0,
    mechanicHint: h.reason,
    playerX: h.serverPlayerX,
    playerZ: h.serverPlayerZ,
  }));

  const m = trace.metrics || {};
  const cards = [
    { k: 'Avoidable Hits', v: m.avoidableHits ?? 0, bad: (m.avoidableHits ?? 0) > 0, good: (m.avoidableHits ?? 0) === 0 },
    { k: 'Melee Uptime', v: `${((m.meleeUptimeRatio ?? 0) * 100).toFixed(1)}%` },
    { k: 'Move Distance', v: `${(m.totalMoveDistanceYalms ?? 0).toFixed(1)}y` },
    { k: 'Min Safety Margin', v: `${(m.minSafetyMarginYalms ?? 0).toFixed(2)}y` },
    { k: 'Avg Script Frame', v: `${(m.avgScriptFrameUs ?? 0).toFixed(1)} us` },
  ];
  if (comparison) {
    cards.unshift({
      k: `A/B Winner (${comparison.labelA} vs ${comparison.labelB})`,
      v: `${comparison.winner} (${comparison.winnerReasonCode})`,
      good: true,
    });
  }
  renderScorecard(cards);
  updateDiagCounts();
  renderDiagJumpList();
  syncScrubber();
  redrawReplayCanvas();
}

async function runServerReplay() {
  if ((!state.replay.rawText && !state.replay.inputPath) || state.replay.rawKind === 'trace') {
    showToast('Load a combat-log .jsonl or FFLogs .json first.', 'error');
    return;
  }
  const encOptOverrides = state.enc.current && state.enc.optionOverrides && Object.keys(state.enc.optionOverrides).length > 0
    ? { ...state.enc.optionOverrides }
    : null;
  const body = {
    moduleKey: $('replay-module-key').value.trim() || null,
    partyPosition: $('replay-position').value,
    strategyPresetId: $('replay-preset-a').value.trim() || null,
    compareStrategyPresetId: $('replay-preset-b').value.trim() || null,
    optionOverrides: encOptOverrides,
    inputKind: state.replay.rawKind === 'fflogs' ? 'fflogs' : 'combatlog',
    ...replaySource(),
    stepMs: 50,
    captureFrameTrace: true,
  };
  try {
    const revision = ++state.replay.revision;
    const { ok, data } = await apiWrite('POST', '/api/replay', body);
    if (revision !== state.replay.revision) return;
    if (!ok) {
      showToast(data?.error || 'Replay failed', 'error');
      return;
    }
    if (data.trace) applyReplayTrace(data.trace, data.comparison || null);
    showToast(`Replay finished (${data.mode})`, 'success');
  } catch (err) {
    showToast(`Replay failed: ${err?.message || err}`, 'error');
  }
}

function renderScorecard(items) {
  $('replay-scorecard').innerHTML = items.map(it => `
    <div class="metric-card">
      <span>${escapeHtml(it.k)}</span>
      <span class="metric-val ${it.bad ? 'bad' : (it.good ? 'good' : '')}">${escapeHtml(String(it.v))}</span>
    </div>`).join('');
}

async function runTriEngineReplay() {
  if ((!state.replay.rawText && !state.replay.inputPath) || state.replay.rawKind === 'trace') {
    showToast('Load a combat-log .jsonl or FFLogs .json first.', 'error');
    return;
  }
  const body = {
    encounterKey: $('replay-module-key').value.trim() || null,
    requestedJob: ($('replay-sub-job')?.value || '').trim() || null,
    explicitPartyPosition: $('replay-position').value || null,
    strategyPresetId: $('replay-preset-a').value.trim() || 'game8',
    inputKind: state.replay.rawKind === 'fflogs' ? 'fflogs' : 'combat-log',
    ...replaySource(),
    disableWaymarks: Boolean($('replay-no-waymarks')?.checked),
    explicitWaymarksJson: ($('replay-waymark-json')?.value || '').trim() || null,
  };
  const revision = ++state.replay.revision;
  const { ok, data } = await apiWrite('POST', '/api/tri-replay', body);
  if (revision !== state.replay.revision) return;
  if (!ok) {
    showToast(data.error || 'Tri-Engine replay failed', 'error');
    return;
  }
  const rep = data.report;
  resetReplayState();
  state.replay.frames = rep.frames || [];
  state.replay.mode = 'simulation';
  $('replay-stage-title').textContent = state.replay.title = rep.moduleKey || rep.fightKey || tr('replay.triEngine');
  state.replay.waymarks = data.waymarks || null;
  state.replay.gantt = rep.gantt || null;
  state.replay.anomalies = rep.anomalies || [];
  const allAnomalies = rep.anomalies || [];
  state.replay.unplannedHits = allAnomalies
    .filter(a => a.category === 'fatal-hit' || a.category === 'unplanned-hit' || a.category === 'coop-violation')
    .map(a => ({
      atMs: a.atMs,
      actionName: a.category,
      actionId: 0,
      damage: 0,
      mechanicHint: a.summary,
      playerX: a.playerX,
      playerZ: a.playerZ,
    }));
  state.replay.guardFallbacks = allAnomalies
    .filter(a => a.category === 'mitigation-miss' || a.category === 'knockback-exposed' || a.category === 'cast-interrupt')
    .map(a => ({
      atMs: a.atMs,
      reason: a.category,
      elapsedMs: 0,
      budgetMs: 0,
      breaches: 1,
      summary: a.summary,
    }));
  const sc = rep.scorecard || {};
  const gd = rep.ghostComparison || {};
  renderScorecard([
    { k: 'Fidelity', v: `${rep.fidelity?.tier || 'L3'} (${rep.waymarkSource})`, good: true },
    { k: 'Substitute', v: `${gd.substituteJob} vs ${gd.ghostJob} (${gd.fidelity})`, good: true },
    { k: 'Unplanned Hits', v: sc.unplannedHits ?? 0, bad: (sc.unplannedHits ?? 0) > 0, good: (sc.unplannedHits ?? 0) === 0 },
    { k: 'GCD Uptime', v: `${((sc.activeGcdUptime || 0) * 100).toFixed(1)}%` },
    { k: 'Eff. Pot/s', v: (sc.effectivePotencyPerSec || 0).toFixed(1) },
    { k: 'Mitigation', v: `${((sc.mitigationCoverageRate || 0) * 100).toFixed(0)}%` },
    { k: 'Cast Interrupts', v: sc.castInterrupts ?? 0, bad: (sc.castInterrupts ?? 0) > 0 },
    { k: 'vs Ghost dGCD', v: `${gd.deltaGcdCount >= 0 ? '+' : ''}${gd.deltaGcdCount ?? 0}` },
  ]);
  updateDiagCounts();
  renderDiagJumpList();
  syncScrubber();
  redrawReplayCanvas();
  showToast(`Tri-Engine finished in ${rep.elapsedWallMs}ms`, 'success');
}

function loadSampleCombatLog() {
  const sample = [
    JSON.stringify({ seq: 1, t: 0, f: 1, lvl: 'inf', cat: 'combat', ev: 'combat.start', d: { fightId: 'ucob_sample', territoryId: 733, dutyName: 'UCOB Sample', moduleKey: 'ucob', jobId: 'DRG', partyPosition: 'D1', durationMs: 12000 } }),
    JSON.stringify({ seq: 2, t: 0, f: 1, lvl: 'inf', cat: 'enc', ev: 'enc.target_seen', d: { actorId: 1, entityKind: 'Boss', name: 'Twintania', x: 0, z: -8 } }),
    JSON.stringify({ seq: 3, t: 0, f: 1, lvl: 'inf', cat: 'enc', ev: 'enc.target_seen', d: { actorId: 101, entityKind: 'Player', partyPos: 'D1', name: 'Self', x: -4, z: 4 } }),
    JSON.stringify({ seq: 4, t: 0, f: 1, lvl: 'inf', cat: 'enc', ev: 'enc.target_seen', d: { actorId: 102, entityKind: 'Player', partyPos: 'MT', name: 'Tank', x: 0, z: -12 } }),
    JSON.stringify({ seq: 5, t: 2000, f: 40, lvl: 'inf', cat: 'trust', ev: 'trust.bb.write', phase: 'P1', d: { kind: 'spatial', key: 'neurolink', val: 'NL-1 (6.5, -5.0)', x: 6.5, z: -5.0 } }),
    JSON.stringify({ seq: 6, t: 4000, f: 80, lvl: 'inf', cat: 'enc', ev: 'enc.cast', phase: 'P1', d: { actionId: 9901, sourceActorId: 1, x: -3, z: 3, radius: 6, durationMs: 3000 } }),
    JSON.stringify({ seq: 7, t: 4200, f: 84, lvl: 'inf', cat: 'trust', ev: 'trust.move.plan', phase: 'P1', d: { kind: 'avoid', x: 8.0, z: 2.0, dist: 12.1 } }),
    JSON.stringify({ seq: 8, t: 5500, f: 110, lvl: 'inf', cat: 'enc', ev: 'frame.actors', phase: 'P1', d: { actors: [{ id: 1, kind: 'Boss', x: 0, z: -6 }, { id: 101, kind: 'Player', pos: 'D1', x: 4.5, z: 3.0 }, { id: 102, kind: 'Player', pos: 'MT', x: 1.0, z: -11 }] } }),
    JSON.stringify({ seq: 9, t: 6200, f: 124, lvl: 'wrn', cat: 'trust', ev: 'trust.slot.rebind', phase: 'P1', d: { mechanic: 'fireball_stack', oldSlot: 2, newSlot: 4, reason: 'ally_occupied' } }),
    JSON.stringify({ seq: 10, t: 7500, f: 150, lvl: 'wrn', cat: 'trust', ev: 'trust.guard.fallback', phase: 'P1', d: { reason: 'frame_budget_exceeded', elapsedMs: 2.8, budgetMs: 1.5, breaches: 2 } }),
    JSON.stringify({ seq: 11, t: 8800, f: 176, lvl: 'wrn', cat: 'trust', ev: 'trust.hit.unplanned', phase: 'P1', d: { actionId: 9899, actionName: 'TwisterAOE', sourceDataId: 8159, damage: 45000, mechanicHint: 'twister_clip', playerX: 5.2, playerZ: 2.4 } }),
    JSON.stringify({ seq: 12, t: 10500, f: 210, lvl: 'inf', cat: 'trust', ev: 'trust.bb.write', phase: 'P1', d: { kind: 'spatial', key: 'CRYSTAL', val: 'CRYSTAL (-7.0, 5.5)', x: -7.0, z: 5.5 } }),
  ].join('\n');
  handleReplayFileText('sample.jsonl', sample);
}

export function bindReplayEvents() {
  bindPlayer();
  $('btn-export-fixture').addEventListener('click', exportFixture);
  $('btn-last-replay').addEventListener('click', loadLatestReplay);
  $('replay-file-input').addEventListener('change', async e => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    if (file.size > MAX_REPLAY_UPLOAD_BYTES) {
      showToast(`File too large (${Math.round(file.size / 1048576)} MiB > 64 MiB limit).`, 'error');
      return;
    }
    try {
      const text = await file.text();
      await handleReplayFileText(file.name, text);
    } catch (err) {
      showToast(`Failed to read file: ${err?.message || err}`, 'error');
    }
  });
  const drop = $('replay-file-drop');
  drop.addEventListener('dragover', e => { e.preventDefault(); });
  drop.addEventListener('drop', async e => {
    e.preventDefault();
    const file = e.dataTransfer?.files?.[0];
    if (!file) return;
    if (file.size > MAX_REPLAY_UPLOAD_BYTES) {
      showToast(`File too large (${Math.round(file.size / 1048576)} MiB > 64 MiB limit).`, 'error');
      return;
    }
    try {
      const text = await file.text();
      await handleReplayFileText(file.name, text);
    } catch (err) {
      showToast(`Failed to read dropped file: ${err?.message || err}`, 'error');
    }
  });
  $('btn-run-replay').addEventListener('click', runServerReplay);
  $('replay-position').addEventListener('change', () => {
    if (state.replay.mode === 'tape') previewFflogs();
  });
  $('btn-raw-replay').addEventListener('click', async () => {
    if (state.replay.rawKind === 'fflogs') return previewFflogs();
    if (state.replay.inputPath) {
      const revision = ++state.replay.revision;
      const { ok, data } = await apiWrite('POST', '/api/parse-combat-log', { filePath: state.replay.inputPath });
      if (revision !== state.replay.revision) return;
      if (!ok) return showToast(data?.error || 'Parse combat-log failed', 'error');
      applyParsedCombatLog(data);
    } else if (state.replay.rawText) await handleReplayFileText('source.jsonl', state.replay.rawText);
  });
  const triBtn = $('btn-run-tri-replay');
  if (triBtn) triBtn.addEventListener('click', runTriEngineReplay);
  const ganttCanvas = $('replay-gantt-canvas');
  if (ganttCanvas) {
    ganttCanvas.addEventListener('click', e => {
      const rect = ganttCanvas.getBoundingClientRect();
      const cx = e.clientX - rect.left;
      const hit = (state.replay.ganttPins || []).find(p => Math.abs(p.x - cx) <= p.r);
      if (hit) {
        showIncident(hit.anomaly, 'review');
        return;
      }
      const labelW = 92;
      const plotW = Math.max(40, rect.width - labelW - 12);
      const durMs = durationMs();
      if (durMs > 0 && cx >= labelW) {
        jumpReplayToMs(((cx - labelW) / plotW) * durMs);
      }
    });
  }
  $('btn-load-sample-log').addEventListener('click', loadSampleCombatLog);
  $('replay-diag-tabs').querySelectorAll('.pill').forEach(p => {
    p.addEventListener('click', () => {
      state.replay.diagTab = p.getAttribute('data-dtab');
      $('replay-diag-tabs').querySelectorAll('.pill').forEach(x => x.classList.toggle('active', x === p));
      renderDiagJumpList();
    });
  });
}
