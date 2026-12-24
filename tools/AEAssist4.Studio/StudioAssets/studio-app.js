(() => {
  'use strict';

  const I18N = {
    'zh-CN': {
      'tab.flow': '副本流程编辑器',
      'tab.encounter': 'Boss 机制与攻略',
      'tab.replay': '2D 回放与日志诊断',
      'btn.reload': '刷新索引',
      'btn.resetView': '重置视角',
      'btn.cancel': '取消',
      'btn.compileCheck': '校验编译',
      'btn.saveOverride': '保存覆写',
      'btn.restoreDefault': '还原默认',
      'flow.listTitle': '副本流程',
      'flow.stepsTitle': '当前步骤',
      'flow.stepAdd': '+ 步骤',
      'flow.toggleSteps': '步骤列表',
      'flow.switchDuty': '切换副本',
      'flow.canvasTitle': '2D 路线画布',
      'flow.autoNameBtn': '一键规范命名',
      'flow.autoNameFill': '补全空白 / 机械名称',
      'flow.autoNameOverwrite': '覆盖全部步骤名称',
      'flow.autoNameSingle': '自动命名',
      'flow.selectPrompt': '选择副本流程或新建草稿',
      'flow.addMode': '+ 点击加点',
      'flow.viewDag': 'DAG 拓扑',
      'flow.viewMap': '2D 坐标图',
      'flow.zoneFilter': '区域分层',
      'flow.allZones': '全部区域',
      'flow.zonePrefix': '区域',
      'flow.dragHint': '拖拽节点/路点改 (X,Z)，保留 Y',
      'flow.addHint': '点击画布空白处插入新节点',
      'flow.roleMatrix': 'T / H / D 职能行为矩阵',
      'flow.inspectorTitle': '流程编辑器 & 校验',
      'flow.validateBtn': '校验流程',
      'flow.saveBtn': '保存 .flow.json',
      'flow.revertBtn': '重载',
      'flow.tabNode': '节点表单',
      'flow.tabDoc': '文档头',
      'flow.tabJson': 'JSON 源码',
      'flow.nodeUp': '上移',
      'flow.nodeDown': '下移',
      'flow.nodeInsert': '+ 此后插入',
      'flow.nodeAddWp': '+ 路点',
      'flow.nodeDel': '删除',
      'flow.nodePrompt': '点击画布或左侧步骤列表中的任意节点编辑属性。',
      'flow.labelField': '步骤名称 (label)',
      'flow.statusSaved': '已保存',
      'flow.statusUnsaved': '未保存',
      'flow.statusDraft': '新建草稿',
      'picker.title': '切换副本 / 新建流程',
      'picker.searchPlaceholder': '搜索中文 / EN / 日本語 副本名、dutyKey、TerritoryId、CFC...',
      'picker.tabWithFlow': '已有流程',
      'picker.tabAll': '全部副本',
      'picker.tabMissing': '待补全',
      'picker.customLabel': '自定义 TerritoryId：',
      'picker.customCreate': '创建草稿',
      'picker.activeBadge': '当前',
      'picker.createBadge': '+ 新建草稿',
      'picker.empty': '未找到匹配的副本',
      'picker.unsavedConfirm': '当前副本流程有未保存修改，确定放弃并切换副本吗？',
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
      'replay.job': '替身职业',
      'replay.waymarks': '场地标点',
      'replay.disable': '禁用',
      'replay.waymarksJson': '粘贴 FFXIVWaymarkPresets JSON（可选）',
      'replay.triEngine': '三引擎回放',
      'replay.runSim': '运行闭环仿真',
      'replay.loadSample': '加载演示日志',
      'replay.canvasTitle': '2D 场地轨迹回放',
      'replay.diagTitle': '诊断事件一键跳转',
    },
    en: {
      'tab.flow': 'DutyFlow Editor',
      'tab.encounter': 'Boss & Strategies',
      'tab.replay': '2D Replay & Logs',
      'btn.reload': 'Reload Index',
      'btn.resetView': 'Reset View',
      'btn.cancel': 'Cancel',
      'btn.compileCheck': 'Compile Check',
      'btn.saveOverride': 'Save Override',
      'btn.restoreDefault': 'Restore Default',
      'flow.listTitle': 'Duty Flows',
      'flow.stepsTitle': 'Duty Steps',
      'flow.stepAdd': '+ Step',
      'flow.toggleSteps': 'Steps',
      'flow.switchDuty': 'Switch Duty',
      'flow.canvasTitle': '2D Route Canvas',
      'flow.autoNameBtn': 'Auto-Name Steps',
      'flow.autoNameFill': 'Fill Blank / Mechanical Only',
      'flow.autoNameOverwrite': 'Overwrite All Step Labels',
      'flow.autoNameSingle': 'Auto',
      'flow.selectPrompt': 'Select a duty flow or create a draft',
      'flow.addMode': '+ Click to Add',
      'flow.viewDag': 'DAG Layout',
      'flow.viewMap': '2D Coords',
      'flow.zoneFilter': 'Scene Zones',
      'flow.allZones': 'All Zones',
      'flow.zonePrefix': 'Zone',
      'flow.dragHint': 'Drag node/wp to edit (X,Z), keeps Y',
      'flow.addHint': 'Click empty canvas to insert a node',
      'flow.roleMatrix': 'T / H / D Role Behavior Matrix',
      'flow.inspectorTitle': 'Flow Editor & Validator',
      'flow.validateBtn': 'Validate',
      'flow.saveBtn': 'Save .flow.json',
      'flow.revertBtn': 'Reload',
      'flow.tabNode': 'Node',
      'flow.tabDoc': 'Header',
      'flow.tabJson': 'JSON',
      'flow.nodeUp': 'Up',
      'flow.nodeDown': 'Down',
      'flow.nodeInsert': '+ Insert',
      'flow.nodeAddWp': '+ WP',
      'flow.nodeDel': 'Delete',
      'flow.nodePrompt': 'Click any node in the canvas or step list to edit properties.',
      'flow.labelField': 'Step Name (label)',
      'flow.statusSaved': 'Saved',
      'flow.statusUnsaved': 'Unsaved',
      'flow.statusDraft': 'New Draft',
      'picker.title': 'Switch Duty / New Flow',
      'picker.searchPlaceholder': 'Search ZH / EN / JA duty name, dutyKey, TerritoryId, CFC...',
      'picker.tabWithFlow': 'With Flow',
      'picker.tabAll': 'All Duties',
      'picker.tabMissing': 'Missing Flow',
      'picker.customLabel': 'Custom TerritoryId:',
      'picker.customCreate': 'Create Draft',
      'picker.activeBadge': 'Active',
      'picker.createBadge': '+ New Draft',
      'picker.empty': 'No matching duties found',
      'picker.unsavedConfirm': 'You have unsaved flow changes. Discard changes and switch duty?',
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
      'replay.job': 'Substitute Job',
      'replay.waymarks': 'Waymarks',
      'replay.disable': 'Disable',
      'replay.waymarksJson': 'Paste FFXIVWaymarkPresets JSON (optional)',
      'replay.triEngine': 'Tri-Engine',
      'replay.runSim': 'Run Replay Sim',
      'replay.loadSample': 'Load Sample Log',
      'replay.canvasTitle': '2D Trajectory Playback',
      'replay.diagTitle': 'Diagnostic One-Click Jump',
    },
  };

  const NODE_KINDS = ['PullAnchor', 'Interactable', 'BossArena', 'Shortcut', 'Transition', 'Wait', 'Script'];
  const PULL_POLICIES = ['', 'SinglePack', 'WallToWall', 'NpcTankLead'];
  const INTERACT_KINDS = ['Generic', 'Lever', 'Door', 'Chest', 'Npc', 'Shortcut', 'Lift', 'Portal'];
  const ARENA_SHAPES = ['Unbounded', 'Circle', 'Rect', 'ConvexPolygon'];
  const WAIT_CONDITIONS = ['None', 'PartyGathered', 'OutOfCombat', 'AreaChanged', 'HealerMp', 'WaitInCombat', 'DutyStarted', 'ManualSignal'];

  const authToken = document.querySelector('meta[name="ae-studio-token"]')?.content || '';
  let currentLang = document.querySelector('meta[name="ae-studio-lang"]')?.content || 'zh-CN';
  if (!I18N[currentLang]) currentLang = 'zh-CN';

  const NODE_KIND_COLORS = {
    PullAnchor: '#38bdf8',
    Interactable: '#f59e0b',
    BossArena: '#ef4444',
    Shortcut: '#a855f7',
    Transition: '#c084fc',
    Wait: '#22c55e',
    Script: '#06b6d4',
    Pull: '#38bdf8',
    Interact: '#f59e0b',
    Boss: '#ef4444',
    BranchGate: '#22c55e',
  };

  const state = {
    index: null,
    activeTab: 'flow',
    pendingDutyHint: null,
    picker: {
      open: false,
      filter: 'withFlow', // 'withFlow' | 'all' | 'missing'
    },
    flow: {
      currentMeta: null,
      doc: null,
      fileName: '-',
      dirty: false,
      isNewDraft: false,
      viewMode: 'map',
      inspectorTab: 'node',
      addMode: false,
      stepsCollapsed: false,
      selectedNodeId: null,
      zoneIdx: -1, // -1 = all zones
      zones: [],
      issues: [],
      hitBoxes: [],
      wpHitBoxes: [],
      zoneJumpHitBoxes: [],
      lastTransform: null,
      panX: 0,
      panY: 0,
      zoom: 1,
      jsonSyncTimer: null,
    },
    enc: {
      category: 'All',
      current: null,
      activeFile: null,
      activePresetId: null,
      preferClockwise: true,
      optionOverrides: {},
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
    el._t = setTimeout(() => el.classList.add('hidden'), 3400);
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
    if (state.flow.doc) {
      updateFlowHeaderAndDirty();
      renderZoneBar();
      renderFlowStepList();
      renderFlowNodeForm();
      redrawFlowCanvas();
    } else {
      updateFlowHeaderAndDirty();
      renderZoneBar();
    }
    if (state.picker.open) renderDutyPickerList();
  }

  async function apiGet(url) {
    const res = await fetch(url);
    const data = await res.json();
    if (!res.ok) throw new Error(data.error || `HTTP ${res.status}`);
    return data;
  }

  const MAX_REPLAY_UPLOAD_BYTES = 16 * 1024 * 1024;

  async function apiWrite(method, url, body) {
    const headers = { 'X-Studio-Token': authToken };
    const opts = { method, headers };
    if (body !== undefined) {
      headers['Content-Type'] = 'application/json';
      opts.body = JSON.stringify(body);
    }
    try {
      const res = await fetch(url, opts);
      let data = null;
      const contentType = res.headers.get('content-type') || '';
      if (contentType.includes('application/json')) {
        try {
          data = await res.json();
        } catch {
          data = { error: `Malformed JSON response (HTTP ${res.status})` };
        }
      } else {
        const text = await res.text().catch(() => '');
        data = { error: text || `HTTP ${res.status}` };
      }
      return { ok: res.ok, status: res.status, data };
    } catch (err) {
      return { ok: false, status: 0, data: { error: err?.message || 'Network request failed' } };
    }
  }

  function round3(v) {
    const n = Number(v);
    return Number.isFinite(n) ? Math.round(n * 1000) / 1000 : 0;
  }

  function switchTab(tab) {
    if (!['flow', 'encounter', 'replay'].includes(tab)) return;
    state.activeTab = tab;
    document.querySelectorAll('.tab-btn').forEach(b => b.classList.toggle('active', b.getAttribute('data-tab') === tab));
    document.querySelectorAll('.tab-panel').forEach(p => p.classList.toggle('active', p.id === `tab-${tab}`));
    requestAnimationFrame(() => {
      if (tab === 'flow') redrawFlowCanvas();
      else if (tab === 'encounter') redrawEncounterCanvas();
      else if (tab === 'replay') redrawReplayCanvas();
    });
  }

  function parseUrlNavigation() {
    const search = new URLSearchParams(window.location.search || '');
    const rawHash = (window.location.hash || '').replace(/^#/, '');
    const hash = rawHash ? new URLSearchParams(rawHash) : new URLSearchParams();

    const tab = search.get('tab') || hash.get('tab');
    const territoryId = search.get('territoryId') || hash.get('territoryId');
    const dutyKey = search.get('dutyKey') || hash.get('dutyKey');
    const duty = search.get('duty') || hash.get('duty');
    const hint = (territoryId || dutyKey || duty || '').trim() || null;
    if (!tab && !hint) return null;
    return { tab, duty: hint };
  }

  function syncUrlForDuty(doc) {
    if (!doc) return;
    try {
      const url = new URL(window.location.href);
      url.searchParams.delete('dutyKey');
      url.searchParams.delete('duty');
      if (doc.territoryId && Number(doc.territoryId) > 0) {
        url.searchParams.set('territoryId', String(doc.territoryId));
      } else if (doc.dutyKey) {
        url.searchParams.delete('territoryId');
        url.searchParams.set('dutyKey', doc.dutyKey);
      }
      window.history.replaceState(null, '', url.pathname + url.search + url.hash);
    } catch {
      // Ignore history API restrictions
    }
  }

  async function applyUrlNavigation() {
    const nav = parseUrlNavigation();
    if (!nav) return;
    if (nav.tab) switchTab(nav.tab);
    if (nav.duty) {
      state.pendingDutyHint = nav.duty;
      if (state.index) await tryOpenDutyByHint(state.pendingDutyHint);
    }
  }

  async function tryOpenDutyByHint(hint) {
    if (!hint || !state.index) return;
    const lower = hint.toLowerCase();
    const flows = state.index.flows || [];
    const hit = flows.find(f =>
      f.dutyKey.toLowerCase() === lower || String(f.territoryId) === lower
    );
    if (hit) {
      state.pendingDutyHint = null;
      switchTab('flow');
      await selectFlow(hit.dutyKey, hit.territoryId, true);
      return;
    }
    const duties = state.index.duties || [];
    const duty = duties.find(d =>
      d.dutyKey.toLowerCase() === lower || String(d.territoryId) === lower
    );
    if (duty) {
      state.pendingDutyHint = null;
      switchTab('flow');
      createNewFlowDraft(
        duty.territoryId,
        duty.contentFinderConditionId,
        duty.dutyKey,
        duty.displayName,
        duty.partySize || 4,
        duty.localizedNames || null,
        true
      );
      showToast(`No saved flow for ${resolveDutyPrimaryName(duty)}; opened new draft.`, 'info');
    }
  }

  // ────────────────────────── Index Loading ──────────────────────────
  async function loadIndex(reload = false) {
    try {
      const data = await apiGet(`/api/index${reload ? '?reload=true' : ''}`);
      state.index = data;
      $('stat-flows').textContent = `${data.totalFlows} Flows`;
      $('stat-encounters').textContent = `${data.totalEncounters.toLocaleString()} Bosses`;
      renderEncounterList();
      if (state.picker.open) renderDutyPickerList();
      if (state.pendingDutyHint) {
        await tryOpenDutyByHint(state.pendingDutyHint);
      } else if (!state.flow.doc && (data.flows || []).length > 0 && state.activeTab === 'flow') {
        await selectFlow(data.flows[0].dutyKey, data.flows[0].territoryId, true);
      } else if (state.flow.doc) {
        updateFlowHeaderAndDirty();
      }
    } catch (err) {
      showToast(`Index load failed: ${err.message}`, 'error');
    }
  }

  // ────────────────────────── Multi-Language Duty Resolution & Picker ──────────────────────────
  function getBaseLangCode(lang = currentLang) {
    const raw = String(lang || 'zh-CN').toLowerCase();
    if (raw.startsWith('zh')) return 'zh';
    if (raw.startsWith('ja')) return 'ja';
    if (raw.startsWith('de')) return 'de';
    if (raw.startsWith('fr')) return 'fr';
    return 'en';
  }

  function lookupLocalizedName(localizedNames, code) {
    if (!localizedNames || typeof localizedNames !== 'object') return '';
    const target = String(code || '').toLowerCase();
    for (const [k, v] of Object.entries(localizedNames)) {
      if (String(k).toLowerCase() === target && typeof v === 'string' && v.trim()) {
        return v.trim();
      }
    }
    return '';
  }

  function getLocalizedNamesForDuty(dutyKey, territoryId) {
    if (state.flow.currentMeta
      && ((territoryId && state.flow.currentMeta.territoryId === territoryId)
        || (dutyKey && state.flow.currentMeta.dutyKey?.toLowerCase() === String(dutyKey).toLowerCase()))
      && state.flow.currentMeta.localizedNames) {
      return state.flow.currentMeta.localizedNames;
    }
    const duties = state.index?.duties || [];
    const byDuty = duties.find(d =>
      (territoryId && d.territoryId === territoryId)
      || (dutyKey && d.dutyKey?.toLowerCase() === String(dutyKey).toLowerCase())
    );
    if (byDuty?.localizedNames) return byDuty.localizedNames;

    const flows = state.index?.flows || [];
    const byFlow = flows.find(f =>
      (territoryId && f.territoryId === territoryId)
      || (dutyKey && f.dutyKey?.toLowerCase() === String(dutyKey).toLowerCase())
    );
    return byFlow?.localizedNames || null;
  }

  function resolveDutyPrimaryName(item, lang = currentLang) {
    if (!item) return '';
    const loc = item.localizedNames || getLocalizedNamesForDuty(item.dutyKey, item.territoryId);
    const preferred = getBaseLangCode(lang);
    const direct = lookupLocalizedName(loc, preferred);
    if (direct) return direct;
    if (loc && typeof loc === 'object') {
      for (const fallbackCode of ['zh', 'en', 'ja', 'de', 'fr']) {
        const hit = lookupLocalizedName(loc, fallbackCode);
        if (hit) return hit;
      }
      for (const v of Object.values(loc)) {
        if (typeof v === 'string' && v.trim()) return v.trim();
      }
    }
    if (item.displayName && String(item.displayName).trim()) return String(item.displayName).trim();
    return String(item.dutyKey || `T:${item.territoryId || 0}`);
  }

  function resolveDutySecondarySubtitle(item, primaryName, lang = currentLang) {
    if (!item) return '';
    const loc = item.localizedNames || getLocalizedNamesForDuty(item.dutyKey, item.territoryId);
    const preferred = getBaseLangCode(lang);
    const order = preferred === 'zh' ? ['en', 'ja'] : ['zh', 'ja', 'en'];
    const parts = [];
    const seen = new Set([String(primaryName || '').toLowerCase()]);
    order.forEach(code => {
      const val = lookupLocalizedName(loc, code);
      if (val && !seen.has(val.toLowerCase())) {
        seen.add(val.toLowerCase());
        parts.push(val);
      }
    });
    if (item.dutyKey && !seen.has(String(item.dutyKey).toLowerCase())) {
      parts.push(item.dutyKey);
    }
    return parts.join(' · ');
  }

  function buildUnifiedDutyList() {
    const map = new Map();
    const keyOf = (tid, dk) => (tid && Number(tid) > 0 ? `t:${tid}` : `k:${String(dk || '').toLowerCase()}`);

    (state.index?.duties || []).forEach(d => {
      const k = keyOf(d.territoryId, d.dutyKey);
      map.set(k, {
        dutyKey: d.dutyKey,
        territoryId: d.territoryId,
        contentFinderConditionId: d.contentFinderConditionId || 0,
        displayName: d.displayName || d.dutyKey,
        localizedNames: d.localizedNames || null,
        minLevel: d.minLevel || 0,
        partySize: d.partySize || 4,
        contentType: d.contentType || '',
        hasFlow: Boolean(d.hasFlow),
        nodeCount: 0,
        bossCount: 0,
        hasOverride: false,
      });
    });

    (state.index?.flows || []).forEach(f => {
      const k = keyOf(f.territoryId, f.dutyKey);
      const existing = map.get(k);
      if (existing) {
        existing.hasFlow = true;
        existing.nodeCount = f.nodeCount ?? existing.nodeCount;
        existing.bossCount = f.bossCount ?? existing.bossCount;
        existing.minLevel = f.minLevel || existing.minLevel;
        existing.hasOverride = Boolean(f.hasOverride);
        if (!existing.localizedNames && f.localizedNames) existing.localizedNames = f.localizedNames;
        if ((!existing.displayName || existing.displayName === existing.dutyKey) && f.displayName) {
          existing.displayName = f.displayName;
        }
      } else {
        map.set(k, {
          dutyKey: f.dutyKey,
          territoryId: f.territoryId,
          contentFinderConditionId: f.contentFinderConditionId || 0,
          displayName: f.displayName || f.dutyKey,
          localizedNames: f.localizedNames || null,
          minLevel: f.minLevel || 0,
          partySize: 4,
          contentType: 'Dungeon',
          hasFlow: true,
          nodeCount: f.nodeCount ?? 0,
          bossCount: f.bossCount ?? 0,
          hasOverride: Boolean(f.hasOverride),
        });
      }
    });

    return Array.from(map.values()).sort((a, b) => {
      if (a.hasFlow !== b.hasFlow) return a.hasFlow ? -1 : 1;
      const na = resolveDutyPrimaryName(a);
      const nb = resolveDutyPrimaryName(b);
      return na.localeCompare(nb, currentLang === 'zh-CN' ? 'zh-CN' : 'en');
    });
  }

  function matchesDutySearch(item, rawQuery) {
    const trimmed = String(rawQuery || '').trim().toLowerCase();
    if (!trimmed) return true;
    const tokens = trimmed.split(/\s+/).filter(Boolean);
    const haystackParts = [
      item.dutyKey || '',
      item.displayName || '',
      String(item.territoryId || ''),
      String(item.contentFinderConditionId || ''),
      item.contentType || '',
    ];
    if (item.localizedNames && typeof item.localizedNames === 'object') {
      Object.values(item.localizedNames).forEach(v => {
        if (typeof v === 'string' && v.trim()) haystackParts.push(v);
      });
    }
    const haystack = haystackParts.join(' \n ').toLowerCase();
    return tokens.every(tok => haystack.includes(tok));
  }

  function confirmDiscardDirtyFlow() {
    if (!state.flow.dirty) return true;
    return window.confirm(I18N[currentLang]['picker.unsavedConfirm']);
  }

  function openDutyPicker() {
    state.picker.open = true;
    const modal = $('duty-picker-modal');
    modal.classList.remove('hidden');
    $('picker-search').value = '';
    renderDutyPickerList();
    requestAnimationFrame(() => $('picker-search').focus());
  }

  function closeDutyPicker() {
    state.picker.open = false;
    $('duty-picker-modal').classList.add('hidden');
  }

  function renderDutyPickerList() {
    const list = $('picker-list');
    if (!list) return;
    const query = $('picker-search')?.value || '';
    const filter = state.picker.filter;
    const all = buildUnifiedDutyList();
    const filtered = all.filter(item => {
      if (filter === 'withFlow' && !item.hasFlow) return false;
      if (filter === 'missing' && item.hasFlow) return false;
      return matchesDutySearch(item, query);
    });

    $('picker-result-count').textContent = String(filtered.length);
    list.innerHTML = '';

    if (filtered.length === 0) {
      list.innerHTML = `<div class="muted-box" style="padding:18px;text-align:center">${escapeHtml(I18N[currentLang]['picker.empty'])}</div>`;
      return;
    }

    const curTid = state.flow.doc?.territoryId || 0;
    const curKey = (state.flow.doc?.dutyKey || '').toLowerCase();

    filtered.forEach(item => {
      const isCurrent = Boolean(state.flow.doc)
        && ((curTid > 0 && item.territoryId === curTid)
          || (curKey && item.dutyKey.toLowerCase() === curKey));
      const primary = resolveDutyPrimaryName(item);
      const sub = resolveDutySecondarySubtitle(item, primary);
      const row = document.createElement('div');
      row.className = `picker-row ${isCurrent ? 'active' : ''}`;
      const metaTags = [
        item.minLevel > 0 ? `<span class="meta-pill">Lv.${item.minLevel}</span>` : '',
        item.hasFlow
          ? `<span class="meta-pill">${item.nodeCount}n · ${item.bossCount}B</span>`
          : `<span class="pill-create">${escapeHtml(I18N[currentLang]['picker.createBadge'])}</span>`,
        item.hasOverride ? '<span class="tag-override">OVR</span>' : '',
        isCurrent ? `<span class="pill-current">${escapeHtml(I18N[currentLang]['picker.activeBadge'])}</span>` : '',
      ].filter(Boolean).join('');

      row.innerHTML = `
        <div class="picker-row-main">
          <div class="picker-row-title">${escapeHtml(primary)}</div>
          <div class="picker-row-sub">${escapeHtml(sub ? `${sub} · T:${item.territoryId} · CFC:${item.contentFinderConditionId}` : `T:${item.territoryId} · CFC:${item.contentFinderConditionId}`)}</div>
        </div>
        <div class="picker-row-right">${metaTags}</div>`;

      row.addEventListener('click', async () => {
        if (isCurrent && !state.flow.isNewDraft) {
          closeDutyPicker();
          return;
        }
        if (!confirmDiscardDirtyFlow()) return;
        closeDutyPicker();
        if (item.hasFlow) {
          await selectFlow(item.dutyKey, item.territoryId, true);
        } else {
          createNewFlowDraft(
            item.territoryId,
            item.contentFinderConditionId,
            item.dutyKey,
            item.displayName,
            item.partySize || 4,
            item.localizedNames || null,
            true
          );
        }
      });
      list.appendChild(row);
    });
  }

  // ────────────────────────── Human-Readable Step Naming (mirrors DutyFlowNodeLabeler) ──────────────────────────
  const FIXED_MECHANICAL_LABELS = new Set([
    'start', 'landing', 'teleport', 'area-warp', 'area_warp', 'area_transition', 'start_pull',
  ]);

  function isCutsceneSentinel(label) {
    return typeof label === 'string' && label.trim().toLowerCase() === 'cutscene_transition';
  }

  function isMechanicalLabel(label, nodeId = '') {
    if (label == null) return true;
    const trimmed = String(label).trim();
    if (!trimmed) return true;
    if (isCutsceneSentinel(trimmed)) return false;
    if (nodeId && trimmed.toLowerCase() === String(nodeId).trim().toLowerCase()) return true;
    const lower = trimmed.toLowerCase();
    if (FIXED_MECHANICAL_LABELS.has(lower)) return true;
    if (/[\u4e00-\u9fff\u3040-\u30ff]/.test(trimmed)) return false;
    if (/^(?:lgb|f\d+|b\d+|boss|wp|pull|record|route|node|step|interact|trans|warp|wait)[-_]/i.test(trimmed)) return true;
    if (/^(?:record[-_]?event|route|pull|wp|lgb[-_]?wp|node|step|interact|trans|transition|shortcut|warp|wait|chest|boss)\s*[-_]?\s*\d+$/i.test(trimmed)) return true;
    if (/^[a-z0-9]+(?:_[a-z0-9]+)+$/i.test(trimmed)) return true;
    return false;
  }

  function getSemanticTag(node, lang = currentLang) {
    const isZh = getBaseLangCode(lang) === 'zh';
    const kind = node?.kind || 'PullAnchor';
    if (kind === 'PullAnchor' || kind === 'Pull') {
      return Number(node.clearRadiusYalms) > 0 ? (isZh ? '清怪' : 'Clear') : '';
    }
    if (kind === 'Interactable' || kind === 'Interact') {
      const ik = node.interactableKind || 'Generic';
      const mapZh = {
        Portal: '传送', Lift: '升降梯', Door: '开门', Lever: '机关',
        Chest: '宝箱', Npc: '对话', Shortcut: '捷径', Generic: '交互',
      };
      const mapEn = {
        Portal: 'Portal', Lift: 'Lift', Door: 'Door', Lever: 'Lever',
        Chest: 'Chest', Npc: 'NPC', Shortcut: 'Shortcut', Generic: 'Interact',
      };
      return (isZh ? mapZh[ik] : mapEn[ik]) || (isZh ? '交互' : 'Interact');
    }
    if (kind === 'Transition') {
      if (node.useReturnSpell) return isZh ? '返回' : 'Return';
      return isZh ? '传送' : 'Teleport';
    }
    if (kind === 'Shortcut') {
      return isZh ? '捷径传送' : 'Shortcut';
    }
    if (kind === 'Wait') {
      const wc = node.waitCondition || 'None';
      const mapZh = {
        PartyGathered: '集合', OutOfCombat: '脱战', AreaChanged: '过图', HealerMp: '等蓝', WaitInCombat: '进战',
      };
      const mapEn = {
        PartyGathered: 'Gather', OutOfCombat: 'Out of Combat', AreaChanged: 'Area Change', HealerMp: 'Healer MP', WaitInCombat: 'In Combat',
      };
      return (isZh ? mapZh[wc] : mapEn[wc]) || (isZh ? '等待' : 'Wait');
    }
    if (kind === 'Script') {
      return isZh ? '脚本' : 'Script';
    }
    return '';
  }

  function computeAutoLabels(nodes, lang = currentLang) {
    const list = Array.isArray(nodes) ? nodes : [];
    const isZh = getBaseLangCode(lang) === 'zh';
    const totalBosses = list.filter(n => n?.kind === 'BossArena' || n?.kind === 'Boss').length;
    const labels = new Array(list.length);
    let bossSeen = 0;
    let stepInPhase = 0;

    for (let i = 0; i < list.length; i++) {
      const n = list[i];
      if (n?.kind === 'BossArena' || n?.kind === 'Boss') {
        bossSeen++;
        stepInPhase = 0;
        labels[i] = isZh ? `Boss${bossSeen}` : `Boss ${bossSeen}`;
        continue;
      }

      stepInPhase++;
      let base;
      if (totalBosses === 0) {
        base = isZh ? `路径点${stepInPhase}` : `Waypoint ${stepInPhase}`;
      } else if (bossSeen < totalBosses) {
        const nextBoss = bossSeen + 1;
        base = isZh ? `Boss${nextBoss}前·路径点${stepInPhase}` : `Pre-Boss ${nextBoss} · Waypoint ${stepInPhase}`;
      } else {
        base = isZh ? `Boss${totalBosses}后·路径点${stepInPhase}` : `Post-Boss ${totalBosses} · Waypoint ${stepInPhase}`;
      }

      const tag = getSemanticTag(n, lang);
      labels[i] = tag ? `${base} (${tag})` : base;
    }

    return labels;
  }

  function buildDisplayNameMap(nodes, lang = currentLang) {
    const list = Array.isArray(nodes) ? nodes : [];
    const auto = computeAutoLabels(list, lang);
    const map = new Map();
    for (let i = 0; i < list.length; i++) {
      const n = list[i];
      const raw = n?.label;
      const keepCustom = raw && String(raw).trim() && !isCutsceneSentinel(raw) && !isMechanicalLabel(raw, n.id);
      map.set(n.id, keepCustom ? String(raw).trim() : auto[i]);
    }
    return map;
  }

  function applyAutoNamesToDoc(overwriteAll = false) {
    const doc = state.flow.doc;
    if (!doc || !Array.isArray(doc.nodes)) return 0;
    const auto = computeAutoLabels(doc.nodes, currentLang);
    let updated = 0;
    for (let i = 0; i < doc.nodes.length; i++) {
      const n = doc.nodes[i];
      if (isCutsceneSentinel(n.label)) continue;
      const isBoss = n.kind === 'BossArena' || n.kind === 'Boss';
      const hasCustom = n.label && String(n.label).trim() && !isMechanicalLabel(n.label, n.id);
      if (!overwriteAll && hasCustom) continue;
      if (overwriteAll && isBoss && hasCustom && !/^Boss\s*\d+$/i.test(String(n.label).trim())) {
        continue;
      }
      if (n.label !== auto[i]) {
        n.label = auto[i];
        updated++;
      }
    }
    if (updated > 0) {
      markFlowDirty(true, true);
    } else {
      renderFlowStepList();
      renderFlowNodeForm();
      redrawFlowCanvas();
    }
    const isZh = getBaseLangCode(currentLang) === 'zh';
    showToast(
      isZh
        ? (updated > 0 ? `已规范命名 ${updated} 个步骤，记得保存 .flow.json` : '所有步骤名称已规范，无需更改')
        : (updated > 0 ? `Updated ${updated} step label(s). Remember to save .flow.json.` : 'All step labels are already readable.'),
      updated > 0 ? 'success' : 'info'
    );
    return updated;
  }

  // ────────────────────────── Topological Scene / Zone Segmentation ──────────────────────────
  function getNodeEntryPos(node) {
    if (Array.isArray(node?.waypoints) && node.waypoints.length > 0) {
      const wp0 = node.waypoints[0];
      if (wp0 && Number.isFinite(wp0.x) && Number.isFinite(wp0.z)) return wp0;
    }
    return node?.position && Number.isFinite(node.position.x) && Number.isFinite(node.position.z)
      ? node.position
      : null;
  }

  function detectZoneTransition(prevNode, nextNode) {
    if (!prevNode || !nextNode) return null;
    const kind = prevNode.kind || '';

    // (a) Transition or Shortcut
    if (kind === 'Transition') return 'transition';
    if (kind === 'Shortcut') return 'shortcut';

    // (b) Interactable Portal / Lift / Shortcut
    if (kind === 'Interactable') {
      const ik = prevNode.interactableKind || '';
      if (ik === 'Portal') return 'portal';
      if (ik === 'Lift') return 'lift';
      if (ik === 'Shortcut') return 'shortcut';
    }

    // (c) Wait with AreaChanged
    if (kind === 'Wait' && prevNode.waitCondition === 'AreaChanged') return 'areaChanged';

    const pFrom = prevNode.position;
    const pTo = getNodeEntryPos(nextNode);

    // (e) expectedDestination jumps >= 30y (3D) from position
    if (prevNode.expectedDestination && pFrom
      && Number.isFinite(prevNode.expectedDestination.x)
      && Number.isFinite(prevNode.expectedDestination.z)) {
      const dest = prevNode.expectedDestination;
      const d3 = Math.hypot(
        (dest.x || 0) - (pFrom.x || 0),
        (dest.y || 0) - (pFrom.y || 0),
        (dest.z || 0) - (pFrom.z || 0)
      );
      if (d3 >= 30) return 'expectedDest';
    }

    if (pFrom && pTo && Number.isFinite(pFrom.x) && Number.isFinite(pFrom.z)) {
      const distXZ = Math.hypot(pTo.x - pFrom.x, pTo.z - pFrom.z);
      const absDY = Math.abs((pTo.y || 0) - (pFrom.y || 0));

      // (d) Non-chest Interactable followed by a real scene/floor shift (large jump >=120y or floor delta >=12y)
      if (kind === 'Interactable' && prevNode.interactableKind !== 'Chest' && (distXZ >= 120 || absDY >= 12)) {
        return 'interactMove';
      }

      // (f) Adjacent step long horizontal jump (>150y) or steep non-walkable vertical displacement
      if (absDY > 20 && absDY > distXZ * 1.2) return 'verticalJump';
      if (distXZ > 150) return 'longJump';
    }

    return null;
  }

  function segmentFlowZones(nodes) {
    const list = Array.isArray(nodes) ? nodes : [];
    if (list.length === 0) return [];
    const zones = [];
    let current = {
      index: 0,
      startNodeIdx: 0,
      endNodeIdx: 0,
      nodeIndices: [0],
      nodes: [list[0]],
      entryReason: null,
      exitReason: null,
    };

    for (let i = 0; i < list.length - 1; i++) {
      const reason = detectZoneTransition(list[i], list[i + 1]);
      if (reason) {
        current.exitReason = reason;
        zones.push(current);
        current = {
          index: zones.length,
          startNodeIdx: i + 1,
          endNodeIdx: i + 1,
          nodeIndices: [i + 1],
          nodes: [list[i + 1]],
          entryReason: reason,
          exitReason: null,
        };
      } else {
        current.endNodeIdx = i + 1;
        current.nodeIndices.push(i + 1);
        current.nodes.push(list[i + 1]);
      }
    }
    zones.push(current);
    return zones;
  }

  function getZoneDescriptor(zone, allNodes, lang = currentLang) {
    const isZh = getBaseLangCode(lang) === 'zh';
    if (!zone) return '';
    if (zone.index === 0) {
      const hasBoss = (allNodes || []).some(n => n?.kind === 'BossArena' || n?.kind === 'Boss');
      if (hasBoss) return isZh ? 'Boss1前' : 'Pre-Boss 1';
      return isZh ? '起始区域' : 'Start';
    }
    const mapZh = {
      transition: '传送后',
      portal: '传送后',
      expectedDest: '传送后',
      shortcut: '捷径后',
      lift: '升降梯后',
      areaChanged: '过图后',
      interactMove: '交互移动后',
      verticalJump: '高低差跃迁后',
      longJump: '长距跃迁后',
    };
    const mapEn = {
      transition: 'After Warp',
      portal: 'After Portal',
      expectedDest: 'After Warp',
      shortcut: 'After Shortcut',
      lift: 'After Lift',
      areaChanged: 'After Area Change',
      interactMove: 'After Interact',
      verticalJump: 'After Vertical Jump',
      longJump: 'After Long Jump',
    };
    return (isZh ? mapZh[zone.entryReason] : mapEn[zone.entryReason]) || (isZh ? '新区域' : 'Zone');
  }

  function formatZoneTitle(zone, allNodes, lang = currentLang) {
    const prefix = I18N[lang]['flow.zonePrefix'];
    const desc = getZoneDescriptor(zone, allNodes, lang);
    return `${prefix} ${zone.index + 1} · ${desc}`;
  }

  function selectZone(zoneIdx) {
    state.flow.zoneIdx = zoneIdx;
    state.flow.panX = 0;
    state.flow.panY = 0;
    state.flow.zoom = 1;
    renderZoneBar();
    renderFlowStepList();
    redrawFlowCanvas();
  }

  // ────────────────────────── Tab 1: Interactive Single-Duty Flow Editor ──────────────────────────
  function defaultFlowSkeleton(tid, cfcId, dutyKey, displayName, partySize) {
    const nodes = [
      {
        id: 'start_pull',
        kind: 'PullAnchor',
        position: { x: 0, y: 0.5, z: 0 },
        toleranceYalms: 2.5,
        clearRadiusYalms: 18,
        waypoints: [],
      },
      {
        id: 'boss_1',
        kind: 'BossArena',
        position: { x: 0, y: 0.5, z: -20 },
        toleranceYalms: 2.5,
        clearRadiusYalms: 18,
        waitForParty: true,
        partyGatherDistanceYalms: 18,
        arenaBounds: { shape: 'Circle', center: { x: 0, y: 0.5, z: -20 }, radius: 18, vertices: [] },
        waypoints: [],
      },
    ];
    const auto = computeAutoLabels(nodes, currentLang);
    nodes.forEach((n, i) => { n.label = auto[i]; });

    return {
      schemaVersion: 1,
      territoryId: Number(tid) || 1,
      contentFinderConditionId: Number(cfcId) || 0,
      dutyKey: String(dutyKey || `duty_${tid}`),
      displayName: String(displayName || dutyKey || `duty_${tid}`),
      minLevel: 1,
      partySize: Number(partySize) || 4,
      supportsTrust: false,
      supportsDutySupport: true,
      supportsDutyFinder: true,
      allowZeroElevation: false,
      roleProfiles: [],
      nodes,
    };
  }

  function createNewFlowDraft(tid, cfcId, dutyKey, displayName, partySize, localizedNames = null, skipConfirm = false) {
    if (!skipConfirm && !confirmDiscardDirtyFlow()) return;
    const doc = defaultFlowSkeleton(tid, cfcId, dutyKey, displayName, partySize);
    state.flow.currentMeta = localizedNames ? { territoryId: doc.territoryId, dutyKey: doc.dutyKey, localizedNames } : null;
    state.flow.doc = doc;
    state.flow.fileName = `${doc.territoryId}.flow.json`;
    state.flow.dirty = true;
    state.flow.isNewDraft = true;
    state.flow.selectedNodeId = doc.nodes[0].id;
    state.flow.zoneIdx = -1;
    state.flow.issues = [];
    state.flow.panX = 0;
    state.flow.panY = 0;
    state.flow.zoom = 1;
    syncUrlForDuty(doc);
    syncAllFlowViews(true);
    runFlowValidate();
  }

  async function selectFlow(dutyKey, territoryId = 0, skipConfirm = false) {
    if (!skipConfirm && !confirmDiscardDirtyFlow()) return;
    try {
      const query = territoryId > 0
        ? `territoryId=${encodeURIComponent(String(territoryId))}`
        : `dutyKey=${encodeURIComponent(dutyKey)}`;
      const data = await apiGet(`/api/flow?${query}`);
      let parsed = null;
      if (data.sourceText) {
        try {
          parsed = JSON.parse(data.sourceText);
        } catch {
          parsed = null;
        }
      }
      if (!parsed) {
        parsed = defaultFlowSkeleton(data.territoryId, data.contentFinderConditionId, data.dutyKey, data.displayName, data.partySize);
      }
      if (!Array.isArray(parsed.nodes)) parsed.nodes = [];
      if (!Array.isArray(parsed.roleProfiles)) parsed.roleProfiles = [];

      state.flow.currentMeta = data;
      state.flow.doc = parsed;
      state.flow.fileName = data.fileName || `${parsed.territoryId}.flow.json`;
      state.flow.dirty = false;
      state.flow.isNewDraft = false;
      state.flow.selectedNodeId = parsed.nodes[0]?.id || null;
      state.flow.zoneIdx = -1;
      state.flow.issues = data.validationIssues || [];
      state.flow.panX = 0;
      state.flow.panY = 0;
      state.flow.zoom = 1;

      syncUrlForDuty(parsed);
      syncAllFlowViews(true);
      $('flow-code-editor').value = data.sourceText || JSON.stringify(parsed, null, 2);
      renderFlowDiagnostics(state.flow.issues, data.validationIsValid !== false);
    } catch (err) {
      showToast(`Flow load failed: ${err.message}`, 'error');
    }
  }

  function updateFlowHeaderAndDirty() {
    const doc = state.flow.doc;
    const dot = document.querySelector('#flow-duty-bar .duty-bar-dot');
    if (!doc) {
      $('flow-stage-title').textContent = I18N[currentLang]['flow.selectPrompt'];
      $('flow-stage-subtitle').textContent = '';
      $('flow-meta-pills').innerHTML = '';
      $('flow-file-label').textContent = '-';
      $('flow-dirty-badge').classList.add('hidden');
      if (dot) dot.classList.remove('draft');
      return;
    }
    const nodes = doc.nodes || [];
    const dutyDescriptor = {
      dutyKey: doc.dutyKey,
      territoryId: doc.territoryId,
      displayName: doc.displayName,
      localizedNames: getLocalizedNamesForDuty(doc.dutyKey, doc.territoryId),
    };
    const primaryName = resolveDutyPrimaryName(dutyDescriptor);
    const subtitle = resolveDutySecondarySubtitle(dutyDescriptor, primaryName);
    $('flow-stage-title').textContent = primaryName;
    $('flow-stage-subtitle').textContent = subtitle;
    if (dot) dot.classList.toggle('draft', state.flow.isNewDraft || state.flow.dirty);

    const statusText = state.flow.isNewDraft
      ? I18N[currentLang]['flow.statusDraft']
      : (state.flow.dirty ? I18N[currentLang]['flow.statusUnsaved'] : I18N[currentLang]['flow.statusSaved']);
    const statusClass = state.flow.isNewDraft || state.flow.dirty ? 'badge dirty' : 'meta-pill';

    $('flow-meta-pills').innerHTML = `
      <span class="meta-pill">T:${doc.territoryId}</span>
      <span class="meta-pill">CFC:${doc.contentFinderConditionId || 0}</span>
      <span class="meta-pill">Lv.${doc.minLevel ?? 1}</span>
      <span class="meta-pill">${nodes.length} ${getBaseLangCode(currentLang) === 'zh' ? '步' : 'Steps'}</span>
      <span class="${statusClass}">${escapeHtml(statusText)}</span>
      ${doc.supportsTrust ? '<span class="meta-pill">Trust</span>' : ''}
      ${doc.supportsDutySupport ? '<span class="meta-pill">DutySupport</span>' : ''}`;
    $('flow-file-label').textContent = `flows/${doc.territoryId}.flow.json`;
    const badge = $('flow-dirty-badge');
    badge.classList.toggle('hidden', !state.flow.dirty);
    badge.classList.add('dirty');
    badge.textContent = state.flow.isNewDraft
      ? I18N[currentLang]['flow.statusDraft']
      : I18N[currentLang]['flow.statusUnsaved'];
  }

  function renderZoneBar() {
    const pills = $('flow-floor-pills');
    if (!pills) return;
    const nodes = state.flow.doc?.nodes || [];
    state.flow.zones = segmentFlowZones(nodes);
    if (state.flow.zoneIdx >= state.flow.zones.length) state.flow.zoneIdx = -1;

    pills.innerHTML = '';
    const allBtn = document.createElement('button');
    allBtn.className = `pill ${state.flow.zoneIdx === -1 ? 'active' : ''}`;
    allBtn.textContent = `${I18N[currentLang]['flow.allZones']} (${nodes.length})`;
    allBtn.addEventListener('click', () => selectZone(-1));
    pills.appendChild(allBtn);

    state.flow.zones.forEach((z, idx) => {
      const btn = document.createElement('button');
      btn.className = `pill ${state.flow.zoneIdx === idx ? 'active' : ''}`;
      btn.textContent = `${formatZoneTitle(z, nodes)} (${z.nodes.length})`;
      btn.addEventListener('click', () => selectZone(idx));
      pills.appendChild(btn);
    });

    const summaryEl = $('flow-zone-summary');
    if (summaryEl) {
      if (state.flow.zoneIdx >= 0 && state.flow.zones[state.flow.zoneIdx]) {
        const z = state.flow.zones[state.flow.zoneIdx];
        summaryEl.textContent = `${formatZoneTitle(z, nodes)} (${z.nodes.length})`;
      } else {
        summaryEl.textContent = I18N[currentLang]['flow.canvasTitle'];
      }
    }
  }

  function renderFlowStepList() {
    const list = $('flow-step-list');
    const countEl = $('flow-step-count');
    if (!list) return;
    const nodes = state.flow.doc?.nodes || [];
    if (countEl) countEl.textContent = String(nodes.length);
    list.innerHTML = '';

    if (nodes.length === 0) {
      list.innerHTML = `<div class="muted-box" style="padding:12px">${escapeHtml(I18N[currentLang]['flow.selectPrompt'])}</div>`;
      return;
    }

    const displayNames = buildDisplayNameMap(nodes, currentLang);
    const issueMap = buildIssueSeverityMap(state.flow.issues);
    const zones = state.flow.zones.length > 0 ? state.flow.zones : segmentFlowZones(nodes);

    zones.forEach((zone, zIdx) => {
      if (zones.length > 1 || zone.nodes.length > 0) {
        const header = document.createElement('div');
        header.className = `step-zone-group-header ${state.flow.zoneIdx === zIdx ? 'active' : ''}`;
        header.innerHTML = `<span>${escapeHtml(formatZoneTitle(zone, nodes))}</span><span>${zone.nodes.length}</span>`;
        header.addEventListener('click', () => {
          selectZone(state.flow.zoneIdx === zIdx ? -1 : zIdx);
        });
        list.appendChild(header);
      }

      zone.nodeIndices.forEach(idx => {
        const n = nodes[idx];
        const color = NODE_KIND_COLORS[n.kind] || '#94a3b8';
        const isSel = n.id === state.flow.selectedNodeId;
        const sev = issueMap.get(n.id);
        const displayName = displayNames.get(n.id) || n.id;

        const row = document.createElement('div');
        row.className = `step-row ${isSel ? 'active' : ''}`;
        row.innerHTML = `
          <span class="step-idx-pill" style="background:${color}">${idx + 1}</span>
          <div class="step-row-body">
            <div class="step-row-name" title="${escapeHtml(displayName)}">${escapeHtml(displayName)}</div>
            <div class="step-row-meta">
              <span>${escapeHtml(n.kind)} · ${escapeHtml(n.id)}</span>
              ${sev ? `<span class="step-issue-dot ${sev === 'Error' ? 'error' : 'warning'}" title="${escapeHtml(sev)}"></span>` : ''}
            </div>
          </div>`;
        row.addEventListener('click', () => {
          state.flow.selectedNodeId = n.id;
          if (state.flow.zoneIdx !== -1 && state.flow.zoneIdx !== zIdx) {
            state.flow.zoneIdx = zIdx;
            state.flow.panX = 0;
            state.flow.panY = 0;
            state.flow.zoom = 1;
            renderZoneBar();
          }
          switchFlowInspectorTab('node');
          renderFlowStepList();
          renderFlowNodeForm();
          centerCameraOnNode(n.id);
        });
        list.appendChild(row);
      });
    });
  }

  function syncJsonFromDoc() {
    if (!state.flow.doc) return;
    $('flow-code-editor').value = JSON.stringify(state.flow.doc, null, 2);
  }

  function syncAllFlowViews(syncJson = true) {
    updateFlowHeaderAndDirty();
    renderZoneBar();
    renderFlowStepList();
    renderFlowRoleTable(state.flow.doc?.roleProfiles || []);
    renderFlowNodeForm();
    renderFlowDocForm();
    if (syncJson) syncJsonFromDoc();
    redrawFlowCanvas();
  }

  function markFlowDirty(refreshForms = false, syncJson = true) {
    state.flow.dirty = true;
    updateFlowHeaderAndDirty();
    renderZoneBar();
    renderFlowStepList();
    if (syncJson) syncJsonFromDoc();
    if (refreshForms) {
      renderFlowNodeForm();
      renderFlowDocForm();
    }
    redrawFlowCanvas();
  }

  function renderFlowRoleTable(profiles) {
    const tbody = $('flow-role-table').querySelector('tbody');
    tbody.innerHTML = '';
    if (!profiles || profiles.length === 0) {
      tbody.innerHTML = '<tr><td colspan="8" class="muted-box">Using default role profiles</td></tr>';
      return;
    }
    profiles.forEach(p => {
      const tr = document.createElement('tr');
      tr.innerHTML = `
        <td><strong>${escapeHtml(p.role)}</strong></td>
        <td>${escapeHtml(p.pullPolicy || '')}</td>
        <td>${p.maxHealerDistanceYalms ?? '-'}y</td>
        <td>${p.followOffsetFromTankYalms ?? '-'}y</td>
        <td>${p.dragAggroToTank ? 'Yes' : 'No'}</td>
        <td>${p.engageDistanceYalms ?? '-'}y</td>
        <td>${p.waitForHealerMpRatio != null ? `${Math.round(p.waitForHealerMpRatio * 100)}%` : '-'}</td>
        <td>${p.useSprintBetweenPulls ? 'Yes' : 'No'}</td>`;
      tbody.appendChild(tr);
    });
  }

  function buildIssueSeverityMap(issues) {
    const map = new Map();
    (issues || []).forEach(it => {
      if (!it.nodeId) return;
      const cur = map.get(it.nodeId);
      if (it.severity === 'Error' || !cur) map.set(it.nodeId, it.severity);
    });
    return map;
  }

  function redrawFlowCanvas(lockedTransform = null) {
    const nodes = state.flow.doc?.nodes || [];
    const displayNameById = buildDisplayNameMap(nodes, currentLang);
    const res = window.TrustCanvas.renderFlowCanvas($('flow-canvas'), state.flow.doc, {
      mode: state.flow.viewMode,
      selectedNodeId: state.flow.selectedNodeId,
      panX: state.flow.panX,
      panY: state.flow.panY,
      zoom: state.flow.zoom,
      zones: state.flow.zones,
      activeZoneIdx: state.flow.zoneIdx,
      displayNameById,
      zoneLabelPrefix: I18N[currentLang]['flow.zonePrefix'],
      issueSeverityByNode: buildIssueSeverityMap(state.flow.issues),
      lockedTransform,
    });
    state.flow.hitBoxes = res.hitBoxes || [];
    state.flow.wpHitBoxes = res.wpHitBoxes || [];
    state.flow.zoneJumpHitBoxes = res.zoneJumpHitBoxes || [];
    if (!lockedTransform) state.flow.lastTransform = res.transform;
  }

  function getSelectedNode() {
    const nodes = state.flow.doc?.nodes || [];
    const idx = nodes.findIndex(n => n.id === state.flow.selectedNodeId);
    return idx >= 0 ? { node: nodes[idx], index: idx } : { node: null, index: -1 };
  }

  function renderSelectOptions(values, selected) {
    return values.map(v => `<option value="${escapeHtml(v)}" ${String(v) === String(selected ?? '') ? 'selected' : ''}>${escapeHtml(v || '(default)')}</option>`).join('');
  }

  function renderFlowDocForm() {
    const box = $('flow-doc-form');
    const doc = state.flow.doc;
    if (!doc) {
      box.innerHTML = '';
      return;
    }
    box.className = 'flow-form-scroll';
    box.innerHTML = `
      <div class="form-grid-2">
        <div class="form-row"><label>territoryId</label><input data-doc="territoryId" type="number" min="1" value="${Number(doc.territoryId || 0)}" /></div>
        <div class="form-row"><label>cfcId</label><input data-doc="contentFinderConditionId" type="number" min="0" value="${Number(doc.contentFinderConditionId || 0)}" /></div>
      </div>
      <div class="form-row"><label>dutyKey</label><input data-doc="dutyKey" type="text" value="${escapeHtml(doc.dutyKey || '')}" /></div>
      <div class="form-row"><label>displayName</label><input data-doc="displayName" type="text" value="${escapeHtml(doc.displayName || '')}" /></div>
      <div class="form-grid-2">
        <div class="form-row"><label>minLevel</label><input data-doc="minLevel" type="number" min="1" max="100" value="${Number(doc.minLevel ?? 1)}" /></div>
        <div class="form-row"><label>partySize</label><input data-doc="partySize" type="number" min="1" max="24" value="${Number(doc.partySize ?? 4)}" /></div>
      </div>
      <div class="form-section-title">Flags</div>
      <label class="check-row"><input data-doc-bool="supportsTrust" type="checkbox" ${doc.supportsTrust ? 'checked' : ''} /> supportsTrust</label>
      <label class="check-row"><input data-doc-bool="supportsDutySupport" type="checkbox" ${doc.supportsDutySupport ? 'checked' : ''} /> supportsDutySupport</label>
      <label class="check-row"><input data-doc-bool="supportsDutyFinder" type="checkbox" ${doc.supportsDutyFinder ? 'checked' : ''} /> supportsDutyFinder</label>
      <label class="check-row"><input data-doc-bool="allowZeroElevation" type="checkbox" ${doc.allowZeroElevation ? 'checked' : ''} /> allowZeroElevation (flat only)</label>
      <div class="form-row"><label>schemaVersion</label><input type="number" value="${Number(doc.schemaVersion ?? 1)}" disabled /></div>`;

    box.querySelectorAll('[data-doc]').forEach(el => {
      el.addEventListener('change', () => {
        const key = el.getAttribute('data-doc');
        doc[key] = el.type === 'number' ? Number(el.value) : el.value;
        markFlowDirty(false, true);
      });
    });
    box.querySelectorAll('[data-doc-bool]').forEach(el => {
      el.addEventListener('change', () => {
        doc[el.getAttribute('data-doc-bool')] = Boolean(el.checked);
        markFlowDirty(false, true);
      });
    });
  }

  function renderFlowNodeForm() {
    const box = $('flow-node-form');
    const { node, index } = getSelectedNode();
    if (!node) {
      box.className = 'flow-form-scroll muted-box';
      box.textContent = I18N[currentLang]['flow.nodePrompt'];
      return;
    }

    const pos = node.position || { x: 0, y: 0, z: 0 };
    const wps = Array.isArray(node.waypoints) ? node.waypoints : [];
    const ab = node.arenaBounds || { shape: 'Unbounded', center: { x: pos.x, y: pos.y, z: pos.z }, radius: 18, halfWidth: 18, halfDepth: 18, rotationRad: 0 };
    const dest = node.expectedDestination || null;

    let specificHtml = '';
    if (node.kind === 'PullAnchor') {
      specificHtml = `
        <div class="form-section-title">PullAnchor</div>
        <div class="form-grid-2">
          <div class="form-row"><label>clearRadiusYalms</label><input data-node-num="clearRadiusYalms" type="number" step="0.5" value="${node.clearRadiusYalms ?? 18}" /></div>
          <div class="form-row"><label>pullPolicy</label><select data-node-opt="pullPolicy">${renderSelectOptions(PULL_POLICIES, node.pullPolicy ?? '')}</select></div>
        </div>`;
    } else if (node.kind === 'Interactable') {
      specificHtml = `
        <div class="form-section-title">Interactable</div>
        <div class="form-grid-2">
          <div class="form-row"><label>interactableKind</label><select data-node="interactableKind">${renderSelectOptions(INTERACT_KINDS, node.interactableKind || 'Generic')}</select></div>
          <div class="form-row"><label>dataId</label><input data-node-num="dataId" type="number" min="0" value="${node.dataId ?? 0}" /></div>
        </div>
        <div class="form-grid-3">
          <div class="form-row"><label>searchRadius</label><input data-node-num="searchRadiusYalms" type="number" step="0.5" value="${node.searchRadiusYalms ?? 15}" /></div>
          <div class="form-row"><label>maxInteract</label><input data-node-num="maxInteractDistanceYalms" type="number" step="0.5" value="${node.maxInteractDistanceYalms ?? 3.5}" /></div>
          <div class="form-row"><label>timeoutSec</label><input data-node-num="interactTimeoutSec" type="number" step="1" value="${node.interactTimeoutSec ?? 15}" /></div>
        </div>
        <label class="check-row"><input data-node-bool="requiresYesNo" type="checkbox" ${node.requiresYesNo ? 'checked' : ''} /> requiresYesNo</label>
        <label class="check-row"><input data-node-bool="allowInCombat" type="checkbox" ${node.allowInCombat ? 'checked' : ''} /> allowInCombat</label>`;
    } else if (node.kind === 'BossArena') {
      const abc = ab.center || { x: pos.x, y: pos.y, z: pos.z };
      specificHtml = `
        <div class="form-section-title">BossArena</div>
        <div class="form-grid-2">
          <div class="form-row"><label>bossKey</label><input data-node-opt="bossKey" type="text" value="${escapeHtml(node.bossKey || '')}" /></div>
          <div class="form-row"><label>primaryBossDataId</label><input data-node-num="primaryBossDataId" type="number" min="0" value="${node.primaryBossDataId ?? 0}" /></div>
        </div>
        <div class="form-grid-2">
          <label class="check-row"><input data-node-bool="waitForParty" type="checkbox" ${node.waitForParty !== false ? 'checked' : ''} /> waitForParty</label>
          <div class="form-row"><label>gatherDist</label><input data-node-num="partyGatherDistanceYalms" type="number" step="0.5" value="${node.partyGatherDistanceYalms ?? 18}" /></div>
        </div>
        <div class="form-section-title">ArenaBounds</div>
        <div class="form-row"><label>shape</label><select id="ab-shape">${renderSelectOptions(ARENA_SHAPES, ab.shape || 'Unbounded')}</select></div>
        <div class="form-grid-3">
          <div class="form-row"><label>cx</label><input id="ab-cx" type="number" step="0.5" value="${abc.x ?? 0}" /></div>
          <div class="form-row"><label>cy</label><input id="ab-cy" type="number" step="0.5" value="${abc.y ?? 0}" /></div>
          <div class="form-row"><label>cz</label><input id="ab-cz" type="number" step="0.5" value="${abc.z ?? 0}" /></div>
        </div>
        <div class="form-grid-3">
          <div class="form-row"><label>radius</label><input id="ab-r" type="number" step="0.5" value="${ab.radius ?? 18}" /></div>
          <div class="form-row"><label>halfW</label><input id="ab-hw" type="number" step="0.5" value="${ab.halfWidth ?? 18}" /></div>
          <div class="form-row"><label>halfD</label><input id="ab-hd" type="number" step="0.5" value="${ab.halfDepth ?? 18}" /></div>
        </div>
        <div class="form-row"><label>rotationRad</label><input id="ab-rot" type="number" step="0.05" value="${ab.rotationRad ?? 0}" /></div>`;
    } else if (node.kind === 'Shortcut' || node.kind === 'Transition') {
      specificHtml = `
        <div class="form-section-title">${escapeHtml(node.kind)}</div>
        <div class="form-grid-3">
          <div class="form-row"><label>dataId</label><input data-node-num="dataId" type="number" min="0" value="${node.dataId ?? 0}" /></div>
          <div class="form-row"><label>minDisp</label><input data-node-num="transitionMinDisplacementYalms" type="number" step="0.5" value="${node.transitionMinDisplacementYalms ?? 12}" /></div>
          <div class="form-row"><label>timeoutSec</label><input data-node-num="transitionTimeoutSec" type="number" step="1" value="${node.transitionTimeoutSec ?? 20}" /></div>
        </div>
        <label class="check-row"><input data-node-bool="useReturnSpell" type="checkbox" ${node.useReturnSpell ? 'checked' : ''} /> useReturnSpell</label>
        <div class="form-section-title">ExpectedDestination ${dest ? '' : '(none)'}</div>
        <div class="form-grid-3">
          <div class="form-row"><label>dest X</label><input id="dest-x" type="number" step="0.5" value="${dest ? dest.x : ''}" placeholder="-" /></div>
          <div class="form-row"><label>dest Y</label><input id="dest-y" type="number" step="0.5" value="${dest ? dest.y : ''}" placeholder="-" /></div>
          <div class="form-row"><label>dest Z</label><input id="dest-z" type="number" step="0.5" value="${dest ? dest.z : ''}" placeholder="-" /></div>
        </div>
        <div class="btn-row">
          <button id="btn-dest-clear" class="xs ghost">Clear Dest</button>
          <button id="btn-dest-next" class="xs">Set From Next Node</button>
        </div>`;
    } else if (node.kind === 'Wait') {
      specificHtml = `
        <div class="form-section-title">Wait</div>
        <div class="form-row"><label>waitCondition</label><select data-node="waitCondition">${renderSelectOptions(WAIT_CONDITIONS, node.waitCondition || 'None')}</select></div>
        <div class="form-grid-3">
          <div class="form-row"><label>threshold</label><input data-node-num="waitThreshold" type="number" step="0.05" value="${node.waitThreshold ?? 0}" /></div>
          <div class="form-row"><label>timeoutSec</label><input data-node-num="waitTimeoutSec" type="number" step="1" value="${node.waitTimeoutSec ?? 12}" /></div>
          <div class="form-row"><label>gatherDist</label><input data-node-num="partyGatherDistanceYalms" type="number" step="0.5" value="${node.partyGatherDistanceYalms ?? 18}" /></div>
        </div>`;
    }

    const wpHtml = wps.length === 0
      ? '<div class="muted-box" style="font-size:10px">No waypoints</div>'
      : wps.map((wp, wi) => `
          <div class="wp-row">
            <span class="wp-idx">w${wi + 1}</span>
            <input data-wp-i="${wi}" data-wp-c="x" type="number" step="0.5" value="${wp.x}" />
            <input data-wp-i="${wi}" data-wp-c="y" type="number" step="0.5" value="${wp.y}" />
            <input data-wp-i="${wi}" data-wp-c="z" type="number" step="0.5" value="${wp.z}" />
            <button data-wp-del="${wi}" class="xs danger-ghost" style="padding:2px">x</button>
          </div>`).join('');

    const allNodes = state.flow.doc?.nodes || [];
    const autoLabels = computeAutoLabels(allNodes, currentLang);
    const autoForThis = autoLabels[index] || node.id;
    const displayNameMap = buildDisplayNameMap(allNodes, currentLang);
    const displayName = displayNameMap.get(node.id) || autoForThis;
    const ownerZone = state.flow.zones.find(z => z.nodeIndices.includes(index));
    const zoneTag = ownerZone ? formatZoneTitle(ownerZone, allNodes) : '';

    box.className = 'flow-form-scroll';
    box.innerHTML = `
      <div class="node-banner">
        <span class="node-banner-title">#${index + 1} ${escapeHtml(displayName)}</span>
        ${zoneTag ? `<span class="meta-pill">${escapeHtml(zoneTag)}</span>` : ''}
      </div>
      <div class="form-row">
        <label>${escapeHtml(I18N[currentLang]['flow.labelField'])}</label>
        <div class="label-input-row">
          <input id="nf-label" data-node-opt="label" type="text" value="${escapeHtml(node.label || '')}" placeholder="${escapeHtml(autoForThis)}" />
          <button id="btn-nf-autolabel" class="xs" type="button" title="${escapeHtml(autoForThis)}">↻ ${escapeHtml(I18N[currentLang]['flow.autoNameSingle'])}</button>
        </div>
      </div>
      <div class="form-grid-2">
        <div class="form-row"><label>id (technical)</label><input id="nf-id" type="text" value="${escapeHtml(node.id)}" /></div>
        <div class="form-row"><label>kind</label><select id="nf-kind">${renderSelectOptions(NODE_KINDS, node.kind)}</select></div>
      </div>
      <div class="form-row"><label>nextNodeId</label><input data-node-opt="nextNodeId" type="text" value="${escapeHtml(node.nextNodeId || '')}" placeholder="(auto next)" /></div>
      <div class="form-section-title">Position (X, Y, Z)</div>
      <div class="form-grid-3">
        <div class="form-row"><label>X</label><input id="nf-px" type="number" step="0.5" value="${pos.x}" /></div>
        <div class="form-row"><label>Y</label><input id="nf-py" type="number" step="0.5" value="${pos.y}" /></div>
        <div class="form-row"><label>Z</label><input id="nf-pz" type="number" step="0.5" value="${pos.z}" /></div>
      </div>
      <div class="form-row"><label>toleranceYalms</label><input data-node-num="toleranceYalms" type="number" step="0.25" min="0.1" value="${node.toleranceYalms ?? 2.5}" /></div>
      ${specificHtml}
      <div class="form-section-title">Waypoints (${wps.length})</div>
      ${wpHtml}`;

    $('btn-nf-autolabel').addEventListener('click', () => {
      if (isCutsceneSentinel(node.label)) {
        showToast('Preserved cutscene_transition sentinel.', 'info');
        return;
      }
      node.label = autoForThis;
      markFlowDirty(true, true);
    });

    $('nf-id').addEventListener('change', e => {
      const oldId = node.id;
      const newId = e.target.value.trim();
      if (!newId) { e.target.value = oldId; return; }
      node.id = newId;
      state.flow.selectedNodeId = newId;
      (state.flow.doc.nodes || []).forEach(other => {
        if (other.nextNodeId === oldId) other.nextNodeId = newId;
      });
      markFlowDirty(false, true);
    });
    $('nf-kind').addEventListener('change', e => {
      node.kind = e.target.value;
      markFlowDirty(true, true);
    });
    ['x', 'y', 'z'].forEach(axis => {
      $(`nf-p${axis}`).addEventListener('change', e => {
        node.position = node.position || { x: 0, y: 0, z: 0 };
        node.position[axis] = round3(e.target.value);
        markFlowDirty(false, true);
      });
    });

    box.querySelectorAll('[data-node]').forEach(el => {
      el.addEventListener('change', () => {
        node[el.getAttribute('data-node')] = el.value;
        markFlowDirty(false, true);
      });
    });
    box.querySelectorAll('[data-node-opt]').forEach(el => {
      el.addEventListener('change', () => {
        const key = el.getAttribute('data-node-opt');
        const val = el.value.trim();
        if (val) node[key] = val;
        else delete node[key];
        markFlowDirty(false, true);
      });
    });
    box.querySelectorAll('[data-node-num]').forEach(el => {
      el.addEventListener('change', () => {
        node[el.getAttribute('data-node-num')] = Number(el.value) || 0;
        markFlowDirty(false, true);
      });
    });
    box.querySelectorAll('[data-node-bool]').forEach(el => {
      el.addEventListener('change', () => {
        node[el.getAttribute('data-node-bool')] = Boolean(el.checked);
        markFlowDirty(false, true);
      });
    });

    // ArenaBounds bindings
    if ($('ab-shape')) {
      const updateAb = () => {
        node.arenaBounds = {
          shape: $('ab-shape').value,
          center: { x: round3($('ab-cx').value), y: round3($('ab-cy').value), z: round3($('ab-cz').value) },
          radius: Number($('ab-r').value) || 0,
          halfWidth: Number($('ab-hw').value) || 0,
          halfDepth: Number($('ab-hd').value) || 0,
          rotationRad: Number($('ab-rot').value) || 0,
          vertices: node.arenaBounds?.vertices || [],
        };
        markFlowDirty(false, true);
      };
      ['ab-shape', 'ab-cx', 'ab-cy', 'ab-cz', 'ab-r', 'ab-hw', 'ab-hd', 'ab-rot'].forEach(id => {
        $(id).addEventListener('change', updateAb);
      });
    }

    // ExpectedDestination bindings
    if ($('dest-x')) {
      const updateDest = () => {
        const xs = $('dest-x').value, ys = $('dest-y').value, zs = $('dest-z').value;
        if (xs === '' && ys === '' && zs === '') delete node.expectedDestination;
        else node.expectedDestination = { x: round3(xs), y: round3(ys), z: round3(zs) };
        markFlowDirty(false, true);
      };
      ['dest-x', 'dest-y', 'dest-z'].forEach(id => $(id).addEventListener('change', updateDest));
      $('btn-dest-clear').addEventListener('click', () => {
        delete node.expectedDestination;
        markFlowDirty(true, true);
      });
      $('btn-dest-next').addEventListener('click', () => {
        const nextNode = state.flow.doc.nodes[index + 1];
        if (!nextNode?.position) return;
        node.expectedDestination = { x: nextNode.position.x, y: nextNode.position.y, z: nextNode.position.z };
        markFlowDirty(true, true);
      });
    }

    // Waypoint bindings
    box.querySelectorAll('[data-wp-i]').forEach(el => {
      el.addEventListener('change', () => {
        const wi = Number(el.getAttribute('data-wp-i'));
        const axis = el.getAttribute('data-wp-c');
        if (node.waypoints && node.waypoints[wi]) {
          node.waypoints[wi][axis] = round3(el.value);
          markFlowDirty(false, true);
        }
      });
    });
    box.querySelectorAll('[data-wp-del]').forEach(el => {
      el.addEventListener('click', () => {
        const wi = Number(el.getAttribute('data-wp-del'));
        node.waypoints.splice(wi, 1);
        markFlowDirty(true, true);
      });
    });
  }

  function makeUniqueNodeId(base) {
    const used = new Set((state.flow.doc?.nodes || []).map(n => n.id));
    if (!used.has(base)) return base;
    let n = 2;
    while (used.has(`${base}_${n}`)) n++;
    return `${base}_${n}`;
  }

  function insertNodeAfterSelection(posX = null, posZ = null) {
    if (!state.flow.doc) return;
    const nodes = state.flow.doc.nodes;
    let { node: anchor, index } = getSelectedNode();

    // If filtered to a specific zone and selected node is outside it, anchor at that zone's last node.
    const activeZone = state.flow.zoneIdx >= 0 ? state.flow.zones[state.flow.zoneIdx] : null;
    if (activeZone && (!anchor || !activeZone.nodeIndices.includes(index))) {
      index = activeZone.endNodeIdx;
      anchor = nodes[index] || null;
    }

    const baseY = anchor?.position?.y ?? 0.5;
    const px = posX != null ? round3(posX) : round3((anchor?.position?.x ?? 0) + 10);
    const pz = posZ != null ? round3(posZ) : round3(anchor?.position?.z ?? 0);
    const newNode = {
      id: makeUniqueNodeId(`node_${nodes.length + 1}`),
      kind: 'PullAnchor',
      position: { x: px, y: baseY, z: pz },
      toleranceYalms: 2.5,
      clearRadiusYalms: 18,
      waypoints: [],
    };
    const at = index >= 0 ? index + 1 : nodes.length;
    nodes.splice(at, 0, newNode);
    const auto = computeAutoLabels(nodes, currentLang);
    newNode.label = auto[at];
    state.flow.selectedNodeId = newNode.id;
    markFlowDirty(true, true);
  }

  function centerCameraOnNode(nodeId) {
    const doc = state.flow.doc;
    if (!doc || state.flow.viewMode !== 'map') return;
    const nodes = doc.nodes || [];
    const idx = nodes.findIndex(n => n.id === nodeId);
    if (idx < 0) return;
    const node = nodes[idx];
    if (!node?.position) return;

    // Ensure target node is in current zone view if filtered
    if (state.flow.zoneIdx >= 0) {
      const zIdx = state.flow.zones.findIndex(z => z.nodeIndices.includes(idx));
      if (zIdx >= 0 && zIdx !== state.flow.zoneIdx) {
        state.flow.zoneIdx = zIdx;
        state.flow.panX = 0;
        state.flow.panY = 0;
        state.flow.zoom = 1;
        renderZoneBar();
        renderFlowStepList();
        redrawFlowCanvas();
        return;
      }
    }

    const canvas = $('flow-canvas');
    const rect = canvas.getBoundingClientRect();
    const tr = state.flow.lastTransform;
    if (!tr) return;
    state.flow.panX = (rect.width * 0.5) - (rect.width * 0.5 + (node.position.x - tr.cx) * tr.scale);
    state.flow.panY = (rect.height * 0.5) - (rect.height * 0.5 + (node.position.z - tr.cz) * tr.scale);
    redrawFlowCanvas();
  }

  function renderFlowDiagnostics(issues, isValid) {
    const panel = $('flow-diag-panel');
    panel.classList.remove('hidden');
    state.flow.issues = issues || [];
    const errors = state.flow.issues.filter(i => i.severity === 'Error').length;
    const warnings = state.flow.issues.length - errors;

    if (isValid && state.flow.issues.length === 0) {
      panel.innerHTML = '<div class="diag-item ok">OK · 0 errors, 0 warnings</div>';
      redrawFlowCanvas();
      return;
    }

    const summary = isValid
      ? `<div class="diag-item ok">VALID · 0 errors, ${warnings} warning(s)</div>`
      : `<div class="diag-item error">INVALID · ${errors} error(s), ${warnings} warning(s)</div>`;
    const items = state.flow.issues.map(it => {
      const cls = it.severity === 'Warning' ? 'warning' : 'error';
      const nodeTag = it.nodeId ? `[${escapeHtml(it.nodeId)}] ` : '';
      return `<div class="diag-item ${cls}" data-issue-node="${escapeHtml(it.nodeId || '')}"><strong>${escapeHtml(it.code)}</strong> ${nodeTag}${escapeHtml(it.message)}</div>`;
    }).join('');
    panel.innerHTML = summary + items;
    panel.querySelectorAll('[data-issue-node]').forEach(el => {
      el.addEventListener('click', () => {
        const nid = el.getAttribute('data-issue-node');
        if (!nid) return;
        state.flow.selectedNodeId = nid;
        switchFlowInspectorTab('node');
        renderFlowNodeForm();
        centerCameraOnNode(nid);
      });
    });
    redrawFlowCanvas();
  }

  function switchFlowInspectorTab(ftab) {
    state.flow.inspectorTab = ftab;
    $('flow-inspector-tabs').querySelectorAll('.pill').forEach(p => {
      p.classList.toggle('active', p.getAttribute('data-ftab') === ftab);
    });
    $('flow-pane-node').classList.toggle('hidden', ftab !== 'node');
    $('flow-pane-doc').classList.toggle('hidden', ftab !== 'doc');
    $('flow-pane-json').classList.toggle('hidden', ftab !== 'json');
  }

  async function runFlowValidate() {
    if (!state.flow.doc) return;
    const text = $('flow-code-editor').value;
    const { ok, data } = await apiWrite('POST', '/api/flow/validate', { sourceText: text });
    if (!ok) {
      showToast(data.error || 'Validate failed', 'error');
      return;
    }
    renderFlowDiagnostics(data.issues || [], Boolean(data.isValid));
  }

  async function saveFlowDocument() {
    if (!state.flow.doc) return;
    const text = $('flow-code-editor').value;
    const expectedTid = state.flow.isNewDraft ? 0 : (state.flow.currentMeta?.territoryId || state.flow.doc.territoryId || 0);
    const { ok, data } = await apiWrite('POST', '/api/flow/save', {
      territoryId: expectedTid || null,
      sourceText: text,
    });
    renderFlowDiagnostics(data.issues || [], Boolean(data.isValid));
    if (!ok) {
      showToast(data.error || 'Save rejected by validator', 'error');
      return;
    }
    state.flow.dirty = false;
    state.flow.isNewDraft = false;
    showToast(`Saved ${data.fileName}`, 'success');
    await loadIndex(false);
    await selectFlow(data.dutyKey, data.territoryId, true);
  }

  async function revertFlowDocument() {
    if (!state.flow.doc) return;
    if (state.flow.isNewDraft) {
      createNewFlowDraft(
        state.flow.doc.territoryId,
        state.flow.doc.contentFinderConditionId,
        state.flow.doc.dutyKey,
        state.flow.doc.displayName,
        state.flow.doc.partySize,
        state.flow.currentMeta?.localizedNames || null,
        true
      );
      return;
    }
    await selectFlow(state.flow.doc.dutyKey, state.flow.doc.territoryId, true);
    showToast('Reloaded flow from disk.', 'info');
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
      state.enc.optionOverrides = {};

      $('enc-stage-title').textContent = `${data.moduleKey} (${data.category})`;
      $('enc-meta-pills').innerHTML = `
        <span class="meta-pill">T:${data.territoryId}</span>
        <span class="meta-pill">DataId:${data.primaryDataId}</span>
        <span class="meta-pill">${data.states.length} States</span>
        <span class="meta-pill">${data.compileElapsedMs} ms</span>`;
      $('enc-override-badge').classList.toggle('hidden', !data.hasOverride);
      $('enc-override-badge').classList.add('override');
      $('enc-diag-panel').classList.add('hidden');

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
    oBox.querySelectorAll('select[data-opt]').forEach(sel => {
      const key = sel.getAttribute('data-opt');
      if (key && sel.value) state.enc.optionOverrides[key] = sel.value;
      sel.addEventListener('change', () => {
        if (key) state.enc.optionOverrides[key] = sel.value;
      });
    });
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
      inputContent: state.replay.rawText,
      stepMs: 50,
      captureFrameTrace: true,
    };
    try {
      const { ok, data } = await apiWrite('POST', '/api/replay', body);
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
      btn.addEventListener('click', () => switchTab(btn.getAttribute('data-tab')));
    });
    window.addEventListener('hashchange', applyUrlNavigation);

    $('btn-lang').addEventListener('click', () => {
      currentLang = currentLang === 'zh-CN' ? 'en' : 'zh-CN';
      applyI18n();
    });
    $('btn-reload-index').addEventListener('click', () => loadIndex(true));

    // Single-duty selector bar & multi-language Duty Picker modal
    $('btn-duty-picker').addEventListener('click', openDutyPicker);
    $('btn-duty-bar-title').addEventListener('click', openDutyPicker);
    $('btn-picker-close').addEventListener('click', closeDutyPicker);
    $('duty-picker-modal').addEventListener('click', e => {
      if (e.target === $('duty-picker-modal')) closeDutyPicker();
    });
    $('picker-search').addEventListener('input', renderDutyPickerList);
    $('picker-filter-tabs').querySelectorAll('.pill').forEach(btn => {
      btn.addEventListener('click', () => {
        state.picker.filter = btn.getAttribute('data-pfilter') || 'withFlow';
        $('picker-filter-tabs').querySelectorAll('.pill').forEach(p => p.classList.toggle('active', p === btn));
        renderDutyPickerList();
      });
    });
    $('btn-picker-custom-create').addEventListener('click', () => {
      const tid = Number($('picker-custom-tid').value || 0);
      const key = ($('picker-custom-key').value || '').trim() || (tid > 0 ? `duty_${tid}` : '');
      if (!tid || tid <= 0 || !key) {
        showToast('Provide a valid TerritoryId (>0) and dutyKey.', 'error');
        return;
      }
      if (!confirmDiscardDirtyFlow()) return;
      closeDutyPicker();
      createNewFlowDraft(tid, 0, key, key, 4, null, true);
    });

    // Global shortcuts: Ctrl+K opens duty picker; Escape closes overlays
    window.addEventListener('keydown', e => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        if (state.activeTab !== 'flow') switchTab('flow');
        if (state.picker.open) closeDutyPicker();
        else openDutyPicker();
      } else if (e.key === 'Escape') {
        if (state.picker.open) closeDutyPicker();
        $('flow-autoname-menu')?.classList.add('hidden');
      }
    });

    // Collapsible Step List sidebar
    $('btn-toggle-steps').addEventListener('click', () => {
      state.flow.stepsCollapsed = !state.flow.stepsCollapsed;
      $('flow-workspace').classList.toggle('steps-collapsed', state.flow.stepsCollapsed);
      $('btn-toggle-steps').classList.toggle('active-toggle', !state.flow.stepsCollapsed);
      requestAnimationFrame(() => redrawFlowCanvas());
    });
    $('btn-toggle-steps').classList.add('active-toggle');
    $('btn-step-add').addEventListener('click', () => insertNodeAfterSelection());

    // Auto-Name Steps popover menu
    const autoMenu = $('flow-autoname-menu');
    $('btn-flow-autoname').addEventListener('click', e => {
      e.stopPropagation();
      autoMenu.classList.toggle('hidden');
    });
    $('btn-autoname-fill').addEventListener('click', () => {
      autoMenu.classList.add('hidden');
      applyAutoNamesToDoc(false);
    });
    $('btn-autoname-all').addEventListener('click', () => {
      autoMenu.classList.add('hidden');
      applyAutoNamesToDoc(true);
    });
    document.addEventListener('click', e => {
      if (!autoMenu.classList.contains('hidden') && !e.target.closest('.autoname-wrap')) {
        autoMenu.classList.add('hidden');
      }
    });

    // Flow toolbar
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
    $('btn-flow-add-mode').addEventListener('click', () => {
      state.flow.addMode = !state.flow.addMode;
      $('btn-flow-add-mode').classList.toggle('active-toggle', state.flow.addMode);
      $('flow-canvas').classList.toggle('mode-add', state.flow.addMode);
      $('flow-canvas-hint').textContent = state.flow.addMode
        ? I18N[currentLang]['flow.addHint']
        : I18N[currentLang]['flow.dragHint'];
    });

    // Interactive Flow Canvas (drag node/waypoint to edit (X,Z) preserving Y; pan background; click-to-add; zone jump pills)
    const flowCanvas = $('flow-canvas');
    let pointerDown = false;
    let dragMode = null; // 'pan' | 'node' | 'wp'
    let dragTarget = null;
    let dragStartX = 0, dragStartY = 0;
    let moved = false;
    let lockedTr = null;

    flowCanvas.addEventListener('mousedown', e => {
      if (e.button !== 0) return;
      const rect = flowCanvas.getBoundingClientRect();
      const sx = e.clientX - rect.left;
      const sy = e.clientY - rect.top;

      // Do not start drag if clicking a cross-zone jump connector pill
      const zJump = (state.flow.zoneJumpHitBoxes || []).find(b =>
        sx >= b.x && sx <= b.x + b.w && sy >= b.y && sy <= b.y + b.h
      );
      if (zJump) return;

      pointerDown = true;
      moved = false;
      dragStartX = e.clientX;
      dragStartY = e.clientY;
      dragMode = 'pan';
      dragTarget = null;
      lockedTr = null;

      if (state.flow.viewMode === 'map' && !state.flow.addMode && state.flow.doc) {
        const wpHit = state.flow.wpHitBoxes.find(b => Math.hypot(b.x - sx, b.y - sy) <= b.r);
        if (wpHit) {
          dragMode = 'wp';
          dragTarget = wpHit;
          lockedTr = state.flow.lastTransform;
          state.flow.selectedNodeId = wpHit.nodeId;
          flowCanvas.classList.add('mode-drag');
          return;
        }
        const nHit = state.flow.hitBoxes.find(b => Math.hypot(b.x - sx, b.y - sy) <= b.r);
        if (nHit) {
          dragMode = 'node';
          dragTarget = nHit;
          lockedTr = state.flow.lastTransform;
          state.flow.selectedNodeId = nHit.nodeId;
          flowCanvas.classList.add('mode-drag');
        }
      }
    });

    window.addEventListener('mousemove', e => {
      if (!pointerDown) return;
      const dx = e.clientX - dragStartX;
      const dy = e.clientY - dragStartY;
      if (Math.abs(dx) > 3 || Math.abs(dy) > 3) moved = true;

      if ((dragMode === 'node' || dragMode === 'wp') && lockedTr && state.flow.doc) {
        const rect = flowCanvas.getBoundingClientRect();
        const world = lockedTr.toWorld(e.clientX - rect.left, e.clientY - rect.top);
        const node = state.flow.doc.nodes[dragTarget.nodeIndex];
        if (node) {
          if (dragMode === 'node') {
            node.position = node.position || { x: 0, y: 0, z: 0 };
            node.position.x = round3(world.x);
            node.position.z = round3(world.z);
          } else if (node.waypoints && node.waypoints[dragTarget.wpIndex]) {
            node.waypoints[dragTarget.wpIndex].x = round3(world.x);
            node.waypoints[dragTarget.wpIndex].z = round3(world.z);
          }
          state.flow.dirty = true;
          updateFlowHeaderAndDirty();
          redrawFlowCanvas(lockedTr);
        }
        return;
      }

      state.flow.panX += dx;
      state.flow.panY += dy;
      dragStartX = e.clientX;
      dragStartY = e.clientY;
      redrawFlowCanvas();
    });

    window.addEventListener('mouseup', () => {
      if (!pointerDown) return;
      const wasEditDrag = (dragMode === 'node' || dragMode === 'wp') && moved;
      pointerDown = false;
      dragMode = null;
      dragTarget = null;
      lockedTr = null;
      flowCanvas.classList.remove('mode-drag');
      if (wasEditDrag) {
        renderZoneBar();
        renderFlowStepList();
        syncJsonFromDoc();
        renderFlowNodeForm();
        redrawFlowCanvas();
      }
    });

    flowCanvas.addEventListener('wheel', e => {
      e.preventDefault();
      state.flow.zoom = Math.max(0.35, Math.min(3.5, state.flow.zoom * (e.deltaY < 0 ? 1.12 : 0.89)));
      redrawFlowCanvas();
    }, { passive: false });

    flowCanvas.addEventListener('click', e => {
      if (moved) return;
      const rect = flowCanvas.getBoundingClientRect();
      const sx = e.clientX - rect.left;
      const sy = e.clientY - rect.top;

      // Cross-zone connector pill click -> jump to target zone
      const zJump = (state.flow.zoneJumpHitBoxes || []).find(b =>
        sx >= b.x && sx <= b.x + b.w && sy >= b.y && sy <= b.y + b.h
      );
      if (zJump) {
        selectZone(zJump.targetZoneIdx);
        return;
      }

      if (state.flow.addMode && state.flow.viewMode === 'map' && state.flow.doc && state.flow.lastTransform) {
        const world = state.flow.lastTransform.toWorld(sx, sy);
        insertNodeAfterSelection(world.x, world.z);
        return;
      }

      const hit = state.flow.hitBoxes.find(b => Math.hypot(b.x - sx, b.y - sy) <= b.r);
      if (hit) {
        state.flow.selectedNodeId = hit.nodeId;
        renderFlowStepList();
        renderFlowNodeForm();
        redrawFlowCanvas();
      }
    });

    // Inspector tabs & node ops
    $('flow-inspector-tabs').querySelectorAll('.pill').forEach(p => {
      p.addEventListener('click', () => switchFlowInspectorTab(p.getAttribute('data-ftab')));
    });

    $('btn-flow-node-up').addEventListener('click', () => {
      const { index } = getSelectedNode();
      if (index <= 0) return;
      const nodes = state.flow.doc.nodes;
      [nodes[index - 1], nodes[index]] = [nodes[index], nodes[index - 1]];
      markFlowDirty(true, true);
    });
    $('btn-flow-node-down').addEventListener('click', () => {
      const { index } = getSelectedNode();
      const nodes = state.flow.doc?.nodes || [];
      if (index < 0 || index >= nodes.length - 1) return;
      [nodes[index], nodes[index + 1]] = [nodes[index + 1], nodes[index]];
      markFlowDirty(true, true);
    });
    $('btn-flow-node-insert').addEventListener('click', () => insertNodeAfterSelection());
    $('btn-flow-node-wp').addEventListener('click', () => {
      const { node, index } = getSelectedNode();
      if (!node) return;
      node.waypoints = Array.isArray(node.waypoints) ? node.waypoints : [];
      const prev = index > 0 ? state.flow.doc.nodes[index - 1] : null;
      const mx = prev?.position ? round3((prev.position.x + node.position.x) * 0.5) : round3(node.position.x + 4);
      const my = prev?.position ? round3((prev.position.y + node.position.y) * 0.5) : round3(node.position.y);
      const mz = prev?.position ? round3((prev.position.z + node.position.z) * 0.5) : round3(node.position.z + 4);
      node.waypoints.push({ x: mx, y: my, z: mz });
      markFlowDirty(true, true);
    });
    $('btn-flow-node-del').addEventListener('click', () => {
      const { index } = getSelectedNode();
      const nodes = state.flow.doc?.nodes || [];
      if (index < 0 || nodes.length <= 1) {
        showToast('Flow must keep at least 1 node.', 'error');
        return;
      }
      nodes.splice(index, 1);
      state.flow.selectedNodeId = nodes[Math.min(index, nodes.length - 1)].id;
      markFlowDirty(true, true);
    });

    // Two-way JSON textarea -> doc/form/canvas
    $('flow-code-editor').addEventListener('input', () => {
      if (!state.flow.doc) return;
      state.flow.dirty = true;
      updateFlowHeaderAndDirty();
      clearTimeout(state.flow.jsonSyncTimer);
      state.flow.jsonSyncTimer = setTimeout(() => {
        try {
          const parsed = JSON.parse($('flow-code-editor').value);
          if (parsed && typeof parsed === 'object' && Array.isArray(parsed.nodes)) {
            state.flow.doc = parsed;
            if (!parsed.nodes.some(n => n.id === state.flow.selectedNodeId)) {
              state.flow.selectedNodeId = parsed.nodes[0]?.id || null;
            }
            updateFlowHeaderAndDirty();
            renderZoneBar();
            renderFlowStepList();
            renderFlowRoleTable(parsed.roleProfiles || []);
            renderFlowNodeForm();
            renderFlowDocForm();
            redrawFlowCanvas();
          }
        } catch (err) {
          renderFlowDiagnostics([{ severity: 'Error', code: 'DF_JSON_SYNTAX', nodeId: '', message: err.message }], false);
        }
      }, 280);
    });

    $('btn-flow-validate').addEventListener('click', runFlowValidate);
    $('btn-flow-save').addEventListener('click', saveFlowDocument);
    $('btn-flow-revert').addEventListener('click', revertFlowDocument);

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
      if (file.size > MAX_REPLAY_UPLOAD_BYTES) {
        showToast(`File too large (${Math.round(file.size / 1048576)} MiB > 16 MiB limit).`, 'error');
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
        showToast(`File too large (${Math.round(file.size / 1048576)} MiB > 16 MiB limit).`, 'error');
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
      if (state.replay.playing) {
        clearInterval(state.replay.timerId);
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
  const initialNav = parseUrlNavigation();
  if (initialNav?.tab) switchTab(initialNav.tab);
  if (initialNav?.duty) state.pendingDutyHint = initialNav.duty;
  loadIndex(false);
})();
