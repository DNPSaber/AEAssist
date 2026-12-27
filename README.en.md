<p align="center">
  <a href="README.md">简体中文</a> · <strong>English</strong>
</p>

<p align="center">
  <img src="src/AEAssist4/Branding/AE2Logo.png" width="156" height="156" alt="AEAssist Logo">
</p>

<h1 align="center">AEAssist4</h1>

<p align="center">
  A modular Dalamud combat assistant plugin for Final Fantasy XIV<br>
  <sub>All 23 Combat Job Rotations · Encounter &amp; Job Timelines · Auto Target Selection · Offline Combat Simulator</sub>
</p>

<p align="center">
  <a href="version.json"><img src="https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fraw.githubusercontent.com%2FAEAssistDev%2FAEAssist%2Fmain%2Fversion.json&amp;query=%24.version&amp;prefix=v&amp;style=flat-square&amp;label=Version&amp;color=6366F1" alt="Version"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/AEAssistDev/AEAssist?style=flat-square&amp;label=License&amp;color=2EA44F" alt="License"></a>
  <a href="https://github.com/AEAssistDev/AEAssist/stargazers"><img src="https://img.shields.io/github/stars/AEAssistDev/AEAssist?style=flat-square&amp;logo=github&amp;label=Stars&amp;color=181717" alt="GitHub Stars"></a>
  <a href="https://github.com/AEAssistDev/AEAssist/commits/main"><img src="https://img.shields.io/github/last-commit/AEAssistDev/AEAssist?style=flat-square&amp;label=Last%20Commit&amp;color=0EA5E9" alt="Last Commit"></a>
  <a href="https://github.com/AEAssistDev/AEAssist/graphs/contributors"><img src="https://img.shields.io/github/contributors/AEAssistDev/AEAssist?style=flat-square&amp;label=Contributors&amp;color=3B82F6" alt="Contributors"></a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&amp;logo=dotnet&amp;logoColor=white" alt=".NET 10">
  <img src="https://img.shields.io/badge/Dalamud-FFXIV-1E293B?style=flat-square" alt="Dalamud FFXIV">
  <img src="https://img.shields.io/badge/Platform-Windows%20x64-0078D6?style=flat-square" alt="Platform Windows x64">
  <a href="#macos-development-guide-community-tested"><img src="https://img.shields.io/badge/macOS-macos%20branch-000000?style=flat-square&amp;logo=apple&amp;logoColor=white" alt="macOS (macos branch)"></a>
  <a href="acr/src/"><img src="https://img.shields.io/badge/ACR-23%20Jobs-F59E0B?style=flat-square" alt="ACR 23 Jobs"></a>
</p>

<p align="center">
  <a href="https://discord.gg/9zKsK9b6ba"><img src="https://img.shields.io/badge/Discord-Join%20Server-5865F2?style=for-the-badge&amp;logo=discord&amp;logoColor=white" alt="Discord Join Server"></a>
  <a href="https://ifdian.net/a/aeassist"><img src="https://img.shields.io/badge/Afdian-Sponsor-946CE6?style=for-the-badge" alt="Afdian Sponsor"></a>
</p>

<p align="center">
  <a href="#features"><strong>Features</strong></a>　·　<a href="#quick-start">Quick Start</a>　·　<a href="#development-guide">Development Guide</a>　·　<a href="docs/README.md">Host Docs</a>　·　<a href="acr/docs/README.md">ACR Docs</a>　·　<a href="CONTRIBUTING.md">Contributing</a>　·　<a href="#community-and-sponsorship">Community &amp; Sponsorship</a>
</p>

## Features

| Feature | Description |
| --- | --- |
| **Combat Routines (ACR)** | Ships with built-in rotation packages for all 23 combat jobs. During combat, decisions are made in real time from cooldowns, job gauges, status effects, and target state, and executed by the host scheduler. External ACR packages placed in the `ACR/` directory are loaded as well. |
| **Encounter & Job Timelines** | Encounter timelines mark boss mechanics and timing anchors, while job timelines plan mitigations, burst windows, and specific actions. Both can be maintained independently or merged into a single file, with C# scripts supporting multi-phase branching. |
| **Auto Target Selection** | Provides separate targeting strategies for duties, FATEs, Hunts, and Striking Dummies. Auto target selection is decoupled from the combat routine toggle, so it can stay active even when the rotation is paused. |
| **Floating-Island UI & Quick Controls** | Uses a floating-island status pill and quick panel, and can also be controlled directly from the Dalamud Server Info Bar — left-click to start, pause, or resume the rotation, <kbd>Shift</kbd> + left-click to stop it, and right-click to independently toggle auto target selection. |
| **Offline Combat Simulator** | Simulate combat and run job rotations locally without launching the game. Supports GUI debugging, single-job smoke tests, and batch loading verification so strategy changes can be validated immediately. |
| **Dalamud Custom Plugin Repository** | Standard Dalamud plugin format supporting one-click installation and automatic updates via GitHub Releases and a custom plugin repository. External ACRs and logs persist in the plugin configuration directory, while the official content pack ships with the installation directory so upgrades do not lose data. |

