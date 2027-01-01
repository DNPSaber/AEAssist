import { ROLE_COLORS, setupHiDpiCanvas, drawActorLabels } from './studio-canvas.js';
import { $ } from './studio-shared.js';

const camera = { yaw: -.35, pitch: .84, distance: 45 };

export function bindOrbit(canvas, draw) {
  let anchor = null;
  canvas.addEventListener('pointerdown', e => {
    if ($('replay-view').value !== '3d' || e.button !== 0) return;
    canvas.setPointerCapture(e.pointerId);
    anchor = { x: e.clientX, y: e.clientY, ...camera };
  });
  canvas.addEventListener('pointermove', e => {
    if (!anchor || !canvas.hasPointerCapture(e.pointerId)) return;
    camera.yaw = anchor.yaw + (e.clientX - anchor.x) * .008;
    camera.pitch = Math.max(.22, Math.min(1.54, anchor.pitch + (e.clientY - anchor.y) * .006));
    draw();
  });
  canvas.addEventListener('lostpointercapture', () => { anchor = null; });
  canvas.addEventListener('wheel', e => {
    if ($('replay-view').value !== '3d') return;
    e.preventDefault();
    camera.distance = Math.max(9, Math.min(160, camera.distance * Math.exp(e.deltaY * .001)));
    draw();
  }, { passive: false });
}

