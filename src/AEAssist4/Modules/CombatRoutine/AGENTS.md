# CombatRoutine — ACR 的宿主编排

命名空间 `AEAssist4.CombatRoutine`；动作出口 `CombatScheduler.Submit`，每帧决策入口 `CombatRoutineFrameCoordinator`。

## 本目录顶层类型

- `CombatRoutineModule` — 三态控制条（`SegmentedStateBar`）、浮窗发射器与 `SegmentedTabs` 页签（概览与时间轴 / ACR 仓库 / 时间轴仓库 / 开发者）；`Update()` 为空实现，热键录制超时由 `RotationOverlayRenderer` 驱动。
- `RotationPanel` — 4 个 `partial`：`RotationPanel.cs`（状态卡片、概览/时间轴与执行策略）、`RotationPanel.Repositories.cs`（外部 ACR 仓库）、`RotationPanel.TimelineRepositories.cs`（外部时间轴仓库）、`RotationPanel.Developer.cs`（加载清单、热重载与诊断树）。
- `AcrComponentRenderer` — `internal static` 声明式控件渲染器（`DrawComponentsInCards` / `DrawWidgetOnly` / `DrawOne`）。
- `HotkeyFormatter` — `internal static` 键位格式化（`Format` 缩写 `C`/`S`/`A`、`Describe` 全称、`KeyName`）。

## 直属子目录

- `Scheduling/` — 帧调度、plan 状态机、lane、提交门、手操插队、自动减伤与 attempt ledger，见 `Scheduling/AGENTS.md`。
- `Rotation/` — ACR 包发现、可回收 ALC 加载、ABI 握手、回调门控与热重载/单包卸载（`RotationManager`、`PackageAssemblyLoadContext`、`PackageInvocationRegistry`、`PackageRotationProxy`、`RotationFactStore`）。
- `Repository/` — 外部 ACR 与时间轴仓库探查、安装与卸载（`AcrRepositoryService`/`UrlResolver`/`Manifest`/`Models`/`AcrPackageInstaller`，`TimelineRepositoryService`/`Installer`/`UrlResolver`/`Models`）；规范见 `docs/contracts/external-acr-repo-v1.md` 与 `TimelineRepositoryLayout`。
- `Timeline/` — 外部 JSON 时间轴加载、C# 阶段/感知脚本宿主与监听执行引擎（`CombatTimelineService`、`CombatTimelineProvider`、`EncounterTimelineLoader`、`TimelineInterpreter`、`TimelineScriptHost`、`EncounterSensorHost`、`EncounterPhaseTracker`、`TimelineFightRecapTracker`）。
- `Targeting/` — 帧采样发布（`CombatFramePublisher`、`ReadOnlyArrayMemoryManager`）、目标记忆/解析与 `Selection/` 敌对准入及拒绝记忆。
- `Ui/` — 作者 UI 会话、状态胶囊、DTR 栏与浮窗渲染（`RotationOverlayRenderer`、`StatusCapsule` 与 `CombatDtrBar`〔命名空间 `AEAssist4.CombatRoutine`〕、`SettingsDrawer`、`AcrHubWindow`、`AcrPanelContext`、`HostCombatControlsFacade`、`RotationUiService`、`BindingDispatcher`、`HotkeyIconResolver`、`FrameworkCombatToggle`）。
  - `MeleePositionalOverlay` 使用当帧的 `MeleePositionalHint` 和 `MeleePositionalGuides` 绘制背后或侧面提示、辅助范围与玩家判定点。开关与外观保存在 `CombatRoutineSettings.ShowMeleePositionalIndicator` / `MeleePositionalStyle`，在主窗口「界面 → 身位与辅助」（`InterfaceModule`）编辑。
- `Diagnostics/` — `CombatRoutineDebugStateProvider`（`verdicts`）、`PlayerStatsDebugStateProvider`（`stats`）、`ActionPotencyDebugStateProvider`（`actions`）、`WorldProbe` / `WorldProbeLines`（`WORLD`）。
- `Hosting/` — `CombatRoutineHostAbilitiesFacade`（五项纯值能力，`IClock` 必填，`Log` 限流 20 条/秒，Dispose 后抛 `ObjectDisposedException`）。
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

