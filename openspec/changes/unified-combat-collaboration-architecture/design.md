## 1. 背景、目标与硬约束

本设计针对 AEAssist4 中四个核心子系统的协同架构重构：**机制避险与统一移动**、**宿主调度与契约桥接**、**ACR（以黑魔 BLM 与武士 SAM 为标杆）**、**时间轴（副本机制轴与职业对策轴）**。

### 1.1 终极目标

1. **最少但必要的移动、背对与转向**：在保证零可避免受击的前提下，压低多余行走距离、无效背对停手时长与不必要的转身。
2. **最大化持续输出比率（uptime）**：保住读条/滑步窗、黑魔纹停留、近战身位缝与脱离期 GCD 覆盖率，避免宿主拦截后白空一帧。
3. **人类高手级的规划能力**：不仅能即时躲避眼前 AoE，还能结合未来 5–60s 的副本节奏统筹瞬发/位移/减伤/爆发与循环相变。

### 1.2 不可违背的工程底线

任何重构方案均不得突破以下已在仓库内验证的硬约束：

| 约束 | 出处与口径 |
|---|---|
| **ACR 热路径零堆分配（`0.00 B/frame`）** | `acr/AGENTS.md:33-37`、`acr/test/AEAssist4.CombatRoutine.Benchmarks` 门禁（`cap <= 32` 零分配档位不允许触发任何 GC）。 |
| **生产单线程与唯一后台求解线程** | `AEAS0010`/`AEAS0011` 强制生产代码单线程；仅 `AsyncTacticalComputeHost` 允许 1 条三缓冲后台求解线程（`src/AEAssist4.Mechanics/Async/AsyncTacticalComputeHost.cs:11-20`），严禁在主线程 `Join`。 |
| **`AEAssist4.Mechanics` 纯库边界** | `src/AEAssist4.Mechanics/AGENTS.md:1-41`：`net10.0` 纯库，零 Dalamud、零 Roslyn、零 Core、零全局共享黑板、零 `SetPos`、无 JSON 机制规则表。 |
| **宿主 / ACR 跨半隔离与独立 ABI** | 根 `AGENTS.md` 全仓约定 #10：`src/`/`test/`/`tools/` 不引用 `acr/`；`AEAssist4.CombatRoutine.Contracts` 零反向依赖。 |
| **已证伪规划路线禁区** | `acr/docs/ai-acr/negative-results.md:1-47`：重型 `PlannerState`（~7 KB）与闭式期望估值体系因零威力动作无法打分竞争及数百 B/帧分配已被淘汰；整策略 CART 蒸馏在 `eval-acr` / 19 格 `audit-acr --grid` 上显著崩塌（MNK `353.77` vs `429.98 rPPS`、BLM `316.13` vs `415.56 rPPS`）。唯一存活路线是「纯优先级 + ≤64 B 栈上紧凑微搜索/不变量」。 |

---

## 2. 现状全景审计（带精确源码定位）

### 2.1 机制避险与统一移动

当前管线由 `MechanicsCoordinator` 编排五段流程（`src/AEAssist4/Modules/Mechanics/MechanicsCoordinator.cs:291-425`）：

1. **Pre-Target 感知**（`src/AEAssist4/Modules/Mechanics/EncounterPerceptionPipeline.cs:264-650`）：运行 441 个编译期 C# `IEncounterScript`/`EcsEncounterModule` 脚本（覆盖 420 个副本）与 `AutoHazardSensor.SenseHazards`（`src/AEAssist4/Modules/Mechanics/AutoHazardSensor.cs:148-250`，识别敌方读条、头标、连线、MapEffect、`Action.VFX == 25u` 自动背对，按 3 桶 ID 去重），叠加 `DynamicFloorSampler`、`RuntimeDeathwallLearner`、`BossArenaGate`。
2. **目标与约束构建**（`src/AEAssist4/Modules/Mechanics/CombatObjectiveBuilder.cs:416-1350`）：整合 `KnockbackArbitrator`、`CooperativeHazardResolver`（SRD 三态）、`CombinatorialSlotSolver`（最多 8 阶段匈牙利分配）、`HardConstraintBuffer`、`CombatValueField`、`PhaseChoreographyPlanner`（`CombatObjectiveBuilder.Choreography.cs:13-163`，读取 12 个高难本 `strategies.json` 编舞，提前 6–7s 激活 `SoftDrift`）、`MeleePositionalFeasibilityEvaluator`、`GlobalTrueNorthPlanner`（`CombatObjectiveBuilder.cs:966-1208`）以及 `BuildMobilityOptions`（`CombatObjectiveBuilder.Mobility.cs:29-310`）。
3. **分层异步求解**（`src/AEAssist4.Mechanics/Planner/TacticalPipelineKernel.cs:9,43-350,518-650`、`src/AEAssist4.Mechanics/Solver/HybridAvoidanceSolver.cs:260-350,860-1100`）：默认 `AsyncSolverEnabled = true`（`src/AEAssist4/Config/MechanicsSettings.cs:205`），主线程由 `SyncRealtimeGuard.Evaluate` 守卫（`src/AEAssist4.Mechanics/Async/SyncRealtimeGuard.cs:96-98,175-419`，含 `MaxTrackingDeviationYalms = 0.60y`、`150ms` 过期回退、`0.30s` 紧急反射）。法系/治疗开启 4 态 TurretMode（`TurretHold` / `SlidecastRatchet` / `PlannedInstant` / `EmergencyBreak`，`HybridAvoidanceSolver.cs:955-1035`）；非炮台读条职业仅在“当前正在读条”时避免非紧急断条（`HybridAvoidanceSolver.cs:925-954`）。
4. **五系统执行桥**（`src/AEAssist4/Modules/Mechanics/TacticalActuationBridge.cs:232-505,787-835`）：依次经过 `MechanicsActuationCoordinator`、`StopAndGuardGateSystem`、`MobilityFsmSystem`、`SprintReservationSystem`、`WalkAndFacingArbiterSystem` 与 `WorldHintsAndEdgeLogSystem`（`WorldHintsAndEdgeLogSystem.cs:19,474-560`，安全停留上限 `10.0s`；`MechanicsSolverHintsAdapter.cs:143-155,212-247,397-595` 封装 `CasterMobilityHints` 与 `15_000ms` 视野 `MovementPlanIntent`）。
5. **统一运动执行**（`src/AEAssist4/Modules/Movement/MovementService.cs:195-380`、`src/AEAssist4/Modules/Movement/MovementArbiter.cs:59-62,165-193,351-1060`）：严格按 `UserManualOverride`（0.4s 迟滞） > `TransitLockout/GameControl` > `MicroSolver`（0.5s 清除保持；炮台 0.15s） > `ExternalFacing` > `CombatPositioning` > `MacroNavex` > `Idle` 仲裁，经 `IMemApiMovement`（`RMIWalk`）执行；滑步窗口 `SlidecastWindowMaxMs = 450ms`，`StopFlushMarginMs` 默认 `60ms`（35–100ms）。

