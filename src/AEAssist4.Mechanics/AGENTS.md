# AEAssist4.Mechanics — 通用机制避险与 C# 组件库纯库

独立纯计算库（`net10.0` / `x64`，命名空间 `AEAssist4.Mechanics`）：零 Dalamud、零 Roslyn、零 Core 依赖，仅引用 `AEAssist4.CombatRoutine.Contracts`、`AEAssist4.Jobs` 与编译期分析器 `AEAssist4.Analyzers`。全部副本机制统一采用纯 C# `EcsEncounterModule` / `EncounterModule` / `MultiBossEncounterScript`、`DutyEcsBuilder` 蓝图与零分配组件库表达（无 JSON 机制规则表）。

## 目录职责

- `Abstractions/` — `IComputeClock`/`StopwatchComputeClock`（`AEAS0008` 豁免）、`IMechanicSink`（含 `RegisterOwnedActionId`/`RegisterOwnedHeadmarkerId`/`SubmitFutureHazard`/`SubmitLineOfSightShelter`/`SubmitForbiddenFacingArc`）、`IEncounterScript`、`IMechanicLogger`、`PartyBitMask`、`MechanicsMath`。
- `Payloads/` — `HazardSpecs`（`Polygon`/`TargetPartyMask`/`ArenaCutoutBuffer16`）、`LineOfSightShelterSpec`、`ChoreographySpecs`、`KinematicsAndHintSpecs`（`SafeWallSegmentBuffer8`/`StopAtWall`/`StopAfterWall`/`IsSplitLeftRight`/`Forbidden`/`HealCheck`）、`TraversalAndStateSpecs`（`AffordanceSpec.ForceExecute`）。
- `Geometry/` — `PolygonGeometry`、`ArenaBounds`（多洞 `Composite`）、`ComplexPolygonArena`（复杂多洞多边形场地与边投影）、`CombatValueField`（±135° 贴缝角点、7.5° 内缩 + 3° 保持迟滞、±10° 角点迟滞、`Slot[1]` 软预站位，仅 `TrueNorthSuppressed` 抑制走位）、`MeleePositionalFeasibilityEvaluator`（8 步可行性、挂墙检测、12s 前瞻与 0.65s 驻留、`BestCornerSign`/`HorizonRecommendedSide`/`StepSafeMask`）、`HardConstraintBuffer`、`MobilityEdgeModels`、`HazardPrimitive`（`Polygon`/`LineOfSight`/`PreImageArena`）、`HazardSweep`、`GoalSpec`、`RollingWalkablePatch`、`DynamicFloorGrid`（+ `.Connectivity`/`.Queries`，60y×60y BFS 网格）、`OmenGeometryParser`、`SolverWorkspace`。
- `Runtime/` — `EncounterRunState`、`EncounterWorldView`（含场地标点/目标标记只读视图）、`EncounterWorldTracker`（`MaxStatuses=512`）、`EncounterComponent`（`RegisterOwnedIds`）、`EncounterModule`（`IsEncounterComplete`、16 槽 `SetArenaModifier`/`ClearArenaModifier`）、`MultiBossEncounterScript`（`_completedStageMask`、`_lastFrameInCombatUnknown`、按阶段缓存 `TriggerBounds.ToArenaBounds()`）、`RuntimeDeathwallLearner`（`TargetsLocalPlayer`、收紧 `isUnboundedCornerHit`、阶段重置）、`EncounterStateMachine`。
- `Components/` — 零分配机制组件库：
  - 基础/场地：`SimpleAoeComponent`、`LineOfSightAoeComponent`、`ArenaObstacleTracker`、`ObstacleProtectionHelper`、`TileGridMapEffectComponent`、`Voidzone`/`VoidzoneComponent`
  - 分散/分摊：`SpreadFromCastComponent`、`SpreadFromIconComponent`、`StackWithCastComponent`、`StackWithIconComponent`、`StackTogetherComponent`、`StrictStackSpreadComponent`、`LineStackComponent`（`actionId: 0u` 与延迟起始）、`BaitAwayComponent`（精确+近同时清除、覆写 `EndSec`、`TetherId` 回退、源死停发）、`SharedTankbusterComponent`（`OnEventCast` 清除）、`Cleave`/`CleaveComponent`、`Protean`、`WildChargeComponent`（`WildChargePlayerRole`：`Share`/`Target`/`Avoid`/`Ignore`/`TargetNotFirst`/`ShareNotFirst`）
  - 运动学/控场：`Knockback`/`KnockbackComponent`（`SplitLeftRight`/`StopAtWall`/`StopAfterWall`）、`ForcedMarch`/`ForcedMarchComponent`（`StopAtWall`/`StopAfterWall`）、`Gaze`（`ActionId`/`SourceEntityId`、超时清理）、`StayMoveComponent`、`ThinIceComponent`（`StopAtWall` 射线钳制）、`MisdirectionComponent`
  - 连线/塔/序列：`Towers`/`TowerComponent`、`Chains`、`TetherComponent`（默认 `relativeBreakDeltaYalms=0f`、`DurationSec=15f`、连续 `Max(breakDist, initial+delta)`、重连重置、反向 `OnUntethered`、跳死搭档）、`TankSwap`、`ExaflareComponent`/`ConcentricAoeComponent`/`RotatingAoeComponent`/`ChasingAoeComponent`/`TwisterComponent`（经 `SubmitFutureHazard` 发前瞻波）
  - 提示/转火：`AddsPriorityComponent`、`InvincibleStatusComponent`、`DirectionalParryComponent`、`CombatHintsComponent`（实时刷新 `TriggerAtSec`）
