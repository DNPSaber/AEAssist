# AEAssist4 文档索引（宿主）

| 内容 | 位置 |
|---|---|
| 行为契约（WHEN/THEN） | `openspec/specs/<capability>/spec.md` |
| 系统组成、依赖方向与每帧管线 | [architecture.md](architecture.md) |
| 目录内容与本地约定 | 该目录或最近祖先的 `AGENTS.md` |
| 跨领域现行参考 | 本目录 |
| 仓库维护规范 | `docs/conventions/` |
| ACR 半边文档 | [acr/docs/README.md](../acr/docs/README.md) |

`docs/` 只放现行参考，不设 plans/archive/history/design 子目录。
仓库分两半：宿主以 `AEAssist4.sln` 为根，ACR 以 `acr/AEAssist.ACR.sln` 为根。开源模式下，外部 ACR 直接拉取仓库源码以 `ProjectReference` 引用宿主工程（`Private=false`，不向包目录复制宿主 DLL；起步模板见 `templates/ExternalAcr/`），构建产物放入 `ACR/<Name>/` 由宿主目录加载；旧 `acr-repo.json` v1 仓库安装器已退役（[contracts/external-acr-repo-v1.md](contracts/external-acr-repo-v1.md) 仅作历史参考）。
发布构建（`build-release.bat`）将插件本体、23 个内置 `ACR/`、官方内容包 `Packs/_official/`（Pack v2：`pack.json`、`index/`、`global/`、`duties/`）打包为扁平的 `Output/<Config>/AEAssist4.zip` 与 `Output/<Config>/pluginmaster.json`（`TimelineSkills/` 与 `Studio/` 另打入 `AEAssist4-Tools.zip`），经 GitHub Releases 与 Dalamud 自定义插件仓库分发。运行时只有 `Packs/_official` 一个官方内容根（旧 `Duties/`、`Timelines/_baseline/` 已删除）。

## `AGENTS.md` 索引

`AGENTS.md` 覆盖工程根、Core 框架机制层与主要业务子系统、测试与工具工程根；其余目录由父级目录表、代码地图（codemap MCP，`.agents/plugins/aeassist-dev/`） 与源码注释覆盖。规则见 [documentation.md](conventions/documentation.md)。

| 目录 | 文档 |
|---|---|
| 仓库根 | [AGENTS.md](../AGENTS.md) |
| `src/AEAssist4/` | [AGENTS.md](../src/AEAssist4/AGENTS.md) |
| ↳ `Framework/` | [AGENTS.md](../src/AEAssist4/Framework/AGENTS.md) |
| ↳↳ `MemApi/` | [AGENTS.md](../src/AEAssist4/Framework/MemApi/AGENTS.md) |
| ↳ `Modules/CombatRoutine/` | [AGENTS.md](../src/AEAssist4/Modules/CombatRoutine/AGENTS.md) |
| ↳↳ `Scheduling/` | [AGENTS.md](../src/AEAssist4/Modules/CombatRoutine/Scheduling/AGENTS.md) |
| ↳ `Modules/ContentPacks/` | [AGENTS.md](../src/AEAssist4/Modules/ContentPacks/AGENTS.md) |
| `src/AEAssist4.CombatRoutine.Contracts/` | [AGENTS.md](../src/AEAssist4.CombatRoutine.Contracts/AGENTS.md) |
| `src/AEAssist4.Jobs/` | [AGENTS.md](../src/AEAssist4.Jobs/AGENTS.md) |
| `src/AEAssist4.Scripting/` | [AGENTS.md](../src/AEAssist4.Scripting/AGENTS.md) |
| `src/AEAssist4.Mechanics/` | [AGENTS.md](../src/AEAssist4.Mechanics/AGENTS.md) |
| `src/AEAssist4.DutyFlow/` | [AGENTS.md](../src/AEAssist4.DutyFlow/AGENTS.md) |
| `data/packs/` | [AGENTS.md](../data/packs/AGENTS.md) |
| `src/AEAssist4.ImGuiEx/` | [AGENTS.md](../src/AEAssist4.ImGuiEx/AGENTS.md) |
| `src/AEAssist4.Analyzers/` | [AGENTS.md](../src/AEAssist4.Analyzers/AGENTS.md) |
| `test/AEAssist4.Simulation/` | [AGENTS.md](../test/AEAssist4.Simulation/AGENTS.md) |
| `test/AEAssist4.Simulator.Mocks/` | [AGENTS.md](../test/AEAssist4.Simulator.Mocks/AGENTS.md) |
| `test/AEAssist4.Simulator/` | [AGENTS.md](../test/AEAssist4.Simulator/AGENTS.md) |
| `test/AEAssist4.CombatRoutine.Tests/` | [AGENTS.md](../test/AEAssist4.CombatRoutine.Tests/AGENTS.md) |
| `test/AEAssist4.HostTestKit/` | [AGENTS.md](../test/AEAssist4.HostTestKit/AGENTS.md) |
| `tools/AEAssist4.DutyDataGen/` | [AGENTS.md](../tools/AEAssist4.DutyDataGen/AGENTS.md) |
| ACR 半边（`acr/src/`、`acr/test/`、`acr/tools/`） | [acr/AGENTS.md](../acr/AGENTS.md) |

