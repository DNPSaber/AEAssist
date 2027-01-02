# 机制避险、副本流程与统一运动架构

本文档说明 AEAssist4 的机制避险、纯 JSON 副本流程与统一运动仲裁架构、运行期不变量、官方内容包 `data/packs/_official/` 覆盖现状、配套工具及外部 IPC 接口。

## 1. 三层分离架构

系统按职责划分为正交的三层：

1. **通用纯库层（零 Dalamud / 零 Roslyn / 零 Core 依赖）**
   - `src/AEAssist4.Mechanics/`：纯 C# 声明式 ECS 蓝图与运行库（`DutyEcsBlueprint` / `DutyEcsBuilder` / `EcsEncounterModule` / `IEcsEncounterScript` / `IDutyRuleTransformer`、`SetArenaModifier`/`ClearArenaModifier`、固定 S1–S8 `MechPipeline`［`MechWorld` + `.Components`/`.Queries`，`MechIngestionSystems`/`MechResolutionSystems`/`MechEmissionSystems`］、`DutyDataCatalog`）、几何与多边形计算（`DynamicFloorGrid` + `.Connectivity`/`.Queries`、`ComplexPolygonArena`）、组合槽位求解器（`CombinatorialSlotSolver`，`MaxStages=8` 分阶段隔离）、混合避险求解器（`HybridAvoidanceSolver` + `.Hysteresis`/`.CorePass`/`.MultiBranch`/`.ShelterAndMobility`）、多阶段轨迹内核（`TacticalPipelineKernel`，含 Stage +1/+2 `AppendFutureLookaheadStages` 前瞻段与 `TacticalTransitionPlanner`［+ `.Scoring`］3-hop 宏观转场规划）、惰性单后台求解宿主（`AsyncTacticalComputeHost`，`TacticalComputeModels` + `TacticalInputSlot`/`CommittedTrajectoryPlan`，P0 边沿哈希抢占防活锁，`TacticalInputSlot.HasResolvedBranch` / `IMechanicSink.SetBranchState(activeBranchMask, hasResolvedBranch, resolvedBranchId)` 显式区分已锁分支 0 与未锁）、延迟与量化仿真组件（`DeterministicDelayedTacticalExecutor` / `ClientPositionPacketQuantizer`）。
   - `src/AEAssist4.DutyFlow/`：纯数据驱动流程状态机（`DutyFlowEngine`）、不可变场地边界模型（`DutyFlowArenaBounds`）、外层进退本状态机（`DutyCycleOrchestrator`）、战备确认状态机（`PrepAndRecoveryPlanner`）、三段式防卡死看门狗（`StuckWatchdog`）与静态校验器（`DutyFlowValidator`）。
   - `src/AEAssist4.Scripting/`：统一 Roslyn 隔离编译与安全扫描底座（`RoslynScriptCompiler` + O(1) 无锁内存负缓存 + `ScriptSafetyScanner` SemanticModel 白名单 + `CollectibleScriptLoadContext` 拒绝解析 Core），同时提供时间轴 `scripts[]` 编译与确定性计划提取能力。
2. **薄宿主惰性模块层（`src/AEAssist4/Modules/`）**
   - `Modules/Movement/`（命名空间 `AEAssist4.Movement`）：`MovementService`（`UpdatePriorities.MovementArbitration = 11`）、`MovementArbiter`、`MovementStartLatch`、`MacroNavexController`、`CorridorNavexRouter`、`RollingPatchSampler`、`MovementOwner`、`MovementOwnerLabels`、`IMacroMovementSource`、`IMicroMovementSource`、`CombatPositioningContracts`、`CombatPositioningController`、`MovementModuleStartup`。避险与副本流程分别经 `IMicroMovementSource` / `IMacroMovementSource` 声明意图，通过 Navex `Plan.Create` → 轮询 `Plan.GetInfo` → 拷出路点 → `Plan.Release` 获取路径点，全部物理移动由宿主经 `IMemApiMovement`（原生 `RMIWalk`）本地执行；同一目标不重复算路，失败后按 1 秒间隔重试。优先级固定为 `UserManual > Mechanics(微观) > DutyFlow(宏观)`；主动抢占同帧显式通知 `MacroNavexController.NotifyArbitrationPreempted()` 并释放挂起计划。`MovementArbiter` 暴露 `LastDecision`、`LastLockReason` 与 `ReleaseMicroOwnership()`（仅释放 `MicroSolver`，不扰动手动或宏观寻路）。
   - `Modules/Mechanics/`（命名空间 `AEAssist4.Mechanics`）：核心协调与调度（`MechanicsCoordinator`、`MechanicsSolveDispatcher`［+ `.Snapshot`］、`MechanicsActuationCoordinator`、`TacticalActuationBridge`、`TacticalPlannerRuntime`、`CombatObjectiveBuilder`［+ `.Choreography`/`.Mobility`/`.Positional`/`.Constraints`］）、`Actuation/`（`ActuationStateModels`、`MobilityFsmSystem`、`PartyStackLanding`、`SprintReservationSystem`、`StopAndGuardGateSystem`、`WalkAndFacingArbiterSystem`、`WorldHintsAndEdgeLogSystem`［+ `.TeleportSafety`］）、感知与地形（`EncounterHost`、`EncounterScriptCompiler`、`EncounterMechanicSink`［+ `.Submissions`］、`EncounterPerceptionPipeline`［+ `.Helpers`］、`BossArenaGate`、`AutoHazardSensor`［+ `.Geometry`］、`DynamicFloorSampler`、`ArenaPhysicsValidator`）、提示/复盘/可视化（`CompositeWorldHintsProvider`、`MechanicsWorldHintsChannel`、`MechanicsSolverHintsAdapter`、`MechanicsUnplannedHitTracker`［+ `.Classification`］、`RadarRenderSnapshot`、`MechanicsRadarOverlayRenderer`［+ `.Primitives`］、`MechanicsSceneGuideOverlayRenderer`、`MechanicsDebugStateProvider`、`MechanicsIpcProvider`、`MechanicsModule`、`MechanicsModuleStartup`［`ModuleOrder.Mechanics = 185`］）。
   - `Modules/DutyFlow/`（命名空间 `AEAssist4.DutyFlow`）：`DutyFlowService`（`UpdatePriorities.DutyFlowFrameUpdate = 10`）、`DutyFlowWorldSensor`、`DutyFlowWorldState`、`DutyFlowExpansionCatalog`、`DutyFlowPortAdapters`、`DutyFlowScriptHost`、`DutyFlowTraceBuffer`、`DutyFlowRecorder`、`DutyFlowStudioLauncher`、`DutyFlowUiLabels`、`DutyFlowOverlayRenderer`、`DutyFlowWaypointOverlayRenderer`、`DutyFlowDebugStateProvider`、`DutyFlowRepository*`（`trust-repo.json` v1 第三方配置包管理，见 [contracts/trust-repository-v1.md](contracts/trust-repository-v1.md)）、`DutyFlowModule`（+ `.Repositories`）、`DutyFlowModuleStartup`（`ModuleOrder.DutyFlow = 190`）。
