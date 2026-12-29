---
name: aeassist4-timeline-iterate
description: Inspect, visualize with interactive Gantt HTML, customize C# ITimelineJobScript files, and incrementally update AEAssist4 timelines across encounter revisions.
---

# AEAssist4 Timeline Iterate

Use this skill when refining an existing timeline, resolving uncovered mechanics, adding conditional C# handlers, or updating `scripts/*.cs` and `encounterHash` after an `.encounter.json` revision.

## CLI & Script Resolution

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
$HtmlScript = if ($ScriptsDir) { Join-Path $ScriptsDir "render_timeline_html.py" } else { $null }
```

## Iteration Loop

### 1. Inspect, Parse Projection, Render Visual Gantt, or Launch Timeline Studio

```powershell
# Human-readable coverage & CD margin report
dotnet $CliDll inspect --encounter-file <fight.encounter.json> --job-file <fight.job.json> --profile <profile> --capabilities $CapabilitiesDir --out inspect.md

# Machine-readable JobPlanProjection JSON
dotnet $CliDll parse-job --encounter <fight.encounter.json> --job <fight.job.json> --capabilities $CapabilitiesDir --out plan.json

# Interactive standalone HTML Gantt (auto-runs parse-job, or pass --projection plan.json)
python $HtmlScript --encounter <fight.encounter.json> --job <fight.job.json> --out timeline.html

# Interactive Local Timeline Studio (editable Encounter + read-only Job projection + C# script editor)
dotnet $CliDll studio --encounter <fight.encounter.json> --job <fight.job.json>
```

In **Local Timeline Studio** (`http://127.0.0.1:<port>/` or `open-studio.bat`):
- **Encounter tracks** (downtime windows, boss mechanics, phase transitions) remain directly editable (`100ms` snap drag, Inspector edits, undo).
- **Job tracks** (Burst Windows, Mechanic Watches, Reactive Watches) are **read-only projections** of `scripts/*.cs` (`JobPlanProjection`):
  - Conditional `.Run(...)` / `.Poll(...)` branches show `⚡ MethodName` badges alongside CD span underlines.
  - Clicking any Job bar, table row, or diagnostic jumps directly to the `Scripts` drawer tab and highlights its `sourceSpan` (`scripts/Foo.cs:L15-L17`).
  - On Boss event rows, click `📋 C#` to copy a ready-to-paste `plan.OnMechanic(...)` snippet.
  - Edit C# code in the Scripts tab (or in your external IDE) and click **Re-parse Scripts (`Ctrl+Enter`)** or **Reload from Disk & Re-parse** to refresh the Gantt immediately.

### 2. Author or Refine Phase-Scoped C# Watches

All job timing, burst control, and conditional logic live in `scripts/*.cs` (`ITimelineJobScript`). See [references/script-api-cheatsheet.md](references/script-api-cheatsheet.md) for the complete `ITimelineJobPlan`, `ITimelineWatchBuilder`, `ITimelineJobContext`, and `TimelineFrameQuery` API surface:

- Anchor mitigations to `TimelineAnchor.Impact` (or `TimelineAnchor.Start`) by semantic `(phaseId, actionId, occurrence)` or explicit `eventId`.
- Prefer direct `.UseCommand(...)` / `.ApplyMutation(...)` / `.UseHotkey(...)` / `.HoldBurst(...)` / `.ReleaseBurst()` when unconditional, and `.Run(MethodGroup)` / `.Poll(MethodGroup)` (with `private static` named methods, zero lambdas) when frame/fact conditions are needed.
- Declare run-scoped state with `plan.DeclareFlag(...)` / `plan.DeclareInt(...)` (automatically reset on fight restart / run generation change).

### 3. Update When `.encounter.json` Changes

When the encounter schedule updates (new offsets, added/removed mechanics, updated `phaseGraph`, or updated encounter sensor `scripts[]`):
1. Run `sync-encounter` (`SyncEncounterCommand`) against the updated `.encounter.json` to cascade the new `encounterHash` to dependent `.job.json` manifests and run the L1–L3 breakage guard (catches broken `OnMechanic` bindings, missing phases, or invalidated capability/variable references before committing or deploying).
2. Run `audit-mechanics` + `parse-job` / `inspect` to verify every `OnMechanic(...)` binding resolves cleanly against the updated schedule (`TLPL*` diagnostics flag missing `eventId`s or out-of-range `(phaseId, actionId, occurrence)` anchors; `TLEN*` / `L2-*-ENCOUNTER-VARIABLE*` flag broken encounter sensor variables).
3. Review `uncoveredEvents` in `inspect` / `parse-job` / HTML Gantt and add `OnMechanic(...)` watches to the corresponding phase script.

### 4. Re-Verify & Deploy

```powershell
dotnet $CliDll validate --level=all --encounter <fight.encounter.json> --job <fight.job.json> --capabilities $CapabilitiesDir
dotnet $CliDll deploy --encounter <fight.encounter.json> --job <fight.job.json> --packs-dir <packsDir> --pack-id <id>
```

(When `--capabilities` is omitted, `validate` automatically searches `./capabilities`, `<cliDir>/capabilities`, and `<cliDir>/../capabilities`.)

### 5. Content Pack Layout & Index Validation

Schema v4 encounter/job axes and flat `P*.cs` scripts (plus optional sibling `forecast.json`, or `<slug>.forecast.json` for external `.encounter.json`) remain the only authoring format and live in the Pack v2 content pack bundle: official `data/packs/_official/duties/<dutyKey>/timeline/{encounter.json,jobs/<acrId>/<dutyKey>.job.json}`, user/deployed `<packsDir>/<packId>/duties/<dutyKey>/timeline/...`. `deploy --packs-dir <packsDir> --pack-id <id>` writes the user pack (default `local`; `_official` is read-only); legacy standalone roots and the v1 repository installer are retired — runtime reads `Packs/_official` only.

In an AEAssist4 repository checkout the official bundle is indexed read-only at `data/packs/_official/pack.json` + `index/` (Pack v2 3-tier Merkle index). After changing pack timeline axes, scripts or forecasts, regenerate and validate the index from the repository root:

```powershell
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official
dotnet $CliDll validate --level=all --pack data/packs/_official
```

`validate --pack` is read-only, checks index/forecast/axis bindings and hashes, and cannot be combined with `--encounter`/`--job`/`--file`; the standalone `TimelineSkills/` bundle ships only the Validator, so the `index` command is repo-only. `sync-encounter` cascades hashes to job axes but never rewrites forecasts — rebuild/validate forecasts explicitly.