**当前前瞻边界**：`TacticalPipelineKernel.DefaultLookaheadHorizonSec = 4.8s`（`TacticalPipelineKernel.cs:9`），`L0HorizonSafeSec = 6.0s`；441 个副本脚本中仅 **31 个**直接调用 `SubmitFutureHazard`，仅 **1 个**使用分支状态，仅 **6 个**使用 `EncounterStateMachine`。绝大多数危险与全屏/死刑提示仍是反应式触发。

### 2.2 宿主调度、每帧顺序与契约桥接

```mermaid
flowchart TD
    subgraph P5["P5 CombatRoutine 主循环 (当前存在多处 1 帧因果倒置)"]
        direction TB
        S52["5.2 Timeline 仅预同步 PhaseState / 8s HP 转场预报"]
        S53["5.3 EncounterPerceptionPipeline (441 脚本 + AutoHazardSensor)"]
        S54["5.4 预选目标 WorldHints (内置模式读第 N-1 帧结果)"]
        S55["5.5 TargetSelectorService 选目标"]
        S57["5.7 MechanicsCoordinator 求解 (读第 N-1 帧 ACR/时间轴指令)"]
        S58["5.8 WorldHints 刷新 (融合 Mechanics / 停手状态)"]
        S59["5.9 Cast 管理 / MovementHoldCasts / SyncStopFlush (读第 N-1 帧 P11)"]
        S510["5.10 TimelineSessionCoordinator.Tick (派发指令/租约/选目标覆盖)"]
        S511["5.11 CombatScheduler -> ACR -> Commit (ValidateLive 失败零回退)"]
        S52 --> S53 --> S54 --> S55 --> S57 --> S58 --> S59 --> S510 --> S511
    end

    P10["P10 DutyFlow (宏观 3D 寻路)"]
    P11["P11 MovementArbitration (MovementArbiter 实际移动/StopFlush/面向)"]

    S511 -->|"第 N 帧写入 MoveCommitment / PositionalPlan / MobilityLease"| P11
    P10 --> P11
    P11 -.->|"延迟 1 帧回传至下一帧 5.7 / 5.9"| S57
```

关键源码锚点：
- 全局优先级：`src/AEAssist4/Config/UpdatePriorities.cs:6-26`（`P3 MemApiActionTracking` → `P5 CombatRoutine` → `P10 DutyFlowFrameUpdate` → `P11 MovementArbitration`）。
- P5 主流程：`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.cs:1118-1767`（预同步 `1252-1270`、Pre-Target `1273-1274`、预选目标 hints `1292-1315`、`ApplyTargetSelection` `1319-1335`、`ICombatFrameConsumer` `1346-1378`、Post-consumer hints `1380-1445`、Cast/AA/StopFlush `1487-1546,1987-2355`、`TimelineSessionCoordinator.Tick` `1600-1616`、`CombatScheduler.ExecuteFrame` `1694`）。
- 目标选择：`src/AEAssist4/Modules/TargetSelector/TargetSelectorService.cs:204-520`。
- 15 级动作仲裁瀑布流与门控：`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatScheduler.cs:240-250,826-1150,2273-2277`、`ExecutionWindowGates.cs:59-111`、`CombatRoutineService.Execution.cs:987-1189`（`SuppressTargetFacingActions` 拦阻所有非自身 ObjectId/Location 技能）。
- 契约面：`WorldHints.cs:34-216`、`CasterMobilityHints.cs:45-124`（88 B）、`MovementPlanIntent.cs:122-260`（112 B）、`MeleePositionalFeedback.cs:109-220`（40 B）、`CasterMoveCommitment.cs:29-92`、`MeleePositionalPlan.cs:149-373`、`MobilityLease.cs:10-213`、`CompositeWorldHintsProvider.cs:91-257`、`IWorldHintsProvider.cs:29,57-73`（非独占合并时丢失 `CasterMobility`/`MovementPlan`/`MeleePositional`/伤害倒计时）。
- 服务白名单：`CombatRoutineHostAbilitiesFacade.cs:376-403`（`ITimelineBlackboardRead` 未列入白名单，ACR 无法直读脚本空间/分支状态）。
- 宿主内孤立信号：`ForbiddenDirectionsNextInMs`（`IWorldHintsProvider.cs:29`）与 `KnockbackAtMs`（`CombatRoutineService.cs:1541,2595-2672`）未透出至 ACR 的 `WorldHints`。

### 2.3 黑魔（BLM）与武士（SAM）ACR

| 维度 | 黑魔（`AEAssist.ACR.BlackMageAI`） | 武士（`AEAssist.ACR.SamuraiAI`） |
|---|---|---|
| **注册通道与控制面** | 4 通道（`Pull`/`Always(IdleOgcd)`/`Gcd`/`Ogcd`）、15 命令（含 12 个 `blm.*` 炮台/位移指令）、12 个 live `blm.*` facts（`BlackMagePackageEntry.cs:40-156`、`BlackMageCommands.cs:15-408`） | 仅 2 通道（`Gcd`/`Ogcd`，**无 `IdleOgcd`**）、4 个通用减伤/真北/防击退命令、1 个 `melee.desired_positional` fact（`SamuraiPackageEntry.cs:34-89`、`SamuraiCommands.cs:11-52`） |
| **决策内核** | 纯优先级（`BlackMagePolicy.cs:112-286`、`BlackMageGcdRules.cs:51-82`、`BlackMageOgcdRules.cs:15-38`）+ 仅斩杀/转场前 ≤6 GCD 触发的 56 B 栈上精确 DFS（`BlackMageMicroRollout.cs:31-168,385-460`） | 纯优先级（`SamuraiGcdRules.cs:35-48`、`SamuraiOgcdRules.cs:39-49`）+ 60 B `SamuraiMicroRollout` 确定性启发式（`SamuraiMicroRollout.cs:241-399`，无树搜索）；`SamuraiResidualOverride` 生产默认关闭（`_ruleCount == 0`） |
| **移动/读条协作** | 读 `MovementPlan` 算瞬发储备与 1–4 步滑步链（`BlackMageTracker.cs:856-1354`），写 **1 步** `CasterMoveCommitment`（`StopFlushMarginMs=60`）；自动管理黑魔纹/魔纹步/魔纹移步/以太步（`BlackMageOgcdRules.cs:97-340,769-858,1485-1507`） | **0 处读取 `MovementPlan`**；居合/奥义被动二元跳过（`SamuraiContext.cs:54-58`、`SamuraiGcdRules.cs:145,180,219,250`）；发布 8 步 `MeleePositionalPlan` 并协同明镜重排与早开真北（`SamuraiPolicy.cs:155-513`、`SamuraiOgcdRules.cs:417-557,701-735`）；**`IsCastGcd`（`SamuraiPolicy.cs:264,656`）未接入 `MovementService` `StopFlush`** |
| **脱离 / 上天 / 减伤** | 含 `UmbralSoulNoTarget` 与 `TransposeTargetLost`（`BlackMageGcdRules.cs:99-111`、`BlackMageOgcdRules.cs:71-89`）；但 `ReadWorldDowntimeMs` 在 `Timeline.FightEndMs` 已知时忽略 `WorldHints.NextDowntimeInMs`（`BlackMageContext.cs:945-950`）；默认 `BlmTurretMode.Conservative`（`BlackMageTracker.cs:298,370,790,846`）在副本中禁用进攻即刻与非防溢出三连（`BlackMageOgcdRules.cs:1150-1190`） | `MeleeEngagementTracker`（`MeleeEngagementTracker.cs:66-123`）仅后向统计；含 `GyotenGapClose` 与 `HagakureConvert`，心眼/天眼通自动换 10 剑气（`SamuraiOgcdRules.cs:103-172`）；**生产规则从不自动打 `Yaten` 或 `Meditate`**（仅离线停用 `SamuraiResidualOverride.cs:729-745` 含对应 opcode） |