3. **非编译纯数据层（`data/packs/_official/`）**
   - `global/`（副本 manifest/metadata、时间轴词典、深宫/任务战静态表与官方野外资产）+ `duties/<dutyKey>/`（纯 C# `IEncounterScript`、可选 `flow.json`、`flow-script.cs`、`strategies.json`、`waymarks.json` 与高难 `timeline/`；不含 `.bmp`、>1 MB 文件或 JSON 机制规则表）。

## 2. 关键运行期边界与不变量

- **四开关解耦与彻底惰性**：`MechanicsSettings` 包含四个主开关：`Enabled`（默认 `false`）、`ControlMovement`（允许控制移动，默认 `false`）、`Radar.Enabled`（2D 雷达，默认 `false`）、`Radar.ShowWorld3DOverlay`（3D 场景辅助线，默认 `true`），以及 `Debug` 四个默认全 `false` 的可选调试图层（`ShowSippPath`、`ShowHazardLabels`、`ShowSlotAnchors`、`ShowCorridorCells`）。有效激活不变量为 `IsEffectivelyActive = Enabled ? (ControlMovement || Radar.Enabled || Radar.ShowWorld3DOverlay) : Radar.Enabled`；为 `false` 时不启动 `AsyncTacticalComputeHost` 后台线程、不读盘解析内容包、不分配 `SolverWorkspace`，关闭时停止线程并卸载可回收脚本 ALC。仅 `Enabled && ControlMovement` 且满足强控门限（`NeedsMove`、未满足强制 Goal、未免疫击退预站位或 `LockedFacingRad`）时才向仲裁器发送 `HasActiveHazard: true` 接管移动；纯视觉辅助模式下照常解算安全点与 2D/3D 引导，但始终发 `MicroMovementRequest.None` 并停用 `WorldHintsChannel`，在 `ControlMovement` 关闭边沿调用 `MovementArbiter.ReleaseMicroOwnership()`。`DutyFlow` 未启用时同样零 JSON 读取与实体扫描。
- **战斗自动贴近**：`MechanicsSettings.AutoApproachTargetInCombat`（默认 `true`）由 `CombatObjectiveBuilder` 直接驱动，独立于 `DutyFlow.Enabled`。在平面首领场地内，或未启用 `DutyFlow` 的战斗中，无活跃危险、无硬约束、非读条/静止/背对且不在 `PreferStay` 窗口内时，超出射程的目标会自动走入攻击环并带死区余量停步（抵达后立即释放接管）；启用 `DutyFlow` 时的 3D 走廊小怪拉怪由 `CorridorNavexRouter` 负责。任何手动 WASD 移动（`ManualOverride` / `ManualHysteresis`）立即抢占步行、冲刺与位移技能调度。
- **视线受阻**：在副本走廊中，远程职业对已进战的小怪有有效的视线阻挡记录时，战斗自动贴近可在射程内继续向目标靠近，最远收紧至常规远程停步距离。切换目标或阻挡记录过期后恢复常规射程，手动移动和避险优先。
- **双层阶段编排与位移租约**：`MechanicsSettings.EnableTimelineChoreography`（默认 `true`）启用 `PhaseChoreographyPlanner` + `HybridAvoidanceSolver` 双层架构。`EncounterHost` 将 `bundle.Waymarks` 随 `strategies` 一并烘焙进零分配 `DutyStrategyRuntime`；`CombatObjectiveBuilder` 结合 `CombatTimelineService.PhaseState`、战斗计时、本地职能位与目标位姿评估编排提示：`SoftDrift` 将软预站位引力场注入 `CombatValueField`（服从攻击环与读条滑步窗，不触发冲刺与危局标志），到达动态不可逆点（PONR）升级为 `HardCommit` 注入硬目标，多分支提示在无动态分支时经 S2 Minimax 前瞻求解，遇到运行时动态槽位、硬目标或危险时主动交权。`ITimelineTurretGuidanceChannel` 的 `TryGetHoldPolicy` / `TryGetPrePosition` 面向全部 23 职业开放（`TryGetPreferredAmAllies` 限炮台读条职业）。`IMobilityLeaseChannel`（`MobilityLeaseChannel`）统一仲裁 ACR 侧（`AcrMobilityLeasePublisher`）与时间轴脚本侧（`ITimelineJobContext.GrantMobilityLease` / `RevokeMobilityLease`）的位移租约（`Revoke` 优先于 `Grant`、高优先级胜出、同优先级偏向时间轴、过期自动失效），保留手动覆盖优先。
- **异步求解管线**：`MechanicsSolveDispatcher` 在 `AsyncSolverEnabled == false` 时同步调用 `_solver.Solve`（`SyncDirect`）；为 `true` 时经 `AsyncTacticalComputeHost`（`BeginSubmit` / `CommitSubmit` / `TryConsumeLatestPlan` / `TryGetActivePlan`）零分配提交与消费 `CommittedTrajectoryPlan`（危险拓扑边沿或玩家在危险内按 `P0Critical` 提交，否则 `P2Periodic`）。无危险无强制 Goal 时直接返回 `L0Stay`；首帧未产出或 `SyncRealtimeGuard` 熔断超预算时回退同步 `_solver.Solve` 保底（`AsyncBootstrapFallback`，熔断边沿写 `trust.guard.fallback`）。`SyncRealtimeGuard.MaxAllowedStalenessMs = 150L`，150ms 内为 `TrackingCommittedPlan`，151ms 转 `PlanStaleFallback` 并清空 active plan。
- **可视化引导与三端调试**：`RadarRenderSnapshot` 采用双缓冲零分配定长结构；`MechanicsRadarOverlayRenderer` 绘制 `Donut`/`Cone`/`DonutSector`/`Rect`/`Cross`/`Capsule`/`Polygon` 几何与可选调试图层；`MechanicsSceneGuideOverlayRenderer` 在 `Enabled && Radar.ShowWorld3DOverlay` 下通过 `IMemApiWorldProjection` 在背景层绘制未来前瞻航段（`DrawFutureLookaheadSegments`）、Stage 0 行走路径/转场引导/目标环与击退箭头（不绘制 3D 场地边界与危险形状）。`DutyFlow` 与 `Mechanics` 均提供界面折叠调试面板、可选浮层（`DutyFlowSettings.ShowInDutyOverlay` 默认 `false`）与只读 Debug RPC section（`"duty-flow"`、`"mechanics"`）。
- **同一份世界状态**：`MechanicsCoordinator` 与 `DutyFlowWorldSensor` 均实现 `ICombatFrameConsumer`，由 `CombatRoutineService` 每帧分发同一份 `CombatFrame`（含 NPC 队友与敌人）；门、钥匙等物件经 `IMemApiWorldInteraction` 读取。
- **首领场地边界**：`BossArenaGate` 要求本场战斗已与首领交战且玩家在该场地内，采用非对称迟滞边界（进入收紧、离开外放容许越出余量）；赶路、清小怪或在其他房间时按无边界处理，雷达不画场地。首领转阶段暂时消失时保持生效，脱战后清除。
- **副本流程控制、编队与热重载**：重启后不自动恢复，默认运行 1 次。编队默认 `DutyRosterStrategy.GameDefault = 3`（沿用游戏编队）。支持入口方式（剧情辅助器 / 亲信战友 / 常规任务搜索器）与目标副本选择（`DutySelectionMode.AutoByLevel` 默认 / `SpecificDuty`），`TrySelectDutyForLevel` 强制校验 `SupportsEntryMode`。`DutyFlowService` 提供 `PauseCycle()`、`ResumeCycle()`、`AbortCycle()`（保留 `DutyFlowTraceBuffer` 64 条环形记录）、`ReloadAndResume(DutyFlowResumeMode, int)`（支持 `ByOriginalNodeId`、`NearestValidNode`［跟踪当场已击败首领与 `|ΔY| <= 5y`］、`ManualNodeIndex` 及副本内原地接管）；`DutyFlowCatalog.TryReloadAtomic` 先在临时表解析校验，失败保留上一合法版本。聊天命令支持 `/ae trust pause`、`/ae trust resume`、`/ae trust reload` 与 `/ae trust step <index>`。
- **复活续跑**。完成首领、转场或捷径后自动记录检查点。也可在节点上标记 `isCheckpoint: true`，默认关闭，未标记的旧流程可直接使用。引擎以实际经过的节点为准，保留最近完成的检查点和首次死亡前的目标。复活后优先利用已开启的捷径和已清理的路段，按落点高度和返回路线选择接续点，避免隔层跳转。调试快照提供 `LastReachedCheckpointNodeIndex` 和 `LastPreDeathNodeIndex`，未记录时为 `-1`。
- **编辑路点**。在副本流程的录制与调试页打开路点编辑器。工具栏能在脚下插点、移点、删点、标记检查点、切换宝箱或转场并设置落点。选择相邻节点或最近点可检查高亮连线。地面检测只探测选中的近处坐标，有高度偏差时可手动贴地。保存先通过流程校验，再写入 `StudioWorkspace/default/duties/<dutyKey>/flow.json`。关闭时未保存的修改在本次插件会话中保留，当前运行和已安装内容包不变。
- **游戏内实采录制器（`DutyFlowRecorder`）**：默认关闭零开销；开启后按水平位移 `>= 42y` 或 `|ΔY| >= 3y` 自动采样 3D 路点，记录经 DutyFlow 端口触发的交互对象（含 `DataId` 与 `YesNo`）、单帧瞬移/跨区与首领生命周期，支持手动打标（路点/交互/首领/捷径）与经 `DutyFlowValidator.Validate` 校验后原子落盘并导出原始录制（`recording.json`）供离线工具重新生成流程。
- **合法移动（`MemApiMovement`）**：手动输入优先。被强制移动、失去意识、死亡或本人状态带有 `LockMovement` / `LockControl` 时，仲裁器停止自动步行、转向和跳跃并记录 `GameControl`（仅有 `LockActions` 时仍可走路）。框架线程每次发出移动请求时经 `IGameConfig` 读取活动控制档的 `UiControlOption.MoveMode`（标准模式 0 按角色实时朝向投影，传统模式 1 按相机水平轴投影；读取失败或模式未知时清除自动方向并保留游戏输入）。`RMIWalk` 每次写入投影方向前须通过两项原生输入检查。移动本身不调用 `SetFacing`，凝视、强移及回返预锁向单独使用该接口。零 WASD 键位轮询、零 `/automove`；默认零 `SetPos` 瞬移，仅当 `DutyFlowSettings.MovementMode = SetPos` 时允许运动仲裁器在副本内经 `IMemApiMovement.TrySetPosition` 传送至路点（仍服从手动接管/转场锁/机制避险/战斗走位/读条保护抢占，主城修理与步行穿门使用原生移动，Roslyn 用户脚本禁止 `SetPos`/`SetPosition`）。
- **脱战走廊地面复核、路径核验防卡与上坡采样**：
  - 无界走廊内若仅脚下动态地面检查不通过，避险仅跟随当前目的地的有效 Navex 路点；走廊与动态地格均受阻或净空不足时，微调落点须位于相邻可走走廊格且地面可达（1.5y 走廊格与 1.25y 动态地格沿线逐格核验可走性、墙体与格角正交格，微调落点不作直走指令）。
  - 副本导航和 NPC 先接怪时的战斗接近均遵守路径核验约束；无有效路点时保持原地且卡住计时继续。默认自动坡道约 7 秒后切回 Navex，显式直走不自动切换；坡道微调让权仅用于脱战，进战后由战斗走位接管已核验路径。
  - 无界场地中，角色比网格基准高出 1.5y 以上且不超过 2y 时，按高度探测间隔复核脚下地面，仅在近脚探测确认坡面高于旧探测范围时按实测高度重建网格。
