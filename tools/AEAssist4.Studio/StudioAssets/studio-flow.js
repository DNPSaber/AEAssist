import { I18N, currentLang } from './studio-i18n.js';
import { state, $, showToast, apiGet, apiWrite, round3, escapeHtml } from './studio-shared.js';
import {
  NODE_KIND_COLORS,
  syncUrlForDuty,
  getBaseLangCode,
  getLocalizedNamesForDuty,
  resolveDutyPrimaryName,
  resolveDutySecondarySubtitle,
  buildUnifiedDutyList,
  matchesDutySearch,
  isCutsceneSentinel,
  isMechanicalLabel,
  computeAutoLabels,
  buildDisplayNameMap,
  segmentFlowZones,
  formatZoneTitle,
  getSelectedNode,
} from './studio-flow-model.js';
import { renderFlowRoleTable, renderFlowDocForm, renderFlowNodeForm } from './studio-flow-forms.js';
import { renderFlowCanvas } from './studio-canvas.js';

export function confirmDiscardDirtyFlow() {
  if (!state.flow.dirty) return true;
  return window.confirm(I18N[currentLang]['picker.unsavedConfirm']);
}

export function openDutyPicker() {
  state.picker.open = true;
  const modal = $('duty-picker-modal');
  modal.classList.remove('hidden');
  $('picker-search').value = '';
  renderDutyPickerList();
  requestAnimationFrame(() => $('picker-search').focus());
}

export function closeDutyPicker() {
  state.picker.open = false;
  $('duty-picker-modal').classList.add('hidden');
}

export function renderDutyPickerList() {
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

export function applyAutoNamesToDoc(overwriteAll = false) {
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
    renderFlowNodeForm(markFlowDirty);
    redrawFlowCanvas();
  }
  const isZh = getBaseLangCode(currentLang) === 'zh';
  showToast(
    isZh
      ? (updated > 0 ? `已规范命名 ${updated} 个步骤，记得保存 flow.json` : '所有步骤名称已规范，无需更改')
      : (updated > 0 ? `Updated ${updated} step label(s). Remember to save flow.json.` : 'All step labels are already readable.'),
    updated > 0 ? 'success' : 'info'
  );
  return updated;
}

// ────────────────────────── Topological Scene / Zone Segmentation ──────────────────────────

export function selectZone(zoneIdx) {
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

export function createNewFlowDraft(tid, cfcId, dutyKey, displayName, partySize, localizedNames = null, skipConfirm = false) {
  if (!skipConfirm && !confirmDiscardDirtyFlow()) return;
  const doc = defaultFlowSkeleton(tid, cfcId, dutyKey, displayName, partySize);
  state.flow.currentMeta = localizedNames ? { territoryId: doc.territoryId, dutyKey: doc.dutyKey, localizedNames } : null;
  state.flow.doc = doc;
  state.flow.fileName = 'flow.json';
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

export async function selectFlow(dutyKey, territoryId = 0, skipConfirm = false) {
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
    state.flow.fileName = data.fileName || 'flow.json';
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

export function updateFlowHeaderAndDirty() {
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
  $('flow-file-label').textContent = `duties/${doc.dutyKey || doc.territoryId}/flow.json`;
  const badge = $('flow-dirty-badge');
  badge.classList.toggle('hidden', !state.flow.dirty);
  badge.classList.add('dirty');
  badge.textContent = state.flow.isNewDraft
    ? I18N[currentLang]['flow.statusDraft']
    : I18N[currentLang]['flow.statusUnsaved'];
}

export function renderZoneBar() {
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

export function renderFlowStepList() {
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
        renderFlowNodeForm(markFlowDirty);
        centerCameraOnNode(n.id);
      });
      list.appendChild(row);
    });
  });
}

export function syncJsonFromDoc() {
  if (!state.flow.doc) return;
  $('flow-code-editor').value = JSON.stringify(state.flow.doc, null, 2);
}

function syncAllFlowViews(syncJson = true) {
  updateFlowHeaderAndDirty();
  renderZoneBar();
  renderFlowStepList();
  renderFlowRoleTable(state.flow.doc?.roleProfiles || []);
  renderFlowNodeForm(markFlowDirty);
  renderFlowDocForm(markFlowDirty);
  if (syncJson) syncJsonFromDoc();
  redrawFlowCanvas();
}

export function markFlowDirty(refreshForms = false, syncJson = true) {
  state.flow.dirty = true;
  updateFlowHeaderAndDirty();
  renderZoneBar();
  renderFlowStepList();
  if (syncJson) syncJsonFromDoc();
  if (refreshForms) {
    renderFlowNodeForm(markFlowDirty);
    renderFlowDocForm(markFlowDirty);
  }
  redrawFlowCanvas();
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

export function redrawFlowCanvas(lockedTransform = null) {
  const nodes = state.flow.doc?.nodes || [];
  const displayNameById = buildDisplayNameMap(nodes, currentLang);
  const res = renderFlowCanvas($('flow-canvas'), state.flow.doc, {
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

function makeUniqueNodeId(base) {
  const used = new Set((state.flow.doc?.nodes || []).map(n => n.id));
  if (!used.has(base)) return base;
  let n = 2;
  while (used.has(`${base}_${n}`)) n++;
  return `${base}_${n}`;
}

export function insertNodeAfterSelection(posX = null, posZ = null) {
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

export function renderFlowDiagnostics(issues, isValid) {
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
      renderFlowNodeForm(markFlowDirty);
      centerCameraOnNode(nid);
    });
  });
  redrawFlowCanvas();
}

export function switchFlowInspectorTab(ftab) {
  state.flow.inspectorTab = ftab;
  $('flow-inspector-tabs').querySelectorAll('.pill').forEach(p => {
    p.classList.toggle('active', p.getAttribute('data-ftab') === ftab);
  });
  $('flow-pane-node').classList.toggle('hidden', ftab !== 'node');
  $('flow-pane-doc').classList.toggle('hidden', ftab !== 'doc');
  $('flow-pane-json').classList.toggle('hidden', ftab !== 'json');
}

export async function runFlowValidate() {
  if (!state.flow.doc) return;
  const text = $('flow-code-editor').value;
  const { ok, data } = await apiWrite('POST', '/api/flow/validate', { sourceText: text });
  if (!ok) {
    showToast(data.error || 'Validate failed', 'error');
    return;
  }
  renderFlowDiagnostics(data.issues || [], Boolean(data.isValid));
}

export async function saveFlowDocument(loadIndex) {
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

export async function revertFlowDocument() {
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