### 2.4 时间轴系统（副本机制轴 + 职业对策轴）

- **副本机制轴（`.encounter.json` schema v4）**：`TimelineSchedule`（`TimelineSchedule.cs:7-125`）、`TimelineEncounterEvent`（`TimelineEncounterEvent.cs:74-251`）、18 种触发器的 `TimelinePhaseGraph`（`TimelinePhaseGraph.cs:16-70,610-967`）、`EncounterPhaseTracker` 漂移纠偏（`EncounterPhaseTracker.cs:12-450`）、`TimelineDowntimeForecaster`（HP 斜率转场预报上限 `EtaCapMs = 8_000` ms，`TimelineDowntimeForecaster.cs:10-290`）。**缺失**：无移动距离/持续时间、近战脱离距离/时长、背对/停手/热病或空间几何语义。
- **职业对策轴（`.job.json` + `ITimelineJobScript`）**：`ITimelineJobPlan.cs:7-156` 与 `ITimelineJobContext.cs:35-166` 提供了丰富的控制面（炮台预站位/停留策略、位移租约、真北规划、`FaceAway` 等），由 `TimelineSessionCoordinator.cs:290-303,416-580,760-905` 执行并维护 `_mitigationCoveredEvents`（`TimelineInterpreter.cs:109`）。
- **全仓基线覆盖核验**：扫描 `acr/config/timelines/_baseline/` 全部 **1,915** 个文件（含全部 **13** 份 `.encounter.json`）：
  - `positionalLocks`、`ITimelineEncounterScript`（`scripts[]`）、`SetTurretPrePosition`、`SetTurretHoldPolicy`、`GrantMobilityLease`、`PlanTrueNorthWindow`、`FaceAway` 全部为 **0 调用**。
  - 唯一深度干预循环的基线脚本是绝伊甸黑魔（`acr/config/timelines/_baseline/jobs/ultimate/ai.blm/scripts/fru/P01_P1.cs`–`P05_P5.cs`），完全依赖手工写死 `AtPhaseTime` 回调下发 `blm.reserve_instants` 等定制指令。

---

## 3. 六大结构性病灶深度剖析

| # | 病灶 | 精确源码证据 | 对实战体验 / DPS 的伤害 |
|---|---|---|---|
| **1** | **三套割裂的“副本真相”** | `data/duties/scripts/`（441 反应式脚本，仅 31 个发 `FutureHazard`） vs `strategies.json` 编舞（12 本） vs `.encounter.json`（13 本）；`TimelineSchedule.Events` 未桥接到 `WorldHints` 全屏/死刑倒计时；`WorldHintsAndEdgeLogSystem.BuildHintsContext` 未填充 `StochasticMoveProb` / `StochasticMoveDemandCvarGcds`（`MechanicsSolverHintsAdapter.cs:143-155`）。 | 黑魔无法预判 20–30s 黑魔纹安全停留与中期瞬发需求，武士无法预判 20–45s 中途上天前的闪/彼岸花对齐与近战脱离窗；预报视野卡死在 0–5s 反应层。 |
| **2** | **全局 1 帧因果倒置 + 拒绝零回退** | `TargetSelector`（`CombatRoutineService.cs:1333`）与 `MechanicsCoordinator`（`:1368`）先于 `TimelineSessionCoordinator.Tick`（`:1604`）；P5（`:2274-2355`）读 P11 上一帧 `_movementArbiter`（`UpdatePriorities.cs:23`）；`CombatScheduler.cs:826,2273-2277` 在 `ValidateLive` 失败后直接空过本帧。 | 指令与策略迟到 1 帧；800ms 起步锁存与 `StopFlush` 易在边界乒乓；一旦候选动作因背对/超距/踩雷被拒，本帧直接丢 GCD/oGCD。 |
| **3** | **背对与移动“过早、过远、一刀切”** | ① `WalkAndFacingArbiterSystem.TrySolveObliqueGazeFacing`（`:302`）**0 生产调用**（仅单测调用），生产使用 `DefaultGazeForbiddenHalfAngleRad = 0.40π`（`±72°`，`CombatObjectiveBuilder.cs:147`）且 `WorldHintsAndEdgeLogSystem.cs:479` 无条件令 `SuppressTargetFacingActions = objective.FacingPreLockActive`；<br>② `HybridAvoidanceSolver.cs:1026-1035` 在 TurretMode 未读条且滑步链放不下时掉入 `R2 PlannedInstant`，令 `timeUntilMove = 0f` 且 `HoldCasts = true`（`MechanicsSolverHintsAdapter.cs:245-247`），无视 `slackSec > 2.0s`；<br>③ **`MaxCastTimeMs` 滑步语义分裂**：R0/R1 与正在读条分支已加 `+ slideWin`（`:946,1003,1012`），但非读条近战分支（`:949`）与 `ExpectedSafeDwellAtCurrentMs <= 4s` 截断分支（`MechanicsSolverHintsAdapter.cs:229-234`）遗漏滑步；<br>④ 非炮台职业未读条即刻出发，叠默认 `ExtraSafetyClearanceYalms = 1.0f`（`MechanicsSettings.cs:70`）与静态 `150ms` RTT（`MechanicsSettings.cs:208`）。 | 侧方背对眼白白封死全对目标技能；明明够打完读条却被迫提前切瞬发/断条；1.0s 安全停留误锁死武士 1.3s 居合；多走 ≥1 码易出近战圈/黑魔纹边缘。 |
| **4** | **位移归属撕裂 + 自发位移误触发护栏** | 未授租约时黑魔 AM/BTL 降级为 `IsSurvivalOnly`（`CombatObjectiveBuilder.Mobility.cs:171-225`），武士晓天/夜天受 `Conservative` 拦截；ACR 自发位移跳变 > `0.60y` 直接触发 `SyncRealtimeGuard` 的 `TrackingDeviationFallback`（`SyncRealtimeGuard.cs:96-98`），清空承诺轨迹并压制疾跑（`TacticalActuationBridge.cs:386`）。 | 既不能按真实收益共用位移技能，ACR 自己打一次以太步/晓天反而把机制规划器打回冷启动急停。 |
| **5** | **黑魔与武士的“反高手”硬伤** | 黑魔：`BlmTurretMode.Conservative` 在 `CasterMobility.IsAvailable && !PlanAllDowntime && !IsDummy && FightRemainingMs > 12s` 下**禁用全部进攻即刻**，并对三连禁用非防溢出消费（仅保留 `WillCap(Triplecast, max(7.5s, capGuard))` 逃生阀，`BlackMageOgcdRules.cs:1165-1190`）；`ReadWorldDowntimeMs` 忽略 `WorldHints.NextDowntimeInMs`（`BlackMageContext.cs:945-950`）；`CasterMoveCommitment` 仅报未来 1 发读条。<br>武士：无视 `MovementPlan`、`IsCastGcd` 未接 `MovementService.cs:306-318` 的 `StopFlush`、无脱离时长预报、无 `IdleOgcd` 自动 `默想`、生产规则无自动 `夜天`。 | 黑魔在 30s 木桩窗白丢冰 1 即刻冰 3 与双插窗口，也无法让机制预走位对齐天然瞬发；武士居合易受运动干扰、脱离期只会干等或乱打未强化燕飞。 |
| **6** | **命令式职业时间轴不可扩展** | `fru/P01_P1.cs`–`P05_P5.cs` 硬写 `AtPhaseTime -> blm.reserve_instants`；其余基线本几乎空白。 | 随队伍 DPS 浮动、随机机制分支与 23 职业组合爆炸，手工硬编码无法维护。 |

