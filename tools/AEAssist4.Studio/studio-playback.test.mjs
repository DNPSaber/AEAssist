import test from 'node:test';
import assert from 'node:assert/strict';

globalThis.document = { querySelector: () => null };
const { frameAt, sampleFrame } = await import('./StudioAssets/studio-player.js');
const { snapAt } = await import('./StudioAssets/studio-timeline-gantt.js');
delete globalThis.document;

test('Seeking selects the last frame at a timestamp and clamps to available samples', () => {
  const tape = [110, 113, 113, 145, 970].map(atMs => ({ atMs }));
  assert.deepEqual([-1, 110, 112, 113, 930, 970, 1200].map(t => frameAt(tape, t)), [0, 0, 0, 2, 3, 4, 4]);
  assert.equal(sampleFrame([], 0, 500), null);
});

test('Scrubbing interpolates matching actors and heading across the angle boundary without replaying expired damage', () => {
  const actor = (id, x, z, facing = 0) => ({ id, x, z, facing });
  const frames = [
    { atMs: 50, clientX: 5, clientZ: 0, hazards: [{ expiresAtMs: 99 }, { expiresAtMs: 100 }, { expiresAtMs: 101 }],
      actors: [actor(1, 0, 2, Math.PI - 0.2), actor(3, 9, 1)] },
    { atMs: 150, clientX: 9, clientZ: 2, actors: [actor(4, 0, 1), actor(1, 4, 8, -Math.PI + 0.2)] },
  ];
  const draw = sampleFrame(frames, 0, 100);
  assert.deepEqual([draw.clientX, draw.clientZ, draw.atMs], [7, 1, 100]);
  assert.deepEqual(draw.hazards, [{ expiresAtMs: 101 }]);
  assert.deepEqual(draw.actors.map(a => [a.id, a.x, a.z]), [[1, 2, 5], [3, 9, 1]]);
  assert.ok(Math.abs(draw.actors[0].facing - Math.PI) < 1e-7);
  assert.equal(sampleFrame(frames, 0, 50).hazards.length, 3);
  assert.equal(frames[0].actors[0].x, 0);
});

test('Overlapping actors remain visible and the local heading follows the shortest turn', () => {
  const actors = [{ id: 2, kind: 'Player' }, { id: 1, kind: 'Player' }, { id: 3, kind: 'Boss' }]
    .map(a => ({ ...a, x: 5, z: 4 }));
  const start = { atMs: 0, actors, clientX: 5, clientZ: 4, clientActorId: 1, clientFacingRad: Math.PI - .2 };
  const frames = [start, { ...start, atMs: 100, clientFacingRad: -Math.PI + .2 }];
  for (const t of [0, 50, 100])
    assert.deepEqual(sampleFrame(frames, t === 100 ? 1 : 0, t).actors.map(a => a.id), [2, 3]);
  assert.ok(Math.abs(sampleFrame(frames, 0, 50).clientFacingRad - Math.PI) < 1e-7);
  assert.equal(sampleFrame([{ ...start, clientActorId: null }], 0, 0).actors.length, 3);
  assert.equal(actors.length, 3);
});

test('A teleport or a gap in the recording never invents a route', () => {
  const start = { atMs: 100, ghostX: 1, ghostZ: 2 };
  const teleport = { ...start, atMs: 200, ghostX: 51 };
  const sparse = { ...start, atMs: 2400, ghostX: 11 };
  assert.equal(sampleFrame([start, teleport], 0, 150).ghostX, 1);
  assert.equal(sampleFrame([start, sparse], 0, 1100).ghostX, 1);
});

test('Gantt drags preserve phase order, impact times, and generated job constraints', () => {
  const phases = [0, 10000, 18000].map(atMs => ({ atMs }));
  const draft = { durationMs: 25000, phases };
  assert.equal(snapAt(draft, phases[0], 3100), 0);
  assert.equal(snapAt(draft, phases[1], -300), 1);
  assert.equal(snapAt(draft, phases[1], 13543, 100), 13500);
  assert.equal(snapAt(draft, phases[1], 19000), 17999);
  assert.equal(snapAt(draft, phases[2], 25000), 24999);
  const mechanic = { actionId: 22, castMs: 2400, impactOffsetMs: 2700 };
  assert.equal(snapAt(draft, mechanic, 24900), 22300);
  const window = { key: '0/OnMechanic/p1', minMs: 700, maxMs: 1500 };
  assert.equal(snapAt(draft, window, 500), 700);
  assert.equal(snapAt(draft, window, 1510), 1500);
});
