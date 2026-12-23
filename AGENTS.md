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
- **命令写法**：不用 `&&`、`||`、`head`、`grep`、`VAR=x cmd`；脚本用 `powershell -NoProfile -ExecutionPolicy Bypass -File <ps1>`；长输出用 `Select-Object -First/-Last` 或 `Select-String` 过滤。
- **测试进程**：用 `dotnet <测试工程>.dll` 而非 `.exe`（沙箱起 exe 报 `0xC0000142`）；`dotnet test` 本机可能 `Win32Exception (5)`。
- **子 Agent 与会话**：复杂任务按 `docs/conventions/agent-workflow.md` 走「主统筹+互斥子执行+独立子验收」，回传 ≤2 KB，详情写 `artifacts/handoff/<主题>.md`。一任务一会话；跨会话靠交接文件，阶段边界 `/compact`。

## 任务入口

| 任务 | 先看 |
|---|---|
| 每帧调度、提交、plan、减伤 | `src/AEAssist4/Modules/CombatRoutine/Scheduling/`（`CombatScheduler`、`CombatRoutineService`） |
| ACR 契约、帧数据、作者 UI | `src/AEAssist4.CombatRoutine.Contracts/`、`docs/combat-routine-package-authoring.md` |
| 游戏内存、动作读写 | `src/AEAssist4/Framework/MemApi/`（唯一接触 ClientStructs 处） |
| 自动选敌 | `src/AEAssist4/Modules/TargetSelector/`、`docs/target-selector.md` |
| 机制避险 / 副本流程 / 统一运动 | `src/AEAssist4.Mechanics/AGENTS.md`、`src/AEAssist4.DutyFlow/AGENTS.md`、`data/duties/AGENTS.md`、`docs/mechanics-and-dutyflow.md`、`tools/AEAssist4.DutyDataGen`、`tools/AEAssist4.CombatReplay`、`tools/AEAssist4.Studio`（`open-studio.bat`） |
| 新增职业 / 职业事实 | `docs/simulation-add-a-job.md`、`docs/contracts/jobs.md`、`src/AEAssist4.Jobs/<Job>/` |
| 某职业循环 | `acr/src/AEAssist.ACR.<Job>AI/`、`acr/docs/ai-acr/<job>-baseline.md` |
| 诗人 AI 决策、调参、评估 | `acr/docs/ai-acr/README.md`；skill `bard-eval` |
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
| `src/AEAssist4` | 宿主插件主工程，实现 `IDalamudPlugin`（`Plugin.cs`），承载核心业务、UI 与配置；组合根 `Framework/Di/ServiceRegistrar`。 |
| `src/AEAssist4.ImGuiEx` | 浮岛控件、布局、主题、动效与 UI 自动化探针，不引用 Core；详见其 `AGENTS.md`。 |
| `src/AEAssist4.Analyzers` | 14 条诊断（`AEAS0001`–`AEAS0004`、`AEAS0006`–`AEAS0015`，已移除 `AEAS0005`）+ 3 个 `IIncrementalGenerator`（DI 与每帧注册，`AEAS0007` 并入 `ModuleStartupGenerator`）。 |
| `src/AEAssist4.CombatRoutine.Contracts` | 独立 ABI：包入口/版本握手、作者 UI、命令、宿主能力、帧快照、时间轴及 API schema。 |
| `src/AEAssist4.CombatReplay.Core` | 共享回放输入核心（纯库）：FFLogs 缓存/`combat-log-v1` 模型与 `ReplayInputLoader`，统一产出 `ReplayFightTimeline`，供 `tools/AEAssist4.CombatReplay`、模拟世界回放与时间轴校验共用。 |
| `src/AEAssist4.Jobs` | 内置职业事实纯库：`IJobDefinition`、`JobCatalog`、23 职业目录与 `Simulation/`/`Client/`。 |
| `src/AEAssist4.Scripting` | 统一 Roslyn 动态编译、SemanticModel 安全扫描、负缓存与可回收 ALC（含时间轴 `scripts[]` 编译与计划提取）。 |
| `src/AEAssist4.Mechanics` | 通用机制避险、声明式 JSON 引擎、分阶段槽位求解与惰性后台求解宿主纯库（零 Dalamud/Roslyn/Core）。 |
| `src/AEAssist4.DutyFlow` | 通用副本流程状态机、进退本编排、战备确认与防卡死看门狗纯库（零 Dalamud/Core/Mechanics）。 |
| `test/AEAssist4.Simulation` | 零 Dalamud/Lumina 依赖的模拟战斗世界，由虚拟时钟推进，回填帧并应答动作。 |
| `test/AEAssist4.Simulator.Mocks` | Dalamud/MemApi 离线替身、`WorldGameObject` 与 `SimulatorEnvironment`。 |
| `test/AEAssist4.Simulator` | 离线模拟器 WinExe 壳，支持 `--smoke` / `--combat-smoke` / `--headless-smoke` / `--ui-test` / `--replay-check`。 |
| `test/AEAssist4.HostTestKit` | 跨程序集无头 harness 公开测试面，供宿主与 ACR 测试共用。 |
| `test/AEAssist4.CombatRoutine.Tests` | 宿主回归测试：契约、分析器、调度、线程、生命周期、选敌与 UI。 |

