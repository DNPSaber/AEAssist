# 机制避险、副本流程与统一运动架构

本文档记录 AEAssist4 重构后的真实代码架构、运行期边界与当前 `data/duties/` 覆盖现状。全部数字均与仓库内现行资产逐项核对，不作未核实承诺。

## 1. 三层分离架构

重构彻底废除了原预编译 14 分区剧本包、C# 代码生成四人本流程与宿主全局共享黑板，收敛为职责正交的三层：

1. **通用纯库层（零 Dalamud / 零 Roslyn / 零 Core 依赖）**
   - `src/AEAssist4.Mechanics/`：纯 C# 声明式 ECS 蓝图与运行库（`DutyEcsBlueprint` / `DutyEcsBuilder` / `EcsEncounterModule` / `IEcsEncounterScript` / `IDutyRuleTransformer`、`SetArenaModifier`/`ClearArenaModifier`、固定 S1–S8 `MechPipeline`、`DutyDataCatalog`）、几何与多边形计算、组合槽位求解器（`CombinatorialSlotSolver`，`MaxStages=8` 分阶段隔离）、多阶段轨迹内核（`TacticalPipelineKernel`，含 Stage +1/+2 `AppendFutureLookaheadStages` 前瞻段与 `TacticalTransitionPlanner` 3-hop 宏观转场规划）、惰性单后台求解宿主（`AsyncTacticalComputeHost`，P0 边沿哈希抢占防活锁，`TacticalInputSlot.HasResolvedBranch` / `IMechanicSink.SetBranchState(activeBranchMask, hasResolvedBranch, resolvedBranchId)` 显式区分已锁分支 0 与未锁）、延迟与量化仿真组件（`DeterministicDelayedTacticalExecutor` / `ClientPositionPacketQuantizer`）。
   - `src/AEAssist4.DutyFlow/`：单一纯数据驱动流程状态机（`DutyFlowEngine`）、不可变场地边界模型（`DutyFlowArenaBounds`）、外层进退本状态机（`DutyCycleOrchestrator`）、战备确认状态机（`PrepAndRecoveryPlanner`）、三段式防卡死看门狗（`StuckWatchdog`）与静态校验器（`DutyFlowValidator`）。
   - `src/AEAssist4.Scripting/`：统一 Roslyn 隔离编译与安全扫描底座（`RoslynScriptCompiler` + 严格 O(1) 无锁内存负缓存 + `ScriptSafetyScanner` SemanticModel 白名单 + `CollectibleScriptLoadContext` 拒绝解析 Core），同时保留时间轴 `scripts[]` 编译与确定性计划提取能力。
2. **薄宿主惰性模块层（`src/AEAssist4/Modules/`）**
   - `Modules/Movement/`（命名空间 `AEAssist4.Movement`，11 个文件）：`MovementService`（`UpdatePriorities.MovementArbitration = 11`）、`MovementArbiter`、`MacroNavexController`、`RollingPatchSampler`、`MovementOwner`、`MovementOwnerLabels`、`CombatPositioningContracts`、`CombatPositioningController`、`MovementModuleStartup` 等。避险与副本流程分别经 `IMicroMovementSource` / `IMacroMovementSource` 声明意图，仅通过 Navex `Plan.Create` → 轮询 `Plan.GetInfo` → 拷出路点 → `Plan.Release` 获取路径点，全部物理移动 100% 由宿主经 `IMemApiMovement`（原生 `RMIWalk`）本地执行；同一目标不重复算路，失败后按 1 秒间隔重试。优先级固定为 `UserManual > Mechanics(微观) > DutyFlow(宏观)`；主动抢占同帧显式通知 `MacroNavexController.NotifyArbitrationPreempted()` 并释放挂起计划（无需等待握手）。`MovementArbiter` 暴露 `LastDecision`、`LastLockReason` 与 `ReleaseMicroOwnership()`（仅释放 `MicroSolver`，不扰动手动或宏观寻路）。
   - `Modules/Mechanics/`（命名空间 `AEAssist4.Mechanics`，18 个文件）：`MechanicsCoordinator`、`MechanicsSolveDispatcher`、`MechanicsActuationCoordinator`、`EncounterHost`、`EncounterScriptCompiler`、`EncounterMechanicSink`、`BossArenaGate`、`AutoHazardSensor`、`CompositeWorldHintsProvider`、`MechanicsWorldHintsChannel`、`MechanicsSolverHintsAdapter`、`MechanicsUnplannedHitTracker`、`RadarRenderSnapshot`、`MechanicsRadarOverlayRenderer`、`MechanicsSceneGuideOverlayRenderer`、`MechanicsDebugStateProvider`、`MechanicsModule`、`MechanicsModuleStartup`（`ModuleOrder.Mechanics = 185`）。
   - `Modules/DutyFlow/`（命名空间 `AEAssist4.DutyFlow`，14 个文件）：`DutyFlowService`（`UpdatePriorities.DutyFlowFrameUpdate = 10`）、`DutyFlowWorldSensor`、`DutyFlowWorldState`、`DutyFlowPortAdapters`、`DutyFlowScriptHost`、`DutyFlowTraceBuffer`、`DutyFlowRecorder`、`DutyFlowStudioLauncher`、`DutyFlowUiLabels`、`DutyFlowOverlayRenderer`、`DutyFlowWaypointOverlayRenderer`、`DutyFlowDebugStateProvider`、`DutyFlowModule`、`DutyFlowModuleStartup`（`ModuleOrder.DutyFlow = 190`）。