## 现行参考

- [architecture.md](architecture.md) — 工程组成、依赖方向、三条接入路径、DI 组合根、每帧管线与游戏数据访问层。
- [target-selector.md](target-selector.md) — 自动选敌设置、场景策略、候选来源与副本规则接入。
- [mechanics-and-dutyflow.md](mechanics-and-dutyflow.md) — 机制避险、纯 JSON 副本流程与统一运动仲裁架构（三层分离、`MemApiMovement` 原生 `RMIWalk` + `SetFacing`、黑板归位 `TimelineInterpreter`、`data/packs/_official/` 真实覆盖现状与边界、`DutyDataGen`/`CombatReplay`/`Studio` 工具入口及随包 `Packs/_official` 数据分发）。
- [content-packs.md](content-packs.md) — 官方内容包 Pack v2（`pack.json` + `index/{duties,timeline}` + `global/` 203 文件 + `duties/` 2,407 文件；三层 Merkle 索引、1,065 条目 / 10 角色含官方专属 `bucket-overworld`、折叠 `jobAxis.files[]` 覆盖 1,576 职业脚本）、`ContentPackResolver` 三层惰性加载与 `DutyFlowService` 单图惰性加载、`IContentPackRuntime` 不可变快照与按角色授权（`jobAxisScripts` 独立作用域）、本地 `.zip`/目录与 HTTPS-only 远程安装更新器（`ContentPackInstallService` + `sources.json`）、管理界面（`系统与数据 → 内容包`）、`DutyDataGen index`/`validate-pack`/`validate --data data/packs/_official`、`Timeline.Validator validate --pack`（L1–L3 + forecast v1）、Studio/Deployer Pack v2 布局与 `StudioWorkspace`、`Packs/_official` staging 与 ZIP 回读、verify/gate/CI 增量路由与边界；旧 v1 时间轴/外部 ACR 仓库安装器已退役。
- [combat-routine-release-baseline.md](combat-routine-release-baseline.md) — 发布门禁命令、CI 流水线、目录约束与客户端基线。
- [combat-routine-timeline-format.md](combat-routine-timeline-format.md) — 外部时间轴 JSON 格式（schemaVersion 4）。
- [combat-routine-capacity-and-overflow.md](combat-routine-capacity-and-overflow.md) — 固定容量 profile 表与溢出规则。
- [combat-routine-package-authoring.md](combat-routine-package-authoring.md) — ACR 作者指南：宿主 ABI、加载协议、执行窗口、帧数据与作者 UI。
- [combat-routine-simulator-fixtures.md](combat-routine-simulator-fixtures.md) — 宿主侧模拟世界、Simulator.Mocks 替身降级形态与模拟器运行模式。
- [imgui-ui-automation.md](imgui-ui-automation.md) — ImGui UI 自动化测试（`--ui-test`）、离屏渲染与布局审计流水线。
- [ui-islands.md](ui-islands.md) — 浮岛风格界面：界面组成、控件分层、关键设计决策、存档默认值与验证方式。
- [simulation-add-a-job.md](simulation-add-a-job.md) — 迁移策略与新增内置职业：工程引用、契约实现、只读目录与测试。
- [world-probe.md](world-probe.md) — 真机世界探针：`WORLD` 日志字段、采集流程与逐字段对照。
- [field-testing.md](field-testing.md) — 真机训练假人测试：构建核对、调试接口预检脚本与读数顺序。
- [github-release-and-custom-repo.md](github-release-and-custom-repo.md) — GitHub Releases 与 Dalamud 自定义插件仓库分发、`AEAssist4.zip` 扁平包结构、目录持久化分离与一键发布脚本流程。

