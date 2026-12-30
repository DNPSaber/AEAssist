# AEAssist4 文档索引（宿主）

| 内容 | 位置 |
|---|---|
| 行为契约（WHEN/THEN） | `openspec/specs/<capability>/spec.md` |
| 系统组成、依赖方向与每帧管线 | [architecture.md](architecture.md) |
| 目录内容与本地约定 | 该目录或最近祖先的 `AGENTS.md` |
| 跨领域现行参考 | 本目录 |
| 仓库维护规范 | `docs/conventions/` |
| ACR 半边文档 | [acr/docs/README.md](../acr/docs/README.md) |

`docs/` 仅存放现行参考，不设 `plans/`、`archive/`、`history/`、`design/` 子目录。

仓库分为宿主（`AEAssist4.sln`）与 ACR（`acr/AEAssist.ACR.sln`）两半。外部 ACR 以 `ProjectReference` 直接引用宿主开源工程（`Private=false`，不复制宿主 DLL；起步模板见 [templates/ExternalAcr/README.md](../templates/ExternalAcr/README.md)），产物放入 `ACR/<Name>/` 目录由宿主加载。发布构建（`build-release.bat full`）将插件本体、23 个内置 `ACR/` 与官方内容包 `Packs/_official/`（Pack v2：`pack.json`、`index/`、`global/`、`duties/`）打包为扁平的 `Output/<Config>/AEAssist4.zip` 与 `Output/<Config>/pluginmaster.json`（`TimelineSkills/` 与 `Studio/` 打入 `AEAssist4-Tools.zip`），经 GitHub Releases 与 Dalamud 自定义插件仓库分发。

## `AGENTS.md` 索引

`AGENTS.md` 覆盖工程根、Core 框架机制层与主要业务子系统、测试与工具工程根；其余目录由父级目录表、代码地图（codemap MCP，`.agents/plugins/aeassist-dev/`）与源码注释覆盖。规则见 [documentation.md](conventions/documentation.md)。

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
| `src/AEAssist4.CombatReplay.Core/` | [AGENTS.md](../src/AEAssist4.CombatReplay.Core/AGENTS.md) |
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
| `tools/AEAssist4.DutyDataGen.Lumina/` | [AGENTS.md](../tools/AEAssist4.DutyDataGen.Lumina/AGENTS.md) |
| `tools/AEAssist4.CombatReplay/` | [AGENTS.md](../tools/AEAssist4.CombatReplay/AGENTS.md) |
| `tools/AEAssist4.Studio/` | [AGENTS.md](../tools/AEAssist4.Studio/AGENTS.md) |
| ACR 半边（`acr/src/`、`acr/test/`、`acr/tools/`） | [acr/AGENTS.md](../acr/AGENTS.md) |

## 现行参考

- [architecture.md](architecture.md) — 工程组成、依赖方向、三条接入路径、DI 组合根、每帧管线、游戏数据访问层、内容包与 ACR 子系统。
- [target-selector.md](target-selector.md) — 自动选敌设置、场景策略、候选来源、副本规则接入与 IPC 接口。
- [mechanics-and-dutyflow.md](mechanics-and-dutyflow.md) — 机制避险、纯 JSON 副本流程与统一运动仲裁架构、运行期边界、`data/packs/_official/` 覆盖现状、录制与配套工具及 IPC 接口。
- [content-packs.md](content-packs.md) — 内容包 Pack v2 布局、三层 Merkle 索引与 10 种角色、`ContentPackResolver` 三层惰性加载、`IContentPackRuntime` 按角色授权与快照、本地/远程安装更新器、管理界面、Studio/Deployer 及校验与发布路由。
- [combat-routine-release-baseline.md](combat-routine-release-baseline.md) — 支持范围、发布门禁命令、性能门禁口径、动画锁读数、CI 流水线与本地门禁脚本。
- [combat-routine-timeline-format.md](combat-routine-timeline-format.md) — 外部时间轴 JSON 格式（schemaVersion 4）、早期静态阶段策略、预报伴随文件与受控 C# 阶段/感知脚本。
- [combat-routine-capacity-and-overflow.md](combat-routine-capacity-and-overflow.md) — 固定容量 profile 表与溢出规则。
- [combat-routine-package-authoring.md](combat-routine-package-authoring.md) — ACR 作者指南：宿主 ABI、v3 协作接口、加载协议、执行窗口、帧数据、作者 UI 与标准规则链结构。
- [combat-routine-simulator-fixtures.md](combat-routine-simulator-fixtures.md) — 宿主侧模拟世界、`Simulator.Mocks` 替身降级形态、模拟器运行模式与日志回放。
- [imgui-ui-automation.md](imgui-ui-automation.md) — ImGui UI 自动化测试（`--ui-test`）、离屏渲染与布局审计流水线。
- [ui-islands.md](ui-islands.md) — 浮岛风格界面：界面组成、控件分层、设计决策、存档默认值与验证方式。
- [simulation-add-a-job.md](simulation-add-a-job.md) — 引用内置职业定义与在宿主中新增内置职业。
- [world-probe.md](world-probe.md) — 真机世界探针：`WORLD` 日志字段、采集流程与逐字段对照。
- [field-testing.md](field-testing.md) — 真机训练假人测试：构建核对、调试接口预检脚本与读数顺序。
- [github-release-and-custom-repo.md](github-release-and-custom-repo.md) — GitHub Releases 与 Dalamud 自定义插件仓库分发、`AEAssist4.zip` 扁平包结构、目录持久化分离、发布脚本与自动化工作流。

## 契约

- [contracts/jobs.md](contracts/jobs.md) — 内置职业契约：`IJobDefinition` / `IJobWorld` / `IJobClient` / `IJobGaugeSource` / `IJobSimulationHooks`、无状态要求、量谱方向、`WORLD` 行、量谱字段查询与只读目录。
- [contracts/fight-schedule.md](contracts/fight-schedule.md) — 副本轴 JSON 格式（schema 4）、早期静态策略、可选预报伴随文件（forecast v1）、应对轴信封与校验规则。
- [contracts/trust-repository-v1.md](contracts/trust-repository-v1.md) — 第三方亲信/副本流程配置仓库规范（`trust-repo.json` v1）：地址探测、清单格式、安全校验与四层加载优先级。
- [combat-log-schema-v1.md](combat-log-schema-v1.md) — 单场战斗结构化日志（`combat-log-v1` `.jsonl`）事件模式（含 `cat="trust"` 14 类事件与 `--focus trust`）及打包分析口径。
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
3. **`ActionKind` 与 `NativeActionKind` 分离**：`Contracts.ActionKind`（`Gcd`/`Ogcd`/`Item`/`Potion`/`Virtual`）与 `Framework.MemApi.NativeActionKind`（`Action`/`Item`/`Potion`）命名独立，同用时无需别名。
4. **`Framework/MemApiInterface/` 与 `Framework/MemApi/` 共用命名空间** `AEAssist4.Framework.MemApi`，是否只依赖接口层需按类型名判断。
