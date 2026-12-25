# AEAssist4.Mechanics — 通用机制避险与 C# 组件库纯库

独立纯计算库（`net10.0` / `x64`，命名空间 `AEAssist4.Mechanics`）：零 Dalamud、零 Roslyn、零 Core 依赖，仅引用 `AEAssist4.CombatRoutine.Contracts`、`AEAssist4.Jobs` 与编译期分析器 `AEAssist4.Analyzers`。全部副本机制统一采用纯 C# `EcsEncounterModule` / `EncounterModule` / `MultiBossEncounterScript`、`DutyEcsBuilder` 蓝图与零分配组件库表达（无 JSON 机制规则表）。

## 目录职责

- `Abstractions/` — `IComputeClock` / `StopwatchComputeClock`（`AEAS0008` 单点豁免）、`IMechanicSink`（含 `RegisterOwnedActionId` / `RegisterOwnedHeadmarkerId` / `SubmitFutureHazard` / `SubmitLineOfSightShelter` / `SubmitForbiddenFacingArc`）、`IEncounterScript`、`IMechanicLogger`、`PartyBitMask`、`MechanicsMath`。
- `Payloads/` — `HazardSpecs`（含真实 `Polygon`、`TargetPartyMask` 与最多 16 个挖空洞 `ArenaCutoutBuffer16`）、`LineOfSightShelterSpec`（径向/矩形 LoS 掩体规约）、`ChoreographySpecs`、`KinematicsAndHintSpecs`（含 `IsSplitLeftRight`、`PriorityTargetKind.Forbidden` 与 `CombatHintKind.HealCheck`）、`TraversalAndStateSpecs`（含 `AffordanceSpec.ForceExecute`）。
- `Geometry/` — `PolygonGeometry`、`ArenaBounds`（多洞 `Composite`）、`CombatValueField`、`HardConstraintBuffer`、`MobilityEdgeModels`、`HazardPrimitive`（原生 `Polygon`、`LineOfSight` 与精确击退逆像场地 `PreImageArena`）、`HazardSweep`、`GoalSpec`、`RollingWalkablePatch`、`DynamicFloorGrid`（60y×60y 零分配物理拓扑与 4-邻域 BFS 连通性网格）、`SolverWorkspace`。
- `Runtime/` — 单局私有 `EncounterRunState`、`EncounterWorldView`、`EncounterWorldTracker`（`MaxStatuses=512`，透传 `BattleNpcNameId` 与 `EventObj` 可见性）、`EncounterComponent`（含 `RegisterOwnedIds`）、`EncounterModule`（自动调用组件 `RegisterOwnedIds`，提供虚方法 `IsEncounterComplete` 与声明式 16 槽 `SetArenaModifier`/`ClearArenaModifier` 按优先级折叠 `CurrentBounds`）、`MultiBossEncounterScript`（多 Boss 自动切换、事件转发与已完成阶段 `_completedStageMask` 防误重入基类）、`EncounterStateMachine`。
- `Components/` — BMR 对齐零分配机制组件库：
  - 基础与场地：`SimpleAoeComponent`、`LineOfSightAoeComponent`、`ArenaObstacleTracker`、`ObstacleProtectionHelper`、`TileGridMapEffectComponent`、`Voidzone` / `VoidzoneComponent`
  - 分散与分摊：`SpreadFromCastComponent`、`SpreadFromIconComponent`、`StackWithCastComponent`、`StackWithIconComponent`、`LineStackComponent`、`BaitAwayComponent`、`SharedTankbusterComponent`、`Cleave` / `CleaveComponent`、`Protean`、`WildChargeComponent`
  - 运动学与控场：`Knockback` / `KnockbackComponent`（支持 `SplitLeftRight`）、`ForcedMarch` / `ForcedMarchComponent`（最优安全朝向求解）、`Gaze`、`StayMoveComponent`（`Pyretic`/`NoMovement`/`Freezing`）、`ThinIceComponent`、`MisdirectionComponent`
  - 连线/塔/序列波：`Towers` / `TowerComponent`、`Chains`、`TetherComponent`、`TankSwap`、`ExaflareComponent` / `ConcentricAoeComponent` / `RotatingAoeComponent` / `ChasingAoeComponent` / `TwisterComponent`（多波组件经 `IMechanicSink.SubmitFutureHazard` 发射后续 1~2 波威胁）
  - 提示与转火：`AddsPriorityComponent`、`InvincibleStatusComponent`、`DirectionalParryComponent`、`CombatHintsComponent`
- `Declarative/` — `DutyManifest`（仅含元数据/攻略/标点/脚本目录索引）、`DutyDataCatalog`（急切加载 `manifest.json` + `metadata/duties.json`，懒加载 `strategies`/`waymarks`，提供 `ValidateAllAssets`）、`DutyMetadataModels` / `DutyStrategyModels` / `DutyWaymarkModels`、`MechanicsJsonContext`（`System.Text.Json` 源生成）。
- `Ecs/` — 零 GC 平面 SOA `MechWorld`、`EntityHandle`、纯 C# `DutyEcsBlueprint` / `DutyEcsBuilder` / `EcsEncounterModule` / `IEcsEncounterScript` / `IDutyRuleTransformer`（`SSEC006` 强制无状态）、`DutyTargetRuleModels`、S1–S8 纯 System 管线（`MechSystems` / `MechPipeline`）及 `MechEventFixture`。
- `Cooperative/` — `AllyKinematicsTracker`、`CooperativeHazardResolver`、`KnockbackArbitrator` / `KnockbackArbitrationPlan`（统一 Plan A/B 仲裁）、`KnockbackPreImage`（含 `SplitLeftRight` 与 `Composite`/`ConvexPolygon` 精确评估）、`PartyPositionResolver`。
- `Choreography/` — `CombinatorialSlotSolver`（`MaxStages=8`）、栈上 O(n³) 匈牙利算法。
- `Async/` — `AsyncTacticalComputeHost`（单后台线程 `MaxSolverConcurrency=1`，`AEAS0010` 单点豁免）、`TacticalSnapshotChannel`、`LatencyBudgetModel`、`SyncRealtimeGuard`。
- `Solver/` & `Planner/` — `CoarseSippPlanner`（含击退落点并发危险校验）、`AnalyticRefiner`、`MultiWaveLookahead`、`MobilityEdgePlanner`、`HybridAvoidanceSolver`（分层硬约束 + 输出价值场 + 多波前瞻 + 离散位移边联合求解，含 `Unavoidable` 承诺迟滞与大跳防抖、LoS 掩体阴影直解）、`TacticalPipelineKernel`、`TacticalTransitionPlanner`。
- `Simulation/` — `ClientPositionPacketQuantizer`、`DeterministicDelayedTacticalExecutor`。

## 约束与验证

- 生产热路径保持零堆分配；不得引入 Dalamud、Roslyn、全局共享黑板或 `SetPos`。
- `data/duties/` 的 JSON 字段名、枚举编码与 `MechanicsJsonContext` 必须严格同步。

```powershell
dotnet build src/AEAssist4.Mechanics -c Debug -p:Platform=x64
dotnet Output/Tools/CombatReplay/AEAssist4.CombatReplay.dll four-axis-bench
```