3. **非编译纯数据层（`data/duties/`）**
   - 不参与任何 `.csproj` 编译；按副本拆分元数据、高难多攻略预设 JSON、标点预设 JSON、3D 流程 JSON 与全量 180 组纯 C# `IEncounterScript` / `IDutyFlowScript` 非编译脚本（无 JSON 机制规则表）。

## 2. 关键运行期边界与不变量

- **四开关解耦与彻底惰性**：`MechanicsSettings` 包含四个主开关：`Enabled`（默认 `false`）、`ControlMovement`（允许控制移动，默认 `false`）、`Radar.Enabled`（2D 雷达，默认 `false`）、`Radar.ShowWorld3DOverlay`（3D 场景辅助线，默认 `true`），以及 `Debug` 四个默认全 `false` 的可选调试图层（`ShowSippPath`、`ShowHazardLabels`、`ShowSlotAnchors`、`ShowCorridorCells`）。有效激活不变量为 `IsEffectivelyActive = Enabled ? (ControlMovement || Radar.Enabled || Radar.ShowWorld3DOverlay) : Radar.Enabled`；为 `false` 时不启动 `AsyncTacticalComputeHost` 后台线程、不读盘解析 `data/duties/`、不分配 `SolverWorkspace`，关闭时停止线程并卸载可回收脚本 ALC。仅 `Enabled && ControlMovement` 且满足强控门限（`NeedsMove`、未满足强制 Goal、未免疫击退预站位或 `LockedFacingRad`）时才向仲裁器发送 `HasActiveHazard: true` 接管移动；纯视觉辅助模式下照常解算安全点与 2D/3D 引导，但始终发 `MicroMovementRequest.None` 并停用 `WorldHintsChannel`，在 `ControlMovement` 关闭边沿调用 `MovementArbiter.ReleaseMicroOwnership()`，避免锁读条或饿死 `DutyFlow`。`DutyFlow` 未启用时同样零 JSON 读取与实体扫描。
- **战斗自动贴近归属机制避险模块**：`MechanicsSettings.AutoApproachTargetInCombat`（默认 `true`）由 `CombatObjectiveBuilder` 直接驱动，不再依赖 `DutyFlow.Enabled`。在平面首领场地内，或未启用 `DutyFlow` 的任意战斗中，只要无活跃危险、无硬约束、非读条/静止/背对且不在 `PreferStay` 窗口内，超出射程的目标会自动走入攻击环并带死区余量停步（抵达后立即释放接管）；启用 `DutyFlow` 时的 3D 走廊小怪拉怪仍由 `CorridorNavexRouter` 负责。任何手动 WASD 移动（`ManualOverride` / `ManualHysteresis`）都会立即抢占步行、冲刺与位移技能调度。
- **双层阶段编排与反应式避险协同**：`MechanicsSettings.EnableTimelineChoreography`（默认 `true`）启用 `PhaseChoreographyPlanner` + `HybridAvoidanceSolver` 双层架构。`EncounterHost` 将 `bundle.Waymarks` 随 `strategies` 一并烘焙进零分配 `DutyStrategyRuntime`；`CombatObjectiveBuilder` 结合 `CombatTimelineService.PhaseState`、战斗计时、本地职能位（缺失时按有效职能确定性映射）与目标位姿评估编排提示：`SoftDrift` 将软预站位引力场注入 `CombatValueField`（严格服从攻击环与读条滑步窗，不触发冲刺与危局标志），到达动态不可逆点（PONR）升级为 `HardCommit` 注入硬目标，多分支提示在无动态分支时经 S2 Minimax 前瞻求解，且遇到运行时动态槽位、硬目标或危险时主动交权。同时 `ITimelineTurretGuidanceChannel` 的 `TryGetHoldPolicy` / `TryGetPrePosition` 已对全部 23 职业开放（`TryGetPreferredAmAllies` 仍限炮台读条职业）。**位移租约桥接**：`IMobilityLeaseChannel`（宿主实现 `MobilityLeaseChannel`）统一仲裁 ACR 侧（`AcrMobilityLeasePublisher` 经 `ICallbackContext.PublishMobilityLease` / `ClearMobilityLease` 发布）与时间轴脚本侧（`ITimelineJobContext.GrantMobilityLease` / `RevokeMobilityLease`）的位移租约（`Revoke` 优先于 `Grant`、高优先级胜出、同优先级偏向时间轴、过期自动失效），供 `MechanicsCoordinator` 每帧消费，且保留手动覆盖优先。
- **异步求解管线接线**：`MechanicsSolveDispatcher` 在 `AsyncSolverEnabled == false` 时同步调用 `_solver.Solve`（`SyncDirect`）；为 `true` 时正式经 `AsyncTacticalComputeHost`（`BeginSubmit` / `CommitSubmit` / `TryConsumeLatestPlan` / `TryGetActivePlan`）零分配提交与消费 `CommittedTrajectoryPlan`（危险拓扑边沿或玩家在危险内按 `P0Critical` 提交，否则 `P2Periodic`）。无危险无强制 Goal 时直接返回 `L0Stay`；首帧未产出或 `SyncRealtimeGuard` 熔断超预算时回退同步 `_solver.Solve` 保底（`AsyncBootstrapFallback`，熔断边沿写 `trust.guard.fallback`）。
- **可视化引导与三端调试**：`RadarRenderSnapshot` 采用双缓冲零分配定长结构（含航点、击退矢量、槽位锚点与走廊粗格）；`MechanicsRadarOverlayRenderer` 完整绘制 `Donut`/`Cone`/`DonutSector`/`Rect`/`Cross`/`Capsule`/`Polygon` 真实几何与可选调试图层；`MechanicsSceneGuideOverlayRenderer` 在 `Enabled && Radar.ShowWorld3DOverlay` 下通过 `IMemApiWorldProjection` 在背景层绘制未来前瞻航段（`DrawFutureLookaheadSegments`）、Stage 0 行走路径/转场引导/目标环与击退箭头（不绘制 3D 场地边界与危险形状）。`DutyFlow` 与 `Mechanics` 均提供界面折叠调试面板、可选浮层（`DutyFlowSettings.ShowInDutyOverlay` 默认 `false`）与只读 Debug RPC section（`"duty-flow"`、`"mechanics"`）。
- **同一份世界状态**：`MechanicsCoordinator` 与 `DutyFlowWorldSensor` 都实现 `ICombatFrameConsumer`，由 `CombatRoutineService` 每帧分发同一份 `CombatFrame`（含 NPC 队友与敌人）；消费方不得自行重扫或另判副本状态。门、钥匙等物件不在帧内，仍经 `IMemApiWorldInteraction` 读取。
- **首领场地边界只在首领战内生效**：`BossArenaGate` 要求本场战斗已与首领交战，且玩家在该场地内，采用非对称迟滞边界（进入收紧、离开外放容许越出余量，防止贴边抖动与过早退界）；赶路、清小怪或在其他房间时按无边界处理，雷达也不画场地。首领转阶段暂时消失时保持生效，脱战后清除。
- **副本流程控制、默认编队与热重载**：重启后不自动恢复，默认只跑 1 次。编队默认 `DutyRosterStrategy.GameDefault = 3`（不提供 NPC 选择 UI，沿用游戏编队；`MemApiDutyControl.ApplyPreferredTrustMembers` 已修复越界并按成员计数安全填充）。支持入口方式（剧情辅助器 / 亲信战友 / 常规任务搜索器）与目标副本选择（`DutySelectionMode.AutoByLevel` 默认 / `SpecificDuty`），`TrySelectDutyForLevel` 强制校验 `SupportsEntryMode` 不匹配立即报错。`DutyFlowService` 提供 `PauseCycle()`（平移相对起始时间戳并重置看门狗、发 `MacroMovementRequest.None`，不清 `_catalog`、不调 `_arbiter.Reset`）、`ResumeCycle()`、`AbortCycle()`（排本中取消排本；副本内原地停止不退本并保留 `DutyFlowTraceBuffer` 64 条环形记录）、`ReloadAndResume(DutyFlowResumeMode, int)`（支持 `ByOriginalNodeId`、`NearestValidNode`［跟踪当场已击败首领与 `|ΔY| <= 5y`］、`ManualNodeIndex` 及副本内原地接管）；`DutyFlowCatalog.TryReloadAtomic` 先在临时表解析校验，失败保留上一合法版本。聊天命令同步接通 `/ae trust pause`、`/ae trust resume`、`/ae trust reload` 与 `/ae trust step <index>`。
- **游戏内实采录制器（`DutyFlowRecorder`）**：默认关闭零开销；开启后按水平位移 `>= 42y` 或 `|ΔY| >= 3y` 自动采样 3D 路点，记录交互过的 `EventObject`（含 `DataId` 与 `YesNo`）、单帧瞬移/跨区与首领生命周期，支持手动打标（路点/交互/首领/捷径）与一键经 `DutyFlowValidator.Validate` 校验后原子落盘 `<flowsDir>/<territoryId>.flow.json` 并触发原子热重载；同时可导出原始录制（`<territoryId>.recording.json`），供离线工具重新生成流程。
- **合法移动（`MemApiMovement`）**：手动输入优先。被强制移动、失去意识、死亡或本人状态带有 `LockMovement` / `LockControl` 时，仲裁器停止自动步行、转向和跳跃，记录 `GameControl`。仅有 `LockActions` 时仍可走路。框架线程每次发出移动请求时经 `IGameConfig` 读取活动控制档的 `UiControlOption.MoveMode`。标准模式（0）按角色实时朝向投影，传统模式（1）按相机水平轴投影。读取失败或模式未知时清除自动方向并保留游戏输入。`RMIWalk` 每次写入投影方向前都须通过两项原生输入检查，许可缺失时同样清除自动方向并保留游戏输入。移动本身不调用 `SetFacing`，凝视、强移及回返预锁向仍单独使用该接口。**零 WASD 键位轮询、零 `/automove`、零 `SetPos` 瞬移**。
- **黑板归位**：已移除全局共享黑板服务与契约。时间轴跨阶段黑板归位为 `TimelineInterpreter` 专属的单局 `TimelineBlackboard`（随 `RunGeneration` 原子清空，写 `enc.bb.write` / `enc.bb.reset`）；`EncounterHost` 拥有单局私有 `EncounterRunState`（切图/团灭/会话切换原子复位并解除熔断）。
- **安全脚本隔离**：非编译扩展脚本通过 `RoslynScriptCompiler` + `ScriptSafetyPolicy.CreateTrustEcsPolicy()` 在 Emit 前基于 Roslyn `SemanticModel` 执行白名单检查（穿透 `using` 别名与 `global::`，阻断 `unsafe`/`dynamic`/`extern`/`SetPos`/`System.IO` 等，并以 `SSEC006` 强制 `IDutyRuleTransformer` 为无状态 `public sealed class`），失败结果立即进入内存负缓存，杜绝 60fps 主线程重复编译；后台预热按请求代号序列化防切本竞态。
- **动态物理地面层与地砖组件**：物理探测由 `MemApiCollision` 调用 `BGCollisionModule.RaycastMaterialFilter`（材质过滤 `(material & 0x2800) == 0x2000`，即 `CharacterSolidMaterialMask = 0x2800` / `CharacterSolidMaterialValue = 0x2000`，命中实体 bit 13 并排除 bit 11 `0x0800` 水面/液体，地面与墙体探测共用该条件），命中法线直接由三角面三顶点叉积推导，不信任可能归零的原生法线字段。`EncounterPerceptionPipeline` 接入 `DynamicFloorSampler`（预算制调用 `IMemApiCollision`，每帧上限 `180` 射线 / `350us`，稳态 `0` 射线；有限场地按超界尺幅自动钳制滚动锚点覆盖玩家邻域，先做垂向寻地校准高程，场外起始时按有界距离注入 BFS 种子，无界场地 BFS 洪水填充防跳崖；收到 `MapEffect`/`LegacyMapEffect` 时立即重采样并预约 `+0.25s` 二次校验以兼容延迟碰撞开关，同时写出 `trust.terrain.diff`）与 `DynamicFloorGrid`（60y×60y、1.25y 格宽、4-邻域 BFS 连通性与互逆空气墙掩码），同时对有限场地与无界场地注入 `WalkableDomain`；异步求解经 `TacticalInputSlot.FloorGrid` 透传拓扑快照；`ArenaPhysicsValidator` 在首领战且首轮扫描完成后 fail-loud 持续比对脚本边界与物理地面（`script_outside_but_floor_solid`、`script_walkable_but_floor_missing`、`script_cutout_but_floor_solid`），超阈值且过 `15s` 冷却后写入 `trust.arena_mismatch`；Debug RPC `mechanics.dynamicFloor` 同步暴露只读统计，`MechanicsRadarOverlayRenderer` 在 `ShowCorridorWalls` 开启时于 Layer 0 绘制阻断格。副本机制层提供通用 `TileGridMapEffectComponent`（最多 32 格地砖配置），供脚本按 `MapEffect` 驱动地砖塌陷/恢复。
- **感知去重、三桶归属与预期全屏识别**：`AutoHazardSensor` 按 `SourceOrdinal` 分轨去重，摄入阶段按 `ActionId` / `HeadmarkerId` / `TetherId` 三桶做逐 ID 归属抑制（脚本须连同预告/视觉读条 ID 一并注册，避免重复泛化原语），并直接过滤非小队与指向玩家自身的连线防止挤占槽位；`EncounterMechanicSink.KnownRaidwideActionIds` 缓存已声明 `CombatHintKind.Raidwide` 技能（含结算后 `2s` 缓冲），供 `MechanicsUnplannedHitTracker` 抑制预期全屏/衰减核心外承伤噪音，同时对命中活跃危险核内（`script_active_hit_inside` / `auto_active_hit_inside`）保持强告警防漏报；`DutyFlow` 全链路使用 64 位 `GameObjectId`，`SelectYesno` 无回调显式返回 `Failed`，修理/精炼须经真实前后状态确认。

