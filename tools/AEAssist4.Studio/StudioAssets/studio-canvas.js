(() => {
  'use strict';

  const NODE_COLORS = {
    Pull: '#38bdf8',
    Interact: '#f59e0b',
    Boss: '#ef4444',
    Transition: '#a855f7',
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

  // Standard 8-player clock angles (radians, 0 = North / -Z, clockwise)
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

  function drawArrow(ctx, x1, y1, x2, y2, color, label) {
    const dx = x2 - x1;
    const dy = y2 - y1;
    const len = Math.hypot(dx, dy);
    if (len < 12) return;
    const ux = dx / len;
    const uy = dy / len;
    const sx = x1 + ux * 16;
    const sy = y1 + uy * 16;
    const ex = x2 - ux * 18;
    const ey = y2 - uy * 18;

    ctx.strokeStyle = color;
    ctx.lineWidth = 1.6;
    ctx.beginPath();
    ctx.moveTo(sx, sy);
    ctx.lineTo(ex, ey);
    ctx.stroke();

    const head = 7;
    const angle = Math.atan2(ey - sy, ex - sx);
    ctx.fillStyle = color;
    ctx.beginPath();
    ctx.moveTo(ex, ey);
    ctx.lineTo(ex - head * Math.cos(angle - 0.45), ey - head * Math.sin(angle - 0.45));
    ctx.lineTo(ex - head * Math.cos(angle + 0.45), ey - head * Math.sin(angle + 0.45));
    ctx.closePath();
    ctx.fill();

    if (label && label !== 'next') {
      ctx.fillStyle = '#cbd5e1';
      ctx.font = '10px system-ui, sans-serif';
      ctx.fillText(label, (sx + ex) * 0.5 + 4, (sy + ey) * 0.5 - 4);
    }
  }

  function drawArenaBounds(ctx, bounds, toScreen, scale) {
    if (!bounds || bounds.shape === 'Unbounded') return;
    const c = toScreen(bounds.centerX || 0, bounds.centerZ || 0);
    ctx.save();
    ctx.fillStyle = 'rgba(56, 189, 248, 0.08)';
    ctx.strokeStyle = 'rgba(56, 189, 248, 0.62)';
    ctx.lineWidth = 2;

    if (bounds.shape === 'Circle' || bounds.shape === 'CustomDiff') {
      const r = Math.max(8, (bounds.halfWidthOrRadius || 20) * scale);
      ctx.beginPath();
      ctx.arc(c.x, c.y, r, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();

      if (bounds.shape === 'CustomDiff' && bounds.cutoutRadiusOrHalfWidth > 0) {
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
    } else if (bounds.shape === 'Rect') {
      const hw = Math.max(8, (bounds.halfWidthOrRadius || 20) * scale);
      const hl = Math.max(8, (bounds.halfLength || bounds.halfWidthOrRadius || 20) * scale);
      ctx.translate(c.x, c.y);
      ctx.rotate(bounds.rotationRad || 0);
      ctx.beginPath();
      ctx.rect(-hw, -hl, hw * 2, hl * 2);
      ctx.fill();
      ctx.stroke();
    } else if (bounds.shape === 'ConvexPolygon' && Array.isArray(bounds.vertices) && bounds.vertices.length >= 3) {
      ctx.beginPath();
      bounds.vertices.forEach((v, idx) => {
        const p = toScreen(v.x, v.z);
        if (idx === 0) ctx.moveTo(p.x, p.y);
        else ctx.lineTo(p.x, p.y);
      });
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
    }
    ctx.restore();
  }

  // 1. Flow DAG & 2D Coordinate Map Renderer
  function renderFlowCanvas(canvas, flow, options) {
    const { ctx, w, h } = setupHiDpiCanvas(canvas);
    ctx.clearRect(0, 0, w, h);
    drawGrid(ctx, w, h);

    if (!flow || !Array.isArray(flow.nodes) || flow.nodes.length === 0) {
      ctx.fillStyle = '#64748b';
      ctx.font = '13px system-ui, sans-serif';
      ctx.textAlign = 'center';
      ctx.fillText('No dungeon flow loaded', w / 2, h / 2);
      return [];
    }

    const mode = options.mode || 'dag';
    const panX = options.panX || 0;
    const panY = options.panY || 0;
    const zoom = options.zoom || 1;
    const selectedId = options.selectedNodeId || null;

    const hitBoxes = [];
    const nodePos = new Map();

    if (mode === 'dag') {
      const cols = Math.max(3, Math.min(5, Math.ceil(Math.sqrt(flow.nodes.length))));
      const cellW = Math.max(148, (w - 80) / cols);
      const cellH = 88;
      flow.nodes.forEach((n, i) => {
        const row = Math.floor(i / cols);
        const colInRow = i % cols;
        const col = row % 2 === 0 ? colInRow : cols - 1 - colInRow;
        const sx = 54 + col * cellW + panX;
        const sy = 56 + row * cellH + panY;
        nodePos.set(n.nodeId, { x: sx * zoom, y: sy * zoom });
      });
    } else {
      let minX = Infinity, maxX = -Infinity, minZ = Infinity, maxZ = -Infinity;
      const positioned = flow.nodes.filter(n => n.position);
      positioned.forEach(n => {
        minX = Math.min(minX, n.position.x);
        maxX = Math.max(maxX, n.position.x);
        minZ = Math.min(minZ, n.position.z);
        maxZ = Math.max(maxZ, n.position.z);
      });
      if (!Number.isFinite(minX)) {
        minX = -50; maxX = 50; minZ = -50; maxZ = 50;
      }
      const spanX = Math.max(30, maxX - minX + 40);
      const spanZ = Math.max(30, maxZ - minZ + 40);
      const scale = Math.min((w - 110) / spanX, (h - 110) / spanZ) * zoom;
      const cx = (minX + maxX) * 0.5;
      const cz = (minZ + maxZ) * 0.5;
      const toScreen = (wx, wz) => ({
        x: w * 0.5 + (wx - cx) * scale + panX,
        y: h * 0.5 + (wz - cz) * scale + panY,
      });

      flow.nodes.forEach(n => {
        if (n.kind === 'Boss' && n.arenaBounds) {
          drawArenaBounds(ctx, n.arenaBounds, toScreen, scale);
        }
      });

      let lastScreen = toScreen(cx, cz);
      flow.nodes.forEach((n, i) => {
        if (n.position) {
          lastScreen = toScreen(n.position.x, n.position.z);
          nodePos.set(n.nodeId, lastScreen);
        } else {
          nodePos.set(n.nodeId, { x: lastScreen.x + 28, y: lastScreen.y + 24 + (i % 3) * 14 });
        }
      });
    }

    (flow.edges || []).forEach(e => {
      const a = nodePos.get(e.from);
      const b = nodePos.get(e.to);
      if (a && b) {
        const color = e.label === 'true' ? '#22c55e' : (e.label === 'false' ? '#f59e0b' : 'rgba(148, 163, 184, 0.55)');
        drawArrow(ctx, a.x, a.y, b.x, b.y, color, e.label);
      }
    });

    flow.nodes.forEach(n => {
      const p = nodePos.get(n.nodeId);
      if (!p) return;
      const color = NODE_COLORS[n.kind] || '#94a3b8';
      const isSel = n.nodeId === selectedId;
      const r = n.kind === 'Boss' ? 16 : 12;

      ctx.save();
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
      ctx.fillText(String(n.index + 1), p.x, p.y);

      ctx.fillStyle = isSel ? '#38bdf8' : '#cbd5e1';
      ctx.font = '11px system-ui, sans-serif';
      ctx.textAlign = 'center';
      ctx.fillText(n.nodeId, p.x, p.y + r + 13);
      ctx.restore();

      hitBoxes.push({ node: n, x: p.x, y: p.y, r: r + 8 });
    });

    return hitBoxes;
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

    // Compass & Waymarks (A/B/C/D)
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

    // Boss center marker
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

    // 8-Player strategy spots based on preset role priority & CW/CCW direction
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

      // Rotation arc hint arrow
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

    // Compute world bounds across all points in current frame + landmarks + optional waymarks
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

    // Reference arena circle
    const centerPt = toScreen(cx, cz);
    ctx.strokeStyle = 'rgba(148, 163, 184, 0.22)';
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.arc(centerPt.x, centerPt.y, 20 * scale, 0, Math.PI * 2);
    ctx.stroke();

    // Draw Hazards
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

    // Draw Optional FFXIV Waymarks Layer (hidden cleanly when absent/empty)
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

    // Draw Persistent Blackboard Landmarks (NL-1/2/3, CRYSTAL)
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

    // Draw Player Trajectory Trail (recent 40 frames)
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

    // Draw Actors (Bosses & Allies)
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

    // Move target vector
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

    // Lagged server shadow if present
    if (Number.isFinite(frame.serverX) && Number.isFinite(frame.serverZ)) {
      const srvPt = toScreen(frame.serverX, frame.serverZ);
      ctx.beginPath();
      ctx.arc(srvPt.x, srvPt.y, 6, 0, Math.PI * 2);
      ctx.strokeStyle = 'rgba(56, 189, 248, 0.55)';
      ctx.lineWidth = 1.5;
      ctx.stroke();
    }

    // Draw HumanGhost dotted trail & semi-transparent overlay (when present in tri-replay)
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

    // Local Player
    ctx.beginPath();
    ctx.arc(selfPt.x, selfPt.y, 8, 0, Math.PI * 2);
    ctx.fillStyle = '#38bdf8';
    ctx.fill();
    ctx.strokeStyle = '#f8fafc';
    ctx.lineWidth = 2;
    ctx.stroke();

    // Highlight Unplanned Hit Pulse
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

    // Anomaly pins (clickable)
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

    // Playhead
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
