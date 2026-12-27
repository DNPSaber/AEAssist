## Why

AEAssist4 的机制避险（`AEAssist4.Mechanics` + 宿主 `Modules/Mechanics` + `Modules/Movement`）、宿主调度与契约桥接（`CombatScheduler` + `CombatRoutine.Contracts`）、黑魔/武士 ACR（`BlackMageAI` / `SamuraiAI`）以及时间轴（`.encounter.json` + `.job.json` / `ITimelineJobScript`）各自已具备相当高的成熟度，但在高难副本实战中仍未协同出“人类顶尖玩家”的表现。

根本目标有三项：
1. **最少但必要的移动、背对与转向**：只在确实必要的时间点和弧段上移动或转向，杜绝过早起步、多余走位、过度保守背对停手与无意义断条。
2. **尽可能高的持续输出比率（uptime）**：保住读条/滑步窗、黑魔纹停留、近战身位缝与脱离期 GCD 覆盖率，避免宿主拦截后本帧空转。
3. **人类高手级的未来规划能力**：在实时处理机制的同时，基于未来一段时间（5–60s）的具体副本环境规划最优资源留存、循环对齐、脱离解法与位移时机。

当前源码审计表明，阻碍这三项指标的不是“缺单个功能”，而是四类系统性结构瓶颈：
- 三套互不联通的“副本真相”（441 个反应式 C# 副本脚本、12 本 `strategies.json` 编舞、13 份 `.encounter.json` 时间轴），导致中长期预报断裂；
- 全局性 **1 帧因果倒置**（`TimelineSessionCoordinator.Tick` 晚于 `TargetSelector` 和 `MechanicsCoordinator`；战斗态 `MovementArbitration` 跑在 P11 而 P5 读上一帧状态）与 `ValidateLive` 拒绝后无同帧回退；
- 背对与移动执行层过度保守且语义分裂（斜视背对 `TrySolveObliqueGazeFacing` 0 生产调用、TurretMode `R2 PlannedInstant` 断崖、`MaxCastTimeMs` 滑步语义不一致、静态 150ms RTT + 1.0y 留白、武士 `IsCastGcd` 未接 `StopFlush`）；
- 职业时间轴退化为手工硬写 `AtPhaseTime -> blm.reserve_instants` 的命令式技能微操，无法跨职业与副本自然扩展；
- **配置文件与脚本路径严重散乱**：同一高难副本横跨宿主 `data/duties/` 与 ACR `acr/config/timelines/_baseline/` 两个物理根、10+ 目录，混用 3 套键名（`TerritoryId` / `scriptKey` / `dutyKey`），JSON 里夹杂过程式编舞与状态机逻辑，且运行时数据包混入报告、攻略与 21×N 重复 `.job.json` 空壳，导致发布与热更新双头维护。

## What Changes