## ACR 半边（`acr/`，见 `acr/AGENTS.md`）

`acr/src/` 含 23 入口包（`AEAssist.ACR.<Job>AI`，产物 `<目录名>.dll`）与 `AEAssist4.ACR.Common`；职业事实归宿主 `src/AEAssist4.Jobs/`。`acr/test/` 含 `AcrTests`/`Benchmarks`；`acr/tools/` 含 `Timeline.Validator`；数据/文档/规格在 `acr/config/`、`acr/docs/`、`acr/openspec/`。

## 构建

`Output/` 下按 `<Config>` 放 `AEAssist4/`（`AEAssist4.dll`、`AEAssist4.json`、`AEAssist4.deps.json`、`images/icon.png`）、`ACR/`、`TimelineSkills/`、`Timelines/_baseline/`、`Duties/`（自 `data/duties/` staging）、`AEAssist4.zip`（扁平 Dalamud 发布包）、`pluginmaster.json`、`Simulator/`，日志 `Log/`，工具 `Output/Tools/`。配置 `Debug`/`Release`，固定 `-p:Platform=x64`。

```powershell
.\build-release.bat     # Release 全量：AEAssist4.sln → acr/AEAssist.ACR.sln → TimelineSkills → Timelines/Duties staging → 扁平 AEAssist4.zip + pluginmaster.json
.\publish-release.bat   # 常规发布（y+1, z=0）：预检日志 → 构建打包 → 提交 version.json 并打 Tag 推送 → gh release create（上传 AEAssist4.zip 与 pluginmaster.json；-DryRun 仅预演）
.\publish-small.bat     # 小版本发布（仅 z+1）：同上流程但仅递增 z；-Bump major 见 publish-release.bat
dotnet build src/AEAssist4 -c Debug -p:Platform=x64  # 单工程
dotnet Output/Debug/Simulator/AEAssist4.Simulator.dll --headless-smoke
```

`.github/workflows/gate.yml` 手动触发；日常门禁见 `tools/gate/gate-run.ps1` 与两侧 `docs/combat-routine-release-baseline.md`。

## 环境要求