- `Declarative/` — `DutyManifest`、`DutyDataCatalog`（急切加载 `manifest.json`+`duties.json` 与 `overworld/overworld.json` 野外索引，懒加载攻略/标点，`ValidateAllAssets`）、`DutyMetadataModels`/`DutyStrategyModels`/`DutyWaymarkModels`、`MechanicsJsonContext`。
- `Ecs/` — 零 GC SOA `MechWorld`（+ `.Components`/`.Queries`）、`EntityHandle`、`DutyEcsBlueprint`/`DutyEcsBuilder`/`EcsEncounterModule`/`IEcsEncounterScript`/`IDutyRuleTransformer`（`SSEC006` 无状态）、`DutyTargetRuleModels`、S1–S8 管线（`MechIngestionSystems`/`MechResolutionSystems`/`MechEmissionSystems`/`MechPipeline`）、`MechEventFixture`。
- `Cooperative/` — `AllyKinematicsTracker`、`CooperativeHazardResolver`、`KnockbackArbitrator`/`KnockbackArbitrationPlan`、`KnockbackPreImage`、`PartyPositionResolver`。
- `Choreography/` — `CombinatorialSlotSolver`（`MaxStages=8`）、栈上匈牙利算法。
- `Async/` — `AsyncTacticalComputeHost`（单后台线程 `AEAS0010` 豁免）、`TacticalComputeModels`（+ `TacticalInputSlot`/`CommittedTrajectoryPlan`）、`TacticalSnapshotChannel`、`LatencyBudgetModel`、`SyncRealtimeGuard`。
- `Solver/` & `Planner/` — `CoarseSippPlanner`（`enforceJointHorizon` 转发）、`AnalyticRefiner`、`MultiWaveLookahead`、`MobilityEdgePlanner`、`HybridAvoidanceSolver`（+ `.Hysteresis`/`.CorePass`/`.MultiBranch`/`.ShelterAndMobility`）、`TacticalPipelineKernel`、`TacticalTransitionPlanner`（+ `.Scoring`）。
- `Simulation/` — `ClientPositionPacketQuantizer`、`DeterministicDelayedTacticalExecutor`。

## 求解与协同关键不变量

- **动态地面与寻路**：`DynamicFloorGrid` 滚动锚点钳制在玩家邻域、垂向校准高程、场外有界 BFS 寻种；`SetCellState`/`SetBarrierBetween` 变更递增 `TopologyVersion`，`TopologyHash` 纳 `_connectivityUnbounded`，`_openUnknownReachable` 限深 `MaxOpenUnknownDepth=4` 禁 8 邻阻断绕行，DDA 加边越界守卫；无界 `GroundTarget` Blink 用 `ContainsConfirmedLandingFloor`。`CoarseSippPlanner` 按跨度缩放分辨率；`AnalyticRefiner` 拦跨坑与护栏内缩。
- **硬软目标与迟滞**：仅 `IsMandatory==true` 的 `GoalSpec` 入 `HardConstraintBuffer`；软目标仅入 `SpatialValueZoneSet`（`SoftDrift`），禁污染 `EarliestDeadlineSec` 或触发 `isSurvivalMandatory`。
- **延迟快照与 SRD**：瞬时 AoE 用 `StartSec=Max(nowSec, endSec-0.35f)`，持续障碍用 `nowSec`。`CooperativeHazardResolver` 仅对坦克圆形死刑、`multiAllySimultaneous` 与无归属立即升格 `DeterministicStatic`；定向坦克 `Cone`/`Rect`/`DonutSector` 保持 `AllyOwnedDynamic` + `ownerEntityId` 走 SRD（`predictedClear` 穿心保 `TrustOwner`）。`BaitAwayComponent` 按 `IsTankBuster && Circle` 分流。
- **炮台与位移**：分离 `TimeUntilMandatoryMoveSec` 与 `EarliestThreatSec`，`SubmitFutureHazard` 控 `MaxCastTimeMs`；`MobilityEdgePlanner` 须硬边距威胁才启 `isSurvivalMandatory`，落点视界对齐 `MobilityFsmSystem`（非生存或 `AnchorReturn` 用 `L0HorizonSafeSec`，生存非 `AnchorReturn` 用 `Max(0.8f, L0MinDwellSec)`），`SlideDash` 传 `allowDelayedSnapshotEscape:true`。
- **近战身位与异步边沿**：`CombatValueField.CreateMelee` 仅 `trueNorthSuppressed` 归零身位权重；平稳帧按 3° 保持 + 7.5° 内缩驱动贴缝微步与 `Slot[1]` 预站位，`SyncRealtimeGuard.AdoptSyncPlan` 防跳变，`TacticalInputSlot.ComputePreemptionEdgeHash` 纳身位、15° 量化 `TargetFacingRad` 与 `MobilityOptions`（顺序无关，忽略 `TargetAlly` 抖动）。

## 约束与验证

- 生产热路径保持零堆分配；不得引入 Dalamud、Roslyn、全局共享黑板或 `SetPos`。
- `data/duties/` 的 JSON 字段名、枚举编码与 `MechanicsJsonContext` 必须严格同步。

```powershell
dotnet build src/AEAssist4.Mechanics -c Debug -p:Platform=x64
dotnet Output/Tools/CombatReplay/AEAssist4.CombatReplay.dll four-axis-bench
```