1. **统一运行时未来预报总线（保留双层物理来源）**：在宿主侧新增 `EncounterForecastFusionService` 与 `MechanicsForecastExtractor`，将 `AEAssist4.Mechanics` 的 0–6s 精确几何/运动学切片与 `.encounter.json` v5 的 5–60s 语义/随机分布切片（移动需求、近战脱离窗、安全停留包络、背对/停手/击退控制窗、全屏/死刑/必中受击、身位锁与上天/击杀 ETA）融合为版本化零分配视图 `EncounterForecast`。将 Job Timeline 瘦身为团队级战略覆写层，逐步退场命令式 `AtPhaseTime` 循环微操及基线 0 调用的冗余控制 API。
2. **重排宿主每帧管线，建立双速同帧因果闭环（破坏性）**：将 `TimelineSessionCoordinator.Tick` 的指令/策略段前移至 `TargetSelector` 与 `MechanicsCoordinator` 之前；将战斗态 `MovementArbitration` 并入 P5 尾部消除跨帧乒乓；后台三缓冲 `AsyncTacticalComputeHost` 继续按稳定边缘哈希异步重算且不在主线程 `Join`；`CombatScheduler` 新增仅针对宿主约束拒绝的 **Top-K（≤3）同帧回退**；新增 `SelfInitiatedTeleportEvent` 通知 `SyncRealtimeGuard` 在 ACR 自发位移时重锚轨迹而非误报急停。
3. **收敛 Contracts ABI 为对称双契约（破坏性，配兼容适配）**：将 6 条碎片化、按职能隔离的通道（`CasterMobilityHints`、`MovementPlanIntent`、`MeleePositionalFeedback`、`ICasterMoveCommitmentChannel`、`IMeleePositionalPlanChannel`、`IMobilityLeaseChannel`）收敛为下行 `EncounterForecast` + `ActionConstraintField` 与上行 `RotationIntentPlan`（含 `TopKIntents[3]`、统一 `PlannedGcdStep[8]`、4 级离散 `MobilityOffers[4]` 与可选 `StationAnchorIntent`），避免膨胀 `in CombatFrame` 值类型。新增宿主侧 `LegacyChannelAdapter`，使其余 21 个内置 ACR 及外部 ACR 可渐进迁移。
4. **精修最少必要移动、背对与面向合法化**：接入斜视背对与方向弧段合法化（严格区分“目标方位在安全弧外”与“目标即背对源”，守住 FFXIV `AutoFaceTarget` 客户端强制转向红线），校准背对禁区至 `±50–55°`；修复 `HybridAvoidanceSolver` `R2 PlannedInstant` 的 `timeUntilMove = 0f` 断崖，拆分 `MaxStationaryMs` 与 `MaxCastTimeMs`；将 Lazy-Deadline 延迟出发推广至非炮台职业（含武士读条）；以 P95/P99 实时 RTT + 服务器位置量化余量 + 分级上下文安全边距替代静态 `150ms` 与全局 `1.0y`；采用 4 级离散报价完成职业位移仲裁。
5. **黑魔（BLM）与武士（SAM）标杆“人类高手化”**：严守 `0.00 B/frame` 零分配与 `acr/docs/ai-acr/negative-results.md` 铁律，采用“事件驱动 Tier-1 预算器 + 按职业可选 Tier-2 栈上微搜索”：
   - **黑魔**：废除 `BlmTurretMode.Conservative` 一刀切，改用 `[now, now+CD]` P90/CVaR 瞬发余量门控；上线 30s 黑魔纹 + 魔纹移步（Retrace）双点停留评估；修复 `ReadWorldDowntimeMs` 忽略 `WorldHints.NextDowntimeInMs` 的缺陷；将现有 56 B `BlackMageMicroRollout` 推广至任意受限 4–6 GCD 窗（时间索引预报查询、`GcdRemainingMs <= 600ms || stateHashChanged` 触发、`MaxNodes <= 128`），输出完整 `PlannedGcdStep[8]`。
   - **武士**：不对高度结构化的 60s/120s 循环强套树搜索；以事件驱动 Tier-1 确定性逻辑与优先级规则实现居合/奥义读条错峰并自动接入统一 `StopFlush`、3–8y 中短距脱离预攒 6y 乱雪月花 / 8y 奥义、>8y 脱离自动 `夜天 → 强化燕飞 → 晓天`、补齐 `IdleOgcd` 自动 `默想`，以及 20–45s 中途上天前的闪/彼岸花/叶隐抗漂移。
6. **统一内容包与路径重构（流程机制优先 C# 脚本，Meta 信息使用 JSON）**：按副本包（Duty Bundle）将原本散落在 `data/duties/` 与 `acr/config/timelines/_baseline/` 的内容收敛至仓库根非编译目录 `data/packs/_official/duties/<category>/<dutyKey>/`（运行时与源码严格同构为只读 `Packs/_official/` 与用户持久化 `Packs/<third-party-pack-id>/`）：流程/机制/编舞/机关/职业覆写统一归 C# 脚本（`Encounter.cs`、`Strategy.cs`、`Flow.cs`、`jobs/_party.cs` + `jobs/<acrId>.cs`），纯元数据与静态表归 JSON（自动聚合的 `pack.json`、`duty.meta.json`、`waymarks.json`、`flow.waypoints.json`、可选 `encounter.events.meta.json` 与 `static/`），离线草稿/排轴档案/报告/攻略迁出运行时数据包；过渡期保留旧 `Duties/` 与 `Timelines/` 只读回退。

## Non-goals

- 不重写现有 441 个 `data/duties/scripts/` C# 副本脚本的内部战斗逻辑（仅通过工具自动完成目录归位与 `duty.meta.json` 拆分），不将 C# 机制脚本与 `.encounter.json` 合并为同一物理文件（严守宿主不引用 `acr/` 与 `AEAssist4.Mechanics` 零 Dalamud/Core 纯度）。
- 不引入热路径堆分配、重型通用状态规划器或离线 CART 蒸馏/自动残差挖掘（严守 `0.00 B/frame` 与 `acr/docs/ai-acr/negative-results.md` 结论）；不对武士强套 DFS 树搜索。
- 不要求 23 个内置 ACR 及外部 ACR 在同一次变更中全部破坏式重构；先通过 `LegacyChannelAdapter` 保证旧 ACR 兼容运行，由 BLM 与 SAM 打穿标杆并过门禁后再分批迁移。
- 不把 `DutyFlow`（副本进退、战备确认、宏观 3D 寻路）耦合进战斗循环规划。
- 本次变更仅沉淀可评审的架构提案、设计与分阶段验收任务文档，不直接修改生产源码、测试或既有 `docs/` 现行参考文档。

