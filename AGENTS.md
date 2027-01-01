# AEAssist4

基于 Dalamud 的 FFXIV 插件：`AEAssist4` 直接实现 `IDalamudPlugin`；IoC 用 `Microsoft.Extensions.DependencyInjection`；UI 统一走 `AEAssist4.ImGuiEx`（手写成对 ImGui 触发 `AEAS0009`）。通过 GitHub Releases 与 Dalamud 自定义插件仓库分发。

仓库分两半：**宿主**（`AEAssist4.sln`）与 **ACR**（`acr/AEAssist.ACR.sln`）。ACR 以 `ProjectReference` 引用宿主工程（`Private=false`，不复制进包目录），不读宿主源码。

## 会话启动（先读）

1. 本文件常驻上下文；**子目录 `AGENTS.md` 不会自动加载**。改动或深入分析前先取整条规则链（根除外）：
   `powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/rules.ps1 <文件或目录> [...]`（`-List` 列全部）；Linux/云端用 `node .agents/scripts/rules.mjs <文件或目录> [...]`（`--list` 列全部）。
2. 按「任务入口」直达，不从目录树盲扫；改完用 `.agents/scripts/verify.ps1`（Linux/云端用 `node .agents/scripts/verify.mjs`）验证，不默认跑整 `.sln`。

## 工具规程（Windows PowerShell 5.1）

- **搜索**：`git grep -n -I "<模式>" -- <路径>`；列文件 `git ls-files <路径>`。禁从根 `Get-ChildItem -Recurse` / `Select-String -Recurse`（无视 `.gitignore`，会扫 `Output/`/`bin/obj`/`artifacts/`）。
- **读代码**：先 codemap MCP（`outline`/`find`/`read`/`refs`；无 MCP 用 `node .agents/scripts/codemap.mjs <op>`），再 `read_file` 带 `StartLine/EndLine`（≤200 行；>800 行不整读）。
- **并发**：互不依赖的读、搜、命令同轮发出。
- **命令**：禁 `&&`/`||`/`head`/`grep`/`VAR=x cmd`；脚本用 `powershell -NoProfile -ExecutionPolicy Bypass -File <ps1>`；长输出用 `Select-Object`/`Select-String` 过滤。
- **测试**：用 `dotnet <测试>.dll` 而非 `.exe`（沙箱 `.exe` 报 `0xC0000142`）；`dotnet test` 本机可能 `Win32Exception (5)`。
- **会话**：复杂任务按 `docs/conventions/agent-workflow.md` 分「主统筹+互斥执行+独立验收」，回传 ≤2 KB，详情写 `artifacts/handoff/<主题>.md`。一任务一会话，阶段边界 `/compact`。

## 任务入口

