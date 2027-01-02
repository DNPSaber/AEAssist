# AEAssist4 — 插件主工程（Core）

`AEAssist4` 直接实现 `IDalamudPlugin`（`Plugin.cs`），经 `DalamudPackager` 生成 `AEAssist4.json` 与 `AEAssist4.deps.json` 并输出至 `Output/<Config>/AEAssist4/`。线上由 `Plugin` 构造注入 22 个 Dalamud 服务并转发至 `CoreEntry.Initialize`；离线模拟器与测试走 `CoreEntry.Initialize(IServiceCollection, overrides)` 重载。

## 本目录顶层类型

- `Plugin` — `IDalamudPlugin` 入口：构造注入 22 个 Dalamud 服务（不标 `[PluginService]`），委托 `CoreEntry.Initialize` 启动并在 `Dispose` 释放。
- `App` — 全局静态门面：`Resolve<T>()` / `GetServices<T>()` / `Loc()`，缓存 `IServiceProvider`、`BaseDirectory`、`CoreDirectory`、`ResourcesDirectory`、`LogDirectory`，持有唯一的 `IFramework.Update` 订阅点。
- `CoreEntry` — 装配模块、Debug RPC、`HostCommandService`、`UiFontHandles`（同步 `UiGlass`/`UiMouse`）、`HostWindowSwitchboard`、窗口与浮层，挂接 `App.Shutdown`；由 `RuntimePathLayout` 解析 `ACR/`、`TimelineSkills/`、`Packs/`、`Tools/`、`Log/`（开发落 `Output/<Cfg>/`；生产随包只读，持久化默认 `pluginConfigs/AEAssist4/`，支持 `DataRootOverride`）。加载后不自动打开 `MainWindow`。
- `IDalamudHost` — 宿主服务袋（23 项，含 `IGameInteropProvider`、`IDutyState`、`IGameConfig`、`ISigScanner` 等）。
- `DalamudServiceHost` — `IDalamudHost` 实现；`UiBuilder` 由 `IDalamudPluginInterface` 派生，构造参数比 `IDalamudHost` 属性少 1 个（22 项），数量与顺序与 `Plugin` 构造及 `CoreEntry.Initialize` 逐位一致。
- `AssemblyInfo.cs` — 仅声明 `InternalsVisibleTo`（`AEAssist4.CombatRoutine.Tests`、`AEAssist4.NativeLayout.Tests`、`AEAssist4.CombatRoutine.Benchmarks`、`AEAssist4.Simulator`），无顶层类型。

新增宿主服务须同步改 `IDalamudHost`、`DalamudServiceHost`、`CoreEntry.Initialize` 及 `Plugin` 构造参数。

## 直属子目录

- `Branding/` — `AE2Logo.png`（内嵌到 Core，主窗口与模拟器共用）。
- `images/` — `icon.png`（插件清单图标资源）。
- `Config/` — 配置模型、集中常量（`UpdatePriorities` / `ModuleOrder` / `ResourcePaths`）与嵌入 i18n 资源 `loc/{lang}.json`。
- `Framework/` — 机制层 `AEAssist4.Framework.*`：DI、MemApi、生命周期、窗口、日志、i18n、在线数据、诊断。见 `Framework/AGENTS.md` 与 `Framework/MemApi/AGENTS.md`。
- `Modules/` — 业务模块（目录名不入命名空间）：
  - `Home/` — `HomeModule` 战斗状态、快捷操作与系统健康。
  - `CombatRoutine/` — ACR 宿主编排、调度、热键、时间轴与浮层，见 `Modules/CombatRoutine/AGENTS.md`。
  - `ContentPacks/` — 内容包生命周期、统一安装更新与仓库 UI（嵌入 `SystemDataModule.TabContentPacks`），见 `Modules/ContentPacks/AGENTS.md`。
  - `SystemData/` — `SystemDataModule`：系统设置、在线数据与内容包管理页签宿主。
  - `Actions/` — 框架共通技能（`ActionsModule`、`FrameworkActionDecision`/`FrameworkInterruptDecision`/`FrameworkRaiseDecision`）：自动盾姿、内丹、浴血、醒梦、速行、防击退、打断、复活（含多变与新月岛辅助复活）与爆发药配置。
  - `Automation/` — 新月岛辅助职业/多变技能自动配置页。
  - `Mechanics/` — `MechanicsCoordinator` 协调 `EncounterPerceptionPipeline`、`CombatObjectiveBuilder`、`TacticalPlannerRuntime`、`TacticalActuationBridge`（`Actuation/`）与 `PartyStackLanding`；另有 `MechanicsModule`/`EncounterHost`/`AutoHazardSensor`/`RadarGuideBuilder`/`MechanicsRadarOverlayRenderer`；`MechanicsControlService` 共用 IPC 与自绘面板的配置校验、冲突保护和保存路径。`MechanicsSettings.MobilityPolicy` 默认 `Conservative`，关闭时无线程或 IO。见 `docs/mechanics-and-dutyflow.md`。
  - `DutyFlow/` — 惰性纯 JSON 副本流程桥接（`DutyFlowModule`/`DutyFlowService`/`DutyFlowWorldSensor`/`DutyFlowPortAdapters`）：共用当帧 `CombatFrame`，只产移动意图，64 位 `GameObjectId`。`DutyFlowWaypointEditor` 在独立副本上编辑，校验后只写本地稿。见 `docs/mechanics-and-dutyflow.md`。
  - `Movement/` — 统一运动仲裁（`MovementService`/`MovementArbiter`/`MacroNavexController`/`CombatPositioningController`/`CorridorNavexRouter`/`RollingPatchSampler`）：3D 走廊/LoS/高低差经 Navex 取路点，本地 `IMemApiMovement` 执行；优先级 `UserManual > TransitLockout > Mechanics > DutyFlow`。
  - `TargetSelector/` — 场景选敌、高难副本轴与脚本规则、 `DeclarativeDutyTargetRule` + `BuiltInDutyTargetRuleCatalog`（7 项内置副本规则，共享 `DutyTargetRuleSpec`），见 `docs/target-selector.md`。
  - `OnlineData/` — 在线数据中心页面（同步状态、来源与 AoE 名单检索）。
  - `Integrations/` — `IntegrationsModule`：对外 IPC 接口与 ACR 通信桥接。
  - `Interface/` — `InterfaceModule`：常规与效果、浮层与精简胶囊字段、身位与辅助设置。
  - `TankSupportBar/` — 四坦共享支援减热键栏模块与配置。

