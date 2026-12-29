---
name: aeassist-combat-log
description: Analyze AEAssist4 structured combat logs (combat-log-v1 .jsonl, Log/combats directories, or packed .zip archives) using tools/combat-log-analyzer.mjs to diagnose ACR rotation bugs, Encounter Timeline phase/sensor bugs, and Job Timeline script/dispatch bugs.
---

# AEAssist4 Combat Log Analysis

Use `tools/combat-log-analyzer.mjs` (Node >= 20, zero dependencies) when a user shares a `.jsonl` combat log, a `Log/` or `Log/combats/` directory, or a `.zip` archive from `pack-combat-logs.bat`.

- Live plugin state & Debug RPC: see [aeassist-diagnose](../aeassist-diagnose/SKILL.md).
- Static/L1–L5 timeline verification: see [aeassist4-timeline-verify](../aeassist4-timeline-verify/SKILL.md).
- Full field specification: see [docs/combat-log-schema-v1.md](../../../docs/combat-log-schema-v1.md).

## Step 1: Inventory & Automated Triage

Fights are sorted newest-first (`--fight 1` is the latest fight). Always start with `list`, `summary`, and `diagnose`:

```powershell
# 1. List all fights in a .zip, directory, or .jsonl
node tools/combat-log-analyzer.mjs list <target>

# 2. High-level fight overview (meta, phases, timeline status, action/plan/mit stats, top anomalies)
node tools/combat-log-analyzer.mjs summary <target> --fight 1

# 3. Automated anomaly detection (focus: all | acr | encounter | job)
node tools/combat-log-analyzer.mjs diagnose <target> --fight 1 --focus all
```

## Diagnostic Recipes by Bug Area

### 1. ACR Rotation / Scheduling / Targeting Bugs (`--focus acr`)

Check `summary` `Toggles:` (`aoe`, `burst`, `autoMit`, `dutyMode`), `aoe_disabled` / `burst_disabled` findings (turning off AoE skips splash-damage skills too), GCD dead zones (`> 3000ms`), `sched.submit.fail`, `sched.cast.block`, `sched.no_decision`, `target.reject`, `frame.skip`, `frame.gauge.*`, and ACR logs:

```powershell
# Automated ACR triage
node tools/combat-log-analyzer.mjs diagnose <target> --fight 1 --focus acr

# Inspect all warnings/errors and ACR logs with 3 surrounding events
node tools/combat-log-analyzer.mjs query <target> --fight 1 --lvl wrn,err --context 3

# Inspect a specific dead-zone window (supports ms, 12.5s, or 1:23.4)
node tools/combat-log-analyzer.mjs query <target> --fight 1 --from 1:10.0 --to 1:20.0 --cat sched,plan,target,frame

# Trace why a specific skill did not fire (by action ID or name)
node tools/combat-log-analyzer.mjs query <target> --fight 1 --action "Heavy Shot" --context 2
node tools/combat-log-analyzer.mjs query <target> --fight 1 --action 7405 --cat sched,req,plan --context 2

# Inspect target selection rejections or burst suppression
node tools/combat-log-analyzer.mjs query <target> --fight 1 --ev "target.reject,sched.burst.suppress,sched.exec.*" --limit 50
```

### 2. Encounter Timeline / Phase / Sensor Bugs (`--focus encounter`)

Check `enc.load`, `enc.phase.*` transitions, large sync drifts (`|deltaMs| > 1000`), `enc.sensor.error` / `enc.sensor.trip`, and `enc.bmr.*`:

```powershell
# Automated Encounter triage
node tools/combat-log-analyzer.mjs diagnose <target> --fight 1 --focus encounter

# Unified timeline view (combat.*, enc.*, job.*, req.mit.*, req.kb.*)
node tools/combat-log-analyzer.mjs timeline <target> --fight 1

# Filter timeline to one phase
node tools/combat-log-analyzer.mjs timeline <target> --fight 1 --phase P2

# Inspect sensor variables, watches, syncs, and errors
node tools/combat-log-analyzer.mjs query <target> --fight 1 --cat enc --ev "enc.load,enc.phase.*,enc.sensor.*,enc.bmr.*"
```

### 3. Job Timeline / Script / Dispatch Bugs (`--focus job`)

