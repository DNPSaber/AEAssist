# AEAssist4 Encounter Schema v4 Reference

An `.encounter.json` document describes boss/encounter facts only (job-agnostic).

## Top-Level Whitelist (`TimelineDocumentValidator`)

| Field | Required | Description |
|---|---|---|
| `schemaVersion` | Yes | Must be `4` |
| `kind` | Recommended | `"encounter"` |
| `id` | Recommended | Encounter identifier (e.g., `"m2s"`, `"fru"`) |
| `title` | Optional | Human-readable title (canonical fallback) |
| `titleI18n` | Optional | Localized title map `{ "zh-CN": "...", "en": "..." }` (non-empty string keys/values; excluded from `TimelineScheduleHash`) |
| `territoryId` | Optional | Game TerritoryType row ID (`uint`) |
| `contentId` | Optional | Game ContentFinderCondition row ID (`uint`) |
| `encounter` | Optional | FFLogs encounter ID (`int`) |
| `zone` | Optional | FFLogs zone ID (`int`) |
| `patch` | Optional | Patch label (e.g., `"7.5"`) |
| `layout` | Optional | Spatial arena layout metadata |
| `schedule` | Yes | Encounter schedule object (see below) |
| `scripts` | Optional | Relative `.cs` encounter sensor script paths (`ITimelineEncounterScript`; `..` traversal and absolute paths rejected) |
| `evidence` | Optional | Array of `{ kind, claim, sources?, metrics? }` provenance records |
| `unresolved` | Optional | Array of `{ id, kind, detail, currentDefault? }` open questions |

Unknown top-level properties are rejected.

## `schedule` Object (`TimelineScheduleReader`)

Allowed properties: `lengthMs`, `segments`, `dotBlacklist`, `targets`, `events`, `phaseGraph` (`burstWindows` is forbidden in encounter schedules).

- `lengthMs`: positive integer total fight length in milliseconds.
- `segments[]`: sorted, non-overlapping global windows `{ startMs, endMs, window }`:
  - `window`: `+`-separated flags from `untargetable | invulnerable | action-locked | player-dead`.
- `dotBlacklist[]`: `{ dataId, name?, nameI18n? }` enemies immune to DoTs (unique `dataId`).
- `targets[]`: `{ id, dataId, role, spawnMs, despawnMs?, targetable?, bnpcNameId?, name?, nameI18n? }`:
  - `dataId`: required positive integer (`> 0`).
  - `role`: `"focus"` or `"aoe"` (at most 2 `focus` targets may be targetable concurrently).
  - `targetable`: optional `[[startMs, endMs], ...]` intervals within `[spawnMs, despawnMs ?? lengthMs]`.
- `events[]`: global encounter mechanics (see Event Schema below).
- `phaseGraph`: `{ initialPhaseId, phases[] }` (`phases` must be a non-empty array).

## `phaseGraph.phases[]`

Allowed properties per phase:

| Field | Type | Notes |
|---|---|---|
| `id` | `string` | Unique phase ID |
| `name` | `string?` | Display name (excluded from `TimelineScheduleHash`) |
| `nameI18n` | `Record<string, string>?` | Localized display name map `{ "zh-CN": "...", "en": "..." }` (excluded from `TimelineScheduleHash`) |
| `entryTrigger` | `Trigger?` | Optional entry trigger metadata |
| `windows` | `PhaseWindow[]` | `{ offsetMs, durationMs, window, targetId? }`, sorted & non-overlapping per `targetId` |
| `events` | `Event[]` | Phase-local mechanics ordered by non-decreasing `offsetMs` |
| `transitions` | `Transition[]` | `{ targetPhaseId, trigger, priority?, entryOffsetMs? }`. Highest priority first, declaration order for ties. Keep recovery/checkpoint edges below the typical path used by job planning. `entryOffsetMs` (0..2147483647, default 0) sets elapsed time **on arrival**, not a delay. Nonzero offsets change the schedule fingerprint and require an updated host. |
| `syncPoints` | `SyncPoint[]` | `{ expectedOffsetMs, windowBeforeMs?, windowAfterMs?, trigger }` |
| `reentrant` | `bool` | `true` allows re-entering the phase (e.g., unordered phase pools) |
| `expectedDurationMs` | `long?` | Optional expected/median phase duration in milliseconds (must be `> 0`), used by `PhaseGraphNavigator`, `JobTimelineGenerator`, `L3`, and `L5` |

## Trigger Kinds (`trigger.kind`, max nesting depth `16`)

