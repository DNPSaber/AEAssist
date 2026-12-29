---
name: aeassist4-timeline-verify
description: Run AEAssist4's five-level timeline verification suite (L1 schema/fingerprints, L2 phase graph/script plan extraction, L3 ACR capability binding/CD deduction, L4 C# script entry/performance gate, L5 multi-path offline simulation) and inspect JSON reports.
---

# AEAssist4 Timeline Verify

Use this skill to verify any `.encounter.json`, `.job.json` + `scripts/*.cs` bundle, or to run `parse-job` / `inspect` before deploying or shipping changes.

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

## Five-Level Verification Standard

| Level | Scope | What It Catches |
|---|---|---|
| **L1** | Structure, Fingerprints & Script Manifest | Invalid schema v4 fields, forbidden legacy top-level keys, out-of-order intervals, `encounterHash` / `encounterId` mismatch, invalid/missing `.job.json` or `.encounter.json` `scripts[]` paths (`L1-INVALID-SCRIPT-PATH`, `L1-SCRIPT-NOT-FOUND`). |
| **L2** | Phase Graph, Script Plan Extraction & Interpreter Publish | Unreachable dead phases, inescapable phase cycles, duplicate sibling transitions, overlapping `syncPoints`, Roslyn compile/shape/extraction diagnostics (`CS*`, `TLSC*`, `TLPL*`, `TLEN*`, `TLPLW01` with `scripts/Foo.cs:Line`), `Variable` trigger checks (`L2-UNDECLARED-ENCOUNTER-VARIABLE`, `L2-INVALID-ENCOUNTER-VARIABLE-VALUE`), and `TimelineInterpreter.Publish` limits (`WatchCapacity`, `ActionCapacity`, `StateCapacity`). |
| **L3** | Capability Binding & Static CD Deduction | Misspelled/undeclared direct or `HandlerEffects`-extracted `command` (+ `CommandSpec` args), `mutationKey`, `hotkeyKey`, `actionKey`, `fact`; shortest-path phase-graph cooldown & `RecastGroup` conflicts across branches and reentrant pools; exclusivity groups; potion CD; `damageType` / `effectiveAgainst` mismatch; `PhaseBurstWindows` vs downtime overlap (Error for unconditional, Warning for conditional `Run`/`Poll` branches). |
| **L4** | Script Entry, Frame Budget & ALC Unload | Runs `TimelineScriptEntryAnalyzer` (`TLSC007`–`TLSC008` / `L4-SCRIPT-ENTRY`), loads compiled `ITimelineJobScript` and/or standalone `--encounter` `ITimelineEncounterScript` assemblies in collectible `AssemblyLoadContext`s, feeds 5 warmup + 200 synthetic frames across declared phases via `TimelineScriptHost` / `EncounterSensorHost` (`< 0.2ms` avg, zero exceptions), and asserts `WeakReference` ALC unload (`l4AlcUnloaded == 1.0`). |
| **L5** | Multi-path Offline Simulation | Derives `ExpectedBurstWindow` & `ExpectedMitigation` directly from `TimelineCompiledJobPlan`; runs `SimulatedCombatWorld` + `EncounterPhaseTracker` (with `EncounterSensorHost` `Variable` branch trajectory synthesis) + `TimelineInterpreter` + `TimelineScriptHost` + real ACR across fast-kill, slow-kill, branch/pool permutations, and `±300ms` perturbations. |

## Commands

### Full Verification (`L1` + `L2` + `L3` + `L4` + `L5`)

```powershell
dotnet $CliDll validate `
  --level=all `
  --encounter <fight.encounter.json> `
  --job <fight.job.json> `
  --capabilities $CapabilitiesDir `
  --json validation-report.json
```

When `--capabilities` is omitted, `validate` automatically searches `./capabilities`, `<cliDir>/capabilities`, and `<cliDir>/../capabilities` (or exports from `--acr-dir`).

### Parse & Inspect Script Plan (`parse-job` / `inspect`)

```powershell
# Compile & extract JobPlanProjection JSON + L1/L2/L3 diagnostics
dotnet $CliDll parse-job --encounter <fight.encounter.json> --job <fight.job.json> --capabilities $CapabilitiesDir --out plan.json

# Print human-readable coverage, CD margin, conditional ⚡ handlers, and uncovered mechanics
dotnet $CliDll inspect --encounter-file <fight.encounter.json> --job-file <fight.job.json> --capabilities $CapabilitiesDir
```

### Targeted Level Checks & Flags

`--level` accepts `L1`, `L2`, `L3`, `L4`, `L5`, `all`, or comma-separated lists (e.g., `--level=L1,L2,L3`). Running `L2`–`L5` always runs `L1` first to parse the schedule, `.job.json` manifest, and `scripts[]`.

```powershell
# Structure & fingerprint only (also accepts --file <path> for single-file validate)
dotnet $CliDll validate --level=L1 --encounter <fight.encounter.json> --job <fight.job.json>
dotnet $CliDll validate --level=L1 --file <fight.encounter.json>