### 2.1 求解、协同、脚本与炮台关键不变量

- **规划器与精化安全护栏**：`CoarseSippPlanner` 按场地跨度缩放栅格分辨率避免大场地采样过稀；`AnalyticRefiner` 执行跨坑/洞线段阻断校验与场地边缘内缩护栏，禁止精化将安全点推向坑边或跨越不可达深渊；`GoalSpec` 支持 `SoakCorridor` / `StayOutside` 与内拉迟滞，防止站在目标边缘高频进出抖动。
- **软目标与硬约束严格隔离**：`CombatObjectiveBuilder` 仅将 `GoalIsMandatory == true` 的强制目标送入 `HardConstraintBuffer`；非强制软目标（`GoalIsMandatory == false`，如后续月环预站位引力）只注入 `SpatialValueZoneSet`（`SoftDrift`）软偏好，且 `CanStayAtHardMargin` 与活跃危险下的 `L0Stay` 忽略 `SoftDrift`，禁止污染 `EarliestDeadlineSec` 或误触发 `MobilityEdgePlanner` 的 `isSurvivalMandatory` 强制位移。
- **延迟快照与 SRD 协同分流**：脚本与传感器发射瞬时判定 AoE 一律采用延迟快照起始窗 `StartSec = Max(nowSec, endSec - 0.35f)`，仅持续地面/不可穿行障碍使用 `StartSec == nowSec`，避免提前数秒错误封锁路线或拉断读条。`CooperativeHazardResolver` 仅对局部圆形坦克死刑（`ownerIsTank && HazardKind.Circle`）、多队友并发点名（`multiAllySimultaneous`）与归属缺失/非队友立即升格为 `DeterministicStatic`；Boss 发射的定向坦克扇形/直线死刑（`Cone`/`Rect`/`DonutSector`）须以 `HazardCertainty.AllyOwnedDynamic` + `ownerEntityId` 提交，由 SRD 三态机（`TrustOwner → AlertPrepare → FallbackEvade`）配合 `AllyKinematicsTracker` 放行坦克引导跑位（并在 `predictedClear == true` 穿越中心线期间保持 `TrustOwner`），避免 T+0 往错误方向抢跑再折返。`BaitAwayComponent` 同步按 `IsTankBuster && Shape == Circle` 分流。
- **炮台读条、疾跑与位移执行边界**：`TurretMode` 严格区分 `TimeUntilMandatoryMoveSec`（最晚必须动身余量）与 `EarliestThreatSec`（最早危险死线），`CombatObjectiveBuilder` 将 `CombatScheduler` 450ms 原生队列内待发硬读条零分配暴露入 `SolverPlayerState`，防止非紧急走位在读条落地前抢跑断条。`SprintReservationSystem` 的法系 `UptimeOptimization` 要求存在可攻击目标（`FrameQuery.HasAttackableTarget`）、排除 `SlidecastRatchet`、满足长距离与紧迫死线门限，并在 `MobilityFsm` 去重窗口、ACR 位移滑行与 `TrackingDeviationFallback` 期间抑制。`MobilityEdgePlanner` 要求真实硬边距威胁才允许 `isSurvivalMandatory`；非救命位移须满足步距与净省步距门限，多候选队友评估不奖励最远队友，且 `WorldHintsAndEdgeLogSystem` 落点安全校验覆盖完整活跃危险窗口；黑魔法师常规以太步（`155`）归属 ACR，宿主无显式位移租约时仅作 `IsSurvivalOnly` 保底。
- **近战双向身位协同、±135° 贴缝走位与全局真北规划**：六近战 ACR 通过 `MeleePositionalPlanPublisher` 向宿主叶通道 `IMeleePositionalPlanChannel`（`MeleePositionalPlanChannel`）每帧零分配发布 4 步不受射程截断的 `MeleePositionalPlan`（含 `AlternateSide` 与爆发拥堵标志；旧包仅写 `"melee.desired_positional"` 时由 `CombatRoutineService` 自动适配，并统一将有效身位投影回 `MeleePositionalSnapshotChannel`、浮层、IPC 与未启用原生移动时的 BMR 预设）。机制侧由 `MeleePositionalFeasibilityEvaluator` 零分配评估当前与下一身位时刻的安全扇区、挂墙 `ArenaWall` 几何不可达、硬约束与 8.5s 未来危险锁窗，产出 `RecommendedSide` 与 `BestCornerSign`；`CombatValueField.CreateMelee` 采用 `±135°` 贴缝角点（约 `±144.7°` 背 / `±125.3°` 侧、8° 安全内缩、±10° 左右角点迟滞、`Slot[1]` 软预站位）且仅在真北生效或已承诺交出时抑制走位（不因真北剩余充能数放弃走位），配合 `CombatObjectiveBuilder` 朝向抖动迟滞（`<15°/<150ms`）与平稳无危帧微步接管实现稳定贴缝。宿主 `GlobalTrueNorthPlanner` 综合实时可行性、4 步身位计划与时间轴引导通道 `ITimelinePositionalGuidanceChannel`（`TimelinePositionalGuidanceChannel`，接收脚本 `ReserveTrueNorth`/`PlanTrueNorthWindow`/`SetTrueNorthPolicy` 及 `.encounter.json` `positionalLocks[]`/事件 `positionalLock`），执行 2 层/45s 真北充能 EDF 预留、多余充能消耗、≥45s 停手复位、10s 多 GCD 威力打包、`HoldMechanicsWillArrive` 防走位与真北抢跑、`CanReorderSafely` 零真北安全重排及爆发拥堵 `EarlyWeaveNow`，经 `WorldHints.MeleePositional`（`MeleePositionalFeedback`）回传给近战 ACR（`MeleePositionalQuery`）与宿主兜底（`CombatScheduler` / `FrameworkActionDecision`）。
- **脚本编排与跨副本泛化**：预测型定时波次必须在真实 `OnCastStarted` 时重同步 `EndSec` 并在等待 `OnCastFinished` 期间下限保活（配合超时清理防卡死），同时通过 `IMechanicSink.SubmitFutureHazard` 发射第 `+1/+2` 波前瞻供 `MaxCastTimeMs` 避免起手必断硬读条；多塔/多分摊统一走 `IMechanicSink.SubmitSlotAssignment`（禁止在循环内重复调用覆盖式的 `SubmitGoal`）；多房间/多孤岛机制按当前房间提交精确边界与 `PlatformIslandSpec` / `AffordanceSpec`，禁止用跨虚空外接矩形触发 `trust.arena_mismatch`；全部 `HazardSpec` 显式填 `ActionId`；每类实机暴露的系统性模式须在 `data/duties/scripts/` 全仓检索泛化修复。

