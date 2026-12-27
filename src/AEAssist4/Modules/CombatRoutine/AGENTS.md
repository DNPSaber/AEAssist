# CombatRoutine — ACR 的宿主编排

命名空间 `AEAssist4.CombatRoutine`；动作出口 `CombatScheduler.Submit`，每帧决策入口 `CombatRoutineFrameCoordinator`。

## 本目录顶层类型

- `CombatRoutineModule` — 三态条、浮窗发射器与 `SegmentedTabs`（概览/当前 ACR/开发者）。`Update()` 为空，热键录制超时由 `RotationOverlayRenderer` 驱动。
- `CombatSearchItems` — 战斗设置、时间轴、热键与面板的搜索目标。
- `RotationPanel` — 状态、执行策略与当前 ACR；分文件管理当前 ACR 选择、加载清单、热重载与诊断树（`Developer`）。
- `AcrComponentRenderer` — `internal static` 声明式控件渲染器（`DrawComponentsInCards` / `DrawWidgetOnly` / `DrawOne`）。
- `HotkeyFormatter` — `internal static` 键位格式化（`Format` 缩写 `C`/`S`/`A`、`Describe` 全称、`KeyName`）。

## 直属子目录

- `Scheduling/` — 帧调度、plan、lane、提交门、手操插队、自动减伤、`GlobalTrueNorthPlanner`（2 层/45s EDF 预留）、停步预告与 attempt ledger，见 `Scheduling/AGENTS.md`。
- `Rotation/` — ACR 发现、可回收 ALC 加载、ABI 握手与热重载/卸载（`RotationManager`、`PackageAssemblyLoadContext`、`PackageInvocationRegistry`、`PackageRotationProxy`、`RotationFactStore`）。
- 旧 `Repository/`（v1 外部 ACR/时间轴仓库安装器与页签）已退役；外部 ACR 由 `Rotation/` 从用户/内置 `ACR/` 目录加载，时间轴/副本内容统一从 `Packs/` 内容包发现（`ContentPacks/`）。
- `Timeline/` — 时间轴加载、脚本宿主、监听与身位叶通道（`CombatTimelineService`、`CombatTimelineProvider`、`EncounterTimelineLoader`、`EncounterForecastLoader`、`EncounterForecastProjector`、`EncounterForecastSourceCollector`、`EncounterForecastRuntime`、`TimelineInterpreter`、`TimelineScriptHost`、`EncounterSensorHost`、`EncounterPhaseTracker`、`MeleePositionalPlanChannel`、`TimelinePositionalGuidanceChannel`）。
- `Targeting/` — 帧采样发布（`CombatFramePublisher`、`ReadOnlyArrayMemoryManager`）、目标记忆/解析与 `Selection/` 敌对准入及拒绝记忆。
- `Ui/` — 作者 UI 会话、状态胶囊、DTR 栏与浮窗（`RotationOverlayRenderer`、`StatusCapsule`、`CombatDtrBar`、`SettingsDrawer`、`AcrHubWindow`、`HostCombatControlsFacade`、`RotationUiService`、`MeleePositionalOverlay`〔消费 `MeleePositionalHint`/`Guides`，设置见 `ShowMeleePositionalIndicator`/`MeleePositionalStyle`〕）。
- `Diagnostics/` — `CombatRoutineDebugStateProvider`（`verdicts`）、`PlayerStatsDebugStateProvider`（`stats`）、`ActionPotencyDebugStateProvider`（`actions`）、`WorldProbe` / `WorldProbeLines`（`WORLD`）。
- `Hosting/` — `CombatRoutineHostAbilitiesFacade`（能力与白名单服务，含 `IMeleePositionalPlanChannel`/`ICasterMoveCommitmentChannel`，`IClock` 必填，`Log` 限流 20/s，Dispose 后抛 `ObjectDisposedException`）。
- `Hotkeys/` — `CombatRoutineHotkeys`（`[Service]`，非 `IFrameworkUpdate`）、`HotkeyCapture`、`ICombatHotkeyInput`、`DalamudKeyStateHotkeyInput`。
- `Timing/` — `CombatRoutineClockProvider`：包装 `IComputeClock` 微秒读数为 `ICombatRoutineClock`（不可用 `IClock`，由 `ClockPrecisionTests` 锁定）。

## 局部约定

1. 调度链时间只来自帧；帧外 stop/reload/换 scope 用 `CombatScheduler._lastFrameMs`，不用 `IClock` 或 `TickCount64`。
2. 热重载在框架线程同步等待；ImGui 回调不得复用跨 ALC 卸载的本帧快照。
3. `ExpectedKind` 须覆盖 `UiControlKind` 全值且与 `DrawOne` 的 `switch` 同步，否则控件静默不画。
4. 热键：`Observe` 先于 `IsRecording`；录制期仍调 `EvaluateHotkeys` 但回调为 `static _ => false`；修饰键不算主键、`Esc` 优先、`reloadRequested` 后当帧直接 `return`。
5. 结构化战斗日志：战斗、调度、plan、请求、选敌、帧采样、时间轴及 ACR 日志按 `combat-log-v1` 写入 `CombatLog`（`combat.*`/`sched.*`/`plan.*`/`req.*`/`target.*`/`frame.*`/`enc.*`/`job.*`/`acr.log`；见 `combat-log-schema-v1.md`）。

