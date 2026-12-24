(() => {
  'use strict';

  const S = window.Studio;
  const { $, t, escapeHtml, deepClone } = S;

  function updateDocumentTitle() {
    const baseTitle = t('page.title');
    const encTitle = S.state.encounterDoc
      ? S.locEncounterTitle(S.state.encounterDoc)
      : (S.state.serverState && S.state.serverState.encounter ? S.locEncounterTitle(S.state.serverState.encounter) : '');
    document.title = encTitle ? `${encTitle} — ${baseTitle}` : baseTitle;
  }

  function refreshActiveToast() {
    const spec = S.state.toastSpec;
    const el = $('toast');
    if (!spec || !el || !el.classList.contains('show')) return;
    if (spec.key) el.textContent = t(spec.key, ...(spec.args || []));
    else if (spec.err) el.textContent = S.locApiError(spec.err);
  }

  function refreshActiveBusy() {
    const spec = S.state.busySpec;
    if (!S.state.busy || !spec) return;
    const titleText = spec.titleKey ? t(spec.titleKey, ...(spec.titleArgs || [])) : (spec.title || '');
    const hintText = spec.hintKey ? t(spec.hintKey, ...(spec.hintArgs || [])) : (spec.hint || '');
    $('busyPillText').textContent = titleText;
    if (spec.blocking) {
      $('busyOverlayTitle').textContent = titleText;
      $('busyOverlayHint').textContent = hintText;
    }
  }

  function applyStaticTranslations() {
    document.documentElement.lang = S.state.lang;
    $('langSelect').value = S.state.lang;
    document.querySelectorAll('[data-i18n]').forEach(el => { el.textContent = t(el.dataset.i18n); });
    document.querySelectorAll('[data-i18n-ph]').forEach(el => { el.placeholder = t(el.dataset.i18nPh); });
    document.querySelectorAll('[data-i18n-aria]').forEach(el => { el.setAttribute('aria-label', t(el.dataset.i18nAria)); });
    updateDocumentTitle();
    refreshActiveBusy();
    refreshActiveToast();
    document.body.classList.remove('i18n-pending');
  }

  S.showToast = function (text, kind = '', spec = null) {
    const el = $('toast');
    S.state.toastSpec = spec;
    el.textContent = text;
    el.className = 'toast show' + (kind === 'ok' ? ' ok' : kind === 'err' ? ' err' : '');
    if (S.state.toastTimer) clearTimeout(S.state.toastTimer);
    S.state.toastTimer = setTimeout(() => { el.classList.remove('show'); S.state.toastSpec = null; }, 3400);
  };

  S.showToastKey = function (key, args = [], kind = '') {
    S.showToast(t(key, ...args), kind, { key, args });
  };

  S.showErrorToast = function (err) {
    S.showToast(S.locApiError(err), 'err', { err });
  };

  function showHelpForElement(el) {
    const key = el && el.dataset && el.dataset.help;
    if (!key) return;
    const topics = S.HELP_TOPICS[S.state.lang] || S.HELP_TOPICS['zh-CN'];
    const pair = topics[key] || S.HELP_TOPICS['en'][key];
    if (!pair) return;

    S.state.helpActiveEl = el;
    const tip = $('helpTooltip');
    $('helpTooltipTitle').textContent = pair[0];
    $('helpTooltipDesc').textContent = pair[1];
    tip.classList.add('open');

    const rect = el.getBoundingClientRect(), tipRect = tip.getBoundingClientRect();
    let left = rect.left + rect.width / 2 - tipRect.width / 2;
    let top = rect.bottom + 8;
    if (left + tipRect.width > window.innerWidth - 10) left = window.innerWidth - tipRect.width - 10;
    if (left < 10) left = 10;
    if (top + tipRect.height > window.innerHeight - 10) top = rect.top - tipRect.height - 8;
    if (top < 10) top = 10;
    tip.style.left = `${Math.round(left)}px`;
    tip.style.top = `${Math.round(top)}px`;
  }

  function scheduleHelpForElement(el) {
    if (S.state.helpHoverTimer) { clearTimeout(S.state.helpHoverTimer); S.state.helpHoverTimer = null; }
    if (!el || !el.dataset || !el.dataset.help) return;
    if (S.state.helpActiveEl === el && $('helpTooltip').classList.contains('open')) return;
    S.state.helpHoverTimer = setTimeout(() => {
      S.state.helpHoverTimer = null;
      if (document.contains(el)) showHelpForElement(el);
    }, 150);
  }

  function hideHelpTooltip() {
    if (S.state.helpHoverTimer) { clearTimeout(S.state.helpHoverTimer); S.state.helpHoverTimer = null; }
    S.state.helpActiveEl = null;
    $('helpTooltip').classList.remove('open');
  }

  S.attachHelp = function (el, helpKey, markLabel = false) {
    if (!el || !helpKey) return el;
    el.dataset.help = helpKey;
    if (markLabel) el.classList.add('has-help');
    return el;
  };

  function updateHeaderIndicators() {
    $('dirtyDot').classList.toggle('show', S.state.encounterDirty || S.state.jobDirty);
    const encMeta = S.state.encounterDoc || (S.state.serverState && S.state.serverState.encounter) || null;
    const encId = (S.state.serverState && S.state.serverState.encounter && S.state.serverState.encounter.encounterId)
      || (S.state.encounterDoc && S.state.encounterDoc.id)
      || (S.state.jobDoc && S.state.jobDoc.encounterId);
    const encDisp = encMeta ? (S.locEncounterTitle(encMeta) || encId) : encId;
    const acrId = (S.state.editMode === 'combined' && S.state.jobDoc && S.state.jobDoc.acrId) || null;
    const jobDisp = acrId ? S.locJobName(acrId) : null;
    if (!encDisp && !S.state.jobDoc) $('filePickerLabel').textContent = t('file.unloaded');
    else if (jobDisp) $('filePickerLabel').textContent = `${encDisp || '-'} · ${jobDisp}`;
    else $('filePickerLabel').textContent = `${encDisp || '-'} · ${t('file.encOnlyTag')}`;
    updateDocumentTitle();
  }

  S.markEncounterDirty = () => { S.state.encounterDirty = true; updateHeaderIndicators(); };
  S.markJobDirty = () => { S.state.jobDirty = true; updateHeaderIndicators(); };
  function clearDirty() { S.state.encounterDirty = false; S.state.jobDirty = false; updateHeaderIndicators(); }

  S.pushUndo = function () {
    if (!S.state.encounterDoc && !S.state.jobDoc) return;
    S.state.undoStack.push({
      encounterDoc: deepClone(S.state.encounterDoc), jobDoc: deepClone(S.state.jobDoc), scripts: deepClone(S.state.scripts),
      projection: deepClone(S.state.projection), parseDiagnostics: deepClone(S.state.parseDiagnostics),
      activePhaseId: S.state.activePhaseId, encounterDirty: S.state.encounterDirty, jobDirty: S.state.jobDirty
    });
    if (S.state.undoStack.length > 35) S.state.undoStack.shift();
    $('btnUndo').disabled = S.state.undoStack.length === 0;
  };

  function undo() {
    if (S.state.undoStack.length === 0) return;
    const prev = S.state.undoStack.pop();
    S.state.encounterDoc = prev.encounterDoc; S.state.jobDoc = prev.jobDoc; S.state.scripts = prev.scripts;
    S.state.projection = prev.projection || null; S.state.parseDiagnostics = prev.parseDiagnostics || [];
    S.state.activePhaseId = prev.activePhaseId || S.state.activePhaseId;
    S.state.encounterDirty = !!prev.encounterDirty; S.state.jobDirty = !!prev.jobDirty;
    S.state.selected = null;
    $('btnUndo').disabled = S.state.undoStack.length === 0;
    updateHeaderIndicators();
    S.renderAll();
    S.showToastKey('toast.undone', [], 'ok');
  }

  const ASYNC_CONTROL_IDS = [
    'btnFilePicker', 'btnLoad', 'encSelect', 'jobSelect', 'encPathInput', 'jobPathInput',
    'btnReparseTop', 'btnReloadTop', 'btnReparseScripts', 'btnReloadScripts',
    'btnValidate', 'btnValidateFull', 'btnReportRunFull', 'btnSaveInplace', 'btnDeploy'
  ];

  function pathBaseName(p) {
    if (!p) return '';
    const parts = String(p).split(/[\\/]/).filter(Boolean);
    return parts.length > 0 ? parts[parts.length - 1] : String(p);
  }

  function setAsyncControlsDisabled(disabled) {
    for (const id of ASYNC_CONTROL_IDS) {
      const el = $(id);
      if (el) el.disabled = !!disabled;
    }
    if (!disabled) {
      S.syncModeControls();
      $('btnReparseScripts').disabled = !S.state.jobDoc;
      $('btnReloadScripts').disabled = !S.state.jobDoc;
    }
  }

  function formatBusyElapsed(startAt) {
    return `${Math.max(0, (performance.now() - startAt) / 1000).toFixed(1)}s`;
  }

  function beginBusy({ title = '', titleKey = '', titleArgs = [], detail = '', hint = '', hintKey = '', hintArgs = [], blocking = false }) {
    if (S.state.busyTimer) { clearInterval(S.state.busyTimer); S.state.busyTimer = null; }
    S.state.busy = true;
    S.state.busyStartAt = performance.now();
    S.state.busySpec = { title, titleKey, titleArgs, detail, hint, hintKey, hintArgs, blocking };

    const titleText = titleKey ? t(titleKey, ...titleArgs) : title;
    const hintText = hintKey ? t(hintKey, ...hintArgs) : hint;

    $('busyBar').classList.add('active');

    const pill = $('busyPill');
    $('busyPillText').textContent = titleText || '';
    $('busyPillElapsed').textContent = '0.0s';
    pill.classList.add('active');
    pill.setAttribute('aria-hidden', 'false');

    const overlay = $('workspaceBusyOverlay');
    if (blocking) {
      $('busyOverlayTitle').textContent = titleText || '';
      const subEl = $('busyOverlaySub');
      subEl.textContent = detail || '';
      subEl.style.display = detail ? '' : 'none';
      $('busyOverlayHint').textContent = hintText || '';
      $('busyOverlayElapsed').textContent = '0.0s';
      overlay.classList.add('active');
      overlay.setAttribute('aria-hidden', 'false');
    } else {
      overlay.classList.remove('active');
      overlay.setAttribute('aria-hidden', 'true');
    }

    S.state.busyTimer = setInterval(() => {
      const elapsed = formatBusyElapsed(S.state.busyStartAt);
      $('busyPillElapsed').textContent = elapsed;
      if (blocking) $('busyOverlayElapsed').textContent = elapsed;
    }, 100);

    setAsyncControlsDisabled(true);
  }

  function endBusy() {
    if (S.state.busyTimer) { clearInterval(S.state.busyTimer); S.state.busyTimer = null; }
    S.state.busy = false;
    S.state.busySpec = null;
    $('busyBar').classList.remove('active');
    const pill = $('busyPill');
    pill.classList.remove('active');
    pill.setAttribute('aria-hidden', 'true');
    const overlay = $('workspaceBusyOverlay');
    overlay.classList.remove('active');
    overlay.setAttribute('aria-hidden', 'true');
    setAsyncControlsDisabled(false);
  }

  S.syncModeControls = function () {
    const isCombined = S.state.editMode === 'combined';
    const hasJob = isCombined && !!S.state.jobDoc;
    $('modeCombinedBtn').classList.toggle('active', isCombined);
    $('modeEncounterBtn').classList.toggle('active', !isCombined);
    $('autoSyncHashWrap').style.display = isCombined ? 'flex' : 'none';
    $('btnValidate').textContent = isCombined ? t('btn.validateFast') : t('btn.validateEnc');
    $('btnValidateFull').disabled = !hasJob;
    $('btnReportRunFull').style.display = hasJob ? 'inline-flex' : 'none';
    $('btnReparseTop').style.display = hasJob ? 'inline-flex' : 'none';
    $('btnReloadTop').style.display = hasJob ? 'inline-flex' : 'none';
    $('btnReparseTop').disabled = !hasJob;
    $('btnReloadTop').disabled = !hasJob;
    updateHeaderIndicators();
    if (S.state.busy) setAsyncControlsDisabled(true);
  };

  function setEditMode(mode) {
    if (mode === 'combined' && !S.state.jobDoc) {
      S.showToast(t('toast.noJob'), 'err');
      S.state.editMode = 'encounter';
    } else {
      S.state.editMode = mode;
    }
    if (S.state.selected && S.state.editMode === 'encounter' && ['burst', 'mechanic', 'reactive', 'script'].includes(S.state.selected.lane)) {
      S.state.selected = null;
    }
    S.renderWorkspace();
  }

  function appendGroupedOptions(selectEl, items, formatLabel) {
    const collator = new Intl.Collator(S.state.lang, { numeric: true, sensitivity: 'base' });
    const buckets = new Map();
    const order = S.TIER_ORDER || ['ultimate', 'savage', 'extreme', 'custom'];
    for (const tier of order) buckets.set(tier, []);
    for (const item of items) {
      const tier = String(item.tier || 'custom').toLowerCase();
      if (!buckets.has(tier)) buckets.set(tier, []);
      buckets.get(tier).push({ item, label: formatLabel(item) });
    }
    const nonEmpty = Array.from(buckets.entries()).filter(([, list]) => list.length > 0);
    const useGroups = nonEmpty.length > 1 || (nonEmpty.length === 1 && nonEmpty[0][0] !== 'custom');
    for (const [tier, list] of nonEmpty) {
      list.sort((a, b) => collator.compare(a.label, b.label));
      const container = useGroups ? document.createElement('optgroup') : selectEl;
      if (useGroups) container.label = S.enumLabel('tier', tier);
      for (const entry of list) {
        const opt = document.createElement('option');
        opt.value = entry.item.path;
        opt.textContent = entry.label;
        container.appendChild(opt);
      }
      if (useGroups) selectEl.appendChild(container);
    }
  }

  function findSelectedEncounterMeta(encPath) {
    const srv = S.state.serverState;
    if (!srv || !encPath) return null;
    const hit = (srv.discoveredEncounters || []).find(item => item && item.path === encPath);
    if (hit) return hit;
    if (srv.encounter && srv.encounter.path === encPath) {
      return {
        path: encPath,
        encounterId: srv.encounter.encounterId || (S.state.encounterDoc && S.state.encounterDoc.id) || '',
        territoryId: (S.state.encounterDoc && S.state.encounterDoc.territoryId) || null
      };
    }
    return null;
  }

  function jobMatchesEncounter(jobItem, encMeta) {
    if (!jobItem || !encMeta) return true;
    const encId = String(encMeta.encounterId || '').trim().toLowerCase();
    const jobEncId = String(jobItem.encounterId || '').trim().toLowerCase();
    if (encId && jobEncId) return jobEncId === encId;
    const encTid = Number(encMeta.territoryId || 0);
    const jobTid = Number(jobItem.territoryId || 0);
    if (encTid > 0 && jobTid > 0) return jobTid === encTid;
    return false;
  }

  function hasSelectableOption(selectEl, value) {
    for (let i = 0; i < selectEl.options.length; i++) {
      const opt = selectEl.options[i];
      if (!opt.disabled && opt.value === value) return true;
    }
    return false;
  }

  function populateJobDropdown(syncInputs = false) {
    const srv = S.state.serverState;
    if (!srv) return;
    const jobSel = $('jobSelect'), curEnc = (srv.encounter && srv.encounter.path) || '';
    const curJob = (srv.job && srv.job.path) || '';
    const prevJobSel = jobSel.value;
    const selectedEncPath = syncInputs ? curEnc : $('encSelect').value;
    const encMeta = findSelectedEncounterMeta(selectedEncPath);
    const allJobs = srv.discoveredJobs || [];
    const filteredJobs = encMeta ? allJobs.filter(item => jobMatchesEncounter(item, encMeta)) : allJobs;

    jobSel.innerHTML = `<option value="">${escapeHtml(t('file.selectJob'))}</option><option value="__clear__">${escapeHtml(t('file.encounterOnlyOpt'))}</option>`;
    appendGroupedOptions(jobSel, filteredJobs, item => {
      const title = S.locJobTitle(item);
      const slug = item.encounterId || '';
      return slug && title && !title.startsWith(slug) ? `${slug} · ${title}` : (title || item.name);
    });
    if (encMeta && filteredJobs.length === 0) {
      const emptyOpt = document.createElement('option');
      emptyOpt.value = '';
      emptyOpt.disabled = true;
      emptyOpt.textContent = t('file.noMatchingJobs');
      jobSel.appendChild(emptyOpt);
    }

    const desired = syncInputs
      ? (curJob || (S.state.encounterDoc ? '__clear__' : ''))
      : (prevJobSel || curJob || (S.state.encounterDoc ? '__clear__' : ''));
    jobSel.value = hasSelectableOption(jobSel, desired) ? desired : (S.state.encounterDoc ? '__clear__' : '');
    if (syncInputs) $('jobPathInput').value = curJob;
  }

  function populateFileDropdowns(syncInputs = false) {
    const srv = S.state.serverState;
    if (!srv) return;
    const encSel = $('encSelect'), curEnc = (srv.encounter && srv.encounter.path) || '';
    const prevEncSel = encSel.value;
    encSel.innerHTML = `<option value="">${escapeHtml(t('file.selectEnc'))}</option>`;
    appendGroupedOptions(encSel, srv.discoveredEncounters || [], item => {
      const title = S.locEncounterTitle(item);
      const slug = item.encounterId || (item.territoryId ? String(item.territoryId) : '');
      return slug && title && title !== slug ? `${slug} · ${title}` : (title || slug || item.name);
    });
    encSel.value = syncInputs ? curEnc : (prevEncSel || curEnc);
    if (syncInputs) $('encPathInput').value = curEnc;

    populateJobDropdown(syncInputs);
  }

  function applyServerState(srv) {
    S.state.serverState = srv;
    S.reconcileServerLang(srv);
    S.state.encounterDoc = srv.encounter && srv.encounter.json ? JSON.parse(srv.encounter.json) : null;
    S.state.jobDoc = srv.job && srv.job.json ? JSON.parse(srv.job.json) : null;
    S.state.scripts = (srv.scripts || []).map(s => ({ relativePath: s.relativePath, content: s.content || '', path: s.path || '' }));
    S.state.activeScriptPath = S.state.scripts.length > 0 ? S.state.scripts[0].relativePath : '';
    S.state.projection = srv.projection || null;
    S.state.parseDiagnostics = srv.parseDiagnostics || [];
    S.state.highlightedSpan = null;
    S.state.selected = null; S.state.undoStack = []; S.state.userZoomManual = false;
    $('btnUndo').disabled = true;
    clearDirty();

    S.state.editMode = S.state.jobDoc ? 'combined' : 'encounter';
    S.state.viewMode = 'phase'; S.state.selectedPathIndex = -1;
    populateFileDropdowns(true);
    S.computeGraphMetadata();
    const phases = S.getPhases();
    if (phases.length > 0) {
      const sched = S.getSchedule();
      S.state.activePhaseId = (sched && sched.phaseGraph && sched.phaseGraph.initialPhaseId) || phases[0].id;
    }
    S.renderAll();
    requestAnimationFrame(() => S.fitZoomToViewport(true));
  }

  function syncDrawerState() {
    $('drawer').classList.toggle('collapsed', !S.state.drawerOpen);
    $('btnToggleDrawer').textContent = S.state.drawerOpen ? '▼' : '▲';
  }

  function setDrawerOpen(open) {
    S.state.drawerOpen = !!open;
    syncDrawerState();
  }

  S.openDrawerTab = function (name) {
    S.state.activeTab = name;
    setDrawerOpen(true);
    document.querySelectorAll('.tab-btn').forEach(btn => btn.classList.toggle('active', btn.dataset.tab === name));
    document.querySelectorAll('.tab-pane').forEach(pane => pane.classList.toggle('active', pane.id === `pane-${name}`));
  };

  function renderReportTab() {
    const rep = S.state.lastReport, body = $('findingsBody'), pill = $('drawerStatusPill');
    body.innerHTML = '';
    if (!rep) {
      $('reportSummary').textContent = t('report.emptyHint'); $('tabReportBadge').textContent = '';
      pill.textContent = t('report.notRun'); pill.className = 'status-pill'; return;
    }
    const findings = rep.findings || [];
    const errCount = findings.filter(f => String(f.severity || '').toLowerCase() === 'error').length;
    const warnCount = findings.filter(f => String(f.severity || '').toLowerCase() === 'warning').length;
    pill.textContent = rep.passed ? t('report.passBadge', errCount) : t('report.failBadge', errCount);
    pill.className = 'status-pill ' + (rep.passed ? 'pass' : 'fail');
    const summaryText = rep.passed ? t('report.summaryPass', errCount, warnCount) : t('report.summaryFail', errCount, warnCount);
    const metricsText = rep.metrics ? ' | ' + Object.entries(rep.metrics).map(([k, v]) => `${S.locMetricKey(k)}=${typeof v === 'number' ? v.toFixed(3) : v}`).join(', ') : '';
    $('reportSummary').innerHTML = `<strong style="color:${rep.passed ? '#4ade80' : '#f87171'}" title="${escapeHtml(rep.summary || '')}">${escapeHtml(summaryText)}</strong>${escapeHtml(metricsText)}`;
    $('tabReportBadge').textContent = `(${findings.length})`;
    for (const f of findings) {
      const tr = document.createElement('tr'); tr.className = 'tbl-row';
      const sevLower = String(f.severity || '').toLowerCase();
      const sevClass = sevLower === 'error' ? 'sev-error' : sevLower === 'warning' ? 'sev-warning' : 'sev-info';
      const sevLabel = S.enumLabel('findingSeverity', f.severity);
      const locMsg = S.locFindingMessage(f);
      tr.innerHTML = `<td>${escapeHtml(f.level)}</td><td class="${sevClass}">${escapeHtml(sevLabel)}</td><td>${escapeHtml(f.code)}</td><td class="wrap-cell">${escapeHtml(locMsg)}</td><td>${escapeHtml(f.location || '')}</td>`;
      tr.onclick = () => jumpToFinding(f);
      body.appendChild(tr);
    }
  }

  function jumpToFinding(f) {
    const loc = f.location || '', msg = f.message || '';
    const lineMatch = /([^\s"':()]+\.cs):(\d+)/i.exec(loc) || /([^\s"':()]+\.cs):(\d+)/i.exec(msg);
    if (lineMatch) {
      const lineNum = Number(lineMatch[2]) || 1;
      if (S.highlightScriptSpan({ filePath: lineMatch[1], startLine: lineNum, endLine: lineNum }, true)) return;
    }
    const csMatch = /([^\s"']+\.cs)/i.exec(loc) || /([^\s"']+\.cs)/i.exec(msg);
    if (csMatch) {
      if (S.highlightScriptSpan({ filePath: csMatch[1], startLine: 1, endLine: 1 }, true)) return;
    }
    if (loc && S.getPhaseById(loc)) { S.switchToPhase(loc); return; }
    const msMatch = /(\d+)\s*ms\b/i.exec(msg), secMatch = /(\d+(?:\.\d+)?)\s*s\b/i.exec(msg);
    if (msMatch) S.scrollGanttToMs(Number(msMatch[1]));
    else if (secMatch) S.scrollGanttToMs(S.secToMs(secMatch[1]));
  }

  function renderParseDiagnosticsStrip() {
    const strip = $('parseDiagStrip');
    const diags = S.state.parseDiagnostics || [];
    if (diags.length === 0) {
      strip.style.display = 'none';
      strip.innerHTML = '';
      return;
    }
    strip.style.display = 'flex';
    strip.innerHTML = '';
    for (const d of diags) {
      const row = document.createElement('div');
      row.className = 'parse-diag-item';
      const sevLower = String(d.severity || '').toLowerCase();
      const sevClass = sevLower === 'error' ? 'sev-error' : sevLower === 'warning' ? 'sev-warning' : 'sev-info';
      const sevLabel = S.enumLabel('findingSeverity', d.severity);
      const locMsg = S.locFindingMessage(d);
      row.innerHTML = `<span class="${sevClass}">[${escapeHtml(d.level)} ${escapeHtml(sevLabel)}]</span><code>${escapeHtml(d.code)}</code><span>${escapeHtml(locMsg)}</span><span class="parse-diag-loc">${escapeHtml(d.location || '')}</span>`;
      row.onclick = () => jumpToFinding(d);
      strip.appendChild(row);
    }
  }

  function syncScriptCodeView() {
    const editor = $('scriptEditor'), gutter = $('scriptGutter'), backdrop = $('scriptBackdrop');
    const text = editor.value || '';
    const lines = text.split('\n');
    const hl = S.state.highlightedSpan;
    const normActive = (S.state.activeScriptPath || '').replace(/\\/g, '/').toLowerCase();
    const normHl = hl && hl.filePath ? String(hl.filePath).replace(/\\/g, '/').toLowerCase() : '';
    const hlMatches = normActive && normHl && (normActive === normHl || normActive.endsWith(normHl) || normHl.endsWith(normActive));
    const sLine = hlMatches ? Number(hl.startLine || 1) : -1;
    const eLine = hlMatches ? Math.max(sLine, Number(hl.endLine || sLine)) : -1;

    const gutterHtml = [];
    const backdropHtml = [];
    for (let i = 0; i < lines.length; i++) {
      const ln = i + 1;
      const isHl = ln >= sLine && ln <= eLine;
      gutterHtml.push(`<div class="code-gutter-line${isHl ? ' hl' : ''}">${ln}</div>`);
      const safeLine = lines[i].length > 0 ? escapeHtml(lines[i]) : '&nbsp;';
      backdropHtml.push(`<div class="code-line${isHl ? ' hl' : ''}">${safeLine}</div>`);
    }
    gutter.innerHTML = gutterHtml.join('');
    backdrop.innerHTML = backdropHtml.join('');
    gutter.scrollTop = editor.scrollTop;
    backdrop.scrollTop = editor.scrollTop;
    backdrop.scrollLeft = editor.scrollLeft;
  }

  S.highlightScriptSpan = function (span, focusEditor = false) {
    if (!span || !span.filePath) return false;
    const normTarget = String(span.filePath).replace(/\\/g, '/').toLowerCase();
    const target = S.state.scripts.find(s => {
      const rel = String(s.relativePath || '').replace(/\\/g, '/').toLowerCase();
      return rel === normTarget || rel.endsWith(normTarget) || normTarget.endsWith(rel);
    });
    if (!target) return false;

    const startLine = Math.max(1, Number(span.startLine || 1));
    const endLine = Math.max(startLine, Number(span.endLine || startLine));
    S.state.activeScriptPath = target.relativePath;
    S.state.highlightedSpan = { filePath: target.relativePath, startLine, endLine };
    S.renderScriptsTab();
    S.openDrawerTab('scripts');

    const editor = $('scriptEditor');
    const lines = (editor.value || '').split('\n');
    let selStart = 0;
    for (let i = 0; i < Math.min(startLine - 1, lines.length); i++) selStart += lines[i].length + 1;
    let selEnd = selStart;
    for (let i = startLine - 1; i < Math.min(endLine, lines.length); i++) selEnd += lines[i].length + (i < endLine - 1 ? 1 : 0);

    const lineHeight = 18;
    const targetScroll = Math.max(0, (startLine - 4) * lineHeight);
    requestAnimationFrame(() => {
      editor.scrollTop = targetScroll;
      $('scriptGutter').scrollTop = targetScroll;
      $('scriptBackdrop').scrollTop = targetScroll;
      if (focusEditor) {
        editor.focus();
        try { editor.setSelectionRange(selStart, selEnd); } catch {}
      }
    });
    return true;
  };

  S.renderScriptsTab = function () {
    const sel = $('scriptSelect'); sel.innerHTML = '';
    for (const s of S.state.scripts) { const opt = document.createElement('option'); opt.value = s.relativePath; opt.textContent = s.relativePath; sel.appendChild(opt); }
    $('tabScriptsBadge').textContent = `(${S.state.scripts.length})`;
    const active = S.state.scripts.find(s => s.relativePath === S.state.activeScriptPath) || S.state.scripts[0] || null;
    S.state.activeScriptPath = active ? active.relativePath : '';
    sel.value = S.state.activeScriptPath; $('scriptEditor').value = active ? active.content : '';
    const hasScripts = !!active;
    $('scriptEditor').disabled = !hasScripts; $('btnRemoveScript').disabled = !hasScripts;
    $('btnReparseScripts').disabled = S.state.busy || !S.state.jobDoc;
    $('btnReloadScripts').disabled = S.state.busy || !S.state.jobDoc;
    renderParseDiagnosticsStrip();
    syncScriptCodeView();
  };

  S.removeScriptByPath = function (relPath) {
    S.state.scripts = S.state.scripts.filter(s => s.relativePath !== relPath);
    if (S.state.jobDoc && Array.isArray(S.state.jobDoc.scripts)) {
      S.state.jobDoc.scripts = S.state.jobDoc.scripts.filter(p => p !== relPath);
      if (S.state.jobDoc.scripts.length === 0) delete S.state.jobDoc.scripts;
    }
    if (S.state.activeScriptPath === relPath) S.state.activeScriptPath = S.state.scripts.length > 0 ? S.state.scripts[0].relativePath : '';
  };

  S.renderWorkspace = function () {
    S.syncModeControls();
    S.renderPhaseBar();
    S.renderGantt();
    S.renderInspector();
    S.renderTimelineTable();
  };

  S.renderAll = function () {
    applyStaticTranslations();
    syncDrawerState();
    populateFileDropdowns(false);
    S.renderWorkspace();
    renderReportTab();
    S.renderScriptsTab();
  };

  const studioTokenEl = document.querySelector('meta[name="ae-studio-token"]');
  const studioAuthToken = (studioTokenEl && studioTokenEl.getAttribute('content')) || '';

  async function apiJson(url, options) {
    const opts = Object.assign({}, options);
    const headers = Object.assign({}, opts.headers);
    if (studioAuthToken) headers['X-Studio-Token'] = studioAuthToken;
    headers['X-Studio-Lang'] = S.state.lang;
    opts.headers = headers;
    const res = await fetch(url, opts), data = await res.json();
    if (!res.ok && data && (data.error || data.errorCode)) {
      const err = new Error(data.error || data.errorCode);
      err.payload = data;
      err.errorCode = data.errorCode;
      err.errorArgs = data.errorArgs;
      throw err;
    }
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    return data;
  }

  async function syncEncounterHashIfNeeded() {
    if (S.state.editMode !== 'combined' || !S.state.encounterDoc || !S.state.jobDoc) return;
    if (!S.state.encounterDirty || !$('chkAutoSyncHash').checked) return;
    const res = await apiJson('/api/compute-hash', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ encounterJson: JSON.stringify(S.state.encounterDoc) }) });
    if (res && res.encounterHash && S.state.jobDoc.encounterHash !== res.encounterHash) { S.state.jobDoc.encounterHash = res.encounterHash; S.markJobDirty(); }
  }

  async function loadFiles(encounterPath, jobPath, clearJob = false) {
    if (S.state.busy) return;
    $('filePopover').classList.remove('open');
    const detail = [pathBaseName(encounterPath), clearJob ? '' : pathBaseName(jobPath)].filter(Boolean).join(' · ');
    const titleKey = (jobPath && !clearJob)
      ? 'busy.loadingJob'
      : (clearJob ? 'busy.clearingJob' : 'busy.loadingEnc');
    const hintKey = (jobPath && !clearJob) ? 'busy.loadingJobHint' : 'busy.loadingEncHint';
    beginBusy({ titleKey, detail, hintKey, blocking: true });
    try {
      const data = await apiJson('/api/load', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ encounterPath: encounterPath || null, jobPath: jobPath || null, clearJob: clearJob || undefined }) });
      S.state.lastReport = null; applyServerState(data);
      S.showToastKey(clearJob ? 'toast.encOnlyLoaded' : 'toast.loaded', [], 'ok');
    } catch (err) {
      S.showErrorToast(err);
    } finally {
      endBusy();
    }
  }

  S.copyMechanicSnippet = function (evInfo) {
    if (!evInfo || !evInfo.ev) return;
    const ev = evInfo.ev;
    const rec = S.pickRecommendedMitigation(ev.kind || 'Mechanic', S.getActiveProfile(), S.getActiveCapabilityManifest());
    const phaseId = evInfo.phaseId || 'p1';
    const escCs = str => String(str || '').replace(/\\/g, '\\\\').replace(/"/g, '\\"');
    const zhNote = escCs(S.locEventName(ev, 'zh-CN') || ev.id || '机制');
    const enNote = escCs(S.locEventName(ev, 'en') || ev.id || 'mechanic');
    const anchorCall = Number(ev.actionId || 0) > 0
      ? `plan.OnMechanic("${phaseId}", ${Number(ev.actionId)}, occurrence: 1, TimelineAnchor.Impact, leadMs: ${rec.leadMs}, windowMs: 2000)`
      : `plan.OnMechanic("${phaseId}", "${ev.id}", TimelineAnchor.Impact, leadMs: ${rec.leadMs}, windowMs: 2000)`;
    const snippet = `${anchorCall}\n    .Note("${zhNote}", "${enNote}")\n    .UseCommand("${rec.command}");`;
    const fallbackCopy = text => {
      const ta = document.createElement('textarea');
      ta.value = text; ta.style.position = 'fixed'; ta.style.opacity = '0';
      document.body.appendChild(ta); ta.select();
      try { document.execCommand('copy'); } catch {}
      document.body.removeChild(ta);
    };
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(snippet).catch(() => fallbackCopy(snippet));
    } else {
      fallbackCopy(snippet);
    }
    S.showToastKey('toast.copiedSnippet', [], 'ok');
  };

  async function reparseScripts(reloadFromDisk = false) {
    if (!S.state.jobDoc || S.state.busy) return;
    const srv = S.state.serverState || {};
    beginBusy({ titleKey: reloadFromDisk ? 'busy.reloading' : 'busy.reparsing', blocking: false });
    try {
      await syncEncounterHashIfNeeded();
      const res = await apiJson('/api/parse-job', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          encounterJson: S.state.encounterDoc ? JSON.stringify(S.state.encounterDoc, null, 2) : null,
          jobJson: (!reloadFromDisk && S.state.jobDoc) ? JSON.stringify(S.state.jobDoc, null, 2) : null,
          jobPath: srv.job ? srv.job.path : null,
          scripts: reloadFromDisk ? null : S.state.scripts.map(s => ({ relativePath: s.relativePath, content: s.content })),
          reloadFromDisk: !!reloadFromDisk
        })
      });
      if (reloadFromDisk) {
        if (res.jobJson) S.state.jobDoc = JSON.parse(res.jobJson);
        if (Array.isArray(res.scripts)) {
          S.state.scripts = res.scripts.map(s => ({ relativePath: s.relativePath, content: s.content || '', path: s.path || '' }));
          if (!S.state.scripts.some(s => s.relativePath === S.state.activeScriptPath)) {
            S.state.activeScriptPath = S.state.scripts.length > 0 ? S.state.scripts[0].relativePath : '';
          }
        }
        S.state.jobDirty = false;
        updateHeaderIndicators();
      }
      S.state.projection = res.projection || null;
      S.state.parseDiagnostics = res.diagnostics || [];
      S.renderAll();
      const errCount = (S.state.parseDiagnostics || []).filter(d => String(d.severity || '').toLowerCase() === 'error').length;
      if (reloadFromDisk && errCount === 0) S.showToastKey('toast.reloadedOk', [], 'ok');
      else if (errCount === 0) S.showToastKey('toast.reparsedOk', [], 'ok');
      else {
        S.openDrawerTab('scripts');
        S.showToastKey('toast.reparsedErr', [errCount], 'err');
      }
    } catch (err) {
      S.showErrorToast(err);
    } finally {
      endBusy();
    }
  }

  async function runValidation(fastMode = true) {
    if ((!S.state.encounterDoc && !S.state.jobDoc) || S.state.busy) return;
    const isEncOnly = S.state.editMode === 'encounter';
    $('morePopover').classList.remove('open');
    beginBusy({
      titleKey: isEncOnly ? 'busy.validatingEnc' : (fastMode ? 'busy.validatingFast' : 'busy.validatingFull'),
      blocking: false
    });
    try {
      await syncEncounterHashIfNeeded();
      const report = await apiJson('/api/validate', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          encounterJson: S.state.encounterDoc ? JSON.stringify(S.state.encounterDoc, null, 2) : null,
          jobJson: (!isEncOnly && S.state.jobDoc) ? JSON.stringify(S.state.jobDoc, null, 2) : null,
          scripts: isEncOnly ? [] : S.state.scripts.map(s => ({ relativePath: s.relativePath, content: s.content })),
          levels: isEncOnly ? 'L1,L2' : 'all',
          fast: !isEncOnly && !!fastMode
        })
      });
      S.state.lastReport = report; renderReportTab(); S.openDrawerTab('report');
      const findings = report.findings || [];
      const errCount = findings.filter(f => String(f.severity || '').toLowerCase() === 'error').length;
      const warnCount = findings.filter(f => String(f.severity || '').toLowerCase() === 'warning').length;
      S.showToastKey(report.passed ? 'report.summaryPass' : 'report.summaryFail', [errCount, warnCount], report.passed ? 'ok' : 'err');
    } catch (err) {
      S.showErrorToast(err);
    } finally {
      endBusy();
    }
  }

  async function saveChanges(mode) {
    const isEncOnly = S.state.editMode === 'encounter', sendEnc = !!S.state.encounterDoc, sendJob = !isEncOnly && !!S.state.jobDoc;
    if ((!sendEnc && !sendJob) || S.state.busy) return;
    const editorEl = $('scriptEditor');
    const prevScriptPath = S.state.activeScriptPath;
    const prevScrollTop = editorEl ? editorEl.scrollTop : 0;
    const prevSelStart = editorEl ? editorEl.selectionStart : 0;
    const prevSelEnd = editorEl ? editorEl.selectionEnd : 0;
    const wasScriptsTab = S.state.activeTab === 'scripts';
    beginBusy({
      titleKey: mode === 'deploy' ? 'busy.deploying' : (sendJob ? 'busy.savingAndParsing' : 'busy.saving'),
      blocking: false
    });
    try {
      await syncEncounterHashIfNeeded();
      const srv = S.state.serverState || {};
      let deployRepo;
      if (mode === 'deploy') {
        deployRepo = 'local';
      }
      const savePayload = {
        mode, encounterJson: sendEnc ? JSON.stringify(S.state.encounterDoc, null, 2) : null,
        jobJson: sendJob ? JSON.stringify(S.state.jobDoc, null, 2) : null,
        encounterPath: srv.encounter ? srv.encounter.path : null, jobPath: sendJob && srv.job ? srv.job.path : null,
        scripts: sendJob ? S.state.scripts.map(s => ({ relativePath: s.relativePath, content: s.content })) : [], backup: true,
        repository: deployRepo
      };
      let res;
      try {
        res = await apiJson('/api/save', {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(savePayload)
        });
      } catch (saveErr) {
        if (mode === 'inplace' && saveErr && saveErr.errorCode === 'STUDIO-MANAGED-REPO-INPLACE') {
          const repoId = (saveErr.errorArgs && saveErr.errorArgs.repoId) || '';
          const msg = S.t('confirm.managedRepoOverwrite', repoId);
          if (window.confirm(msg)) {
            res = await apiJson('/api/save', {
              method: 'POST', headers: { 'Content-Type': 'application/json' },
              body: JSON.stringify(Object.assign({}, savePayload, { allowManagedRepoInPlace: true }))
            });
          } else {
            return;
          }
        } else {
          throw saveErr;
        }
      }
      if (sendEnc) S.state.encounterDirty = false;
      if (sendJob) S.state.jobDirty = false;
      if (res.validation) { S.state.lastReport = res.validation; }

      const skipStateParse = mode === 'inplace' && sendJob && (res.projection !== undefined || res.parseDiagnostics !== undefined);
      const nextSrv = await apiJson(skipStateParse ? '/api/state?skipParse=1' : '/api/state');
      S.state.serverState = nextSrv;

      let reparsedJob = false;
      if (sendJob) {
        if (mode === 'inplace') {
          const freshJobJson = res.jobJson || (nextSrv.job && nextSrv.job.json);
          if (freshJobJson) S.state.jobDoc = JSON.parse(freshJobJson);
          const freshScripts = Array.isArray(res.scripts) ? res.scripts : (Array.isArray(nextSrv.scripts) ? nextSrv.scripts : null);
          if (freshScripts) {
            S.state.scripts = freshScripts.map(s => ({ relativePath: s.relativePath, content: s.content || '', path: s.path || '' }));
            S.state.activeScriptPath = S.state.scripts.some(s => s.relativePath === prevScriptPath)
              ? prevScriptPath
              : (S.state.scripts.length > 0 ? S.state.scripts[0].relativePath : '');
          }
        }
        if (res.projection !== undefined || res.parseDiagnostics !== undefined || mode === 'inplace') {
          S.state.projection = res.projection ?? (mode === 'inplace' ? nextSrv.projection : S.state.projection) ?? null;
          S.state.parseDiagnostics = res.parseDiagnostics ?? (mode === 'inplace' ? nextSrv.parseDiagnostics : []) ?? [];
          reparsedJob = true;
        }
      }

      updateHeaderIndicators();
      S.renderAll();

      if (wasScriptsTab && editorEl && S.state.activeScriptPath === prevScriptPath) {
        requestAnimationFrame(() => {
          editorEl.scrollTop = prevScrollTop;
          $('scriptGutter').scrollTop = prevScrollTop;
          $('scriptBackdrop').scrollTop = prevScrollTop;
          try { editorEl.setSelectionRange(prevSelStart, prevSelEnd); } catch {}
        });
      }

      const savedCount = (res.savedPaths || []).length, bakCount = (res.backupPaths || []).length;
      const errCount = (S.state.parseDiagnostics || []).filter(d => String(d.severity || '').toLowerCase() === 'error').length;
      if (mode === 'deploy') {
        S.showToastKey('toast.deployed', [savedCount, bakCount], 'ok');
      } else if (reparsedJob && errCount > 0) {
        S.openDrawerTab('scripts');
        S.showToastKey('toast.reparsedErr', [errCount], 'err');
      } else if (reparsedJob) {
        S.showToastKey('toast.savedAndParsed', [savedCount], 'ok');
      } else {
        S.showToastKey('toast.saved', [savedCount, bakCount], 'ok');
      }
    } catch (err) {
      if (err.payload && err.payload.validation) { S.state.lastReport = err.payload.validation; renderReportTab(); S.openDrawerTab('report'); }
      S.showErrorToast(err);
    } finally {
      endBusy();
    }
  }

  function openRawModal(target) {
    if (target === 'job' && !S.state.jobDoc) target = 'encounter';
    if (target === 'encounter' && !S.state.encounterDoc) target = 'job';
    S.state.rawModalTarget = target;
    $('rawTabEncBtn').classList.toggle('active', target === 'encounter'); $('rawTabJobBtn').classList.toggle('active', target === 'job');
    $('rawTabEncBtn').disabled = !S.state.encounterDoc; $('rawTabJobBtn').disabled = !S.state.jobDoc;
    const doc = target === 'encounter' ? S.state.encounterDoc : S.state.jobDoc;
    $('rawJsonText').value = doc ? JSON.stringify(doc, null, 2) : '';
    $('morePopover').classList.remove('open'); $('rawModal').classList.add('open');
  }

  window.addEventListener('scroll', hideHelpTooltip, { passive: true });
  let resizeFitTimer = null;
  window.addEventListener('resize', () => {
    if (S.state.userZoomManual) return;
    clearTimeout(resizeFitTimer);
    resizeFitTimer = setTimeout(() => S.fitZoomToViewport(true), 120);
  });

  document.addEventListener('mouseover', ev => {
    const el = ev.target && ev.target.closest && ev.target.closest('[data-help]');
    if (!el) return;
    scheduleHelpForElement(el);
  });
  document.addEventListener('mouseout', ev => {
    const el = ev.target && ev.target.closest && ev.target.closest('[data-help]');
    if (!el) return;
    const toEl = ev.relatedTarget && ev.relatedTarget.closest && ev.relatedTarget.closest('[data-help]');
    if (toEl === el) return;
    hideHelpTooltip();
  });
  document.addEventListener('focusin', ev => {
    const el = ev.target && ev.target.closest && ev.target.closest('[data-help]');
    if (el) scheduleHelpForElement(el);
  });
  document.addEventListener('focusout', () => hideHelpTooltip());
  document.addEventListener('mousedown', () => hideHelpTooltip());
  document.addEventListener('click', ev => {
    hideHelpTooltip();
    if (!ev.target.closest('#filePopover') && !ev.target.closest('#btnFilePicker')) $('filePopover').classList.remove('open');
    if (!ev.target.closest('#morePopover') && !ev.target.closest('#btnMoreMenu')) $('morePopover').classList.remove('open');
  });

  $('btnFilePicker').addEventListener('click', ev => { ev.stopPropagation(); $('morePopover').classList.remove('open'); $('filePopover').classList.toggle('open'); });
  $('btnMoreMenu').addEventListener('click', ev => { ev.stopPropagation(); $('filePopover').classList.remove('open'); $('morePopover').classList.toggle('open'); });
  $('langSelect').addEventListener('change', () => {
    S.state.lang = S.normalizeLang($('langSelect').value);
    S.state.userToggledLangInSession = true;
    try { localStorage.setItem('ae4.studio.lang', S.state.lang); } catch {}
    hideHelpTooltip();
    S.renderAll();
  });

  $('modeCombinedBtn').addEventListener('click', () => setEditMode('combined'));
  $('modeEncounterBtn').addEventListener('click', () => setEditMode('encounter'));

  $('encSelect').addEventListener('change', () => {
    const nextEnc = $('encSelect').value;
    $('encPathInput').value = nextEnc;
    populateJobDropdown(false);
    if (nextEnc) {
      const curJob = $('jobSelect').value;
      const nextJob = curJob && curJob !== '__clear__' ? curJob : null;
      if (!nextJob) $('jobPathInput').value = '';
      loadFiles(nextEnc, nextJob, curJob === '__clear__');
    }
  });
  $('jobSelect').addEventListener('change', () => {
    const val = $('jobSelect').value;
    if (val === '__clear__') { $('jobPathInput').value = ''; loadFiles($('encPathInput').value.trim() || null, null, true); }
    else if (val) { $('jobPathInput').value = val; loadFiles($('encSelect').value || null, val, false); }
  });
  $('btnLoad').addEventListener('click', () => {
    const enc = $('encPathInput').value.trim() || null, job = $('jobPathInput').value.trim() || null;
    loadFiles(enc, job, !job && !!enc);
  });

  $('pathPreviewSelect').addEventListener('change', () => {
    const v = $('pathPreviewSelect').value;
    if (v === '') { S.state.viewMode = 'phase'; S.state.selectedPathIndex = -1; }
    else { S.state.viewMode = 'path'; S.state.selectedPathIndex = Number(v); }
    S.renderWorkspace();
    if (!S.state.userZoomManual) requestAnimationFrame(() => S.fitZoomToViewport(true));
  });

  $('btnAddPhase').addEventListener('click', S.addNewPhase);
  $('btnEditPhase').addEventListener('click', () => { if (S.getPhases().length > 0) S.selectItem({ lane: 'phase', phaseId: S.state.activePhaseId, key: `phase:${S.state.activePhaseId}` }); });

  $('zoomSlider').addEventListener('input', () => { S.state.userZoomManual = true; S.renderGantt(); });
  $('btnZoomIn').addEventListener('click', () => { S.state.userZoomManual = true; $('zoomSlider').value = String(Math.min(36, Number($('zoomSlider').value) + 2)); S.renderGantt(); });
  $('btnZoomOut').addEventListener('click', () => { S.state.userZoomManual = true; $('zoomSlider').value = String(Math.max(4, Number($('zoomSlider').value) - 2)); S.renderGantt(); });
  $('btnZoomFit').addEventListener('click', () => { S.state.userZoomManual = false; S.fitZoomToViewport(false); });

  $('btnValidate').addEventListener('click', () => runValidation(true));
  $('btnValidateFull').addEventListener('click', () => runValidation(false));
  $('btnReportRunFull').addEventListener('click', () => runValidation(false));
  $('btnReparseTop').addEventListener('click', () => reparseScripts(false));
  $('btnReloadTop').addEventListener('click', () => reparseScripts(true));
  $('btnReparseScripts').addEventListener('click', () => reparseScripts(false));
  $('btnReloadScripts').addEventListener('click', () => reparseScripts(true));
  $('btnSaveInplace').addEventListener('click', () => saveChanges('inplace'));
  $('btnDeploy').addEventListener('click', () => saveChanges('deploy'));
  $('btnUndo').addEventListener('click', undo);
  $('btnDeleteNode').addEventListener('click', S.deleteSelectedNode);
  $('btnToggleLock').addEventListener('click', S.toggleLockSelected);
  $('btnDeselect').addEventListener('click', () => S.selectItem(null));

  $('tableSearch').addEventListener('input', () => { S.state.tableQuery = $('tableSearch').value; S.renderTimelineTable(); });

  $('btnToggleDrawer').addEventListener('click', () => setDrawerOpen(!S.state.drawerOpen));
  document.querySelectorAll('.tab-btn').forEach(btn => btn.addEventListener('click', () => S.openDrawerTab(btn.dataset.tab)));

  $('scriptSelect').addEventListener('change', () => { S.state.activeScriptPath = $('scriptSelect').value; S.state.highlightedSpan = null; S.renderScriptsTab(); });
  $('scriptEditor').addEventListener('input', () => {
    const active = S.state.scripts.find(s => s.relativePath === S.state.activeScriptPath);
    if (active) { active.content = $('scriptEditor').value; S.markJobDirty(); }
    syncScriptCodeView();
  });
  $('scriptEditor').addEventListener('scroll', () => {
    $('scriptGutter').scrollTop = $('scriptEditor').scrollTop;
    $('scriptBackdrop').scrollTop = $('scriptEditor').scrollTop;
    $('scriptBackdrop').scrollLeft = $('scriptEditor').scrollLeft;
  });
  $('btnAddScript').addEventListener('click', () => {
    if (!S.state.jobDoc) return;
    let idx = S.state.scripts.length + 1;
    while (S.state.scripts.some(s => s.relativePath === `scripts/CustomPlan${idx}.cs`)) idx++;
    const rel = `scripts/CustomPlan${idx}.cs`;
    const phaseId = (S.state.activePhaseId && S.state.activePhaseId !== 'global') ? S.state.activePhaseId : 'p1';
    S.pushUndo();
    const content = `using AEAssist4.CombatRoutine.Contracts;\n\nnamespace TimelineScripts;\n\npublic sealed class CustomPlan${idx}Script : ITimelineJobScript\n{\n    public void Configure(ITimelineJobPlan plan)\n    {\n        plan.Phases("${phaseId}");\n        plan.OnMechanic("${phaseId}", 10001, occurrence: 1, TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)\n            .Note("自定义机制监听", "Custom mechanic watch")\n            .Run(OnMechanicCheck);\n    }\n\n    private static void OnMechanicCheck(in CombatFrame frame, ITimelineJobContext ctx)\n    {\n        // Inspect frame/facts and invoke ACR commands via ctx.InvokeCommand(...)\n    }\n}\n`;
    S.state.scripts.push({ relativePath: rel, content, path: '' });
    if (!Array.isArray(S.state.jobDoc.scripts)) S.state.jobDoc.scripts = [];
    if (!S.state.jobDoc.scripts.includes(rel)) S.state.jobDoc.scripts.push(rel);
    S.state.activeScriptPath = rel; S.state.highlightedSpan = null; S.markJobDirty(); S.renderAll(); S.openDrawerTab('scripts');
  });
  $('btnRemoveScript').addEventListener('click', () => { if (!S.state.activeScriptPath) return; S.pushUndo(); S.removeScriptByPath(S.state.activeScriptPath); S.state.highlightedSpan = null; S.markJobDirty(); S.renderAll(); });

  $('btnRawJson').addEventListener('click', () => openRawModal(S.state.editMode === 'encounter' ? 'encounter' : 'job'));
  $('rawTabEncBtn').addEventListener('click', () => openRawModal('encounter'));
  $('rawTabJobBtn').addEventListener('click', () => openRawModal('job'));
  $('btnCloseRawJson').addEventListener('click', () => $('rawModal').classList.remove('open'));
  $('rawModal').addEventListener('click', ev => { if (ev.target === $('rawModal')) $('rawModal').classList.remove('open'); });
  $('btnApplyRawJson').addEventListener('click', () => {
    try {
      const parsed = JSON.parse($('rawJsonText').value); S.pushUndo();
      if (S.state.rawModalTarget === 'encounter') { S.state.encounterDoc = parsed; S.markEncounterDirty(); }
      else { S.state.jobDoc = parsed; S.markJobDirty(); }
      $('rawModal').classList.remove('open'); S.renderAll(); S.showToast(t('toast.jsonApplied'), 'ok');
    } catch (e) { S.showToast(t('toast.jsonErr') + e.message, 'err'); }
  });

  document.addEventListener('keydown', ev => {
    const tag = ev.target && ev.target.tagName, isEditable = tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT';
    if ((ev.ctrlKey || ev.metaKey) && ev.key === 'Enter' && S.state.editMode === 'combined' && S.state.jobDoc) { ev.preventDefault(); reparseScripts(false); return; }
    if ((ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === 'z' && !isEditable) { ev.preventDefault(); undo(); return; }
    if ((ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === 's') { ev.preventDefault(); saveChanges('inplace'); return; }
    if (ev.key === 'Escape') {
      hideHelpTooltip(); $('filePopover').classList.remove('open'); $('morePopover').classList.remove('open'); $('rawModal').classList.remove('open');
      if (S.state.selected && !isEditable) S.selectItem(null);
      return;
    }
    if (isEditable || !S.state.selected) return;
    if (ev.key === 'ArrowLeft' || ev.key === 'ArrowRight') { ev.preventDefault(); S.nudgeSelectedMs((ev.key === 'ArrowRight' ? 1 : -1) * (ev.shiftKey ? 1000 : 100)); }
    else if (ev.key === 'Delete' || ev.key === 'Backspace') { ev.preventDefault(); S.deleteSelectedNode(); }
  });

  (async () => {
    applyStaticTranslations();
    beginBusy({ titleKey: 'busy.init', hintKey: 'busy.initHint', blocking: true });
    try {
      const srv = await apiJson('/api/state');
      applyServerState(srv);
      S.showToastKey('toast.connected', [], 'ok');
    } catch (err) {
      S.showErrorToast(err);
    } finally {
      endBusy();
    }
  })();
})();
