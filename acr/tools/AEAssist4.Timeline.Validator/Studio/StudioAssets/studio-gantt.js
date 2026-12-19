(() => {
  'use strict';

  const S = window.Studio;
  const LABEL_W = 174;
  const LANE_PAD_R = 28;

  S.getSchedule = () => (S.state.encounterDoc && S.state.encounterDoc.schedule) || (S.state.jobDoc && S.state.jobDoc.schedule) || null;
  S.getPhases = () => { const sc = S.getSchedule(); return (sc && sc.phaseGraph && Array.isArray(sc.phaseGraph.phases)) ? sc.phaseGraph.phases : []; };
  S.getPhaseById = phaseId => S.getPhases().find(p => p && p.id === phaseId) || null;
  S.getProjection = () => (S.state.editMode === 'combined' && S.state.jobDoc && S.state.projection) ? S.state.projection : null;
  S.formatSourceSpanShort = span => {
    if (!span || !span.filePath) return '';
    const base = String(span.filePath).split(/[\\/]/).pop() || span.filePath;
    return `${base}:L${span.startLine || 1}`;
  };
  S.formatSourceSpanFull = span => {
    if (!span || !span.filePath) return '';
    const s = Number(span.startLine || 1), e = Number(span.endLine || s);
    return e > s ? `${span.filePath}:L${s}-L${e}` : `${span.filePath}:L${s}`;
  };
  S.getProjectionItem = sel => {
    const proj = S.getProjection();
    if (!proj || !sel) return null;
    if (sel.lane === 'burst') return (proj.burstWindows || [])[sel.index] || null;
    if (sel.lane === 'mechanic') return (proj.mechanicWatches || []).find(w => w.index === sel.index) || (proj.mechanicWatches || [])[sel.index] || null;
    if (sel.lane === 'reactive') return (proj.reactiveWatches || []).find(w => w.index === sel.index) || (proj.reactiveWatches || [])[sel.index] || null;
    return null;
  };

  S.estimatePhaseDuration = function (phase) {
    if (!phase) return 60000;
    const expected = Number(phase.expectedDurationMs || 0);
    if (expected > 0) return Math.max(5000, expected);
    let maxEv = 0;
    for (const ev of (phase.events || [])) maxEv = Math.max(maxEv, Number(ev.offsetMs || 0) + Math.max(2000, Number(ev.castMs || 0)));
    let maxWin = 0;
    for (const w of (phase.windows || [])) maxWin = Math.max(maxWin, Number(w.offsetMs || 0) + Number(w.durationMs || 0));
    let maxTime = 0;
    for (const tr of (phase.transitions || [])) {
      const trig = tr.trigger || {};
      if (String(trig.kind || '').toLowerCase() === 'time') maxTime = Math.max(maxTime, Number(trig.atMs || 0));
    }
    let maxSync = 0;
    for (const sp of (phase.syncPoints || [])) maxSync = Math.max(maxSync, Number(sp.expectedOffsetMs || 0) + Number(sp.windowAfterMs || 0));
    return Math.max(15000, maxEv, maxWin, maxTime, maxSync);
  };

  function detectRandomPhasePools(pg) {
    const pools = [], poolByPhaseId = {};
    if (!pg || !Array.isArray(pg.phases) || pg.phases.length === 0) return { pools, poolByPhaseId };
    const phaseIndex = {}, byId = {};
    pg.phases.forEach((p, idx) => { if (p && p.id) { phaseIndex[p.id] = idx; byId[p.id] = p; } });

    let index = 0;
    const indices = {}, lowlink = {}, onStack = {}, stack = [], rawSccs = [];
    function strongconnect(pid) {
      indices[pid] = index; lowlink[pid] = index; index++;
      stack.push(pid); onStack[pid] = true;
      const ph = byId[pid];
      for (const tr of ((ph && ph.transitions) || [])) {
        const w = tr && tr.targetPhaseId;
        if (!w || !byId[w]) continue;
        if (indices[w] === undefined) {
          strongconnect(w);
          lowlink[pid] = Math.min(lowlink[pid], lowlink[w]);
        } else if (onStack[w]) {
          lowlink[pid] = Math.min(lowlink[pid], indices[w]);
        }
      }
      if (lowlink[pid] === indices[pid]) {
        const scc = [];
        while (stack.length > 0) {
          const w = stack.pop();
          onStack[w] = false;
          scc.push(w);
          if (w === pid) break;
        }
        if (scc.length >= 2) {
          scc.sort((a, b) => phaseIndex[a] - phaseIndex[b]);
          rawSccs.push(scc);
        }
      }
    }
    for (const p of pg.phases) {
      if (p && p.id && indices[p.id] === undefined) strongconnect(p.id);
    }
    rawSccs.sort((a, b) => phaseIndex[a[0]] - phaseIndex[b[0]]);
    rawSccs.forEach((members, idx) => {
      const pool = { id: `pool-${idx}`, members, memberSet: new Set(members) };
      pools.push(pool);
      for (const m of members) poolByPhaseId[m] = pool;
    });
    return { pools, poolByPhaseId };
  }

  function generatePoolPermutations(members, limit = 24) {
    const results = [];
    const used = new Array(members.length).fill(false), cur = [];
    function backtrack() {
      if (results.length >= limit) return;
      if (cur.length === members.length) { results.push(cur.slice()); return; }
      for (let i = 0; i < members.length; i++) {
        if (used[i]) continue;
        used[i] = true; cur.push(members[i]);
        backtrack();
        cur.pop(); used[i] = false;
      }
    }
    backtrack();
    return results;
  }

  function syncPoolOrders(pools) {
    const next = {};
    for (const pool of pools) {
      const prev = S.state.poolOrders && S.state.poolOrders[pool.id];
      const valid = Array.isArray(prev)
        && prev.length === pool.members.length
        && pool.members.every(m => prev.includes(m));
      next[pool.id] = valid ? prev.slice() : pool.members.slice();
    }
    S.state.poolOrders = next;
  }

  function enumerateLinearPaths(pg, durations, poolByPhaseId, poolOrders) {
    if (!pg || !Array.isArray(pg.phases) || pg.phases.length === 0) return [];
    const byId = {};
    for (const p of pg.phases) { if (p && p.id) byId[p.id] = p; }
    const startId = pg.initialPhaseId && byId[pg.initialPhaseId] ? pg.initialPhaseId : pg.phases[0].id;
    const seenKeys = new Set(), results = [];

    function pushResult(path, usedPools) {
      const key = path.join('->');
      if (seenKeys.has(key)) return;
      seenKeys.add(key);
      const totalMs = path.reduce((acc, id) => acc + (durations[id] || 15000), 0);
      const disp = [];
      for (let i = 0; i < path.length; i++) {
        const pid = path[i], pool = poolByPhaseId[pid];
        if (pool && usedPools.includes(pool.id)) {
          const members = poolOrders[pool.id] || pool.members;
          disp.push(`[🎲 ${members.join(' → ')}]`);
          while (i + 1 < path.length && pool.memberSet.has(path[i + 1])) i++;
        } else {
          disp.push(pid);
        }
      }
      results.push({ phaseIds: path.slice(), poolIds: usedPools.slice(), totalMs, label: `${disp.join(' → ')} (${S.fmtSec(totalMs)})` });
    }

    function dfs(pid, path, visited, usedPools) {
      if (results.length >= 16) return;
      const pool = poolByPhaseId[pid];
      if (pool) {
        const order = (poolOrders && poolOrders[pool.id]) || pool.members;
        const added = [];
        for (const m of order) {
          if (!visited.has(m)) { visited.add(m); path.push(m); added.push(m); }
        }
        const poolPushed = !usedPools.includes(pool.id);
        if (poolPushed) usedPools.push(pool.id);
        const exits = [];
        for (const m of order) {
          const ph = byId[m]; if (!ph) continue;
          for (const tr of (ph.transitions || [])) {
            const nxt = tr.targetPhaseId;
            if (nxt && byId[nxt] && !pool.memberSet.has(nxt) && !visited.has(nxt) && !exits.includes(nxt)) exits.push(nxt);
          }
        }
        if (exits.length === 0) {
          pushResult(path, usedPools);
        } else {
          for (const nxt of exits) {
            visited.add(nxt); path.push(nxt);
            dfs(nxt, path, visited, usedPools);
            path.pop(); visited.delete(nxt);
          }
        }
        if (poolPushed) usedPools.pop();
        for (let k = added.length - 1; k >= 0; k--) { path.pop(); visited.delete(added[k]); }
        return;
      }

      const ph = byId[pid]; if (!ph) return;
      const nextTargets = [];
      for (const tr of (ph.transitions || [])) {
        const nxt = tr.targetPhaseId;
        if (!nxt || !byId[nxt] || visited.has(nxt)) continue;
        const nxtPool = poolByPhaseId[nxt];
        const canon = nxtPool ? nxtPool.id : nxt;
        if (!nextTargets.some(x => x.canon === canon)) nextTargets.push({ target: nxt, canon });
      }
      if (nextTargets.length === 0) {
        pushResult(path, usedPools);
        return;
      }
      for (const item of nextTargets) {
        const nxt = item.target;
        if (poolByPhaseId[nxt]) {
          dfs(nxt, path, visited, usedPools);
        } else {
          visited.add(nxt); path.push(nxt);
          dfs(nxt, path, visited, usedPools);
          path.pop(); visited.delete(nxt);
        }
      }
    }

    if (poolByPhaseId[startId]) dfs(startId, [], new Set(), []);
    else dfs(startId, [startId], new Set([startId]), []);
    return results;
  }

  S.computeGraphMetadata = function () {
    const sched = S.getSchedule() || {}, lengthMs = Number(sched.lengthMs || 180000), pg = sched.phaseGraph;
    const starts = {}, durations = {}, order = [];
    if (pg && Array.isArray(pg.phases) && pg.phases.length > 0) {
      const byId = {};
      for (const p of pg.phases) { if (p && p.id) { byId[p.id] = p; durations[p.id] = S.estimatePhaseDuration(p); } }
      const { pools, poolByPhaseId } = detectRandomPhasePools(pg);
      syncPoolOrders(pools);
      S.state.phasePools = pools;
      S.state.phasePoolByPhaseId = poolByPhaseId;

      const initial = pg.initialPhaseId && byId[pg.initialPhaseId] ? pg.initialPhaseId : pg.phases[0].id;
      starts[initial] = 0;
      const queue = [initial];
      while (queue.length > 0) {
        const pid = queue.shift(), ph = byId[pid], dur = durations[pid] || 15000;
        for (const tr of (ph.transitions || [])) {
          if (tr.targetPhaseId && byId[tr.targetPhaseId] && starts[tr.targetPhaseId] === undefined) {
            starts[tr.targetPhaseId] = Math.min(lengthMs, starts[pid] + dur);
            queue.push(tr.targetPhaseId);
          }
        }
      }
      for (const p of pg.phases) { if (!p || !p.id) continue; if (starts[p.id] === undefined) starts[p.id] = 0; order.push(p); }
      if (!byId[S.state.activePhaseId]) S.state.activePhaseId = initial;
      S.state.enumeratedPaths = enumerateLinearPaths(pg, durations, poolByPhaseId, S.state.poolOrders);
      if (S.state.selectedPathIndex >= S.state.enumeratedPaths.length) { S.state.selectedPathIndex = -1; S.state.viewMode = 'phase'; }
    } else {
      starts['global'] = 0; durations['global'] = lengthMs; S.state.activePhaseId = 'global';
      S.state.enumeratedPaths = []; S.state.phasePools = []; S.state.phasePoolByPhaseId = {}; S.state.poolOrders = {};
      S.state.selectedPathIndex = -1; S.state.viewMode = 'phase';
    }
    S.state.nominalStarts = starts; S.state.nominalDurations = durations; S.state.phaseOrder = order;
  };

  S.computeActiveViewLayout = function () {
    const sched = S.getSchedule() || {}, lengthMs = Number(sched.lengthMs || 180000), phases = S.getPhases();
    if (phases.length === 0) {
      return { isPathPreview: false, phasesToRender: [{ id: 'global', phase: null, startMs: 0, durationMs: lengthMs }], phaseStartById: { global: 0 }, allowedPhaseSet: null, viewLengthMs: Math.max(30000, lengthMs) };
    }
    if (S.state.viewMode === 'path' && S.state.selectedPathIndex >= 0 && S.state.enumeratedPaths[S.state.selectedPathIndex]) {
      const chosen = S.state.enumeratedPaths[S.state.selectedPathIndex], phaseStartById = {}, allowedPhaseSet = new Set(), phasesToRender = [];
      let cursor = 0;
      for (const pid of chosen.phaseIds) {
        const ph = S.getPhaseById(pid), dur = S.state.nominalDurations[pid] || S.estimatePhaseDuration(ph);
        phaseStartById[pid] = cursor; allowedPhaseSet.add(pid);
        phasesToRender.push({ id: pid, phase: ph, startMs: cursor, durationMs: dur });
        cursor += dur;
      }
      return { isPathPreview: true, phasesToRender, phaseStartById, allowedPhaseSet, viewLengthMs: Math.max(30000, cursor + 6000) };
    }
    const ph = S.getPhaseById(S.state.activePhaseId) || phases[0], dur = S.state.nominalDurations[ph.id] || S.estimatePhaseDuration(ph);
    return { isPathPreview: false, phasesToRender: [{ id: ph.id, phase: ph, startMs: 0, durationMs: dur }], phaseStartById: { [ph.id]: 0 }, allowedPhaseSet: new Set([ph.id]), viewLengthMs: Math.max(30000, dur + 6000) };
  };

  S.buildEventLookup = function () {
    const sched = S.getSchedule() || {}, map = {};
    for (const ev of (sched.events || [])) map[ev.id] = { ev, phaseId: ev.phaseId || 'global', phaseRef: null, offsetMs: Number(ev.offsetMs || 0) };
    for (const p of S.getPhases()) {
      for (const ev of (p.events || [])) map[ev.id] = { ev, phaseId: ev.phaseId || p.id, phaseRef: p, offsetMs: Number(ev.offsetMs || 0) };
    }
    return map;
  };

  S.formatTriggerSummary = function (trig) {
    const t = S.t;
    if (!trig || typeof trig !== 'object') return t('trig.unknown');
    const k = String(trig.kind || '').toLowerCase();
    if (k === 'time') return S.fmtSec(trig.atMs || 0);
    if (k === 'hp-below' || k === 'hpbelow') return t('trig.hpBelow', trig.hpPercent ?? 0);
    if (k === 'ability-cast' || k === 'abilitycast') {
      const act = S.locActionById(trig.actionId) || `#${trig.actionId}`;
      return String(trig.stage || '').toLowerCase() === 'finish' ? t('trig.castFinish', act) : t('trig.castStart', act);
    }
    if (k === 'action-effect' || k === 'actioneffect') {
      const act = S.locActionById(trig.actionId) || `#${trig.actionId}`;
      return t('trig.actionEffect', act);
    }
    if (k === 'actor-spawn' || k === 'actorspawn') {
      const tgt = (trig.entityDataId && S.locTargetByDataId(trig.entityDataId)) || trig.nameId || trig.entityDataId || '';
      return t('trig.actorSpawn', tgt);
    }
    if (k === 'actor-despawn' || k === 'actordespawn') {
      const tgt = (trig.entityDataId && S.locTargetByDataId(trig.entityDataId)) || trig.nameId || trig.entityDataId || '';
      return (trig.allCleared ? t('trig.actorDespawnAll', tgt) : t('trig.actorDespawn', tgt)).trim();
    }
    if (k === 'targetable-changed' || k === 'targetablechanged') return trig.targetable ? t('trig.targetableOn') : t('trig.targetableOff');
    if (k === 'voice-line' || k === 'voiceline') return trig.yellId ? t('trig.voiceYell', trig.yellId) : `"${String(trig.text || '').slice(0, 12)}"`;
    if (k === 'status-changed' || k === 'statuschanged') return trig.gained === false ? t('trig.statusLose', trig.statusId) : t('trig.statusGain', trig.statusId);
    if (k === 'headmarker') return t('trig.headmarker', trig.iconId);
    if (k === 'tether') return t('trig.tether', trig.tetherId);
    if (k === 'map-effect' || k === 'mapeffect') return t('trig.mapEffect', trig.mapIndex, trig.mapState);
    if (k === 'director-update' || k === 'directorupdate') return t('trig.directorUpdate', trig.directorUpdateId);
    if (k === 'action-timeline' || k === 'actiontimeline') return t('trig.actionTimeline', trig.actionTimelineId);
    if (k === 'variable') return `${trig.variableName}=${trig.variableValue ?? ''}`;
    if (k === 'all' || k === 'any') return (trig.children || trig.triggers || []).map(S.formatTriggerSummary).join(k === 'all' ? ' & ' : ' | ');
    return trig.kind || t('trig.trigger');
  };

  S.sortPhaseEventsAndSyncMitigations = function (phase) {
    if (!phase || !Array.isArray(phase.events)) return;
    phase.events.sort((a, b) => Number(a.offsetMs || 0) - Number(b.offsetMs || 0));
  };

  S.sortPhaseWindows = phase => { if (phase && Array.isArray(phase.windows)) phase.windows.sort((a, b) => Number(a.offsetMs || 0) - Number(b.offsetMs || 0)); };

  function packRows(items, gapPx = 8) {
    const sorted = items.slice().sort((a, b) => a.xStart - b.xStart || a.visualWidth - b.visualWidth);
    const rowEnds = [];
    for (const item of sorted) {
      let row = -1;
      for (let r = 0; r < rowEnds.length; r++) { if (rowEnds[r] + gapPx <= item.xStart) { row = r; break; } }
      if (row < 0) { row = rowEnds.length; rowEnds.push(0); }
      item.row = row;
      rowEnds[row] = item.xStart + item.visualWidth;
    }
    return { items: sorted, rowCount: Math.max(1, rowEnds.length) };
  }

  S.renderPhaseBar = function () {
    const { $, t, escapeHtml, fmtMs, fmtSec } = S;
    S.computeGraphMetadata();
    const phases = S.getPhases(), tabsWrap = $('phaseTabs');
    tabsWrap.innerHTML = '';

    if (phases.length === 0) {
      const chip = document.createElement('span'); chip.className = 'phase-tab active'; chip.textContent = t('label.global');
      tabsWrap.appendChild(chip);
      $('btnAddPhase').disabled = !S.state.encounterDoc; $('btnEditPhase').disabled = true;
      $('pathPreviewSelect').innerHTML = `<option value="">${escapeHtml(t('view.single'))}</option>`;
      $('phaseTopoRow').style.display = 'none';
      return;
    }
    $('btnAddPhase').disabled = !S.state.encounterDoc; $('btnEditPhase').disabled = !S.state.encounterDoc;

    const poolMap = S.state.phasePoolByPhaseId || {};
    for (const p of phases) {
      const btn = document.createElement('button');
      btn.type = 'button';
      const inPool = !!poolMap[p.id];
      btn.className = 'phase-tab'
        + (inPool ? ' pool-member' : '')
        + (S.state.viewMode === 'phase' && S.state.activePhaseId === p.id ? ' active' : '');
      const durS = Math.round((S.state.nominalDurations[p.id] || S.estimatePhaseDuration(p)) / 1000);
      const locPhName = S.locPhaseName(p);
      btn.innerHTML = `<span>${inPool ? '🎲 ' : ''}${escapeHtml(p.id)}</span><span class="dur">${durS}s</span>`;
      if (inPool) btn.dataset.help = 'randomPool';
      else if (locPhName && locPhName !== p.id) btn.title = locPhName;
      btn.onclick = () => S.switchToPhase(p.id);
      tabsWrap.appendChild(btn);
    }

    const pathSel = $('pathPreviewSelect');
    pathSel.innerHTML = `<option value="">${escapeHtml(t('view.single'))}</option>`;
    S.state.enumeratedPaths.forEach((p, idx) => {
      const opt = document.createElement('option'); opt.value = String(idx); opt.textContent = `${t('view.pathPrefix')}${p.label}`; pathSel.appendChild(opt);
    });
    pathSel.value = S.state.viewMode === 'path' && S.state.selectedPathIndex >= 0 ? String(S.state.selectedPathIndex) : '';

    const topoRow = $('phaseTopoRow');
    if (S.state.viewMode !== 'phase') {
      topoRow.style.display = 'flex';
      topoRow.innerHTML = '';
      const chosen = S.state.enumeratedPaths[S.state.selectedPathIndex];
      const leftSide = document.createElement('div'); leftSide.className = 'flow-side';
      const bannerLbl = document.createElement('span'); bannerLbl.className = 'flow-lbl'; bannerLbl.textContent = t('flow.pathBanner');
      const pathVal = document.createElement('span'); pathVal.textContent = chosen ? chosen.label : '';
      leftSide.appendChild(bannerLbl);
      leftSide.appendChild(pathVal);

      const usedPoolIds = (chosen && chosen.poolIds) || [];
      for (const poolId of usedPoolIds) {
        const pool = (S.state.phasePools || []).find(pl => pl.id === poolId);
        if (!pool) continue;
        const orderLbl = document.createElement('span'); orderLbl.className = 'flow-lbl has-help'; orderLbl.textContent = t('pool.orderLabel'); orderLbl.dataset.help = 'poolOrder';
        const orderSel = document.createElement('select'); orderSel.className = 'pool-order-select'; orderSel.dataset.help = 'poolOrder';
        const perms = generatePoolPermutations(pool.members);
        const curOrder = (S.state.poolOrders && S.state.poolOrders[pool.id]) || pool.members;
        const curKey = curOrder.join('->');
        for (const perm of perms) {
          const opt = document.createElement('option');
          opt.value = perm.join('->');
          opt.textContent = perm.join(' → ');
          orderSel.appendChild(opt);
        }
        orderSel.value = curKey;
        orderSel.onchange = () => {
          S.state.poolOrders[pool.id] = orderSel.value.split('->').filter(Boolean);
          S.renderWorkspace();
          if (!S.state.userZoomManual) requestAnimationFrame(() => S.fitZoomToViewport(true));
        };
        leftSide.appendChild(orderLbl);
        leftSide.appendChild(orderSel);
      }

      const rightSide = document.createElement('div'); rightSide.className = 'flow-side';
      const hintSpan = document.createElement('span'); hintSpan.textContent = t('flow.pathHint');
      rightSide.appendChild(hintSpan);
      topoRow.appendChild(leftSide);
      topoRow.appendChild(rightSide);
      return;
    }

    const activePh = S.getPhaseById(S.state.activePhaseId);
    if (!activePh) { topoRow.style.display = 'none'; return; }

    topoRow.style.display = 'flex'; topoRow.innerHTML = '';
    const leftGroup = document.createElement('div'); leftGroup.className = 'flow-side';
    const inLbl = document.createElement('span'); inLbl.className = 'flow-lbl has-help'; inLbl.textContent = t('flow.in'); inLbl.dataset.help = 'phaseFlow';
    leftGroup.appendChild(inLbl);

    const activePool = poolMap[activePh.id] || null;
    if (activePool) {
      const poolBadge = document.createElement('span'); poolBadge.className = 'pool-badge has-help'; poolBadge.dataset.help = 'randomPool';
      poolBadge.textContent = `${t('pool.badge')} (${activePool.members.join(' / ')})`;
      leftGroup.appendChild(poolBadge);
    }

    const sched = S.getSchedule(), isInitial = sched && sched.phaseGraph && sched.phaseGraph.initialPhaseId === activePh.id;
    if (isInitial) {
      const initPill = document.createElement('span'); initPill.className = 'status-pill'; initPill.textContent = t('flow.initial');
      leftGroup.appendChild(initPill);
    }

    const incoming = [];
    for (const p of phases) {
      for (const tr of (p.transitions || [])) {
        if (tr.targetPhaseId === activePh.id && !incoming.some(x => x.fromId === p.id)) incoming.push({ fromId: p.id, trigger: tr.trigger });
      }
    }
    for (const inc of incoming) {
      const chip = document.createElement('button'); chip.type = 'button'; chip.className = 'flow-chip in-chip';
      chip.textContent = `${inc.fromId} (${S.formatTriggerSummary(inc.trigger)})`;
      chip.onclick = () => S.switchToPhase(inc.fromId);
      leftGroup.appendChild(chip);
    }
    if (!isInitial && incoming.length === 0) {
      const warn = document.createElement('span'); warn.style.color = '#fca5a5'; warn.textContent = t('flow.unreachable');
      leftGroup.appendChild(warn);
    }

    const durSpan = document.createElement('span'); durSpan.style.marginLeft = '6px';
    durSpan.textContent = `${t('flow.local')} 00:00.00 ~ ${fmtMs(S.state.nominalDurations[activePh.id] || S.estimatePhaseDuration(activePh))}`;
    leftGroup.appendChild(durSpan);

    const rightGroup = document.createElement('div'); rightGroup.className = 'flow-side';
    const outLbl = document.createElement('span'); outLbl.className = 'flow-lbl has-help'; outLbl.textContent = t('flow.out'); outLbl.dataset.help = 'phaseFlow';
    rightGroup.appendChild(outLbl);

    (activePh.transitions || []).forEach((tr, idx) => {
      const chip = document.createElement('div'), key = `transition:${activePh.id}:${idx}`;
      const isIntraPool = activePool && activePool.memberSet.has(tr.targetPhaseId);
      chip.className = 'flow-chip' + (isIntraPool ? ' in-pool' : '') + (S.state.selected && S.state.selected.key === key ? ' selected' : '');
      const poolPrefix = activePool ? `[${isIntraPool ? t('pool.intraTag') : t('pool.exitTag')}] ` : '';
      chip.innerHTML = `<span>${escapeHtml(poolPrefix)}→ ${escapeHtml(tr.targetPhaseId)} (${escapeHtml(S.formatTriggerSummary(tr.trigger))})</span>`;
      chip.onclick = () => S.selectItem({ lane: 'transition', phaseId: activePh.id, index: idx, key });
      const jump = document.createElement('span'); jump.className = 'jump-mini'; jump.textContent = '↗';
      jump.onclick = ev => { ev.stopPropagation(); S.switchToPhase(tr.targetPhaseId); };
      chip.appendChild(jump);
      rightGroup.appendChild(chip);
    });

    const addTrBtn = document.createElement('button'); addTrBtn.type = 'button'; addTrBtn.className = 'xs'; addTrBtn.textContent = t('flow.addTrans'); addTrBtn.dataset.help = 'trackAdd';
    addTrBtn.onclick = () => S.addNodeByKind('transition');
    rightGroup.appendChild(addTrBtn);

    topoRow.appendChild(leftGroup); topoRow.appendChild(rightGroup);
  };

  S.switchToPhase = function (phaseId) {
    if (!S.getPhaseById(phaseId)) return;
    S.state.viewMode = 'phase'; S.state.selectedPathIndex = -1; S.state.activePhaseId = phaseId;
    S.renderWorkspace();
    if (!S.state.userZoomManual) requestAnimationFrame(() => S.fitZoomToViewport(true));
  };

  S.fitZoomToViewport = function (autoClamp = false) {
    const viewLayout = S.computeActiveViewLayout();
    const availW = Math.max(360, S.$('ganttWrap').clientWidth - LABEL_W - LANE_PAD_R);
    const raw = availW / (viewLayout.viewLengthMs / 1000);
    const minZ = autoClamp ? 5 : 4, maxZ = autoClamp ? 16 : 36;
    const fitted = Math.max(minZ, Math.min(maxZ, Math.floor(raw * 2) / 2));
    S.$('zoomSlider').value = String(fitted);
    S.renderGantt();
  };

  S.renderGantt = function () {
    const { $, t, enumLabel, escapeHtml, fmtMs, fmtRulerTick, fmtSec } = S;
    S.computeGraphMetadata();
    const viewLayout = S.computeActiveViewLayout();
    const { isPathPreview, phasesToRender, phaseStartById, allowedPhaseSet, viewLengthMs } = viewLayout;

    const pxPerSec = Number($('zoomSlider').value);
    $('zoomLabel').textContent = t('unit.pxPerSec', pxPerSec);

    const minLaneW = Math.max(420, $('ganttWrap').clientWidth - LABEL_W);
    const contentLaneW = Math.ceil((viewLengthMs / 1000) * pxPerSec) + LANE_PAD_R;
    const laneWidth = Math.max(minLaneW, contentLaneW);
    const gantt = $('ganttInner');
    gantt.style.width = `${laneWidth + LABEL_W}px`;
    gantt.innerHTML = '';

    const xOf = ms => Math.max(0, Math.round((ms / 1000) * pxPerSec));
    const stepMs = pxPerSec >= 18 ? 5000 : pxPerSec >= 9 ? 10000 : 30000;

    const hoverGuide = document.createElement('div'); hoverGuide.className = 'hover-guide';
    const hoverTimeTag = document.createElement('div'); hoverTimeTag.className = 'hover-time-tag';

    const ruler = document.createElement('div');
    ruler.className = 'track ruler';
    const firstPhaseLbl = phasesToRender[0].id === 'global' ? t('label.global') : phasesToRender[0].id;
    const rulerTitle = isPathPreview ? t('track.rulerPath') : `${t('track.rulerPhase')}${firstPhaseLbl}`;
    ruler.innerHTML = `<div class="track-label"><div class="track-label-main"><span class="track-label-title">${escapeHtml(rulerTitle)}</span></div></div><div class="track-lane"></div>`;
    const rLane = ruler.querySelector('.track-lane');
    for (let tMs = 0; tMs <= viewLengthMs; tMs += stepMs) {
      const tick = document.createElement('div'); tick.className = 'tick'; tick.style.left = `${xOf(tMs)}px`; tick.textContent = fmtRulerTick(tMs); rLane.appendChild(tick);
    }
    rLane.appendChild(hoverTimeTag);
    gantt.appendChild(ruler);
    gantt.appendChild(hoverGuide);

    if (isPathPreview) {
      const poolMap = S.state.phasePoolByPhaseId || {};
      const pRow = document.createElement('div'); pRow.className = 'track phase-header-track';
      pRow.innerHTML = `<div class="track-label"><div class="track-label-main"><span class="track-label-title">${escapeHtml(t('track.phaseHeader'))}</span></div></div><div class="track-lane"></div>`;
      const pLane = pRow.querySelector('.track-lane');
      for (const seg of phasesToRender) {
        const inPool = !!poolMap[seg.id];
        const blk = document.createElement('div');
        blk.className = 'phase-header-block' + (inPool ? ' phase-header-pool' : '');
        blk.style.left = `${xOf(seg.startMs)}px`;
        blk.style.width = `${Math.max(28, xOf(seg.startMs + seg.durationMs) - xOf(seg.startMs) - 3)}px`;
        const locPh = seg.phase ? S.locPhaseName(seg.phase) : '';
        blk.textContent = `${inPool ? '🎲 ' : ''}${seg.id}${locPh && locPh !== seg.id ? ` · ${locPh}` : ''}`;
        if (inPool) blk.dataset.help = 'randomPool';
        blk.onclick = () => S.switchToPhase(seg.id);
        pLane.appendChild(blk);
      }
      gantt.appendChild(pRow);
    }

    function resolvePhaseForPlotMs(ms) {
      if (!isPathPreview) return phasesToRender[0];
      for (const seg of phasesToRender) { if (ms >= seg.startMs && ms <= seg.startMs + seg.durationMs) return seg; }
      return phasesToRender[0];
    }

    function createLane(title, subtitle, helpKey, addKind) {
      const row = document.createElement('div'); row.className = 'track';
      const helpAttr = helpKey ? ` data-help="${escapeHtml(helpKey)}"` : '';
      row.innerHTML = `<div class="track-label">
        <div class="track-label-main"${helpAttr}>
          <div class="track-title-row">
            <span class="track-label-title${helpKey ? ' has-help' : ''}">${escapeHtml(title)}</span>
          </div>
          <span class="track-label-sub">${escapeHtml(subtitle)}</span>
        </div>
        ${addKind ? `<button type="button" class="track-add-btn" data-help="trackAdd">+</button>` : ''}
      </div><div class="track-lane"></div>`;
      if (addKind) row.querySelector('.track-add-btn').onclick = () => S.addNodeByKind(addKind);
      const lane = row.querySelector('.track-lane');
      for (let tMs = stepMs; tMs <= viewLengthMs; tMs += stepMs) {
        const gl = document.createElement('div'); gl.className = 'grid-line'; gl.style.left = `${xOf(tMs)}px`; lane.appendChild(gl);
      }
      if (isPathPreview) {
        for (let i = 1; i < phasesToRender.length; i++) {
          const bnd = document.createElement('div'); bnd.className = 'phase-boundary'; bnd.style.left = `${xOf(phasesToRender[i].startMs)}px`; lane.appendChild(bnd);
        }
      }
      if (addKind) {
        lane.addEventListener('dblclick', ev => {
          if (ev.target !== lane) return;
          const rect = lane.getBoundingClientRect();
          const plotMs = Math.max(0, Math.round((((ev.clientX - rect.left) / pxPerSec) * 1000) / 100) * 100);
          const seg = resolvePhaseForPlotMs(plotMs);
          S.addNodeByKind(addKind, Math.max(0, plotMs - seg.startMs), seg.id);
        });
      }
      gantt.appendChild(row);
      return lane;
    }

    gantt.onmousemove = ev => {
      const rect = rLane.getBoundingClientRect(), x = ev.clientX - rect.left;
      if (x < 0 || x > laneWidth) { hoverGuide.style.display = 'none'; hoverTimeTag.style.display = 'none'; return; }
      const ms = Math.max(0, Math.round(((x / pxPerSec) * 1000) / 100) * 100);
      hoverGuide.style.left = `${LABEL_W + x}px`; hoverGuide.style.display = 'block';
      hoverTimeTag.style.left = `${Math.max(20, x)}px`; hoverTimeTag.textContent = fmtMs(ms); hoverTimeTag.style.display = 'block';
    };
    gantt.onmouseleave = () => { hoverGuide.style.display = 'none'; hoverTimeTag.style.display = 'none'; };

    const sched = S.getSchedule() || {}, profile = S.getActiveProfile();

    // Downtime Lane
    const windowItems = [];
    if (S.getPhases().length === 0) {
      (sched.segments || []).forEach((seg, idx) => {
        const xStart = xOf(Number(seg.startMs || 0)), exactW = Math.max(18, xOf(Number(seg.endMs || 0)) - xStart);
        const text = `${enumLabel('windowKind', seg.window || 'untargetable')}`;
        windowItems.push({ kind: 'segment', idx, seg, phase: null, plotStartMs: Number(seg.startMs || 0), xStart, exactW, visualWidth: Math.max(exactW, Math.min(180, text.length * 7 + 18)), text });
      });
    } else {
      for (const segPhase of phasesToRender) {
        const ph = segPhase.phase; if (!ph) continue;
        (ph.windows || []).forEach((w, idx) => {
          const s = segPhase.startMs + Number(w.offsetMs || 0), e = s + Number(w.durationMs || 0);
          const xStart = xOf(s), exactW = Math.max(18, xOf(e) - xStart);
          const locTgt = w.targetId ? S.locTargetId(w.targetId) : '';
          const text = `${enumLabel('windowKind', w.window || 'untargetable')}${locTgt ? ` (${locTgt})` : ''}`;
          windowItems.push({ kind: 'phaseWindow', idx, w, phase: ph, phaseStart: segPhase.startMs, plotStartMs: s, xStart, exactW, visualWidth: Math.max(exactW, Math.min(180, text.length * 7 + 18)), text });
        });
      }
    }
    const laneWin = createLane(t('track.winTitle'), t('track.winSub'), 'trackWin', S.state.encounterDoc ? 'window' : null);
    const packedWin = packRows(windowItems, 8);
    laneWin.style.height = `${packedWin.rowCount * 28 + 8}px`;
    for (const item of packedWin.items) {
      const key = item.kind === 'segment' ? `window:global:${item.idx}` : `window:${item.phase.id}:${item.idx}`;
      const bar = document.createElement('div');
      bar.className = `bar draggable bar-window${S.state.selected && S.state.selected.key === key ? ' selected' : ''}`;
      bar.style.top = `${4 + item.row * 28}px`; bar.style.left = `${item.xStart}px`; bar.style.width = `${item.exactW}px`;
      bar.innerHTML = `<span class="bar-lbl">${escapeHtml(item.text)}</span>`;
      attachDragAndSelect(bar, () => ({ lane: 'window', phaseId: item.phase ? item.phase.id : 'global', index: item.idx, key: `window:${item.phase ? item.phase.id : 'global'}:${item.idx}` }), () => item.plotStartMs, newPlotMs => {
        if (item.kind === 'segment') {
          const dur = Math.max(500, Number(item.seg.endMs) - Number(item.seg.startMs));
          item.seg.startMs = Math.max(0, newPlotMs); item.seg.endMs = item.seg.startMs + dur;
          (sched.segments || []).sort((a, b) => a.startMs - b.startMs); item.idx = (sched.segments || []).indexOf(item.seg);
        } else {
          item.w.offsetMs = Math.max(0, newPlotMs - item.phaseStart); S.sortPhaseWindows(item.phase); item.idx = item.phase.windows.indexOf(item.w);
        }
        S.markEncounterDirty();
      });
      laneWin.appendChild(bar);
    }

    // Boss Events Lane
    const eventItems = [];
    for (const segPhase of phasesToRender) {
      const ph = segPhase.phase, list = ph ? (ph.events || []) : (sched.events || []);
      list.forEach((ev, idx) => {
        const plotMs = segPhase.startMs + Number(ev.offsetMs || 0), castMs = Math.max(0, Number(ev.castMs || 0));
        const xStart = xOf(plotMs), castW = Math.max(6, xOf(plotMs + castMs) - xStart), label = S.locEventName(ev);
        eventItems.push({ ev, idx, phase: ph, phaseId: segPhase.id, phaseStart: segPhase.startMs, plotMs, castW, xStart, visualWidth: Math.max(castW, Math.min(180, Math.max(84, label.length * 7 + 20))), label });
      });
    }
    const laneEv = createLane(t('track.evTitle'), t('track.evSub'), 'trackEv', S.state.encounterDoc ? 'event' : null);
    const packedEv = packRows(eventItems, 8);
    laneEv.style.height = `${packedEv.rowCount * 28 + 8}px`;
    for (const segPhase of phasesToRender) {
      if (!segPhase.phase) continue;
      for (const tr of (segPhase.phase.transitions || [])) {
        if (String((tr.trigger || {}).kind || '').toLowerCase() === 'time') {
          const g = document.createElement('div'); g.className = 'time-guide'; g.style.left = `${xOf(segPhase.startMs + Number(tr.trigger.atMs || 0))}px`; laneEv.appendChild(g);
        }
      }
    }
    for (const item of packedEv.items) {
      const ev = item.ev, key = `event:${ev.id}`;
      const bar = document.createElement('div');
      bar.className = `bar draggable bar-ev-${ev.severity || 'Medium'}${S.state.selected && S.state.selected.key === key ? ' selected' : ''}`;
      bar.style.top = `${4 + item.row * 28}px`; bar.style.left = `${item.xStart}px`; bar.style.width = `${item.visualWidth}px`;
      bar.innerHTML = `<div class="cast-fill" style="width:${Math.min(item.visualWidth, item.castW)}px;"></div><span class="bar-lbl">${escapeHtml(item.label)}</span>`;
      bar.title = `${item.label} [${enumLabel('eventKind', ev.kind || 'Mechanic')}] @ ${fmtMs(item.plotMs)}`;
      attachDragAndSelect(bar, () => ({ lane: 'event', phaseId: item.phaseId, eventId: ev.id, key }), () => item.plotMs, newPlotMs => {
        const oldOff = Number(ev.offsetMs || 0); ev.offsetMs = Math.max(0, newPlotMs - item.phaseStart);
        if (item.phase) S.sortPhaseEventsAndSyncMitigations(item.phase, ev, oldOff);
        else if (Array.isArray(sched.events)) sched.events.sort((a, b) => Number(a.offsetMs || 0) - Number(b.offsetMs || 0));
        S.markEncounterDirty();
      });
      laneEv.appendChild(bar);
    }

    // Encounter Mode Transitions Lane
    if (S.state.editMode === 'encounter' && S.getPhases().length > 0) {
      const trItems = [];
      for (const segPhase of phasesToRender) {
        const ph = segPhase.phase; if (!ph) continue;
        (ph.transitions || []).forEach((tr, idx) => {
          const trig = tr.trigger || {}, localAt = String(trig.kind || '').toLowerCase() === 'time' ? Number(trig.atMs || 0) : Math.max(0, segPhase.durationMs - 6000);
          const plotMs = segPhase.startMs + localAt, text = `→ ${tr.targetPhaseId} (${S.formatTriggerSummary(trig)})`;
          trItems.push({ ph, idx, tr, plotMs, xStart: xOf(plotMs), visualWidth: Math.min(220, Math.max(100, text.length * 7 + 16)), text });
        });
      }
      const laneTr = createLane(t('track.trTitle'), t('track.trSub'), 'trackTr', 'transition');
      const packedTr = packRows(trItems, 8);
      laneTr.style.height = `${packedTr.rowCount * 28 + 8}px`;
      for (const item of packedTr.items) {
        const key = `transition:${item.ph.id}:${item.idx}`, bar = document.createElement('div');
        bar.className = `bar bar-transition${S.state.selected && S.state.selected.key === key ? ' selected' : ''}`;
        bar.style.top = `${4 + item.row * 28}px`; bar.style.left = `${item.xStart}px`; bar.style.width = `${item.visualWidth}px`;
        bar.innerHTML = `<span class="bar-lbl">${escapeHtml(item.text)}</span>`;
        bar.onclick = ev => { ev.stopPropagation(); S.selectItem({ lane: 'transition', phaseId: item.ph.id, index: item.idx, key }); };
        laneTr.appendChild(bar);
      }
    }

    if (S.state.editMode !== 'combined' || !S.state.jobDoc) return;

    const proj = S.getProjection() || {};

    // Read-only Burst Lane (from JobPlanProjection.burstWindows)
    const burstArr = proj.burstWindows || [], burstItems = [];
    burstArr.forEach((b, idx) => {
      const pid = b.phaseId || 'global';
      if (allowedPhaseSet && pid !== '*' && pid !== 'global' && !allowedPhaseSet.has(pid)) return;
      const phaseStartInView = phaseStartById[pid] ?? 0;
      const plotMs = phaseStartInView + Number(b.startMs || 0);
      const dur = Math.max(500, Number(b.endMs || 0) - Number(b.startMs || 0));
      const xStart = xOf(plotMs), exactW = Math.max(24, xOf(plotMs + dur) - xStart), isHold = String(b.mode || 'allowed').toLowerCase() === 'forbidden';
      const labelText = `${isHold ? t('burst.hold') : t('burst.allow')} ${fmtMs(plotMs)}`;
      burstItems.push({ b, idx, plotMs, dur, isHold, xStart, exactW, visualWidth: Math.max(exactW, Math.min(185, labelText.length * 7 + 20)), labelText });
    });
    const laneBurst = createLane(t('track.burstTitle'), t('track.burstSub'), 'trackBurst', null);
    const packedBurst = packRows(burstItems, 8);
    laneBurst.style.height = `${packedBurst.rowCount * 28 + 8}px`;
    for (const item of packedBurst.items) {
      const key = `burst:${item.idx}`, bar = document.createElement('div');
      bar.className = `bar bar-readonly ${item.isHold ? 'bar-burst-forbidden' : 'bar-burst-allowed'}${S.state.selected && S.state.selected.key === key ? ' selected' : ''}`;
      bar.style.top = `${4 + item.row * 28}px`; bar.style.left = `${item.xStart}px`; bar.style.width = `${item.visualWidth}px`;
      bar.title = `${item.labelText}${item.b.sourceSpan ? ` (${S.formatSourceSpanFull(item.b.sourceSpan)})` : ''}`;
      bar.innerHTML = `<span class="bar-lbl">${escapeHtml(item.labelText)}</span>`;
      bar.onclick = ev => { ev.stopPropagation(); S.selectItem({ lane: 'burst', index: item.idx, key }); };
      laneBurst.appendChild(bar);
    }

    const activeAcrId = S.state.jobDoc && S.state.jobDoc.acrId;
    const resolveWatchActionName = w => {
      if (w.directCommand) return S.locSkillName(w.directCommand, activeAcrId, 'command', S.state.lang, profile);
      if (w.mutationKey) return S.locSkillName(w.mutationKey, activeAcrId, 'mutation', S.state.lang, profile);
      if (w.hotkeyKey) return S.locSkillName(w.hotkeyKey, activeAcrId, 'hotkey', S.state.lang, profile);
      if (w.holdBurstMaxDurationMs != null) return t('label.holdBurst');
      const noteText = S.locNote(w);
      if (noteText) return noteText;
      return w.handlerMethodName || (w.actionKind ? enumLabel('actionKind', w.actionKind) : '') || w.displayName || t('label.watch');
    };

    // Read-only Mechanic Watches Lane (from JobPlanProjection.mechanicWatches)
    const mechWatches = proj.mechanicWatches || [], mechItems = [];
    mechWatches.forEach(w => {
      const pid = w.phaseId || 'global';
      if (allowedPhaseSet && pid !== '*' && pid !== 'global' && !allowedPhaseSet.has(pid)) return;
      const phaseStartInView = phaseStartById[pid] ?? 0;
      let plotMs;
      if (w.triggerOffsetMs !== null && w.triggerOffsetMs !== undefined) plotMs = phaseStartInView + Number(w.triggerOffsetMs);
      else if (isPathPreview && w.nominalPlotMs !== null && w.nominalPlotMs !== undefined) plotMs = Number(w.nominalPlotMs);
      else plotMs = phaseStartInView + Number(w.eventOffsetMs || 0);
      plotMs = Math.max(0, plotMs);
      const dispName = resolveWatchActionName(w);
      const evName = S.locWatchEventName(w);
      const condBadge = w.isConditional ? `⚡ ${w.handlerMethodName || 'C#'}` : '';
      const cdMs = Number(w.cooldownMs || S.lookupCooldownMs(w.directCommand || '') || 0);
      const textWidth = dispName.length * 8.5 + (condBadge ? (condBadge.length * 7 + 16) : 0) + 18;
      mechItems.push({ w, plotMs, dispName, evName, condBadge, cdMs, xStart: xOf(plotMs), visualWidth: Math.min(240, Math.max(84, textWidth)) });
    });
    const laneMech = createLane(t('track.mitTitle'), t('track.mitSub'), 'trackMit', null);
    const packedMech = packRows(mechItems, 8), mechPitch = 34;
    laneMech.style.height = `${packedMech.rowCount * mechPitch + 8}px`;
    for (const item of packedMech.items) {
      const w = item.w, key = `mechanic:${w.index}`, top = 4 + item.row * mechPitch;
      if (item.cdMs > 0) {
        const cdDiv = document.createElement('div'); cdDiv.className = 'cd-span'; cdDiv.style.top = `${top + 24}px`; cdDiv.style.left = `${item.xStart}px`;
        const maxW = Math.max(12, laneWidth - item.xStart - 6), cdW = Math.max(12, xOf(item.plotMs + item.cdMs) - item.xStart);
        cdDiv.style.width = `${Math.min(cdW, maxW)}px`; cdDiv.title = `${item.dispName} · ${t('unit.cd', fmtSec(item.cdMs))}`; laneMech.appendChild(cdDiv);
      }
      const bar = document.createElement('div');
      bar.className = `bar bar-readonly bar-mit${w.isConditional ? ' bar-conditional' : ''}${S.state.selected && S.state.selected.key === key ? ' selected' : ''}`;
      bar.style.top = `${top}px`; bar.style.left = `${item.xStart}px`; bar.style.width = `${item.visualWidth}px`;
      bar.title = `${item.dispName}${item.evName ? ` → ${item.evName}` : ''} @ ${fmtMs(item.plotMs)}${w.sourceSpan ? ` (${S.formatSourceSpanFull(w.sourceSpan)})` : ''}`;
      bar.innerHTML = `<span class="bar-lbl">${escapeHtml(item.dispName)}</span>${item.condBadge ? `<span class="badge-cond">${escapeHtml(item.condBadge)}</span>` : ''}`;
      bar.onclick = ev => { ev.stopPropagation(); S.selectItem({ lane: 'mechanic', index: w.index, key }); };
      laneMech.appendChild(bar);
    }

    // Read-only Reactive Watches Lane (from JobPlanProjection.reactiveWatches)
    const reactWatches = proj.reactiveWatches || [], reactItems = [];
    reactWatches.forEach(w => {
      const pid = w.phaseId || 'global';
      if (allowedPhaseSet && pid !== '*' && pid !== 'global' && !allowedPhaseSet.has(pid)) return;
      const phaseStartInView = phaseStartById[pid] ?? 0;
      const plotMs = Math.max(0, phaseStartInView + Number(w.offsetMs || 0));
      const kindLbl = enumLabel('reactiveKind', w.kind || 'Reactive');
      const trigSum = S.locReactiveTriggerSummary(w);
      const targetName = (w.directCommand || w.mutationKey || w.hotkeyKey)
        ? resolveWatchActionName(w)
        : (trigSum || (w.actionKind ? enumLabel('actionKind', w.actionKind) : '') || t('label.watch'));
      const label = `${kindLbl}: ${targetName}`;
      const condBadge = w.isConditional ? `⚡ ${w.handlerMethodName || 'C#'}` : '';
      const cdMs = Number(w.cooldownMs || S.lookupCooldownMs(w.directCommand || '') || 0);
      const textWidth = label.length * 8 + (condBadge ? (condBadge.length * 7 + 16) : 0) + 18;
      reactItems.push({ w, plotMs, kindLbl, trigSum, label, condBadge, cdMs, xStart: xOf(plotMs), visualWidth: Math.min(250, Math.max(94, textWidth)) });
    });
    const laneReact = createLane(t('track.ruleTitle'), t('track.ruleSub'), 'trackRule', null);
    const packedReact = packRows(reactItems, 8), reactPitch = reactItems.some(x => x.cdMs > 0) ? 34 : 28;
    laneReact.style.height = `${packedReact.rowCount * reactPitch + 8}px`;
    for (const item of packedReact.items) {
      const w = item.w, key = `reactive:${w.index}`, top = 4 + item.row * reactPitch;
      if (item.cdMs > 0) {
        const cdDiv = document.createElement('div'); cdDiv.className = 'cd-span'; cdDiv.style.top = `${top + 24}px`; cdDiv.style.left = `${item.xStart}px`;
        const maxW = Math.max(12, laneWidth - item.xStart - 6), cdW = Math.max(12, xOf(item.plotMs + item.cdMs) - item.xStart);
        cdDiv.style.width = `${Math.min(cdW, maxW)}px`; cdDiv.title = `${item.label} · ${t('unit.cd', fmtSec(item.cdMs))}`; laneReact.appendChild(cdDiv);
      }
      const bar = document.createElement('div');
      bar.className = `bar bar-readonly bar-reactive${w.isConditional ? ' bar-conditional' : ''}${S.state.selected && S.state.selected.key === key ? ' selected' : ''}`;
      bar.style.top = `${top}px`; bar.style.left = `${item.xStart}px`; bar.style.width = `${item.visualWidth}px`;
      bar.title = `${item.kindLbl}${item.trigSum ? ` (${item.trigSum})` : ''} @ ${fmtMs(item.plotMs)}${w.sourceSpan ? ` (${S.formatSourceSpanFull(w.sourceSpan)})` : ''}`;
      bar.innerHTML = `<span class="bar-lbl">${escapeHtml(item.label)}</span>${item.condBadge ? `<span class="badge-cond">${escapeHtml(item.condBadge)}</span>` : ''}`;
      bar.onclick = ev => { ev.stopPropagation(); S.selectItem({ lane: 'reactive', index: w.index, key }); };
      laneReact.appendChild(bar);
    }

    if (S.state.scripts.length > 0) {
      const strip = document.createElement('div'); strip.className = 'scripts-strip';
      strip.innerHTML = `<span class="scripts-strip-lbl">${escapeHtml(t('track.scriptsLbl'))}</span>`;
      S.state.scripts.forEach((sc, idx) => {
        const key = `script:${idx}`, chip = document.createElement('button');
        chip.type = 'button'; chip.className = `script-chip${S.state.selected && S.state.selected.key === key ? ' selected' : ''}`;
        chip.textContent = `C# ${sc.relativePath}`;
        chip.onclick = ev => {
          ev.stopPropagation(); S.selectItem({ lane: 'script', index: idx, key });
          S.state.activeScriptPath = sc.relativePath; S.renderScriptsTab(); S.openDrawerTab('scripts');
        };
        strip.appendChild(chip);
      });
      gantt.appendChild(strip);
    }
  };

  function attachDragAndSelect(el, getSelection, getStartMs, applyNewMs) {
    el.addEventListener('mousedown', ev => {
      if (ev.button !== 0) return;
      ev.stopPropagation();
      const pxPerSec = Number(S.$('zoomSlider').value), startX = ev.clientX, origMs = getStartMs();
      let dragged = false, pushed = false, lastAppliedMs = null, pendingRaf = 0;
      const flushDragFrame = () => {
        pendingRaf = 0;
        S.renderGantt(); S.renderInspector();
      };
      const onMove = mv => {
        const dx = mv.clientX - startX;
        if (!dragged && Math.abs(dx) < 4) return;
        const nextMs = Math.max(0, Math.round((origMs + (dx / pxPerSec) * 1000) / 100) * 100);
        if (nextMs === lastAppliedMs) return;
        if (!pushed) { S.pushUndo(); pushed = true; }
        dragged = true; lastAppliedMs = nextMs;
        applyNewMs(nextMs);
        S.state.selected = getSelection();
        if (!pendingRaf) pendingRaf = requestAnimationFrame(flushDragFrame);
      };
      const onUp = () => {
        window.removeEventListener('mousemove', onMove); window.removeEventListener('mouseup', onUp);
        if (pendingRaf) { cancelAnimationFrame(pendingRaf); pendingRaf = 0; }
        if (!dragged) S.selectItem(getSelection());
        else S.renderWorkspace();
      };
      window.addEventListener('mousemove', onMove); window.addEventListener('mouseup', onUp);
    });
  }

  S.selectItem = function (sel, scrollGantt = false, skipCodeJump = false) {
    S.state.selected = sel;
    S.renderPhaseBar();
    S.renderGantt();
    S.renderInspector();
    S.renderTimelineTable();
    if (scrollGantt && sel) {
      const ms = S.getPlotMsForSelection(sel);
      if (ms !== null) S.scrollGanttToMs(ms);
    }
    if (!skipCodeJump && sel && ['burst', 'mechanic', 'reactive'].includes(sel.lane)) {
      const item = S.getProjectionItem(sel);
      if (item && item.sourceSpan && S.highlightScriptSpan) {
        S.highlightScriptSpan(item.sourceSpan, false);
      }
    }
  };

  S.getPlotMsForSelection = function (sel) {
    const viewLayout = S.computeActiveViewLayout(), sched = S.getSchedule() || {};
    if (sel.lane === 'event') {
      const info = S.buildEventLookup()[sel.eventId];
      return info ? ((viewLayout.phaseStartById[info.phaseId] ?? 0) + info.offsetMs) : null;
    }
    if (sel.lane === 'window') {
      const ph = sel.phaseId !== 'global' ? S.getPhaseById(sel.phaseId) : null;
      const w = ph ? (ph.windows || [])[sel.index] : ((sched.segments || [])[sel.index]);
      return w ? (ph ? (viewLayout.phaseStartById[ph.id] ?? 0) + Number(w.offsetMs || 0) : Number(w.startMs || 0)) : null;
    }
    if (sel.lane === 'burst' || sel.lane === 'mechanic' || sel.lane === 'reactive') {
      const item = S.getProjectionItem(sel);
      if (!item) return null;
      const pid = item.phaseId || 'global';
      const base = viewLayout.phaseStartById[pid] ?? 0;
      if (sel.lane === 'burst') return base + Number(item.startMs || 0);
      if (sel.lane === 'mechanic') {
        if (item.triggerOffsetMs !== null && item.triggerOffsetMs !== undefined) return base + Number(item.triggerOffsetMs);
        return viewLayout.isPathPreview && item.nominalPlotMs !== null && item.nominalPlotMs !== undefined
          ? Number(item.nominalPlotMs)
          : base + Number(item.eventOffsetMs || 0);
      }
      return base + Number(item.offsetMs || 0);
    }
    return null;
  };

  S.scrollGanttToMs = function (ms) {
    const pxPerSec = Number(S.$('zoomSlider').value);
    S.$('ganttWrap').scrollTo({ left: Math.max(0, Math.round((ms / 1000) * pxPerSec) - 180), behavior: 'smooth' });
  };

  S.renderTimelineTable = function () {
    const { $, t, enumLabel, escapeHtml, fmtMs, fmtSec } = S;
    const viewLayout = S.computeActiveViewLayout();
    const { isPathPreview, phasesToRender, phaseStartById, allowedPhaseSet } = viewLayout;
    const sched = S.getSchedule() || {}, profile = S.getActiveProfile();
    const rows = [];

    const activeAcrId = S.state.jobDoc && S.state.jobDoc.acrId;
    const resolveTableWatchAction = w => {
      if (w.directCommand) return S.locSkillName(w.directCommand, activeAcrId, 'command', S.state.lang, profile);
      if (w.mutationKey) return S.locSkillName(w.mutationKey, activeAcrId, 'mutation', S.state.lang, profile);
      if (w.hotkeyKey) return S.locSkillName(w.hotkeyKey, activeAcrId, 'hotkey', S.state.lang, profile);
      if (w.holdBurstMaxDurationMs != null) return t('label.holdBurst');
      const noteText = S.locNote(w);
      if (noteText) return noteText;
      return w.handlerMethodName || (w.actionKind ? enumLabel('actionKind', w.actionKind) : '') || w.displayName || t('label.watch');
    };

    for (const segPhase of phasesToRender) {
      const ph = segPhase.phase, list = ph ? (ph.events || []) : (sched.events || []);
      for (const ev of list) {
        const locName = S.locEventName(ev);
        rows.push({
          cat: 'event', key: `event:${ev.id}`, sel: { lane: 'event', phaseId: segPhase.id, eventId: ev.id, key: `event:${ev.id}` },
          plotMs: segPhase.startMs + Number(ev.offsetMs || 0), phaseId: segPhase.id,
          name: locName, titleAttr: `${ev.id}${ev.actionId ? ` (#${ev.actionId})` : ''}`,
          searchExtra: S.collectSearchVariants(ev.nameI18n, ev.name, [ev.id, ev.actionId, S.locActionById(ev.actionId, 'zh-CN'), S.locActionById(ev.actionId, 'en')]),
          params: `${enumLabel('eventKind', ev.kind || 'Mechanic')} · ${enumLabel('severity', ev.severity || 'Medium')} · ${fmtSec(ev.castMs || 0)}`,
          evRef: { ev, phaseId: segPhase.id, offsetMs: Number(ev.offsetMs || 0) }
        });
      }
    }

    if (S.getPhases().length === 0) {
      (sched.segments || []).forEach((seg, idx) => {
        rows.push({
          cat: 'window', key: `window:global:${idx}`, sel: { lane: 'window', phaseId: 'global', index: idx, key: `window:global:${idx}` },
          plotMs: Number(seg.startMs || 0), phaseId: 'global',
          name: enumLabel('windowKind', seg.window || 'untargetable'), titleAttr: '', searchExtra: seg.window || '',
          params: fmtSec(Number(seg.endMs || 0) - Number(seg.startMs || 0))
        });
      });
    } else {
      for (const segPhase of phasesToRender) {
        const ph = segPhase.phase; if (!ph) continue;
        (ph.windows || []).forEach((w, idx) => {
          const locTgt = w.targetId ? S.locTargetId(w.targetId) : '';
          rows.push({
            cat: 'window', key: `window:${ph.id}:${idx}`, sel: { lane: 'window', phaseId: ph.id, index: idx, key: `window:${ph.id}:${idx}` },
            plotMs: segPhase.startMs + Number(w.offsetMs || 0), phaseId: ph.id,
            name: enumLabel('windowKind', w.window || 'untargetable'), titleAttr: w.targetId || '',
            searchExtra: `${w.window || ''} ${w.targetId || ''} ${locTgt}`,
            params: `${fmtSec(w.durationMs || 0)}${locTgt ? ` (${locTgt})` : ''}`
          });
        });
      }
    }

    const proj = S.getProjection();
    if (proj) {
      (proj.burstWindows || []).forEach((b, idx) => {
        const pid = b.phaseId || 'global';
        if (allowedPhaseSet && pid !== '*' && pid !== 'global' && !allowedPhaseSet.has(pid)) return;
        const plotMs = (phaseStartById[pid] ?? 0) + Number(b.startMs || 0);
        const dur = Math.max(0, Number(b.endMs || 0) - Number(b.startMs || 0));
        const isHold = String(b.mode || 'allowed').toLowerCase() === 'forbidden';
        rows.push({
          cat: 'burst', key: `burst:${idx}`, sel: { lane: 'burst', index: idx, key: `burst:${idx}` },
          plotMs, phaseId: pid,
          name: isHold ? t('burst.hold') : t('burst.allow'), titleAttr: S.formatSourceSpanFull(b.sourceSpan),
          searchExtra: `${b.mode || ''} ${(b.sourceSpan && b.sourceSpan.filePath) || ''}`,
          params: fmtSec(dur),
          sourceSpan: b.sourceSpan
        });
      });

      (proj.mechanicWatches || []).forEach(w => {
        const pid = w.phaseId || 'global';
        if (allowedPhaseSet && pid !== '*' && pid !== 'global' && !allowedPhaseSet.has(pid)) return;
        const base = phaseStartById[pid] ?? 0;
        const plotMs = (w.triggerOffsetMs !== null && w.triggerOffsetMs !== undefined)
          ? base + Number(w.triggerOffsetMs)
          : (isPathPreview && w.nominalPlotMs !== null && w.nominalPlotMs !== undefined)
            ? Number(w.nominalPlotMs)
            : base + Number(w.eventOffsetMs || 0);
        const cdMs = Number(w.cooldownMs || S.lookupCooldownMs(w.directCommand || '') || 0);
        const disp = resolveTableWatchAction(w);
        const evName = S.locWatchEventName(w);
        const anchorLbl = enumLabel('anchor', w.anchor);
        const badge = w.isConditional ? ` ⚡ ${w.handlerMethodName || 'C#'}` : '';
        const skillKey = w.directCommand || w.mutationKey || w.hotkeyKey || '';
        rows.push({
          cat: 'mechanic', key: `mechanic:${w.index}`, sel: { lane: 'mechanic', index: w.index, key: `mechanic:${w.index}` },
          plotMs, phaseId: pid,
          name: `${disp}${badge}`, titleAttr: `${skillKey || w.handlerMethodName || ''} ${S.formatSourceSpanFull(w.sourceSpan)}`.trim(),
          searchExtra: S.collectSearchVariants(w.eventNameI18n, w.eventName, [
            S.collectSearchVariants(w.noteI18n, w.note, []),
            skillKey,
            skillKey ? S.locSkillName(skillKey, activeAcrId, 'command', 'zh-CN', profile) : '',
            skillKey ? S.locSkillName(skillKey, activeAcrId, 'command', 'en', profile) : '',
            w.handlerMethodName || '', w.eventId || '', w.actionId || '',
            (w.sourceSpan && w.sourceSpan.filePath) || ''
          ]),
          params: `→ ${evName} · ${anchorLbl} -${fmtSec(w.leadMs || 0)}${cdMs > 0 ? ` · ${t('unit.cd', fmtSec(cdMs))}` : ''}`,
          sourceSpan: w.sourceSpan
        });
      });

      (proj.reactiveWatches || []).forEach(w => {
        const pid = w.phaseId || 'global';
        if (allowedPhaseSet && pid !== '*' && pid !== 'global' && !allowedPhaseSet.has(pid)) return;
        const plotMs = (phaseStartById[pid] ?? 0) + Number(w.offsetMs || 0);
        const kindLbl = enumLabel('reactiveKind', w.kind || 'Reactive');
        const trigSum = S.locReactiveTriggerSummary(w);
        const disp = (w.directCommand || w.mutationKey || w.hotkeyKey)
          ? resolveTableWatchAction(w)
          : (w.handlerMethodName || (w.actionKind ? enumLabel('actionKind', w.actionKind) : '') || t('label.watch'));
        const badge = w.isConditional ? ` ⚡ ${w.handlerMethodName || 'C#'}` : '';
        const skillKey = w.directCommand || w.mutationKey || w.hotkeyKey || '';
        rows.push({
          cat: 'reactive', key: `reactive:${w.index}`, sel: { lane: 'reactive', index: w.index, key: `reactive:${w.index}` },
          plotMs, phaseId: pid,
          name: `${kindLbl} → ${disp}${badge}`, titleAttr: S.formatSourceSpanFull(w.sourceSpan),
          searchExtra: S.collectSearchVariants(w.noteI18n, w.note, [
            w.kind || '', w.triggerSummary || '', trigSum, skillKey,
            skillKey ? S.locSkillName(skillKey, activeAcrId, 'command', 'zh-CN', profile) : '',
            skillKey ? S.locSkillName(skillKey, activeAcrId, 'command', 'en', profile) : '',
            w.handlerMethodName || '', (w.sourceSpan && w.sourceSpan.filePath) || ''
          ]),
          params: `${trigSum}${w.cooldownMs ? ` · ${t('unit.cd', fmtSec(w.cooldownMs))}` : ''}`,
          sourceSpan: w.sourceSpan
        });
      });
    }

    rows.sort((a, b) => a.plotMs - b.plotMs);
    $('tabTableBadge').textContent = `(${rows.length})`;

    const pillsWrap = $('tableCatPills');
    pillsWrap.innerHTML = '';
    const cats = [['all', t('table.all')], ['event', t('table.catEvent')], ['window', t('table.catWindow')]];
    if (S.state.editMode === 'combined' && S.state.jobDoc) {
      cats.push(['burst', t('table.catBurst')], ['mechanic', t('table.catMit')], ['reactive', t('table.catRule')]);
    } else if (!['all', 'event', 'window'].includes(S.state.tableCategory)) {
      S.state.tableCategory = 'all';
    }
    for (const [cid, clbl] of cats) {
      const b = document.createElement('button');
      b.type = 'button';
      b.className = 'cat-pill' + (S.state.tableCategory === cid ? ' active' : '');
      b.textContent = clbl;
      b.onclick = () => { S.state.tableCategory = cid; S.renderTimelineTable(); };
      pillsWrap.appendChild(b);
    }

    const q = (S.state.tableQuery || '').trim().toLowerCase();
    const filtered = rows.filter(r => {
      if (S.state.tableCategory !== 'all' && r.cat !== S.state.tableCategory) return false;
      if (!q) return true;
      return `${r.name} ${r.params} ${r.phaseId} ${r.searchExtra}`.toLowerCase().includes(q);
    });

    const tbody = $('timelineTableBody');
    tbody.innerHTML = '';
    if (filtered.length === 0) {
      const tr = document.createElement('tr');
      tr.innerHTML = `<td colspan="6" style="color:var(--muted);text-align:center;padding:16px;">${escapeHtml(t('table.empty'))}</td>`;
      tbody.appendChild(tr);
      return;
    }

    const catMap = { event: ['cat-event', t('table.catEvent')], window: ['cat-window', t('table.catWindow')], burst: ['cat-burst', t('table.catBurst')], mechanic: ['cat-mechanic', t('table.catMit')], reactive: ['cat-reactive', t('table.catRule')] };
    for (const r of filtered) {
      const tr = document.createElement('tr');
      const isSel = S.state.selected && S.state.selected.key === r.key;
      tr.className = 'tbl-row' + (isSel ? ' selected' : '');
      const [cls, catText] = catMap[r.cat] || ['cat-event', r.cat];
      const stateText = r.sourceSpan
        ? S.formatSourceSpanShort(r.sourceSpan)
        : (viewLayout.isPathPreview ? r.phaseId : '-');

      tr.innerHTML = `
        <td><code>${fmtMs(r.plotMs)}</code></td>
        <td><span class="cat-badge ${cls}">${escapeHtml(catText)}</span></td>
        <td class="wrap-cell" title="${escapeHtml(r.titleAttr || '')}">${escapeHtml(r.name)}</td>
        <td class="wrap-cell" style="color:var(--muted);">${escapeHtml(r.params)}</td>
        <td title="${escapeHtml(S.formatSourceSpanFull(r.sourceSpan) || '')}"><code>${escapeHtml(stateText)}</code></td>
        <td></td>`;

      const actCell = tr.lastElementChild;
      if (r.cat === 'event' && S.state.editMode === 'combined' && S.state.jobDoc && S.copyMechanicSnippet) {
        const copyBtn = document.createElement('button');
        copyBtn.type = 'button'; copyBtn.className = 'xs'; copyBtn.textContent = t('table.addMit');
        copyBtn.onclick = ev => { ev.stopPropagation(); S.copyMechanicSnippet(r.evRef); };
        actCell.appendChild(copyBtn);
      } else if (r.sourceSpan) {
        const jumpBtn = document.createElement('button');
        jumpBtn.type = 'button'; jumpBtn.className = 'xs ghost'; jumpBtn.textContent = t('table.jumpCode');
        jumpBtn.onclick = ev => { ev.stopPropagation(); S.selectItem(r.sel, true); };
        actCell.appendChild(jumpBtn);
      }

      tr.onclick = () => S.selectItem(r.sel, true);
      tbody.appendChild(tr);
    }
  };
})();
