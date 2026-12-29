---
name: aeassist4-encounter-timeline
description: Create, generate, or edit AEAssist4 schema v4 boss encounter timelines (.encounter.json) from FFLogs logs, Lumina action lookups, or manual phase-graph specifications.
---

# AEAssist4 Encounter Timeline

Use this skill when creating or updating a boss encounter timeline (`*.encounter.json`) in AEAssist4 schema v4.

## CLI Resolution

Always resolve the validator CLI dynamically (never hardcode machine paths):

1. `$env:AEASSIST4_TIMELINE_CLI`
2. `aeassist4-skills.config.json` (`cliDllPath` in the installed skills root)
3. `%LocalAppData%\AEAssist4\timeline-cli.json` (`cliDllPath` in user config)
4. `./cli/AEAssist4.Timeline.Validator.dll`
5. `./Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll`

```powershell
$LocalAppData = if ($env:LOCALAPPDATA) { $env:LOCALAPPDATA } else { [Environment]::GetFolderPath("LocalApplicationData") }
$CfgPaths = @($(if ($r = Get-Variable PSScriptRoot -ValueOnly -EA 0) { Join-Path (Split-Path -Parent $r) "aeassist4-skills.config.json" })) + @(
    "./aeassist4-skills.config.json", "$HOME\.claude\skills\aeassist4-skills.config.json", "$HOME\.agents\skills\aeassist4-skills.config.json",
    "$HOME\.gemini\antigravity\skills\aeassist4-skills.config.json", "$HOME\.cursor\skills\aeassist4-skills.config.json",
    $(if ($LocalAppData) { "$LocalAppData\AEAssist4\timeline-cli.json" })
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -Unique
$Cfgs = @($CfgPaths | ForEach-Object { try { Get-Content $_ -Raw | ConvertFrom-Json } catch { $null } } | Where-Object { $_ })
$GetCfg = { param($k) $Cfgs | ForEach-Object { $p = $_.PSObject.Properties[$k]; if ($p -and $p.Value) { $p.Value } } }
$CliDll = @($env:AEASSIST4_TIMELINE_CLI) + @(& $GetCfg "cliDllPath") + @("./cli/AEAssist4.Timeline.Validator.dll", "Output\Tools\Timeline.Validator\AEAssist4.Timeline.Validator.dll") | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
$CliDir = if ($CliDll) { Split-Path -Parent $CliDll } else { $null }
$ScriptsDir = @(& $GetCfg "scriptsDir") + @("./scripts", ".agents\skills\scripts") | Where-Object { $_ -and (Test-Path (Join-Path $_ "render_timeline_html.py")) } | Select-Object -First 1
$CapabilitiesDir = @(& $GetCfg "capabilitiesDir") + @(if ($CliDir) { Join-Path $CliDir "..\capabilities" }) + @("./capabilities", "Output\Release\TimelineSkills\capabilities", "Output\Debug\TimelineSkills\capabilities") | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
```

## One-Time FFLogs Setup

Save FFLogs OAuth credentials once via `init` (stored in `%LocalAppData%\AEAssist4\timeline-cli.json`, or pass `--credentials` / `FFLOGS_CLIENT_ID` + `FFLOGS_CLIENT_SECRET`):

```powershell
dotnet $CliDll init --client-id <id> --client-secret <secret> --realm cn
dotnet $CliDll init --show
```

## Workflow

### Option A: Analyze + AI phase spec + Compose (preferred)

Phase segmentation is a judgment call about what the fight actually contains, so it is **yours to author**, not a script's. The CLI keeps the mechanical half only:

```powershell
# 1. mechanical analysis: normalize logs, drop pets/mirrors/auto-attacks/FFLogs synthetic ids
#    (500000 combined DoTs, >= 1000000), collect boss HP samples,
#    phase candidates and the merged event sequence
dotnet $CliDll analyze-encounter `
  --encounter <fflogs-encounter-id> --realm cn `
  --cache-dir artifacts/timeline-gen/cache `
  [--resample] `
  --id <encounter-id> --title "<Encounter Title>" --territory-id <uint> `
  --lumina-json <lumina.json> `
  [--names specs/<category>/<encounter-id>.names.json] `
  --out artifacts/timeline-gen/analysis/<encounter-id>.analysis.json

