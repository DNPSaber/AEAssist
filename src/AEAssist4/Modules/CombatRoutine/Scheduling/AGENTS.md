# Scheduling — ACR 每帧调度与动作提交

`CombatScheduler.Submit` 是唯一提交入口。每帧无锁串行采样、结算、窗口、plan、选意图与提交。

## 顶层类型

- `CombatRoutineFrameCoordinator` — 每帧入口（`IFrameworkUpdate`，优先级 5）：`ProcessFrameRequests()` → `ProcessFrame(...)`，首帧 `ReloadAll()`。
- `CombatRoutineService` — 4 `partial`：`.cs`（门面/`ProcessFrame`）、`Execution.cs`（命令/提交）、`Telemetry.cs`（诊断）、`Timeline.cs`（时间轴）。
- `UpdateRequestBudget` — `FrameworkUpdateScope`：每 Update 的 `UpdateSeq`、共享配额（P5/暂停直发/P10 冲突等待，不返还）、暂停直发截止、运动裁决与 P5/P10→P11 发布槽；直调自成 Update。
- `TimelineSessionCoordinator` — 候选发现、外部轴加载、异步 Roslyn 编译、复盘与爆发暂缓。
- `CombatScheduler`、`PullWindowTracker`（开怪窗口）、`TargetOutlineController`、`FrameRangeCheckCache`。
- `PlanCoordinator` / `ActivePlan` — plan 目录/激活/关闸；`Aborted` 后 `500ms` 内同 key 返回 `Busy`。
- `PriorityRequestFacade` / `PriorityRequestQueue` — lane 升序/priority 降序/FIFO/id 排队；`ResolverDirectory`/`ResolverLaneRunner` 隔离异常，`ResolverGcdRejectionGuard` 对连续本地拒绝退避。
- `IActionExecutionHost` / `IManualActionExecutionHost` / `IExactActionExecutionHost` / `ExecutionHostState` / `FrozenSubmission`、`ExecutionWindowGates`、`CombatActionToggleGate`。
- `FacingGateEvaluator` — 预检与提交门共享 `FacingGate` 弧/锁向与可能朝向；未知回退 `SuppressTargetFacingActions`，外部/手操背对阻断。
- `ManualActionQueue` / `HotbarPressSequence` — 插队容量 4；GCD 每 `140ms` 续播。
- `DamageMarkerTracker` / `IncomingDamageMitigation` — 合并读条/BossMod/时间轴减伤；`mit.*` 已接管不重复响应；阶段 `Knockback` 回填 `KnockbackAtMs`。
- `AttemptLedger` / `GcdCycleTracker` / `ActionConfirmationRules` — attempt 生命周期、GCD 周期与三段式确认。
- `BossModRebornIpc` / `BossModRebornReflectionFallback` / `MovementActionCatalog` — 非 PvP 帧经 `ICallGateSubscriber` 读 `BossModReborn.*`（IPC V2 优先）/`BossMod.*` 的 `Movement`/`Hints`/`Timeline`/`HasActiveModule`；状态优先 `AI.IsEnabled`/`AI.IsMovementPaused`，回退 `Config.Get`、反射探测与 `Presets.GetActive`；无 Preset 时经 `Config.SetTemporary` 桥接身位，兼容未修改 BMR 临时让权、热病强断与 `ActionManagerEx` 兜底。
- 契约与诊断：`ICombatRoutineService`、`CombatRoutineOverviewState`、`ICombatRoutineHost`、`CombatRoutineSnapshot`、`SchedulerDiagnostics`。

## 每帧顺序与优先级

- `ProcessFrame`：重入保护 → 热键采样 → 设置快照（跳帧也发布）→ 战斗帧 → `RunFrame`（目标/时间轴）→ `ExecuteFrame`。
- `ExecuteFrame`：`ObserveScope` → `ObservePullWindow` → `TryActivateOpener` → `Settle` → 请求过期 → `CalculateWindow` → 包侧帧 → `RunLifecycle` → plan 探测 → 执行门（`IsEnabled`/`IsDead`/`IsBetweenAreas`/`IsPlayerOccupied`）→ `SelectIntent` → `Commit`。结算先于决策。
- 预推进前 `SetPaused(IsPaused || IsStopped || !executionEnabled)`；`SyncPhaseStateBeforeFrameConsumers` 以 `TryPreAdvancePhase` 单次观测 + `PublishObservation` 原子发布（切 run/阶段清作用域）；`ResolveDecisionForecast` 投影 `DecisionView.Forecast`/`Constraints`。
- 选敌前 `ApplyEarlyPolicies` 门控 启用且未暂停/停止/前置抑制、非 PvP/倒计时；仅静态策略（偏好/暂缓自动选敌/可撤销预站位）；按所有权撤销未被旧脚本覆写的输出；失败停用（`RuntimeFailure`）回退。
- 优先级：`Forced` → 手动热栏 → 宿主 utility → 自动减伤 → 框架共通 → 自动盾姿 → 副本技能 → 激活 Plan → `High` → Resolver（`Always → Gcd → Ogcd`）。
- Resolver 空闲时依次尝试 `TryAfterRotationTrueNorth`、特殊迷宫锐眼追击、`RequiresFreeWeave` 位移。未声明 `ManagesAutoTrueNorth()` 时受 `AutoTrueNorth` 控制，声明者仍受 `ICombatFrame.AutoTrueNorthEnabled` 约束。≥50 威力近战有 550ms 救场窗。多变复活且 ACR 声明即刻咏唱时保留 Swiftcast。
- `Forced` 可打断 plan；上层抢占暂停扣步预算（`preempted: true`）；减伤/共通/盾姿/副本技能不推进也不打断 plan，对声明 `"auto-interrupt"`/`"esuna"` 的 ACR 让权。
- `WeaveTiming.Asap` oGCD 在 `CanSubmitGcd` 为真时顺延一帧。