## Quick Start

### Install via Dalamud Custom Plugin Repository (Recommended)

In-game, run `/xlsettings`, go to **Experimental → Custom Plugin Repositories**, add the URL below and save, then open `/xlplugins` and search for **AEAssist4** to install:

- `https://github.com/AEAssistDev/AEAssist/releases/latest/download/pluginmaster.json`

For full details and the release process, see [GitHub Releases and Custom Plugin Repository](docs/github-release-and-custom-repo.md).

### Build from Source & Local Development

When developing for the first time, it is recommended to run the offline simulator to verify job packages before launching the game.

![OS Windows x64](https://img.shields.io/badge/OS-Windows%20x64-0078D6?style=flat-square)
![.NET SDK 10](https://img.shields.io/badge/.NET%20SDK-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![Node.js 20+](https://img.shields.io/badge/Node.js-20%2B-339933?style=flat-square&logo=nodedotjs&logoColor=white)
![Dalamud XIVLauncherCN](https://img.shields.io/badge/Dalamud-XIVLauncherCN-1E293B?style=flat-square)

The repository uses a dual-solution structure: `AEAssist4.sln` is the host core, and `acr/AEAssist.ACR.sln` contains the 23 built-in job rotation packages. After cloning the repository, open PowerShell at the root and build both in order:

```powershell
git clone https://github.com/AEAssistDev/AEAssist.git
cd AEAssist
dotnet build AEAssist4.sln -c Debug -p:Platform=x64
dotnet build acr/AEAssist.ACR.sln -c Debug -p:Platform=x64
```

### Run Offline

The command below launches the GUI simulator directly. You can also expand the examples to verify package loading or test a single job from the command line.

```powershell
dotnet Output/Debug/Simulator/AEAssist4.Simulator.dll
```

<details>
<summary>CLI examples: check package loading and test the Bard rotation</summary>

**Check loading** — advances the simulator by 10 frames and prints the frame count and number of loaded job packages.

```powershell
dotnet Output/Debug/Simulator/AEAssist4.Simulator.dll --headless-smoke
```

**Test a single job** — using Bard as an example; replace `BardAI` with the target job package folder name.

```powershell
dotnet Output/Debug/Simulator/AEAssist4.Simulator.dll --combat-smoke --folder=BardAI
```

For more modes and options, see [Simulator Run Modes](docs/combat-routine-simulator-fixtures.md).

</details>

### Load In-Game (Local Development)

1. Run the following command from the repository root to get the full path to `AEAssist4.dll`:

   ```powershell
   (Resolve-Path .\Output\Debug\AEAssist4\AEAssist4.dll).Path
   ```

2. In-game, run `/xlsettings`, go to **Experimental → Dev Plugin Locations**, add that path to the list, and save.

### macOS Development Guide (Community Tested)

> [!TIP]
> The official development environment is Windows x64. The steps below have been verified by the community on Apple Silicon Macs with XIV on Mac (Global Dalamud), though the `main` branch does not guarantee macOS support. macOS support for the simulator and timeline toolchain is maintained on the official `macos` branch (native arm64 Studio, Rosetta-backed simulator, and one-click launch scripts). Mac users should switch to that branch and consult its README.

![macOS Apple Silicon](https://img.shields.io/badge/macOS-Apple%20Silicon-000000?style=flat-square&logo=apple&logoColor=white)
![Dalamud XIV on Mac](https://img.shields.io/badge/Dalamud-XIV%20on%20Mac-1E293B?style=flat-square)
![.NET SDK 10 osx-arm64](https://img.shields.io/badge/.NET%20SDK-10%20osx--arm64-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![Node.js 20+](https://img.shields.io/badge/Node.js-20%2B-339933?style=flat-square&logo=nodedotjs&logoColor=white)

1. **Clone the repository**: Use `git clone` instead of downloading the GitHub ZIP archive (ZIP paths use backslashes, which macOS Finder extracts as literal filenames containing backslashes).
2. **Build host and ACR**: `DalamudDevPath` defaults to XIVLauncherCN. On macOS, pass `-p:DalamudDevPath=...` on the command line pointing to your XIV on Mac Dalamud directory (adjust the version number to match your installation) so you do not need to edit `Directory.Build.props` or risk committing local paths. Also pass `-p:EnableWindowsTargeting=true`, and for ACR add `-p:GenerateTimelineApiDocs=false` (Timeline Validator only generates timeline API docs and crashes on macOS when targeting Windows).

   ```bash
   dotnet build AEAssist4.sln -c Debug -p:Platform=x64 -p:EnableWindowsTargeting=true -p:DalamudDevPath="$HOME/Library/Application Support/XIV on Mac/dalamud/Hooks/15.0.4.3"
   dotnet build acr/AEAssist.ACR.sln -c Debug -p:Platform=x64 -p:EnableWindowsTargeting=true -p:GenerateTimelineApiDocs=false -p:DalamudDevPath="$HOME/Library/Application Support/XIV on Mac/dalamud/Hooks/15.0.4.3"
   ```

3. **Load in-game**: In `/xlsettings` → **Experimental → Dev Plugin Locations**, add the Wine path `Z:\Users\<user>\<repo-path>\Output\Debug\AEAssist4\AEAssist4.dll`.
4. **Prepare content pack data**: Dev builds do not bundle runtime content. Run `powershell -File tools/stage-dev-timelines.ps1 -Configuration Debug` (mirrors `data/packs/_official/` to `Output/Debug/Packs/_official/`).

**Known Limitations**

- On `main`, the offline simulator and Timeline Studio are built for Windows only; see the `macos` branch for macOS support.
- Future updates only require `git pull` and a rebuild, with no local path edits to stash.

### Linux / Cloud Headless Build Guide

In headless cloud Linux containers or CI environments, you can build both the host and all 23 ACRs in full (including all Roslyn analyzers and source generators) and run the vast majority of unit tests:

> On Ubuntu / Debian cloud environments, run `bash tools/setup-linux-env.sh` for one-step initialization (installs missing `.NET 10 SDK` and `p7zip-full`, runs `setup-dalamud-dev.mjs`, and warms up NuGet `restore`; set `AEASSIST_DALAMUD_REGION=global` for Global). Cloud agent sessions that support `.agents/environment.json` invoke this script automatically on startup.

1. **Fetch Dalamud dev dependencies** (cached in gitignored `artifacts/dalamud-dev/` and reused by hash):

   ```bash
   # CN (default): Dalamud-DailyRoutines/Dalamud (latest.7z + hashes.json; requires 7z / p7zip-full)
   node tools/setup-dalamud-dev.mjs --region cn

   # Global: goatcorp/dalamud-distrib (latest.zip + version)
   node tools/setup-dalamud-dev.mjs --region global
   ```

2. **Build and test** (on non-Windows systems, `EnableWindowsTargeting` is enabled automatically and `DALAMUD_HOME` / `artifacts/dalamud-dev/` are auto-detected, so no extra MSBuild flags are required):

   ```bash
   dotnet build AEAssist4.Headless.slnf -c Debug -p:Platform=x64 -t:Rebuild
   dotnet build acr/AEAssist.ACR.sln -c Debug -p:Platform=x64
   node .agents/scripts/verify.mjs --scope host
   # Sharded multi-process test runner (for full host or ACR test suites)
   node .agents/scripts/run-tests.mjs --dll test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll --shards 4
   ```

3. **Dev Container and Linux CI**:
   - The repository includes `.devcontainer/devcontainer.json` (ready for GitHub Codespaces / VS Code Dev Containers with `.NET 10`, `Node 22`, `Python 3.12`, and `p7zip-full` preinstalled; fetches CN dependencies by default, or set `AEASSIST_DALAMUD_REGION=global` for Global).
   - `.github/workflows/linux-headless.yml` automatically runs Ubuntu headless builds, sharded host unit tests, and timeline/ACR smoke checks on PRs, and also supports manual dispatch to switch between `cn` and `global`.

**Known Limitations**

- `AEAssist4.Headless.slnf` excludes the Windows-desktop-only `AEAssist4.Simulator` (WinForms/OpenTK).
- On non-Windows systems, `AEAssist4.CombatRoutine.Tests` automatically skips `SimulatorCliAndVerifierTests.cs` (depends on `System.Drawing.Bitmap`); the remaining headless tests run directly on `Microsoft.NETCore.App 10.0`.
- On non-Windows systems, tests that invoke `pack-combat-logs.bat` via Windows `cmd.exe` are automatically skipped via `Assert.SkipUnless(OperatingSystem.IsWindows(), ...)`.

## Development Guide

| Area | Entry Points & References |
| --- | --- |
| **Built-in Job Rotations** | [Existing Job Packages](acr/src/) · [ACR Docs Index](acr/docs/README.md) · [Job Action & Gauge Contracts](docs/contracts/jobs.md) |
| **External ACR Development** | [External ACR Starter Template](templates/ExternalAcr/README.md) · [ACR Authoring Guide](docs/combat-routine-package-authoring.md) · [External ACR Repository Spec (retired, historical)](docs/contracts/external-acr-repo-v1.md) |
| **Combat Timelines** | [Timeline Format Reference](docs/combat-routine-timeline-format.md) · [Timeline Repository Spec (retired, historical)](docs/contracts/timeline-repository-v1.md) · [Content Packs & Data Distribution](docs/content-packs.md) |
| **Host Architecture & UI** | [Host Architecture](docs/architecture.md) · [Floating-Island UI Guide](docs/ui-islands.md) · [Host Docs Index](docs/README.md) |
| **Targeting & Field Debugging** | [Auto Target Selection Rules](docs/target-selector.md) · [Field Testing Guide](docs/field-testing.md) |

<details>
<summary><strong>Pre-commit Verification</strong></summary>

Run the script below to incrementally build affected projects and run the matching tests based on your current Git changes:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1
```

Commit messages must follow [CONTRIBUTING.md](CONTRIBUTING.md) (enable the local commit check hooks after your first clone). Related guidelines: [Repository Conventions](AGENTS.md) · [Testing Guidelines](docs/conventions/testing.md) · [Release Baseline](docs/combat-routine-release-baseline.md).

</details>

<details>
<summary><strong>Maintainers: Building a Release &amp; Publishing</strong></summary>

To run a fast local Release build of the host and built-in ACRs (plus `Packs/_official/` content pack staging, skipping tests, tools, and zips), run `.\build-release.bat`; to build and package everything locally without publishing, run:

```powershell
.\build-release.bat full
```

Outputs are written to `Output/Release/AEAssist4.zip` (a flat Dalamud package containing the plugin, all 23 built-in ACRs, the `Packs/_official/` content pack, and `TimelineSkills/`) and `Output/Release/pluginmaster.json`.

Before publishing an official release, install and authenticate the GitHub CLI (`gh auth login`), then run the script matching the desired version bump (add `-DryRun` to preview without touching git or GitHub):

```powershell
.\publish-release.bat   # Regular release (y+1, z=0)
.\publish-small.bat     # Patch release (z+1 only)
```

For full details, see [GitHub Releases and Custom Plugin Repository](docs/github-release-and-custom-repo.md).

</details>

## Community and Sponsorship

<p>
  <a href="https://discord.gg/9zKsK9b6ba"><img src="https://img.shields.io/badge/Discord-Server-5865F2?style=for-the-badge&amp;logo=discord&amp;logoColor=white" alt="Discord Server"></a>
  <a href="https://ifdian.net/a/aeassist"><img src="https://img.shields.io/badge/Afdian-Sponsor-946CE6?style=for-the-badge" alt="Afdian Sponsor"></a>
  <a href="https://github.com/AEAssistDev/AEAssist/graphs/contributors"><img src="https://img.shields.io/badge/GitHub-Contributors-181717?style=for-the-badge&amp;logo=github&amp;logoColor=white" alt="GitHub Contributors"></a>
</p>

| Channel | Description |
| --- | --- |
| **Discord Community** | Join the [Discord server](https://discord.gg/9zKsK9b6ba) to share tips, report issues, and follow the latest updates. |
| **Sponsorship** | If AEAssist4 has helped you, consider sponsoring via [Afdian](https://ifdian.net/a/aeassist) to support ongoing development and maintenance. |
| **Contributing** | Read [Contributing](CONTRIBUTING.md) and check out [GitHub Contributors](https://github.com/AEAssistDev/AEAssist/graphs/contributors) to help make AEAssist4 even better. |

## License

This project is licensed under the [BSD 3-Clause License](LICENSE).
