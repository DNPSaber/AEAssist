# Scheduling — ACR 每帧调度与动作提交

`CombatScheduler.Submit` 是唯一提交入口。每帧无锁串行完成采样、结算、窗口计算、plan、选意图与提交。

## 顶层类型

- `CombatRoutineFrameCoordinator` — 每帧入口（`IFrameworkUpdate`，优先级 5）：`ProcessFrameRequests()` → `ProcessFrame(...)`，首帧 `ReloadAll()`。
- `CombatRoutineService` — 4 `partial`：`.cs`（门面/`ProcessFrame`）、`Execution.cs`（命令/优先请求/冻结提交）、`Telemetry.cs`（诊断/心跳/门控重置）、`Timeline.cs`（时间轴切换与派发）。
- `TimelineSessionCoordinator` — 候选发现、外部轴加载、异步 Roslyn 编译协调、战后复盘与爆发暂缓。
- `CombatScheduler`、`PullWindowTracker`（开怪窗口）、`TargetOutlineController`（AoE 描边，`2500ms`）、`FrameRangeCheckCache`（128 容量同帧射程缓存）。
- `PlanCoordinator` / `ActivePlan`（`PlanStateMachine.cs`）— plan 目录/激活/关闸；`Aborted` 后 `500ms` 内同 key 返回 `Busy`；`ActivePlan` 为纯值状态机。
- `PriorityRequestFacade` / `PriorityRequestQueue` — 按 lane 升序 → priority 降序 → FIFO → id 排队；`ResolverDirectory` / `ResolverLaneRunner` 稳定扫描并隔离异常。
- `IActionExecutionHost` / `IManualActionExecutionHost` / `ExecutionHostState` / `FrozenSubmission`、`ExecutionWindowGates`（`CastSubmissionGate`）、`CombatActionToggleGate`（`BurstDisabled`/`AoeDisabled`）。
- `ManualActionQueue` / `HotbarPressSequence` — 热栏插队（容量 4）；入 GCD 队列后每 `140ms` 续播热栏动画（`SimulateHotbarPress`，默认开启）。
- `DamageMarkerTracker` / `IncomingDamageMitigation` — 合并读条/BossMod/时间轴减伤（兼读顶层 `Events` 与 `PhaseGraph.Phases[*].Events`，含别名与 `Medium` 团伤预减伤），已被职业时间轴脚本 `mit.*` 命令监听接管的机制事件不再由自动减伤重复响应（按机制事件粒度、分团伤/死刑通道，动作/别名 + 命中时刻匹配；过滤在候选入池前逐条判定），`CombatRoutineService` 同步以阶段 `Knockback` 回填 `KnockbackAtMs`。DSR 圣杖阶段由 `DsrSanctityKnockback` 识别机制时段，框架按实际读条和玩家站位复核防击退预测。
- `AttemptLedger` / `GcdCycleTracker` / `ActionConfirmationRules` — attempt 生命周期、GCD 周期（`WrapThresholdMs = 250`，`GcdQueueMissGraceMs = 200`）与三段式确认豁免/变体兼容。
- `BossModRebornIpc`（`BossModFrameHints`、`BossModStatusSnapshot`）/ `BossModRebornReflectionFallback` / `MovementActionCatalog` — 副本非 PvP 帧经 `ICallGateSubscriber` 读 `BossMod.Movement.IsMoving`、`Hints`（位掩码/伤害兜底/禁区/安全冲刺按需校验）/`Timeline`/`HasActiveModule`；状态快照经 `BossMod.Config.Get` 与 `Presets.GetActive`（回退 `AI.GetPreset`）并配合只读反射兜底探测 AI 开关（`AIManager.Beh` / 原版 `AIConfig.Enabled`）、移动暂停与活跃预设；兼容原版/第三方未修改 BMR（匹配 `BossModReborn`/`BossMod` 插件名、热病本地强断读条、定制 IPC 缺失时表达式编译只读反射兜底凝视倒计时与死刑点名掩码、`BossMod.Config.SetTemporary` 临时让权及预设身位桥接回退 `AI.GetPreset` 并自动关跟随）。
- `IncomingDamageForecastTracker` / `DefensiveMitigationTable` — 从 `ActionEffect` 伤害读数按动作记录无减伤基线，再按当前减伤与 `PlayerSnapshot.ShieldPercent` 折算存活预测，随 `MitigationRequest.Forecast` 交给循环；状态减伤百分比表随版本维护。
- `CombatRoutineIpcProvider` / `MeleePositionalAdvisor` — `AEAssist4.*` IPC；`MeleePositionalAdvisor` 过滤 `IsOmnidirectional` 并前瞻身位。
- `MeleePositionalHint` / `MeleePositionalGuides` — 共用当帧投影绘制身位提示、判定点与范围圈（坦克/近战 3m、其他战斗职能 25m；远程物理/法系/治疗默认隐藏范围圈且可开关，不影响判定点；无待执行身位技能时仍按开关显示）。
- 契约与诊断：`ICombatRoutineService`、`CombatRoutineOverviewState`、`ICombatRoutineHost`、`CombatRoutineSnapshot`、`SchedulerDiagnostics`、`BoundedHistory`、`FrameView`、`DebugVerdicts.cs`（`DebugVerdictRegisters`）。

