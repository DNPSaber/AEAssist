# AEAssist4.Mechanics — 通用机制避险与 C# 组件库纯库

独立纯计算库（`net10.0`/`x64`，命名空间 `AEAssist4.Mechanics`）：零 Dalamud/Roslyn/Core 依赖，仅引用 `AEAssist4.CombatRoutine.Contracts`、`AEAssist4.Jobs` 与 `AEAssist4.Analyzers`。副本机制用纯 C# `EcsEncounterModule`/`EncounterModule`/`MultiBossEncounterScript`、`DutyEcsBuilder` 与零分配组件库表达。

## 目录职责

- `Abstractions/` — `IComputeClock`/`StopwatchComputeClock`（`AEAS0008`）、`IMechanicSink`（`RegisterOwnedActionId`/`RegisterOwnedHeadmarkerId`/`SubmitFutureHazard`/`SubmitLineOfSightShelter`/`SubmitForbiddenFacingArc`）、`IEncounterScript`、`IMechanicLogger`、`PartyBitMask`、`MechanicsMath`。
- `Payloads/` — `HazardSpecs`（`Polygon`/`TargetPartyMask`/`ArenaCutoutBuffer16`）、`LineOfSightShelterSpec`、`ChoreographySpecs`、`KinematicsAndHintSpecs`（`SafeWallSegmentBuffer8`/`StopAtWall`/`StopAfterWall`/`IsSplitLeftRight`/`Forbidden`/`HealCheck`）、`TraversalAndStateSpecs`（`AffordanceSpec.ForceExecute`）。
- `Geometry/` — `PolygonGeometry`、`ArenaBounds`（多洞 `Composite`）、`ComplexPolygonArena`（复杂多洞多边形场地与边投影）、`CombatValueField`（±135° 贴缝角点、7.5° 内缩 + 3° 保持迟滞、±10° 角点迟滞、`Slot[1]` 软预站位，仅 `TrueNorthSuppressed` 抑制走位）、`MeleePositionalFeasibilityEvaluator`（8 步可行性、挂墙检测、12s 前瞻与 0.65s 驻留、`BestCornerSign`/`HorizonRecommendedSide`/`StepSafeMask`）、`HardConstraintBuffer`、`MobilityEdgeModels`、`MobilityTransitModel`（规划/执行前/终检统一位移耗时模型）、`HazardPrimitive`（`Polygon`/`LineOfSight`/`PreImageArena`）、`HazardSegmentGeometry`（静态危险原语连续线段相交/最小 SDF）、`HazardSweep`、`GoalSpec`、`RollingWalkablePatch`、`DynamicFloorGrid`（+ `.Connectivity`/`.Queries`，60y×60y BFS 网格）、`OmenGeometryParser`、`SolverWorkspace`。
- `Runtime/` — `EncounterRunState`、`EncounterWorldView`（含场地标点/目标标记只读视图）、`EncounterWorldTracker`（`MaxStatuses=512`）、`EncounterComponent`（`RegisterOwnedIds`）、`EncounterModule`（`IsEncounterComplete`、16 槽 `SetArenaModifier`/`ClearArenaModifier`）、`MultiBossEncounterScript`（`_completedStageMask`、`_lastFrameInCombatUnknown`、按阶段缓存 `TriggerBounds.ToArenaBounds()`）、`RuntimeDeathwallLearner`（`TargetsLocalPlayer`、收紧 `isUnboundedCornerHit`、阶段重置）、`EncounterStateMachine`。
- `Components/` — 零分配机制组件库：
  - 基础/场地：`SimpleAoeComponent`、`LineOfSightAoeComponent`、`ArenaObstacleTracker`、`TileGridMapEffectComponent`、`Voidzone`/`VoidzoneComponent`
  - 分散/分摊：`SpreadFromCastComponent`、`SpreadFromIconComponent`、`StackWithCastComponent`、`StackWithIconComponent`、`StackTogetherComponent`、`StrictStackSpreadComponent`、`LineStackComponent`（`actionId: 0u`/延迟起始）、`BaitAwayComponent`（精确+近同时清除、覆写 `EndSec`、`TetherId` 回退）、`SharedTankbusterComponent`、`Cleave`/`CleaveComponent`、`Protean`、`WildChargeComponent`
  - 运动学/控场：`Knockback`/`KnockbackComponent`（`SplitLeftRight`/`StopAtWall`/`StopAfterWall`）、`ForcedMarch`/`ForcedMarchComponent`（`StopAtWall`/`StopAfterWall`）、`Gaze`（`ActionId`/`SourceEntityId`、超时清理）、`StayMoveComponent`、`ThinIceComponent`（`StopAtWall` 射线钳制）、`MisdirectionComponent`
  - 连线/塔/序列：`Towers`/`TowerComponent`、`Chains`、`TetherComponent`（默认 `relativeBreakDeltaYalms=0f`、`DurationSec=15f`、`Max(breakDist, initial+delta)`、重连重置、`OnUntethered`、跳死搭档）、`TankSwap`、`ExaflareComponent`/`ConcentricAoeComponent`/`RotatingAoeComponent`/`ChasingAoeComponent`/`TwisterComponent`（`SubmitFutureHazard` 发前瞻波）
  - 提示/转火：`AddsPriorityComponent`、`InvincibleStatusComponent`、`DirectionalParryComponent`、`CombatHintsComponent`