## Capabilities

### New Capabilities
- `combat-routine-encounter-forecast`：宿主统一运行时未来预报融合视图（0–6s 几何精确切片 + 5–60s 语义/随机分布切片 + Boss HP 动态转场/击杀 ETA）与面向弧段/时间预算的 `ActionConstraintField` 契约。
- `combat-routine-rotation-intent-plan`：ACR 对称上行契约 `RotationIntentPlan`（约束级 `TopKIntents[3]`、统一 `PlannedGcdStep[8]`、4 级离散 `MobilityOffers[4]`、可选 `StationAnchorIntent`）及 `LegacyChannelAdapter` 兼容语义。
- `content-pack-layout`：统一内容包目录规范（`data/packs/_official/` ↔ 运行时 `Packs/`）、“流程机制优先 C# 脚本、Meta 信息使用 JSON”边界、自动聚合清单 `pack.json` 与过渡期旧路径双读回退语义。

### Modified Capabilities
- `framework-frame-update-pipeline`：将战略级时间轴同步前移、战斗态运动仲裁与统一 `StopFlush` 收敛至 P5 尾部，保持非战斗/暂停态 `DutyFlow` 独立。
- `combat-routine-scheduling`：增加仅限宿主约束拒绝的 Top-K 同帧回退、约束语义拆分（`MaxStationaryMs` / `MaxCastTimeMs`）与 `SelfInitiatedTeleportEvent` 轨迹重锚。
- `combat-routine-encounter-timeline`：升级 `.encounter.json` v5 语义与随机分布注解，桥接伤害事件至统一预报，保留现有阶段图与 `SyncPoints`。
- `combat-routine-trigger-timeline`：收敛 Job Timeline 为团队级战略覆写层，清理基线 0 调用的冗余空间/身位控制面，退场命令式 `AtPhaseTime` 瞬发保留微操。
- `combat-routine-blm-reliability`：废除 `Conservative` 一刀切、修复 `ReadWorldDowntimeMs`、上线 30s 双点黑魔纹评估与广义 4–6 GCD 栈上微搜索。
- `combat-routine-combat-snapshot`：将角色隔离的 `WorldHints` 扩展字段与旧通道收敛至版本化零分配视图。

## Impact

- **宿主与 ABI**：`src/AEAssist4.CombatRoutine.Contracts/`（ABI 版本升级，需重载插件）、`src/AEAssist4/Config/UpdatePriorities.cs`、`src/AEAssist4/Modules/CombatRoutine/Scheduling/`、`src/AEAssist4/Modules/CombatRoutine/Timeline/`、`src/AEAssist4/Modules/Mechanics/`、`src/AEAssist4/Modules/Movement/`、`src/AEAssist4/Modules/TargetSelector/`。
- **机制纯库**：`src/AEAssist4.Mechanics/`（`HybridAvoidanceSolver`、`SyncRealtimeGuard`、`LatencyBudgetModel`、`CombatValueField` 等，保持零 Dalamud/Roslyn/Core 与零堆分配）。
- **ACR 标杆与兼容**：`acr/src/AEAssist.ACR.BlackMageAI/`、`acr/src/AEAssist.ACR.SamuraiAI/`、`acr/src/AEAssist4.ACR.Common/`；其余 21 个内置 ACR 及外部 ACR 经 `LegacyChannelAdapter` 无感过渡。
- **内容包、路径与构建分发**：`data/packs/`、`data/drafts/`、`data/tools-assets/`、`src/AEAssist4/Framework/RuntimePathLayout.cs`、`DutyDataCatalog`、`EncounterTimelineLoader`、`build-release.bat`、`tools/package-dalamud-release.ps1`、`tools/AEAssist4.DutyDataGen/`。
- **时间轴与工具链**：`acr/config/timelines/_baseline/`（高难本 `.encounter.json` v5 语义注解、绝伊甸 BLM 冗余脚本退场及渐进迁入 `data/packs/_official/`）、`acr/tools/AEAssist4.Timeline.Validator/`（L1–L5 校验适配 v5 与 `Packs/`）。
- **门禁与基准**：`test/AEAssist4.CombatRoutine.Tests/`（含 `RuntimePerfGateTests`）、`acr/test/AEAssist4.CombatRoutine.AcrTests/`、`acr/test/AEAssist4.CombatRoutine.Benchmarks/`、`tools/AEAssist4.CombatReplay`（`four-axis-bench`）、`tools/gate/gate-run.ps1`。
- **外部依赖**：不新增任何第三方包依赖。
