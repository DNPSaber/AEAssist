import { I18N, currentLang, toggleLanguage } from './studio-i18n.js';
import { state, $, showToast, apiGet } from './studio-shared.js';
import { resolveDutyPrimaryName } from './studio-flow-model.js';
import { renderFlowNodeForm } from './studio-flow-forms.js';
import {
  renderDutyPickerList,
  createNewFlowDraft,
  selectFlow,
  updateFlowHeaderAndDirty,
  renderZoneBar,
  renderFlowStepList,
  markFlowDirty,
  redrawFlowCanvas,
} from './studio-flow.js';
import { bindFlowEvents } from './studio-flow-input.js';
import { renderEncounterList, redrawEncounterCanvas, bindEncounterEvents } from './studio-encounter.js';
import { loadLatestReplay, bindReplayEvents } from './studio-replay.js';
import { redrawReplayCanvas, syncScrubber, stopPlayback } from './studio-player.js';
import { renderDiagJumpList } from './studio-review.js';
import { bindTimeline, renderTimeline } from './studio-timeline.js';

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
    renderFlowNodeForm(markFlowDirty);
    redrawFlowCanvas();
  } else {
    updateFlowHeaderAndDirty();
    renderZoneBar();
  }
  if (state.picker.open) renderDutyPickerList();
  if (state.replay.title) $('replay-stage-title').textContent = state.replay.title;
  if (state.activeTab === 'replay') redrawReplayCanvas();
  syncScrubber();
  renderDiagJumpList();
  renderTimeline();
}

function switchTab(tab) {
  if (!['flow', 'encounter', 'replay', 'timeline'].includes(tab)) return;
  if (tab !== 'replay') stopPlayback();
  state.activeTab = tab;
  document.querySelectorAll('.tab-btn').forEach(b => {
    const selected = b.getAttribute('data-tab') === tab;
    b.classList.toggle('active', selected);
    b.setAttribute('aria-selected', String(selected));
  });
  document.querySelectorAll('.tab-panel').forEach(p => p.classList.toggle('active', p.id === `tab-${tab}`));
  requestAnimationFrame(() => {
    if (tab === 'flow') redrawFlowCanvas();
    else if (tab === 'encounter') redrawEncounterCanvas();
    else if (tab === 'replay') redrawReplayCanvas();
    else if (tab === 'timeline') renderTimeline();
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
  return { tab, duty: hint, latest: (search.get('latest') || hash.get('latest')) === '1' };
}

async function applyUrlNavigation() {
  const nav = parseUrlNavigation();
  if (!nav) return;
  if (nav.tab) switchTab(nav.tab);
  if (nav.tab === 'replay' && nav.latest) await loadLatestReplay();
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

function bindEvents() {
  document.querySelectorAll('.tab-btn').forEach(btn => {
    btn.addEventListener('click', () => switchTab(btn.getAttribute('data-tab')));
  });
  window.addEventListener('hashchange', applyUrlNavigation);

  $('btn-lang').addEventListener('click', () => {
    toggleLanguage();
    applyI18n();
  });
  $('btn-reload-index').addEventListener('click', () => loadIndex(true));

  bindFlowEvents(switchTab, loadIndex);
  bindEncounterEvents(loadIndex);
  bindReplayEvents();
  bindTimeline(switchTab);

  window.addEventListener('resize', () => {
    if (state.activeTab === 'flow') redrawFlowCanvas();
    else if (state.activeTab === 'encounter') redrawEncounterCanvas();
    else if (state.activeTab === 'replay') redrawReplayCanvas();
    else if (state.activeTab === 'timeline') renderTimeline();
  });
}

applyI18n();
bindEvents();
const initialNav = parseUrlNavigation();
if (initialNav?.tab) switchTab(initialNav.tab);
if (initialNav?.tab === 'replay' && initialNav.latest) loadLatestReplay();
if (initialNav?.duty) state.pendingDutyHint = initialNav.duty;
loadIndex(false);