- `Declarative/` — `DutyManifest`、`DutyDataCatalog`（急切加载 `manifest.json`/`duties.json` 与 `overworld.json`，懒加载攻略/标点）、`DutyMetadataModels`/`DutyStrategyModels`/`DutyWaymarkModels`、`MechanicsJsonContext`。
- `Ecs/` — 零 GC SOA `MechWorld`（+ `.Components`/`.Queries`）、`EntityHandle`、`DutyEcsBlueprint`/`DutyEcsBuilder`/`EcsEncounterModule`/`IEcsEncounterScript`/`IDutyRuleTransformer`（`SSEC006` 无状态）、`DutyTargetRuleModels`、S1–S8 管线（`MechIngestionSystems`/`MechResolutionSystems`/`MechEmissionSystems`/`MechPipeline`）。
- `Cooperative/` — `AllyKinematicsTracker`、`CooperativeHazardResolver`、`KnockbackArbitrator`/`KnockbackArbitrationPlan`、`KnockbackPreImage`、`PartyPositionResolver`、`DisplacementAttributionTracker`（受理后预期；仅实测匹配且安全落点才确认/重锚；未落地、回执先于坐标、击退重叠、队友换位、跨坑、落点越界/坑内、拒绝/超时/取消/换代/过期均不重锚，过期只清空间预期）。
- `Choreography/` — `CombinatorialSlotSolver`（`MaxStages=8`）、栈上匈牙利算法。
- `Async/` — `AsyncTacticalComputeHost`（单后台线程 `AEAS0010` 豁免）、`TacticalComputeModels`（+ `TacticalInputSlot`/`CommittedTrajectoryPlan`）、`TacticalSnapshotChannel`、`LatencyBudgetModel`、`SyncRealtimeGuard`（150/151ms 保鲜）、`EffectiveFacingConstraints`（`FacingConstraintSnapshot`：多眼/反向/非眼同向/薄冰/强制移动/显式锁向/格挡/全局禁向保留原因与时窗；同观测宽窄弧去重；交集无解 `NoSafeArc`，不把兜底翻转当安全）。
- `Solver/` & `Planner/` — `CoarseSippPlanner`、`AnalyticRefiner`、`MultiWaveLookahead`、`MobilityEdgePlanner`、`HybridAvoidanceSolver`（+ `.Hysteresis`/`.CorePass`/`.MultiBranch`/`.ShelterAndMobility`）、`TacticalPipelineKernel`、`TacticalTransitionPlanner`、`MotionConstraintBudget`（`MotionConstraint*`、`MotionCastBlockReason`）。
- `Simulation/` — `ClientPositionPacketQuantizer`、`DeterministicDelayedTacticalExecutor`。

## 求解与协同关键不变量