- **黑板与运行态隔离**：时间轴跨阶段黑板为 `TimelineInterpreter` 专属单局 `TimelineBlackboard`（随 `RunGeneration` 原子清空，写 `enc.bb.write` / `enc.bb.reset`）；`EncounterHost` 持有单局私有 `EncounterRunState`（切图/团灭/会话切换原子复位并解除熔断）。
- **安全脚本隔离**：非编译扩展脚本通过 `RoslynScriptCompiler` + `ScriptSafetyPolicy.CreateTrustEcsPolicy()` 在 Emit 前基于 Roslyn `SemanticModel` 执行白名单检查（穿透 `using` 别名与 `global::`，阻断 `unsafe`/`dynamic`/`extern`/`SetPos`/`System.IO` 等，并以 `SSEC006` 强制 `IDutyRuleTransformer` 为无状态 `public sealed class`），失败结果进入内存负缓存，后台预热按请求代号序列化防切本竞态。
- **动态物理地面层、自学习即死墙与地砖组件**：物理探测由 `MemApiCollision` 调用 `BGCollisionModule.RaycastMaterialFilter`（材质过滤 `(material & 0x2800) == 0x2000`，命中实体 bit 13 并排除 bit 11 `0x0800` 水面/液体），命中法线由三角面三顶点叉积推导。`EncounterPerceptionPipeline` 接入 `DynamicFloorSampler`（预算制调用 `IMemApiCollision`，每帧上限 `180` 射线 / `350us`，稳态 `0` 射线；收到有效 `MapEffect`/`LegacyMapEffect` 时立即重采样并预约 `+0.25s` 二次校验，同时写出 `trust.terrain.diff`）与 `DynamicFloorGrid`（60y×60y、1.25y 格宽、4-邻域 BFS 连通性与互逆空气墙掩码），向有限场地与无界场地注入 `WalkableDomain`。`RuntimeDeathwallLearner` 学习无界边缘即死边界并在阶段/场地切换时重置。`ArenaPhysicsValidator` 在首领战首轮扫描完成后持续比对脚本边界与物理地面（`script_outside_but_floor_solid`、`script_walkable_but_floor_missing`、`script_cutout_but_floor_solid`），超阈值且过 `15s` 冷却后写入 `trust.arena_mismatch`。Debug RPC `mechanics.dynamicFloor` 暴露只读统计。`TileGridMapEffectComponent`（最多 32 格）支持 `MapEffect` 驱动地砖塌陷/恢复。
- **感知去重、三桶归属与预期全屏识别**：`MemApiCombatFrameSnapshotSource.ReadCastRotation` 在双原生朝向均 `<= 1e-6f` 且 `TryGetLastCastRotation` 未命中时返回 `null`。`AutoHazardSensor` 在 `!geom.TargetArea` 时优先使用 `casterPosXZ`，按 `SourceOrdinal` 分轨去重，摄入阶段按 `ActionId` / `HeadmarkerId` / `TetherId` 三桶做逐 ID 归属抑制，过滤非小队与指向玩家自身的连线，并对未认领的自动凝视读条（`ActionGeometryInfo.IsAutoGaze`，`Action.VFX == 25u` 且排除 `27503`/`33626`）输出禁止朝向弧段与凝视规约。`EncounterMechanicSink.KnownRaidwideActionIds` 缓存已声明 `CombatHintKind.Raidwide` 技能（含结算后 `KnownRaidwideGraceSec = 4.0s` 缓冲），供 `MechanicsUnplannedHitTracker` 抑制预期全屏噪音；`IsAvoidedGaze` 按相对窗 `[-0.5, +1.5]s` 与 `±45°`（附 `±5°` 延迟容差）核验凝视规避。`DutyFlow` 全链路使用 64 位 `GameObjectId`，`SelectYesno` 仅响应自身交互弹出的确认框且无回调时返回 `Failed`，修理/精炼须经真实前后状态确认。
- **只读原生钩子、可选只读收包与贴墙运动学**：`MemApiCombatEventCapture` 提供 `MultiMapEffect`（4/8/12）、`SystemLogMessage`、`EffectResult`/`EffectResultBasic`、`RsvData`、`FateInfo` 与 `GetActionInRangeOrLoS` 等只读观测钩子；`Framework/MemApi/NetworkCapture/` 提供默认关闭的仅收包观测（`Configuration.EnableReadOnlyPacketCapture` 默认 `false`），零发包、零改包。机制层提供 `ComplexPolygonArena`、`SafeWallSegmentBuffer8` / `StopAtWall` / `StopAfterWall`（`ForcedMarch`/`Knockback`/`ThinIce` 贴墙停止与预象裁剪）、`StackTogetherComponent`、`StrictStackSpreadComponent`、`WildChargePlayerRole`、实时场地标点与目标标记（`FieldMarkersAndSigns`）、`ThinIce`/`Misdirection`/`Spinning` 宿主联动、`WalkAndFacingArbiterSystem.TrySolveObliqueGazeFacing`、`MemApiCollision.HasLineOfSight`（bit 14 `0x4000` 射线掩码 + BFS 回退）、`CombatObjectiveBuilder.Positional` 训练假人 `NameId == 541` 守卫与 `PartyCooldownTracker`。