## 3. 当前 `data/duties/` 覆盖现状（实测基线）

下表反映仓库 `data/duties/` 的真实文件与校验结果（`AEAssist4.DutyDataGen validate --data data/duties` 报告 `Errors: 0`）：

| 资产类型 | 路径 | 当前数量与核实口径 |
|---|---|---|
| 单一真源索引 | `data/duties/manifest.json` | **180** 条 `entries`（已移除 `mechanicsFile`，**180/180** 条 `hasCustomScript: true`） |
| 副本元数据 | `data/duties/metadata/duties.json` | **180** 个副本（含国服客户端 `DawnContent` 全量 **76** 条有效条目：68 四人迷宫 + 8 讨伐战；修正 `d12aurum_vale` `172 -> 1331`、`d02shisui_of_the_violet_tides` `616 -> 1367`；0 碰撞、0 死引用） |
| 声明式机制 JSON | `data/duties/mechanics/` | **0** 份（旧版 131 份 `*.mechanics.json` 已全部删除，统一迁移至 C# `IEncounterScript`） |
| 高难多攻略 presets | `data/duties/strategies/*.strategies.json` | **13** 份（7 绝本：`ucob`/`uwu`/`tea`/`dsw2`/`top`/`fru`/`dmad` + `m9s`–`m12s` + `ex74`–`ex75`） |
| 标点 presets | `data/duties/waymarks/*.waymarks.json` | **13** 份，均已修正为真实 CFC `mapId`（`ucob=280`、`uwu=539`、`tea=694`、`dsw2=788`、`top=908`、`fru=1006`、`dmad=1094`、`m9s=1069`、`m10s=1071`、`m11s=1073`、`m12s=1075`、`ex74=1077`、`ex75=1116`） |
| 3D 流程 JSON | `data/duties/flows/*.flow.json` | **49** 份（共 **1,003** 节点、**132** 场首领、**54** 处传送/转场；0 Error / 0 Warning）：保留人工精校实测 `1040.flow.json`（27 节点），36 份经 `tools/AEAssist4.DutyDataGen.Lumina import-trust` 融合旧版 `TrustConfig` 与 Lumina 图层生成并分片精校，另保留 12 份既有非 `TrustConfig` `DawnContent` 流程（7 份单场地主线讨伐战 + 5 份迷宫草稿） |
| 非编译副本机制脚本 | `data/duties/scripts/<key>/*EncounterScript.cs` | **180** 组（200 个 `.cs` 文件，另 2 份 `flow-scripts/*.cs`，共 **202** 个 `.cs` 文件；含 **7** 份绝本 + **24** 份 7.x 零式/极神/灭暗云/量子/异闻/幻巧 = **31** 份高难机制脚本；全库 **179** 个被审计副本 BMR Layer-1 审计 `matched=560/560, unmatched=0, P0=0, P1=0, P2=149`，**202/202** `.cs` 100% 纯 ASCII、0 `TODO`）。全量并行 Roslyn 编译 + `ScriptSafetyPolicy.CreateTrustEcsPolicy()`（含 `SSEC006`）语义校验 + 实例化校验 **180/180 通过**（0 Error / 0 Warning / 0 SafetyFail）；严禁 `facts/` 与 `*.facts.json` |

