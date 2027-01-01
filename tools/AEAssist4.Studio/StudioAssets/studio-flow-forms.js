import { I18N, currentLang } from './studio-i18n.js';
import { state, $, showToast, round3, escapeHtml } from './studio-shared.js';
import {
  NODE_KINDS,
  PULL_POLICIES,
  INTERACT_KINDS,
  ARENA_SHAPES,
  WAIT_CONDITIONS,
  isCutsceneSentinel,
  computeAutoLabels,
  buildDisplayNameMap,
  formatZoneTitle,
  getSelectedNode,
} from './studio-flow-model.js';

export function renderFlowRoleTable(profiles) {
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

function renderSelectOptions(values, selected) {
  return values.map(v => `<option value="${escapeHtml(v)}" ${String(v) === String(selected ?? '') ? 'selected' : ''}>${escapeHtml(v || '(default)')}</option>`).join('');
}

export function renderFlowDocForm(markFlowDirty) {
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

export function renderFlowNodeForm(markFlowDirty) {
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
