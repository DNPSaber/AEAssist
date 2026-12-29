# AEAssist4 — 插件主工程（Core）

`AEAssist4` 直接实现 `IDalamudPlugin`（`Plugin.cs`），经 `DalamudPackager` 生成 `AEAssist4.json` 与 `AEAssist4.deps.json` 并输出至 `Output/<Config>/AEAssist4/`。线上由 `Plugin` 构造注入 21 个 Dalamud 服务并转发至 `CoreEntry.Initialize`；离线模拟器与测试走 `CoreEntry.Initialize(IServiceCollection, overrides)` 重载。

## 本目录顶层类型

- `Plugin` — `IDalamudPlugin` 入口：构造注入 21 个 Dalamud 服务（不标 `[PluginService]`），委托 `CoreEntry.Initialize` 启动并在 `Dispose` 释放。
- `App` — 全局静态门面：`Resolve<T>()` / `GetServices<T>()` / `Loc()`，缓存 `IServiceProvider`、`BaseDirectory`、`CoreDirectory`、`ResourcesDirectory`、`LogDirectory`，持有唯一的 `IFramework.Update` 订阅点。
- `CoreEntry` — 装配模块、Debug RPC、`HostCommandService`、`UiFontHandles`（同步 `UiGlass`/`UiMouse`）、`HostWindowSwitchboard`、窗口与浮层，挂接 `App.Shutdown`；由 `RuntimePathLayout` 解析目录与 `ACR/`/`TimelineSkills/`/`Packs/`/`Tools/`/`Log/`（开发落 `Output/<Cfg>/`；生产随包只读，持久化默认 `pluginConfigs/AEAssist4/`，支持 `DataRootOverride`）。加载后不自动打开 `MainWindow`。
- `IDalamudHost` — 宿主服务袋（含 `IGameInteropProvider`、`IDutyState`、`IGameConfig` 等）。
- `DalamudServiceHost` — `IDalamudHost` 实现；`UiBuilder` 由 `IDalamudPluginInterface` 派生，构造参数比 `IDalamudHost` 属性少 1 个，数量与顺序与 `Plugin` 构造及 `CoreEntry.Initialize` 逐位一致。
- `AssemblyInfo.cs` — 仅声明 `InternalsVisibleTo`（`AEAssist4.CombatRoutine.Tests`、`AEAssist4.CombatRoutine.Benchmarks`、`AEAssist4.Simulator`），无顶层类型。

加宿主服务须同步改 `IDalamudHost`、`DalamudServiceHost`、`CoreEntry.Initialize` 及 `Plugin` 构造参数。

## 直属子目录

- `Config/` — 配置模型、集中常量（`UpdatePriorities` / `ModuleOrder` / `ResourcePaths`）与嵌入 i18n 资源 `loc/{lang}.json`。
- `Framework/` — 机制层 `AEAssist4.Framework.*`：DI、MemApi、生命周期、窗口、日志、i18n、在线数据、诊断。见 `Framework/AGENTS.md` 与 `Framework/MemApi/AGENTS.md`。
- `Modules/` — 业务模块（目录名不入命名空间）：
  - `Home/` — `HomeModule` 战斗状态、快捷操作/系统健康。
  - `CombatRoutine/` — ACR 宿主编排、调度、热键、时间轴与浮层，见 `Modules/CombatRoutine/AGENTS.md`。
  - `ContentPacks/` — 内容包索引/解析/生命周期/安装更新与管理 UI（`SystemDataModule.TabContentPacks`，见其 AGENTS.md）。
  - `Actions/` — 框架共通技能（`ActionsModule`、`FrameworkActionDecision` / `FrameworkInterruptDecision` / `FrameworkRaiseDecision`）：自动盾姿（优先 `IJobClient.TankStance`）、内丹、浴血、醒梦、速行、防击退（机制/时间轴预测）、打断、复活（含多变复活，让位 ACR 即刻）与四主属性爆发药配置。
  - `Automation/` — 新月岛辅助职业/多变技能自动配置页（治疗/复活/铁壁/精神镖/锐眼追击）。
  - `Mechanics/` — `MechanicsCoordinator` 协调 `EncounterPerceptionPipeline`（选敌前感知、`SpatialValueZoneSet`）、`CombatObjectiveBuilder`（约束、价值、防击退、位移）、`TacticalPlannerRuntime`（`FutureHazards`、`UnplannedHitContext.ActiveGazes`）、`TacticalActuationBridge`（`Actuation/` `StopAndGuardGate`/`MobilityFsm`/`SprintReservation`/`WalkAndFacingArbiter`/`WorldHintsAndEdgeLog`）。`PartyStackLanding` 校验分摊位移。另有 `MechanicsModule`/`EncounterHost`/`AutoHazardSensor`/`MechanicsRadarOverlayRenderer`。`MechanicsSettings.MobilityPolicy` 默认 `Conservative`，关闭时无线程或 IO。见 `docs/mechanics-and-dutyflow.md`。
  - `DutyFlow/` — 惰性纯 JSON 副本流程桥接（`DutyFlowModule`/`DutyFlowService`/`DutyFlowWorldSensor`/`DutyFlowPortAdapters`）：共用当帧 `CombatFrame`，只产移动意图，64 位 `GameObjectId`，见 `docs/mechanics-and-dutyflow.md`。
  - `Movement/` — 统一运动仲裁（`MovementService`/`MovementArbiter`/`MacroNavexController`/`CombatPositioningController`/`CorridorNavexRouter`/`RollingPatchSampler`）：3D 走廊/LoS/高低差经 Navex `Plan.*` 取路点，首领平面场地礼让机制避险，本地 `IMemApiMovement`（`RMIWalk` + `SetFacing`）执行；优先级 `UserManual > TransitLockout > Mechanics > DutyFlow`。
  - `TargetSelector/` — 场景自动选敌、通用排序与纯 C# 副本规则适配器 `DeclarativeDutyTargetRule` + `BuiltInDutyTargetRuleCatalog`（7 项内置规则：温达斯亚历山大/中央终端/日影地修炼所/蔓德拉战队/朝圣交错路/泰坦歼灭战/恩欧歼殛战，共享 `DutyTargetRuleSpec`），见 `docs/target-selector.md`。
  - `OnlineData/` — 在线数据中心页面（同步状态、来源与 AoE 名单检索）。
  - `Integrations/` — 「插件联动」模块（`IntegrationsModule`：对外 IPC 接口与 ACR 通信桥接说明）。
  - `Interface/` — 「界面」模块（`InterfaceModule`：常规与效果 / 浮层与胶囊 / 身位与辅助）。
  - `TankSupportBar/` — 四坦共享支援减热键栏模块/配置。