**已知边界与诚实缺口**：
- 机制 JSON 没有写明每个阶段对应的首领，引擎也不会按首领切换阶段：同一副本的第 2、3 个首领战仍使用第一个阶段的场地，玩家不在该场地内时按无边界处理。
- `1040.flow.json` 已在游戏内单人解除限制分段走通（基于 `eac581e6`）：钥匙、门、血书纸片与封印结界均通过，3 号首领倒下后判定通关并退本。首领被一击击杀的判定修复、开启自动避险以及现行节点表的完整连续一轮尚未在游戏内验证。
- 静语庄园二楼的白百合门在“庄园的守卫”（`275`）倒下后自动打开，不需要小钥匙门 `2000345`。寄生树钥匙与血书纸片由敌人掉落，位置不固定，因此搜索半径放宽到 30y。
- NPC 修理只在当前区域的搜索范围内进行，不会传送去找修理 NPC；找不到、费用未付成或窗口关不掉都会停止排本并说明原因。
- 副本内的确认框（`SelectYesno`）只回答由流程自己的交互弹出的那一个：交互前就打开的、不在事件占用状态下出现的、属于返回/复活/修理界面的都不碰。
- 返回节点只在脱战后使用返回；读条被打断会重试，限时内用不了（例如复唱中）时，写明落点的节点改为步行，否则停止并说明原因。
- 排本前可吃所选食物，剩余不足 `FoodRefreshRemainingSec`（默认 300 秒）时补吃；背包没有或 30 秒内没有出现进食增益时，界面与日志会说明，但不中断循环。精炼药、经验卷轴与魔晶石精炼仍未接入。
- 返回与进食已在游戏内实测（基于 `eac581e6`）；副本内确认框依据 FFXIVClientStructs 实现，尚未在游戏内触发过。
- 其余 **27** 条 `DawnContent` 副本（`76 - 49`）留待游戏内 `DutyFlowRecorder` 实采 + Studio 可视化编辑器微调补齐；除 `1040.flow.json` 外其余流程的首领节点当前为 `primaryBossDataId: 0`（服务端动态刷怪走场地战斗兜底），`1063.flow.json` 保留 2 处运行时掉落密钥 `dataId: 0`。
- `DutyFlowValidator` 已加固：豁免 `Interactable(Portal|Lift)`、校验传送节点 `ExpectedDestination` 到下一非传送节点水平跳距 `<= 120y`、缺 `ExpectedDestination` 报 Warning `DF_TRANSITION_MISSING_DEST`、非传送相邻节点陡峭竖直落差 `|ΔY| > 15f && |ΔY| > horizontalDist` 报 Warning `DF_LARGE_ELEVATION_STEP`。
- `dmu` 因未能核实无碰撞真实 `TerritoryId` 已从索引排除；`dsw1`（同处 `968/788`）已并入 `dsw2` 的 `P1_Door` 阶段。
- `TacticalPipelineKernel` 已扩展为多阶段轨迹内核（含 Stage +1/+2 `AppendFutureLookaheadStages` 前瞻段与 `TacticalTransitionPlanner` 3-hop 宏观转场规划）；`TacticalInputSlot.HasResolvedBranch` 显式区分已锁定分支 `0` 与未锁定状态。

