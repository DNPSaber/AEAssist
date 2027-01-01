import { tr } from './studio-i18n.js';
import { ROLE_COLORS, setupHiDpiCanvas, drawActorLabels, drawGrid } from './studio-canvas.js';

const WAYMARK_SLOTS = [
  { key: 'A', label: 'A', color: '#ef4444', shape: 'circle' },
  { key: 'B', label: 'B', color: '#eab308', shape: 'circle' },
  { key: 'C', label: 'C', color: '#3b82f6', shape: 'circle' },
  { key: 'D', label: 'D', color: '#a855f7', shape: 'circle' },
  { key: 'One', label: '1', color: '#ef4444', shape: 'square' },
  { key: 'Two', label: '2', color: '#eab308', shape: 'square' },
  { key: 'Three', label: '3', color: '#3b82f6', shape: 'square' },
  { key: 'Four', label: '4', color: '#a855f7', shape: 'square' },
];

export function renderReplayCanvas(canvas, frames, frameIdx, highlightHit, waymarks, sampled, noPositions) {
  const { ctx, w, h } = setupHiDpiCanvas(canvas);
  ctx.clearRect(0, 0, w, h);
  drawGrid(ctx, w, h);

  if (!Array.isArray(frames) || frames.length === 0) {
    ctx.fillStyle = '#64748b';
    ctx.font = '13px system-ui, sans-serif';
    ctx.textAlign = 'center';
    ctx.fillText(noPositions ? tr('replay.noPositions') : tr('replay.dropPrompt'), w / 2, h / 2);
    return;
  }

  const frame = sampled ?? frames[Math.max(0, Math.min(frames.length - 1, frameIdx))];

  let minX = Infinity, maxX = -Infinity, minZ = Infinity, maxZ = -Infinity;
  const expand = (x, z, pad = 0) => {
    if (!Number.isFinite(x) || !Number.isFinite(z)) return;
    minX = Math.min(minX, x - pad);
    maxX = Math.max(maxX, x + pad);
    minZ = Math.min(minZ, z - pad);
    maxZ = Math.max(maxZ, z + pad);
  };
  expand(frame.clientX, frame.clientZ, 2);
  if (Number.isFinite(frame.ghostX) && Number.isFinite(frame.ghostZ)) expand(frame.ghostX, frame.ghostZ, 2);
  (frame.actors || []).forEach(a => expand(a.x, a.z, 2));
  (frame.hazards || []).forEach(hz => expand(hz.x, hz.z, hz.param1 || 6));
  (frame.landmarks || []).forEach(lm => {
    if (lm.x != null && lm.z != null) expand(lm.x, lm.z, 2);
  });
  if (waymarks) {
    WAYMARK_SLOTS.forEach(s => {
      const slot = waymarks[s.key] || waymarks[s.key.toLowerCase()];
      if (slot && (slot.Active || slot.active)) expand(slot.X ?? slot.x, slot.Z ?? slot.z, 2);
    });
  }
  if (frame.targetX != null && frame.targetZ != null) expand(frame.targetX, frame.targetZ, 2);
  if (!Number.isFinite(minX) || !Number.isFinite(maxX) || !Number.isFinite(minZ) || !Number.isFinite(maxZ)) {
    minX = -20; maxX = 20; minZ = -20; maxZ = 20;
  }

  const cx = (minX + maxX) * 0.5;
  const cz = (minZ + maxZ) * 0.5;
  const halfSpan = Math.max(22, (maxX - minX) * 0.55 + 6, (maxZ - minZ) * 0.55 + 6);
  const scale = Math.max(1e-4, Math.min(w, h) * 0.42 / halfSpan);
  const toScreen = (wx, wz) => ({
    x: w * 0.5 + (wx - cx) * scale,
    y: h * 0.5 + (wz - cz) * scale,
  });

  const centerPt = toScreen(cx, cz);
  ctx.strokeStyle = 'rgba(148, 163, 184, 0.22)';
  ctx.lineWidth = 1.5;
  ctx.beginPath();
  ctx.arc(centerPt.x, centerPt.y, 20 * scale, 0, Math.PI * 2);
  ctx.stroke();

  (frame.hazards || []).forEach(hz => {
    const p = toScreen(hz.x, hz.z);
    ctx.save();
    ctx.fillStyle = 'rgba(239, 68, 68, 0.24)';
    ctx.strokeStyle = 'rgba(248, 113, 113, 0.85)';
    ctx.lineWidth = 1.8;

    const kind = (hz.kind || 'Circle').toLowerCase();
    if (kind === 'donut') {
      const outer = Math.max(6, (Number.isFinite(hz.param1) ? hz.param1 : 12) * scale);
      const rawInner = Math.max(2, (Number.isFinite(hz.param2) ? hz.param2 : 5) * scale);
      const inner = Math.min(rawInner, Math.max(1, outer - 1));
      ctx.beginPath();
      ctx.arc(p.x, p.y, outer, 0, Math.PI * 2);
      ctx.arc(p.x, p.y, inner, 0, Math.PI * 2, true);
      ctx.fill('evenodd');
      ctx.beginPath();
      ctx.arc(p.x, p.y, outer, 0, Math.PI * 2);
      ctx.stroke();
    } else if (kind === 'rect' || kind === 'line') {
      const len = Math.max(8, (hz.param1 || 20) * scale);
      const hw = Math.max(4, (hz.param2 || 4) * scale);
      ctx.translate(p.x, p.y);
      ctx.rotate(Math.PI - (hz.facing || 0));
      ctx.fillRect(-hw, -len, hw * 2, len);
      ctx.strokeRect(-hw, -len, hw * 2, len);
    } else if (kind === 'cone') {
      const r = Math.max(8, (hz.param1 || 15) * scale);
      const halfAngle = Math.max(0.1, Math.min(Math.PI, hz.param2 || (Math.PI / 4)));
      const base = Math.PI / 2 - (hz.facing || 0);
      ctx.beginPath();
      ctx.moveTo(p.x, p.y);
      ctx.arc(p.x, p.y, r, base - halfAngle, base + halfAngle);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
    } else if (kind === 'cross') {
      const len = Math.max(8, (hz.param1 || 20) * scale);
      const hw = Math.max(3, (hz.param2 || 3) * scale);
      ctx.translate(p.x, p.y);
      ctx.rotate(Math.PI - (hz.facing || 0));
      ctx.fillRect(-hw, -len, hw * 2, len * 2);
      ctx.fillRect(-len, -hw, len * 2, hw * 2);
      ctx.strokeRect(-hw, -len, hw * 2, len * 2);
      ctx.strokeRect(-len, -hw, len * 2, hw * 2);
    } else if (kind === 'polygon' && Array.isArray(hz.vertices) && hz.vertices.length >= 3) {
      ctx.beginPath();
      hz.vertices.forEach((v, idx) => {
        const vp = toScreen(v.x ?? v[0] ?? 0, v.z ?? v[1] ?? 0);
        if (idx === 0) ctx.moveTo(vp.x, vp.y);
        else ctx.lineTo(vp.x, vp.y);
      });
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
    } else {
      const r = Math.max(6, (hz.param1 || 6) * scale);
      ctx.beginPath();
      ctx.arc(p.x, p.y, r, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();
    }
    ctx.restore();
  });

  if (waymarks) {
    WAYMARK_SLOTS.forEach(s => {
      const slot = waymarks[s.key] || waymarks[s.key.toLowerCase()];
      if (!slot || !(slot.Active || slot.active)) return;
      const p = toScreen(slot.X ?? slot.x, slot.Z ?? slot.z);
      ctx.save();
      ctx.strokeStyle = s.color;
      ctx.fillStyle = `${s.color}28`;
      ctx.lineWidth = 2;
      if (s.shape === 'circle') {
        ctx.beginPath();
        ctx.arc(p.x, p.y, 10, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();
      } else {
        ctx.fillRect(p.x - 9, p.y - 9, 18, 18);
        ctx.strokeRect(p.x - 9, p.y - 9, 18, 18);
      }
      ctx.fillStyle = '#f8fafc';
      ctx.font = 'bold 10px ui-monospace, monospace';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.fillText(s.label, p.x, p.y);
      ctx.restore();
    });
  }

  (frame.landmarks || []).forEach(lm => {
    if (lm.x == null || lm.z == null) return;
    const p = toScreen(lm.x, lm.z);
    ctx.save();
    ctx.strokeStyle = '#facc15';
    ctx.fillStyle = 'rgba(250, 204, 21, 0.2)';
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.arc(p.x, p.y, Math.max(8, 2.0 * scale), 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();
    ctx.fillStyle = '#fef08a';
    ctx.font = 'bold 10px ui-monospace, monospace';
    ctx.textAlign = 'center';
    ctx.fillText(lm.label || lm.key || 'LM', p.x, p.y - 12);
    ctx.restore();
  });

  const startTrail = Math.max(0, frameIdx - 40);
  if (frameIdx > startTrail) {
    ctx.save();
    ctx.strokeStyle = 'rgba(56, 189, 248, 0.5)';
    ctx.lineWidth = 2;
    ctx.beginPath();
    for (let i = startTrail; i <= frameIdx; i++) {
      const tp = toScreen(frames[i].clientX, frames[i].clientZ);
      if (i === startTrail) ctx.moveTo(tp.x, tp.y);
      else ctx.lineTo(tp.x, tp.y);
    }
    ctx.stroke();
    ctx.restore();
  }

  const labels = [];
  (frame.actors || []).forEach(a => {
    const p = toScreen(a.x, a.z);
    const isBoss = (a.kind || '').toLowerCase() === 'boss';
    ctx.save();
    ctx.beginPath();
    ctx.arc(p.x, p.y, isBoss ? 12 : 7, 0, Math.PI * 2);
    ctx.fillStyle = isBoss ? 'rgba(239, 68, 68, 0.85)' : (a.alive === false ? 'rgba(100, 116, 139, 0.5)' : (ROLE_COLORS[a.pos] || '#94a3b8'));
    ctx.fill();
    ctx.strokeStyle = '#0b1120';
    ctx.lineWidth = 1.5;
    ctx.stroke();

    labels.push({ text: isBoss ? 'BOSS' : (a.pos || `#${a.id}`), x: p.x, y: p.y - (isBoss ? 16 : 11) });
    ctx.restore();
  });

  const selfPt = toScreen(frame.clientX, frame.clientZ);
  if (frame.targetX != null && frame.targetZ != null) {
    const tgtPt = toScreen(frame.targetX, frame.targetZ);
    ctx.save();
    ctx.setLineDash([4, 4]);
    ctx.strokeStyle = '#22c55e';
    ctx.lineWidth = 1.6;
    ctx.beginPath();
    ctx.moveTo(selfPt.x, selfPt.y);
    ctx.lineTo(tgtPt.x, tgtPt.y);
    ctx.stroke();
    ctx.setLineDash([]);
    ctx.beginPath();
    ctx.arc(tgtPt.x, tgtPt.y, 4, 0, Math.PI * 2);
    ctx.fillStyle = '#22c55e';
    ctx.fill();
    ctx.restore();
  }

  if (Number.isFinite(frame.serverX) && Number.isFinite(frame.serverZ)) {
    const srvPt = toScreen(frame.serverX, frame.serverZ);
    ctx.beginPath();
    ctx.arc(srvPt.x, srvPt.y, 6, 0, Math.PI * 2);
    ctx.strokeStyle = 'rgba(56, 189, 248, 0.55)';
    ctx.lineWidth = 1.5;
    ctx.stroke();
  }

  if (Number.isFinite(frame.ghostX) && Number.isFinite(frame.ghostZ)) {
    if (frameIdx > startTrail) {
      ctx.save();
      ctx.setLineDash([3, 4]);
      ctx.strokeStyle = 'rgba(251, 191, 36, 0.42)';
      ctx.lineWidth = 1.6;
      ctx.beginPath();
      for (let i = startTrail; i <= frameIdx; i++) {
        if (!Number.isFinite(frames[i].ghostX) || !Number.isFinite(frames[i].ghostZ)) continue;
        const gp = toScreen(frames[i].ghostX, frames[i].ghostZ);
        if (i === startTrail) ctx.moveTo(gp.x, gp.y);
        else ctx.lineTo(gp.x, gp.y);
      }
      ctx.stroke();
      ctx.restore();
    }
    const ghostPt = toScreen(frame.ghostX, frame.ghostZ);
    ctx.save();
    ctx.beginPath();
    ctx.arc(ghostPt.x, ghostPt.y, 7.5, 0, Math.PI * 2);
    ctx.fillStyle = 'rgba(251, 191, 36, 0.28)';
    ctx.fill();
    ctx.setLineDash([2, 2]);
    ctx.strokeStyle = 'rgba(251, 191, 36, 0.9)';
    ctx.lineWidth = 1.6;
    ctx.stroke();
    ctx.fillStyle = '#fde68a';
    ctx.font = 'bold 9px ui-monospace, monospace';
    ctx.textAlign = 'center';
    ctx.fillText('GHOST', ghostPt.x, ghostPt.y + 16);
    ctx.restore();
  }

  ctx.beginPath();
  ctx.arc(selfPt.x, selfPt.y, 8, 0, Math.PI * 2);
  ctx.fillStyle = '#38bdf8';
  ctx.fill();
  ctx.strokeStyle = '#f8fafc';
  ctx.lineWidth = 2;
  ctx.stroke();

  if (Number.isFinite(frame.clientFacingRad)) {
    ctx.beginPath();
    ctx.moveTo(selfPt.x, selfPt.y);
    ctx.lineTo(selfPt.x + Math.sin(frame.clientFacingRad) * 14, selfPt.y + Math.cos(frame.clientFacingRad) * 14);
    ctx.stroke();
  }

  drawActorLabels(ctx, labels);

  if (highlightHit && Math.abs((highlightHit.atMs || 0) - frame.atMs) <= 600) {
    const hx = highlightHit.playerX != null ? highlightHit.playerX : frame.clientX;
    const hz = highlightHit.playerZ != null ? highlightHit.playerZ : frame.clientZ;
    const hp = toScreen(hx, hz);
    ctx.save();
    ctx.strokeStyle = '#ef4444';
    ctx.lineWidth = 3;
    ctx.beginPath();
    ctx.arc(hp.x, hp.y, 18, 0, Math.PI * 2);
    ctx.stroke();
    ctx.fillStyle = '#fecaca';
    ctx.font = 'bold 11px system-ui, sans-serif';
    ctx.textAlign = 'center';
    ctx.fillText(`HIT: ${highlightHit.actionName || highlightHit.actionId}`, hp.x, hp.y - 24);
    ctx.restore();
  }
}

export function renderGanttCanvas(canvas, gantt, anomalies, durationMs, playheadMs) {
  if (!canvas) return [];
  const { ctx, w, h } = setupHiDpiCanvas(canvas);
  ctx.clearRect(0, 0, w, h);

  const tracks = gantt?.mode === 'log' ? [
    { key: 'unplanned-hit', label: tr('replay.unplanned-hit'), color: '#fb7185' },
    { key: 'gcd-gap', label: tr('replay.gcd-gap'), color: '#f59e0b' },
    { key: 'interruption', label: tr('replay.interruption'), color: '#ef4444' },
    { key: 'solver', label: tr('replay.solver'), color: '#38bdf8' },
  ] : gantt?.mode === 'tape' ? [
    { key: 'phaseTrack', label: tr('axis.phases'), color: '#a855f7' },
    { key: 'castTrack', label: tr('replay.castTrack'), color: '#ef4444' },
    { key: 'damageTrack', label: tr('replay.damageTrack'), color: '#fbbf24' },
  ] : [
    { key: 'bossTrack', label: 'Boss/Phase', color: '#ef4444' },
    { key: 'raidBuffTrack', label: 'Raid Buffs', color: '#a855f7' },
    { key: 'timelineCommandTrack', label: 'Timeline/Mit', color: '#22c55e' },
    { key: 'substituteCastTrack', label: 'Sub ACR', color: '#38bdf8' },
    { key: 'ghostCastTrack', label: 'HumanGhost', color: '#fbbf24' },
  ];

  const labelW = 92;
  const plotW = Math.max(40, w - labelW - 12);
  const trackH = Math.floor((h - 10) / tracks.length);
  const totalMs = Math.max(1000, Number.isFinite(durationMs) && durationMs > 0 ? durationMs : 1000);
  const toX = ms => labelW + Math.max(0, Math.min(1, ms / totalMs)) * plotW;

  ctx.fillStyle = '#090f1d';
  ctx.fillRect(0, 0, w, h);

  tracks.forEach((tr, idx) => {
    const y = 4 + idx * trackH;
    ctx.fillStyle = idx % 2 === 0 ? 'rgba(30, 41, 59, 0.35)' : 'rgba(15, 23, 42, 0.35)';
    ctx.fillRect(labelW, y, plotW, trackH - 2);
    ctx.fillStyle = '#94a3b8';
    ctx.font = '10px system-ui, sans-serif';
    ctx.textAlign = 'right';
    ctx.textBaseline = 'middle';
    ctx.fillText(tr.label, labelW - 8, y + (trackH - 2) * 0.5, labelW - 12);

    const bars = (gantt && gantt[tr.key]) || [];
    bars.forEach(bar => {
      const x1 = toX(bar.startMs);
      const x2 = Math.max(x1 + 2, toX(bar.endMs));
      ctx.fillStyle = bar.highlight ? tr.color : `${tr.color}aa`;
      ctx.fillRect(x1, y + 3, x2 - x1, Math.max(4, trackH - 8));
    });
  });

  const pinHitBoxes = [];
  (anomalies || []).forEach(an => {
    const px = toX(an.atMs);
    ctx.fillStyle = an.severity === 'fatal' ? '#ef4444' : (an.severity === 'error' ? '#f97316' : '#facc15');
    ctx.beginPath();
    ctx.arc(px, 7, 4, 0, Math.PI * 2);
    ctx.fill();
    ctx.strokeStyle = 'rgba(239, 68, 68, 0.35)';
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.moveTo(px, 11);
    ctx.lineTo(px, h - 2);
    ctx.stroke();
    pinHitBoxes.push({ x: px, y: 7, r: 9, atMs: an.atMs, anomaly: an });
  });

  const phX = toX(playheadMs || 0);
  ctx.strokeStyle = '#f8fafc';
  ctx.lineWidth = 1.5;
  ctx.beginPath();
  ctx.moveTo(phX, 0);
  ctx.lineTo(phX, h);
  ctx.stroke();

  return pinHitBoxes;
}