### 2.1 求解、协同、脚本与炮台关键不变量

- **返场与冲刺**：越出场地原边界时立即返场，必要时打断读条。`ArenaReturnThreatSec` 保留返场前的危险或强制目标时限，供同步和异步计划判断是否需要冲刺。越过已学习的致死边界或承受场边持续伤害时按紧急返场调度。
- **借队友避险与普通圆形分摊**：
  - 借队友避险在机制未指定站位时安全落地即完成，位移前保留步行路线，落地后按当前位置重算（沿步行线段前跃超过 `MaxForwardLeadLineRelaxYalms` 时失效旧轨迹）。黑魔法师以太步收益按可省步程计算，平局优先更深安全余量并保护黑魔纹；自身分散预警由 `EncounterMechanicSink.HasLocalSpreadMarker` 标识。蝰蛇剑士（蛇行）与武僧（瞬步）常规避险要求落点可近战、默认保留一层且不压制生存冲刺，强制保命可消耗最后一层并暂时离近战。
  - 普通圆形分摊（`StackWithCastComponent` / `StackWithIconComponent` 标出的单个全队分摊圈）步行立即开始，连续观测同一分摊目标 0.2 秒后再评估位移；`PartyStackLanding` 优先点名者，仅点名者超距时考虑圈内其他队友，当前与预测落点、沿途、分散/死刑标记与到达时间均须通过检查。蝰蛇剑士和武僧仅在原步程至少 8 米且收益足够时考虑普通分摊位移，保留一层并等待空闲插槽。
