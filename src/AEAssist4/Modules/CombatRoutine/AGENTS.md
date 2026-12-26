# CombatRoutine — ACR 的宿主编排

命名空间 `AEAssist4.CombatRoutine`；动作出口 `CombatScheduler.Submit`，每帧决策入口 `CombatRoutineFrameCoordinator`。

## 本目录顶层类型

- `CombatRoutineModule` — 三态控制条（`SegmentedStateBar`）、浮窗发射器与 `SegmentedTabs` 页签（概览与时间轴 / ACR 仓库 / 时间轴仓库 / 开发者）；`Update()` 为空实现，热键录制超时由 `RotationOverlayRenderer` 驱动。
- `RotationPanel` — 4 个 `partial`：`RotationPanel.cs`（状态卡片、概览/时间轴与执行策略）、`RotationPanel.Repositories.cs`（外部 ACR 仓库）、`RotationPanel.TimelineRepositories.cs`（外部时间轴仓库）、`RotationPanel.Developer.cs`（加载清单、热重载与诊断树）。
- `AcrComponentRenderer` — `internal static` 声明式控件渲染器（`DrawComponentsInCards` / `DrawWidgetOnly` / `DrawOne`）。
- `HotkeyFormatter` — `internal static` 键位格式化（`Format` 缩写 `C`/`S`/`A`、`Describe` 全称、`KeyName`）。

## 直属子目录

- `Scheduling/` — 帧调度、plan、lane、提交门、手操插队、自动减伤、`GlobalTrueNorthPlanner`（2 层/45s 真北 EDF 预留、防抢跑与打包）与 attempt ledger，见 `Scheduling/AGENTS.md`。
- `Rotation/` — ACR 发现、可回收 ALC 加载、ABI 握手与热重载/卸载（`RotationManager`、`PackageAssemblyLoadContext`、`PackageInvocationRegistry`、`PackageRotationProxy`、`RotationFactStore`）。
- `Repository/` — 外部 ACR/时间轴仓库探查、安装与卸载（`AcrRepositoryService`/`UrlResolver`/`Manifest`/`Models`/`AcrPackageInstaller`，`TimelineRepositoryService`/`Installer`/`UrlResolver`/`Models`）；见 `docs/contracts/external-acr-repo-v1.md` 与 `TimelineRepositoryLayout`。
- `Timeline/` — 外部时间轴加载、C# 脚本宿主、监听执行与身位叶通道（`CombatTimelineService`、`CombatTimelineProvider`、`EncounterTimelineLoader`、`TimelineInterpreter`、`TimelineScriptHost`、`EncounterSensorHost`、`EncounterPhaseTracker`、`TimelineFightRecapTracker`、`MeleePositionalPlanChannel`、`TimelinePositionalGuidanceChannel`）。
- `Targeting/` — 帧采样发布（`CombatFramePublisher`、`ReadOnlyArrayMemoryManager`）、目标记忆/解析与 `Selection/` 敌对准入及拒绝记忆。
- `Ui/` — 作者 UI 会话、状态胶囊、DTR 栏与浮窗（`RotationOverlayRenderer`、`StatusCapsule`、`CombatDtrBar`〔命名空间 `AEAssist4.CombatRoutine`〕、`SettingsDrawer`、`AcrHubWindow`、`AcrPanelContext`、`HostCombatControlsFacade`、`RotationUiService`、`BindingDispatcher`、`HotkeyIconResolver`、`FrameworkCombatToggle`、`MeleePositionalOverlay`〔消费 `MeleePositionalHint`/`MeleePositionalGuides`，设置存于 `CombatRoutineSettings.ShowMeleePositionalIndicator`/`MeleePositionalStyle`，由 `InterfaceModule` 编辑〕）。
- `Diagnostics/` — `CombatRoutineDebugStateProvider`（`verdicts`）、`PlayerStatsDebugStateProvider`（`stats`）、`ActionPotencyDebugStateProvider`（`actions`）、`WorldProbe` / `WorldProbeLines`（`WORLD`）。
- `Hosting/` — `CombatRoutineHostAbilitiesFacade`（纯值能力与白名单服务，含 `IMeleePositionalPlanChannel`/`ICasterMoveCommitmentChannel`，`IClock` 必填，`Log` 限流 20/s，Dispose 后抛 `ObjectDisposedException`）。
- `Hotkeys/` — `CombatRoutineHotkeys`（`[Service]`，非 `IFrameworkUpdate`）、`HotkeyCapture`、`ICombatHotkeyInput`、`DalamudKeyStateHotkeyInput`。
- `Timing/` — `CombatRoutineClockProvider`：包装 `IComputeClock` 微秒读数为 `ICombatRoutineClock`（不可用 `IClock`，由 `ClockPrecisionTests` 锁定）。

## 局部约定

1. 调度链时间只来自帧；帧外 stop/reload/换 scope 用 `CombatScheduler._lastFrameMs`，不用 `IClock` 或 `TickCount64`。
2. 热重载在框架线程同步等待；ImGui 回调不得复用跨 ALC 卸载的本帧快照。
3. `ExpectedKind` 须覆盖 `UiControlKind` 全值且与 `DrawOne` 的 `switch` 同步，否则控件静默不画。
4. 热键：`Observe` 先于 `IsRecording`；录制期仍调 `EvaluateHotkeys` 但回调为 `static _ => false`；修饰键不算主键、`Esc` 优先、`reloadRequested` 后当帧直接 `return`。
5. 结构化战斗日志：战斗、调度、plan、请求、选敌、帧采样、副本/职业时间轴及 ACR 日志按 `combat-log-v1` 写入 `CombatLog`（`combat.*` / `sched.*` / `plan.*` / `req.*` / `target.*` / `frame.*` / `enc.*` / `job.*` / `acr.log`，规范见 `docs/combat-log-schema-v1.md`）。