export function renderScene(canvas, frame, hit, waymarks) {
  const { ctx, w, h } = setupHiDpiCanvas(canvas);
  const cx = frame.clientX || 0, cz = frame.clientZ || 0;
  const sy = Math.sin(camera.yaw), cy = Math.cos(camera.yaw);
  const sp = Math.sin(camera.pitch), cp = Math.cos(camera.pitch);
  const focal = Math.min(w, h) * 1.12;
  const project = (x, z, y = 0) => {
    const side = (x - cx) * cy - (z - cz) * sy;
    const forward = (x - cx) * sy + (z - cz) * cy;
    const depth = camera.distance - forward * cp - y * sp;
    const k = focal / Math.max(1, depth);
    return { x: w / 2 + side * k, y: h * .54 + (forward * sp - y * cp) * k, depth, k };
  };

  const sky = ctx.createLinearGradient(0, 0, 0, h);
  sky.addColorStop(0, '#13243a');
  sky.addColorStop(1, '#080f1a');
  ctx.fillStyle = sky;
  ctx.fillRect(0, 0, w, h);
  const path = (points, close = false) => {
    points.forEach((p, i) => {
      const pt = project(...p);
      if (i === 0) ctx.moveTo(pt.x, pt.y);
      else ctx.lineTo(pt.x, pt.y);
    });
    if (close) ctx.closePath();
  };
  const line = (a, b, color, width = 1) => {
    ctx.beginPath();
    path([a, b]);
    ctx.strokeStyle = color;
    ctx.lineWidth = width;
    ctx.stroke();
  };
  const ring = (x, z, radius, y = 0, start = 0, arc = 2 * Math.PI) =>
    Array.from({ length: 65 }, (_, i) => {
      const a = start + i / 64 * arc;
      return [x + Math.sin(a) * radius, z + Math.cos(a) * radius, y];
    });

  const span = Math.ceil(camera.distance / 5) * 5;
  const ox = Math.round(cx / 5) * 5, oz = Math.round(cz / 5) * 5;
  for (let i = -span; i <= span; i += 5) {
    const color = i % 20 === 0 ? '#33455e' : '#1e3047';
    line([ox + i, oz - span], [ox + i, oz + span], color);
    line([ox - span, oz + i], [ox + span, oz + i], color);
  }

  for (const hz of frame.hazards || []) {
    const x = hz.x, z = hz.z, length = hz.param1 || 0, width = hz.param2 || 0, a = hz.facing || 0;
    if (!Number.isFinite(x) || !Number.isFinite(z)) continue;
    const corner = (side, offset) => [
      x + Math.cos(a) * side + Math.sin(a) * offset,
      z - Math.sin(a) * side + Math.cos(a) * offset,
    ];
    ctx.beginPath();
    switch (String(hz.kind).toLowerCase()) {
      case 'line':
      case 'rect':
        path([corner(-width, 0), corner(-width, length), corner(width, length), corner(width, 0)], true);
        break;
      case 'cone':
        path([[x, z], ...ring(x, z, length, 0, a - width, 2 * width)], true);
        break;
      case 'donut':
        path(ring(x, z, length), true);
        path(ring(x, z, width), true);
        break;
      case 'cross':
        path([[-width, -length], [width, -length], [width, -width], [length, -width],
          [length, width], [width, width], [width, length], [-width, length],
          [-width, width], [-length, width], [-length, -width], [-width, -width]].map(([s, o]) => corner(s, o)), true);
        break;
      case 'polygon':
        path((hz.vertices || []).map(p => [p.x ?? p[0], p.z ?? p[1]]), true);
        break;
      case 'circle':
        path(ring(x, z, length), true);
        break;
      default:
        continue;
    }
    ctx.fillStyle = '#f43f5e45';
    ctx.fill('evenodd');
    ctx.strokeStyle = '#fb7185';
    ctx.lineWidth = 1.5;
    ctx.stroke();
  }

  function pin(x, z, label, color) {
    const p = project(x, z, 2.5);
    if (p.depth < 1) return;
    line([x, z], [x, z, 2.4], color, 2);
    ctx.fillStyle = color;
    ctx.textAlign = 'center';
    ctx.font = 'bold 12px system-ui';
    ctx.fillText(label, p.x, p.y - 3);
  }
  for (const [name, slot] of Object.entries(waymarks || {})) {
    if (slot?.active || slot?.Active) pin(slot.x ?? slot.X, slot.z ?? slot.Z, name, '#fde68a');
  }
  for (const point of frame.landmarks || []) pin(point.x, point.z, point.label, '#c4b5fd');
  const tx = frame.targetX ?? frame.moveTargetX;
  const tz = frame.targetZ ?? frame.moveTargetZ;
  if (Number.isFinite(tx) && Number.isFinite(tz)) {
    line([cx, cz], [tx, tz], '#38bdf8', 2);
    pin(tx, tz, '◎', '#7dd3fc');
  }

  const labels = [];
  const actors = [...(frame.actors || [])];
  if (Number.isFinite(frame.ghostX)) actors.push({ kind: 'ghost', x: frame.ghostX, z: frame.ghostZ, facing: frame.ghostFacingRad });
  actors.push({ kind: 'self', x: cx, z: cz, facing: frame.clientFacingRad });
  actors.sort((a, b) => project(b.x, b.z).depth - project(a.x, a.z).depth);
  for (const actor of actors) {
    const { x, z, pos, facing } = actor;
    const kind = String(actor.kind).toLowerCase();
    const boss = kind === 'boss', helper = kind === 'helper' || kind === 'mechanic';
    const color = actor.alive === false ? '#64748b' : boss ? '#f43f5e' :
      kind === 'self' ? '#22d3ee' : kind === 'ghost' ? '#fbbf24' : ROLE_COLORS[pos] || '#94a3b8';
    const radius = boss ? 1.45 : helper ? .32 : .48;
    const height = actor.alive === false ? .15 : boss ? 3.8 : helper ? .6 : 1.7;
    const top = project(x, z, height);
    if (top.depth < 1 || top.x < -50 || top.x > w + 50) continue;
    ctx.beginPath();
    path(ring(x, z, radius * 1.3), true);
    ctx.fillStyle = '#0006';
    ctx.fill();
    const angle = Math.atan2(cx + sy * cp * camera.distance - x, cz + cy * cp * camera.distance - z);
    const arc = ring(x, z, radius, height, angle - Math.PI / 2, Math.PI);
    ctx.beginPath();
    path([...arc, ...arc.map(([px, pz]) => [px, pz, 0]).reverse()], true);
    ctx.fillStyle = color + 'b0';
    ctx.fill();
    ctx.beginPath();
    path(ring(x, z, radius, height), true);
    ctx.fillStyle = color;
    ctx.fill();
    if (Number.isFinite(facing)) {
      line([x, z, height], [x + Math.sin(facing) * radius * 2, z + Math.cos(facing) * radius * 2, height], '#f8fafc', 2);
    }
    if (pos || boss || kind === 'self')
      labels.push({ text: pos || kind.toUpperCase(), x: top.x, y: top.y - top.k * radius - 4 });
  }
  drawActorLabels(ctx, labels);
  if (hit) pin(hit.playerX ?? cx, hit.playerZ ?? cz, '!' + (hit.actionName || hit.actionId), '#fda4af');
}
