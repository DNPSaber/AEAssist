# CombatRoutine — ACR 的宿主编排

命名空间 `AEAssist4.CombatRoutine`；动作出口 `CombatScheduler.Submit`，每帧决策入口 `CombatRoutineFrameCoordinator`。

## 本目录顶层类型

- `CombatRoutineModule` — 三态条、浮窗发射器与 `SegmentedTabs`（概览/当前 ACR/开发者）；`Update()` 为空，热键录制超时由 `RotationOverlayRenderer` 驱动。
- `CombatSearchItems` — 战斗设置、时间轴、热键与面板搜索目标。
- `RotationPanel` — 状态、执行策略、当前 ACR 选择、加载清单、热重载与诊断树（`Developer`）。
- `AcrComponentRenderer` / `HotkeyFormatter` — `internal static` 声明式控件渲染与键位格式化（`Format`/`Describe`/`KeyName`）。

## 直属子目录

- `Scheduling/` — 帧调度、plan、lane、提交门、手操插队、自动减伤、`GlobalTrueNorthPlanner`（2 层/45s EDF）、停步预告与 attempt ledger，见 `Scheduling/AGENTS.md`。
- `Rotation/` — ACR 发现、可回收 ALC 加载、ABI 握手与热重载/卸载（`RotationManager`/`PackageAssemblyLoadContext`/`PackageInvocationRegistry`/`PackageRotationProxy`/`RotationFactStore`）。外部 ACR 走 `ACR/`，时间轴与副本内容走 `Packs/`（`ContentPacks/`）。
- `Timeline/` — 时间轴加载、脚本宿主、监听与身位叶通道（`CombatTimelineService`/`CombatTimelineProvider`/`EncounterTimelineLoader`/`EncounterForecastLoader`/`EncounterForecastProjector`/`EncounterForecastSourceCollector`/`EncounterForecastRuntime`/`TimelineInterpreter`/`TimelineScriptHost`/`EncounterSensorHost`/`EncounterPhaseTracker`/`MeleePositionalPlanChannel`/`TimelinePositionalGuidanceChannel`）。
- `Targeting/` — 帧采样发布（`CombatFramePublisher`/`ReadOnlyArrayMemoryManager`）、目标记忆与 `Selection/` 准入/拒绝记忆。
- `Ui/` — 作者 UI 会话、状态胶囊、DTR 栏与浮窗（`RotationOverlayRenderer`/`StatusCapsule`/`CompactCapsuleFrameState`/`CombatDtrBar`/`SettingsDrawer`/`AcrHubWindow`/`HostCombatControlsFacade`/`HostHotkeyBindingsFacade`/`HostMechanicsControlsFacade`/`RotationUiService`/`MeleePositionalOverlay`）；三类宿主控制门面均限定于当次 Draw 与当前会话。
- `Diagnostics/` — `CombatRoutineDebugStateProvider`（`verdicts`）、`PlayerStatsDebugStateProvider`（`stats`）、`ActionPotencyDebugStateProvider`（`actions`）、`WorldProbe`/`WorldProbeLines`（`WORLD`）。
- `Hosting/` — `CombatRoutineHostAbilitiesFacade`（能力与白名单，含 `IMeleePositionalPlanChannel`/`ICasterMoveCommitmentChannel`，`IClock` 必填，`Log` 限流 20/s，Dispose 后抛 `ObjectDisposedException`）。
- `Hotkeys/` — `CombatRoutineHotkeys`（`[Service]`，非 `IFrameworkUpdate`）、`HotkeyCapture`、`ICombatHotkeyInput`、`DalamudKeyStateHotkeyInput`。
- `Timing/` — `CombatRoutineClockProvider`：包装 `IComputeClock` 微秒读数为 `ICombatRoutineClock`（禁用 `IClock`，由 `ClockPrecisionTests` 锁定）。

## 局部约定

1. 调度链时间只来自帧；帧外 stop/reload/换 scope 用 `CombatScheduler._lastFrameMs`，不用 `IClock`/`TickCount64`。
2. 热重载在框架线程同步等待；ImGui 回调禁复用跨 ALC 卸载的帧快照。
3. `ExpectedKind` 须覆盖 `UiControlKind` 全值且与 `DrawOne` 的 `switch` 同步。
4. 热键：`Observe` 先于 `IsRecording`；录制期 `EvaluateHotkeys` 回调为 `static _ => false`；修饰键不算主键、`Esc` 优先、`reloadRequested` 后当帧 `return`。
5. 结构化战斗日志按 `combat-log-v1` 写 `CombatLog`（`combat.*`/`sched.*`/`plan.*`/`req.*`/`target.*`/`frame.*`/`enc.*`/`job.*`/`acr.log`）。