| 任务 | 先看 |
|---|---|
| 每帧调度、提交、plan、减伤 | `src/AEAssist4/Modules/CombatRoutine/Scheduling/`（`CombatScheduler`、`CombatRoutineService`） |
| ACR 契约、帧数据、作者 UI | `src/AEAssist4.CombatRoutine.Contracts/`、`docs/combat-routine-package-authoring.md` |
| 游戏内存、动作读写 | `src/AEAssist4/Framework/MemApi/`（唯一接触 ClientStructs 处） |
| 自动选敌 | `src/AEAssist4/Modules/TargetSelector/`、`docs/target-selector.md` |
| 机制避险 / 副本流程 / 统一运动 | skill `aeassist-mechanics-triage`、`aeassist-dutyflow-grounding`；`src/AEAssist4.Mechanics/AGENTS.md`、`src/AEAssist4.DutyFlow/AGENTS.md`、`data/packs/AGENTS.md`、`docs/mechanics-and-dutyflow.md`、`tools/AEAssist4.DutyDataGen`、`tools/AEAssist4.CombatReplay`、`tools/AEAssist4.Studio`（`open-studio.bat`） |
| 官方内容包 / 索引 / 分发 | `docs/content-packs.md`、`data/packs/_official/`、`src/AEAssist4/Modules/ContentPacks/`、`tools/AEAssist4.DutyDataGen/`、`docs/README.md` |
| 新增职业 / 职业事实 | `docs/simulation-add-a-job.md`、`docs/contracts/jobs.md`、`src/AEAssist4.Jobs/<Job>/` |
| 某职业循环 | `acr/src/AEAssist.ACR.<Job>AI/`、`acr/docs/ai-acr/<job>-baseline.md` |
| 职业 AI 决策、调参、评估 | `acr/docs/ai-acr/README.md`；skill `acr-strategy-eval` |
| 时间轴（副本机制轴 / 职业对策轴 schema v4、C# 脚本、L1–L5 校验） | skills `aeassist4-encounter-timeline` / `aeassist4-job-timeline` / `aeassist4-timeline-iterate` / `aeassist4-timeline-verify`；`acr/tools/AEAssist4.Timeline.Validator/`、`src/AEAssist4.Scripting/` |
| FFLogs 数据下载与分析 | skill `fflogs-cn-data` |
| 模拟世界、离线模拟器、UI 自动化 | `test/AEAssist4.Simulation/`、`test/AEAssist4.Simulator/`、`docs/combat-routine-simulator-fixtures.md`、`docs/imgui-ui-automation.md` |
| 界面风格、控件、动效（浮岛风格） | skill `aeassist-ui-islands`；`docs/ui-islands.md`、`src/AEAssist4.ImGuiEx/AGENTS.md` |
| 真机排障（Debug RPC、战斗日志） | skill `aeassist-diagnose`、`aeassist-combat-log`、`docs/field-testing.md`、`docs/combat-log-schema-v1.md`、`tools/combat-log-analyzer.mjs` |
| GitHub Releases、自定义插件仓库与版本发布 | `docs/github-release-and-custom-repo.md`、`tools/package-dalamud-release.ps1`、`tools/publish-release.ps1` |
| 分析器、源生成器 | `src/AEAssist4.Analyzers/`（改动会触发全量验证） |
| 删减、重构 | skill `aeassist-refactor` |
| 行为契约（WHEN/THEN） | `openspec/specs/`、`acr/openspec/specs/`；skills `openspec-*` |
| 发布门禁、CI | `docs/combat-routine-release-baseline.md`、`tools/gate/gate-run.ps1`、`.github/workflows/gate.yml` |

