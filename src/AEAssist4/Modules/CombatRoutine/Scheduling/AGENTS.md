# Scheduling — ACR 每帧调度与动作提交

`CombatScheduler.Submit` 是唯一提交入口。本目录无直属源码子目录。每帧无锁串行采样、结算、窗口、plan、选意图与提交。

## 顶层类型

- 帧入口与服务：`CombatRoutineFrameCoordinator`（`IFrameworkUpdate` 优先级 5，首帧 `ReloadAll()`）、`CombatRoutineService`（动作 `CombatActionServices`、帧 `CombatFrameInputs`、通道 `CombatCollaborationHub`、读条 `CombatCastTracker`、遥测 `CombatRoutineTelemetry`、IPC `CombatIpcFacade`、`NativeActionExecutionHost`、`EncounterTimingProjector`、`IEncounterCombatHook`）、`CombatRoutineIpcProvider`、`UpdateRequestBudget`（`FrameworkUpdateScope` 共享配额与 P5/P10→P11 发布槽）、`TimelineSessionCoordinator`、`DutyEntryPrewarmService`、`CombatJitPrewarmer`。
- 核心调度：`CombatScheduler`、`UpperLayerArbitrator`、`ActionSubmissionPipeline`、`OutlookPreviewCoordinator`、`ViperFollowupTracker`、`FrameView`、`PullWindowTracker`（开怪窗口）、`TargetOutlineController`、`FrameRangeCheckCache`、`CombatRangeFeedback`、`IPreTargetFrameConsumer`、`PlanCoordinator` / `ActivePlan`（`PlanStateMachine.cs`）、`PriorityRequestFacade` / `PriorityRequestQueue`、`ResolverDirectory` / `ResolverLaneRunner` / `ResolverCandidateGate` / `ResolverGcdRejectionGuard`。
- 执行与门控：`IActionExecutionHost` / `IManualActionExecutionHost` / `IExactActionExecutionHost` / `ExecutionHostState` / `FrozenSubmission`、`ExecutionWindowGates`（含 `CastSubmissionGate`）、`CombatActionToggleGate`、`FacingGateEvaluator`、`ManualActionQueue` / `HotbarPressSequence`（插队容量 4，GCD 每 `140ms` 续播）。
- 减伤、职能与安全守卫：`DamageMarkerTracker`、`IncomingDamageForecastTracker`、`IncomingDamageMitigation`、`DefensiveMitigationTable`、`PartyCooldownTracker`、`LivingDeadGuard`、`RaiseInvulnGuard`、`DsrSanctityKnockback`、`GlobalTrueNorthPlanner`（2 层/45s EDF）。
- 位移、身位与预告通道：`MovementActionCatalog`、`JobMobilityAbilitySpec` / `JobMobilityProfile` / `JobMobilityRuntimeModels`、`MobilityLeaseChannel`、`MobilityScheduleRequest`、`MechanicActionScheduleRequest`、`SprintScheduleRequest`、`OutlookCastPreviewChannel`、`MeleePositionalAdvisor` / `MeleePositionalGuides` / `MeleePositionalHint` / `MeleePositionalSnapshot` / `MeleePositionalSnapshotChannel`。
- 提交记录、活动与诊断：`AttemptLedger` / `GcdCycleTracker` / `ActionConfirmationRules`、`BoundedHistory`、`CombatActivity` / `CombatActivityFeed`、`DebugVerdicts`、`SchedulerDiagnostics`、`ICombatRoutineService` / `CombatRoutineOverviewState` / `ICombatRoutineHost` / `CombatRoutineSnapshot`。

## 每帧顺序与优先级

- `ProcessFrame`：重入保护 → 热键采样 → 设置快照（跳帧也发布）→ 战斗帧 → `RunFrame`（目标/时间轴）→ `ExecuteFrame`。
- `ExecuteFrame`：`ObserveScope` → `ObservePullWindow` → `TryActivateOpener` → `Settle` → 请求过期 → `CalculateWindow` → 包侧帧 → `RunLifecycle` → plan 探测 → 执行门（`IsEnabled`/`IsDead`/`IsBetweenAreas`/`IsPlayerOccupied`）→ `SelectIntent` → `Commit`。结算先于决策。
- 预推进前 `SetPaused(IsPaused || IsStopped || !executionEnabled)`；`SyncPhaseStateBeforeFrameConsumers` 以 `TryPreAdvancePhase` 单次观测 + `PublishObservation` 原子发布；`ResolveDecisionForecast` 投影 `DecisionView.Forecast`/`Constraints`。
- 选敌前 `ApplyEarlyPolicies` 仅在启用、非暂停/停止/前置抑制、非 PvP/倒计时生效，按所有权撤销未被脚本覆写的输出，失败停用（`RuntimeFailure`）。
- 优先级：`Forced` → 手动热栏 → 宿主 utility → 自动减伤 → 框架共通 → 自动盾姿 → 副本技能 → 激活 Plan → `High` → Resolver（`Always → Gcd → Ogcd`）。
- Resolver 空闲时依次尝试 `TryAfterRotationTrueNorth`、特殊迷宫锐眼追击、`RequiresFreeWeave` 位移。未声明 `ManagesAutoTrueNorth()` 受 `AutoTrueNorth` 控制，声明者受 `ICombatFrame.AutoTrueNorthEnabled` 约束；≥50 威力近战有 550ms 救场窗。治疗硬读条复活让位于 ACR 治疗/减伤/辅助决策，满足安全门控时补位；已起或持有 `148`/`1140` 取消复活，遇急救且剩余 `>1200ms` 主动断条（`HealingEmergency`）。
- `Forced` 可打断 plan；上层抢占暂停扣步预算（`preempted: true`）；减伤/共通/盾姿/副本技能不推进也不打断 plan，对声明 `"auto-interrupt"`/`"esuna"` 的 ACR 让权。`WeaveTiming.Asap` oGCD 在 `CanSubmitGcd` 为真时顺延一帧。

