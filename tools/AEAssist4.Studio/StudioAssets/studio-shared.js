const authToken = document.querySelector('meta[name="ae-studio-token"]')?.content || '';

export const state = {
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
    inputPath: null,
    revision: 0,
    playheadMs: 0,
    durationMs: 0,
    review: [],
    solverDecisions: [],
    rawKind: 'combatlog',
    frames: [],
    frameIdx: 0,
    playing: false,
    timerId: null,
    speed: 1,
    diagTab: 'review',
    unplannedHits: [],
    guardFallbacks: [],
    slotRebinds: [],
    landmarks: [],
    highlightHit: null,
    scorecard: null,
  },
};

export const $ = (id) => document.getElementById(id);

export function showToast(msg, kind = 'info') {
  const el = $('toast');
  el.textContent = msg;
  el.className = `toast ${kind}`;
  clearTimeout(el._t);
  el._t = setTimeout(() => el.classList.add('hidden'), 3400);
}

export async function apiGet(url) {
  const res = await fetch(url);
  const data = await res.json();
  if (!res.ok) throw new Error(data.error || `HTTP ${res.status}`);
  return data;
}

export const MAX_REPLAY_UPLOAD_BYTES = 64 * 1024 * 1024;

export async function apiWrite(method, url, body) {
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

export function round3(v) {
  const n = Number(v);
  return Number.isFinite(n) ? Math.round(n * 1000) / 1000 : 0;
}

export function formatMs(ms) {
  const total = Math.max(0, Math.round(ms));
  const m = Math.floor(total / 60000);
  const s = Math.floor((total % 60000) / 1000);
  const rem = total % 1000;
  return `${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}.${String(rem).padStart(3, '0')}`;
}

export function escapeHtml(s) {
  return String(s ?? '').replace(/[&<>"']/g, ch => ({
    '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;',
  }[ch]));
}

export function replaySource() {
  return state.replay.inputPath
    ? { inputPath: state.replay.inputPath }
    : { inputContent: state.replay.rawText };
}

export async function downloadArchive(url, body, filename) {
  const response = await fetch(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-Studio-Token': authToken },
    body: JSON.stringify(body),
  });
  if (!response.ok) {
    const data = await response.json().catch(() => ({}));
    throw new Error(data.error || "HTTP " + response.status);
  }
  const link = document.createElement('a');
  link.href = URL.createObjectURL(await response.blob());
  link.download = filename;
  link.click();
  setTimeout(() => URL.revokeObjectURL(link.href), 1000);
}