## Rotation：包生命周期与 ABI 握手

- 整目录全有或全无：任一步失败返回 null；校验 `CombatRoutinePackageAttribute` 的 package id 与 `ContractVersion` ∈ `[MinSupported, Current]`，不兼容记 `IncompatibleContractVersion`（`RotationManager.TryCreateCandidate`）。
- 重载遵循 break-before-make：停旧会话（拒新回调 → drain → `Exit` → 释放 root → `ALC.Unload`）再装新 DLL；`AcrRootDirectory` 由 `RuntimePathLayout.ResolveAcrRootDirectory` 解析。
- session 先入 `PackageInvocationRegistry` 再执行包代码；释放路径保证 `context.Unload()`；`_sessions`/`_records` 以 `Interlocked.Exchange` + `Volatile` 原子替换；选中失败补投退出走 `OnExitForFailedSelection()`。
- v3 候选（B09）：`PackageRotationProxy` 已实现 `BuildCandidates`/`NotifyCandidateAccepted` 与 `InvokeOutlook`（build+accepted 齐全才启用）；`RotationManager` 注册独立候选/前瞻 cell，`RotationCandidateValidator` 拒 v1/v2 声明协作能力（`InvalidDefinition`）；`InvokeOutlook` 已接调度（普通决策点至多一次），候选事务与 Outlook 桥见 `Scheduling/AGENTS.md`。
- Outlook 读回（B12/B13）：`CombatRoutineService` 仅移动中且非手动接管把预告并入 StopFlush，公开 `TryGetOutlookCastPreview`/`IsPendingQueuedCastFreezeActive`/`IsPendingQueuedCastActive`/`IsStopFlushDeferringCastNow`；暂停/停止/禁用/手操/换目标/切阶段/卸载清预告与 pending；仅硬读条受理且 attempt 记账后置 pending freeze。

## Timeline、Targeting 与 Ui

- `Timeline/`：`RuntimePathLayout.OfficialTimelineDirectory`（`Packs/_official/timeline`）提供 `encounters/` 与 `jobs/`；职业轴以 `.job.json` 关联脚本（`ITimelineJobScript`+`ITimelineJobPlan`），`.encounter.json` 可选 `scripts[]` 及 `positionalLocks[]`/事件 `positionalLock`。脚本/计划提取器拒未声明引用（`InvalidReference`）。`EncounterSensorHost` 先于 `EncounterPhaseTracker.Tick` 求值（独立熔断）；`TimelineInterpreter` 零分配按阶段执行与 `.Confirm`/`HoldBurst` 结算（`Publish` 失败保留旧快照、`ResetRun` 复位 `Flags`/`Ints`）；`TryPreAdvancePhase` 产出唯一观测并被幂等 `Tick` 消费，`TimelineSessionCoordinator` 经 `CombatTimelineService.PublishObservation` 原子发布 `RunGeneration`/阶段/预报；`EncounterForecastLoader` 只发现同目录 `<slug>.forecast.json` 并绑定（错误/失配/歧义整份隔离，缺失按旧轴，不入哈希/不作候选）；`EncounterForecastSourceCollector`/`Projector`/`Runtime` 在 `PublishObservation` 后按标量缓存投影 `EncounterForecastView`/`ActionConstraintView`，`PackageRotationProxy` 注入 `DecisionView.Forecast`/`Constraints`。
- `Targeting/`：`TryPublish` 按双缓冲→事件窗口→generation→帧头→目标记忆→事件→玩家→实体/小队/状态→动作→量谱→默认值→复查 generation→索引→`OnPublished` 推进；跳帧不回调、事件窗口无条件推进、量谱非法仅丢量谱区、双缓冲仅当帧有效。`RunFrame` 先于时间轴与调度器跑 `ICombatFrameTargetSelector`，活动 ACR 经 `IAoeTargetingProvider` 写 `AoeTargeting`；`Targeting/Selection/` 经 `HostileTargetAdmission`/`TargetRejectionMemory` 在 `Freeze` 拒目标。
- `Ui/`：`RotationUiService`（`RotationUiStore`/`RotationUiSchema`）经 `IRotationUiSession` 改值/派发，`RotationUiSchema.Freeze` 冻结扩展字段。`RotationOverlayRenderer`（优先级 7，`LayoutFlushThrottleMs = 500`）绘浮窗/`StatusCapsule`/`SettingsDrawer`/`IAcrStandalonePanel`（`Draw()` 禁磁盘 IO）；`AcrHubWindow`/`SettingsDrawer` 共用子页。

## 验证

```powershell
dotnet build src/AEAssist4 -c Debug -p:Platform=x64
dotnet build test/AEAssist4.CombatRoutine.Tests -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -automated -noColor
```
