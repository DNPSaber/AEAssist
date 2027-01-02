# AEAssist4.Mechanics — 通用机制避险与 C# 组件库纯库

独立纯计算库（`net10.0`/`x64`，命名空间 `AEAssist4.Mechanics`）：零 Dalamud/Roslyn/Core 依赖，仅引 `Contracts`、`Jobs`、`Analyzers`。本目录无直属 `.cs` 文件。副本机制用纯 C# `EcsEncounterModule`/`EncounterModule`/`MultiBossEncounterScript`、`DutyEcsBuilder` 与零分配组件库表达。

## 直属子目录

- `Abstractions/` — `IComputeClock`/`StopwatchComputeClock`（`AEAS0008`）、`IMechanicSink`（`RegisterOwnedActionId`/`RegisterOwnedHeadmarkerId`/`SubmitFutureHazard`/`SubmitLineOfSightShelter`/`SubmitForbiddenFacingArc`）、`IEncounterScript`、`IMechanicLogger`、`PartyBitMask`、`MechanicsMath`。
- `Payloads/` — `HazardSpecs`（`Polygon`/`TargetPartyMask`/`ArenaCutoutBuffer16`）、`LineOfSightShelterSpec`、`ChoreographySpecs`、`KinematicsAndHintSpecs`（`SafeWallSegmentBuffer8`/`StopAtWall`/`StopAfterWall`/`IsSplitLeftRight`/`Forbidden`/`HealCheck`）、`TraversalAndStateSpecs`（`AffordanceSpec.ForceExecute`）。
- `Geometry/` — `PolygonGeometry`、`ArenaBounds`（多洞 `Composite`）、`ArenaTopologyResolver`、`ComplexPolygonArena`、`HazardTemporalEvaluator`、`CombatValueField`（±135° 贴缝角点、7.5° 内缩 + 3° 保持迟滞、±10° 角点迟滞、`Slot[1]` 软预站位，仅 `TrueNorthSuppressed` 抑制走位）、`MeleePositionalFeasibilityEvaluator`（8 步/挂墙/12s 前瞻/0.65s 驻留，`MeleeFacingForecast` 按命中时刻取读条期间已观测到的本体朝向）、`HardConstraintBuffer`、`MobilityEdgeModels`/`MobilityTransitModel`（统一位移耗时）、`HazardPrimitive`（`Polygon`/`LineOfSight`/`PreImageArena`，内联 `ActionId`/`SourceKind`/`KnockbackDependent`）、`HazardSegmentGeometry`、`HazardSweep`、`GoalSpec`、`RollingWalkablePatch`、`DynamicFloorGrid`（60y×60y BFS）、`OmenGeometryParser`、`SolverWorkspace`。
- `Runtime/` — `ActiveCastBuffer`、`EncounterRunState`、`EncounterWorldView`、`EncounterWorldTracker`（`MaxStatuses=512`、32 槽连线回填表）、`EncounterComponent`、`EncounterModule`（`IsEncounterComplete`、16 槽 ArenaModifier）、`MultiBossEncounterScript`（`_completedStageMask`、`_lastFrameInCombatUnknown`、按阶段缓存 `TriggerBounds.ToArenaBounds()`）、`RuntimeDeathwallLearner`（`TargetsLocalPlayer`、`isUnboundedCornerHit`、阶段重置）、`EncounterStateMachine`。
- `Components/` — 零分配组件库：基础/场地（`SimpleAoe`/`LineOfSightAoe`/`ArenaObstacleTracker`/`TileGridMapEffect`/`Voidzone*`/`MovingOrbComponent`）；分散/分摊（`SpreadFromCast`/`SpreadFromIcon`/`StackWithCast`/`StackWithIcon`/`StackTogether`/`StrictStackSpread`/`LineStack`/`BaitAway`/`SharedTankbuster`/`Cleave*`/`Protean`/`WildCharge`）；运动/控场（`Knockback*`/`KnockbackComponentBase`/`ForcedMarch*`/`Gaze`/`StayMove`/`ThinIce`/`Misdirection`）；连线/塔/序列（`Towers*`/`Chains`/`Tether`/`TankSwap`/`Exaflare`/`ConcentricAoe`/`RotatingAoe`/`ChasingAoe`/`Twister`）；提示/转火（`AddsPriority`/`InvincibleStatus`/`DirectionalParry`/`CombatHints`）。
- `Declarative/` — `DutyManifest`、`DutyDataCatalog`（以包根急切加载 `global/duties/{manifest,metadata}.json` 与 `global/overworld/overworld.json`，懒加载 `duties/<dutyKey>/{strategies,waymarks}.json`）、`DutyMetadataModels`/`DutyStrategyModels`/`DutyWaymarkModels`、`MechanicsJsonContext`。
- `Ecs/` — 零 GC SOA `MechWorld`、`EntityHandle`、`DutyEcsBlueprint`/`DutyEcsBuilder`/`EcsEncounterModule`/`IEcsEncounterScript`/`IDutyRuleTransformer`（`SSEC006` 无状态）、`DutyTargetRuleModels`、S1–S8 管线（`MechIngestion`/`Resolution`/`Emission`/`MechPipeline`）。
- `Hunts/` — 内置野外狩猎模块 `HuntEncounterModule`（按资料片拆分为 `Stormblood`/`Shadowbringers`/`Endwalker`/`Dawntrail` 局部文件）。
- `Cooperative/` — `AllyKinematicsTracker`、`CooperativeHazardResolver`、`KnockbackArbitrator`/`KnockbackPreImage`、`PostCastKnockbackHoldTracker`、`PartyPositionResolver`、`DisplacementAttributionTracker`（受理后预期；仅回执确认且实测匹配的安全落点允许重锚。`SyncRealtimeGuard.TryReanchorAfterDisplacement` 复核位置与可行走性后使旧规划失效）。
- `Choreography/` — `CombinatorialSlotSolver`（`MaxStages=8`）、栈上匈牙利算法。
- `Async/` — `AsyncTacticalComputeHost`（单后台线程 `AEAS0010` 豁免）、`TacticalComputeModels`/`TacticalInputSlot`/`CommittedTrajectoryPlan`、`TacticalSnapshotChannel`、`LatencyBudgetModel`、`SyncRealtimeGuard`（150/151ms 保鲜）、`EffectiveFacingConstraints`（保留原因/时窗、宽窄弧去重、交集无解 `NoSafeArc`）。
- `Solver/` & `Planner/` — `CoarseSippPlanner`（保留可通行窄缝，禁斜穿箱角，按 `ClampWalkable` 后的落点检查危险与约束并评分）、`AnalyticRefiner`、`SegmentTraversalPolicy`、`TurretRegimeEvaluator`、`SolverTuningProfile`、`MultiWaveLookahead`、`MobilityEdgePlanner`、`HybridAvoidanceSolver`、`TacticalPipelineKernel`、`TacticalTransitionPlanner`、`MotionConstraintBudget`。
- `Simulation/` — `ClientPositionPacketQuantizer`、`DeterministicDelayedTacticalExecutor`。