## 每帧顺序与优先级

- `ProcessFrame`：重入保护 → 热键采样 → 设置快照（跳帧也发布）→ 战斗帧 → `RunFrame`（目标/时间轴）→ `ExecuteFrame`。
- `ExecuteFrame`：`ObserveScope` → `ObservePullWindow` → `TryActivateOpener` → `Settle` → 请求过期 → `CalculateWindow` → 包侧帧 → `RunLifecycle` → plan 探测 → 执行门（`IsEnabled`/`IsDead`/`IsBetweenAreas`/`IsPlayerOccupied`）→ `SelectIntent` → `Commit`。结算先于决策。
- 优先级：`Forced` → 手动热栏 → 宿主 utility → 自动减伤 → 框架共通 → 自动盾姿 → 副本技能 → 激活 Plan → `High` → Resolver（`Always → Gcd → Ogcd`）。
- 兜底：Resolver 无动作后，`TryAfterRotationTrueNorth` 与特殊迷宫锐眼追击补位（未声明 `ManagesAutoTrueNorth()` 且受 `AutoTrueNorth` 控制；声明者仍受 `ICombatFrame.AutoTrueNorthEnabled` 约束，且 ≥50 威力近战支持 550ms 紧急救场窗）；多变复活且 ACR 声明即刻咏唱时不主动耗 Swiftcast。
- `Forced` 可打断 plan；上层抢占暂停扣步预算（`preempted: true`）；减伤/共通/盾姿/副本技能不推进也不打断 plan，对声明 `"auto-interrupt"`/`"esuna"` 的 ACR 让权。
- `WeaveTiming.Asap` oGCD 在 `CanSubmitGcd` 为真时顺延一帧；plan oGCD 被挡且 GCD 进排队窗时走 `High`/Resolver。

## 战斗相关性 Gate 与开怪窗口

- Plan 与常规 Resolver 在玩家 `InCombat != false`、目标 `InCombat == true`、倒计时中或开怪窗口内开放；`Forced`/`High`/`utility` 不拦；激活中 plan 按 `combatRelevant || State == Active` 运行。
- 否则先跑 `Pull`；主动攻击开且选中有效敌时跑 `Always → Gcd → Ogcd`（`IsProactiveAttack`，不开爆发/用药/换目标；默认关，坦克在 `DungeonTrash` 对非 Boss/假人排除主动攻击、走 `Pull`）。倒计时仅收 `PrePull`/`PlanRequest`，归零前 GCD 剩 0 开放预备插槽。
- `PullWindowTracker` 在倒计时进 `100ms`（`PullLeadMs`）或 `1000ms`（`PullReacquireMs`）内消失时开窗，持续 `3000ms` 自关，取消不开窗，换 scope 作废。

## 提交门、Plan 状态与结算

- 提交门走 `ExecutionWindowGates.Allows`（框架技走 `AllowsFrameworkAction`）：关闸 → lane 队列 → 插槽容量（plan 受 `!ServerAckPending && WeavesThatFit > 0` 约束，常规 `AllowedWeaves`）→ 时机。
- 关闸释放条件为“GCD 进排队窗”或“周期号翻页”且激活仍在进行；`Interrupt` 清 `_bound`、重置步预算并置 `Interrupted`；可见性看 `ProgressSequence`。
- 本地成功生效事件的多目标列表首项须与事件目标一致。动画目标有效且出现在列表内时用它关联敌方提交（同动画目标按 FIFO）；没有动画目标凭证时，精确目标优先于命中列表候选（多个同目标按 FIFO），命中列表包含提交目标即可确认（同目标多个候选按 FIFO，不同目标并存按歧义放弃），不再依赖 ACR 目录声明。动画目标候选与精确目标/缺目标通配候选并存时按歧义放弃；缺目标通配与命中列表候选并存时同样放弃。保留同批冲突、提交水位和去重检查。
- attempt 从 `Submitted` 只转移一次并写单条终态，`AttemptLedger.Transition` 与 `FindMatchingAttempt` 双重拦截重复结算。包侧异常在边界隔离（resolver → `NoDecision`，plan → `CallbackFault`，`OnUpdate` → 记诊断）。

## 调试日志、裁决与失败模式

- `ACR no-decision:` 区分无规则/全拒/主动停；`ACR plan:` 记五标量差分；`ACR frame skip:` `500ms` + `LogChangeGate` `3s`；`ACR diag:` `250ms`/键。`DebugVerdictRegisters` 零分配先于日志门控写入。
- `PlanCoordinator.ObserveCountdown`（先于 `CheckBoundaries`）全程观测倒计时与 `CountdownOffsetMs` 步骤，取消时 `Cancel(CountdownCancelled)` 并清 opener 去重。
- `_submittedThisFrame` 保证每帧至多提交一次；道具/药水失败跳过本步继续 plan，不触发 `FailurePolicy`/`MaxRetries`。

## 验证

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host -AllTests
```
