(() => {
  'use strict';

  const NODE_COLORS = {
    PullAnchor: '#38bdf8',
    Interactable: '#f59e0b',
    BossArena: '#ef4444',
    Shortcut: '#a855f7',
    Transition: '#c084fc',
    Wait: '#22c55e',
    // Legacy fallbacks for any older read-only payloads.
    Pull: '#38bdf8',
    Interact: '#f59e0b',
    Boss: '#ef4444',
    BranchGate: '#22c55e',
  };

  const ROLE_COLORS = {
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

  function setupHiDpiCanvas(canvas) {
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

  function drawGrid(ctx, w, h, step = 40) {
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

  function isWarpNode(n) {
    if (!n) return false;
    if (n.kind === 'Shortcut' || n.kind === 'Transition') return true;
    return n.kind === 'Interactable' && (n.interactableKind === 'Portal' || n.interactableKind === 'Lift');
  }

  function getNodePos(n) {
    return n && n.position && Number.isFinite(n.position.x) && Number.isFinite(n.position.z)
      ? n.position
      : null;
  }

  function computeFlowTransform(nodes, w, h, panX, panY, zoom) {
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
      if (p) expand(p.x, p.z, n.kind === 'BossArena' && n.arenaBounds?.radius ? n.arenaBounds.radius : 4);
      if (Array.isArray(n.waypoints)) {
        n.waypoints.forEach(wp => expand(wp.x, wp.z, 2));
      }
      if (n.expectedDestination) expand(n.expectedDestination.x, n.expectedDestination.z, 4);
    });
    if (!Number.isFinite(minX)) {
      minX = -50; maxX = 50; minZ = -50; maxZ = 50;
    }
    const spanX = Math.max(30, maxX - minX + 36);
    const spanZ = Math.max(30, maxZ - minZ + 36);
    const scale = Math.min((w - 110) / spanX, (h - 110) / spanZ) * zoom;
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

  // 1. Interactive DutyFlow 2D Coordinate Map & DAG Renderer
  function renderFlowCanvas(canvas, doc, options) {
    const { ctx, w, h } = setupHiDpiCanvas(canvas);
    ctx.clearRect(0, 0, w, h);
    drawGrid(ctx, w, h);

    const nodes = doc && Array.isArray(doc.nodes) ? doc.nodes : [];
    if (!doc || nodes.length === 0) {
      ctx.fillStyle = '#64748b';
      ctx.font = '13px system-ui, sans-serif';
      ctx.textAlign = 'center';
      ctx.fillText('No dungeon flow loaded', w / 2, h / 2);
      return { hitBoxes: [], wpHitBoxes: [], transform: null };
    }

    const mode = options.mode || 'map';
    const panX = options.panX || 0;
    const panY = options.panY || 0;
    const zoom = options.zoom || 1;
    const selectedId = options.selectedNodeId || null;
    const floorFilter = options.floorFilter; // null/undefined = all, else { minY, maxY }
    const issueMap = options.issueSeverityByNode || new Map();

    const isNodeVisible = (n) => {
      if (!floorFilter) return true;
      const y = Number(n?.position?.y ?? 0);
      return y >= floorFilter.minY && y <= floorFilter.maxY;
    };

    const hitBoxes = [];
    const wpHitBoxes = [];
    const nodePos = new Map();
    const indexById = new Map();
    nodes.forEach((n, i) => indexById.set(n.id, i));

    let transform = null;

    if (mode === 'dag') {
      const cols = Math.max(3, Math.min(5, Math.ceil(Math.sqrt(nodes.length))));
      const cellW = Math.max(150, (w - 80) / cols);
      const cellH = 88;
      nodes.forEach((n, i) => {
        const row = Math.floor(i / cols);
        const colInRow = i % cols;
        const col = row % 2 === 0 ? colInRow : cols - 1 - colInRow;
        const sx = 54 + col * cellW + panX;
        const sy = 56 + row * cellH + panY;
        nodePos.set(n.id, { x: sx * zoom, y: sy * zoom });
      });
    } else {
      transform = options.lockedTransform || computeFlowTransform(nodes, w, h, panX, panY, zoom);
      const { toScreen, scale } = transform;

      // Arena bounds behind everything
      nodes.forEach(n => {
        if ((n.kind === 'BossArena' || n.kind === 'Boss') && n.arenaBounds) {
          drawArenaBounds(ctx, n.arenaBounds, toScreen, scale, isNodeVisible(n) ? 1 : 0.2);
        }
      });

      let lastScreen = toScreen(transform.cx, transform.cz);
      nodes.forEach((n, i) => {
        const p = getNodePos(n);
        if (p) {
          lastScreen = toScreen(p.x, p.z);
          nodePos.set(n.id, lastScreen);
        } else {
          nodePos.set(n.id, { x: lastScreen.x + 28, y: lastScreen.y + 24 + (i % 3) * 14 });
        }
      });

      // Waypoints polyline & draggable handles
      nodes.forEach((n, i) => {
        if (!Array.isArray(n.waypoints) || n.waypoints.length === 0) return;
        const alpha = isNodeVisible(n) ? 0.9 : 0.18;
        const endPt = nodePos.get(n.id);
        const prevNode = i > 0 ? nodes[i - 1] : null;
        const startPt = prevNode ? nodePos.get(prevNode.id) : null;

        ctx.save();
        ctx.globalAlpha = alpha;
        ctx.strokeStyle = 'rgba(56, 189, 248, 0.55)';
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

      // ExpectedDestination warp arrows
      nodes.forEach(n => {
        if (!n.expectedDestination) return;
        const fromPt = nodePos.get(n.id);
        const destPt = toScreen(n.expectedDestination.x, n.expectedDestination.z);
        if (!fromPt) return;
        const alpha = isNodeVisible(n) ? 0.95 : 0.22;
        ctx.save();
        ctx.globalAlpha = alpha;
        drawArrow(ctx, fromPt.x, fromPt.y, destPt.x, destPt.y, '#c084fc', 'warp dest', 1.8, true, 12, 8);
        // Diamond destination marker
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

    // Sequential & explicit edges (highlight >120y non-warp jumps in RED)
    for (let i = 0; i < nodes.length; i++) {
      const n = nodes[i];
      const nextId = (n.nextNodeId && String(n.nextNodeId).trim())
        ? String(n.nextNodeId).trim()
        : (i + 1 < nodes.length ? nodes[i + 1].id : '');
      if (!nextId) continue;
      const targetIdx = indexById.get(nextId);
      if (targetIdx == null) continue;
      const target = nodes[targetIdx];
      const a = nodePos.get(n.id);
      const b = nodePos.get(target.id);
      if (!a || !b) continue;

      const bothVis = isNodeVisible(n) && isNodeVisible(target);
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

      ctx.save();
      ctx.globalAlpha = (bothVis || isTooFar) ? 1 : 0.16;
      drawArrow(ctx, a.x, a.y, b.x, b.y, color, label, isTooFar ? 2.6 : 1.6, warp && !isTooFar);
      ctx.restore();
    }

    // Nodes
    nodes.forEach((n, i) => {
      const p = nodePos.get(n.id);
      if (!p) return;
      const color = NODE_COLORS[n.kind] || '#94a3b8';
      const isSel = n.id === selectedId;
      const sev = issueMap.get(n.id);
      const r = (n.kind === 'BossArena' || n.kind === 'Boss') ? 15 : 12;
      const alpha = (isNodeVisible(n) || isSel || sev === 'Error') ? 1 : 0.22;

      ctx.save();
      ctx.globalAlpha = alpha;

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

      ctx.fillStyle = isSel ? '#38bdf8' : (sev === 'Error' ? '#fca5a5' : '#cbd5e1');
      ctx.font = '11px system-ui, sans-serif';
      ctx.textAlign = 'center';
      const label = n.label ? `${n.id}` : n.id;
      ctx.fillText(label, p.x, p.y + r + 12);
      if (mode === 'map' && n.position) {
        ctx.fillStyle = 'rgba(148, 163, 184, 0.72)';
        ctx.font = '9px ui-monospace, monospace';
        ctx.fillText(`y:${Number(n.position.y || 0).toFixed(1)}`, p.x, p.y + r + 23);
      }
      ctx.restore();

      hitBoxes.push({ node: n, nodeIndex: i, nodeId: n.id, x: p.x, y: p.y, r: r + 8 });
    });

    return { hitBoxes, wpHitBoxes, transform };
  }

  // 2. Boss Arena & 8-Player Strategy Preview Canvas
  function renderEncounterCanvas(canvas, enc, preset, preferClockwise) {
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
    const radiusYalms = Math.max(12, bounds.halfWidthOrRadius || 20, bounds.halfLength || 0);
    const scale = Math.min(w, h) * 0.36 / radiusYalms;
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

  // 3. 2D Replay & Combat Log Canvas
  function renderReplayCanvas(canvas, frames, frameIdx, highlightHit, waymarks) {
    const { ctx, w, h } = setupHiDpiCanvas(canvas);
    ctx.clearRect(0, 0, w, h);
    drawGrid(ctx, w, h);

    if (!Array.isArray(frames) || frames.length === 0) {
      ctx.fillStyle = '#64748b';
      ctx.font = '13px system-ui, sans-serif';
      ctx.textAlign = 'center';
      ctx.fillText('Load a combat-log-v1 .jsonl or FFLogs .json to play 2D trace', w / 2, h / 2);
      return;
    }

    const frame = frames[Math.max(0, Math.min(frames.length - 1, frameIdx))];

    let minX = frame.clientX, maxX = frame.clientX, minZ = frame.clientZ, maxZ = frame.clientZ;
    const expand = (x, z, pad = 0) => {
      if (!Number.isFinite(x) || !Number.isFinite(z)) return;
      minX = Math.min(minX, x - pad);
      maxX = Math.max(maxX, x + pad);
      minZ = Math.min(minZ, z - pad);
      maxZ = Math.max(maxZ, z + pad);
    };
    if (Number.isFinite(frame.ghostX) && Number.isFinite(frame.ghostZ)) expand(frame.ghostX, frame.ghostZ, 2);
    (frame.actors || []).forEach(a => expand(a.x, a.z, 2));
    (frame.hazards || []).forEach(hz => expand(hz.x, hz.z, hz.param1 || 6));
    (frame.landmarks || []).forEach(lm => {
      if (lm.x != null && lm.z != null) expand(lm.x, lm.z, 2);
    });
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
    if (waymarks) {
      WAYMARK_SLOTS.forEach(s => {
        const slot = waymarks[s.key] || waymarks[s.key.toLowerCase()];
        if (slot && (slot.Active || slot.active)) expand(slot.X ?? slot.x, slot.Z ?? slot.z, 2);
      });
    }
    if (frame.targetX != null && frame.targetZ != null) expand(frame.targetX, frame.targetZ, 2);

    const cx = (minX + maxX) * 0.5;
    const cz = (minZ + maxZ) * 0.5;
    const halfSpan = Math.max(22, (maxX - minX) * 0.55 + 6, (maxZ - minZ) * 0.55 + 6);
    const scale = Math.min(w, h) * 0.42 / halfSpan;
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
        const outer = Math.max(6, (hz.param1 || 12) * scale);
        const inner = Math.max(2, (hz.param2 || 5) * scale);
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
        ctx.rotate((hz.facing || 0));
        ctx.fillRect(-hw, -len, hw * 2, len);
        ctx.strokeRect(-hw, -len, hw * 2, len);
      } else if (kind === 'cone') {
        const r = Math.max(8, (hz.param1 || 15) * scale);
        const halfAngle = Math.max(0.1, Math.min(Math.PI, hz.param2 || (Math.PI / 4)));
        const base = -(Math.PI / 2) + (hz.facing || 0);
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
        ctx.rotate((hz.facing || 0));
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

      ctx.fillStyle = '#e2e8f0';
      ctx.font = '10px ui-monospace, monospace';
      ctx.textAlign = 'center';
      ctx.fillText(isBoss ? 'BOSS' : (a.pos || `#${a.id}`), p.x, p.y - (isBoss ? 15 : 10));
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

  function renderGanttCanvas(canvas, gantt, anomalies, durationMs, playheadMs) {
    if (!canvas) return [];
    const { ctx, w, h } = setupHiDpiCanvas(canvas);
    ctx.clearRect(0, 0, w, h);

    const tracks = [
      { key: 'bossTrack', label: 'Boss/Phase', color: '#ef4444' },
      { key: 'raidBuffTrack', label: 'Raid Buffs', color: '#a855f7' },
      { key: 'timelineCommandTrack', label: 'Timeline/Mit', color: '#22c55e' },
      { key: 'substituteCastTrack', label: 'Sub ACR', color: '#38bdf8' },
      { key: 'ghostCastTrack', label: 'HumanGhost', color: '#fbbf24' },
    ];

    const labelW = 92;
    const plotW = Math.max(40, w - labelW - 12);
    const trackH = Math.floor((h - 10) / tracks.length);
    const totalMs = Math.max(1000, durationMs || 1000);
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
      ctx.fillText(tr.label, labelW - 8, y + (trackH - 2) * 0.5);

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

  window.TrustCanvas = {
    renderFlowCanvas,
    renderEncounterCanvas,
    renderReplayCanvas,
    renderGanttCanvas,
  };
})();