## Rotation：包生命周期与 ABI 握手

- 整目录全有或全无：任步失败返 null；校验 `CombatRoutinePackageAttribute` id 与 `ContractVersion` ∈ `[MinSupported, Current]`，不兼容记 `IncompatibleContractVersion`。
- 重载 break-before-make：停旧会话（拒新回调 → drain → `Exit` → 释 root → `ALC.Unload`）再装新 DLL；`AcrRootDirectory` 经 `RuntimePathLayout.ResolveAcrRootDirectory`。
- session 先入 `PackageInvocationRegistry` 再执行包代码；释放保证 `context.Unload()`；`_sessions`/`_records` 以 `Interlocked.Exchange`+`Volatile` 原子替换；选中失败走 `OnExitForFailedSelection()`。
- v3 候选：`PackageRotationProxy` 实现 `BuildCandidates`/`NotifyCandidateAccepted`（齐全才启用）与 `InvokeOutlook`（普通决策点至多一次）；`RotationCandidateValidator` 拒 v1/v2 声明协作能力（`InvalidDefinition`）。
- Outlook 读回：`CombatRoutineService` 通过 `CombatCastTracker` 观察活跃读条、断条和移动锁，与 `CombatScheduler` 协调排队读条冻结，仅在移动中且非手操时把预告并入 StopFlush，公开 `TryGetOutlookCastPreview`/`IsPendingQueuedCastFreezeActive`/`IsPendingQueuedCastActive`/`IsStopFlushDeferringCastNow`；暂停/停/禁/手操/换目标/切阶段/卸载清预告与 pending；仅硬读条受理且 attempt 记账后置 pending freeze。

## Timeline、Targeting 与 Ui

- `Timeline/`：`RuntimePathLayout.OfficialPackDirectory`（`Packs/_official`，`duties/<dutyKey>/timeline/`）提供 `encounter.json` 与 `jobs/<acrId>/<dutyKey>.job.json` + 平铺 `P*.cs`（`ITimelineJobScript`+`ITimelineJobPlan`）；脚本/计划提取器拒未声明引用（`InvalidReference`）。`EncounterSensorHost` 先于 `EncounterPhaseTracker.Tick`（独立熔断）；`TimelineInterpreter` 零分配按阶段执行与 `.Confirm`/`HoldBurst` 结算；`TryPreAdvancePhase` 产出唯一观测供幂等 `Tick` 消费，`TimelineSessionCoordinator` 经 `CombatTimelineService.PublishObservation` 原子发布；`EncounterForecastLoader` 发现同目录 `forecast.json`（外部 `<slug>.forecast.json`）并绑定（错误/失配/歧义隔离，不入哈希/候选），投影注入 `DecisionView.Forecast`/`Constraints`。
- `Targeting/`：`TryPublish` 双缓冲→事件窗口→generation→帧头→目标/事件/玩家/实体/小队/状态/动作/量谱→复查 generation→索引→`OnPublished`；跳帧不回调、量谱非法仅丢量谱；`RunFrame` 先跑 `ICombatFrameTargetSelector`，ACR 经 `IAoeTargetingProvider` 写 `AoeTargeting`；`Selection/` 在 `Freeze` 拒目标。
- `Ui/`：`RotationUiService` 经 `IRotationUiSession` 改值/派发，`RotationUiSchema.Freeze` 冻结扩展字段；`RotationOverlayRenderer`（优先级 7，`LayoutFlushThrottleMs=500`）绘浮窗/`StatusCapsule`/`SettingsDrawer`/`IAcrStandalonePanel`（`Draw()` 禁 IO）。精简字段从 `ICombatFrameConsumer` 提取值，不能跨帧保留借用的实体表。

## 验证

```powershell
dotnet build src/AEAssist4 -c Release -p:Platform=x64
dotnet build test/AEAssist4.CombatRoutine.Tests -c Release -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -automated -noColor
```
