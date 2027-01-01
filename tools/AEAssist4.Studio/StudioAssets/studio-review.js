import { state, $, formatMs, escapeHtml, replaySource, downloadArchive, showToast } from './studio-shared.js';
import { tr } from './studio-i18n.js';
import { jumpReplayToMs, durationMs } from './studio-player.js';

const replay = state.replay;

function decisionText(plan) {
  if (!plan) return tr('replay.noDecision');
  const dest = Number.isFinite(plan.x) && Number.isFinite(plan.z) ?
    ' → (' + plan.x.toFixed(1) + ', ' + plan.z.toFixed(1) + ')' : '';
  return [formatMs(plan.atMs), plan.kind + dest, plan.reason].filter(Boolean).join(' · ');
}

export function chooseRange(time) {
  const end = replay.inputDuration || durationMs();
  const from = Math.max(0, Math.round(time) - 5000);
  $('fixture-from').value = String(Math.min(from, Math.max(0, end - 1)));
  $('fixture-to').value = String(Math.min(end, Math.round(time) + 5000));
}

export function showIncident(item, tab) {
  replay.highlightHit = tab === 'hits' ? item :
    replay.unplannedHits.find(hit => hit.atMs === item.atMs && hit.actionId === item.actionId) || null;
  jumpReplayToMs(item.atMs);
  chooseRange(item.atMs);
  if (item.kind === 'gcd-gap' && item.gapMs) {
    $('fixture-from').value = String(Math.max(0, item.atMs - 7000));
    $('fixture-to').value = String(Math.min(replay.inputDuration || durationMs(), (item.endMs || item.atMs) + 3000));
  }
}

export function updateDiagCounts() {
  const counts = {
    review: replay.review, solver: replay.solverDecisions, hits: replay.unplannedHits,
    guard: replay.guardFallbacks, rebind: replay.slotRebinds, bb: replay.landmarks,
  };
  for (const [key, rows] of Object.entries(counts)) $('cnt-' + key).textContent = String(rows.length);
  replay.diagTab = Object.keys(counts).find(key => counts[key].length > 0) || 'review';
  $('replay-diag-tabs').querySelectorAll('.pill').forEach(btn =>
    btn.classList.toggle('active', btn.dataset.dtab === replay.diagTab));
  $('btn-raw-replay').disabled = replay.rawKind === 'trace' || !replay.inputDuration;
  $('fixture-export').hidden = replay.rawKind !== 'combatlog' || !replay.inputDuration;
}

export function renderDiagJumpList() {
  const list = $('replay-diag-list');
  list.replaceChildren();
  const tab = replay.diagTab;
  const rows = ({
    review: replay.review, solver: replay.solverDecisions, hits: replay.unplannedHits,
    guard: replay.guardFallbacks, rebind: replay.slotRebinds, bb: replay.landmarks,
  })[tab] || [];

  if (!rows.length) {
    list.textContent = tr('replay.none');
    return;
  }
  const tiedPlans = new Set(replay.review.map(it => it.decision?.atMs));
  for (const item of rows) {
    const button = document.createElement('button');
    button.className = 'list-item' + (tab === 'review' || tab === 'hits' || (tab === 'solver' && tiedPlans.has(item.atMs)) ? ' incident' : '');
    let title, sub;
    const time = formatMs(item.atMs);
    if (tab === 'review') {
      title = tr('replay.' + item.kind) + (item.actionId ? ' · #' + item.actionId : '');
      sub = [time, item.gapMs ? (item.gapMs / 1000).toFixed(2) + 's' : null, item.reason].filter(Boolean).join(' · ');
    } else if (tab === 'solver') {
      title = item.kind;
      sub = decisionText(item);
    } else if (tab === 'hits') {
      title = item.actionName + ' (#' + item.actionId + ')';
      sub = [time, 'DMG ' + item.damage, item.mechanicHint].filter(Boolean).join(' · ');
    } else if (tab === 'guard') {
      title = item.reason + ' (' + item.elapsedMs + 'ms / ' + item.budgetMs + 'ms)';
      sub = time + ' · breaches=' + item.breaches;
    } else if (tab === 'rebind') {
      title = item.mechanic + ': ' + item.oldSlot + ' → ' + item.newSlot;
      sub = time + ' · ' + item.reason;
    } else {
      title = item.label + ' (' + item.key + ')';
      sub = time + ' · ' + (item.valueSummary || '');
    }
    button.innerHTML = '<span class="list-item-key">' + escapeHtml(title) + '</span>' +
      '<span class="list-item-sub">' + escapeHtml(sub) + '</span>';
    if (tab === 'review') {
      const detail = document.createElement('span');
      detail.className = 'solver-detail';
      detail.textContent = decisionText(item.decision);
      button.appendChild(detail);
    }
    button.addEventListener('click', () => {
      list.querySelector('.selected')?.classList.remove('selected');
      button.classList.add('selected');
      showIncident(item, tab);
    });
    list.appendChild(button);
  }
}

export async function exportFixture() {
  const fromMs = $('fixture-from').valueAsNumber, toMs = $('fixture-to').valueAsNumber;
  if (![fromMs, toMs].every(Number.isSafeInteger) || fromMs < 0 || fromMs >= toMs || toMs > replay.inputDuration) {
    showToast(tr('fixture.range'), 'error');
    return;
  }
  const button = $('btn-export-fixture');
  button.disabled = true;
  try {
    await downloadArchive('/api/replay/fixture', { ...replaySource(), fromMs, toMs }, 'fixture-' + fromMs + '-' + toMs + '.zip');
  } catch (e) {
    showToast(e.message, 'error');
  } finally {
    button.disabled = false;
  }
}
