# AEAssist4 Timeline Skills

Portable user-facing skill bundle for creating, customizing, iterating on, visualizing, and verifying AEAssist4 schema v4 encounter timelines (`.encounter.json`) and phase-scoped C# job timelines (`.job.json` + `scripts/*.cs`).

## Included Skills

| Skill | Purpose |
|---|---|
| `aeassist4-acr-author` | Create, build, verify, and distribute external AEAssist4 combat routine packages (ACRs) via `ProjectReference` and `ACR/<Name>/` folders (the v1 `acr-repo.json` repository installer is retired). |
| `aeassist4-encounter-timeline` | Create or update boss encounter timelines (`.encounter.json`) from FFLogs, Lumina data, or manual phase-graph authoring. |
| `aeassist4-job-timeline` | Export ACR capability manifests and scaffold phase-scoped C# job timelines (`.job.json` + `scripts/*.cs`). |
| `aeassist4-timeline-iterate` | Inspect, visualize (HTML Gantt), customize phase-scoped `ITimelineJobScript` C# files, and re-parse/audit across encounter updates. |
| `aeassist4-timeline-verify` | Run the 5-level verification gate (`L1`–`L5`: schema, phase graph, capability/CD deduction, C# script entry/perf/ALC unload, multi-path offline simulation) before deploying to AEAssist4. |

## Bundle Layout

When packaged (`TimelineSkills/`), the folder contains:

```text
TimelineSkills/
  README.md
  install-skills.bat                   # Windows one-click skill & config installer
  install-skills.ps1                   # Cross-target skill installer (Claude/Antigravity/Codex/Cursor)
  open-studio.bat                      # Windows launcher for Local Timeline Studio (http://127.0.0.1:<port>/)
  aeassist4-acr-author/
  aeassist4-encounter-timeline/
  aeassist4-job-timeline/
  aeassist4-timeline-iterate/
  aeassist4-timeline-verify/
  scripts/
    render_timeline_html.py
  cli/
    AEAssist4.Timeline.Validator.dll   # Offline generator, inspector, studio server, capability exporter, deployer & L1-L5 validator
  job-profiles/                        # Built-in burst & mitigation profiles (astrologian, bard, blackmage, machinist, paladin, sage, samurai, scholar, warrior, whitemage)
  capabilities/                        # Exported ACR capability manifests (acr-capabilities.<acrId>.json)
```

`cli/` is a framework-dependent `net10.0-windows` build packaged from `Output/Tools/Timeline.Validator` (using the local machine's .NET 10 runtime; Roslyn is resolved from the plugin root at runtime so C# timeline scripts compile against the same compiler version as the host).

Supported CLI workflows include `analyze-encounter` / `compose-encounter`, `generate-job` (with optional `--job-casts`), `parse-job`, `audit-mechanics`, `inspect`, `validate --level=all` (L1–L5), `studio`, and `deploy`.

## Quick Setup (One-Click Installer)

Double-click `install-skills.bat` on Windows (or run `install-skills.ps1` directly) to install the `aeassist4-*` skills, verify `.NET 10` runtime availability, write `aeassist4-skills.config.json` into each agent's skills root, and populate `%LocalAppData%\AEAssist4\timeline-cli.json`:

```powershell
# Auto-detect installed agents (Claude / Codex / Antigravity / Cursor) and XIVLauncher Packs/
powershell -NoProfile -ExecutionPolicy Bypass -File .\install-skills.ps1

# Or target a specific agent, workspace, or skill subset (-IncludeAcrAuthor defaults to $true)
powershell -NoProfile -ExecutionPolicy Bypass -File .\install-skills.ps1 -Target claude -NoPause
powershell -NoProfile -ExecutionPolicy Bypass -File .\install-skills.ps1 -Target all -ProjectDir C:\Path\To\Workspace -PacksDir D:\FFXIV\Packs -IncludeAcrAuthor:$false
```

Then configure FFLogs OAuth credentials once (saved to `%LocalAppData%\AEAssist4\timeline-cli.json`):

```powershell
dotnet ./cli/AEAssist4.Timeline.Validator.dll init --client-id <id> --client-secret <secret> --realm cn
dotnet ./cli/AEAssist4.Timeline.Validator.dll init --show
```

## Manual Installation

Copy individual `aeassist4-*` skill folders to your agent's skills directory:
- **Claude Code**: `~/.claude/skills/` or `<project>/.claude/skills/`
- **Antigravity / Codex / Gemini CLI / Cursor**: `~/.agents/skills/`, `~/.gemini/antigravity/skills/`, `~/.cursor/skills/`, or `<workspace>/.agents/skills/`

### CLI Discovery

All skills resolve the offline validator CLI using the following precedence (no hardcoded paths):

1. `$env:AEASSIST4_TIMELINE_CLI` (PowerShell) / `$AEASSIST4_TIMELINE_CLI` (POSIX) if set to the path of `AEAssist4.Timeline.Validator.dll`
2. `aeassist4-skills.config.json` (`cliDllPath` written by `install-skills.ps1` next to the installed skills)
3. `%LocalAppData%\AEAssist4\timeline-cli.json` (`cliDllPath` in the user config)
4. `./cli/AEAssist4.Timeline.Validator.dll` (when running from the packaged `TimelineSkills/` root)
5. `./Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll` (when running from an AEAssist4 repository root)

To set the environment variable explicitly in PowerShell:

```powershell
$env:AEASSIST4_TIMELINE_CLI = (Resolve-Path ./cli/AEAssist4.Timeline.Validator.dll).Path
```

## Deploying Timelines to AEAssist4

Runtime timeline content lives in the official content pack `Packs/_official/timeline/` (source layout `data/packs/_official/timeline/`) and ships with the plugin install directory beside `AEAssist4.dll`, `TimelineSkills/`, and `ACR/`. The old `Timelines/<repo>/` roots, `timeline-repo.json` install semantics, and the v1 timeline repository installer are retired: there is no third-party timeline repository scanning, and `--repo`/`--allow-baseline` no longer exist. In local development layouts (`Output/<Config>/`), `Timeline.Validator` and Studio detect `<OutputRoot>/Packs/` and `<OutputRoot>/ACR/` automatically.

Use the `deploy` subcommand to validate and write timelines into a user content pack `Packs/<packId>/timeline/` (creating `.bak.<timestamp>` backups before overwriting). `--packs-dir` is the writable Packs root (or comes from saved config); `--pack-id` defaults to `local`; `_official` and bundled packs are read-only and rejected:

```powershell
dotnet ./cli/AEAssist4.Timeline.Validator.dll deploy --packs-dir <packsDir> --pack-id local --encounter <fight.encounter.json> --job <fight.job.json>
```

> Note: When running `export-capabilities`, `export-api`, `verify-acr`, or `validate --level=L5` from a standalone `TimelineSkills/cli/` folder without an adjacent `ACR/` directory, pass `--acr-dir <path>` explicitly.

Target paths created automatically:

- Encounter timeline: `<packsDir>/<packId>/timeline/encounters/<territoryId|default>/<encounterId>.encounter.json`
- Job timeline (plus referenced `scripts[]` `.cs` files): `<packsDir>/<packId>/timeline/jobs/<territoryId|default>/<acrId>/<encounterId>.job.json` (running `deploy --job <fight.job.json>` without `--encounter` and without `territoryId` targets `<packsDir>/<packId>/timeline/jobs/default/<acrId>/`)

> Runtime note: only the official `Packs/_official` pack is loaded at runtime; a user pack (`local`) written by `deploy`/Studio is a working/draft pack and is not auto-loaded until user-pack authorization/loading is wired. Use Studio with `--packs-dir` to inspect/edit it.

## Local Timeline Studio (Interactive Web Editor)

Launch the loopback HTTP Studio (`http://127.0.0.1:<port>/`, zero CDN dependencies) via `open-studio.bat` or:

```powershell
dotnet ./cli/AEAssist4.Timeline.Validator.dll studio [--encounter <fight.encounter.json> --job <fight.job.json>] [--packs-dir <packsDir>] [--bundled-packs-dir <bundledPacksDir>]
```

Supports `--packs-dir`/`--bundled-packs-dir`, `--acr-dir`, `--capabilities-dir`, `--job-profiles-dir`, `--port`, and `--no-open`; discovers `<packsRoot>/<packId>/timeline/{encounters,jobs}` with `_official`/bundled packs read-only and deploy defaulting to `local`; provides encounter Gantt editing (`100ms` snap, `origin: "manual"`, locking), read-only `JobPlanProjection` Gantt lanes with click-to-source highlighting, C# `ITimelineJobScript` editing & deterministic re-parse, L1–L5 validation, in-place `.bak.<timestamp>` save, and `deploy`.

## Interactive Gantt Visualization (Static HTML)

Requires Python 3 (standard library only, no third-party packages):

```powershell
python ./scripts/render_timeline_html.py --encounter <fight.encounter.json> --job <fight.job.json> --out <timeline.html>
```