- **规划器与精化安全护栏**：`CoarseSippPlanner` 按场地跨度缩放栅格分辨率；`AnalyticRefiner` 执行跨坑/洞线段阻断校验与场地边缘内缩护栏；`GoalSpec` 支持 `SoakCorridor` / `StayOutside` 与内拉迟滞。
- **软目标与硬约束隔离**：`CombatObjectiveBuilder` 仅将 `GoalIsMandatory == true` 的强制目标送入 `HardConstraintBuffer`；非强制软目标（`GoalIsMandatory == false`）只注入 `SpatialValueZoneSet`（`SoftDrift`），`CanStayAtHardMargin` 与活跃危险下的 `L0Stay` 忽略 `SoftDrift`，不污染 `EarliestDeadlineSec` 或触发 `isSurvivalMandatory`。
- **延迟快照与 SRD 协同分流**：瞬时判定 AoE 采用延迟快照起始窗 `StartSec = Max(nowSec, endSec - 0.35f)`，持续地面/不可穿行障碍使用 `StartSec == nowSec`。`CooperativeHazardResolver` 对局部圆形坦克死刑（`ownerIsTank && HazardKind.Circle`）、多队友并发点名与归属缺失/非队友升格为 `DeterministicStatic`；定向坦克扇形/直线死刑（`Cone`/`Rect`/`DonutSector`）以 `HazardCertainty.AllyOwnedDynamic` + `ownerEntityId` 提交，由 SRD 三态机（`TrustOwner → AlertPrepare → FallbackEvade`）配合 `AllyKinematicsTracker` 放行坦克引导跑位。`BaitAwayComponent` 同步按 `IsTankBuster && Shape == Circle` 分流。
- **炮台读条、冲刺与位移执行边界**：`TurretMode` 区分 `TimeUntilMandatoryMoveSec` 与 `EarliestThreatSec`，`CombatObjectiveBuilder` 将 `CombatScheduler` 450ms 原生队列内待发硬读条零分配暴露入 `SolverPlayerState`。`SprintReservationSystem` 的法系 `UptimeOptimization` 要求存在可攻击目标（`FrameQuery.HasAttackableTarget`）、排除 `SlidecastRatchet`、满足长距离与紧迫死线门限，并在 `MobilityFsm` 去重窗口、ACR 位移滑行与 `TrackingDeviationFallback` 期间抑制。`MobilityEdgePlanner` 与 `MobilityFsmSystem.IsMobilityExecutionSafeNow` 对齐落点安全视界；`WorldHintsAndEdgeLogSystem`（+ `.TeleportSafety`）对常规冲刺提示置 `allowStrictSurvivalProgress: false`，`CheckStrictSurvivalEscapeSpan` 要求 `-endSdf <= remainingEscapeSec * 6.0y/s`，`IsLandingWalkable` 对 `isBlink == true` 走 `domain.ContainsLandingFloor`；`CombatObjectiveBuilder.Mobility` 与 `CombatScheduler` 阻断指向 `IsInvincible` 敌人的伤害性突进；黑魔法师常规以太步（`155`）归属 ACR，宿主无显式位移租约时仅作 `IsSurvivalOnly` 保底。
- **当前运动约束与未来停步意图分离**：当前可站/可读条/移动阻断由内置机制求解器的同源预算 `MotionConstraintBudget`（`MotionConstraintContext` → `MotionConstraintSnapshot`：`MaxStationaryMs` 纯驻留、`MaxCastTimeMs` 保守、`HoldCasts`/硬阻塞）与 `WorldHints`/提交门共同裁决；`MechanicsSolverHintsAdapter` 将 `MaxStationaryMs` 写入 `WorldHints.MaxStationaryMs`，保守 `MaxCastTimeMs` 由 `TimeUntilMandatoryMoveSec` 计算，净 `SlackToDeadlineSec` 写入 `DeadlineAtMs` 并标 `DeadlineIsNetSlack`。`MovementPlan`、`MovementPlanIntent`、`CasterMoveCommitment`、时间轴与预报（含 `forecast.json`）只表示未来停步意图或计划需求，不构成当前执行授权。`MotionConstraintBudget.EvaluateCast` 仅对确认可滑步动作（`SlidecastEligible`：`castTimeMs > 0` 且无位置锁）按 `VerifiedSlideMs` 折算必要静止时间（求解器默认 `SlidecastWindowSec = 0.45`，提交门默认 `DefaultSlidecastWindowMs = 450`）；位置锁（取自 `ActionPositionLockCatalog`）、引导与旧字段不享滑步信用，瞬发不受读条预算限制。
- **实测移动、800ms 起步锁存与 StopFlush**：`CombatScheduler` 以 `IsPlayerMeasuredMoving`（`Player.IsMoving == true` 或 XZ 速度平方 `>= 0.25`，约 `>= 0.5 y/s`）拦截硬读条（`MeasuredMovement`），瞬发放行。`MovementStartLatch`（`DefaultHoldMs = 800ms`）对同一次移动请求仅武装一次，不因重复采样刷新期限，到期后对同一请求抑制再武装，到达释放、手动接管、请求变更或换代提前解除，活动期作为 `HoldCasts` 阻断硬读条。StopFlush 与 800ms 锁存独立：`MovementArbiter` 在 GCD 归零后连续停步超 `MaxStopFlushHoldSec = 0.15s` 自动破锁并进入 `StopFlushTimeoutCooldownSec = 0.60s` 冷却（`out_of_range`/`los_blocked` 豁免）。v3 `ActionConstraintView` 由 `MergeCurrentMotionConstraints` 将当前运动约束与预报约束取交集（只收紧不放宽）。
- **共享方向门与位移归属**：`EffectiveFacingConstraints` 的 `FacingConstraintSnapshot` 逐帧保留多眼凝视（`Gaze`）、反向凝视（`ReverseGaze`）、非眼同向（`NonEyeSameDirection`）、薄冰（`ThinIce`）、强制移动（`ForcedMove`）、显式锁向（`ExplicitLock`）、定向格挡（`DirectionalParry`）与全局禁向（`GlobalForbidden`）的原因与时窗；同一观测的宽窄弧按 `ObservationKey` 按生效窗切片去重；可行朝向取全部禁弧与必保持锁向的交集，为空则标 `NoSafeArc`。`FacingGateEvaluator` 经 `ExecutionHostState.FacingGate` 供候选预检与正式提交门/`ValidateLive` 共用；快照不可用时回退 `SuppressTargetFacingActions`，外部/手动背对始终阻断。`DisplacementAttributionTracker` 在位移请求受理且 attempt 记账后登记预期，仅在回执已到、坐标离开起点且安全落入预期半径时确认并置 `ReanchorAllowed = true`（`Blink` 仅核验落点，不检查沿途地面）；未落地、坐标先于回执、击退重叠、落点不符、跨坑/落点不安全、拒绝/超时/取消/换代或过期均不重锚。`TacticalActuationBridge.ObserveDisplacementBeforeSolve` 在求解前核对普通职业位移与机制位移，`SyncRealtimeGuard.TryReanchorAfterDisplacement` 复核实测位置与可行走性后清除旧轨迹和速度，旧异步结果不得覆盖落点。
- **随机视界来源与只读停步预告**：`StochasticSummary.HorizonMs` 取参与当前随机需求计算的活跃有效分支区间 `[0, ResolveInSec]` 交集，向下取整毫秒并钳 `int.MaxValue`（任一参与者无效或无参与者时为 0），沿 `HybridAvoidanceSolver → SolverResult → CommittedTrajectoryPlan → TacticalPipelineKernel → MechanicsSolveDispatcher → MechanicsSolverHintsAdapter` 透传至 `CasterMobilityHints.StochasticWindowHorizonMs`。`OutlookCastPreviewChannel` 发布 v3 `WithOutlook` 首步可信硬读条的只读停步预告，由 P11 `MovementService`、P5 `CombatRoutineService` 与 `CombatObjectiveBuilder` 在真实移动且非危险/非手操时只读驱动 StopFlush，不建立冻结、不写 `CasterMoveCommitment`、不授予滑步信用。
- **近战双向身位协同、±135° 贴缝走位与全局真北规划**：六近战 ACR 通过 `MeleePositionalPlanPublisher` 向宿主 `IMeleePositionalPlanChannel` 每帧零分配发布 8 步 `MeleePositionalPlan`（含 `AlternateSide` 与爆发拥堵标志）。`MeleePositionalFeasibilityEvaluator` 零分配评估当前与多步身位时刻的安全扇区、挂墙几何不可达、硬约束与 12.0s 未来危险锁窗（含落点 `0.65s` 驻留校验），产出 `RecommendedSide`、`HorizonRecommendedSide`、`StepSafeMask` 与 `BestCornerSign`；`CombatObjectiveBuilder.PredictPositionalFacing` 按首领本体朝向估算未来 1–2 个 GCD 的安全扇区。大幅转向立即生效，读条期间的小幅转向需持续 150ms 才用于读条结束前的命中判定。技能方向只用于危险区几何。`CombatValueField.CreateMelee` 采用 `±135°` 贴缝角点，仅在临近身位且能安全抵达时提前微调。若第二个 GCD 的身位被封且下一层来不及恢复，则预留最后一层真北。真北生效、已承诺交出或 `AcceptMiss` 放弃本次身位时不再追侧背。`GlobalTrueNorthPlanner` 综合实时可行性、8 步身位计划与时间轴引导通道 `ITimelinePositionalGuidanceChannel`，执行 2 层/45s 真北充能 EDF 预留、多余充能消耗、≥45s 停手复位、10s 多 GCD 威力打包、`HoldMechanicsWillArrive`、`CanReorderSafely` 与 `EarlyWeaveNow`，经 `WorldHints.MeleePositional` 回传给近战 ACR 与宿主兜底。
- **瞬移屏障与多方向连射**：`HazardSpec.BlinkBarrier` 在真实危险区域上声明禁止瞬移穿越的时间窗（默认空窗），`MobilityEdgePlanner`、`MobilityFsmSystem` 与 `WorldHintsAndEdgeLogSystem` 通过 `BlinkBarrier.IsPathClear` 检查 0.08s 瞬移行程（不叠加 `SnapshotCushionSec`）。多方向连射按施法者独立推进，`TacticalPlannerRuntime.CollectFutureHazards` 与 `MultiWaveLookahead.LoadFutureHazards` 对定向危险去重时比较 `FacingRadians`，保留同圆心同刻反向扇形。
- **脚本编排规范**：预测型定时波次在真实 `OnCastStarted` 时重同步 `EndSec` 并在等待 `OnCastFinished` 期间下限保活，通过 `IMechanicSink.SubmitFutureHazard` 发射第 `+1/+2` 波前瞻；多塔/多分摊统一走零分配 `IMechanicSink.SubmitSlotAssignment`；`Chains`/`TetherComponent` 默认 `relativeBreakDeltaYalms = 0f`（`DurationSec = 15f`）并支持连续 `Max(breakDist, initial + delta)` 与反向 `OnUntethered` 匹配；多房间/多孤岛机制按当前房间提交精确边界与 `PlatformIslandSpec` / `AffordanceSpec`；全部 `HazardSpec` 显式填 `ActionId`。