## 验证

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1   # 增量构建+测试（Linux: node .agents/scripts/verify.mjs）
#   -Scope host|acr|all   -Project <目录>   -Class <类名>   -Method <方法名>   -NoTest
#   -Fast 跳 suite=slow（省约 25%）  -AllTests 关单职业收窄  -Full 门禁 = gate-run.ps1
```

日志落 `artifacts/agent-logs/`，屏幕 ≤40 行；改 `Directory.Build.props`/`.editorconfig`/Analyzers 升为 `all`。分片 runner：`.agents/scripts/run-tests.ps1 -Dll <dll> -Class <类名> [-Shards N]`（Linux：`node .agents/scripts/run-tests.mjs --dll <dll> [--class <类名>] [--shards N]`）。

## 宿主工程

| 工程 | 职责 |
|---|---|
| `src/AEAssist4` | 插件入口 `Plugin.cs`、业务、UI 与配置，组合根 `Framework/Di/ServiceRegistrar`。 |
| `src/AEAssist4.ImGuiEx` | 浮岛控件、布局、主题、动效与 UI 自动化探针，不引用 Core；详见其 `AGENTS.md`。 |
| `src/AEAssist4.Analyzers` | 14 条诊断（`AEAS0001`–`0004`、`0006`–`0015`）+ 3 个 `IIncrementalGenerator`（DI/每帧，`0007` 并入 `ModuleStartupGenerator`）。 |
| `src/AEAssist4.CombatRoutine.Contracts` | 独立 ABI：包入口/版本握手、作者 UI、命令、宿主能力、帧快照、时间轴与 API schema。 |
| `src/AEAssist4.ContentPacks` | Pack v2 索引、路径、来源、预报绑定及校验纯库。 |
| `src/AEAssist4.CombatReplay.Core` | `ReplayInputLoader` 将 FFLogs 缓存和 `combat-log-v1` 转为 `ReplayFightTimeline`。 |
| `src/AEAssist4.Jobs` | 职业事实纯库：`IJobDefinition`、`JobCatalog`、23 职业目录与 `Simulation/`/`Client/`。 |
| `src/AEAssist4.Scripting` | Roslyn 动态编译、SemanticModel 安全扫描、负缓存与可回收 ALC（含时间轴脚本）。 |
| `src/AEAssist4.Mechanics` | 机制避险、声明式 JSON 引擎、槽位求解与惰性后台求解纯库（零 Dalamud/Roslyn/Core）。 |
| `src/AEAssist4.DutyFlow` | 副本流程状态机、进退本编排、战备确认与看门狗纯库（零 Dalamud/Core/Mechanics）。 |
| `test/AEAssist4.Simulation` | 模拟战斗世界（`net10.0-windows`，直接引用 `AEAssist4`、`Contracts`、`Jobs`、`CombatReplay.Core`）；虚拟时钟推进，回填帧并应答动作。 |
| `test/AEAssist4.Simulator.Mocks` | Dalamud/MemApi 替身、`WorldGameObject` 与 `SimulatorEnvironment`。 |
| `test/AEAssist4.Simulator` | 离线模拟器 WinExe：`--smoke`/`--combat-smoke`/`--headless-smoke`/`--ui-test`/`--replay-check`。 |
| `test/AEAssist4.HostTestKit` | 跨程序集无头 harness 公开面（宿主/ACR 共用）。 |
| `test/AEAssist4.CombatRoutine.Tests` | 宿主回归测试：契约、分析器、调度、线程、生命周期、选敌与 UI；另设独立单测 `Mechanics.Tests`、`DutyFlow.Tests`、`DutyDataGen.Tests`、`NativeLayout.Tests`。 |
| `tools/` | 离线工具工程：`AEAssist4.DutyDataGen`、`AEAssist4.DutyDataGen.Lumina`、`AEAssist4.CombatReplay`、`AEAssist4.Studio`（各自含 `AGENTS.md`）。 |

## ACR 半边（`acr/`，见 `acr/AGENTS.md`）

`acr/src/` 含 23 个 `AEAssist.ACR.<Job>AI` 包、`AEAssist.ACR.BaseClassAI`（基础职业）与 `AEAssist4.ACR.Common`。`acr/test/` 放测试和基准，`acr/tools/` 放 `Timeline.Validator`。数据、文档和规格见 `acr/{config,docs,openspec}/`。

## 构建

`Output/` 下按 `<Config>` 放 `AEAssist4/`（`AEAssist4.dll`、`AEAssist4.json`、`AEAssist4.deps.json`、`images/icon.png`）、`ACR/`、`TimelineSkills/`、`Packs/_official/`（自 `data/packs/_official/` staging，含 `pack.json`+`index/`+`global/`+`duties/`）、`AEAssist4.zip`（扁平 Dalamud 发布包）、`pluginmaster.json`、`Simulator/`，日志 `Log/`，工具 `Output/Tools/`。配置 `Debug`/`Release`，固定 `-p:Platform=x64`。

```powershell
.\build-release.bat     # Release 快速增量：单图并行编宿主+ACR 并 staging Packs/_official（可加 host/acr；full 为全量含打包）
.\publish-release.bat   # 常规发布（y+1,z=0）：默认预检并推 Tag 触发 GitHub Actions 云端构建发版（-Local 本地打包，-DryRun 预演）
.\publish-small.bat     # 小版本发布（仅 z+1）；-Bump major 见 publish-release.bat
dotnet build src/AEAssist4 -c Debug -p:Platform=x64  # 单工程
dotnet Output/Debug/Simulator/AEAssist4.Simulator.dll --headless-smoke
```

`.github/workflows/gate.yml` 手动触发；日常门禁见 `tools/gate/gate-run.ps1` 与两侧 `docs/combat-routine-release-baseline.md`。

## 环境要求

.NET 10 SDK；Node ≥ 20；Windows 10+ x64 + XIVLauncherCN（`%AppData%\XIVLauncherCN\addon\Hooks\dev\`）。

- **Linux 无头**：`bash tools/setup-linux-env.sh`（装 `.NET 10`/`p7zip-full`、拉 `artifacts/dalamud-dev/` 并 restore）或 `node tools/setup-dalamud-dev.mjs [--region cn|global]`，再构建 `AEAssist4.Headless.slnf` 或跑 `verify.mjs`（CI 见 `.github/workflows/linux-headless.yml`）。
- **macOS**：`DalamudDevPath` 设为 `$(HOME)/Library/Application Support/XIV on Mac/dalamud/Hooks/<版本>/`（非 Windows 下 `EnableWindowsTargeting` 自动启用，`GenerateTimelineApiDocs` 默认 `false`）。

## 提交与更新日志

仅按用户要求提交，遵守 [CONTRIBUTING.md](CONTRIBUTING.md)（`type(scope): 中文描述`，公开提交必附 `Release-Note-en:`，多条用 `Release-Note:` 与 `Release-Note-en:` 成对填写）。提交前跑 `node tools/check-commits.mjs --file <消息文件>`，不绕过 Hook/改写历史；发布前用 `node tools/generate-release-notes.mjs version.json --check` 预览（缺失英文会失败）。

## 全仓约定

1. **命名空间**：宿主 `AEAssist4.{Layer}`，ACR `AEAssist.ACR.*`；目录不入命名空间，禁厂商名（如 `Dalamud`）。
2. **DI**：服务标 `[Service]`、模块标 `[Module]`（源生成）；Dalamud 服务经 `IDalamudHost`；ME.DI 仅 Core 用。
3. **每帧管线**：实现 `IFrameworkUpdate`，`Priority` 取 `Config/UpdatePriorities.cs`；Core 仅 `App` 订 `IFramework.Update`（`AEAS0003`）。
4. **MemApi 边界**：FFXIVClientStructs 限 `Framework/MemApi/`；业务只依赖 `Framework/MemApiInterface/IMemApiXxx`。
5. **禁裸 `await Task`**：`src/AEAssist4/**` 与 `test/AEAssist4.Simulator/**` 设 CA2007=Error；Core 公共异步出口返 `ContextFreeTask`。
6. **i18n**：字面量禁中文（`AEAS0001`）；文案走 `App.Loc("key")`（`Config/loc/{lang}.json`）并附中文注释，ACR 同此；UI 文案守 `docs/conventions/comments-and-i18n.md` 并过 `node tools/check-ui-copy.mjs`。
7. **文件组织**：一类一文件（紧密纯值/枚举/消息可同文件）；顶层类型至少一行中文注释。
8. **标识与目录分离**：`InternalName=AEAssist4`；`Log/`、用户 `ACR/` 落 `pluginConfigs/AEAssist4/`，随包内容（含 `Packs/_official/`）在安装目录。
9. **配置与日志**：配置经 `IPluginConfiguration`（`src/AEAssist4/Config/`）；文本日志用 `IPluginLog`/`CoreLogger`，结构化事件用 `CombatLog`（`docs/combat-log-schema-v1.md`）。
10. **跨半边界**：`src/`/`test/`/`tools/` 不引 `acr/`；ACR（含 `templates/ExternalAcr/`）经 `ProjectReference`（`Private=false`）引宿主、不读 Core；外部 ACR 放 `ACR/<Name>/` 加载，见 `docs/combat-routine-package-authoring.md`。
11. **职业事实归宿主**：动作表、量谱上界、`WORLD` 职业段与 `jobGauge` 归 `AEAssist4.Jobs` 静态 `JobCatalog`，无扫描装载，见 `docs/contracts/jobs.md` 与 `docs/simulation-add-a-job.md`。
12. **测试口径**：只写业务行为测试（输入→决策/动作/状态/数值/错误），见 `docs/conventions/testing.md`。
13. **生产单线程**：宿主与生产 ACR 受 `AEAS0010`/`AEAS0011` 约束，宿主后台 IO 使用 `ManagedBackgroundWorkHost`。专用线程或同步边界须单独说明豁免原因。离线工具与测试除外。

## 文档与 Agent 资产

- 宿主索引 `docs/README.md`；架构 `docs/architecture.md`；ACR 索引 `acr/docs/README.md`；文档规则 `docs/conventions/documentation.md`。
- `.agents/` 为唯一来源：`skills/`（经 `.agents/scripts/link-tool-dirs.ps1` 联接，时间轴 skill 经 `tools/package-timeline-skills.ps1` 发布）、`plugins/aeassist-dev/`、`scripts/`；根 `.mcp.json` 与 `CLAUDE.md` 供跨工具使用。
- `artifacts/` 只放可丢弃产物与日志（已 gitignore），不整读、不放源码副本。

## 目录与命名空间错位

1. `Modules/` 不入命名空间：各模块直接落 `AEAssist4.<Module>`（`CombatRoutine`、`ContentPacks`、`SystemData`、`Home`、`Actions`、`Automation`、`TargetSelector`、`Mechanics`、`DutyFlow`、`Movement`、`OnlineData`、`Integrations`、`Interface`、`TankSupportBar`）。
2. `AEAssist4.CombatRoutine.Contracts` 命名空间同名，但程序集独立且不引用 Core。
3. `Contracts.ActionKind`（Gcd/Ogcd/Item/Potion/Virtual）与 `Framework.MemApi.NativeActionKind`（Action/Item/Potion）已消歧，无需再别名。
4. `Framework/MemApiInterface/` 与 `Framework/MemApi/` 共用 `AEAssist4.Framework.MemApi`，区分接口层与适配层须看类型名。
