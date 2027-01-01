import { I18N, currentLang } from './studio-i18n.js';
import { state } from './studio-shared.js';

export const NODE_KINDS = ['PullAnchor', 'Interactable', 'BossArena', 'Shortcut', 'Transition', 'Wait', 'Script'];
export const PULL_POLICIES = ['', 'SinglePack', 'WallToWall', 'NpcTankLead'];
export const INTERACT_KINDS = ['Generic', 'Lever', 'Door', 'Chest', 'Npc', 'Shortcut', 'Lift', 'Portal'];
export const ARENA_SHAPES = ['Unbounded', 'Circle', 'Rect', 'ConvexPolygon'];
export const WAIT_CONDITIONS = ['None', 'PartyGathered', 'OutOfCombat', 'AreaChanged', 'HealerMp', 'WaitInCombat', 'DutyStarted', 'ManualSignal'];

export const NODE_KIND_COLORS = {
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

export function syncUrlForDuty(doc) {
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

export function getBaseLangCode(lang = currentLang) {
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

export function getLocalizedNamesForDuty(dutyKey, territoryId) {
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

export function resolveDutyPrimaryName(item, lang = currentLang) {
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

export function resolveDutySecondarySubtitle(item, primaryName, lang = currentLang) {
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

export function buildUnifiedDutyList() {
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

export function matchesDutySearch(item, rawQuery) {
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

// ────────────────────────── Human-Readable Step Naming (mirrors DutyFlowNodeLabeler) ──────────────────────────
const FIXED_MECHANICAL_LABELS = new Set([
  'start', 'landing', 'teleport', 'area-warp', 'area_warp', 'area_transition', 'start_pull',
]);

export function isCutsceneSentinel(label) {
  return typeof label === 'string' && label.trim().toLowerCase() === 'cutscene_transition';
}

export function isMechanicalLabel(label, nodeId = '') {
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

export function computeAutoLabels(nodes, lang = currentLang) {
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

export function buildDisplayNameMap(nodes, lang = currentLang) {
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

export function segmentFlowZones(nodes) {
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

export function formatZoneTitle(zone, allNodes, lang = currentLang) {
  const prefix = I18N[lang]['flow.zonePrefix'];
  const desc = getZoneDescriptor(zone, allNodes, lang);
  return `${prefix} ${zone.index + 1} · ${desc}`;
}

export function getSelectedNode() {
  const nodes = state.flow.doc?.nodes || [];
  const idx = nodes.findIndex(n => n.id === state.flow.selectedNodeId);
  return idx >= 0 ? { node: nodes[idx], index: idx } : { node: null, index: -1 };
}