## 3. 官方内容包 `data/packs/_official/` 覆盖现状

`data/packs/_official/`（Pack v2：`global/` 203 文件 + `duties/` 2,871 文件 = 3,074 内容文件，三层 Merkle 索引 295 文件，覆盖 1,585 条逻辑条目与 10 种角色；不含 `.bmp` 或 >1 MB 文件）：

| 资产类型 | 路径 | 当前规模与口径 |
|---|---|---|
| 单一真源索引 | `data/packs/_official/global/duties/manifest.json` | **430** 条 `entries`（**428** 条脚本副本 + 2 条深宫末层无专属脚本条目：PotD F191–200 `T607/C218`、HoH F91–100 `T785/C549`；全部相对包根路径） |
| 副本元数据 | `data/packs/_official/global/duties/metadata.json` | **430** 个副本（全量五语官方名） |
| 野外/任务/移除幻巧索引 | `data/packs/_official/global/overworld/overworld.json` | **194** 条（66 恶名精英 + 9 世界 Boss FATE + 1 金碟 + 111 任务战 + 7 `RemovedUnreal`；以官方专属 `static:overworld/registry` + `bucket-overworld` 194 条 `overworldScript` 索引，运行时受 `EnableOverworldEncounters`/`PreferBuiltInHunts`/`OverworldMaturity` 默认 `VerifiedOnly` 门控，`removed_*` 恒拒绝） |
| 深层迷宫静态数据 | `data/packs/_official/global/deepdungeon/*.json` | `trash-casts.json`（90 条小怪读条）、`traps.json`（14,176 条陷阱坐标 + 8 个显形陷阱 OID + 6 `badTraps`）、`floors.json`（40 组 floorsets / 3,920 条陷阱圈条目） |
| 单人任务战静态数据 | `data/packs/_official/global/quest-battles/*.json` | `quest-flows.json`（119 条流程 / 137 个 `interactableIds`）、`roleplay-ids.json`（187 个 Roleplay `actionIds` / 20 个 `statusIds`） |
| 多攻略 presets | `data/packs/_official/duties/<dutyKey>/strategies.json` | **27** 份（每份 3 预设 = **81** 条） |
| 标点 presets | `data/packs/_official/duties/<dutyKey>/waymarks.json` | **27** 份真实 CFC `mapId`（每份 3 预设 = **81** 条） |
| 3D 流程 JSON | `data/packs/_official/duties/<dutyKey>/flow.json` | **76** 份（`DawnContent` 76/76 全覆盖；0 `Unbounded`） |
| 非编译副本机制脚本 | `data/packs/_official/duties/<dutyKey>/scripts/*EncounterScript.cs` | **428** 组（`scripts/` 下 **449** 个 `.cs` 文件，另加 **2** 份 `duties/<dutyKey>/flow-script.cs`，共 **451** 个脚本文件） |
| 高难时间轴资产 | `data/packs/_official/duties/<dutyKey>/timeline/` | **13** 个高难副本的 `encounter.json`、`jobs/<acrId>/<dutyKey>.job.json`（273）与平铺 `P*.cs`（1,576） |
| 副本预报 | `data/packs/_official/duties/<dutyKey>/timeline/forecast.json` | **428** 份，13 份绑定副本轴，415 份仅基于现场读条 |
| 离线时间轴草稿 | `acr/config/timelines/_bmr_drafts/` | **160** 份 StateMachine `.encounter.json` 离线草稿（独立于运行时内容包 `Packs/_official`） |

