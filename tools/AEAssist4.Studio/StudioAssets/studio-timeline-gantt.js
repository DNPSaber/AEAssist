import { $, formatMs } from './studio-shared.js';
import { tr } from './studio-i18n.js';

export const caption = key => tr('axis.' + key);
const estimatedLoss = item => ['hp-delta', 'hp-peak', 'party-hp-delta', 'party-hp-peak'].includes(item.evidence);

export function bounds(draft, item) {
  if (item.key) return [item.minMs, item.maxMs];
  if (item.actionId !== undefined)
    return [0, draft.durationMs - Math.max(1, item.castMs, item.impactOffsetMs)];
  const index = draft.phases.indexOf(item);
  if (index <= 0) return [0, 0];
  return [draft.phases[index - 1].atMs + 1, (draft.phases[index + 1]?.atMs ?? draft.durationMs) - 1];
}

export function snapAt(draft, item, atMs, snap = 1) {
  const [min, max] = bounds(draft, item);
  return Math.max(min, Math.min(max, Math.round(atMs / snap) * snap));
}

function element(tag, style, text) {
  const el = document.createElement(tag);
  el.className = style;
  if (text) el.textContent = text;
  return el;
}

function drawItem(row, item, draft, scale, label, selected, locked, onChange, level) {
  const block = element('button', 'axis-block', label);
  block.classList.toggle('selected', selected === item);
  block.classList.toggle('high', item.severity === 'High' || item.severity === 'Lethal');
  block.classList.toggle('estimated', ['targetable', 'damage-peak'].includes(item.evidence) || estimatedLoss(item));
  block.dataset.kind = item.kind || 'phase';
  const [min, max] = bounds(draft, item);
  const editable = !locked && min < max;
  const phase = draft.phases.indexOf(item);
  const duration = phase >= 0
    ? (draft.phases[phase + 1]?.atMs ?? draft.durationMs) - item.atMs
    : item.durationMs ?? Math.max(item.castMs, item.impactOffsetMs);
  block.disabled = locked;
  block.style.top = 5 + 28 * level + 'px';
  block.style.left = item.atMs * scale + 'px';
  block.style.width = Math.max(12, duration * scale - 1) + 'px';
  if (duration * scale < 40) block.textContent = '';
  block.title = formatMs(item.atMs) + ' · ' + label;
  block.setAttribute('aria-label', block.title);
  if (editable) {
    block.addEventListener('pointerdown', event => {
      if (event.button !== 0 || !event.isPrimary) return;
      block.setPointerCapture(event.pointerId);
      const x = event.clientX;
      let at = item.atMs;
      block.classList.add('dragging');
      block.onpointermove = move => {
        if (Math.abs(move.clientX - x) < 3) at = item.atMs;
        else at = snapAt(draft, item, item.atMs + (move.clientX - x) / scale, 100);
        block.style.left = at * scale + 'px';
        block.textContent = formatMs(at);
      };
      const finish = cancel => {
        block.onpointermove = block.onpointerup = block.onpointercancel = block.onlostpointercapture = null;
        block.classList.remove('dragging');
        if (block.hasPointerCapture(event.pointerId)) block.releasePointerCapture(event.pointerId);
        onChange(item, cancel ? item.atMs : at);
      };
      block.onpointerup = () => finish(false);
      block.onpointercancel = block.onlostpointercapture = () => finish(true);
    });
  }
  block.addEventListener('click', event => {
    if (!editable || event.detail === 0) onChange(item, item.atMs);
  });
  row.append(block);
}

