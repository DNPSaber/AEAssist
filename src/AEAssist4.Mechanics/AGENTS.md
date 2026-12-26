# AEAssist4.Mechanics — 通用机制避险与 C# 组件库纯库

独立纯计算库（`net10.0` / `x64`，命名空间 `AEAssist4.Mechanics`）：零 Dalamud、零 Roslyn、零 Core 依赖，仅引用 `AEAssist4.CombatRoutine.Contracts`、`AEAssist4.Jobs` 与编译期分析器 `AEAssist4.Analyzers`。全部副本机制统一采用纯 C# `EcsEncounterModule` / `EncounterModule` / `MultiBossEncounterScript`、`DutyEcsBuilder` 蓝图与零分配组件库表达（无 JSON 机制规则表）。

## 目录职责

- `Abstractions/` — `IComputeClock` / `StopwatchComputeClock`（`AEAS0008` 单点豁免）、`IMechanicSink`（含 `RegisterOwnedActionId` / `RegisterOwnedHeadmarkerId` / `SubmitFutureHazard` / `SubmitLineOfSightShelter` / `SubmitForbiddenFacingArc`）、`IEncounterScript`、`IMechanicLogger`、`PartyBitMask`、`MechanicsMath`。
- `Payloads/` — `HazardSpecs`（含真实 `Polygon`、`TargetPartyMask` 与最多 16 个挖空洞 `ArenaCutoutBuffer16`）、`LineOfSightShelterSpec`（径向/矩形 LoS 掩体规约）、`ChoreographySpecs`、`KinematicsAndHintSpecs`（含 `IsSplitLeftRight`、`PriorityTargetKind.Forbidden` 与 `CombatHintKind.HealCheck`）、`TraversalAndStateSpecs`（含 `AffordanceSpec.ForceExecute`）。
- `Geometry/` — `PolygonGeometry`、`ArenaBounds`（多洞 `Composite`）、`CombatValueField`（近战 ±135° 固定规范半径贴缝角点〔约 ±144.7° 背 / ±125.3° 侧〕、7.5° 目标内缩 + 3° 合法保持迟滞带与 ±10° 左右角点迟滞、`Slot[1]` 软预站位，仅在 `TrueNorthSuppressed` 时抑制走位）、`MeleePositionalFeasibilityEvaluator`（零分配 8 步身位可行性、挂墙 `ArenaWall` 几何检测、12s 多步前瞻锁窗与落点 0.65s 驻留校验、成对拐角连续性 `BestCornerSign` 与 `HorizonRecommendedSide`/`StepSafeMask` 评估）、`HardConstraintBuffer`、`MobilityEdgeModels`（`MobilityEdgeOption.TryGetTargetLanding` 校验射程并计算落点）、`HazardPrimitive`（原生 `Polygon`、`LineOfSight` 与精确击退逆像场地 `PreImageArena`）、`HazardSweep`、`GoalSpec`、`RollingWalkablePatch`、`DynamicFloorGrid`（60y×60y 零分配物理拓扑与 4-邻域 BFS 连通性网格）、`SolverWorkspace`。
- `Runtime/` — 单局私有 `EncounterRunState`、`EncounterWorldView`、`EncounterWorldTracker`（`MaxStatuses=512`，透传 `BattleNpcNameId` 与 `EventObj` 可见性）、`EncounterComponent`（含 `RegisterOwnedIds`）、`EncounterModule`（自动调用组件 `RegisterOwnedIds`，提供虚方法 `IsEncounterComplete` 与声明式 16 槽 `SetArenaModifier`/`ClearArenaModifier` 按优先级折叠 `CurrentBounds`）、`MultiBossEncounterScript`（多 Boss 自动切换、事件转发与已完成阶段 `_completedStageMask` 防误重入基类）、`EncounterStateMachine`。
- `Components/` — BMR 对齐零分配机制组件库：
  - 基础与场地：`SimpleAoeComponent`、`LineOfSightAoeComponent`、`ArenaObstacleTracker`、`ObstacleProtectionHelper`、`TileGridMapEffectComponent`、`Voidzone` / `VoidzoneComponent`
  - 分散与分摊：`SpreadFromCastComponent`、`SpreadFromIconComponent`、`StackWithCastComponent`、`StackWithIconComponent`、`LineStackComponent`、`BaitAwayComponent`、`SharedTankbusterComponent`、`Cleave` / `CleaveComponent`、`Protean`、`WildChargeComponent`
  - 运动学与控场：`Knockback` / `KnockbackComponent`（支持 `SplitLeftRight`）、`ForcedMarch` / `ForcedMarchComponent`（最优安全朝向求解）、`Gaze`（`KinematicsSpec.ActionId` 与 `SourceEntityId` 标识凝视来源）、`StayMoveComponent`（`Pyretic`/`NoMovement`/`Freezing`）、`ThinIceComponent`、`MisdirectionComponent`
  - 连线/塔/序列波：`Towers` / `TowerComponent`、`Chains`、`TetherComponent`、`TankSwap`、`ExaflareComponent` / `ConcentricAoeComponent` / `RotatingAoeComponent` / `ChasingAoeComponent` / `TwisterComponent`（多波组件经 `IMechanicSink.SubmitFutureHazard` 发射后续 1~2 波威胁）
  - 提示与转火：`AddsPriorityComponent`、`InvincibleStatusComponent`、`DirectionalParryComponent`、`CombatHintsComponent`