## 战斗相关性 Gate 与开怪窗口

- Plan/常规 Resolver 在玩家/目标进战、倒计时或开怪窗口开放；`Forced`/`High`/`utility` 不拦；激活 plan 按 `combatRelevant || State == Active` 运行。
- 否则先跑 `Pull`；主动攻击且有有效敌时跑 `Always → Gcd → Ogcd`（`IsProactiveAttack` 默认关，不爆发/用药/换目标；坦克 `DungeonTrash` 走 `Pull`）。倒计时仅收 `PrePull`/`PlanRequest`；归零前 GCD 剩 0 开预备插槽。
- `PullWindowTracker` 在倒计时进 `100ms`/`1000ms` 内消失时开窗，持续 `3000ms` 自关，取消不开窗，换 scope 作废。

## 提交门、Plan 状态与结算

- 提交走 `ExecutionWindowGates.Allows`（框架技 `AllowsFrameworkAction`）：关闸→lane 队列→插槽容量（plan 需 `!ServerAckPending && WeavesThatFit>0`；常规 `AllowedWeaves`）→时机。
- 关闸释放为“GCD 进排队窗”或“周期号翻页”且激活仍在进行；`Interrupt` 清 `_bound`、重置步预算并置 `Interrupted`；可见性看 `ProgressSequence`。
- 多目标成功事件首项须匹配事件目标；有效敌方动画目标时精确目标优先于命中列表，含提交目标即确认，同目标 FIFO。跨目标/动画与精确/通配/缺目标/命中并存均放弃；保留同批冲突、提交水位与去重。
- attempt 从 `Submitted` 只转移一次并写单条终态，`AttemptLedger.Transition`/`FindMatchingAttempt` 双重拦截重复结算。包侧异常边界隔离（resolver→`NoDecision`、plan→`CallbackFault`、`OnUpdate`→诊断）。
- 运动约束：`ExecutionHostState` 带 `MaxStationaryMs`/`ExternalMaxCastTimeMs`/`StartDelayMs`；`CastSubmissionGate` 同源预算（仅可滑步动作享信用；位置锁/引导/旧字段不放宽），无预算走旧路径；实测移动拦硬读条。
- `MovementStartLatch`（800ms）：同请求只武装一次、不刷新，到期不因同一饥饿重武装；到达/撤销/手操/换代解除。StopFlush 独立：停步 150ms 破锁、冷却 600ms（`out_of_range`/`los_blocked` 豁免）。
- v3 `ActionConstraintView` 只收紧、未知不伪造。
- 候选（B09）：每键只调一次 `BuildCandidates`，不并行旧 `Resolve`；0 项 NoDecision；4 项/跨 lane/重复 ID/非法整批拒绝，续扫不回退旧 handler。`ResolverCandidateGate` 只读预检 1–3 项：仅读条/位置锁、超距/视线、同源禁向/锁向、位移路径不安全跳过；资源/动画锁/窗口/禁令交正式校验，失败即停不试下一项；全批跳过停帧。唯一正式提交；受理且 attempt 记账后、`Submitted` 前恰一次 `NotifyCandidateAccepted`，异常/拒绝不回滚不重发，重复回执/停止/换代不重通知。
- 方向与位移（B10）：`CombatObjectiveBuilder` 逐帧发布 `FacingConstraintSnapshot`（原因/时窗/去重/`NoSafeArc`），经 `MechanicsSolverHintsAdapter→WorldHintsFrameOutput.FacingGate→ExecutionHostState.FacingGate` 同源供候选预检/提交门，未知回退旧禁向/实时护栏。受理后登记位移预期、逐帧观测：仅匹配且安全落点才可重锚，其余不重锚、过期只清空间预期。
- Outlook（B12/B13）：普通决策点在候选/旧 `Resolve` 前 `InvokeOutlook` 至多一次；仅 v3 `WithOutlook`，异常/非法/NoPlan 仅诊断并撤销旧预告。首步可信读条（`CastTimeMs>0`、`0<=StartOffset<=Horizon<=500`、当前目标、可用/已解析）经 `OutlookCastPreviewChannel`（`OutlookCastPreview`）只驱动 P11/P5 StopFlush 与 ObjectiveBuilder 预告（不建冻结/不写承诺/不授滑步信用/不证明停稳）；仅受理且 attempt 记账后的硬读条 GCD 建 pending；未获选/仅预告不冻结；暂停/停止/禁用/手操/换目标/切阶段/拒绝/超时/取消/换代/卸载/异常撤销；旧包零变化。

## 调试日志、裁决与失败模式

- `ACR no-decision:` 无规则/全拒/主动停；`ACR frame skip:` `500ms`+`LogChangeGate` `3s`；`ACR diag:` `250ms`/键。
- `PlanCoordinator.ObserveCountdown` 观测倒计时/`CountdownOffsetMs`，取消 `Cancel(CountdownCancelled)` 清 opener 去重。
- `_submittedThisFrame` 每帧至多提交一次；道具/药水失败跳过本步继续 plan，不触发 `FailurePolicy`/`MaxRetries`。

## 验证

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host -AllTests
```