## 战斗相关性 Gate 与开怪窗口

- Plan/常规 Resolver 在玩家/目标进战、倒计时或开怪窗口开放；`Forced`/`High`/`utility` 不拦；激活 plan 按 `combatRelevant || State == Active` 运行。
- 否则先跑 `Pull`；主动攻击且有有效敌时跑 `Always → Gcd → Ogcd`（`IsProactiveAttack` 默认关，不爆发/用药/换目标；坦克 `DungeonTrash` 走 `Pull`）。倒计时仅收 `PrePull`/`PlanRequest`；归零前 GCD 剩 0 开预备插槽。
- `PullWindowTracker` 在倒计时进 `100ms`/`1000ms` 内消失时开窗，持续 `3000ms` 自关，取消不开窗，换 scope 作废。
- `OpenerAndManualRecoveryPolicy` 仅恢复自动起手。提前进战且倒计时步骤尚未发出时交还常规循环。手动动作确认且目标匹配才可跳过对应步骤，冲突的手动 GCD 交还常规循环，无关能力技保留插槽计数。

## 提交门、Plan、协作与结算

- 提交走 `ExecutionWindowGates.Allows`（框架技 `AllowsFrameworkAction`）：关闸 → lane 队列 → 插槽容量（plan 需 `!ServerAckPending && WeavesThatFit>0`；常规 `AllowedWeaves`）→ 时机。`Aborted` 后 `500ms` 内同 key 返回 `Busy`；`Interrupt` 清 `_bound`、重置步预算并置 `Interrupted`。
- 多目标成功事件首项须匹配事件目标；有效敌方动画目标时精确目标优先于命中列表，含提交目标即确认，同目标 FIFO。attempt 从 `Submitted` 只转移一次并写单条终态，`AttemptLedger.Transition`/`FindMatchingAttempt` 双重拦截重复结算。包侧异常边界隔离（resolver→`NoDecision`、plan→`CallbackFault`、`OnUpdate`→诊断）。
- 运动约束：`CastSubmissionGate` 同源预算（仅可滑步动作享信用；位置锁/引导不放宽）；实测移动拦硬读条。`MovementStartLatch`（800ms）同请求只武装一次；StopFlush 独立（停步 150ms 破锁、冷却 600ms，`out_of_range`/`los_blocked` 豁免）。
- 候选调度：v3 `WithCandidates` 每键只调一次 `BuildCandidates`；0 项 `NoDecision`，超限/跨 lane/重复 ID/非法整批拒绝；`ResolverCandidateGate` 只读预检 1–3 项（仅读条/位置锁、超距/视线、同源 `FacingGate`、位移路径不安全跳过），资源/窗口/禁令交正式校验，失败即停。唯一正式提交；受理且 attempt 记账后恰一次 `NotifyCandidateAccepted`。
- 方向与位移归属：`FacingConstraintSnapshot` 经 `WorldHintsFrameOutput.FacingGate→ExecutionHostState.FacingGate` 供候选预检/提交门与实时护栏；机制与普通职业位移受理记账后登记预期，仅回执确认且实测匹配的安全落点可重锚，过期只清空间预期。
- Outlook 预告：普通决策点在决策前对声明 `WithOutlook` 的 v3 包至多调用一次 `InvokeOutlook`；首步可信读条（`CastTimeMs>0`、`0<=StartOffset<=Horizon<=500`、当前目标可用）经 `OutlookCastPreviewChannel` 驱动 P11/P5 StopFlush 与 ObjectiveBuilder 预告（不建冻结/不写承诺/不授滑步信用）；仅受理且记账后的硬读条 GCD 建 pending；状态切换/中断/换代立即撤销。

## 调试日志与失败模式

- `ACR no-decision:` 无规则/全拒/主动停；`ACR frame skip:` `500ms`+`LogChangeGate` `3s`；`ACR diag:` `250ms`/键。
- `_submittedThisFrame` 每帧至多提交一次；道具/药水失败跳过本步继续 plan，不触发 `FailurePolicy`/`MaxRetries`。

## 验证

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host -AllTests
```