## 4. 配套工具与热更新分发

- **`tools/AEAssist4.DutyDataGen/`**：`import-bmr --format ecs-cs|legacy`（默认 `ecs-cs` 由 `BmrEcsScriptEmitter` 生成零 `TODO` 纯 C# `EcsEncounterModule` / `MultiBossEncounterScript`）、`validate`（并行 + SHA-256 缓存 Roslyn 编译、`ScriptSafetyPolicy.CreateTrustEcsPolicy()` 语义安全扫描、实例化校验及拦截遗留 `facts/` 与 `*.facts.json`）与录制导入。
- **`tools/AEAssist4.DutyDataGen.Lumina/`**：独立 Lumina 提取工具（仅引用 `Lumina.dll`/`Lumina.Excel.dll`，零 `src/` 依赖，输出隔离至 `artifacts/{obj,bin}/DutyDataGen.Lumina/`），提供 `sync-metadata` 与 `extract-flows`。
- **`tools/AEAssist4.CombatReplay/`**：三引擎离线回放与 FFLogs 闭环仿真工具（直接复用 `AEAssist4.Mechanics` 与宿主单一 DI 实例）。
- **`tools/AEAssist4.Studio/`**（入口 `open-studio.bat`，并由 `DutyFlowModule` 顶部「打开流程编辑器」按钮通过 `DutyFlowStudioLauncher` 一键直达 `#tab=flow&duty=<key>`；已纳入 `build-release.bat` 构建至 `Output/Tools/Studio/`）：本地 127.0.0.1 交互式 DutyFlow 可视化编辑器与回放工作台（校验 `Host`/`Origin` 与 `X-Studio-Token`，拒绝越界路径；支持 `GET /api/flow`、`POST /api/flow/validate` 与 `POST /api/flow/save`，经 `DutyFlowValidator.Validate` 0 Error 才原子落盘 `flows/<territoryId>.flow.json`）。Tab 1 支持 2D 坐标画布拖拽节点与路点（保留原 `Y`）、点击加点、楼层分层过滤、新建无流程副本骨架、表单/JSON 源码双向同步与诊断跳转。
- **`Duties` 随包数据分发**：`build-release.bat` 将 `data/duties/` staging 到 `Output/<Config>/Duties/` 并直接打入扁平发布包 `AEAssist4.zip` 的 `Duties/` 目录；运行时由 `RuntimePathLayout.ResolveDutiesDirectory` 按优先级解析（`{RuntimeRoot}/Duties` → 开发兄弟目录 → 仓库 `data/duties`），也支持通过配置 `Mechanics.CustomDutiesDirectory` 覆盖。
- **结构化战斗日志**：`combat-log-v1` 的 `cat="trust"` 全部 10 类低频边沿事件均已接线（见 [combat-log-schema-v1.md](combat-log-schema-v1.md)），可用 `node tools/combat-log-analyzer.mjs diagnose <target> --focus trust` 聚合分析。