## Rotation：包生命周期与 ABI 握手

- 整目录全有或全无：任一步失败返回 null；校验 `CombatRoutinePackageAttribute` 的 package id 与 `ContractVersion` ∈ `[MinSupported, Current]`，不兼容记 `IncompatibleContractVersion`（`RotationManager.TryCreateCandidate`）。
- 重载遵循 break-before-make：停旧会话（拒新回调 → drain → `Exit` → 释放 root → `ALC.Unload`）再装新 DLL；`AcrRootDirectory` 由 `RuntimePathLayout.ResolveAcrRootDirectory` 解析。
- session 先入 `PackageInvocationRegistry` 再执行包代码；释放路径保证 `context.Unload()`；`_sessions`/`_records` 以 `Interlocked.Exchange` + `Volatile` 原子替换；选中失败补投退出走 `OnExitForFailedSelection()`。

## Timeline、Targeting 与 Ui

- `Timeline/`：`RuntimePathLayout.ResolveTimelinesDirectory` 解析 `encounters/` 与 `jobs/`（按 `territoryId` 匹配分类目录）；职业轴以 `.job.json` 关联 C# 脚本（`ITimelineJobScript`+`ITimelineJobPlan`），`.encounter.json` 可选 `scripts[]`（`ITimelineEncounterScript`）及 `positionalLocks[]`/事件 `positionalLock`（透传至 `CombatTimeline.PositionalLocks`）。`TimelineDocumentValidator` 校验 schema v4 白名单与相对路径；`TimelineScriptCompiler` 开放完整程序集与 `unsafe`；`TimelineScriptEntryAnalyzer`/`TimelineScriptShapeAnalyzer`（`TLSC001`–`TLSC004`）与 `TimelineScriptPlanExtractor`（`TLPL001`–`TLPL014`）/`TimelineEncounterPlanExtractor`（`TLEN001`–`TLEN008`）提取计划并拒未声明引用（`InvalidReference`）。`EncounterSensorHost` 先于 `EncounterPhaseTracker.Tick` 求值变量（独立熔断）；`EncounterPhaseTracker` 初始容量 `1024` 并维护 `done_<phaseId>`；`TimelineInterpreter` 零分配按阶段执行与 `.Confirm`/`HoldBurst` 结算（`Publish` 失败保留旧快照、`ResetRun` 复位 `Flags`/`Ints`）；`TimelineScriptHost` 托管 `ITimelineJobContext`（含 `ReserveTrueNorth`/`PlanTrueNorthWindow`/`SetTrueNorthPolicy` 写 `TimelinePositionalGuidanceChannel` 并随切阶段/熔断复位）与异常（1 构造/3 连续）/超时（5 帧 >1.0ms）熔断器；`MeleePositionalPlanChannel` 接收 4 步 `MeleePositionalPlan`（旧包自动回退 `"melee.desired_positional"`）与 `GlobalTrueNorthPlanner` 驱动 `WorldHints.MeleePositional`。
- `Targeting/`：`TryPublish` 按双缓冲 → 事件窗口 → generation → 帧头 → 目标记忆 → 事件 → 玩家 → 实体/小队/状态 → 动作 → 量谱 → 默认值 → 复查 generation → 索引 → `OnPublished` 推进；跳帧不回调、事件窗口无条件推进（异常转 `CombatEventBatch.Loss`）、量谱非法仅丢量谱区、双缓冲仅当帧有效。`RunFrame` 先于时间轴与调度器跑 `ICombatFrameTargetSelector`，活动 ACR 经 `IAoeTargetingProvider` 写 `CombatFrame.AoeTargeting`，切硬目标调 `OnProgrammaticTargetSelected`；`Targeting/Selection/` 经 `HostileTargetAdmission` 与 `TargetRejectionMemory`（记 562、不记 566）在 `IActionExecutionHost.Freeze` 拒目标。
- `Ui/`：`RotationUiService`（`.cs`/`RotationUiStore.cs`/`RotationUiSchema.cs`）经 `IRotationUiSession` 改值/派发并落盘，`RotationUiSchema.Freeze` 冻结全部扩展字段。`RotationOverlayRenderer`（优先级 7，`LayoutFlushThrottleMs = 500`）绘浮窗、`StatusCapsule`、`SettingsDrawer` 与 `IAcrStandalonePanel`（`Draw()` 禁磁盘 IO）；`AcrHubWindow`/`SettingsDrawer` 共用子页，图标经 `HotkeyIconResolver`（`HotkeyIconSkin`）解析、`IMemApiIcon` 每帧重取；`CombatDtrBar`（优先级 8）刷服务器信息栏。

## 验证

```powershell
dotnet build src/AEAssist4 -c Debug -p:Platform=x64
dotnet build test/AEAssist4.CombatRoutine.Tests -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -automated -noColor
```