# Phase graph & script plan extraction
dotnet $CliDll validate --level=L2 --encounter <fight.encounter.json> --job <fight.job.json>

# Comma-separated levels with explicit job profile for L3 burst/mitigation checks
dotnet $CliDll validate --level=L1,L2,L3 --encounter <fight.encounter.json> --job <fight.job.json> --profile <name|path> --capabilities (Join-Path $CapabilitiesDir "acr-capabilities.ai.bard.json")

# C# script entry, frame budget (<0.2ms), and ALC unload verification
dotnet $CliDll validate --level=L4 --encounter <fight.encounter.json> --job <fight.job.json> --capabilities (Join-Path $CapabilitiesDir "acr-capabilities.ai.bard.json")
# Standalone encounter sensor script L4 verification (when .encounter.json declares scripts[])
dotnet $CliDll validate --level=L4 --encounter <fight.encounter.json>

# Multi-path simulation against built ACRs
dotnet $CliDll validate --level=L5 --encounter <fight.encounter.json> --job <fight.job.json> --acr-dir ./ACR
```

Additional `validate` flags:
- `--file <path>`: single-file shorthand (`encounter.json` or `*.encounter.json` routes to `--encounter`; other JSON files route to `--job`).
- `--profile <name|path>`: optional built-in profile name or JSON path used by `L3` validation.
- `--acr-dir <dir>`: explicit ACR root directory (required for `L5` or capability fallback when running outside a repo/root `ACR` folder).
- `--fast`: fast L5 preview mode (runs only baseline + normal trajectory for quick inner-loop iteration; run full L5 without `--fast` for final acceptance).
- `--json <report.json>`: writes the structured `ValidationReport` JSON.

### Deploy After Passing Validation

```powershell
dotnet $CliDll deploy --encounter <fight.encounter.json> --job <fight.job.json> --packs-dir <packsDir> --pack-id <id>
```

### Content Pack Index Validation (`--pack`, Read-Only)

In an AEAssist4 repository checkout, the official bundle can additionally be validated as a Pack v2 3-tier Merkle logical index (`data/packs/_official/pack.json` + `index/`, generated by the repo-only `DutyDataGen index`). All entries use `root="bundle"` with `path="global|duties/..."` (job scripts folded into `jobAxis.files[]`); runtime reads `Packs/_official/...` only (legacy standalone `Duties/`/`Timelines/_baseline/` roots are retired). This read-only check covers index integrity, L1/L2 encounter axes (including sibling `forecast.json` / `*.forecast.json` L1), forecast/index bindings and L1–L3 axis bindings:

```powershell
# Run from the repository root
dotnet $CliDll validate --level=all --pack data/packs/_official
```

- `--pack` is mutually exclusive with `--encounter`/`--job`/`--file` and never rewrites the index, axes or forecasts.
- `--pack` does not compile the 1,576 folded job scripts (no L4/L5); keep per-axis `validate --level=all --encounter ... --job ...` for script/L4/L5 acceptance.
- `deploy --packs-dir <packsDir> --pack-id <id>` writes user content under `<packsDir>/<packId>/duties/<dutyKey>/timeline/...` (default `local`; `_official` read-only). `--bundled-packs-dir <dir>` is accepted by `studio`.
- After editing pack timeline axes/scripts or a forecast, regenerate the index with `dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official` (repo-only; the standalone `TimelineSkills/` bundle ships only the Validator), then re-run `validate --pack`.

### Legacy CI Directory Mode (Preserved)

```powershell
dotnet $CliDll --dir <schedules-dir>
dotnet $CliDll --file <timeline.json>
```

## `--json` Report Schema (`ValidationReport`)

```json
{
  "schemaVersion": 1,
  "passed": true,
  "encounterPath": "<path>",
  "jobPath": "<path>",
  "acrId": "ai.bard",
  "levels": [
    {
      "level": "L1",
      "passed": true,
      "errorCount": 0,
      "warningCount": 0,
      "findings": []
    }
  ],
  "findings": [
    {
      "level": "l3",
      "severity": "warning",
      "code": "L3-EFFECTIVE-AGAINST-MISMATCH",
      "message": "...",
      "location": "scripts/P01_P1.cs:15"
    }
  ],
  "metrics": {
    "l4AvgFrameMs": 0.012,
    "l4AlcUnloaded": 1.0
  },
  "summary": "PASS levels=[L1,L2,L3,L4,L5] errors=0 warnings=0"
}
```

- `encounterPath`, `jobPath`, `acrId`, `metrics`, and `findings[].location` are omitted when `null` (and `metrics` is populated when `L4`/`L5` emit numeric metrics).
- `findings[].level` (`"l1"`..`"l5"`) and `findings[].severity` (`"info"|"warning"|"error"`) are camelCase enum strings; `levels[].level` is `"L1"`..`"L5"`.

## Exit Codes

- `0`: All error-level checks passed (warnings may still be present).
- `1`: One or more error-level checks failed.
- `2`: Invalid CLI arguments, missing files, or missing directories.