- `Timeline/`：由 `RuntimePathLayout.ResolveTimelinesDirectory` 解析目录（支持 `encounters/` 与 `jobs/` 下按 `territoryId` 匹配的 `savage`/`extreme`/`ultimate` 等分类子目录），ACR 仅注册 mutation/command/hotkey/fact，职业对策轴以薄 `.job.json` 清单关联 C# 脚本（`ITimelineJobScript` + `ITimelineJobPlan`），`.encounter.json` 可选附带 `scripts[]`（`ITimelineEncounterScript`）。`TimelineDocumentValidator` 校验 schema v4 顶层白名单与 `scripts[]` 相对路径，`TimelineScriptCompiler` 开放完整 .NET/宿主/插件程序集与 `unsafe` 能力，`TimelineScriptEntryAnalyzer` 发现公共入口类，`TimelineScriptShapeAnalyzer`（`TLSC001`–`TLSC004`）提取 `Configure` 与方法组回调元数据，`TimelineScriptPlanExtractor`（`TLPL001`–`TLPL014`）/ `TimelineEncounterPlanExtractor`（`TLEN001`–`TLEN008`）提取计划并校验白名单/离散变量域（未声明引用拒为 `InvalidReference`）。`EncounterSensorHost` 帧内先于 `EncounterPhaseTracker.Tick` 求值副本感知变量供 `TimelinePhaseTriggerKind.Variable` 消费并独立熔断隔离（跳闸不影响 `TimelineSchedule` 与职业脚本）；`EncounterPhaseTracker` 初始容量 `1024`（按需扩容），自动维护 `done_<phaseId>`；`TimelineInterpreter` 按阶段分桶零分配执行与 `.Confirm`/`HoldBurst` 租约结算（`Publish` 失败保留旧快照、`ResetRun` 复位 `Flags`/`Ints`）；`TimelineScriptHost` 托管 `ITimelineJobContext` 与异常（1 构造/3 连续）/超时（5 帧 >1.0ms）熔断器。
- `Targeting/`：`TryPublish` 按双缓冲 → 事件窗口 → generation → 帧头 → 目标记忆 → 事件 → 玩家 → 实体/小队/状态 → 动作 → 量谱 → 默认值 → 复查 generation → 索引 → `OnPublished` 推进。跳帧不触发回调；事件窗口无条件推进，批异常转 `CombatEventBatch.Loss`；量谱非法仅丢量谱分区；双缓冲切片仅当帧有效。`RunFrame` 先于时间轴与调度器跑 `ICombatFrameTargetSelector`，活动 ACR 经 `IAoeTargetingProvider` 写 `CombatFrame.AoeTargeting`，切硬目标同步 `OnProgrammaticTargetSelected`；`Targeting/Selection/` 经 `HostileTargetAdmission` 与 `TargetRejectionMemory`（记 562、不记 566）在 `IActionExecutionHost.Freeze` 拒指定 `ObjectId`。
- `Ui/`：`RotationUiService`（`RotationUiService.cs`/`RotationUiStore.cs`/`RotationUiSchema.cs`）经 `IRotationUiSession` 改值/派发并校验落盘，`RotationUiSchema.Freeze` 须冻结全部扩展字段。`RotationOverlayRenderer`（优先级 7，`LayoutFlushThrottleMs = 500`）绘制浮窗、`StatusCapsule`、`SettingsDrawer` 与弹出 `IAcrStandalonePanel`（`Draw()` 不做磁盘 IO）；`AcrHubWindow` 与 `SettingsDrawer` 共用子页，图标经 `HotkeyIconResolver`（复用 `HotkeyIconSkin`）解析，`IMemApiIcon` 每帧重取；`CombatDtrBar`（优先级 8）刷新服务器信息栏。

## 验证

```powershell
dotnet build src/AEAssist4 -c Debug -p:Platform=x64
dotnet build test/AEAssist4.CombatRoutine.Tests -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -automated -noColor
```