- `Branding/AE2Logo.png` — 内嵌到 Core，主窗口与模拟器共用；热键皮肤优先使用游戏图集，否则 ImGui 绘制。

## 组合与注册

- 组合根为 `Framework/Di/ServiceRegistrar`；`[Service]` / `[Module]` 注册由源生成器产出，不手写 `AddSingleton`；仅 ImGui 热路径使用 `App.Resolve<T>()` / `App.Loc()`。
- `Configuration` 走工厂注册（`GetPluginConfig() as Configuration ?? new Configuration()`），不可改为 `[Service]`（反序列化要求无参构造且须从宿主读取）。
- 容器单例在 `App.Shutdown` 时按注册逆序释放，服务须无状态或幂等实现 `IDisposable`。

## 每帧管线

- 实现 `IFrameworkUpdate`，`Priority` 取 `Config/UpdatePriorities.cs`：0 `SyncContextDrain`、`1 Timer`、`3 MemApiActionTracking`、`5 CombatRoutine`、`6 ModuleUpdate`、`7 OverlayLayoutFlush`、`8 DtrBar`、`9 WaymarkPeerDiscovery`、`10 DutyFlowFrameUpdate`、`11 MovementArbitration`、`12 LogSanitizerSync`（2/4 保留空槽，新服务追加到 12 之后）。`App.Initialize` 按升序缓存并逐项 try/catch 派发；漏标 `[Service]` 的 `IFrameworkUpdate` 不会进入管线（无编译告警），排查先核对 `IEnumerable<IFrameworkUpdate>`。

## 窗口与浮层

- 窗口注册集中在 `CoreEntry` 私有构造函数：`IWindowHost.Add(MainWindow)`、`Add(MainWindowDock)`（宿主设置 `ConfigWindow` 画在主窗口内，经 `MainWindow.ToggleSettings` 切换），并将 `IWindowHost.Draw` 与全部 `IEnumerable<IUiOverlayRenderer>` 统一订阅到 `IUiBuilder.Draw`；战斗浮层通过 `IUiOverlayRenderer` 解耦。约束规则见 `Framework/AGENTS.md`。

## 配置

- `Configuration`（命名空间 `AEAssist4.Config`，避开 CS0118）包含 `Version`、`TankSupportBar`、`LastSeenReleaseVersion`、`UiLanguage`、`DataRootOverride`、`DockIconSize`、`KeepWindowsInScreen`、`GlassEffect`/`GlassOpacity`/`GlassPanelOpacity`/`GlassCardOpacity`/`GlassBlur`、`OverlayStyle`、`OverlayVisibility`（`OverlayVisibilitySettings`）、`SharedOverlay`（`SharedOverlaySettings`）、`StatusCapsule`（`StatusCapsuleSettings`）、`DisableInPvp`、`CombatRoutine`、`TargetSelector`、`DutyActions`、`WaymarkPeerDiscovery`、`Mechanics`（`MechanicsSettings`）、`DutyFlow`（`DutyFlowSettings`）、`RecordEnemyAoes`、`DebugRpc`、`Probe`，经 `IPluginConfiguration` 持久化。
- `UiLanguage` 为显式界面语言覆盖（空串跟随游戏客户端），修改后立即 `ILocalization.Reload()` 并落盘。
- ACR 宿主设置归 `CombatRoutineSettings`；`PotionStat` 对应 `ItemFood.Params[0].BaseParam.RowId`，`PotionChoices` 为 0 或缺失代表未选。外部 ACR 从用户/内置 `ACR/` 加载；内容统一走 `Packs/`（官方 `_official` 只读）；旧 v1 安装器退役。
- `DebugRpcSettings.Enabled` 默认 false、`Port` 默认 27183；`ProbeSettings` 默认关闭（排障开启），`SampleIntervalMs = 1000`、`IncludeStatuses = true`。

## 线程

- 框架线程无 ambient `SynchronizationContext`，公共异步出口返回 `ContextFreeTask`，切回框架线程走 `FrameworkDispatcher.Post` 或 `await dispatcher.SwitchToFrameworkThread()`。ACR 热重载在框架线程同步等待，漏 `ConfigureAwait(false)` 会导致死锁。

## 验证

```powershell
dotnet build src/AEAssist4 -c Debug -p:Platform=x64
```
