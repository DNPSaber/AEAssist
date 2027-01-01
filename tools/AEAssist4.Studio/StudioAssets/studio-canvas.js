const NODE_COLORS = {
  PullAnchor: '#38bdf8',
  Interactable: '#f59e0b',
  BossArena: '#ef4444',
  Shortcut: '#a855f7',
  Transition: '#c084fc',
  Wait: '#22c55e',
  Script: '#06b6d4',
  // Legacy fallbacks for any older read-only payloads.
  Pull: '#38bdf8',
  Interact: '#f59e0b',
  Boss: '#ef4444',
  BranchGate: '#22c55e',
};

export const ROLE_COLORS = {
  MT: '#3b82f6',
  ST: '#60a5fa',
  H1: '#22c55e',
  H2: '#4ade80',
  D1: '#ef4444',
  D2: '#f87171',
  D3: '#f59e0b',
  D4: '#fbbf24',
};

const CLOCK_ANGLES = {
  MT: 0,
  D4: Math.PI * 0.25,
  H2: Math.PI * 0.5,
  D2: Math.PI * 0.75,
  ST: Math.PI,
  D1: Math.PI * 1.25,
  H1: Math.PI * 1.5,
  D3: Math.PI * 1.75,
};

export function drawActorLabels(ctx, labels) {
  ctx.save();
  ctx.font = 'bold 11px system-ui';
  ctx.textAlign = 'center';
  ctx.strokeStyle = '#0b1120';
  ctx.lineWidth = 3;
  ctx.lineJoin = 'round';
  ctx.fillStyle = '#f8fafc';
  const groups = [];
  for (const label of labels) {
    const near = groups.find(g => Math.abs(g.x - label.x) < 13 && Math.abs(g.y - label.y) < 12);
    if (!near) groups.push(label);
    else {
      near.text += ' · ' + label.text;
      near.y = Math.min(near.y, label.y);
    }
  }
  for (const { text, x, y } of groups) {
    ctx.strokeText(text, x, y);
    ctx.fillText(text, x, y);
  }
  ctx.restore();
}

export function setupHiDpiCanvas(canvas) {
  const rect = canvas.getBoundingClientRect();
  const dpr = window.devicePixelRatio || 1;
  const w = Math.max(1, Math.floor(rect.width));
  const h = Math.max(1, Math.floor(rect.height));
  if (canvas.width !== Math.floor(w * dpr) || canvas.height !== Math.floor(h * dpr)) {
    canvas.width = Math.floor(w * dpr);
    canvas.height = Math.floor(h * dpr);
  }
  const ctx = canvas.getContext('2d');
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  return { ctx, w, h };
}

export function drawGrid(ctx, w, h, step = 40) {
  ctx.strokeStyle = 'rgba(148, 163, 184, 0.07)';
  ctx.lineWidth = 1;
  ctx.beginPath();
  for (let x = 0; x <= w; x += step) {
    ctx.moveTo(x + 0.5, 0);
    ctx.lineTo(x + 0.5, h);
  }
  for (let y = 0; y <= h; y += step) {
    ctx.moveTo(0, y + 0.5);
    ctx.lineTo(w, y + 0.5);
  }
  ctx.stroke();
}

function drawArrow(ctx, x1, y1, x2, y2, color, label, lineWidth = 1.6, dashed = false, startOffset = 14, endOffset = 16) {
  const dx = x2 - x1;
  const dy = y2 - y1;
  const len = Math.hypot(dx, dy);
  if (len < 10) return;
  const ux = dx / len;
  const uy = dy / len;
  const sx = x1 + ux * Math.min(startOffset, len * 0.35);
  const sy = y1 + uy * Math.min(startOffset, len * 0.35);
  const ex = x2 - ux * Math.min(endOffset, len * 0.35);
  const ey = y2 - uy * Math.min(endOffset, len * 0.35);

  ctx.save();
  ctx.strokeStyle = color;
  ctx.lineWidth = lineWidth;
  if (dashed) ctx.setLineDash([5, 4]);
  ctx.beginPath();
  ctx.moveTo(sx, sy);
  ctx.lineTo(ex, ey);
  ctx.stroke();
  ctx.setLineDash([]);

  const head = lineWidth > 2 ? 9 : 7;
  const angle = Math.atan2(ey - sy, ex - sx);
  ctx.fillStyle = color;
  ctx.beginPath();
  ctx.moveTo(ex, ey);
  ctx.lineTo(ex - head * Math.cos(angle - 0.45), ey - head * Math.sin(angle - 0.45));
  ctx.lineTo(ex - head * Math.cos(angle + 0.45), ey - head * Math.sin(angle + 0.45));
  ctx.closePath();
  ctx.fill();

  if (label) {
    const mx = (sx + ex) * 0.5;
    const my = (sy + ey) * 0.5;
    ctx.font = lineWidth > 2 ? 'bold 10px ui-monospace, monospace' : '10px ui-monospace, monospace';
    const tw = ctx.measureText(label).width;
    ctx.fillStyle = 'rgba(8, 14, 26, 0.85)';
    ctx.fillRect(mx - tw * 0.5 - 3, my - 8, tw + 6, 13);
    ctx.fillStyle = color;
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(label, mx, my - 1.5);
  }
  ctx.restore();
}