---

## 4. 目标架构与五大破坏性重构支柱

核心思想：**用「统一运行时未来预报（`EncounterForecast`） + 对称双向意图契约（`RotationIntentPlan`） + 双速同帧因果闭环 + 零分配双层循环规划」替代“私下递迟到纸条 + 时间轴硬写技能”。**

### 4.1 重构后架构图（双速同帧因果闭环）

```mermaid
flowchart TB
    subgraph L1["层 1：统一预报融合总线 (Host Fusion Bus)"]
        direction LR
        M06["0~6s 精确几何/运动学切片<br/>MechanicsForecastExtractor (复用441脚本) + strategies.json"]
        T60["5~60s 语义/随机分布切片<br/>Encounter Timeline v5 (prob / P90 / disengageRange)"]
        BOSS["Boss HP 斜率 + PhaseSync 实时转场/击杀 ETA"]
        M06 --> FUSE["EncounterForecast<br/>(版本化只读 Span 视图, 0 B/帧)"]
        T60 --> FUSE
        BOSS --> FUSE
    end

    subgraph L2["层 2：双速同帧因果主循环 (消除 P5/P11 割裂)"]
        direction TB
        S1["Step 1 感知与战略同步<br/>原生事件 + P95/P99 RTT -> Timeline 指令段前移 -> 副本感知"]
        S2["Step 2 TargetSelector<br/>同帧新鲜优先目标 / 安全弧段 / 反伤状态"]
        S3["Step 3 空间前沿 + 护栏探针<br/>消费后台 Async 轨迹 + SyncRealtimeGuard + O(1) 安全/停留/弧段探针<br/>输出 ActionConstraintField"]
        S4["Step 4 ACR 零分配双层规划<br/>Tier-1 事件驱动预算器 + (可选) Tier-2 栈上 4~6 GCD 微搜索<br/>输出 RotationIntentPlan (TopK<=3 + PlannedGcdStep[8] + 4级位移报价)"]
        S5["Step 5 CombatScheduler 提交<br/>约束级 Top-K 同帧回退 + SelfInitiatedTeleportEvent 重锚"]
        S6["Step 6 同帧战斗运动仲裁 (原 P11 并入 P5 尾部)<br/>Lazy-Deadline / 方向弧段合法化 / 统一 StopFlush (含 SAM 居合)"]
        S1 --> S2 --> S3 --> S4 --> S5 --> S6
    end

    FUSE --> S3
    FUSE --> S4
    S4 -.->|"仅 GCD 边界/阶段变更按稳定边缘哈希提交异步 SIPP 重算"| M06
```

### 4.2 支柱 1：统一运行时预报融合总线（物理层渐进收敛至单一内容包）

- **边界约束决策**：不强行合并 441 个 C# 副本脚本的内部逻辑，也不允许任何 `.csproj` 产生跨半引用（宿主不引用 `acr/`，`AEAssist4.Mechanics` 保持零 Dalamud/Core 纯度）。物理目录从旧的双根（`data/duties/` + `acr/config/timelines/_baseline/`）按第 5 节规范渐进收敛至非编译内容层 `data/packs/_official/duties/<category>/<dutyKey>/`，由 C# 脚本（`Encounter.cs` / `Strategy.cs`）承载机制流程、阶段状态机与编舞逻辑，JSON 仅承载 `duty.meta.json` / `waymarks.json` / 可选 `encounter.events.meta.json` 等纯元数据。
- **双源运行时融合**：新增宿主侧 `EncounterForecastFusionService` 与 `MechanicsForecastExtractor`：
  - **0–6s 精确切片**（覆盖全部 441+ 副本）：无感投影现有 `EcsEncounterModule` / `AutoHazardSensor` / `MultiWaveLookahead` / `strategies.json`（迁移后为 `Strategy.cs`）编舞结果。
  - **5–60s 语义与随机分布切片**（仅在高难极神/零式/绝本补充）：过渡期 `.encounter.json` 升级至 **v5**，终局形态由 `Encounter.cs`（可引用工具生成的 `encounter.events.meta.json`）直接发射面向输出决策的语义分布注解（统一使用唯一 `dutyKey` 与 `phaseId`）：
    - `MoveDemand`：`startMs`、`deadlineMs`、`distMin`、`distExpected`、`distP90`、`continuousRequired`、`prob`
    - `DisengageWindow`：`startMs`、`endMs`、`maxSafeRangeYalms`、`prob`
    - `StationDwellEnvelope`：`currentAnchorSafeProb30s`、`retraceNeededInMs`
    - `ControlConstraint`：`Gaze | Stillness | Pyretic | Knockback`、`startMs`、`snapshotMs`、`sourceKind`
    - `DamageEvent`：`impactMs`、`Raidwide | TankBuster | GuaranteedSelfHit`（补齐时间轴伤害向 `WorldHints` 的断层）
    - `PositionalLock` 与 `Untargetable`（与 `TimelineDowntimeForecaster` HP 斜率动态融合，取消 8s 硬截断误导）
- **Job Timeline 瘦身**：保留团队级战略覆写（团辅窗口调整、团减/牵制/雪仇分配、防击退/疾跑协作、开荒特殊约束如“为救人强留即刻”），迁移为 `jobs/_party.cs` + 可选 `jobs/<acrId>.cs`，逐步退场命令式 `AtPhaseTime` 循环微操、冗余 `.job.json` 空壳与基线 0 调用的空间/身位 API。

### 4.3 支柱 2：双速同帧因果管线重排