## 求解与协同关键不变量

- **动态地面与寻路**：`DynamicFloorGrid` 滚动锚点钳制玩家邻域、场外有界 BFS；变更递增 `TopologyVersion`，`TopologyHash` 纳 `_connectivityUnbounded`，`_openUnknownReachable` 限深 4 禁 8 邻；无界 `GroundTarget` Blink 用 `ContainsConfirmedLandingFloor`。
- **硬软目标与迟滞**：仅 `IsMandatory==true` 的 `GoalSpec` 入 `HardConstraintBuffer`；软目标仅入 `SpatialValueZoneSet`（`SoftDrift`），不进入 `EarliestDeadlineSec`/`isSurvivalMandatory`。
- **延迟快照与 SRD**：瞬时 AoE `StartSec=Max(nowSec,endSec-0.35f)`，持续障碍 `nowSec`。`CooperativeHazardResolver` 仅坦克圆形死刑、进入 `MultiAllyImmediateLeadSec`（默认 `5.0s`）前置窗内的 `multiAllySimultaneous`、无归属立即升格 `DeterministicStatic`；定向坦克 `Cone`/`Rect`/`DonutSector` 保持 `AllyOwnedDynamic`+`ownerEntityId` 走 SRD。`BaitAwayComponent` 按 `IsTankBuster && Circle` 分流。
- **常驻规避原语（`IsContinuousAvoidance`）**：仅无离散快照的常驻追踪规避危险（如 `Cleave` 非读条常驻分支）显式 opt-in；其 `StartSec` 仍须为 `nowSec` 以持续参与路径段/SIPP/Wave 0/护栏避障，`EvaluateHorizonMinSdf` 对其只计 `minSdf` 不计离散快照 `earliestThreatSec`，`BuildResult` 在 L0/L2 已求得单调脱出路径且无并发紧迫离散死线（`!hasUrgentDiscreteDeadline`：`slackSec >= 0`、不需疾跑、读条可等且不越已学致死墙）时走 `PlannedInstant` 立即撤离（不 `TurretHold`、不 `Unavoidable`、不 `survival` 疾跑）；存在并发紧迫离散死线时保留正常 `EmergencyBreak`/`MustInterruptCast` 与 `WantSprint`/`SprintRequired`。普通 `Voidzone` 与读条 AoE 保持默认 `false`。
- **炮台与位移**：分离 `TimeUntilMandatoryMoveSec` 与 `EarliestThreatSec`，`SubmitFutureHazard` 控 `MaxCastTimeMs`；`MobilityEdgePlanner` 须硬边距威胁才启 `isSurvivalMandatory`，落点视界对齐 `MobilityFsmSystem`（非生存或 `AnchorReturn` 用 `L0HorizonSafeSec`，其余 `Max(0.8f,L0MinDwellSec)`），`SlideDash` 传 `allowDelayedSnapshotEscape:true`。`BlinkBarrier.IsPathClear` 按 0.08s 行程检 `HazardPrimitive.BlinkBarrier`（不叠 `SnapshotCushionSec`）。`MultiWaveLookahead` 定向危险去重比朝向。
- **普通分摊位移**：仅单圈全队分摊组件标记 `IsPartyStack`，不从 `SoakDisk` 推断。可选位移的 `StackTargetId` 标识点名者，变更时重算，保留步行与生存冲刺。
- **运动约束**：`MotionConstraintBudget` 同源统一纯驻留/净余量/起手/滑步/锁与引导；仅 `NextCastSlidecastEligible` 享滑步信用，位置锁/引导无信用；100/101ms 起手边界、净余量只扣一次且不因信用放宽；未知/无解/不可达/逃生/硬危险回退保守。
- **近战身位与异步边沿**：`CombatValueField.CreateMelee` 仅 `trueNorthSuppressed` 归零身位权重；平稳帧 3° 保持 + 7.5° 内缩驱动贴缝与 `Slot[1]`，`SyncRealtimeGuard.AdoptSyncPlan` 防跳变，`ComputePreemptionEdgeHash` 纳身位、15° 量化 `TargetFacingRad` 与 `MobilityOptions`（忽略 `TargetAlly` 抖动）。`PreferMeleeUptime` 要求落点可近战、短步净挽回 GCD、攻距内跑动不计损失、可选队友位移不压生存冲刺；`ComputeTrackingDeviation` 限制 `MaxForwardLeadLineRelaxYalms=1.40y`。
- **随机视界**：`StochasticSummary.HorizonMs` 取有效分支 `[0,ResolveInSec]` 交集（未知→0，`Floor(sec*1000)` 钳 `int.MaxValue`），经求解链写 `CasterMobilityHints.StochasticWindowHorizonMs`；外部+求解器取 `min`，任一未知→0。

## 约束与验证

- 生产热路径零堆分配；禁 Dalamud/Roslyn/全局黑板/`SetPos`；`data/packs/_official/` JSON 字段须与 `MechanicsJsonContext` 同步。

```powershell
dotnet build src/AEAssist4.Mechanics -c Release -p:Platform=x64
dotnet Output/Tools/CombatReplay/AEAssist4.CombatReplay.dll four-axis-bench
```