Check `job.load`, `job.compile` (stale/failed), `job.script.error` / `job.script.trip`, `job.action.drop`, `job.watch.expire`, and prolonged `job.hold_burst > 30000ms`:

```powershell
# Automated Job Timeline triage
node tools/combat-log-analyzer.mjs diagnose <target> --fight 1 --focus job

# Trace script dispatches, confirms, holds, and drops in phase time (--pt-from / --pt-to)
node tools/combat-log-analyzer.mjs query <target> --fight 1 --cat job,req --phase P2 --pt-from 0s --pt-to 45s

# Correlate job dispatches with scheduler acceptance/execution
node tools/combat-log-analyzer.mjs query <target> --fight 1 --ev "job.*,req.*,sched.submit.*,sched.burst.suppress" --context 1
```

### 4. Mechanics Avoidance / Solver / Caster Movement Bugs (`--focus trust`)

Deep solver/guard/mobility/tracker root-cause triage and coordinate-replay regression verification: see [aeassist-mechanics-triage](../aeassist-mechanics-triage/SKILL.md).

Correlate `cat="trust"` events with `enc.event` and scheduler cast/utility events (`sched.cast.cancel`, `sched.cast.block`, `sched.submit.ok` for `mechanics.sprint` / `mechanics.mobility`):

```powershell
# Automated mechanics / trust triage
node tools/combat-log-analyzer.mjs diagnose <target> --fight 1 --focus trust

# Inspect unplanned hits, arena mismatches, terrain diffs, and solver fallbacks
node tools/combat-log-analyzer.mjs query <target> --fight 1 --ev "trust.hit.unplanned,trust.arena_mismatch,trust.terrain.diff,trust.guard.fallback" --context 2

# Trace a movement / sprint / mobility / cast-cancel window alongside encounter events
node tools/combat-log-analyzer.mjs query <target> --fight 1 --from 1:06.0 --to 1:16.0 --ev "enc.event,trust.move.plan,trust.sprint.plan,sched.submit.ok,sched.cast.cancel,sched.cast.block"
```

Forensic triage checklist:
- **`trust.hit.unplanned` `coverage` classification**:
  - `script_active_hit_inside` / `auto_active_hit_inside`: genuine dodge failure (player stood inside an active hazard core).
  - `script_active_hit_outside`: verify Lumina cast geometry (`castType`, `effectRange`, `xAxis`, `omenId`, `targetArea`) directly on the matching `enc.event` (`CastStarted`); full-arena linear-proximity raidwides (`xAxis=100`, `omenId=690`, 0 Vuln Up gained) hit outside the lethal core as expected raidwide falloff, whereas narrow shapes indicate wrong radius/half-width/origin.
  - `script_owned_not_active`: check whether the action is an unavoidable `CombatHintKind.Raidwide` or an owned avoidable AoE whose script component failed to emit / expired early.
  - `untracked_no_cast`: instant uncast AoE not tracked by any active script/sensor hazard; check `trust.context` first (`scriptState=None` / `arena=Unbounded` indicates an unscripted duty falling back to `AutoHazardSensor`), otherwise check for an unmodeled instant pulse/chaser wave in the loaded script.
  - `auto_active_*` alongside script hazards: inspect `hazards` count jump at `CastStarted` for missing `RegisterOwnedIds` (`ActionId` incl. visual cast / `HeadmarkerId` / `TetherId`).
- **Common live failure signatures**:
  - **Early flip-flop on directional Tank cleave**: compare `Headmarker` target position at `T+0` vs final `ActionEffect` target position; if MT moved to bait a wide `Cone`/`Rect`, verify script emits `AllyOwnedDynamic` + `ownerEntityId` and `CooperativeHazardResolver` routes directional Tank cleaves through SRD (reserving immediate promotion for `Kind == Circle`).
  - **Premature `EndSec` expiry**: `trust.move.plan` jumps back into an active AoE (or fires panic `HardMobility`) milliseconds before `CastFinished`; check predicted timers that fail to resync on real `OnCastStarted`.
  - **High-frequency target ping-pong**: alternating `trust.move.plan` targets right when `CastStarted` increases `hazards` count (duplicate `AutoHazardSensor` emission from unregistered visual cast ID) or multi-tower bouncing (looping `SubmitGoal` instead of `SubmitSlotAssignment`).
  - **Unnecessary Sprint / short-range mobility / cast-cancel**: inspect `trust.sprint.plan` (`reason`, `dist`, `ttiSec`), `sched.submit.ok` (`source=mechanics.mobility`, `decisionSource=HardMobility|ScheduledMobility`), and whether `sched.cast.cancel` fired within the native queue window or lacked wave `+1` `SubmitFutureHazard` lookahead.
  - **`trust.arena_mismatch`**: `script_walkable_but_floor_missing` on multi-chamber/island fights usually means a void-spanning bounding rect instead of per-chamber bounds + `PlatformIslandSpec`; `script_outside_but_floor_solid` indicates stale arena bounds or `BossArenaGate` mismatch.