1. **拆分 `TimelineSessionCoordinator.Tick`**：指令与策略同步段前移至 `TargetSelector` 与 `MechanicsCoordinator` 之前，使 `RequestTarget`、爆发/减伤、策略覆写同帧生效；仅将读取 ACR `SetFact` 的后置观察者保留在 ACR 之后。
2. **战斗态 `MovementArbitration` 并入 P5 尾部**：原 P11 仅保留非战斗/暂停态的 `DutyFlow` 宏观寻路与手动兜底；战斗态下在 `CombatScheduler.Commit` 后立刻完成本帧运动与面向裁决，消除跨帧乒乓与 800ms 起步锁存滞后。（注：`StopFlush` 仍依赖 `PlannedGcdStep` 中的下一发读条预报提前 1 帧开始减速，以配合 FFXIV 在 `UseAction` 帧校验移速。）
3. **异步求解与同步护栏双速解耦**：`AsyncTacticalComputeHost`（0.5–4ms SIPP）绝不在主线程 `Join`；仅在 **GCD 边界 / 阶段切换 / 突发新危险** 时经稳定边缘哈希提交重算（防止 ACR 每帧微调引发 `PreemptionEdgeHash` 抖动）。主线程只消费最新 `CommittedTrajectoryPlan` + `SyncRealtimeGuard` + O(1) 探针生成当帧约束。
4. **约束级 Top-K 同帧回退**：ACR 决策保持纯读，副作用提交推迟到 Post-Commit；`CombatScheduler.Commit` 接收 `TopKIntents[3]`，**回退白名单**限定为宿主环境约束拒绝（`WindowUnavailable`/背对、`OutOfRange`、`DashUnsafe`、`CastHeld`）；**回退黑名单**包含 `AnimationLock`、`GcdNotReady`、`InsufficientResource`，严禁因时序未就绪回退打乱正常循环。
5. **新增 `SelfInitiatedTeleportEvent(expectedLandingXZ, nowMs)`**：ACR 自行提交以太步/魔纹步/晓天/夜天时，调度器立即通知 `SyncRealtimeGuard` 重锚预期落点，消除 `0.60y` 偏差导致的误急停与疾跑压制。

### 4.4 支柱 3：Contracts vNext 对称契约与模块增删表

为避免膨胀 `in CombatFrame` 值类型（`CombatFrame.cs:7-91`），`EncounterForecast` 与 `ActionConstraintField` 均以**版本化只读 Span 视图/句柄**传入（`0.00 B/frame`）。核心结构草案如下：

```csharp
// 下行视图 1：0~60s 统一未来预报（由 Host Fusion Bus 生成，按 Version 驱动 ACR Tier-1 缓存）
public readonly ref struct EncounterForecastView
{
    public readonly int Version;
    public readonly ReadOnlySpan<ForecastMoveDemand> Moves;
    public readonly ReadOnlySpan<ForecastDisengageWindow> Disengages;
    public readonly ReadOnlySpan<ForecastControlWindow> Controls;      // Gaze/Stillness/Pyretic/KB
    public readonly ReadOnlySpan<ForecastDamageEvent> Damages;         // Raidwide/TB/GuaranteedSelfHit
    public readonly ReadOnlySpan<ForecastDowntimeWindow> Downtimes;    // 含 HP 斜率动态修正
    public readonly ReadOnlySpan<ForecastPositionalLock> PositionalLocks;
    public readonly int SafeDwellAtCurrentMs;                          // 扩展至 30_000ms
    public readonly float StationSafeProb30s;
    public readonly bool CanHardcastAt(int relMs, int castMs, int slidecastCreditMs);
    public readonly bool IsTargetableAt(int relMs);
}

// 下行视图 2：本帧精确可执行约束（消除 MaxCastTimeMs 语义分裂与一刀切面向禁令）
public readonly struct ActionConstraintField
{
    public readonly int MaxStationaryMs;                // 纯原地安全驻留时间
    public readonly int EffectiveSlidecastCreditMs;       // 动态保守滑步信用
    public readonly int MaxCastTimeMs;                    // = MaxStationaryMs + EffectiveSlidecastCreditMs（显式定义）
    public readonly int GazeSnapshotInMs;                 // -1 表示无背对
    public readonly int KnockbackInMs;                    // -1 表示无击退
    public readonly FacingArcMask ForbiddenFacingArcs;    // 位图/区间弧段，替代单一 bool
    public readonly bool TargetBearingInForbiddenArc;     // 结合 AutoFaceTarget 判定能否放对目标技能
    public readonly bool MustCancelCurrentCast;
    public readonly MobilityGainReport MobilityGain;      // 机制估算走位耗时/距离节省
}

// 上行契约：统一替代 MoveCommitment + PositionalPlan + MobilityLease
public struct PlannedGcdStep // 固定 8 槽 inline buffer
{
    public int EtaMs;
    public int CastMs;                  // >0 即统一接入 StopFlush（同时覆盖 BLM 与 SAM 居合/奥义）
    public int RangeYalms;              // 3 / 6 / 8 / 25
    public PositionalSide RequiredSide;
    public byte CanDelayGcds;
    public GcdStepFlags Flags;          // FreeInstant | BurstCritical | WeaveCongested | Reorderable
}

public enum MobilityOfferTier : byte { FreeUtility, CheapUptime, ExpensiveBurst, SurvivalOnly }
```

| 现有模块 / 契约 | 变更动作 | 目标落位 |
|---|---|---|
| `CasterMobilityHints` + `MovementPlanIntent` + `MeleePositionalFeedback` + `TimelineDowntimeForecast` + 碎片化 `WorldHints` 字段 | **合并重构** | `EncounterForecastView` + `ActionConstraintField` |
| `ICasterMoveCommitmentChannel` + `IMeleePositionalPlanChannel` + `IMobilityLeaseChannel` | **合并退场**（过渡期由 `LegacyChannelAdapter` 映射） | `RotationIntentPlan`（`TopKIntents[3]` + `PlannedGcdStep[8]` + `MobilityOffers[4]` + `StationAnchorIntent`） |
| `WalkAndFacingArbiterSystem.TrySolveObliqueGazeFacing` | **重构接入** | 方向弧段合法化 + `AutoFaceTarget` 安全守卫 |
| `strategies.json` `choreography` | **渐进退场** | 并入 `EncounterForecastFusionService`（消除双头维护） |
| `AtPhaseTime -> blm.reserve_instants` 等基线硬编码脚本 | **退场** | 由 BLM Tier-1/Tier-2 基于 `EncounterForecast` 自动涌现 |
| `DutyFlow` | **保持隔离** | 维持纯副本进退与非战斗宏观寻路 |

### 4.5 支柱 4：最少但必要移动、背对与面向精修

