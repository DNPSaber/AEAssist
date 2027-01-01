import { state, $, formatMs } from './studio-shared.js';
import { tr } from './studio-i18n.js';
import { renderReplayCanvas, renderGanttCanvas } from './studio-replay-canvas.js';
import { renderScene, bindOrbit } from './studio-replay-scene.js';

const replay = state.replay;

export function durationMs() {
  return Math.max(replay.durationMs || 0, replay.frames.at(-1)?.atMs || 0);
}

export function frameAt(frames, time) {
  let lo = 0, hi = frames.length;
  while (lo < hi) {
    const mid = (lo + hi) >>> 1;
    if (frames[mid].atMs <= time) lo = mid + 1;
    else hi = mid;
  }
  return Math.max(0, lo - 1);
}

// Interpolate short gaps only. Step changes preserve teleports and sparse observations.
export function sampleFrame(frames, index, time) {
  const frame = frames[index];
  if (!frame) return null;
  const actors = frame.actors || [];
  const draw = { ...frame, atMs: time,
    actors: frame.clientActorId == null ? actors : actors.filter(a => a.id !== frame.clientActorId),
    hazards: (frame.hazards || []).filter(h => h.expiresAtMs == null || time < h.expiresAtMs) };
  const next = frames[index + 1], span = next?.atMs - frame.atMs;
  if (!next || span <= 0 || span > 1500 || time <= frame.atMs) return draw;
  const fraction = Math.min(1, (time - frame.atMs) / span);
  const mix = (x, y) => x + (y - x) * fraction;
  const near = (x, z, bx, bz) => Math.hypot(x - bx, z - bz) < 30;
  const heading = (a, b) => Number.isFinite(a) && Number.isFinite(b)
    ? a + Math.atan2(Math.sin(b - a), Math.cos(b - a)) * fraction : a;
  if (frame.clientActorId === next.clientActorId && near(frame.clientX, frame.clientZ, next.clientX, next.clientZ)) {
    draw.clientX = mix(frame.clientX, next.clientX);
    draw.clientZ = mix(frame.clientZ, next.clientZ);
    draw.clientFacingRad = heading(frame.clientFacingRad, next.clientFacingRad);
  }
  if (near(frame.ghostX, frame.ghostZ, next.ghostX, next.ghostZ)) {
    draw.ghostX = mix(frame.ghostX, next.ghostX);
    draw.ghostZ = mix(frame.ghostZ, next.ghostZ);
    draw.ghostFacingRad = heading(frame.ghostFacingRad, next.ghostFacingRad);
  }
  const poses = new Map((next.actors || []).map(a => [a.id, a]));
  draw.actors = draw.actors.map(actor => {
    const p = poses.get(actor.id);
    if (!p || !near(actor.x, actor.z, p.x, p.z)) return actor;
    return { ...actor, x: mix(actor.x, p.x), z: mix(actor.z, p.z), facing: heading(actor.facing, p.facing) };
  });
  return draw;
}

export function stopPlayback() {
  replay.playing = false;
  if (replay.timerId != null) cancelAnimationFrame(replay.timerId);
  replay.timerId = null;
  $('btn-replay-play').textContent = tr('replay.play');
}

export function jumpReplayToMs(targetMs, halt = true) {
  if (halt) stopPlayback();
  replay.playheadMs = Math.max(0, Math.min(durationMs(), targetMs));
  replay.frameIdx = frameAt(replay.frames, replay.playheadMs);
  syncScrubber();
  redrawReplayCanvas();
}

export function syncScrubber() {
  const scrub = $('replay-scrubber');
  scrub.max = String(durationMs());
  scrub.value = String(Math.round(replay.playheadMs));
  $('replay-time-label').textContent = formatMs(replay.playheadMs);
  $('replay-frame-label').textContent = (replay.frames.length ? replay.frameIdx + 1 : 0) + ' / ' + replay.frames.length;
  $('btn-replay-play').textContent = tr(replay.playing ? 'replay.pause' : 'replay.play');
}

export function redrawReplayCanvas() {
  const canvas = $('replay-canvas');
  const hit = replay.highlightHit && Math.abs(replay.playheadMs - replay.highlightHit.atMs) < 800
    ? replay.highlightHit : null;
  const sampled = sampleFrame(replay.frames, replay.frameIdx, replay.playheadMs);
  if ($('replay-view').value === '3d' && sampled) {
    renderScene(canvas, sampled, hit, replay.waymarks);
  } else {
    renderReplayCanvas(canvas, replay.frames, replay.frameIdx, hit, replay.waymarks || null, sampled, replay.mode === 'tape');
  }
  replay.ganttPins = renderGanttCanvas($('replay-gantt-canvas'), replay.gantt, replay.anomalies || [],
    durationMs(), replay.playheadMs);
}

function togglePlay() {
  if (replay.playing) return stopPlayback();
  if (!durationMs()) return;
  if (replay.playheadMs >= durationMs()) jumpReplayToMs(0);
  replay.playing = true;
  $('btn-replay-play').textContent = tr('replay.pause');
  let last = performance.now();
  const tick = now => {
    if (!replay.playing) return;
    if (state.activeTab !== 'replay' || document.hidden) return stopPlayback();
    jumpReplayToMs(replay.playheadMs + Math.max(0, now - last) * replay.speed, false);
    if (replay.playheadMs >= durationMs()) return stopPlayback();
    last = now;
    replay.timerId = requestAnimationFrame(tick);
  };
  replay.timerId = requestAnimationFrame(tick);
}

export function bindPlayer() {
  $('btn-replay-play').addEventListener('click', togglePlay);
  const step = delta => {
    const target = Math.max(0, Math.min(replay.frames.length - 1, replay.frameIdx + delta));
    jumpReplayToMs(replay.frames[target]?.atMs || 0);
  };
  $('btn-replay-prev').addEventListener('click', () => step(-1));
  $('btn-replay-next').addEventListener('click', () => step(1));
  $('replay-speed').addEventListener('change', e => { replay.speed = Number(e.target.value) || 1; });
  $('replay-scrubber').addEventListener('input', e => jumpReplayToMs(Number(e.target.value) || 0));
  $('replay-view').addEventListener('change', redrawReplayCanvas);
  document.addEventListener('visibilitychange', () => { if (document.hidden) stopPlayback(); });
  bindOrbit($('replay-canvas'), redrawReplayCanvas);
}