## 契约

- [contracts/jobs.md](contracts/jobs.md) — 内置职业契约：`IJobDefinition` / `IJobWorld` / `IJobClient` / `IJobGaugeSource` / `IJobSimulationHooks`、无状态要求、量谱方向、`WORLD` 行、量谱字段查询与只读目录。
- [contracts/external-acr-repo-v1.md](contracts/external-acr-repo-v1.md) — **已退役**：外部 ACR 仓库规范（`acr-repo.json` v1）历史契约；现行外部 ACR 从 `ACR/<Name>/` 目录加载（见 [combat-routine-package-authoring.md](combat-routine-package-authoring.md) 与 [templates/ExternalAcr/README.md](../templates/ExternalAcr/README.md)），无下载/安装/更新 UI。
- [contracts/fight-schedule.md](contracts/fight-schedule.md) — 副本轴 JSON 格式（schema 4）、可选预报伴随文件（forecast v1）、应对轴信封与边界规则。
- [contracts/timeline-repository-v1.md](contracts/timeline-repository-v1.md) — **已退役**：时间轴仓库规范（`Timelines/<repo>/`、`timeline-repo.json` v1、`_baseline` 独占、界面检测/更新/下载安装）历史契约；现行内容为官方内容包 `Packs/_official/duties/<dutyKey>/timeline/` + Studio Pack v2 布局（见 [content-packs.md](content-packs.md)），无用户/第三方文本仓库扫描或旧根回退。
- [combat-log-schema-v1.md](combat-log-schema-v1.md) — 单场战斗结构化日志（`combat-log-v1` `.jsonl`）事件模式（含 `cat="trust"` 10 类事件与 `--focus trust`）及打包分析口径。
- ACR 侧文档与职业基线见 [acr/docs/README.md](../acr/docs/README.md)。

## 规范与图

- `conventions/`：[documentation.md](conventions/documentation.md)、[comments-and-i18n.md](conventions/comments-and-i18n.md)、[testing.md](conventions/testing.md)、[diagrams-and-guides.md](conventions/diagrams-and-guides.md)、[agent-workflow.md](conventions/agent-workflow.md)、[check-agents-chains.ps1](conventions/check-agents-chains.ps1)。
- `diagrams/`：
  - [framework-architecture.mmd](diagrams/framework-architecture.mmd) / [.svg](diagrams/framework-architecture.svg)
  - [combat-routine-frame.mmd](diagrams/combat-routine-frame.mmd) / [.svg](diagrams/combat-routine-frame.svg)
- ACR 架构图见 [acr/docs/diagrams/acr-architecture.mmd](../acr/docs/diagrams/acr-architecture.mmd) / [.svg](../acr/docs/diagrams/acr-architecture.svg)。

## 外部资料

- [ffxiv-cn-terminology-sources.md](ffxiv-cn-terminology-sources.md) — 国服官方译名核对方法与对照表。
- [ffxiv-pve-combat-timing.md](ffxiv-pve-combat-timing.md) — FFXIV PvE 战斗时序外部研究资料（带证据分级与来源）。

## 目录 / 命名空间错位

详见仓库根 [AGENTS.md](../AGENTS.md#目录与命名空间错位)：

1. **`Modules/` 不参与命名空间**：`Modules/CombatRoutine` → `AEAssist4.CombatRoutine`，`Modules/Home` → `AEAssist4.Home`，`Modules/Actions` → `AEAssist4.Actions`，`Modules/TargetSelector` → `AEAssist4.TargetSelector`，`Modules/Mechanics` → `AEAssist4.Mechanics`，`Modules/DutyFlow` → `AEAssist4.DutyFlow`，`Modules/Movement` → `AEAssist4.Movement`，`Modules/ContentPacks` → `AEAssist4.ContentPacks`。
2. **`Contracts` 命名空间位于 Core 模块命名空间下**：`AEAssist4.CombatRoutine.Contracts` 是独立 ABI 程序集，不引用 Core。
3. **`ActionKind` 已重命名消歧**：`Contracts.ActionKind`（Gcd/Ogcd/Item/Potion/Virtual）与 `Framework.MemApi.NativeActionKind`（Action/Item/Potion）不再同名，同用时无需再别名。
4. **`Framework/MemApiInterface/` 与 `Framework/MemApi/` 共用命名空间** `AEAssist4.Framework.MemApi`，是否只依赖接口层需按类型名判断。