1. **斜视背对与方向弧段合法化**：将 `DefaultGazeForbiddenHalfAngleRad` 从 `±72°`（`0.40π`）校准至 `±50–55°`（FFXIV 服务端实际约 `±45°` + 面向发包余量），接线 `TrySolveObliqueGazeFacing` 并废除无条件 `SuppressTargetFacingActions`（详见第 7 节红线 1）。
2. **全职业统一 Lazy-Deadline 延迟出发**：
   - 修复 `HybridAvoidanceSolver.cs:1026-1035` `R2 PlannedInstant` 在未读条且滑步链放不下时把 `timeUntilMove` 归零的断崖：当 `slackSec` 足以容纳一发读条（+ 安全余量）时，维持 `TurretHold` 允许打完该读条再切瞬发走位。
   - 非炮台职业（含武士）接入同一延迟出发策略：有充足冗余时，把微调/逃离绑定到 `PlannedGcdStep[8]` 中的天然瞬发 GCD、滑步窗或读条结束后一次性走完。
3. **语义统一与防叠加安全预算**：
   - 明确拆分 `MaxStationaryMs` 与 `MaxCastTimeMs`，彻底消除 `MechanicsSolverHintsAdapter.cs:229-234` 直接按 0.5s 网格驻留时间无滑步截断的毛刺。
   - 以 **P95/P99 实时 RTT（EWMA + 3σ，下限 ≥ 60ms）+ 服务端位置量化余量** 取代固定 `150ms`。
   - 滑步信用取保守动态值 `clamp(350..420ms - rttJitter)`，**分级上下文安全边距**：即死/死墙/未知边缘保 `0.5–0.8y`，仅在已知几何 AoE / 近战身位缝 / 黑魔纹边缘收紧至 `0.25–0.35y`。
4. **4 级离散位移仲裁**：吸取 `negative-results.md` 教训，不对零威力位移技能做浮点威力竞价；ACR 输出 4 级离散报价（`FreeUtility` / `CheapUptime` / `ExpensiveBurst` / `SurvivalOnly`），机制层结合几何省时收益仲裁。

### 4.6 支柱 5：渐进迁移与兼容边界

- **一次性破坏性切换（Breaking Cut）**：宿主管线重排、`HybridAvoidanceSolver` R2 断崖与语义拆分、方向弧段背对、`SelfInitiatedTeleportEvent`、Top-K 回退、Contracts vNext 新类型。
- **增量适配（禁止大爆炸重写）**：
  - **441 个副本脚本**：零重写，统一经 `MechanicsForecastExtractor` 投影为 0–6s 精确切片；`.encounter.json` v5 先只覆盖当前代表高难本（如 `m9s`–`m12s`、`fru`、`top`）。
  - **其余 21 个 ACR 与外部 ACR**：由宿主 `LegacyChannelAdapter` 桥接（`ResolverResult -> TopK[0]`，旧通道 -> `PlannedGcdStep`），待 BLM/SAM 标杆验证达标后分批迁移并最终下线旧通道。

---

## 5. 配置与脚本路径重构（流程机制优先 C#，Meta 使用 JSON）

### 5.1 现状散乱全景审计

当前单个副本的资产横跨两个物理根、10+ 目录，且混用多套键名与分发机制：

- **高难副本示例（`m10s`）**分散于：
  - 宿主数据根 `data/duties/`：`manifest.json`（422 条索引）、`metadata/duties.json`（五语元数据）、`scripts/m10s/*EncounterScript.cs`、`strategies/m10s.strategies.json`（**JSON 中混入过程式编舞逻辑**）、`waymarks/m10s.waymarks.json`。
  - ACR 配置根 `acr/config/timelines/_baseline/`：`fights.json` + `fights.tsv`（重复索引）、`timeline-repo.json`、`encounters/savage/m10s.encounter.json`（**大段 JSON 编码阶段状态机与触发器**）、`plans/m10s.pos-plan.{md,json}`、`guides/`、`reports/`（文档/报告混入运行时包）、`jobs/savage/<21 acrId>/m10s.job.json` + `scripts/m10s/P01_P1.cs`（按 `zone/acrId` 倒置切碎，形成约 1,800+ 重复文件）。
- **旁侧散落**：`acr/config/timelines/_bmr_drafts/`（160 份离线草稿与 `_baseline/` 并列）、`acr/config/job-profiles/*.json`（21 份离线排轴档案）。
- **迷宫示例（`1062_snowcloak`）**横跨 `flows/1062.flow.json`、`flow-scripts/1062_snowcloak.cs`、`scripts/<dutyKey>/*.cs`、`manifest.json` + `metadata/duties.json`，且同时混用 **3 套键名**（`TerritoryId` `1062` / `scriptKey` `1062_snowcloak` / `dutyKey`）。
- **运行时双头分发**（`src/AEAssist4/Framework/RuntimePathLayout.cs:4-221`）：`Output/<Config>/Duties/` 与 `Output/<Config>/Timelines/_baseline/` 走两套完全独立的路径解析、扫描与热更新链路，互不共享清单。

### 5.2 C# 脚本 vs JSON Meta vs 离线产物划分原则

| 资产类别 | 格式载体 | 典型内容 | 原因 |
|---|---|---|---|
| **流程与机制逻辑** | **C# 脚本（`.cs`）** | 副本机制（`Encounter.cs` / 多阶段 `Phases/P01_*.cs`）、阶段状态机与 `SyncPoints`、语义预报发射（`MoveDemand` / `DisengageWindow` / `StationDwellEnvelope`）、多攻略站位与编舞（`Strategy.cs`）、迷宫机关流程（`Flow.cs`）、职业战略覆写（`jobs/_party.cs` + `jobs/<acrId>.cs`） | 具备类型检查、Roslyn 编译期分析、复用公共原语与零分配性能；避免 JSON 退化为难调试的 DSL。 |
| **Meta 与纯静态表** | **JSON（`.json`）** | 自动聚合包清单 `pack.json`、副本元数据 `duty.meta.json`（统一唯一键 `dutyKey`、`territoryId`、`cfcId`、五语名、Boss DataId、阶段 ID 列表、攻略选项元信息、哈希）、标点预设 `waymarks.json`、3D 航点 `flow.waypoints.json`、可选 FFLogs 客观事件表 `encounter.events.meta.json`、全局静态查找表 `static/` | 方便工具生成/校验、Studio 可视化编辑与跨语言读取，且不含任何控制流逻辑。 |
| **离线草稿/文档/工具资产** | 独立非随包目录 | `_bmr_drafts/`、`job-profiles/`、`guides/`、`reports/`、`plans/*.pos-plan.{md,json}` | 不参与玩家运行时加载，剥离出 `Output/` 与发布包以降低包体积与扫描干扰。 |

职业战略脚本采用 C# `[JobStrategy]` 特性直接声明绑定的 `dutyKey` 与 `acrId`，彻底淘汰空壳 `*.job.json`；所有副本共用的团辅窗与通用减伤/防击退骨架下沉到 `jobs/_party.cs`，仅存在职业特化覆写时才新增 `jobs/<acrId>.cs`。

### 5.3 目标目录树（源码与运行时严格同构）

**源码真源**统一收口于仓库根非编译目录 `data/packs/_official/`（不纳入任何 `.csproj` 编译）：

