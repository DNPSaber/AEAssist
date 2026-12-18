# Scheduling — ACR 每帧调度与动作提交

`CombatScheduler` 是唯一动作提交路径（`Submit`）：采样 → 结算 → 算窗口 → plan → 选意图 → 提交，单帧全序同步执行、无锁。本目录无直属子目录。

## 本目录顶层类型

- `CombatRoutineFrameCoordinator` — 每帧调度入口（`IFrameworkUpdate`，优先级 5）：`ProcessFrameRequests()` → `ProcessFrame(...)`，首帧 `ReloadAll()`。
- `CombatRoutineService` — 4 `partial`：`.cs`（门面/`ProcessFrame`）、`Execution.cs`（命令/优先请求/冻结提交）、`Telemetry.cs`（诊断/异常折叠/心跳/门控重置）、`Timeline.cs`（时间轴切换与派发）。
- `TimelineSessionCoordinator` — 候选发现、外部轴加载、异步 Roslyn 编译协调、战后复盘与爆发暂缓。
- `CombatScheduler`、`PullWindowTracker`（开怪窗口状态机）、`TargetOutlineController`（AoE 非硬目标描边，`AoeOutlineDurationMs = 2500`）、`FrameRangeCheckCache`（128 容量同帧射程缓存，供 `FrameView` 与 AoE 视图复用）。
- `PlanCoordinator` / `ActivePlan`（`PlanStateMachine.cs`）— plan 目录/激活/关闸；`Aborted` 后 `500ms`（`ReRequestAfterAbortCooldownMs`）内同 key 再请求返回 `Busy`；`ActivePlan` 为纯值状态机。
- `PriorityRequestFacade` / `PriorityRequestQueue`（`PendingPriorityRequest`）/ `ResolverDirectory` / `ResolverLaneRunner` — 请求队列（lane 升序 → priority 降序 → FIFO → id）、lane 稳定扫描与异常隔离。
- `IActionExecutionHost` / `IManualActionExecutionHost` / `ExecutionHostState` / `FrozenSubmission`（`ActionExecutionHost.cs`）、`ExecutionWindowGates`（`CastSubmissionGate`）、`CombatActionToggleGate` — `Freeze`/`ValidateLive`/`Request`、窗口闸门与 `BurstDisabled`/`AoeDisabled`。
- `ManualActionQueue` / `HotbarPressSequence` — 热栏手动插队（容量 4，不阻断另 lane 与常规）；入 GCD 队列后每 `140ms`（`PulseIntervalMs`）续播热栏动画至出手/变更/关门（共用 `IMemApiAction.CanQueueGcd`，受 `CombatRoutineSettings.SimulateHotbarPress` 控制，默认开启）。
- `DamageMarkerTracker` / `IncomingDamageMitigation`（`MitigationHintSource`/`IncomingMitigation`）— 识别伤害标记与读条/BossMod/时间轴减伤候选并去重退避；兼读顶层 `Events` 与当前活跃阶段 `PhaseGraph.Phases[*].Events`（`MatchesActionId` 含别名），并对阶段内高威胁或 `Medium` 团伤/多段无读条机制做时间轴预减伤；`CombatRoutineService` 同步以阶段 `Knockback` 事件回填 `KnockbackAtMs` 驱动防击退。
- `AttemptLedger` / `GcdCycleTracker` / `ActionConfirmationRules` — attempt 生命周期、GCD 周期追踪（`WrapThresholdMs = 250`；队列未命中宽限 `GcdQueueMissGraceMs = 200`）与三段式确认豁免/变体兼容（宠物指令本地分发直认，舞步/忍术兔子 `ActionEffect` 兼容）。
- `BossModRebornIpc`（`BossModFrameHints`、`BossModStatusSnapshot`）/ `MovementActionCatalog` — `DutyState.InProgress` 非 PvP 帧经 `ICallGateSubscriber` 读 `BossMod.Movement.IsMoving`、`BossMod.Hints`（含 `ShouldCleansePlayers` / `NextTankbusterDamagePlayers` / `PredictedDamagePlayers` `ulong` 位掩码、`NextDamageIn`/`NextDamageType` 兜底、`ForbiddenZonesNextActivation`/`ForbiddenDirectionsNextActivation` 与带参 `IsDashSafe`/`IsFixedDashSafe`/`IsBackdashSafe`/`IsPositionSafe` 按需校验）/`Timeline`/`HasActiveModule`/`ActiveModuleName`/`ActiveModuleType`。
- `CombatRoutineIpcProvider` / `MeleePositionalAdvisor` — `AEAssist4.AutorotationActive`/`GetDesiredPositional`/`DesiredPositionalChanged`/`TriggerNoCasting`/`EndNoCasting`；`MeleePositionalAdvisor` 过滤 `IsOmnidirectional` 并前瞻身位。
- `MeleePositionalHint` 结合当帧建议身位、目标位置和朝向计算站位是否正确，并把相机投影等绘制所需的值交给浮层。
- `MeleePositionalGuides` 提供范围圈和玩家判定点，共用当帧投影；范围半径按目标与玩家判定半径叠加职能距离（坦克/近战 3 米、其余战斗职能 25 米，未知或非战斗职业不绘制），长臂猿范围圈需先启用目标攻击范围圈；没有待执行的身位技能时辅助项仍按各自的开关显示。
- `ICombatRoutineService`、`CombatRoutineOverviewState`、`ICombatRoutineHost`、`CombatRoutineSnapshot`、`SchedulerDiagnostics`、`BoundedHistory`、`FrameView`、`DebugVerdicts.cs`（`DebugVerdictRegisters`/`DebugVerdictSnapshot`/`*Verdict`/`CastCancelReason`）。

