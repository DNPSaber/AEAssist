---
name: aeassist4-job-timeline
description: Export ACR capability manifests and generate or customize AEAssist4 schema v4 job timelines (.job.json) and phase-scoped C# scripts (ITimelineJobScript) paired with encounter timelines.
---

# AEAssist4 Job Timeline

Use this skill to generate, parse, inspect, or customize a job-specific timeline (`*.job.json` + `scripts/P*.cs` implementing `ITimelineJobScript`) bound to an encounter timeline (`*.encounter.json`) and a target ACR (`acrId`).

## Architecture Overview

In schema v4, `.job.json` is a **minimal manifest** (`schemaVersion: 4`, `kind: "job"`, `acrId`, `id`, `title`, `territoryId?`, `encounterId`, `encounterHash`, `scripts[]`, `evidence?`, `unresolved?`).
All strategy logic (declared phases, flags/ints, phase-local burst windows, mechanic watches, and reactive watches) lives in phase-scoped C# scripts (`scripts/P*.cs`) implementing `AEAssist4.CombatRoutine.Contracts.ITimelineJobScript`.

## CLI Resolution

Resolve the validator CLI in precedence order (`$env:AEASSIST4_TIMELINE_CLI` -> `aeassist4-skills.config.json` -> `%LocalAppData%\AEAssist4\timeline-cli.json` -> `./cli/AEAssist4.Timeline.Validator.dll` -> `./Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll`):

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

## Workflow

### 1. Scan ACR Timeline API Docs & Capabilities

Never invent command names, command argument names/kinds, mutation keys, hotkey keys, action keys, facts, or gauge fields.

First, scan `<ACRDir>/timeline-api.md` (which includes the minimal `ITimelineJobScript` template, categorized commands with parameter specs and copy-paste snippets, facts for `context.TryGetFact(...)`, gauge fields, mutations, hotkeys, and action keys) and `<ACRDir>/timeline-api.json` located next to `<ACR>.dll` in the target ACR folder (e.g., `Output/Release/ACR/<Name>/timeline-api.md`). If not present yet, export them from the built ACR folder:

```powershell
# Generate timeline-api.md & timeline-api.json into each ACR folder (or --out-dir)
dotnet $CliDll export-api --acr-dir <ACRDir>

# Export machine-readable capability manifest JSON for L3/L4 validation
dotnet $CliDll export-capabilities --acr-dir <ACRDir> --out-dir ./capabilities
```

> Note: Pass `--acr-dir <path>` whenever invoking `export-api`, `export-capabilities`, `verify-acr`, or `validate --level=L5` from outside a repository root or a directory that has a sibling `ACR/` folder.

### 2. Audit Mechanics & Generate Initial `.job.json` + `scripts/P*.cs`

Use any built-in profile from `job-profiles/` (all 21 standard combat jobs: `astrologian`, `bard`, `blackmage`, `dancer`, `darkknight`, `dragoon`, `gunbreaker`, `machinist`, `monk`, `ninja`, `paladin`, `pictomancer`, `reaper`, `redmage`, `sage`, `samurai`, `scholar`, `summoner`, `viper`, `warrior`, `whitemage`) or a custom profile JSON path:

```powershell
# Audit phase-local mechanic bindings and gaps in the encounter
dotnet $CliDll audit-mechanics --encounter-file <fight.encounter.json> --out <audit.json>

# Scaffold minimal <fight.job.json> + phase-grouped scripts/P*.cs
dotnet $CliDll generate-job `
  --encounter-file <fight.encounter.json> `
  --profile bard `
  --out <fight.job.json> `
  [--job-casts <observed-burst-ms.json>]
```

- `--job-casts <casts.json>` supplies a JSON array of observed burst cast timestamps (`long[]` ms) to align generated burst windows.

