import { I18N, currentLang } from './studio-i18n.js';
import { state, $, showToast, round3 } from './studio-shared.js';
import { getSelectedNode } from './studio-flow-model.js';
import { renderFlowRoleTable, renderFlowDocForm, renderFlowNodeForm } from './studio-flow-forms.js';
import {
  confirmDiscardDirtyFlow,
  openDutyPicker,
  closeDutyPicker,
  renderDutyPickerList,
  applyAutoNamesToDoc,
  selectZone,
  createNewFlowDraft,
  updateFlowHeaderAndDirty,
  renderZoneBar,
  renderFlowStepList,
  syncJsonFromDoc,
  markFlowDirty,
  redrawFlowCanvas,
  insertNodeAfterSelection,
  renderFlowDiagnostics,
  switchFlowInspectorTab,
  runFlowValidate,
  saveFlowDocument,
  revertFlowDocument,
} from './studio-flow.js';

export function bindFlowEvents(switchTab, loadIndex) {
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
      renderFlowNodeForm(markFlowDirty);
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
      renderFlowNodeForm(markFlowDirty);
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
          renderFlowNodeForm(markFlowDirty);
          renderFlowDocForm(markFlowDirty);
          redrawFlowCanvas();
        }
      } catch (err) {
        renderFlowDiagnostics([{ severity: 'Error', code: 'DF_JSON_SYNTAX', nodeId: '', message: err.message }], false);
      }
    }, 280);
  });

  $('btn-flow-validate').addEventListener('click', runFlowValidate);
  $('btn-flow-save').addEventListener('click', () => saveFlowDocument(loadIndex));
  $('btn-flow-revert').addEventListener('click', revertFlowDocument);
}