# 2. YOU write either a C# phase spec script specs/<category>/<encounter-id>.phases.cs (preferred)
#    or JSON specs/<category>/<encounter-id>.phases.json, plus <encounter-id>.names.json when needed

# 3. mechanical compose: split events per fight at each phase boundary, re-anchor offsets
#    to the new phase, recompose sync points/windows, run L1+L2 before writing
dotnet $CliDll compose-encounter `
  --analysis artifacts/timeline-gen/analysis/<encounter-id>.analysis.json `
  --phase-script specs/<category>/<encounter-id>.phases.cs `
  --out <encounter-id>.encounter.json
# Or with JSON spec:
#   --phase-spec specs/<category>/<encounter-id>.phases.json
```

`analyze-encounter` accepts the same sampling options as `generate-encounter` (`--encounter`, `--reports`, `--realm`, `--cache-dir`, `--resample`, `--lumina-json`/`--lumina-dir`, `--credentials`). Cache files require `cacheSchemaVersion >= 2` (which captures the 3rd `Friendlies/Casts` stream filtered to `DefensiveActionCatalog`); pass `--resample` (with valid FFLogs credentials) to re-fetch and upgrade legacy v0/v1 caches. On v2 logs, `compose-encounter` and `generate-encounter` default to `PlayerResponseAnchored` 4-signal distillation (keeping Arm's Length/Surecast knockbacks, Provoke/Shirk tank swaps, mitigated/lethal raidwides & tankbusters, multi-hit bursts collapsed within `<= 2500ms`, tail enrages, and `keepActions[]`) while keeping all events for phase anchors/syncPoints/expectedDurationMs and assigning stable IDs `{phaseId}_{actionId}_{occurrence}`. `--names` takes an optional author-written name override map (`{"11475": "家长会·风", "_source": "evidence"}`) that replaces the `unknown_<hex>` placeholders FFLogs emits for abilities the game's Action sheet does not contain — never invent a name, only fill one you can source from a hand-written timeline, a guide, or the fight's own act structure. It reports `events`, `bosses`, `candidates` and `unresolved` counts; candidates are hints (`boss-hp-depleted`, `ability-cast`, `untargetable`), never a finished phase list.

#### C# Phase Spec DSL (`--phase-script <slug>.phases.cs`)

Prefer `--phase-script <slug>.phases.cs` when authoring complex phase graphs. `PhaseSpecScriptCompiler` compiles scripts implementing `IEncounterPhaseSpecScript` against `EncounterPhaseSpecBuilder` and `TriggerSpec` helpers:
- `TriggerSpec.Retire(entityDataId, bnpcNameId, hpPercent)` / `TriggerSpec.GuardedRetire(...)`: builds `all(hp-below, targetable-changed:false)` (and optional time gate) with matching actor filters so retirements do not drift or match the wrong actor.
- `TriggerSpec.PacketWithFallback(packetTrigger, fallbackCastOrEffect)`: wraps packet-only triggers (`headmarker`, `tether`, `map-effect`, `director-update`, `action-timeline`) inside `any(packet, fallback)` to satisfy `L2-PACKET-ONLY-TRIGGER-NO-FALLBACK`.
- Standard `TriggerSpec` factories cover `Cast`/`CastFinish`, `Effect`, `StatusGained`/`StatusLost`, `HpBelow`, `ActorSpawn`/`ActorDespawn`, `TargetableChanged`, `VoiceLine`, `WeatherChanged(byte weatherId, int occurrence = 1)`, `Time`, `Variable`, `Any`, and `All`.

Rules for the phase spec you author:

- Prefer the opening **observed `begincast`** of the new boss/add set, not a `cast` completion or damage event. If the old boss retires first, represent the gap with a separate phase. Use `start: {actionId, retirementGameId}` to find the final retirement before that cast and `windowGameId` on phases for actor-local downtime. Re-analyze old logs to obtain `castStarts` and `targetability`. `start` also supports `eventKind: "cast" | "effect" | "status"` (`statusId`, optional `entityDataId`).
- For unordered phase pools (e.g., UWU primal roulette), tag contiguous pool phases with the same `"pool": "<name>"`: `compose-encounter` resolves each pool member's anchor per fight, sorts them chronologically within each fight, and slices `[anchor_k, nextAnchor_k)` per fight so each phase collects 100%-aligned events regardless of execution order. Use `"keepActions": [actionId, ...]` on a phase to retain specific non-damaging/unmitigated actions through 4-signal distillation.
- For simultaneous targets use `windowGameIds` instead of `windowGameId`: downtime is their intersection; `[]` explicitly disables inference. A brief disappearance can occur at zero HP (TEA). When justified, gate a same-instance retirement pair with an outer `all(time, all(hp-below, targetable-changed))`, not three independent predicates.
- `start` may be `{actionId, occurrence}`, `{eventKind: "effect", actionId, occurrence}`, `{eventKind: "status", statusId, occurrence?, entityDataId?}`, or `{atMs, toleranceMs}`; `atMs` snaps to the nearest existing event within tolerance (default 5000 ms), so do not hand-tune timestamps.
- Give every phase a `rationale` explaining *why* the content belongs there (HP gates, boss swaps, untargetable transitions, fixed-time phases). Write it for the next editor, not for the machine.
- The first phase may omit `start` (anchor 0). Phase order = array order, `phases[0]` is `initialPhaseId`.
- Compose splits each fight first, then re-counts abilities per phase. Review `skippable` tails, unresolved timing, the fastest and slowest **per-phase** paths and late extensions. Keep recovery edges below normal paths in priority. Never infer a fixed HP threshold from a single extension.

```json
{
  "schemaVersion": 1,
  "encounterId": "uwu",
  "title": "究极神兵绝境战",
  "author": "aeassist4-encounter-timeline skill",
  "notes": "整体划分依据",
  "phases": [
    { "id": "p1", "name": "P1", "rationale": "…",
      "transitions": [ { "to": "p2", "trigger": { "kind": "ability-cast", "actionId": 11103 }, "priority": 2 },
                       { "to": "p2", "trigger": { "kind": "ability-cast", "actionId": 11102 }, "entryOffsetMs": 7282 } ] },
    { "id": "p2", "name": "P2", "rationale": "…",
      "start": { "actionId": 11103, "occurrence": 1 },
      "transitions": [] }
  ]
}
```

Compose accepts `ability-cast` (`actionId`, optional `occurrence`, optional `stage: "start" | "finish"`), `action-effect` (`actionId`, optional `occurrence`), `hp-below` (`hpPercent`), `actor-spawn` (`nameId`/`entityDataId`), `actor-despawn` (`nameId`/`entityDataId`, `allCleared`), `targetable-changed` (`targetable`), `voice-line` (`text` and/or `yellId`), `status-changed` (`statusId`, `gained`, `minStacks`, `occurrence`), `headmarker` (`iconId`, `occurrence`), `tether` (`tetherId`, `active`, `occurrence`), `map-effect` (`index`, `state`, `occurrence`), `director-update` (`updateId`, `param1`, `occurrence`), `action-timeline` (`timelineId`, `occurrence`), `weather-changed` (`weatherId`, optional `occurrence`), `time` (`atMs`), `variable` (`variableName`/`variableValue`), plus `any` / `all` with `children[]`. Packet-only triggers (`headmarker`, `tether`, `map-effect`, `director-update`, `action-timeline`) should include an `any(..., ability-cast|action-effect)` fallback (otherwise L2 emits `L2-PACKET-ONLY-TRIGGER-NO-FALLBACK`). `weather-changed` reads `EncounterSnapshot.WeatherId` directly from game memory (not packet-only) and fires on weather transitions into `weatherId`; prefer boss `ability-cast` or `all(hp-below, targetable-changed)` when clean cast/retirement signals exist, and use `weather-changed` for arena/phase environment swaps or as a recovery/secondary edge alongside casts/untargetable transitions. For retirement use `all` of `hp-below` and `targetable-changed:false` with identical verified `entityDataId` or `bnpcNameId` filters to match one instance. Never copy FFLogs gameID into a name filter. Keep an independent opening cast edge if retirement is missed.

`trigger.occurrence` (1–64, default 1) counts from phase entry. There is no automatic time backstop. Use a verified secondary cast with `entryOffsetMs` equal to the time already elapsed in the destination phase. Allow a timer only after an independently confirmed fixed checkpoint.

Before shipping, run `dotnet $CliDll replay-encounter --encounter <file> --oracle <oracle> --cache-dir <cache> --set <training|holdout|confirmation> --json <report>` on disjoint kills, then repeat with `--drop-first-cast <id>` for each main cast. Author the oracle separately from the schedule: `encounterId` (numeric), `fights`, `holdout`, `confirmation` (arrays of `reportCode_fightId` cache stems), `dataIds` (verified gameID → DataId), `boundaries` (ordered `{phase, cast?, effect?, retirement?, recovery?, pool?}`; first phase at pull). Require exact order and both entry time and entry clock within 500ms. Do not call synthetic L5 trajectories real-log verification, or log replay a live-client test. Rebuild paired job hashes after changes.

#### One duty split across several FFLogs encounters

FFLogs sometimes splits a single duty into consecutive encounters (e.g. M12S is `104` Lindwurm then `105` Lindwurm II). Run Option A once per segment, then merge mechanically using the repo-only helper `acr/config/timelines/tools/merge-encounter-parts.py` (available in an AEAssist4 repository checkout; not shipped inside the standalone `TimelineSkills/` bundle):

```powershell
python acr/config/timelines/tools/merge-encounter-parts.py `
  --part composed/m12s.encounter.json --part composed/m12s-p2.encounter.json `
  --link-action 46376 --restart-action 46376 --recovery-action 46296 --recovery-offset-ms 14569 `
  --out composed/m12s.merged.encounter.json
```

- Do **not** offset the later segment's events by the earlier segment's length: the runtime zeroes the phase clock on every phase entry, so offsets inside a phase are always relative to that phase's own anchor. Only `schedule.segments` moves by the earlier `lengthMs`.
- Anchor each later segment on its own opening cast (compose `start`), never on segment offset 0 — the first seconds of a segment are usually adds walking in with no damage mechanics.
- `--link-action` wires "finish segment 1 → segment 2". `--restart-action` (usually the same ability) also wires the **initial** phase to segment 2's first phase, which covers the checkpoint case: wiping inside segment 2 restarts the fight at segment 2, and the phase graph must be able to jump straight there instead of waiting for a segment-1 trigger that will never come.
- Re-run `validate --level=all` on the merged document; the merged `lengthMs` is the sum of segment durations.


### Option B: Generate without phases from FFLogs URLs or Encounter ID

Use `generate-encounter` only for fights that genuinely have no phase structure; it flattens every event into `phases[0]`. It accepts full FFLogs report URLs directly (supports `www.fflogs.com`, `cn.fflogs.com`, `ja.fflogs.com`, `?fight=<id>`, `#fight=<id>`, or `code:fightId`; `cn.` URLs auto-infer `--realm cn`):

```powershell
dotnet $CliDll generate-encounter `
  --reports "https://cn.fflogs.com/reports/abc123#fight=4,https://cn.fflogs.com/reports/xyz987?fight=12" `
  --id <encounter-id> `
  --title "<Encounter Title>" `
  --territory-id <uint> `
  --out <encounter-id>.encounter.json
```

Or sample by FFLogs encounter ranking ID:

```powershell
dotnet $CliDll generate-encounter `
  --encounter <fflogs-encounter-id> `
  --realm cn `
  --id <encounter-id> `
  --title "<Encounter Title>" `
  --territory-id <uint> `
  --out <encounter-id>.encounter.json
```

Useful options:
- `--reports <url|code:fight,...>`: sample explicit FFLogs report URLs or `code:fightId` pairs instead of ranking search.
- `--cache-dir <dir>`: reuse cached FFLogs v2 (`cacheSchemaVersion >= 2`) responses offline.
- `--resample`: ignore stale/existing cache files and re-fetch online (writes `cacheSchemaVersion: 2` with player defensive casts).
- `--lumina-json <path>` or `--lumina-dir <dir>`: resolve action names and damage types.
- `--credentials <path>`: override saved `timeline-cli.json` credentials with a JSON file (`clientId`, `clientSecret`).

### Option C: Author or Edit Manually

1. Read [references/encounter-schema-v4.md](references/encounter-schema-v4.md) for the exact schema v4 whitelist, `phaseGraph` triggers, `events[]`, `windows[]`, `targets[]`, and `dotBlacklist[]`.
2. Model boss phase transitions explicitly using `schedule.phaseGraph` (`initialPhaseId`, `phases[]`, `transitions[]`, `syncPoints[]`) instead of flattening conditional phases into fixed timestamps.
3. Mark potentially skipped tail mechanics with `"skippable": true`.
4. Never put job-specific actions, `burstWindows`, or mitigation commands into `.encounter.json` — those belong in `.job.json`.

### Optional Encounter Sensor Scripts (`scripts[]`)

When `schedule.phaseGraph` requires `TimelinePhaseTriggerKind.Variable` transitions driven by multi-signal boss/mechanic state, `.encounter.json` may declare an optional relative `scripts[]` array (e.g. `"scripts": ["scripts/EncounterSensor.cs"]`, no `..` traversal) implementing `ITimelineEncounterScript`:

- **Strictly job-agnostic**: `ITimelineEncounterPlan` and `ITimelineEncounterContext` expose only `Phases`, `DeclareVariable(name, defaultValue, params allowedValues)`, `DeclareFlag`, `DeclareInt`, `OnPhaseEnter` / `OnBossCast` / `OnStatusApplied` / `OnCombatEvent` / `OnPhaseFrame`, and terminal `.SetVariable(name, value)` / `.Observe(MethodGroup)` (zero job commands, mutations, hotkeys, or burst controls).
- **Rules & bounds**: `done_` is reserved by `EncounterPhaseTracker` (`TLEN006`), total `Variables + Flags + Ints <= 256`, all identifiers/values must be compile-time constants (`TLSC004`), and writes must target declared names and `AllowedValues` (`TLEN007`–`TLEN008`).
- **Runtime isolation**: `EncounterSensorHost` evaluates sensors before `EncounterPhaseTracker.Tick` each frame and uses an independent circuit breaker (tripping disables only sensor script callbacks while `TimelineSchedule` and job scripts continue).

## Inspect & Verify

After creating or editing the encounter file:

```powershell
dotnet $CliDll inspect --encounter-file <encounter-id>.encounter.json
dotnet $CliDll validate --level=L2 --encounter <encounter-id>.encounter.json
```

Ensure there are:
- Zero schema or interval ordering errors (`L1`).
- Zero unreachable phases, inescapable cycles, duplicate sibling triggers, or overlapping `syncPoints` (`L2`).

## Content Pack Layout & Index Validation

Authoring output format is unchanged: schema v4 encounter timelines (and optional sibling `forecast.json`, or `<slug>.forecast.json` for external standalone `.encounter.json`) live in the Pack v2 duty-centric content pack layout. Official axes live in the repository at `data/packs/_official/duties/<dutyKey>/timeline/encounter.json` (shipped as `Packs/_official/duties/<dutyKey>/timeline/encounter.json`); user/deployed axes live under `<packsDir>/<packId>/duties/<dutyKey>/timeline/encounter.json` (default pack id `local`). Deploy with `deploy --packs-dir <packsDir> --pack-id <id>`; `_official` is read-only and cannot be written.

In an AEAssist4 repository checkout, `data/packs/_official/pack.json` + `index/` is the read-only Pack v2 3-tier Merkle bundle index (all entries `root="bundle"`, `path="global|duties/..."`). Validate it from the repository root:

```powershell
dotnet $CliDll validate --level=all --pack data/packs/_official
```

`--pack` validates index integrity, L1/L2 encounter axes (including sibling `forecast.json` L1), forecast/index bindings and axis hashes; it is mutually exclusive with `--encounter`/`--job`/`--file` and never rewrites files. After editing pack timeline axes/scripts or forecasts, regenerate the index with the repo-only tool `dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official` (the standalone `TimelineSkills/` bundle ships only the Validator, so there you can run the read-only `validate --pack` when a repository root is available). The legacy `Duties/` and `Timelines/_baseline/` runtime roots are retired; per-axis `validate --level=all --encounter <enc> --job <job>` still works for L4/L5 acceptance.