`generate-job` automatically:
- Copies `territoryId` (when present) and computes `encounterHash` matching `TimelineScheduleHash.Of(schedule)`
- Emits a minimal `<slug>.job.json` referencing generated `scripts/P*.cs` files
- Groups phases into logical `scripts/<Prefix>_<SafeName>.cs` `ITimelineJobScript` classes (`plan.Phases(...)`)
- Emits `AllowBurstWindow` / `HoldBurstWindow` calls across downtime (`burstProfile.cycleMs` 120s loop and optional `minorCycleMs`)
- Emits `OnMechanic(phaseId, actionId, occurrence, TimelineAnchor.Impact, leadMs: ..., windowMs: 2000).Note(...).UseCommand(...)` watches across all phases and branches with shortest-path cooldown reachability and `RecastGroup` / exclusivity-group checks

### 3. Customize C# Scripts (`ITimelineJobScript`)

Edit or author `scripts/*.cs` using `ITimelineJobPlan`:
- Keep `Configure(ITimelineJobPlan plan)` flat and statically analyzable (top-level method calls only; **no lambdas, anonymous methods, or closures** — use named `private static` method groups for `.Run(Handler)` / `.Poll(Handler)`). All identifiers, option keys/values, and command/mutation names must be compile-time constants (`TLSC004`).
- **User-configurable strategy options**: call `plan.DeclareOption(key, label, defaultValue, params allowedValues)` (or the 5-param `description` overload; max 32 options/plan, max 16 values/option) to expose persistent UI selectors (e.g. route / mitigation presets) and read them in callbacks via `ctx.GetOption(key)` / `ctx.GetOptionEquals(key, value)` (undeclared reads fail `TLPL016`).
- **Pre-pull & reactive watches**:
  - Use `OnMechanic(...)` with `TimelineAnchor.Impact` or `TimelineAnchor.Start` for encounter-bound mitigations. Chain `.RetryUntilWindowEnd()` after `.UseCommand(...)` when a cooldown may come ready slightly inside the trigger window (throttled retry until accepted or window expires, at most once).
  - Use `OnCountdown(remainingMs, windowMs = 500)` for pre-pull actions (e.g. `-1000ms` potion) and `OnPullInit()` for once-per-pull initialization (fires at countdown start or first combat frame without advancing the combat phase clock).
  - Use `OnPhaseEnter`, `AtPhaseTime`, `OnStatusApplied`, `OnStatusRemoved(statusId, scope)` (or phase-scoped `OnStatusRemoved(phaseId, statusId, scope)`), `OnBossCast`, `OnCombatEvent`, and `OnPhaseFrame` for reactive triggers.
- **Framework commands & mutations**: alongside ACR-declared commands/mutations, every job timeline can invoke host commands from `FrameworkHostCommands` (`"host.sprint"`, `"host.potion"`, `"host.face.away"`) and framework mutations `"burst.on"` / `"burst.off"`, `"interrupt.on"` / `"interrupt.off"`, and `"aoe.on"` / `"aoe.off"` (auto-restored on phase exit / combat end).
- **Controlled TargetSelector & UI notifications (`ITimelineJobContext`)**:
  - `ctx.SuspendAutoTarget(phaseBound = true)` / `ctx.ResumeAutoTarget()` to pause/resume host auto-targeting for mechanic phases.
  - `ctx.SetTargetSelectorPriority(TimelineTargetPriority priority, bool phaseBound = true)` (`Default`, `Nearest`, `HighestMaxHp`, `LowestMaxHp`, `HighestCurrentHp`, `LowestCurrentHp`).
  - `ctx.RequestTarget(ulong entityObjectId, long ttlMs = 1500)` to submit an exclusive target arbitration request (respects alive/targetable/invulnerable checks, auto-clears on phase change).
  - `ctx.Notify(string message, TimelineNotifyKind kind = TimelineNotifyKind.Toast)` (`Toast` / `Warning`) for rate-limited native UI alerts (never slash commands).