function drawArenaBounds(ctx, bounds, toScreen, scale, alpha = 1) {
  if (!bounds || !bounds.shape || bounds.shape === 'Unbounded') return;
  const center = bounds.center || { x: bounds.centerX || 0, z: bounds.centerZ || 0 };
  const c = toScreen(center.x || 0, center.z || 0);
  ctx.save();
  ctx.globalAlpha = alpha;
  ctx.fillStyle = 'rgba(239, 68, 68, 0.08)';
  ctx.strokeStyle = 'rgba(248, 113, 113, 0.55)';
  ctx.lineWidth = 1.8;

  const shape = bounds.shape;
  if (shape === 'Circle' || shape === 'CustomDiff') {
    const rVal = bounds.radius ?? bounds.halfWidthOrRadius ?? 20;
    const r = Math.max(8, rVal * scale);
    ctx.beginPath();
    ctx.arc(c.x, c.y, r, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();

    if (shape === 'CustomDiff' && bounds.cutoutRadiusOrHalfWidth > 0) {
      const hole = toScreen(bounds.cutoutCenterX || 0, bounds.cutoutCenterZ || 0);
      ctx.fillStyle = 'rgba(8, 14, 26, 0.92)';
      ctx.strokeStyle = 'rgba(239, 68, 68, 0.65)';
      ctx.beginPath();
      if (bounds.cutoutHalfLength > 0) {
        const hw = bounds.cutoutRadiusOrHalfWidth * scale;
        const hl = bounds.cutoutHalfLength * scale;
        ctx.rect(hole.x - hw, hole.y - hl, hw * 2, hl * 2);
      } else {
        ctx.arc(hole.x, hole.y, bounds.cutoutRadiusOrHalfWidth * scale, 0, Math.PI * 2);
      }
      ctx.fill();
      ctx.stroke();
    }
  } else if (shape === 'Rect') {
    const hwVal = bounds.halfWidth ?? bounds.halfWidthOrRadius ?? 20;
    const hlVal = bounds.halfDepth ?? bounds.halfLength ?? hwVal;
    const hw = Math.max(8, hwVal * scale);
    const hl = Math.max(8, hlVal * scale);
    ctx.translate(c.x, c.y);
    ctx.rotate(bounds.rotationRad || 0);
    ctx.beginPath();
    ctx.rect(-hw, -hl, hw * 2, hl * 2);
    ctx.fill();
    ctx.stroke();
  } else if (shape === 'ConvexPolygon' && Array.isArray(bounds.vertices) && bounds.vertices.length >= 3) {
    ctx.beginPath();
    bounds.vertices.forEach((v, idx) => {
      const p = toScreen(v.x || 0, v.z || 0);
      if (idx === 0) ctx.moveTo(p.x, p.y);
      else ctx.lineTo(p.x, p.y);
    });
    ctx.closePath();
    ctx.fill();
    ctx.stroke();
  }
  ctx.restore();
}

function drawCurvedArrow(ctx, x1, y1, x2, y2, color, label, lineWidth = 2, dashed = true) {
  const dx = x2 - x1;
  const dy = y2 - y1;
  const len = Math.hypot(dx, dy);
  if (len < 12) return;
  const ux = dx / len;
  const uy = dy / len;
  const sx = x1 + ux * Math.min(16, len * 0.25);
  const sy = y1 + uy * Math.min(16, len * 0.25);
  const ex = x2 - ux * Math.min(18, len * 0.25);
  const ey = y2 - uy * Math.min(18, len * 0.25);
  const curveOffset = Math.min(54, Math.max(18, len * 0.16));
  const cx = (sx + ex) * 0.5 - uy * curveOffset;
  const cy = (sy + ey) * 0.5 + ux * curveOffset;

  ctx.save();
  ctx.strokeStyle = color;
  ctx.lineWidth = lineWidth;
  if (dashed) ctx.setLineDash([7, 5]);
  ctx.beginPath();
  ctx.moveTo(sx, sy);
  ctx.quadraticCurveTo(cx, cy, ex, ey);
  ctx.stroke();
  ctx.setLineDash([]);

  const head = 8;
  const angle = Math.atan2(ey - cy, ex - cx);
  ctx.fillStyle = color;
  ctx.beginPath();
  ctx.moveTo(ex, ey);
  ctx.lineTo(ex - head * Math.cos(angle - 0.45), ey - head * Math.sin(angle - 0.45));
  ctx.lineTo(ex - head * Math.cos(angle + 0.45), ey - head * Math.sin(angle + 0.45));
  ctx.closePath();
  ctx.fill();

  if (label) {
    const mx = 0.25 * sx + 0.5 * cx + 0.25 * ex;
    const my = 0.25 * sy + 0.5 * cy + 0.25 * ey;
    ctx.font = 'bold 10px system-ui, ui-monospace, sans-serif';
    const tw = ctx.measureText(label).width;
    const bw = tw + 12;
    const bh = 18;
    ctx.fillStyle = 'rgba(30, 16, 54, 0.92)';
    ctx.strokeStyle = 'rgba(192, 132, 252, 0.72)';
    ctx.lineWidth = 1.2;
    ctx.beginPath();
    ctx.roundRect(mx - bw * 0.5, my - bh * 0.5, bw, bh, 9);
    ctx.fill();
    ctx.stroke();
    ctx.fillStyle = '#e9d5ff';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(label, mx, my + 0.5);
  }
  ctx.restore();
}

function drawConnectorPill(ctx, anchorX, anchorY, dirX, text, targetZoneIdx) {
  ctx.save();
  ctx.font = 'bold 11px system-ui, sans-serif';
  const tw = ctx.measureText(text).width;
  const pw = tw + 16;
  const ph = 22;
  const stubLen = 28;
  const pillCx = anchorX + dirX * (stubLen + pw * 0.5);
  const pillCy = anchorY;

  // Dashed purple stub line
  ctx.strokeStyle = '#c084fc';
  ctx.lineWidth = 1.8;
  ctx.setLineDash([4, 3]);
  ctx.beginPath();
  ctx.moveTo(anchorX + dirX * 16, anchorY);
  ctx.lineTo(anchorX + dirX * stubLen, anchorY);
  ctx.stroke();
  ctx.setLineDash([]);

  const rx = pillCx - pw * 0.5;
  const ry = pillCy - ph * 0.5;
  ctx.fillStyle = 'rgba(88, 28, 135, 0.85)';
  ctx.strokeStyle = '#c084fc';
  ctx.lineWidth = 1.4;
  ctx.beginPath();
  ctx.roundRect(rx, ry, pw, ph, 11);
  ctx.fill();
  ctx.stroke();

  ctx.fillStyle = '#f3e8ff';
  ctx.textAlign = 'center';
  ctx.textBaseline = 'middle';
  ctx.fillText(text, pillCx, pillCy + 0.5);
  ctx.restore();

  return { x: rx, y: ry, w: pw, h: ph, targetZoneIdx };
}

function isWarpNode(n) {
  if (!n) return false;
  if (n.kind === 'Shortcut' || n.kind === 'Transition') return true;
  return n.kind === 'Interactable' && (n.interactableKind === 'Portal' || n.interactableKind === 'Lift' || n.interactableKind === 'Shortcut');
}

function getNodePos(n) {
  return n && n.position && Number.isFinite(n.position.x) && Number.isFinite(n.position.z)
    ? n.position
    : null;
}

function computeFlowTransform(nodes, w, h, panX, panY, zoom, includeFarDestinations = true) {
  let minX = Infinity, maxX = -Infinity, minZ = Infinity, maxZ = -Infinity;
  const expand = (x, z, pad = 0) => {
    if (!Number.isFinite(x) || !Number.isFinite(z)) return;
    minX = Math.min(minX, x - pad);
    maxX = Math.max(maxX, x + pad);
    minZ = Math.min(minZ, z - pad);
    maxZ = Math.max(maxZ, z + pad);
  };
  nodes.forEach(n => {
    const p = getNodePos(n);
    if (p) {
      const pad = n.kind === 'BossArena' && n.arenaBounds
        ? Math.max(n.arenaBounds.radius || 0, n.arenaBounds.halfWidth || 0, n.arenaBounds.halfDepth || 0, 8)
        : 5;
      expand(p.x, p.z, pad);
    }
    if (Array.isArray(n.waypoints)) {
      n.waypoints.forEach(wp => expand(wp.x, wp.z, 3));
    }
    if (n.expectedDestination && p) {
      const d = Math.hypot(n.expectedDestination.x - p.x, n.expectedDestination.z - p.z);
      if (includeFarDestinations || d <= 60) {
        expand(n.expectedDestination.x, n.expectedDestination.z, 4);
      }
    }
  });
  if (!Number.isFinite(minX)) {
    minX = -50; maxX = 50; minZ = -50; maxZ = 50;
  }
  const spanX = Math.max(28, maxX - minX + 42);
  const spanZ = Math.max(28, maxZ - minZ + 42);
  const availW = Math.max(40, w - 130);
  const availH = Math.max(40, h - 120);
  const scale = Math.max(1e-4, Math.min(availW / spanX, availH / spanZ) * zoom);
  const cx = (minX + maxX) * 0.5;
  const cz = (minZ + maxZ) * 0.5;
  return {
    cx, cz, scale,
    toScreen: (wx, wz) => ({
      x: w * 0.5 + (wx - cx) * scale + panX,
      y: h * 0.5 + (wz - cz) * scale + panY,
    }),
    toWorld: (sx, sy) => ({
      x: cx + (sx - w * 0.5 - panX) / scale,
      z: cz + (sy - h * 0.5 - panY) / scale,
    }),
  };
}

function truncateLabel(str, maxLen = 22) {
  const s = String(str || '');
  return s.length > maxLen ? `${s.slice(0, maxLen - 1)}…` : s;
}

// 1. Interactive DutyFlow 2D Coordinate Map & DAG Renderer (Scene-Zone Aware)
export function renderFlowCanvas(canvas, doc, options) {
  const { ctx, w, h } = setupHiDpiCanvas(canvas);
  ctx.clearRect(0, 0, w, h);
  drawGrid(ctx, w, h);

  const nodes = doc && Array.isArray(doc.nodes) ? doc.nodes : [];
  if (!doc || nodes.length === 0) {
    ctx.fillStyle = '#64748b';
    ctx.font = '13px system-ui, sans-serif';
    ctx.textAlign = 'center';
    ctx.fillText('No dungeon flow loaded', w / 2, h / 2);
    return { hitBoxes: [], wpHitBoxes: [], zoneJumpHitBoxes: [], transform: null };
  }

  const mode = options.mode || 'map';
  const panX = options.panX || 0;
  const panY = options.panY || 0;
  const zoom = options.zoom || 1;
  const selectedId = options.selectedNodeId || null;
  const zones = Array.isArray(options.zones) && options.zones.length > 0
    ? options.zones
    : [{ index: 0, startNodeIdx: 0, endNodeIdx: nodes.length - 1, nodeIndices: nodes.map((_, i) => i), nodes }];
  const activeZoneIdx = Number.isInteger(options.activeZoneIdx) ? options.activeZoneIdx : -1;
  const activeZone = activeZoneIdx >= 0 && activeZoneIdx < zones.length ? zones[activeZoneIdx] : null;
  const issueMap = options.issueSeverityByNode || new Map();
  const displayNameById = options.displayNameById || new Map();
  const zoneLabelPrefix = options.zoneLabelPrefix || '区域';

  const zoneIdxByNodeIdx = new Map();
  zones.forEach((z, zi) => {
    (z.nodeIndices || []).forEach(ni => zoneIdxByNodeIdx.set(ni, zi));
  });

  const isNodeVisibleIdx = (idx) => !activeZone || zoneIdxByNodeIdx.get(idx) === activeZoneIdx;
  const visibleNodes = activeZone ? activeZone.nodes : nodes;

  const hitBoxes = [];
  const wpHitBoxes = [];
  const zoneJumpHitBoxes = [];
  const nodePos = new Map();
  const indexById = new Map();
  nodes.forEach((n, i) => indexById.set(n.id, i));

  let transform = null;

  if (mode === 'dag') {
    const renderIndices = activeZone ? activeZone.nodeIndices : nodes.map((_, i) => i);
    const cols = Math.max(3, Math.min(5, Math.ceil(Math.sqrt(renderIndices.length))));
    const cellW = Math.max(165, (w - 90) / cols);
    const cellH = 92;
    renderIndices.forEach((origIdx, localPos) => {
      const n = nodes[origIdx];
      const row = Math.floor(localPos / cols);
      const colInRow = localPos % cols;
      const col = row % 2 === 0 ? colInRow : cols - 1 - colInRow;
      const sx = 64 + col * cellW + panX;
      const sy = 56 + row * cellH + panY;
      nodePos.set(n.id, { x: sx * zoom, y: sy * zoom });
    });
  } else {
    transform = options.lockedTransform || computeFlowTransform(
      visibleNodes.length > 0 ? visibleNodes : nodes,
      w, h, panX, panY, zoom,
      !activeZone
    );
    const { toScreen, scale } = transform;

    // Subtle zone bounds framing when viewing All Zones with multiple zones
    if (!activeZone && zones.length > 1) {
      const zonePalette = [
        'rgba(56, 189, 248, 0.16)',
        'rgba(168, 85, 247, 0.18)',
        'rgba(34, 197, 94, 0.16)',
        'rgba(245, 158, 11, 0.16)',
        'rgba(236, 72, 153, 0.16)',
      ];
      zones.forEach((z, zi) => {
        let zMinX = Infinity, zMaxX = -Infinity, zMinY = Infinity, zMaxY = -Infinity;
        z.nodes.forEach(n => {
          const p = getNodePos(n);
          if (!p) return;
          const sp = toScreen(p.x, p.z);
          zMinX = Math.min(zMinX, sp.x);
          zMaxX = Math.max(zMaxX, sp.x);
          zMinY = Math.min(zMinY, sp.y);
          zMaxY = Math.max(zMaxY, sp.y);
        });
        if (!Number.isFinite(zMinX)) return;
        const pad = 26;
        ctx.save();
        ctx.strokeStyle = zonePalette[zi % zonePalette.length];
        ctx.fillStyle = zonePalette[zi % zonePalette.length].replace(/0\.\d+\)$/, '0.04)');
        ctx.lineWidth = 1.2;
        ctx.setLineDash([6, 4]);
        ctx.beginPath();
        ctx.roundRect(zMinX - pad, zMinY - pad, (zMaxX - zMinX) + pad * 2, (zMaxY - zMinY) + pad * 2, 12);
        ctx.fill();
        ctx.stroke();
        ctx.setLineDash([]);
        ctx.fillStyle = 'rgba(203, 213, 225, 0.65)';
        ctx.font = 'bold 10px system-ui, sans-serif';
        ctx.textAlign = 'left';
        ctx.textBaseline = 'top';
        ctx.fillText(`${zoneLabelPrefix} ${zi + 1}`, zMinX - pad + 8, zMinY - pad + 6);
        ctx.restore();
      });
    }

    // Arena bounds behind visible nodes
    nodes.forEach((n, i) => {
      if (!isNodeVisibleIdx(i)) return;
      if ((n.kind === 'BossArena' || n.kind === 'Boss') && n.arenaBounds) {
        drawArenaBounds(ctx, n.arenaBounds, toScreen, scale, 1);
      }
    });

    let lastScreen = toScreen(transform.cx, transform.cz);
    nodes.forEach((n, i) => {
      if (!isNodeVisibleIdx(i)) return;
      const p = getNodePos(n);
      if (p) {
        lastScreen = toScreen(p.x, p.z);
        nodePos.set(n.id, lastScreen);
      } else {
        nodePos.set(n.id, { x: lastScreen.x + 28, y: lastScreen.y + 24 + (i % 3) * 14 });
      }
    });

    // Waypoints polyline & draggable handles (respecting zone boundaries)
    nodes.forEach((n, i) => {
      if (!isNodeVisibleIdx(i)) return;
      if (!Array.isArray(n.waypoints) || n.waypoints.length === 0) return;
      const endPt = nodePos.get(n.id);
      const sameZonePrev = i > 0 && zoneIdxByNodeIdx.get(i - 1) === zoneIdxByNodeIdx.get(i);
      const startPt = sameZonePrev ? nodePos.get(nodes[i - 1].id) : null;

      ctx.save();
      ctx.strokeStyle = 'rgba(56, 189, 248, 0.58)';
      ctx.lineWidth = 1.5;
      ctx.setLineDash([4, 4]);
      ctx.beginPath();
      if (startPt) ctx.moveTo(startPt.x, startPt.y);
      n.waypoints.forEach((wp, wi) => {
        const sp = toScreen(wp.x, wp.z);
        if (!startPt && wi === 0) ctx.moveTo(sp.x, sp.y);
        else ctx.lineTo(sp.x, sp.y);
      });
      if (endPt) ctx.lineTo(endPt.x, endPt.y);
      ctx.stroke();
      ctx.setLineDash([]);

      n.waypoints.forEach((wp, wi) => {
        const sp = toScreen(wp.x, wp.z);
        ctx.beginPath();
        ctx.arc(sp.x, sp.y, 5, 0, Math.PI * 2);
        ctx.fillStyle = n.id === selectedId ? '#38bdf8' : '#0ea5e9';
        ctx.fill();
        ctx.strokeStyle = '#e0f2fe';
        ctx.lineWidth = 1;
        ctx.stroke();
        ctx.fillStyle = '#bae6fd';
        ctx.font = '9px ui-monospace, monospace';
        ctx.textAlign = 'center';
        ctx.fillText(`w${wi + 1}`, sp.x, sp.y - 8);
        wpHitBoxes.push({ nodeIndex: i, nodeId: n.id, wpIndex: wi, x: sp.x, y: sp.y, r: 9 });
      });
      ctx.restore();
    });

    // ExpectedDestination warp markers (only in All Zones view, or when within same zone)
    nodes.forEach((n, i) => {
      if (!isNodeVisibleIdx(i) || !n.expectedDestination) return;
      const fromPt = nodePos.get(n.id);
      const p = getNodePos(n);
      if (!fromPt) return;
      if (activeZone && p) {
        const d = Math.hypot(n.expectedDestination.x - p.x, n.expectedDestination.z - p.z);
        if (d > 60) return; // Shown via cross-zone connector pill instead
      }
      const destPt = toScreen(n.expectedDestination.x, n.expectedDestination.z);
      ctx.save();
      drawArrow(ctx, fromPt.x, fromPt.y, destPt.x, destPt.y, '#c084fc', 'warp dest', 1.8, true, 12, 8);
      ctx.fillStyle = 'rgba(192, 132, 252, 0.28)';
      ctx.strokeStyle = '#e9d5ff';
      ctx.lineWidth = 1.6;
      ctx.beginPath();
      ctx.moveTo(destPt.x, destPt.y - 7);
      ctx.lineTo(destPt.x + 7, destPt.y);
      ctx.lineTo(destPt.x, destPt.y + 7);
      ctx.lineTo(destPt.x - 7, destPt.y);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
      ctx.restore();
    });
  }

  // Sequential & explicit edges + cross-zone connectors
  const entryConnectorDrawn = new Set();
  const exitConnectorDrawn = new Set();

  for (let i = 0; i < nodes.length; i++) {
    const n = nodes[i];
    const nextId = (n.nextNodeId && String(n.nextNodeId).trim())
      ? String(n.nextNodeId).trim()
      : (i + 1 < nodes.length ? nodes[i + 1].id : '');
    if (!nextId) continue;
    const targetIdx = indexById.get(nextId);
    if (targetIdx == null) continue;
    const target = nodes[targetIdx];

    const zFrom = zoneIdxByNodeIdx.get(i) ?? 0;
    const zTo = zoneIdxByNodeIdx.get(targetIdx) ?? 0;
    const isCrossZone = zFrom !== zTo;

    if (activeZone) {
      const fromVis = zFrom === activeZoneIdx;
      const toVis = zTo === activeZoneIdx;
      if (fromVis && !toVis) {
        const a = nodePos.get(n.id);
        if (a && !exitConnectorDrawn.has(`${n.id}->${zTo}`)) {
          exitConnectorDrawn.add(`${n.id}->${zTo}`);
          const dir = a.x > w * 0.72 ? -1 : 1;
          const box = drawConnectorPill(ctx, a.x, a.y, dir, `→ ${zoneLabelPrefix} ${zTo + 1}`, zTo);
          zoneJumpHitBoxes.push(box);
        }
        continue;
      }
      if (!fromVis && toVis) {
        const b = nodePos.get(target.id);
        if (b && !entryConnectorDrawn.has(`${zFrom}->${target.id}`)) {
          entryConnectorDrawn.add(`${zFrom}->${target.id}`);
          const dir = b.x < w * 0.28 ? 1 : -1;
          const box = drawConnectorPill(ctx, b.x, b.y, dir, `← ${zoneLabelPrefix} ${zFrom + 1}`, zFrom);
          zoneJumpHitBoxes.push(box);
        }
        continue;
      }
      if (!fromVis && !toVis) continue;
    }

    const a = nodePos.get(n.id);
    const b = nodePos.get(target.id);
    if (!a || !b) continue;

    if (isCrossZone) {
      const badge = `Z${zFrom + 1}→Z${zTo + 1}`;
      drawCurvedArrow(ctx, a.x, a.y, b.x, b.y, '#c084fc', badge, 2.0, true);
      continue;
    }

    const warp = isWarpNode(n) || isWarpNode(target);
    let horizDist = 0;
    const pa = getNodePos(n);
    const pb = getNodePos(target);
    if (pa && pb) horizDist = Math.hypot(pb.x - pa.x, pb.z - pa.z);

    const isTooFar = !warp && horizDist > 120;
    const color = isTooFar
      ? '#ef4444'
      : (warp ? '#c084fc' : 'rgba(148, 163, 184, 0.58)');
    const label = isTooFar
      ? `${horizDist.toFixed(1)}y >120!`
      : (warp ? 'warp' : (n.nextNodeId && targetIdx !== i + 1 ? 'jump' : (mode === 'map' && (n.id === selectedId || target.id === selectedId) ? `${horizDist.toFixed(1)}y` : '')));

    drawArrow(ctx, a.x, a.y, b.x, b.y, color, label, isTooFar ? 2.6 : 1.6, warp && !isTooFar);
  }

  // Nodes (visible zone only when filtered)
  nodes.forEach((n, i) => {
    if (!isNodeVisibleIdx(i)) return;
    const p = nodePos.get(n.id);
    if (!p) return;
    const color = NODE_COLORS[n.kind] || '#94a3b8';
    const isSel = n.id === selectedId;
    const sev = issueMap.get(n.id);
    const r = (n.kind === 'BossArena' || n.kind === 'Boss') ? 15 : 12;

    ctx.save();

    if (sev) {
      ctx.beginPath();
      ctx.arc(p.x, p.y, r + 5, 0, Math.PI * 2);
      ctx.strokeStyle = sev === 'Error' ? 'rgba(239, 68, 68, 0.9)' : 'rgba(245, 158, 11, 0.85)';
      ctx.lineWidth = 2;
      ctx.setLineDash([3, 3]);
      ctx.stroke();
      ctx.setLineDash([]);
    }

    ctx.beginPath();
    ctx.arc(p.x, p.y, r, 0, Math.PI * 2);
    ctx.fillStyle = isSel ? color : 'rgba(15, 23, 42, 0.92)';
    ctx.fill();
    ctx.lineWidth = isSel ? 3 : 2;
    ctx.strokeStyle = isSel ? '#f8fafc' : color;
    ctx.stroke();

    ctx.fillStyle = isSel ? '#0b1120' : '#f8fafc';
    ctx.font = 'bold 10px ui-monospace, monospace';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(String(i + 1), p.x, p.y);

    const displayText = truncateLabel(displayNameById.get(n.id) || n.label || n.id, mode === 'dag' ? 20 : 24);
    ctx.font = isSel ? '600 11px system-ui, sans-serif' : '11px system-ui, sans-serif';
    const tw = ctx.measureText(displayText).width;
    const lx = p.x - tw * 0.5 - 4;
    const ly = p.y + r + 5;
    ctx.fillStyle = isSel ? 'rgba(8, 47, 73, 0.92)' : 'rgba(8, 14, 26, 0.82)';
    ctx.beginPath();
    ctx.roundRect(lx, ly, tw + 8, 15, 4);
    ctx.fill();
    if (isSel) {
      ctx.strokeStyle = 'rgba(56, 189, 248, 0.7)';
      ctx.lineWidth = 1;
      ctx.stroke();
    }
    ctx.fillStyle = isSel ? '#7dd3fc' : (sev === 'Error' ? '#fca5a5' : '#e2e8f0');
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(displayText, p.x, ly + 7.5);
    ctx.restore();

    hitBoxes.push({ node: n, nodeIndex: i, nodeId: n.id, x: p.x, y: p.y, r: r + 8 });
  });

  return { hitBoxes, wpHitBoxes, zoneJumpHitBoxes, transform };
}