**运行期行为边界**：
- NPC 修理只在当前区域搜索范围内进行，不传送寻找修理 NPC；找不到、费用未付成或窗口无法关闭时停止排本并说明原因。
- 副本内 `SelectYesno` 仅响应由流程自身交互弹出的确认框；交互前已打开、非事件占用状态出现或属于返回/复活/修理界面的确认框不触碰。
- 返回节点仅在脱战后使用返回；读条被打断时重试，限时内不可用时对写明落点的节点改为步行，否则停止并说明原因。
- 排本前可按 `FoodRefreshRemainingSec`（默认 300 秒）自动补吃所选食物；背包缺失或 30 秒内未出现进食增益时记录提示但不中断循环。
- `DutyFlowValidator` 校验传送节点 `ExpectedDestination` 到下一非传送节点水平跳距 `<= 120y`、缺 `ExpectedDestination` 报 Warning `DF_TRANSITION_MISSING_DEST`、非传送相邻节点陡峭竖直落差 `|ΔY| > 15f && |ΔY| > horizontalDist` 报 Warning `DF_LARGE_ELEVATION_STEP`。

## 4. 配套工具与数据分发

- **`tools/AEAssist4.DutyDataGen/`**：`import-bmr --format ecs-cs|legacy`（生成纯 C# `EcsEncounterModule` / `MultiBossEncounterScript`，未解析场地使用 `ArenaBoundsSpec.Unbounded()`）、`validate --data data/packs/_official`（并行 + SHA-256 缓存 Roslyn 编译、`ScriptSafetyPolicy.CreateTrustEcsPolicy()` 安全扫描与实例化校验）、`generate-from-recording`（从原始录制生成流程）、`index --pack data/packs/_official`（确定性生成 Pack v2 三层索引）与 `validate-pack --pack <dir>`（独立整包 Merkle 索引校验）。
- **`acr/tools/AEAssist4.Timeline.Validator/`**：离线时间轴校验与评测入口（逐轴 L1–L5、`validate --pack`、`audit-acr`、`eval-acr`、`verify-acr`、`export-api`、`export-capabilities`、`sync-encounter` 等）；`export-api` 跳过 `GenerateTimelineApiDocs=false` 的 `BaseClassAI`。
- **内容包运行时读取**：`EncounterHost`、`DutyFlowService`、`DutyFlowScriptHost`、`EncounterTimelineLoader` 均经 `IContentPackRuntime` 按需惰性读取官方包 `Packs/_official` 与当前角色显式授权的叠加来源（`DutyFlowService` 与 `DutyFlowScriptHost` 另支持 `DutyFlowRepos/` 第三方配置包）。详细解析规则与管理界面见 [content-packs.md](content-packs.md)。
- **`tools/AEAssist4.DutyDataGen.Lumina/`**：独立 Lumina 提取工具（仅引用 `Lumina.dll`/`Lumina.Excel.dll`，输出至 `artifacts/{obj,bin}/DutyDataGen.Lumina/`），提供 `sync-metadata` 与 `extract-flows`。
- **`tools/AEAssist4.CombatReplay/`**：三引擎离线回放与 FFLogs 闭环仿真工具（复用 `AEAssist4.Mechanics` 与宿主 DI 实例）。
- **`tools/AEAssist4.Studio/`**（入口 `open-studio.bat`，`DutyFlowModule` 顶部「打开流程编辑器」经 `DutyFlowStudioLauncher` 直达 `#tab=flow&duty=<key>`；构建至 `Output/Tools/Studio/`；参数 `--packs-dir`/`--bundled-packs-dir`/`--pack-id` 默认 `local`，`_official` 与内置 Packs 只读）：本地 `127.0.0.1` 交互式 DutyFlow 可视化编辑器与回放工作台（校验 `Host`/`Origin` 与 `X-Studio-Token`，支持 `GET /api/flow`、`POST /api/flow/validate` 与 `POST /api/flow/save`，0 Error 才原子落盘 `Packs/<packId>/duties/<dutyKey>/flow.json`）。
- **结构化战斗日志**：`combat-log-v1` 的 `cat="trust"` 全部 14 类事件均已接线（见 [combat-log-schema-v1.md](combat-log-schema-v1.md)），可用 `node tools/combat-log-analyzer.mjs diagnose <target> --focus trust` 聚合分析。

## 5. 常用验证命令

```powershell
# 纯库构建（零 Dalamud）
dotnet build src/AEAssist4.Mechanics -c Release -p:Platform=x64
dotnet build src/AEAssist4.DutyFlow -c Release -p:Platform=x64
dotnet build src/AEAssist4.Scripting -c Release -p:Platform=x64

# 离线纯数据严格校验（规范参数为包根 data/packs/_official）
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official

# 内容包逻辑索引与 pack 校验（L1–L3；不编译 1,576 份职业脚本）
dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate-pack --pack data/packs/_official
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official
node tools/check-pack-hashes.mjs
```