- **Cross-duty generalization**: after confirming a root cause against Lumina fields from `CastStarted`, `git grep` across `data/packs/_official/duties/*/scripts/` to fix systemic engine/component/script patterns across all duties rather than patching one territory in isolation.

### 5. Shareable Interactive HTML Report

Generate a self-contained single-file HTML log viewer for deep visual inspection:

```powershell
node tools/combat-log-analyzer.mjs html <target> --fight 1 --out artifacts/combat-report.html
```

## `combat-log-v1` Schema Cheat Sheet

- **File path**: `{LogDirectory}/combats/{yyyyMMdd_HHmmss}_T{territoryId}_{jobCode}_{seq:D4}.jsonl` (50 files retained).
- **Envelope**: `seq` (1-based), `t` (fight-relative ms; `<0` countdown, `>=0` combat), `m` (monotonic ms), `f` (frame seq, omitted if 0), `lvl` (`dbg|inf|wrn|err`), `cat`, `ev`, `phase`, `pt` (phaseElapsedMs), `src`, `msg`, `d`.
- **Lifecycle**: `combat.start` (first line), `combat.end` (last line, with `endReason`, `hadCombat`, `durationMs`, `droppedEvents`, `countsByLevel`, `countsByCategory`), `log.dropped` (`d.dropped`).
- **Categories (`cat`)**:
  - `combat`: `combat.start`, `combat.end`, `log.dropped`, `combat.heartbeat`, `combat.scope`, `combat.rotation`, `combat.toggle`, `combat.countdown`
  - `sched`: `sched.submit.ok`, `sched.submit.fail`, `sched.attempt`, `sched.cast.cancel`, `sched.cast.block`, `sched.no_decision`, `sched.opener`, `sched.exec.gate`, `sched.exec.not_usable`, `sched.exec.resolve_miss`, `sched.burst.suppress`, `sched.fault`, `sched.diag`
  - `plan`: `plan.transition`, `plan.wait`, `plan.window_blocked`
  - `req`: `req.manual.enqueue`, `req.manual.drop`, `req.accept`, `req.reject`, `req.expire`, `req.cmd.fault`, `req.mit.trigger`, `req.mit.skip`, `req.kb.trigger`
  - `target`: `target.reject`, `target.resolve_fail`, `target.override`, `target.enemy_list_unavailable`, `target.switch`
  - `frame`: `frame.skip`, `frame.event_loss`, `frame.gauge.drop`, `frame.gauge.anomaly`
  - `enc`: `enc.load`, `enc.phase.enter`, `enc.phase.transition`, `enc.phase.sync`, `enc.phase.count`, `enc.phase.reset`, `enc.sensor.var`, `enc.sensor.watch`, `enc.sensor.log`, `enc.sensor.error`, `enc.sensor.trip`, `enc.event`, `enc.bmr.hint`, `enc.bmr.unavailable`
  - `job`: `job.load`, `job.compile`, `job.run_reset`, `job.action.dispatch`, `job.action.drop`, `job.watch.fire`, `job.watch.expire`, `job.confirm`, `job.hold_burst`, `job.hold_interrupt`, `job.script.log`, `job.script.error`, `job.script.trip`
  - `acr`: `acr.log` (`src = <acrFolder>`)
  - `trust`: `trust.context`, `trust.move.plan`, `trust.sprint.plan`, `trust.hit.unplanned`, `trust.arena_mismatch`, `trust.terrain.diff`, `trust.guard.fallback`, `trust.choreo.stage`, `trust.mobility.exec`, `trust.dutyflow.node`