.NET 10 SDK；Node ≥ 20；Windows 10+ x64 + XIVLauncherCN（`%AppData%\XIVLauncherCN\addon\Hooks\dev\`）。

- **Linux / 云端无头**：`bash tools/setup-linux-env.sh`（自动安装 `.NET 10`/`p7zip-full`、拉取 `artifacts/dalamud-dev/` 并 restore；`.agents/environment.json` 自动触发）或 `node tools/setup-dalamud-dev.mjs [--region cn|global]`，再构建 `AEAssist4.Headless.slnf` 或跑 `node .agents/scripts/verify.mjs`（CI 见 `.github/workflows/linux-headless.yml` 与 `.devcontainer/devcontainer.json`）。
- **macOS**（社群实测）：`DalamudDevPath` 改为 `$(HOME)/Library/Application Support/XIV on Mac/dalamud/Hooks/<版本>/`，加 `-p:EnableWindowsTargeting=true`（ACR 另加 `-p:GenerateTimelineApiDocs=false`）；详见 README。

## 提交与更新日志

仅按用户要求提交，遵守 [CONTRIBUTING.md](CONTRIBUTING.md)（`type(scope): 中文描述`，`Release-Note:` 分条）。提交前跑 `node tools/check-commits.mjs --file <消息文件>`，不绕过 Hook/改写历史；发布前用 `node tools/generate-release-notes.mjs version.json --check` 预览。

## 全仓约定

1. **命名空间**：宿主 `AEAssist4.{Layer}`，ACR `AEAssist.ACR.*`；目录不入命名空间，段名禁用厂商名（如 `Dalamud`）。
2. **DI**：服务标 `[Service]`、模块标 `[Module]`，由源生成器注册；Dalamud 服务由 `IDalamudHost` 提取；ME.DI 仅在 Core 内部使用。
3. **每帧管线**：实现 `IFrameworkUpdate`，`Priority` 取 `Config/UpdatePriorities.cs`；Core 仅 `App` 订阅 `IFramework.Update`（`AEAS0003`）。
4. **MemApi 边界**：FFXIVClientStructs 限定在 `Framework/MemApi/`；业务依赖 `Framework/MemApiInterface/` 的 `IMemApiXxx`。
5. **禁止裸 `await Task`**：`src/AEAssist4/**` 与 `test/AEAssist4.Simulator/**` 设 CA2007 为 Error；Core 公共异步出口返回 `ContextFreeTask`。
6. **i18n 与中文字面量**：字面量禁含中文（`AEAS0001`）；文案走 `App.Loc("key")`（`Config/loc/{lang}.json`）并附中文注释，ACR `LabelKey`/`TabNameKey` 同此；新增/修改 UI 文案须遵守 `docs/conventions/comments-and-i18n.md`「UI 文案写作规范」并通过 `node tools/check-ui-copy.mjs`。
7. **文件组织**：一类一文件（紧密相关纯值/枚举/消息可同文件）；顶层类型至少一行中文注释。
8. **插件标识与目录分离**：插件 `InternalName` 为 `AEAssist4`；生产期 `Log/`、外部 `ACR/` 与第三方 `Timelines/` 落 `pluginConfigs/AEAssist4/`，只读随包内容在安装目录，避免 Dalamud 版本切换清空用户数据。
9. **配置与日志**：配置经 `IPluginConfiguration` 持久化（集中于 `src/AEAssist4/Config/`）；文本日志走 `IPluginLog` 与 `CoreLogger`，单场战斗结构化事件走 `CombatLog`（`docs/combat-log-schema-v1.md`）。
10. **跨半边界与开源引用**：`src/`/`test/`/`tools/` 不引用 `acr/` 工程；ACR（含 `templates/ExternalAcr/`）经 `ProjectReference`（`Private=false`）按需引用宿主，不读 Core 源码；外部 ACR 遵循 `docs/contracts/external-acr-repo-v1.md`。
11. **职业事实归宿主**：动作表、量谱上界、`WORLD` 职业段与时间轴 `jobGauge` 由 `AEAssist4.Jobs` 静态 `JobCatalog`（一职业一 `IJobDefinition`）提供，无目录扫描/程序集装载，见 `docs/contracts/jobs.md` 与 `docs/simulation-add-a-job.md`。
12. **测试口径**：只写业务行为测试（输入 → 决策/动作/状态/数值/错误），见 `docs/conventions/testing.md`。
13. **生产单线程**：宿主与生产 ACR 受 `AEAS0010`/`AEAS0011` 约束，后台 IO 接缝须 `[SuppressMessage]` 显式豁免；离线工具与测试（`acr/tools`/`acr/test`）除外。

## 文档与 Agent 资产

- 宿主索引 `docs/README.md`；架构 `docs/architecture.md`；ACR 索引 `acr/docs/README.md`；文档规则 `docs/conventions/documentation.md`。
- `.agents/` 为唯一来源：`skills/`（经 `.agents/scripts/link-tool-dirs.ps1` 联接，时间轴 skill 经 `tools/package-timeline-skills.ps1` 发布）、`plugins/aeassist-dev/`、`scripts/`；根 `.mcp.json` 与 `CLAUDE.md` 供跨工具使用。
- `artifacts/` 只放可丢弃产物与日志（已 gitignore），不整读、不放源码副本。

## 目录与命名空间错位

1. `Modules/` 不入命名空间：`CombatRoutine` → `AEAssist4.CombatRoutine`、`Home` → `AEAssist4.Home`、`Actions` → `AEAssist4.Actions`、`TargetSelector` → `AEAssist4.TargetSelector`、`Mechanics` → `AEAssist4.Mechanics`、`DutyFlow` → `AEAssist4.DutyFlow`、`Movement` → `AEAssist4.Movement`。
2. `AEAssist4.CombatRoutine.Contracts` 命名空间同名，但程序集独立且不引用 Core。
3. `Contracts.ActionKind`（Gcd/Ogcd/Item/Potion/Virtual）与 `Framework.MemApi.NativeActionKind`（Action/Item/Potion）已消歧，无需再别名。
4. `Framework/MemApiInterface/` 与 `Framework/MemApi/` 共用 `AEAssist4.Framework.MemApi`，区分接口层与适配层须看类型名。