- `Declarative/` — `DutyManifest`（仅含元数据/攻略/标点/脚本目录索引）、`DutyDataCatalog`（急切加载 `manifest.json` + `metadata/duties.json`，懒加载 `strategies`/`waymarks`，提供 `ValidateAllAssets`）、`DutyMetadataModels` / `DutyStrategyModels` / `DutyWaymarkModels`、`MechanicsJsonContext`（`System.Text.Json` 源生成）。
- `Ecs/` — 零 GC 平面 SOA `MechWorld`、`EntityHandle`、纯 C# `DutyEcsBlueprint` / `DutyEcsBuilder` / `EcsEncounterModule` / `IEcsEncounterScript` / `IDutyRuleTransformer`（`SSEC006` 强制无状态）、`DutyTargetRuleModels`、S1–S8 纯 System 管线（`MechSystems` / `MechPipeline`）及 `MechEventFixture`。
- `Cooperative/` — `AllyKinematicsTracker`、`CooperativeHazardResolver`、`KnockbackArbitrator` / `KnockbackArbitrationPlan`（统一 Plan A/B 仲裁）、`KnockbackPreImage`（含 `SplitLeftRight` 与 `Composite`/`ConvexPolygon` 精确评估）、`PartyPositionResolver`。
- `Choreography/` — `CombinatorialSlotSolver`（`MaxStages=8`）、栈上 O(n³) 匈牙利算法。
- `Async/` — `AsyncTacticalComputeHost`（单后台线程 `MaxSolverConcurrency=1`，`AEAS0010` 单点豁免）、`TacticalSnapshotChannel`、`LatencyBudgetModel`、`SyncRealtimeGuard`。
- `Solver/` & `Planner/` — `CoarseSippPlanner`（含击退落点并发危险校验）、`AnalyticRefiner`、`MultiWaveLookahead`、`MobilityEdgePlanner`、`HybridAvoidanceSolver`（分层硬约束 + 输出价值场 + 多波前瞻 + 离散位移边联合求解，含 `Unavoidable` 承诺迟滞与大跳防抖、LoS 掩体阴影直解）、`TacticalPipelineKernel`、`TacticalTransitionPlanner`。
- `Simulation/` — `ClientPositionPacketQuantizer`、`DeterministicDelayedTacticalExecutor`。

## 求解与协同关键不变量

- **动态地面与寻路精化**：`DynamicFloorGrid` 超界场地滚动锚点钳制在玩家邻域，先垂向寻地校准高程，场外起步按有界距离做 BFS 寻种；`CoarseSippPlanner` 按场地跨度缩放栅格分辨率；`AnalyticRefiner` 执行跨坑线段阻断与场地边缘内缩护栏。
- **硬软目标与迟滞**：`GoalSpec`（含 `SoakCorridor` / `StayOutside` 与内拉迟滞）仅在 `IsMandatory == true` 时进入 `HardConstraintBuffer`；非强制软目标仅入 `SpatialValueZoneSet`（`SoftDrift`），禁止污染 `EarliestDeadlineSec` 或触发 `MobilityEdgePlanner` 的 `isSurvivalMandatory`。
- **延迟快照与 SRD 分流**：瞬时判定 AoE 采用 `StartSec = Max(nowSec, endSec - 0.35f)`，仅持续地面障碍用 `StartSec == nowSec`；`CooperativeHazardResolver` 仅对局部坦克圆形死刑（`ownerIsTank && HazardKind.Circle`）、多队友并发点名（`multiAllySimultaneous`）与归属缺失立即升格 `DeterministicStatic`，定向坦克扇形/直线死刑（`Cone`/`Rect`/`DonutSector`）须保持 `AllyOwnedDynamic` + `ownerEntityId` 走 SRD 与 `AllyKinematicsTracker`（`predictedClear == true` 穿心让位期保持 `TrustOwner`）；`BaitAwayComponent` 按 `IsTankBuster && Shape == Circle` 分流，头标仅指向队员时可用 `IconSourceDataId` 绑定施法者。
- **炮台与位移边界**：`HybridAvoidanceSolver` 严格分离 `TimeUntilMandatoryMoveSec` 与 `EarliestThreatSec`，配合 `SubmitFutureHazard` 多波前瞻控制 `MaxCastTimeMs`；`MobilityEdgePlanner` 须真实硬边距威胁才启用 `isSurvivalMandatory`，非救命位移校验步距与净省步距门限。
- **近战贴缝身位与异步边沿**：`CombatValueField.CreateMelee` 仅在 `trueNorthSuppressed == true`（真北增益生效或规划器已承诺交出）时将身位权重归零，不因真北充能就绪而放弃走位；`HybridAvoidanceSolver` 在平稳无危帧按 3° 合法保持带 + 7.5° 目标内缩驱动贴缝微步与 `Slot[1]` 软预站位（严格让位于存活、硬约束与读条），同步回退与冷启动经 `SyncRealtimeGuard.AdoptSyncPlan` 接入活跃轨迹防往返跳变，`TacticalComputeModels.ComputePreemptionEdgeHash` 纳入身位字段与 15° 量化 `TargetFacingRad`。

## 约束与验证

- 生产热路径保持零堆分配；不得引入 Dalamud、Roslyn、全局共享黑板或 `SetPos`。
- `data/duties/` 的 JSON 字段名、枚举编码与 `MechanicsJsonContext` 必须严格同步。

```powershell
dotnet build src/AEAssist4.Mechanics -c Debug -p:Platform=x64
dotnet Output/Tools/CombatReplay/AEAssist4.CombatReplay.dll four-axis-bench
```