- **动态地面与寻路**：`DynamicFloorGrid` 滚动锚点钳制玩家邻域、场外有界 BFS；`SetCellState`/`SetBarrierBetween` 变更递增 `TopologyVersion`，`TopologyHash` 纳 `_connectivityUnbounded`，`_openUnknownReachable` 限深 `MaxOpenUnknownDepth=4` 禁 8 邻阻断绕行；无界 `GroundTarget` Blink 用 `ContainsConfirmedLandingFloor`。
- **硬软目标与迟滞**：仅 `IsMandatory==true` 的 `GoalSpec` 入 `HardConstraintBuffer`；软目标仅入 `SpatialValueZoneSet`（`SoftDrift`），禁污染 `EarliestDeadlineSec` 或触发 `isSurvivalMandatory`。
- **延迟快照与 SRD**：瞬时 AoE 用 `StartSec=Max(nowSec, endSec-0.35f)`，持续障碍用 `nowSec`。`CooperativeHazardResolver` 仅对坦克圆形死刑、`multiAllySimultaneous` 与无归属立即升格 `DeterministicStatic`；定向坦克 `Cone`/`Rect`/`DonutSector` 保持 `AllyOwnedDynamic` + `ownerEntityId` 走 SRD（`predictedClear` 穿心保 `TrustOwner`）。`BaitAwayComponent` 按 `IsTankBuster && Circle` 分流。
- **炮台与位移**：分离 `TimeUntilMandatoryMoveSec` 与 `EarliestThreatSec`，`SubmitFutureHazard` 控 `MaxCastTimeMs`；`MobilityEdgePlanner` 须硬边距威胁才启 `isSurvivalMandatory`，落点视界对齐 `MobilityFsmSystem`（非生存或 `AnchorReturn` 用 `L0HorizonSafeSec`，生存非 `AnchorReturn` 用 `Max(0.8f, L0MinDwellSec)`），`SlideDash` 传 `allowDelayedSnapshotEscape:true`。
- `BlinkBarrier.IsPathClear` 按 0.08s 瞬移行程检查 `HazardPrimitive.BlinkBarrier`，空窗默认放行，屏障时间窗不叠加 `SnapshotCushionSec`。`MultiWaveLookahead.LoadFutureHazards` 对定向危险去重时比较朝向。
- **运动约束与 R2**：`MotionConstraintBudget` 同源统一纯驻留/净余量/起手/滑步/锁与引导；仅 `NextCastSlidecastEligible` 下一发硬读条享滑步信用，位置锁/引导/旧字段无信用；100/101ms 起手边界、净余量只扣一次且不因信用放宽；未知/无解/不可达/逃生/硬危险回退保守；旧 `TimeUntilMandatoryMoveSec`/`MaxCastTimeMs` 不放宽。
- **近战身位与异步边沿**：`CombatValueField.CreateMelee` 仅 `trueNorthSuppressed` 归零身位权重；平稳帧按 3° 保持 + 7.5° 内缩驱动贴缝微步与 `Slot[1]` 预站位，`SyncRealtimeGuard.AdoptSyncPlan` 防跳变，`TacticalInputSlot.ComputePreemptionEdgeHash` 纳身位、15° 量化 `TargetFacingRad` 与 `MobilityOptions`（顺序无关，忽略 `TargetAlly` 抖动）。
- `MobilityEdgeOption.PreferMeleeUptime` 要求常规队友位移的实际落点可近战、短步程须净挽回 GCD，攻击范围内的跑动不计为输出损失，且可选队友位移不压制生存疾跑；`SyncRealtimeGuard.ComputeTrackingDeviation` 限制超前垂距放行上限 `MaxForwardLeadLineRelaxYalms=1.40y` 以确保沿线落地即刻松手。生存必选位移优先保命。
- **随机视界（B12）**：`StochasticSummary.HorizonMs` 取活跃/有效/未过滤分支 `[0, ResolveInSec]` 交集，未知/无参与者→0（`Floor(sec*1000)` 钳 `int.MaxValue`）；经 `SolverResult`/`CommittedTrajectoryPlan`/`TacticalPipelineKernel`/`MechanicsSolveDispatcher`/`MechanicsSolverHintsAdapter` 写入 `CasterMobilityHints.StochasticWindowHorizonMs`；外部+求解器取 `min`，任一未知→0。

## 约束与验证

- 生产热路径保持零堆分配；不得引入 Dalamud、Roslyn、全局共享黑板或 `SetPos`。
- `data/packs/_official/duties/` 的 JSON 字段名/枚举编码须与 `MechanicsJsonContext` 严格同步。

```powershell
dotnet build src/AEAssist4.Mechanics -c Debug -p:Platform=x64
dotnet Output/Tools/CombatReplay/AEAssist4.CombatReplay.dll four-axis-bench
```
