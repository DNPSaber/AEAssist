import { state, $, showToast, apiGet, apiWrite, escapeHtml } from './studio-shared.js';
import { renderEncounterCanvas } from './studio-canvas.js';

export function renderEncounterList() {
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

export function redrawEncounterCanvas() {
  const enc = state.enc.current;
  const preset = (enc?.strategyCatalog?.presets || []).find(p => p.presetId === state.enc.activePresetId) || null;
  renderEncounterCanvas($('enc-canvas'), enc, preset, state.enc.preferClockwise);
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

async function saveEncOverride(loadIndex) {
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

async function restoreEncDefault(loadIndex) {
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

export function bindEncounterEvents(loadIndex) {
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
  $('btn-enc-save').addEventListener('click', () => saveEncOverride(loadIndex));
  $('btn-enc-restore').addEventListener('click', () => restoreEncDefault(loadIndex));
}