## 组合与注册

- 组合根为 `Framework/Di/ServiceRegistrar`；`[Service]` / `[Module]` 注册由源生成器产出，不手写 `AddSingleton`；仅 ImGui 热路径使用 `App.Resolve<T>()` / `App.Loc()`。
- `Configuration` 走工厂注册（`GetPluginConfig() as Configuration ?? new Configuration()`），不标 `[Service]`（反序列化要求无参构造且须从宿主读取）。
- 容器单例在 `App.Shutdown` 时按注册逆序释放，服务须无状态或幂等实现 `IDisposable`。

## 每帧管线

- 实现 `IFrameworkUpdate`，`Priority` 取 `Config/UpdatePriorities.cs`：0 `SyncContextDrain`、1 `Timer`、3 `MemApiActionTracking`、5 `CombatRoutine`、6 `ModuleUpdate`、7 `OverlayLayoutFlush`、8 `DtrBar`、9 `WaymarkPeerDiscovery`、10 `DutyFlowFrameUpdate`、11 `MovementArbitration`、12 `LogSanitizerSync`、13 `ContentPackCharacterSync`（2/4 为保留空槽，新服务追加到 13 之后）。`App.Initialize` 按升序缓存并逐项 try/catch 派发；实现 `IFrameworkUpdate` 须标 `[Service]`（`AEAS0006`）。

## 窗口与配置

- 窗口注册集中在 `CoreEntry`：`IWindowHost.Add(MainWindow)`、`Add(MainWindowDock)`（`ConfigWindow` 画在主窗口内，经 `MainWindow.ToggleSettings` 切换），`IWindowHost.Draw` 与 `IEnumerable<IUiOverlayRenderer>` 统一订阅 `IUiBuilder.Draw`。约束规则见 `Framework/AGENTS.md`。
- `Configuration`（命名空间 `AEAssist4.Config`，避开 CS0118）包含 `Version`、`TankSupportBar`、`LastSeenReleaseVersion`、`OverlayControlsOnboardingCompleted`、`UiLanguage`、`DataRootOverride`、`KeepWindowsInScreen`、`ShowDockIcon`、`GlassEffect`/`GlassOpacity`/`GlassPanelOpacity`/`GlassCardOpacity`/`GlassBlur`、`OverlayStyle`、`OverlayVisibility`、`SharedOverlay`、`StatusCapsule`、`DisableInPvp`、`CombatRoutine`、`TargetSelector`、`DutyActions`、`RecordEnemyAoes`、`EnableReadOnlyPacketCapture`、`DebugRpc`、`Probe`、`WaymarkPeerDiscovery`、`Mechanics`、`DutyFlow`，经 `IPluginConfiguration` 持久化。
- `UiLanguage` 为显式界面语言覆盖（空串跟随游戏客户端），修改后立即 `ILocalization.Reload()` 并落盘。
- ACR 宿主设置归 `CombatRoutineSettings`；`PotionStat` 对应 `ItemFood.Params[0].BaseParam.RowId`，`PotionChoices` 为 0 或缺失代表未选。外部 ACR 从用户/内置 `ACR/` 加载；内容统一走 `Packs/`（官方 `_official` 只读）。
- `DebugRpcSettings.Enabled` 默认 false、`Port` 默认 27183；`ProbeSettings` 默认关闭，`SampleIntervalMs = 1000`、`IncludeStatuses = true`。

## 线程与验证

- 框架线程无 ambient `SynchronizationContext`，公共异步出口返回 `ContextFreeTask`，切回框架线程走 `FrameworkDispatcher.Post` 或 `await dispatcher.SwitchToFrameworkThread()`。ACR 热重载在框架线程同步等待，漏 `ConfigureAwait(false)` 会导致死锁。

```powershell
dotnet build src/AEAssist4 -c Release -p:Platform=x64
```