export function drawTimeline({ draft, windows, selected, busy }, onChange) {
  const view = $('axis-gantt');
  const oldX = view.scrollLeft, oldY = view.scrollTop;
  if (!draft) {
    $('axis-events').replaceChildren();
    view.replaceChildren(element('p', 'axis-empty', caption('empty')));
    return;
  }

  const scale = Math.max((view.clientWidth - 114) / draft.durationMs, Number($('axis-zoom').value) / 1000);
  const canvas = element('div', 'axis-tracks');
  const width = draft.durationMs * scale;
  canvas.style.width = width + 114 + 'px';
  const addRow = (name, kind) => {
    const row = element('div', 'axis-row');
    row.dataset.track = kind;
    const track = element('div', 'axis-track');
    row.append(element('div', 'axis-label', name), track);
    canvas.append(row);
    return track;
  };

  const ruler = addRow('mm:ss', 'ticks');
  const step = [1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 1800].find(n => n * 1000 * scale >= 72) || 3600;
  canvas.style.setProperty('--axis-spacing', scale * step * 1000 + 'px');
  for (let sec = 0; sec * 1000 < draft.durationMs; sec += step) {
    const tick = element('span', 'axis-tick', formatMs(sec * 1000).split('.')[0]);
    tick.style.left = sec * 1000 * scale + 'px';
    ruler.append(tick);
  }

  const phases = addRow(caption('phase'), 'phase');
  draft.phases.forEach((item, i) => drawItem(phases, item, draft, scale, 'P' + (i + 1), selected, busy, onChange, 0));
  for (const kind of ['Raidwide', 'TankBuster', 'MultiHit', 'Mechanic', 'mitigation', 'burst', 'hold']) {
    const items = [...draft.events, ...windows].filter(e => e.kind === kind).sort((a, b) => a.atMs - b.atMs);
    if (!items.length && !['Mechanic', 'mitigation', 'burst'].includes(kind)) continue;
    const row = addRow(caption(kind), kind);
    const ends = [];
    for (const item of items) {
      const start = item.atMs * scale;
      let level = ends.findIndex(end => end + 2 <= start);
      if (level < 0) level = ends.length;
      ends[level] = start + Math.max(12, (item.durationMs ?? Math.max(item.castMs, item.impactOffsetMs)) * scale);
      drawItem(row, item, draft, scale, item.name || item.command, selected, busy, onChange, level);
    }
    row.style.minHeight = 8 + 28 * Math.max(1, ends.length) + 'px';
  }
  view.replaceChildren(canvas);
  view.scrollLeft = oldX;
  view.scrollTop = oldY;
  drawEventRows(draft, windows, selected, busy, onChange);
}

function drawEventRows(draft, windows, selected, busy, onChange) {
  const view = $('axis-events');
  const list = document.createElement('div');
  const previous = view.scrollTop;
  const items = [...draft.events, ...windows].sort((a, b) => a.atMs - b.atMs);
  const header = element('div', 'axis-event-row axis-event-head');
  for (const key of ['time', 'kind', 'name', 'severity', 'peak'])
    header.append(element('span', '', caption(key)));
  list.append(header);
  let selection;
  for (const item of items) {
    const row = element('button', 'axis-event-row');
    row.classList.toggle('selected', item === selected);
    if (item === selected) selection = row;
    row.disabled = busy;
    const id = '#' + item.actionId;
    const label = item.actionId === undefined ? item.command : !item.name || item.name === id ? id : item.name + ' · ' + id;
    const risk = ['Lethal', 'High'].includes(item.severity) ? 'risk' : '';
    const damage = item.peakDamage ? (estimatedLoss(item) ? '≈ ' : '') + item.peakDamage : '—';
    row.append(element('span', 'mono', String(item.atMs)), element('span', '', caption(item.kind)),
      element('span', '', label), element('span', risk, item.severity
        ? (item.evidence === 'damage-peak' ? '≈ ' : '') + caption(item.severity) : '—'),
      element('span', risk, damage));
    row.title = formatMs(item.atMs) + ' · ' + label;
    row.onclick = () => onChange(item, item.atMs);
    list.append(row);
  }
  view.replaceChildren(list);
  view.scrollTop = previous;
  if (selection && (selection.offsetTop < previous + 28 || selection.offsetTop > previous + view.clientHeight - 30))
    view.scrollTop = Math.max(0, selection.offsetTop - view.clientHeight / 2);
}