## 5. 常用验证命令

```powershell
# 纯库构建与单元测试（零 Dalamud）
dotnet build src/AEAssist4.Mechanics -c Debug -p:Platform=x64
dotnet build src/AEAssist4.DutyFlow -c Debug -p:Platform=x64
dotnet build src/AEAssist4.Scripting -c Debug -p:Platform=x64

# 离线纯数据严格校验
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/duties
```

## DutyFlow 录制器与离线生成

录制优先的目标工作流是开启 `DutyFlowRecorder` 跑完副本，保存原始采样和事件到 `<territoryId>.recording.json`，再用离线工具生成可编辑的流程。原有直接保存 `*.flow.json` 的入口继续保留。原始录制和生成结果请使用不同的路径，方便调整采样间距后重新生成。

```powershell
dotnet run --project tools/AEAssist4.DutyDataGen -p:Platform=x64 -- generate-from-recording --recording 42.recording.json --out 42.flow.json --report 42.report.json --route-step 8 --clear-radius 18 --max-segment 80
```

默认沿用录制中的入口能力。指定 `--entry-mode trust|dutysupport|dutyfinder` 时设置对应的亲信/剧情辅助器入口能力，任务搜索器保持开启。工具按时间合并采样和事件：同一毫秒内，采样先于交互/手动标记事件进入路线，而转场事件先于同毫秒的落点采样处理。路线抽稀、跨区/瞬移判断与转场落点查找使用 3D 距离（与录制器一致，楼梯和垂直落差不会被忽略），相邻节点上限与去重仍按水平距离，与校验器语义一致。连续路线按 `--max-segment`（默认 80y，对应 `MaxRouteSegmentYalms`）切成多个 `PullAnchor`：每段末点为节点 `Position`，段内点作为 `Waypoints`，保证相邻节点水平距离不超过该值，从而不会触发校验器 120y 的 `DF_DISCONTINUOUS_NODES`；单个采样间隔就超过上限时（例如战斗窗口后的断点）沿直线插入中间节点。处于战斗中的采样（清小怪或首领战走位）不会生成路线：遇到战斗采样即结束当前路段，脱战后从下一条非战斗采样重新开始。生成路线的 `ClearRadiusYalms` 默认 18，与录制器直接保存的路点一致，可用 `--clear-radius` 调整。转场没有记录落点时，取其后第一条跨区或位移达到瞬移阈值的采样作为落点。校验有错误时仍写出流程和指定的报告并返回 1，仅有警告时返回 0。参数或输入错误返回 2。

首领交战/击杀事件只作为首领候选写入报告的 `BossCandidates` 和警告，不会自动生成 `BossArena`，以免普通小怪、灭团或未击杀脱战被误判。需要首领节点时，请在录制中手动标记 `BossArena`，或在 Studio 中补配；手动标记只生成无边界的 `BossArena` 占位，并计入 `BossArenaManualRequired`，需在 Studio 逐个配置场地边界。请同时检查转场落点并重新校验。动态地形变化检测和导航网格扫描留待后续实现。此流程不依赖 FFLogs 或旧版配置迁移。

已知边界：录制器目前只能自动观测经 DutyFlow 端口触发的交互。玩家纯手动点击门、开关等物件不会自动进入原始事件，录制时需在对应位置点「标交互」/「标捷径」按钮补记，否则生成的流程会缺少该交互节点。静止不动时，同状态且位置完全相同的采样不会重复追加；进出战斗或跨区等状态变化仍会强制记录，停止录制时也会补一条最终采样。