```text
data/
  packs/
    _official/
      pack.json                           # 自动生成的唯一包清单（取代 manifest/duties/fights/timeline-repo）
      static/
        overworld.json
        deepdungeon/{trash-casts,traps,floors}.json
        quest-battles/{quest-flows,roleplay-ids}.json
        i18n/game-dict.json
      duties/
        <category>/<dutyKey>/             # category: ultimate|savage|extreme|dungeon|trial|raid|alliance|criterion
          duty.meta.json                  # 【JSON Meta】唯一元数据真源（统一 dutyKey）
          waymarks.json                   # 【JSON Meta】标点预设（可选）
          flow.waypoints.json             # 【JSON Meta】3D 静态航点与场地边界（迷宫/亲信，可选）
          encounter.events.meta.json      # 【JSON Meta】FFLogs 采集的客观伤害/读条元数据表（高难可选）
          Encounter.cs                    # 【C# 脚本】机制感知 + 阶段状态机 + 语义预报（多阶段可拆 Phases/P01_*.cs）
          Strategy.cs                     # 【C# 脚本】多攻略站位与编舞逻辑（可选，替代 strategies.json 过程逻辑）
          Flow.cs                         # 【C# 脚本】迷宫复杂机关交互逻辑（可选）
          jobs/                           # 【C# 脚本】职业战略覆写（可选，告别 *.job.json 壳）
            _party.cs                     # 共享团辅窗与通用减伤/防击退骨架（消除 21 份重复）
            ai.blm.cs                     # 仅当该职业有特殊战略覆写时存在
            ai.sam.cs
  drafts/                                 # 离线草稿（原 _bmr_drafts/，不随包分发）
  tools-assets/                           # 离线校验/排轴资产（原 job-profiles/ 等，不随包分发）
```

**运行时目录**与源码严格同构：
- 只读安装目录：`Output/<Config>/Packs/_official/`（统一取代 `Duties/` 与 `Timelines/_baseline/`）。
- 可写用户持久化目录：`pluginConfigs/AEAssist4/Packs/<third-party-pack-id>/`（统一社区/第三方内容包，可按需同时覆盖机制、攻略、标点、职业策略，按包优先级叠加在 `_official` 之上）。

### 5.4 旧路径 → 新路径迁移映射表

| 旧路径（仓库侧 / 运行时侧） | 新路径 | 处理说明 |
|---|---|---|
| `data/duties/manifest.json` + `metadata/duties.json` + `acr/config/timelines/_baseline/{fights.json,fights.tsv,timeline-repo.json}` | `data/packs/_official/pack.json`（总索引）+ 各副本 `duty.meta.json` | 合并多重手维护索引，`pack.json` 由 `DutyDataGen index` 自动聚合生成。 |
| `data/duties/overworld/`、`deepdungeon/`、`quest-battles/`、`acr/config/timelines/_baseline/i18n/game-dict.json` | `data/packs/_official/static/` | 集中管理全局纯静态查找表。 |
| `data/duties/scripts/<dutyKey>/*.cs` | `data/packs/_official/duties/<category>/<dutyKey>/Encounter.cs`（多文件拆 `Phases/`） | 工具自动搬迁，不重写内部战斗逻辑。 |
| `data/duties/strategies/<dutyKey>.strategies.json` | `duty.meta.json`（选项元信息）+ `Strategy.cs`（站位与编舞逻辑） | 剥离过程式编舞逻辑回 C#。 |
| `data/duties/waymarks/<dutyKey>.waymarks.json` | `data/packs/_official/duties/<category>/<dutyKey>/waymarks.json` | 与所属副本内聚同目录。 |
| `data/duties/flows/<territoryId>.flow.json` | `data/packs/_official/duties/<category>/<dutyKey>/flow.waypoints.json` | 统一键名至 `dutyKey`，Studio 继续编辑航点元数据。 |
| `data/duties/flow-scripts/<scriptKey>.cs` | `data/packs/_official/duties/<category>/<dutyKey>/Flow.cs` | 统一键名至 `dutyKey`。 |
| `acr/config/timelines/_baseline/encounters/<zone>/<slug>.encounter.json` | `Encounter.cs`（状态机/触发器/预报）+ 可选 `encounter.events.meta.json`（客观事件时间事实） | 告别用 JSON 手写状态机。 |
| `acr/config/timelines/_baseline/jobs/<zone>/<acrId>/<slug>.job.json` + `scripts/<slug>/P*.cs` | `jobs/_party.cs` + 可选 `jobs/<acrId>.cs`（`[JobStrategy]`） | 消除 21×N 空壳与重复文件。 |
| `acr/config/timelines/_baseline/{guides,reports,plans}/` | `docs/` 或 `artifacts/`（离线工具输出） | 清出运行时数据包。 |
| `acr/config/timelines/_bmr_drafts/`、`acr/config/job-profiles/` | `data/drafts/`、`data/tools-assets/job-profiles/` | 不随插件包发布。 |
| 运行时 `Duties/` + `Timelines/_baseline/` | 运行时 `Packs/_official/`（第三方 `pluginConfigs/AEAssist4/Packs/<id>/`） | 合并为单一内容包加载与热更新路径。 |

### 5.5 跨半隔离、第三方包叠加与无损搬迁

1. **零跨半依赖破坏**：`data/packs/` 位于仓库根非编译内容层，宿主与 ACR 的 `.csproj` 均不直接编译或交叉引用它，100% 遵守 `AGENTS.md` 规则 10 与 `AEAssist4.Mechanics` 纯库边界。
2. **第三方内容包叠加覆盖**：社区包只需放置 `pack.json`（`official: false`）与需覆写的子文件（例如只覆盖 `duties/savage/m10s/jobs/ai.blm.cs` 或 `waymarks.json`），宿主按包优先级自动叠加至 `_official` 之上，无需复制整个副本。
3. **工具驱动无损搬迁**：
   - `AEAssist4.DutyDataGen migrate-layout`：自动化将现有 441 个 C# 副本脚本、76 份航点、37 份标点归位到 `duties/<category>/<dutyKey>/`，拆分生成 `duty.meta.json`（统一唯一键 `dutyKey`）。
   - `AEAssist4.DutyDataGen index`：扫描 `data/packs/_official/duties/` 自动生成单一 `pack.json`（含哈希与依赖校验，禁止手改）。
4. **过渡期双读回退**：`RuntimePathLayout`、`DutyDataCatalog` 与 `EncounterTimelineLoader` 在 1–2 个大版本内保留旧 `Duties/` 与 `Timelines/<repo>/` 的只读回退并输出迁移提示日志，待 P4 确认内置与社区包全部切换完毕后正式移除旧布局。

---

## 6. 黑魔（BLM）与武士（SAM）“人类高手化”设计

统一采用 **「事件驱动 Tier-1 预算器 + 按职业可选 Tier-2 栈上微搜索」**——Tier-1 **不**走 5–10 Hz 定时轮询（避免 100–200ms 滞后漏判触发），而是严格按 `forecastVersionChanged || resourceStateHashChanged` 惰性 O(1) 重算。

### 6.1 黑魔（BLM）：事件驱动预算器 + 广义栈上 4–6 GCD 微搜索