// 2. Boss Arena & 8-Player Strategy Preview Canvas
export function renderEncounterCanvas(canvas, enc, preset, preferClockwise) {
  const { ctx, w, h } = setupHiDpiCanvas(canvas);
  ctx.clearRect(0, 0, w, h);
  drawGrid(ctx, w, h);

  if (!enc) {
    ctx.fillStyle = '#64748b';
    ctx.font = '13px system-ui, sans-serif';
    ctx.textAlign = 'center';
    ctx.fillText('Select a Boss encounter to preview arena & 8-player strategy', w / 2, h / 2);
    return;
  }

  const bounds = enc.defaultBounds || { shape: 'Circle', centerX: 0, centerZ: 0, halfWidthOrRadius: 20 };
  const radiusYalms = Math.max(12, Number(bounds.halfWidthOrRadius) || 20, Number(bounds.halfLength) || 0);
  const scale = Math.max(1e-4, Math.min(w, h) * 0.36 / radiusYalms);
  const cx = bounds.centerX || 0;
  const cz = bounds.centerZ || 0;

  const toScreen = (wx, wz) => ({
    x: w * 0.5 + (wx - cx) * scale,
    y: h * 0.5 + (wz - cz) * scale,
  });

  drawArenaBounds(ctx, bounds, toScreen, scale);

  const cardinals = [
    { label: 'N (A)', dx: 0, dz: -radiusYalms * 0.85, color: '#f87171' },
    { label: 'E (B)', dx: radiusYalms * 0.85, dz: 0, color: '#fbbf24' },
    { label: 'S (C)', dx: 0, dz: radiusYalms * 0.85, color: '#60a5fa' },
    { label: 'W (D)', dx: -radiusYalms * 0.85, dz: 0, color: '#c084fc' },
  ];
  cardinals.forEach(m => {
    const p = toScreen(cx + m.dx, cz + m.dz);
    ctx.fillStyle = m.color;
    ctx.font = 'bold 11px ui-monospace, monospace';
    ctx.textAlign = 'center';
    ctx.fillText(m.label, p.x, p.y);
  });

  const bossPos = toScreen(cx, cz);
  ctx.beginPath();
  ctx.arc(bossPos.x, bossPos.y, Math.max(12, 3.2 * scale), 0, Math.PI * 2);
  ctx.fillStyle = 'rgba(239, 68, 68, 0.2)';
  ctx.strokeStyle = '#ef4444';
  ctx.lineWidth = 2;
  ctx.fill();
  ctx.stroke();
  ctx.fillStyle = '#fecaca';
  ctx.font = 'bold 11px system-ui, sans-serif';
  ctx.textAlign = 'center';
  ctx.fillText('BOSS', bossPos.x, bossPos.y + 4);

  const order = (preset && Array.isArray(preset.rolePriorityOrder) && preset.rolePriorityOrder.length === 8)
    ? preset.rolePriorityOrder
    : ['MT', 'ST', 'H1', 'H2', 'D1', 'D2', 'D3', 'D4'];
  const dirSign = preferClockwise ? 1 : -1;
  const spotDist = radiusYalms * 0.58;

  order.forEach((role, idx) => {
    const baseAngle = CLOCK_ANGLES[role] ?? (idx * Math.PI * 0.25);
    const angle = preferClockwise ? baseAngle : -baseAngle;
    const wx = cx + Math.sin(angle) * spotDist;
    const wz = cz - Math.cos(angle) * spotDist;
    const p = toScreen(wx, wz);

    const nextAngle = angle + dirSign * 0.28;
    const nx = cx + Math.sin(nextAngle) * (spotDist + 1.8);
    const nz = cz - Math.cos(nextAngle) * (spotDist + 1.8);
    const np = toScreen(nx, nz);
    ctx.strokeStyle = 'rgba(148, 163, 184, 0.35)';
    ctx.lineWidth = 1.2;
    ctx.beginPath();
    ctx.moveTo(p.x, p.y);
    ctx.lineTo(np.x, np.y);
    ctx.stroke();

    const col = ROLE_COLORS[role] || '#38bdf8';
    ctx.beginPath();
    ctx.arc(p.x, p.y, 13, 0, Math.PI * 2);
    ctx.fillStyle = 'rgba(11, 17, 32, 0.92)';
    ctx.fill();
    ctx.lineWidth = 2.2;
    ctx.strokeStyle = col;
    ctx.stroke();

    ctx.fillStyle = '#f8fafc';
    ctx.font = 'bold 10px ui-monospace, monospace';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(role, p.x, p.y);

    ctx.fillStyle = '#94a3b8';
    ctx.font = '9px ui-monospace, monospace';
    ctx.fillText(`#${idx + 1}`, p.x, p.y + 20);
  });
}