## 每帧顺序与优先级

- `ProcessFrame`：重入保护 → 热键采样 → 设置快照（跳帧也发布）→ 战斗帧 → `RunFrame`（目标/时间轴）→ `ExecuteFrame`。
- `ExecuteFrame`：`ObserveScope` → `ObservePullWindow` → `TryActivateOpener` → `Settle` → 请求过期 → `CalculateWindow` → 包侧帧 → `RunLifecycle` → plan 探测 → 执行门（`IsEnabled`/`IsDead`/`IsBetweenAreas`/`IsPlayerOccupied` 不满足即写 `LastFrame` 后返回、不调 `OnUpdate`）→ `SelectIntent` → `Commit`。结算先于决策。
- 优先级：`Forced` → 手动热栏 → 宿主 utility → 自动减伤 → 框架共通 → 自动盾姿 → 副本技能 → 激活 Plan → `High` → Resolver（`Always → Gcd → Ogcd`）。
- 特殊迷宫探索的锐眼追击在 Resolver 本帧没有动作后补位；多变复活走框架复活流程，ACR 的 `ActionCatalog` 声明了即刻咏唱时不主动使用 Swiftcast，改走硬读条或等待。
- `Forced` 可按 `InterruptPlan` 打断激活 plan；上层抢占经 `ActivePlan.CheckStepTimeout(..., preempted: true)` 暂停扣步预算；减伤/共通/盾姿/副本技能不推进也不打断 plan（框架技能对声明 `"auto-interrupt"`/`"esuna"` 的 ACR 让权，共通与盾姿可无 ACR 运行，盾姿允许倒计时提交）。
- `WeaveTiming.Asap` oGCD 在 `CanSubmitGcd` 为真时顺延一帧让位 GCD；plan 的 oGCD 被挡且 GCD 进排队窗时走 `High`/Resolver。

## 战斗相关性 Gate 与开怪窗口

- Plan 与常规 Resolver 在玩家 `InCombat != false`、目标 `InCombat == true`（`FrameQuery.IsCurrentTargetInCombat`）、倒计时中或开怪窗口内开放；`Forced`/`High`/`utility` 不拦；激活中 plan 满足 `combatRelevant || State == Active` 即运行。
- 均不满足且无激活 plan 时先跑 `Pull`；未决策且主动攻击开启并选中有效敌人时按窗口跑 `Always → Gcd → Ogcd`（`IsProactiveAttack` 为真，不开爆发/用药、不换目标；默认关闭，仅放行准备动作及迷宫坦克 `DungeonTrash` 拉怪并经冻结复核）。倒计时内常规队列仅收 `PrePull`/`PlanRequest`；归零前 GCD 剩余 0 时开放预备插槽。
- `PullWindowTracker` 在倒计时进 `PullLeadMs`（`250ms`）或从 `PullReacquireMs`（`2000ms`）内消失时开窗，持续 `PullWindowMs`（`3000ms`）自关，中途取消不开窗，换 scope 作废。

## 提交门、Plan 状态与结算

- 提交门走 `ExecutionWindowGates.Allows`（减伤/共通/副本走 `AllowsFrameworkAction`）：关闸 → lane 队列 → 插槽容量（plan 取 `min(WeavesThatFit, 3)`，常规取 `AllowedWeaves`）→ 插槽时机。
- 关闸绑定发起激活，释放条件为“GCD 进排队窗”或“周期号翻页”且激活仍在进行（`IsCycleClosed`）；`Interrupt` 清 `_bound`、重置步预算并置 `Interrupted`；可见性判据为 `ProgressSequence`。
- attempt 从 `Submitted` 只转移一次并写单条终态 `ExecutionHistoryEntry`，副作用统一在 `OnAttemptTransition`，`AttemptLedger.Transition` 与 `FindMatchingAttempt` 双层拦截重复结算（`AttemptLedgerTests`、`CombatSchedulerTests`）。包侧异常在边界隔离（resolver → `NoDecision`，plan → `CallbackFault`，`OnUpdate` → 记诊断）。

## 调试日志、裁决与失败模式

- `ACR no-decision:` 区分无规则/全拒/主动停；`ACR plan:` 按五标量差分记转移；`ACR frame skip:` 500ms + `LogChangeGate` 3s；`ACR diag:` 250ms/键。`DebugVerdictRegisters` 先于日志门控零分配写入最近裁决，`Sequence` 仅写入时递增。
- `PlanCoordinator.ObserveCountdown`（先于 `CheckBoundaries`）在倒计时或含 `CountdownOffsetMs` 步骤期间全程观测，取消时 `Cancel(CountdownCancelled)` 并清 opener 去重。
- `_submittedThisFrame` 在 `Submit` 入口置位并重算窗口，每帧至多提交一次；道具/药水失败跳过本步继续 plan，不触发 `FailurePolicy`/`MaxRetries`。

## 验证

```powershell
dotnet build src/AEAssist4 -c Debug -p:Platform=x64
dotnet build test/AEAssist4.CombatRoutine.Tests -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -automated -noColor
```