1. **废除 `BlmTurretMode.Conservative` 一刀切**：改为在 `[now, now + Swift/Triple CD]` 窗口上比对 `EncounterForecast` 的 **P90/CVaR 瞬发需求** 与 **当前瞬发 + 窗口内自然再生**。只要净余量 > 0，高难副本内照常释放进攻向即刻咏唱（如冰 1 即刻冰 3）与三连双插；一旦 15–30s 后出现连续移动段，自动提前锁仓，彻底替代绝伊甸 `AtPhaseTime -> blm.reserve_instants` 手写轴。
2. **30s 双点黑魔纹 / 魔纹移步（Retrace）联合评估**：基于 `EncounterForecast` 计算原地 30s 停留概率，以及在第 10–15s 配合一次魔纹移步后的双点总停留率；在安全单点窗果断早开对齐 2m 团辅，在短驻留高位移窗合理延后或留好魔纹移步。
3. **修复 `ReadWorldDowntimeMs`**：去掉 `BlackMageContext.cs:945-950` 中“已知 `Timeline.FightEndMs` 即忽略 `WorldHints.NextDowntimeInMs`”的错误前提，改为与武士一致的 `Math.Min`。
4. **推广 `BlackMageMicroRollout` 至任意受限窗口**：扩展现有 56 B `BlackMageMiniState`（≤64 B 栈上 `ref struct`），内部查询时间索引化的 `forecast.CanHardcastAt(relMs, castMs, slidecastCredit)` 与 `IsTargetableAt(relMs)`。触发条件限制为 `GcdRemainingMs <= 600ms || stateHashChanged`，硬节点上限 `MaxNodes <= 128`，保证 `0.00 B/frame` 与亚毫秒开销。该搜索可自然涌现提前进冰对齐天然瞬发（悖论/火苗/绝望）vs 消耗三连 vs 滑步链的最优解，并输出完整 `PlannedGcdStep[8]` 供机制层把非紧急预走位吸附到天然瞬发 GCD 上。

### 6.2 武士（SAM）：确定性 Tier-1 前瞻 + 脱离闭环（不强套树搜索）

武士的 60s/120s 循环高度结构化，**明确不强制引入 DFS 树搜索**，避免重演 `negative-results.md` 中的复杂度回潮。顶尖武士的核心差距通过 O(1) 确定性规则全部闭环：

1. **读条错峰与统一 `StopFlush` 保护**：读取 `EncounterForecast.Moves` 与 `Disengages`，在距强制移动 1–2 GCD 时主动把 1.3s 居合 / 1.8s 奥义前置完成或后置 1 GCD；通过 `PlannedGcdStep.CastMs` 自动接入统一 `StopFlush`，杜绝起步瞬间断居合。
2. **两档近战脱离自动解法**：
   - **3–8y 中短距脱离**：提前 2–3 GCD 预攒 3 闪（6y 乱雪月花）或奥义斩浪（8y），在脱离 Boss 3y 圈后无缝打出远程高威技能保持 GCD 不断。
   - **>8y 大范围脱离**：脱离前 0.5 GCD 自动衔接 **`夜天 → 强化燕飞 → 回场晓天`**（配合 `SelfInitiatedTeleportEvent` 避免触发护栏回退）。
3. **上天自动 `默想`**：为 `SamuraiPackageEntry` 补齐 `IdleOgcd` 通道，在 `Untargetable` 或超长脱离窗自动引导 `默想` 积攒剑压。
4. **20–45s 中途上天防漂移**：基于 `EncounterForecast.Downtimes` 确定性决定常规填充、早开明镜或使用 `叶隐` 调整 GCD 奇偶与闪数，避免彼岸花断档或拖慢回场双天道。
5. **斜视与真北协同**：继续保留 8 步身位重排优势，叠加方向弧段合法化与 Lazy-Deadline 延迟出发，将身位微步压缩至 135° 贴缝最小值。

---

## 7. 三大真机与架构红线（风险与对策）

| 红线 | 风险机理 | 强制对策 |
|---|---|---|
| **红线 1：`AutoFaceTarget` 与斜视背对强转陷阱** | 即使角色已斜视 55°，在 FFXIV 开启“使用技能自动面向目标（`AutoFaceTarget`）”时，释放任何指向目标的技能都会在当帧强行把面向转回目标，直接吃石化/混乱。 | ① 当 **目标方位角位于所有背对禁区之外**（如 Boss 在 0°、背对眼在 +90°）时，允许全技能正常施放（零停手），仅微调面向至安全弧；<br>② 当 **目标本身就是背对源** 时，仅在精确窗口 `[snapshot - facingLatencyCushion, snapshot + 100ms]` 内禁放指向技能，同时**放行自身/无指向 buff 技能**（除非确认客户端已关闭 `AutoFaceTarget`）。 |
| **红线 2：四重安全裕度同时放松导致暴毙** | 同时启用“零冗余出发 + 满额 450ms 滑步 + 均值 RTT + 极小安全边距”会完全抵消 Tail Latency 冗余，撞上 100ms 服务端位置量化（`ClientPositionPacketQuantizer`）引发可避免受击。 | 使用 **P95/P99 RTT（下限 ≥ 60ms）+ 量化余量**、保守滑步信用（`clamp(350..420ms - rttJitter)`）、**分级上下文安全边距**（致命/未知边缘保 `0.5–0.8y`），且每一项放松必须单独通过 `four-axis-bench` 0% 可避免受击回归。 |
| **红线 3：异步求解抖动与主线程耦合** | `AsyncTacticalComputeHost` 单次 SIPP 耗时 0.5–4.0ms；若主线程等待或让每帧 ACR 微变化进入 `PreemptionEdgeHash`，会造成 60fps 抢占风暴与冷启动回退。 | 严禁主线程 `Join`；仅在 GCD 边界 / 阶段切换 / 突发新危险更新边缘哈希；主线程依赖 `SyncRealtimeGuard` 与 O(1) 几何探针保证当帧安全。 |

---

## 8. 可量化验收指标体系

每一阶段的改动必须同时用以下四维指标定量验收，不允许凭主观体感判定：

1. **生存与安全性**：`AEAssist4.CombatReplay.dll four-axis-bench` 可避免受击次数 **0 回归**（高难代表本回放与高延迟冒烟同样 0 新增受击）。
2. **极简移动与面向**：单位战斗时长总行走距离（yalms/min）、多余背对停手时长（ms）、非必要转向次数显著下降；BLM 黑魔纹在圈内停留率提升。
3. **输出与规划质量**：断条率下降、GCD 覆盖率（uptime）提升；BLM 与 SAM 在 `eval-acr` 全场景基准及 FFLogs Top-20 对比中 rPPS 持平或正提升（尤其含高位移/短脱离/中途上天轴）。
4. **性能与规范**：`AEAssist4.CombatRoutine.Benchmarks` 维持 **`0.00 B/frame`** 与 `Gen0/1/2 == 0`（零分配档位）；`RuntimePerfGateTests` 通过；L4 时间轴脚本单帧预算 `< 0.2ms`；`AEAS0001–0015` 零错误。