- `time`: `{ "kind": "time", "atMs": <long>=0 }`
- `hp-below`: `{ "kind": "hp-below", "hpPercent": <0..100], "entityDataId"?: <uint>, "bnpcNameId"?: <uint> }`
- `ability-cast`: `{ "kind": "ability-cast", "actionId": <uint>0, "entityDataId"?: <uint>, "bnpcNameId"?: <uint>, "occurrence"?: <1..64>, "stage"?: "start"|"finish" }`
- `action-effect`: `{ "kind": "action-effect", "actionId": <uint>0, "entityDataId"?: <uint>, "bnpcNameId"?: <uint>, "occurrence"?: <1..64> }` (`occurrence` counts that action's casts/effects since entering the current phase; default `1`)
- `actor-spawn`: `{ "kind": "actor-spawn", "nameId"?: <uint>, "entityDataId"?: <uint> }` (at least one of `nameId > 0` or `entityDataId > 0` is required)
- `actor-despawn`: `{ "kind": "actor-despawn", "nameId"?: <uint>, "entityDataId"?: <uint>, "allCleared"?: <bool> }`
- `targetable-changed`: `{ "kind": "targetable-changed", "targetable": <bool>, "entityDataId"?: <uint>, "bnpcNameId"?: <uint> }`
- `voice-line`: `{ "kind": "voice-line", "text"?: "<string>", "yellId"?: <uint> }` (at least one of `text` or `yellId > 0` is required)
- `status-changed`: `{ "kind": "status-changed", "statusId": <uint>0, "gained"?: <bool>, "minStacks"?: <uint>0, "entityDataId"?: <uint>, "bnpcNameId"?: <uint>, "occurrence"?: <1..64> }`
- `headmarker`: `{ "kind": "headmarker", "iconId": <uint>0, "entityDataId"?: <uint>, "bnpcNameId"?: <uint>, "occurrence"?: <1..64> }`
- `tether`: `{ "kind": "tether", "tetherId": <uint>0, "active"?: <bool>, "entityDataId"?: <uint>, "bnpcNameId"?: <uint>, "occurrence"?: <1..64> }`
- `map-effect`: `{ "kind": "map-effect", "index": <byte>, "state": <uint>, "occurrence"?: <1..64> }`
- `director-update`: `{ "kind": "director-update", "updateId": <uint>0, "param1"?: <uint>, "occurrence"?: <1..64> }`
- `action-timeline`: `{ "kind": "action-timeline", "timelineId": <ushort>0, "entityDataId"?: <uint>, "bnpcNameId"?: <uint>, "occurrence"?: <1..64> }`
- `weather-changed`: `{ "kind": "weather-changed", "weatherId": <byte>0, "occurrence"?: <1..64> }` (reads `EncounterSnapshot.WeatherId` from memory, fires on edge transition to `weatherId`; aliases `weatherChanged` / `WeatherChanged` accepted; useful for arena/skybox phase transitions or alongside boss casts/untargetable fallbacks)
- `variable`: `{ "kind": "variable", "variableName": "<string>", "variableValue"?: <scalar|null> }`
- `any` / `all`: `{ "kind": "any"|"all", "children"|"triggers": [ <Trigger>, ... ] }` (non-empty array)

## Event Schema (`events[]`)

Allowed properties:

- `id` (`string`, globally unique across all phases & root)
- `offsetMs` (`long >= 0`, relative to phase start or fight start; ordered by non-decreasing `offsetMs` within its container)
- `actionId` (`uint >= 0`, `0` if untyped)
- `name` (`string?`, display-only; excluded from `TimelineScheduleHash`)
- `nameI18n` (`Record<string, string>?`, optional localized display name map `{ "zh-CN": "...", "en": "..." }`; excluded from `TimelineScheduleHash`)
- `castMs` (`long >= 0`, default `0`)
- `impactOffsetMs` (`long >= 0`, default `castMs`)
- `kind` (**required**): `Raidwide | TankBuster | Bleed | MultiHit | Knockback | Stack | Spread | Enrage | Mechanic`
- `damageType` (**optional**, default `Unknown`): `Unknown | Physical | Magical | Darkness`
- `severity` (**optional**, default `Medium`): `Low | Medium | High | Lethal`
- `phaseId` (`string?`; in root `schedule.events[]` must reference a valid `phaseGraph.phases[].id`, and inside a phase's `events[]` must match that phase's `id`)
- `skippable` (`bool`, default `false`)
- `tags` (`string[]?`)

## Fingerprint (`TimelineScheduleHash`)

`TimelineScheduleHash.Of(schedule)` computes a 16-char lowercase hex SHA-256 fingerprint over structural and runtime-behavioral fields only (`lengthMs`, `segments`, `dotBlacklist[].dataId`, `targets[]` identity/lifetime, `burstWindows`, `events` timing/action/kind/damage/severity/tags, `phaseGraph` topology/triggers/windows/syncPoints). Pure display fields (`title`, `titleI18n`, `phase.name`, `event.name`, `target.name`, `dotBlacklist.name`, and all `*I18n` maps) are **excluded**, so translating or renaming display labels never breaks paired `.job.json` `encounterHash` bindings. `voice-line` `trigger.text` and `yellId` remain hashed because they affect runtime phase-transition matching (prefer `yellId` for client-language-independent triggers).
