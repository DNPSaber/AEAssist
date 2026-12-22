(() => {
  'use strict';

  const I18N = {
    'zh-CN': {
      'tab.flow': '副本流程 DAG',
      'tab.encounter': 'Boss 机制与攻略',
      'tab.replay': '2D 回放与日志诊断',
      'btn.reload': '刷新索引',
      'btn.resetView': '重置视角',
      'btn.compileCheck': '校验编译',
      'btn.saveOverride': '保存覆写',
      'btn.restoreDefault': '还原默认',
      'flow.listTitle': '四人本流程',
      'flow.searchPlaceholder': '搜索 dutyKey / TerritoryId...',
      'flow.selectPrompt': '选择左侧四人本查看流程 DAG',
      'flow.viewDag': 'DAG 拓扑',
      'flow.viewMap': '2D 坐标图',
      'flow.roleMatrix': 'T / H / D 职能行为矩阵',
      'flow.inspectorTitle': '节点属性 & 源码覆写',
      'flow.nodePrompt': '点击画布中的任意流程节点查看属性。',
      'enc.listTitle': 'Boss 机制模块',
      'enc.searchPlaceholder': '搜索 moduleKey / DataId...',
      'enc.selectPrompt': '选择左侧 Boss 模块查看场地与攻略站位',
      'enc.preset': '攻略预设',
      'enc.rotation': '旋转',
      'enc.phases': '状态机阶段与组件',
      'enc.options': '细粒度机制选项',
      'enc.sourceTitle': '机制源码 & 实时校验',
      'cat.All': '全部',
      'cat.Ultimate': '绝本',
      'cat.Savage': '零式',
      'cat.Trial': '极神/讨伐',
      'cat.Raid': '大型任务',
      'cat.DungeonBoss': '四人本',
      'cat.DeepDungeon': '深层迷宫',
      'cat.FieldOperation': '特殊探索',
      'replay.loaderTitle': '日志 / 回放输入',
      'replay.dropPrompt': '选择或拖入 combat-log-v1 (.jsonl) 或 replay-trace.json',
      'replay.moduleKey': '模块键（可选回放）',
      'replay.position': '本机站位',
      'replay.presetA': '攻略预设 A',
      'replay.presetB': '对比预设 B（留空单跑）',
      'replay.runSim': '运行闭环仿真',
      'replay.loadSample': '加载演示日志',
      'replay.canvasTitle': '2D 场地轨迹回放',
      'replay.diagTitle': '诊断事件一键跳转',
    },
    en: {
      'tab.flow': 'Dungeon Flow DAG',
      'tab.encounter': 'Boss & Strategies',
      'tab.replay': '2D Replay & Logs',
      'btn.reload': 'Reload Index',
      'btn.resetView': 'Reset View',
      'btn.compileCheck': 'Compile Check',
      'btn.saveOverride': 'Save Override',
      'btn.restoreDefault': 'Restore Default',
      'flow.listTitle': 'Dungeon Flows',
      'flow.searchPlaceholder': 'Search dutyKey / TerritoryId...',
      'flow.selectPrompt': 'Select a dungeon flow on the left',
      'flow.viewDag': 'DAG Layout',
      'flow.viewMap': '2D Coords',
      'flow.roleMatrix': 'T / H / D Role Behavior Matrix',
      'flow.inspectorTitle': 'Node Inspector & Source Override',
      'flow.nodePrompt': 'Click any node in the canvas to inspect properties.',
      'enc.listTitle': 'Boss Encounters',
      'enc.searchPlaceholder': 'Search moduleKey / DataId...',
      'enc.selectPrompt': 'Select a Boss encounter to preview arena & spots',
      'enc.preset': 'Preset',
      'enc.rotation': 'Rotation',
      'enc.phases': 'Phases & Components',
      'enc.options': 'Mechanism Options',
      'enc.sourceTitle': 'Source & Live Compile Check',
      'cat.All': 'All',
      'cat.Ultimate': 'Ultimate',
      'cat.Savage': 'Savage',
      'cat.Trial': 'Trial',
      'cat.Raid': 'Raid',
      'cat.DungeonBoss': 'Dungeon',
      'cat.DeepDungeon': 'DeepDungeon',
      'cat.FieldOperation': 'FieldOp',
      'replay.loaderTitle': 'Log / Replay Input',
      'replay.dropPrompt': 'Pick or drop combat-log-v1 (.jsonl) or replay-trace.json',
      'replay.moduleKey': 'ModuleKey (optional)',
      'replay.position': 'Party Position',
      'replay.presetA': 'Strategy Preset A',
      'replay.presetB': 'Compare Preset B (optional)',
      'replay.runSim': 'Run Replay Sim',
      'replay.loadSample': 'Load Sample Log',
      'replay.canvasTitle': '2D Trajectory Playback',
      'replay.diagTitle': 'Diagnostic One-Click Jump',
    },
  };

  const authToken = document.querySelector('meta[name="ae-studio-token"]')?.content || '';
  let currentLang = document.querySelector('meta[name="ae-studio-lang"]')?.content || 'zh-CN';
  if (!I18N[currentLang]) currentLang = 'zh-CN';

  const state = {
    index: null,
    activeTab: 'flow',
    flow: {
      current: null,
      viewMode: 'dag',
      selectedNodeId: null,
      hitBoxes: [],
      panX: 0,
      panY: 0,
      zoom: 1,
    },
    enc: {
      category: 'All',
      current: null,
      activeFile: null,
      activePresetId: null,
      preferClockwise: true,
    },
    replay: {
      rawText: '',
      rawKind: 'combatlog',
      frames: [],
      frameIdx: 0,
      playing: false,
      timerId: null,
      speed: 1,
      diagTab: 'hits',
      unplannedHits: [],
      guardFallbacks: [],
      slotRebinds: [],
      landmarks: [],
      highlightHit: null,
      scorecard: null,
    },
  };

  const $ = (id) => document.getElementById(id);

  function showToast(msg, kind = 'info') {
    const el = $('toast');
    el.textContent = msg;
    el.className = `toast ${kind}`;
    clearTimeout(el._t);
    el._t = setTimeout(() => el.classList.add('hidden'), 3200);
  }

  function applyI18n() {
    const dict = I18N[currentLang] || I18N['zh-CN'];
    document.querySelectorAll('[data-i18n]').forEach(el => {
      const k = el.getAttribute('data-i18n');
      if (dict[k]) el.textContent = dict[k];
    });
    document.querySelectorAll('[data-i18n-placeholder]').forEach(el => {
      const k = el.getAttribute('data-i18n-placeholder');
      if (dict[k]) el.setAttribute('placeholder', dict[k]);
    });
    $('btn-lang').textContent = currentLang === 'zh-CN' ? 'EN' : '中文';
  }

  async function apiGet(url) {
    const res = await fetch(url);
    const data = await res.json();
    if (!res.ok) throw new Error(data.error || `HTTP ${res.status}`);
    return data;
  }

  async function apiWrite(method, url, body) {
    const headers = { 'X-Studio-Token': authToken };
    const opts = { method, headers };
    if (body !== undefined) {
      headers['Content-Type'] = 'application/json';
      opts.body = JSON.stringify(body);
    }
    const res = await fetch(url, opts);
    const data = await res.json();
    return { ok: res.ok, status: res.status, data };
  }

  // ────────────────────────── Index Loading ──────────────────────────
  async function loadIndex(reload = false) {
    try {
      const data = await apiGet(`/api/index${reload ? '?reload=true' : ''}`);
      state.index = data;
      $('stat-flows').textContent = `${data.totalFlows} Flows`;
      $('stat-encounters').textContent = `${data.totalEncounters.toLocaleString()} Bosses`;
      renderFlowList();
      renderEncounterList();
    } catch (err) {
      showToast(`Index load failed: ${err.message}`, 'error');
    }
  }

  // ────────────────────────── Tab 1: Flow DAG ──────────────────────────
  function renderFlowList() {
    const list = $('flow-list');
    const q = ($('flow-search').value || '').trim().toLowerCase();
    const flows = (state.index?.flows || []).filter(f =>
      !q || f.dutyKey.toLowerCase().includes(q)
        || String(f.territoryId).includes(q)
        || (f.flowTypeName || '').toLowerCase().includes(q)
    );
    $('flow-filtered-count').textContent = String(flows.length);
    list.innerHTML = '';

    flows.forEach(f => {
      const div = document.createElement('div');
      div.className = `list-item ${state.flow.current?.dutyKey === f.dutyKey ? 'active' : ''}`;
      div.innerHTML = `
        <div class="list-item-top">
          <span class="list-item-key">${escapeHtml(f.dutyKey)}</span>
          ${f.hasOverride ? '<span class="tag-override">OVR</span>' : ''}
        </div>
        <div class="list-item-sub">
          <span>T:${f.territoryId} / CFC:${f.contentFinderConditionId}</span>
          <span>${f.bossCount} Boss</span>
        </div>`;
      div.addEventListener('click', () => selectFlow(f.dutyKey));
      list.appendChild(div);
    });
  }

  async function selectFlow(dutyKey) {
    try {
      const data = await apiGet(`/api/flow?dutyKey=${encodeURIComponent(dutyKey)}`);
      state.flow.current = data;
      state.flow.selectedNodeId = data.nodes?.[0]?.nodeId || null;
      state.flow.panX = 0;
      state.flow.panY = 0;
      state.flow.zoom = 1;

      $('flow-stage-title').textContent = `${data.dutyKey} (Lv.${data.minLevel}-${data.maxLevel})`;
      $('flow-meta-pills').innerHTML = `
        <span class="meta-pill">Territory ${data.territoryId}</span>
        <span class="meta-pill">${data.nodes.length} Nodes</span>
        <span class="meta-pill">${data.compileElapsedMs} ms${data.fromCache ? ' cache' : ''}</span>`;
      $('flow-file-label').textContent = data.fileName;
      $('flow-code-editor').value = data.sourceText || '';
      $('flow-override-badge').classList.toggle('hidden', !data.hasOverride);
      $('flow-override-badge').classList.add('override');
      $('flow-diag-panel').classList.add('hidden');

      renderFlowRoleTable(data.roleProfiles || []);
      renderFlowNodeDetail();
      redrawFlowCanvas();
      renderFlowList();
    } catch (err) {
      showToast(`Flow load failed: ${err.message}`, 'error');
    }
  }

  function renderFlowRoleTable(profiles) {
    const tbody = $('flow-role-table').querySelector('tbody');
    tbody.innerHTML = '';
    profiles.forEach(p => {
      const tr = document.createElement('tr');
      tr.innerHTML = `
        <td><strong>${escapeHtml(p.role)}</strong></td>
        <td>${escapeHtml(p.preferredPullPolicy)}</td>
        <td>${p.maxNpcHealerDistanceYalms}y</td>
        <td>${p.followOffsetFromNpcTankYalms}y</td>
        <td>${p.dragAggroToNpcTank ? 'Yes' : 'No'}</td>
        <td>${p.followNpcOracleWeight}</td>
        <td>${p.engageDistanceYalms}y</td>
        <td>${p.useSprintBetweenPulls ? 'Yes' : 'No'}</td>`;
      tbody.appendChild(tr);
    });
  }

  function renderFlowNodeDetail() {
    const box = $('flow-node-detail');
    const node = state.flow.current?.nodes?.find(n => n.nodeId === state.flow.selectedNodeId);
    if (!node) {
      box.className = 'detail-card muted-box';
      box.textContent = I18N[currentLang]['flow.nodePrompt'];
      return;
    }

    box.className = 'detail-card';
    const rows = [
      ['NodeId', node.nodeId],
      ['Kind', node.kind],
      ['Next', node.nextNodeId || '(end)'],
    ];
    if (node.position) rows.push(['Position', `(${node.position.x}, ${node.position.y}, ${node.position.z})`]);
    if (node.pullPolicy) rows.push(['PullPolicy', `${node.pullPolicy} (Clear ${node.clearRadiusYalms}y)`]);
    if (node.dataId) rows.push(['DataId', `0x${node.dataId.toString(16).toUpperCase()} (${node.dataId})`]);
    if (node.blackboardKey) rows.push(['BlackboardKey', node.blackboardKey]);
    if (node.requiresYesNo != null) rows.push(['Interact', `InCombat=${node.inCombatAllowed}, YesNo=${node.requiresYesNo}`]);
    if (node.bossModuleKey) rows.push(['BossModule', `${node.bossModuleKey} (DataId=${node.primaryDataId})`]);
    if (node.arenaBounds) rows.push(['ArenaBounds', `${node.arenaBounds.shape} (${node.arenaBounds.centerX}, ${node.arenaBounds.centerZ}) R=${node.arenaBounds.halfWidthOrRadius}`]);
    if (node.transitionKind) rows.push(['Transition', `${node.transitionKind} (Timeout ${node.timeoutSec}s)`]);
    if (node.branchKey) rows.push(['Branch', `${node.branchKey} => T:${node.trueTargetNodeId} / F:${node.falseTargetNodeId}`]);

    box.innerHTML = `<div class="kv-grid">${rows.map(([k, v]) =>
      `<span class="kv-k">${escapeHtml(k)}</span><span class="kv-v">${escapeHtml(String(v))}</span>`).join('')}</div>`;
  }

  function redrawFlowCanvas() {
    state.flow.hitBoxes = window.TrustCanvas.renderFlowCanvas($('flow-canvas'), state.flow.current, {
      mode: state.flow.viewMode,
      selectedNodeId: state.flow.selectedNodeId,
      panX: state.flow.panX,
      panY: state.flow.panY,
      zoom: state.flow.zoom,
    });
  }

  async function runFlowCompileCheck() {
    const cur = state.flow.current;
    if (!cur) return;
    const { data } = await apiWrite('POST', '/api/compile-check', {
      dutyKey: cur.dutyKey,
      fileName: cur.fileName,
      sourceText: $('flow-code-editor').value,
    });
    renderDiagnostics($('flow-diag-panel'), $('flow-code-editor'), data);
  }

  async function saveFlowOverride() {
    const cur = state.flow.current;
    if (!cur) return;
    const { ok, data } = await apiWrite('POST', '/api/save-override', {
      dutyKey: cur.dutyKey,
      fileName: cur.fileName,
      sourceText: $('flow-code-editor').value,
    });
    if (data.compile) renderDiagnostics($('flow-diag-panel'), $('flow-code-editor'), data.compile);
    if (!ok) {
      showToast(data.error || 'Save rejected', 'error');
      return;
    }
    showToast(`Saved override: ${cur.dutyKey}/${cur.fileName}`, 'success');
    await loadIndex(false);
    await selectFlow(cur.dutyKey);
  }

  async function restoreFlowDefault() {
    const cur = state.flow.current;
    if (!cur) return;
    const { ok, data } = await apiWrite(
      'DELETE',
      `/api/override?dutyKey=${encodeURIComponent(cur.dutyKey)}&fileName=${encodeURIComponent(cur.fileName)}`
    );
    if (!ok) {
      showToast(data.error || 'Restore failed', 'error');
      return;
    }
    showToast(`Restored default: ${cur.fileName}`, 'success');
    await loadIndex(false);
    await selectFlow(cur.dutyKey);
  }

  // ────────────────────────── Tab 2: Boss Encounters ──────────────────────────
  function renderEncounterList() {
    const list = $('enc-list');
    const q = ($('enc-search').value || '').trim().toLowerCase();
    const cat = state.enc.category;
    const all = state.index?.encounters || [];
    const filtered = all.filter(e =>
      (cat === 'All' || e.category === cat)
      && (!q || e.moduleKey.toLowerCase().includes(q)
        || e.dutyKey.toLowerCase().includes(q)
        || String(e.primaryDataId).includes(q)
        || (e.typeName || '').toLowerCase().includes(q))
    );
    $('enc-filtered-count').textContent = String(filtered.length);
    list.innerHTML = '';

    const cap = Math.min(filtered.length, 250);
    for (let i = 0; i < cap; i++) {
      const e = filtered[i];
      const div = document.createElement('div');
      div.className = `list-item ${state.enc.current?.moduleKey === e.moduleKey ? 'active' : ''}`;
      div.innerHTML = `
        <div class="list-item-top">
          <span class="list-item-key">${escapeHtml(e.moduleKey)}</span>
          ${e.hasOverride ? '<span class="tag-override">OVR</span>' : `<span class="meta-pill">${escapeHtml(e.category)}</span>`}
        </div>
        <div class="list-item-sub">
          <span>T:${e.territoryId} / Data:${e.primaryDataId}</span>
          <span>${(e.strategyPresetIds || []).length} Strats</span>
        </div>`;
      div.addEventListener('click', () => selectEncounter(e.moduleKey));
      list.appendChild(div);
    }

    if (filtered.length > cap) {
      const more = document.createElement('div');
      more.className = 'muted-box';
      more.style.padding = '8px';
      more.textContent = `Showing first ${cap} of ${filtered.length} matches. Narrow search to filter.`;
      list.appendChild(more);
    }
  }

  async function selectEncounter(moduleKey) {
    try {
      const data = await apiGet(`/api/encounter?moduleKey=${encodeURIComponent(moduleKey)}`);
      state.enc.current = data;
      state.enc.activeFile = data.fileName;

      $('enc-stage-title').textContent = `${data.moduleKey} (${data.category})`;
      $('enc-meta-pills').innerHTML = `
        <span class="meta-pill">T:${data.territoryId}</span>
        <span class="meta-pill">DataId:${data.primaryDataId}</span>
        <span class="meta-pill">${data.states.length} States</span>
        <span class="meta-pill">${data.compileElapsedMs} ms</span>`;
      $('enc-override-badge').classList.toggle('hidden', !data.hasOverride);
      $('enc-override-badge').classList.add('override');
      $('enc-diag-panel').classList.add('hidden');

      // Populate source files
      const fileSel = $('enc-file-select');
      fileSel.innerHTML = '';
      (data.sourceFiles || []).forEach(sf => {
        const opt = document.createElement('option');
        opt.value = sf.fileName;
        opt.textContent = sf.hasOverride ? `${sf.fileName} [OVR]` : sf.fileName;
        if (sf.fileName === data.fileName) opt.selected = true;
        fileSel.appendChild(opt);
      });
      $('enc-code-editor').value = data.sourceText || '';

      // Populate strategy presets
      const presetSel = $('enc-preset-select');
      presetSel.innerHTML = '';
      const presets = data.strategyCatalog?.presets || [];
      if (presets.length === 0) {
        const opt = document.createElement('option');
        opt.value = 'default';
        opt.textContent = 'Default (Game8 Clock)';
        presetSel.appendChild(opt);
        state.enc.activePresetId = 'default';
        state.enc.preferClockwise = true;
      } else {
        presets.forEach(p => {
          const opt = document.createElement('option');
          opt.value = p.presetId;
          opt.textContent = `${p.displayCode} (${p.presetId})`;
          presetSel.appendChild(opt);
        });
        state.enc.activePresetId = data.strategyCatalog.defaultPresetId || presets[0].presetId;
        presetSel.value = state.enc.activePresetId;
        state.enc.preferClockwise = presets[0].preferClockwise;
      }
      $('enc-cw-select').value = state.enc.preferClockwise ? 'cw' : 'ccw';

      renderEncounterPhasesAndOptions(data);
      redrawEncounterCanvas();
      renderEncounterList();
    } catch (err) {
      showToast(`Encounter load failed: ${err.message}`, 'error');
    }
  }

  function renderEncounterPhasesAndOptions(enc) {
    const pBox = $('enc-phases-box');
    const phasesHtml = (enc.phases || []).map(p => `
      <div class="phase-chip">
        <strong>${escapeHtml(p.phaseId)}</strong> · ${p.stateCount} states · ${p.totalDurationSec}s
        <div class="mono">${escapeHtml((p.stateNames || []).slice(0, 6).join(' -> '))}</div>
      </div>`).join('');
    const compsHtml = (enc.activeComponents || []).length > 0
      ? `<div class="phase-chip"><strong>Initial Components:</strong> ${escapeHtml(enc.activeComponents.join(', '))}</div>`
      : '';
    pBox.innerHTML = (phasesHtml + compsHtml) || '<div class="muted-box">Single-phase / reactive encounter</div>';

    const oBox = $('enc-options-box');
    const opts = enc.strategyCatalog?.options || [];
    if (opts.length === 0) {
      oBox.innerHTML = '<div class="muted-box">No custom mechanism options declared.</div>';
      return;
    }
    oBox.innerHTML = opts.map(o => `
      <div class="option-row">
        <span>${escapeHtml(o.optionKey)}</span>
        <select data-opt="${escapeHtml(o.optionKey)}">
          ${(o.allowedValues || []).map(v => `<option value="${escapeHtml(v)}" ${v === o.defaultValue ? 'selected' : ''}>${escapeHtml(v)}</option>`).join('')}
        </select>
      </div>`).join('');
  }

  function redrawEncounterCanvas() {
    const enc = state.enc.current;
    const preset = (enc?.strategyCatalog?.presets || []).find(p => p.presetId === state.enc.activePresetId) || null;
    window.TrustCanvas.renderEncounterCanvas($('enc-canvas'), enc, preset, state.enc.preferClockwise);
  }

  async function runEncCompileCheck() {
    const cur = state.enc.current;
    if (!cur) return;
    const { data } = await apiWrite('POST', '/api/compile-check', {
      dutyKey: cur.dutyKey,
      moduleKey: cur.moduleKey,
      fileName: $('enc-file-select').value || cur.fileName,
      sourceText: $('enc-code-editor').value,
    });
    renderDiagnostics($('enc-diag-panel'), $('enc-code-editor'), data);
  }

  async function saveEncOverride() {
    const cur = state.enc.current;
    if (!cur) return;
    const fileName = $('enc-file-select').value || cur.fileName;
    const { ok, data } = await apiWrite('POST', '/api/save-override', {
      dutyKey: cur.dutyKey,
      moduleKey: cur.moduleKey,
      fileName,
      sourceText: $('enc-code-editor').value,
    });
    if (data.compile) renderDiagnostics($('enc-diag-panel'), $('enc-code-editor'), data.compile);
    if (!ok) {
      showToast(data.error || 'Save rejected', 'error');
      return;
    }
    showToast(`Saved override: ${cur.dutyKey}/${fileName}`, 'success');
    await loadIndex(false);
    await selectEncounter(cur.moduleKey);
  }

  async function restoreEncDefault() {
    const cur = state.enc.current;
    if (!cur) return;
    const fileName = $('enc-file-select').value || cur.fileName;
    const { ok, data } = await apiWrite(
      'DELETE',
      `/api/override?dutyKey=${encodeURIComponent(cur.dutyKey)}&fileName=${encodeURIComponent(fileName)}`
    );
    if (!ok) {
      showToast(data.error || 'Restore failed', 'error');
      return;
    }
    showToast(`Restored default: ${fileName}`, 'success');
    await loadIndex(false);
    await selectEncounter(cur.moduleKey);
  }

  function renderDiagnostics(panel, editor, result) {
    panel.classList.remove('hidden');
    if (result.passed) {
      panel.innerHTML = `<div class="diag-item ok">OK · ${result.elapsedMs} ms · SHA ${escapeHtml((result.contentHash || '').slice(0, 12))}</div>`;
      return;
    }
    const header = result.safetyBlocked
      ? `<div class="diag-item error"><strong>SECURITY BLOCKED</strong> · ${escapeHtml(result.errorSummary || '')}</div>`
      : '';
    const items = (result.diagnostics || []).map(d => {
      const cls = (d.severity || '').toLowerCase() === 'warning' ? 'warning' : 'error';
      return `<div class="diag-item ${cls}" data-line="${d.line}"><strong>${escapeHtml(d.id)}</strong> (L${d.line}:C${d.column}) ${escapeHtml(d.message)}</div>`;
    }).join('');
    panel.innerHTML = header + (items || `<div class="diag-item error">${escapeHtml(result.errorSummary || 'Compile failed')}</div>`);
    panel.querySelectorAll('[data-line]').forEach(el => {
      el.addEventListener('click', () => jumpEditorToLine(editor, Number(el.getAttribute('data-line'))));
    });
  }

  function jumpEditorToLine(textarea, line) {
    if (!Number.isFinite(line) || line <= 0) return;
    const lines = textarea.value.split('\n');
    let offset = 0;
    for (let i = 0; i < Math.min(line - 1, lines.length); i++) offset += lines[i].length + 1;
    textarea.focus();
    textarea.setSelectionRange(offset, offset + (lines[line - 1]?.length || 0));
  }

  // ────────────────────────── Tab 3: Replay & Combat Log ──────────────────────────
  function resetReplayState() {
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

  async function handleReplayFileText(name, text) {
    state.replay.rawText = text;
    if (name.toLowerCase().endsWith('.jsonl') || (text.includes('"ev"') && text.includes('"seq"') && text.includes('\n'))) {
      state.replay.rawKind = 'combatlog';
      const { ok, data } = await apiWrite('POST', '/api/parse-combat-log', { jsonlContent: text });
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
        showToast('FFLogs JSON loaded. Click "Run Replay Sim" to simulate.', 'info');
      }
    }
  }

  function applyParsedCombatLog(data) {
    resetReplayState();
    state.replay.frames = data.frames || [];
    state.replay.unplannedHits = data.unplannedHits || [];
    state.replay.guardFallbacks = data.guardFallbacks || [];
    state.replay.slotRebinds = data.slotRebinds || [];
    state.replay.landmarks = data.landmarks || [];

    if (data.metadata?.moduleKey && !$('replay-module-key').value) {
      $('replay-module-key').value = data.metadata.moduleKey;
    }

    $('replay-stage-title').textContent = data.metadata?.dutyName || data.metadata?.fightId || 'Combat Log';
    $('replay-meta-pills').innerHTML = `
      <span class="meta-pill">T:${data.metadata?.territoryId || 0}</span>
      <span class="meta-pill">${data.metadata?.trustEventCount || 0} Trust Events</span>
      <span class="meta-pill">${formatMs(data.metadata?.durationMs || 0)}</span>`;

    renderScorecard([
      { k: 'Unplanned Hits', v: state.replay.unplannedHits.length, bad: state.replay.unplannedHits.length > 0 },
      { k: 'Guard Fallbacks', v: state.replay.guardFallbacks.length, bad: state.replay.guardFallbacks.length > 0 },
      { k: 'Slot Rebinds', v: state.replay.slotRebinds.length },
      { k: 'BB Landmarks', v: state.replay.landmarks.length },
      { k: '2D Frames', v: state.replay.frames.length },
    ]);

    updateDiagCounts();
    renderDiagJumpList();
    syncScrubber();
    redrawReplayCanvas();
  }

  function applyReplayTrace(trace, comparison = null) {
    resetReplayState();
    state.replay.frames = trace.frames || [];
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
    if (!state.replay.rawText) {
      showToast('Load a combat-log .jsonl or FFLogs .json first.', 'error');
      return;
    }
    const body = {
      moduleKey: $('replay-module-key').value.trim() || null,
      partyPosition: $('replay-position').value,
      strategyPresetId: $('replay-preset-a').value.trim() || null,
      compareStrategyPresetId: $('replay-preset-b').value.trim() || null,
      inputKind: state.replay.rawKind === 'fflogs' ? 'fflogs' : 'combatlog',
      inputContent: state.replay.rawText,
      stepMs: 50,
      captureFrameTrace: true,
    };
    const { ok, data } = await apiWrite('POST', '/api/replay', body);
    if (!ok) {
      showToast(data.error || 'Replay failed', 'error');
      return;
    }
    if (data.trace) applyReplayTrace(data.trace, data.comparison || null);
    showToast(`Replay finished (${data.mode})`, 'success');
  }

  function renderScorecard(items) {
    $('replay-scorecard').innerHTML = items.map(it => `
      <div class="metric-card">
        <span>${escapeHtml(it.k)}</span>
        <span class="metric-val ${it.bad ? 'bad' : (it.good ? 'good' : '')}">${escapeHtml(String(it.v))}</span>
      </div>`).join('');
  }

  function updateDiagCounts() {
    $('cnt-hits').textContent = String(state.replay.unplannedHits.length);
    $('cnt-guard').textContent = String(state.replay.guardFallbacks.length);
    $('cnt-rebind').textContent = String(state.replay.slotRebinds.length);
    $('cnt-bb').textContent = String(state.replay.landmarks.length);
  }

  function renderDiagJumpList() {
    const list = $('replay-diag-list');
    list.innerHTML = '';
    const tab = state.replay.diagTab;
    const rows = tab === 'hits' ? state.replay.unplannedHits
      : tab === 'guard' ? state.replay.guardFallbacks
        : tab === 'rebind' ? state.replay.slotRebinds
          : state.replay.landmarks;

    if (!rows.length) {
      list.innerHTML = '<div class="muted-box" style="padding:10px">No entries</div>';
      return;
    }

    rows.forEach(item => {
      const div = document.createElement('div');
      div.className = 'list-item';
      let title = '';
      let sub = '';
      if (tab === 'hits') {
        title = `${item.actionName} (#${item.actionId})`;
        sub = `${formatMs(item.atMs)} · DMG ${item.damage} · ${item.mechanicHint || ''}`;
      } else if (tab === 'guard') {
        title = `${item.reason} (${item.elapsedMs}ms / ${item.budgetMs}ms)`;
        sub = `${formatMs(item.atMs)} · breaches=${item.breaches}`;
      } else if (tab === 'rebind') {
        title = `${item.mechanic}: ${item.oldSlot} -> ${item.newSlot}`;
        sub = `${formatMs(item.atMs)} · ${item.reason}`;
      } else {
        title = `${item.label} (${item.key})`;
        sub = `${formatMs(item.atMs)} · ${item.valueSummary || ''}`;
      }
      div.innerHTML = `<div class="list-item-key">${escapeHtml(title)}</div><div class="list-item-sub">${escapeHtml(sub)}</div>`;
      div.addEventListener('click', () => {
        state.replay.highlightHit = tab === 'hits' ? item : null;
        jumpReplayToMs(item.atMs);
      });
      list.appendChild(div);
    });
  }

  function jumpReplayToMs(targetMs) {
    const frames = state.replay.frames;
    if (!frames.length) return;
    let best = 0;
    let bestDiff = Infinity;
    for (let i = 0; i < frames.length; i++) {
      const d = Math.abs(frames[i].atMs - targetMs);
      if (d < bestDiff) {
        bestDiff = d;
        best = i;
      }
    }
    state.replay.frameIdx = best;
    syncScrubber();
    redrawReplayCanvas();
  }

  function syncScrubber() {
    const frames = state.replay.frames;
    const scrub = $('replay-scrubber');
    scrub.max = String(Math.max(0, frames.length - 1));
    scrub.value = String(state.replay.frameIdx);
    const cur = frames[state.replay.frameIdx];
    $('replay-time-label').textContent = formatMs(cur?.atMs || 0);
    $('replay-frame-label').textContent = `${frames.length ? state.replay.frameIdx + 1 : 0} / ${frames.length}`;
  }

  function redrawReplayCanvas() {
    window.TrustCanvas.renderReplayCanvas($('replay-canvas'), state.replay.frames, state.replay.frameIdx, state.replay.highlightHit, state.replay.waymarks || null);
    const durMs = state.replay.frames.length ? state.replay.frames[state.replay.frames.length - 1].atMs : 0;
    const playheadMs = state.replay.frames[state.replay.frameIdx]?.atMs || 0;
    state.replay.ganttPins = window.TrustCanvas.renderGanttCanvas($('replay-gantt-canvas'), state.replay.gantt || null, state.replay.anomalies || [], durMs, playheadMs);
  }

  async function runTriEngineReplay() {
    if (!state.replay.rawText) {
      showToast('Load a combat-log .jsonl or FFLogs .json first.', 'error');
      return;
    }
    const body = {
      encounterKey: $('replay-module-key').value.trim() || null,
      requestedJob: ($('replay-sub-job')?.value || '').trim() || null,
      explicitPartyPosition: $('replay-position').value || null,
      strategyPresetId: $('replay-preset-a').value.trim() || 'game8',
      inputKind: state.replay.rawKind === 'fflogs' ? 'fflogs' : 'combat-log',
      inputContent: state.replay.rawText,
      disableWaymarks: Boolean($('replay-no-waymarks')?.checked),
      explicitWaymarksJson: ($('replay-waymark-json')?.value || '').trim() || null,
    };
    const { ok, data } = await apiWrite('POST', '/api/tri-replay', body);
    if (!ok) {
      showToast(data.error || 'Tri-Engine replay failed', 'error');
      return;
    }
    const rep = data.report;
    resetReplayState();
    state.replay.frames = rep.frames || [];
    state.replay.waymarks = data.waymarks || null;
    state.replay.gantt = rep.gantt || null;
    state.replay.anomalies = rep.anomalies || [];
    state.replay.unplannedHits = (rep.anomalies || [])
      .filter(a => a.category === 'fatal-hit' || a.category === 'unplanned-hit')
      .map(a => ({
        atMs: a.atMs,
        actionName: a.category,
        actionId: 0,
        damage: 0,
        mechanicHint: a.summary,
        playerX: a.playerX,
        playerZ: a.playerZ,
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

  function togglePlay() {
    if (state.replay.playing) {
      state.replay.playing = false;
      clearInterval(state.replay.timerId);
      $('btn-replay-play').textContent = 'Play';
      return;
    }
    if (!state.replay.frames.length) return;
    state.replay.playing = true;
    $('btn-replay-play').textContent = 'Pause';
    state.replay.timerId = setInterval(() => {
      if (state.replay.frameIdx + 1 >= state.replay.frames.length) {
        togglePlay();
        return;
      }
      state.replay.frameIdx++;
      syncScrubber();
      redrawReplayCanvas();
    }, Math.max(20, Math.round(120 / state.replay.speed)));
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

  function formatMs(ms) {
    const total = Math.max(0, Math.round(ms));
    const m = Math.floor(total / 60000);
    const s = Math.floor((total % 60000) / 1000);
    const rem = total % 1000;
    return `${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}.${String(rem).padStart(3, '0')}`;
  }

  function escapeHtml(s) {
    return String(s ?? '').replace(/[&<>"']/g, ch => ({
      '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;',
    }[ch]));
  }

  // ────────────────────────── Wire Events ──────────────────────────
  function bindEvents() {
    document.querySelectorAll('.tab-btn').forEach(btn => {
      btn.addEventListener('click', () => {
        const tab = btn.getAttribute('data-tab');
        state.activeTab = tab;
        document.querySelectorAll('.tab-btn').forEach(b => b.classList.toggle('active', b === btn));
        document.querySelectorAll('.tab-panel').forEach(p => p.classList.toggle('active', p.id === `tab-${tab}`));
        requestAnimationFrame(() => {
          if (tab === 'flow') redrawFlowCanvas();
          else if (tab === 'encounter') redrawEncounterCanvas();
          else if (tab === 'replay') redrawReplayCanvas();
        });
      });
    });

    $('btn-lang').addEventListener('click', () => {
      currentLang = currentLang === 'zh-CN' ? 'en' : 'zh-CN';
      applyI18n();
    });
    $('btn-reload-index').addEventListener('click', () => loadIndex(true));

    // Flow events
    $('flow-search').addEventListener('input', renderFlowList);
    $('btn-flow-view-dag').addEventListener('click', () => {
      state.flow.viewMode = 'dag';
      $('btn-flow-view-dag').classList.add('primary');
      $('btn-flow-view-map').classList.remove('primary');
      redrawFlowCanvas();
    });
    $('btn-flow-view-map').addEventListener('click', () => {
      state.flow.viewMode = 'map';
      $('btn-flow-view-map').classList.add('primary');
      $('btn-flow-view-dag').classList.remove('primary');
      redrawFlowCanvas();
    });
    $('btn-flow-reset-cam').addEventListener('click', () => {
      state.flow.panX = 0; state.flow.panY = 0; state.flow.zoom = 1;
      redrawFlowCanvas();
    });

    const flowCanvas = $('flow-canvas');
    let dragging = false, dragX = 0, dragY = 0, moved = false;
    flowCanvas.addEventListener('mousedown', e => {
      dragging = true; moved = false; dragX = e.clientX; dragY = e.clientY;
    });
    window.addEventListener('mousemove', e => {
      if (!dragging) return;
      const dx = e.clientX - dragX;
      const dy = e.clientY - dragY;
      if (Math.abs(dx) > 3 || Math.abs(dy) > 3) moved = true;
      state.flow.panX += dx;
      state.flow.panY += dy;
      dragX = e.clientX;
      dragY = e.clientY;
      redrawFlowCanvas();
    });
    window.addEventListener('mouseup', () => { dragging = false; });
    flowCanvas.addEventListener('wheel', e => {
      e.preventDefault();
      state.flow.zoom = Math.max(0.4, Math.min(2.5, state.flow.zoom * (e.deltaY < 0 ? 1.1 : 0.9)));
      redrawFlowCanvas();
    }, { passive: false });
    flowCanvas.addEventListener('click', e => {
      if (moved) return;
      const rect = flowCanvas.getBoundingClientRect();
      const x = e.clientX - rect.left;
      const y = e.clientY - rect.top;
      const hit = state.flow.hitBoxes.find(b => Math.hypot(b.x - x, b.y - y) <= b.r);
      if (hit) {
        state.flow.selectedNodeId = hit.node.nodeId;
        renderFlowNodeDetail();
        redrawFlowCanvas();
      }
    });

    $('btn-flow-compile').addEventListener('click', runFlowCompileCheck);
    $('btn-flow-save').addEventListener('click', saveFlowOverride);
    $('btn-flow-restore').addEventListener('click', restoreFlowDefault);

    // Encounter events
    $('enc-search').addEventListener('input', renderEncounterList);
    $('enc-category-filters').querySelectorAll('.pill').forEach(p => {
      p.addEventListener('click', () => {
        state.enc.category = p.getAttribute('data-cat');
        $('enc-category-filters').querySelectorAll('.pill').forEach(x => x.classList.toggle('active', x === p));
        renderEncounterList();
      });
    });
    $('enc-preset-select').addEventListener('change', e => {
      state.enc.activePresetId = e.target.value;
      const preset = (state.enc.current?.strategyCatalog?.presets || []).find(p => p.presetId === e.target.value);
      if (preset) {
        state.enc.preferClockwise = preset.preferClockwise;
        $('enc-cw-select').value = preset.preferClockwise ? 'cw' : 'ccw';
      }
      redrawEncounterCanvas();
    });
    $('enc-cw-select').addEventListener('change', e => {
      state.enc.preferClockwise = e.target.value === 'cw';
      redrawEncounterCanvas();
    });
    $('enc-file-select').addEventListener('change', e => {
      const sf = (state.enc.current?.sourceFiles || []).find(f => f.fileName === e.target.value);
      if (sf) $('enc-code-editor').value = sf.sourceText || '';
    });
    $('btn-enc-compile').addEventListener('click', runEncCompileCheck);
    $('btn-enc-save').addEventListener('click', saveEncOverride);
    $('btn-enc-restore').addEventListener('click', restoreEncDefault);

    // Replay events
    $('replay-file-input').addEventListener('change', async e => {
      const file = e.target.files?.[0];
      if (!file) return;
      const text = await file.text();
      await handleReplayFileText(file.name, text);
    });
    const drop = $('replay-file-drop');
    drop.addEventListener('dragover', e => { e.preventDefault(); });
    drop.addEventListener('drop', async e => {
      e.preventDefault();
      const file = e.dataTransfer?.files?.[0];
      if (!file) return;
      const text = await file.text();
      await handleReplayFileText(file.name, text);
    });
    $('btn-run-replay').addEventListener('click', runServerReplay);
    const triBtn = $('btn-run-tri-replay');
    if (triBtn) triBtn.addEventListener('click', runTriEngineReplay);
    const ganttCanvas = $('replay-gantt-canvas');
    if (ganttCanvas) {
      ganttCanvas.addEventListener('click', e => {
        const rect = ganttCanvas.getBoundingClientRect();
        const cx = e.clientX - rect.left;
        const hit = (state.replay.ganttPins || []).find(p => Math.abs(p.x - cx) <= p.r);
        if (hit) {
          jumpReplayToMs(hit.atMs);
          return;
        }
        const labelW = 92;
        const plotW = Math.max(40, rect.width - labelW - 12);
        const durMs = state.replay.frames.length ? state.replay.frames[state.replay.frames.length - 1].atMs : 0;
        if (durMs > 0 && cx >= labelW) {
          jumpReplayToMs(((cx - labelW) / plotW) * durMs);
        }
      });
    }
    $('btn-load-sample-log').addEventListener('click', loadSampleCombatLog);
    $('btn-replay-play').addEventListener('click', togglePlay);
    $('btn-replay-prev').addEventListener('click', () => {
      state.replay.frameIdx = Math.max(0, state.replay.frameIdx - 1);
      syncScrubber();
      redrawReplayCanvas();
    });
    $('btn-replay-next').addEventListener('click', () => {
      state.replay.frameIdx = Math.min(Math.max(0, state.replay.frames.length - 1), state.replay.frameIdx + 1);
      syncScrubber();
      redrawReplayCanvas();
    });
    $('replay-speed').addEventListener('change', e => {
      state.replay.speed = Number(e.target.value) || 1;
    });
    $('replay-scrubber').addEventListener('input', e => {
      state.replay.frameIdx = Number(e.target.value) || 0;
      syncScrubber();
      redrawReplayCanvas();
    });
    $('replay-diag-tabs').querySelectorAll('.pill').forEach(p => {
      p.addEventListener('click', () => {
        state.replay.diagTab = p.getAttribute('data-dtab');
        $('replay-diag-tabs').querySelectorAll('.pill').forEach(x => x.classList.toggle('active', x === p));
        renderDiagJumpList();
      });
    });

    window.addEventListener('resize', () => {
      if (state.activeTab === 'flow') redrawFlowCanvas();
      else if (state.activeTab === 'encounter') redrawEncounterCanvas();
      else if (state.activeTab === 'replay') redrawReplayCanvas();
    });
  }

  applyI18n();
  bindEvents();
  loadIndex(false);
})();