## 6. DutyFlow 录制器与离线生成

录制工作流为开启 `DutyFlowRecorder` 跑完副本，保存原始采样和事件到 `<territoryId>.recording.json`，再用离线工具生成可编辑的流程（亦支持直接保存 `*.flow.json`）：

```powershell
dotnet run --project tools/AEAssist4.DutyDataGen -p:Platform=x64 -- generate-from-recording --recording 42.recording.json --out 42.flow.json --report 42.report.json --route-step 8 --clear-radius 18 --max-segment 80
```

- 默认沿用录制中的入口能力；指定 `--entry-mode trust|dutysupport|dutyfinder` 时设置对应的亲信/剧情辅助器入口能力，任务搜索器保持开启。
- 按时间合并采样与事件（同毫秒内采样先于交互/手动标记事件，转场事件先于同毫秒落点采样）。路线抽稀、跨区/瞬移判断与转场落点查找使用 3D 距离，相邻节点上限与去重使用水平距离。
- 连续路线按 `--max-segment`（默认 80y）切成多个 `PullAnchor`（每段末点为节点 `Position`，段内点为 `Waypoints`），避免触发校验器 120y 的 `DF_DISCONTINUOUS_NODES`。战斗中采样不生成路线；默认 `ClearRadiusYalms = 18`（可用 `--clear-radius` 调整）。
- 校验有 Error 时仍写出流程和报告并返回退出码 1，仅有 Warning 返回 0，参数或输入错误返回 2。
- 首领交战/击杀事件写入报告的 `BossCandidates` 与警告，不自动生成 `BossArena`；需在录制中手动标记 `BossArena` 或在 Studio 中补配场地边界。
- 录制器仅自动观测经 DutyFlow 端口触发的交互；纯手动点击门、开关等物件需在录制时通过「标交互」/「标捷径」按钮补记。静止且同状态/同位置采样不重复追加，进出战斗、跨区与停止录制强制补采。

## 7. 外部 IPC 接口

插件启动后自动注册以下 `AEAssist4.*` Dalamud IPC 端点，仅使用 BCL 基元类型（`bool`、`string`），供外部插件查询机制避险状态与修改持久化配置。

| 通道名 | 签名 | 说明 |
|---|---|---|
| `AEAssist4.GetMechanicsEnabled` | `Func<bool>` | 返回机制避险总开关状态；卸载后或检测到冲突避险插件（如 `BossMod` / `BossModReborn` / `VBM`）时自动执行关断并返回 `false` |
| `AEAssist4.SetMechanicsEnabled` | `Func<bool, bool>` | 设置机制避险总开关。冲突插件存在时传 `true` 返回 `false` 且拒绝开启，传 `false` 返回 `true`；卸载后返回 `false`。值变更时归一化配置、调用 `InvalidateEpoch()` 并落盘，同值幂等返回 `true` |
| `AEAssist4.GetMechanicsControlMovement` | `Func<bool>` | 返回允许控制移动开关状态（卸载后返回 `false`） |
| `AEAssist4.SetMechanicsControlMovement` | `Func<bool, bool>` | 设置允许控制移动开关。冲突插件存在且传 `true` 时返回 `false`；卸载后返回 `false`。值变更时归一化、调用 `InvalidateEpoch()` 并落盘，同值幂等返回 `true` |
| `AEAssist4.GetMechanicsConfig` | `Func<string>` | 返回包含全部 19 个可写常用配置字段的 JSON 对象（卸载后返回 `"{}"`；读取前若检测到冲突插件会同步自动关断）：`enabled`、`controlMovement`、`radarEnabled`、`sceneGuideEnabled`、`showFuturePathSegments`、`showKnockbackChevrons`、`showTraversalGuides`、`showBossHitboxRings`、`autoSprintEnabled`、`autoApproachTargetInCombat`、`enableTimelineChoreography`、`autoInteractInCombat`、`autoUseMechanicDutyActions`、`asyncSolverEnabled`、`mobilityPolicy`（`int` `0–2`：`0=Conservative`、`1=Aggressive`、`2=Disabled`）、`activeStrategyProfileId`（归一化字符串，如 `"Game8"` / `"Moogle"` / `"WildUnified"` / `"NaPf"`）、`enableOverworldEncounters`、`overworldMaturity`（`int` `0–2`：`0=VerifiedOnly`、`1=IncludeContributed`、`2=IncludeAllWip`）、`preferBuiltInHunts` |
| `AEAssist4.SetMechanicsConfig` | `Func<string, bool>` | 接收 JSON 对象执行局部更新（Merge Patch），键名大小写不敏感。布尔字段严格校验 JSON 布尔值；`mobilityPolicy` 与 `overworldMaturity` 支持整数 `0–2` 与枚举名字符串；`activeStrategyProfileId` 须为非空白字符串并自动归一化。全量校验任一非法（含未知键）、卸载后或冲突插件存在且试图将 `enabled`/`controlMovement`/`radarEnabled` 置为 `true` 时原子返回 `false`；合法且有变化时一次性归一化、调用 `InvalidateEpoch()` 并落盘，无变化时幂等返回 `true` |
| `AEAssist4.GetMechanicsState` | `Func<string>` | 返回运行状态与嵌套 `config` 对象的 JSON（卸载后返回 `"{}"`）：`enabled`、`controlMovement`、`effectivelyActive`、`isTakeoverConfigured`、`mode`（`"ConflictBlocked"` / `"Idle"` / `"Takeover"` / `"VisualAssist"`）、`pluginConflictBlocked`、`conflictingPlugin`、`territoryId`、`dutyKey`、`activeStageId`、`activeStrategyId`、`isBossEngaged`、`activeHazardCount`、`takeoverActive`、`takeoverReason`、`arbiterOwner`、`asyncThreadRunning`、`mobilityPolicy`、`mobilityPolicyName`、`overworldMaturity`、`overworldMaturityName`、`config` |

ACR 自绘页签与独立面板通过 `context.MechanicsControls` 使用同一配置 schema；它与 IPC 共用 `MechanicsControlService` 的校验、冲突保护和持久化逻辑，不通过 ACR 字符串消息 IPC 绕行。显示细项只控制后续路线、击退箭头、穿越引导和首领判定圈，不改变 `controlMovement`。面板写入受当前 Draw、会话及单次绘制写入保护；读取配置许可与实际 `takeoverActive` 应分开显示。