- **Zero-allocation `TimelineFrameQuery` helpers**: `IsPartyPosition`, `IsPartyPositionIn`, `HasPlayerStatus`, `GetPlayerStatusRemainingMs`, `GetEntityStatusRemainingMs`, `HasPartyStatus`, `HasBossStatus`, `HasTargetableEnemy`, `TryFindEnemyByDataId`, `GetEnemyHpPercent`, and `CountInjuredParty`.
- Use `parse-job` to verify extraction and inspect the `JobPlanProjection` JSON (`options`, `burstWindows`, `mechanicWatches`, `reactiveWatches`, `uncoveredEvents`, and `diagnostics`):

```powershell
dotnet $CliDll parse-job `
  --encounter <fight.encounter.json> `
  --job <fight.job.json> `
  --capabilities $CapabilitiesDir `
  --out plan-projection.json
```

### 4. Inspect the Plan

```powershell
dotnet $CliDll inspect `
  --encounter-file <fight.encounter.json> `
  --job-file <fight.job.json> `
  --profile bard `
  --capabilities $CapabilitiesDir
```

Review Scripts & Owned Phases, Burst Windows, Mechanic Coverage (with `scripts/Foo.cs:Lxx`, CD margin, unconditional vs `⚡ HandlerMethodName` conditional branches), Reactive Watches, and every `Uncovered` critical mechanic.

### 5. Validate & Deploy Before Use

```powershell
dotnet $CliDll validate `
  --level=all `
  --encounter <fight.encounter.json> `
  --job <fight.job.json> `
  --capabilities $CapabilitiesDir

# Deploy validated encounter + job + flat scripts[] to <packsDir>/<packId>/duties/<dutyKey>/timeline/ (with .bak backup)
dotnet $CliDll deploy --encounter <fight.encounter.json> --job <fight.job.json> --packs-dir <packsDir> --pack-id <id>
```

- When `--capabilities` is omitted, `validate` automatically searches `./capabilities`, `<cliDir>/capabilities`, and `<cliDir>/../capabilities` (or exports from `--acr-dir`).
- `--packs-dir <dir>` is the user-writable Packs root; `--pack-id <id>` defaults to `local`; `_official` is read-only and rejected.
- `--bundled-packs-dir <dir>` is accepted by `studio` (read-only bundled Packs root); `init --packs-dir <dir>` persists the default `packsDir` in `timeline-cli.json`.

### 6. Content Pack Layout & Index Validation

Schema v4 axes/scripts (plus optional sibling `forecast.json`, or `<slug>.forecast.json` for external `.encounter.json`) live in the Pack v2 content pack bundle: official `data/packs/_official/duties/<dutyKey>/timeline/{encounter.json,jobs/<acrId>/<dutyKey>.job.json}` (shipped as `Packs/_official/duties/<dutyKey>/timeline/...`, with flat `P*.cs` scripts folded into `jobAxis.files[]`), user/deployed `<packsDir>/<packId>/duties/<dutyKey>/timeline/...`. At runtime the host reads official content from `Packs/_official`; `deploy --packs-dir <packsDir> --pack-id <id>` is the user-pack write path.

In an AEAssist4 repository checkout, `data/packs/_official/pack.json` + `index/` is the read-only Pack v2 3-tier Merkle bundle index; validate it (index + job/encounter hashes + folded script hashes + forecast bindings, L1–L3) from the repo root — this is read-only and does not deploy or rewrite anything:

```powershell
dotnet $CliDll validate --level=all --pack data/packs/_official
```

`--pack` cannot be combined with `--encounter`/`--job`/`--file`. After editing pack timeline job axes/scripts or encounter/forecast files, regenerate the index with the repo-only `dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official` and re-run the `--pack` check. Per-axis `validate --level=all --encounter ... --job ...` remains the L4/L5 path.

See [references/job-schema-v4.md](references/job-schema-v4.md) for the `.job.json` schema v4 and `JobPlanProjection` reference.
