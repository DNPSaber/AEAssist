# Core / Framework — 机制层

命名空间 `AEAssist4.Framework.*`，只放框架机制。

## 本目录顶层类型

- `CoreVersionInfo` — 主窗口版本展示与运行版本号。
- `ReleaseNotes` / `ReleaseNote` — 内嵌发布历史与升级快照；`Windows/ReleaseNotesPage` 展示后记录已读版本。
- `RuntimePathLayout` — 统一解析安装目录与用户数据目录（`ACR/`、`Packs/`〔`BundledPacksDirectory`/`OfficialPackDirectory`/`LocalPackDirectory`/`OfficialGlobalDirectory`/`OfficialDutiesDirectory`/`LocalDutiesDirectory`〕、`Tools/`、`Log/`，支持 `DataRootOverride`、双层 `Bundled*` 与 `Output/<Cfg>/` 开发布局）。

## 直属子目录

- `Async/` — `ContextFreeTask` 与 awaiter，`ManagedBackgroundWorkHost` 统一跟踪后台任务、取消与限时排空。
- `Automation/` — 副本动作选择、提交复核，新月岛辅助与多变技能目录、触发条件与 ACR 后补位。
- `Di/` — 组合根 `ServiceRegistrar` 与 `[Service]`。
- `Diagnostics/` — `IDebugStateProvider`、回环 HTTP `DebugRpcServer` 与 `runtime` section。`BoundaryDiagnostics` 记录边界异常次数与限频样本。
- `Lifecycle/` — `IFrameworkUpdate`、`IFrameworkUpdateSuppression`。
- `Localization/` — `ILocalization`、`LocalizationService`。
- `Log/` — `CoreLogger`、五限流门控（`LogChangeGate`/`LogKeyChangeGate`/`LogPeriodicGate`/`LogKeyPeriodicGate`/`LogOnceSet`）、日志脱敏（`LogSanitizer*`）与结构化战斗日志（`CombatLog`/`CombatLogSession`/`CombatLogWriter`/`CombatLogToolsLauncher`/`CombatLogField`/`CombatLogStartInfo`）。
- `MemApi/` 与 `MemApiInterface/` — Dalamud 适配层与接口/DTO（共用 `AEAssist4.Framework.MemApi`），见 `MemApi/AGENTS.md`。
- `Modules/` — `IModule`/`IModuleStartup`/`ModuleManager`/`ModuleInfo`、`ICombatFrameTargetSelector`、`IAoeTargetingProvider`。
- `OnlineData/` — `OnlineDataCenter`（AoE/死刑/无敌名单与支持 `FullDuration`/`OnExpire` 的 `NoCastingStatusTable`）、`OnlineJsonResource<T>`、`GitHubContributorsService`、`EnemyAoeRecorder`；仅真实插件入口启停。
- `Services/` — `Clock`（实现 `IClock`+`IComputeClock`）、`FrameworkDispatcher`、`HostCommandService`（`/ae`）、`HostChatFormatter`、`TimerManager`、`AtomicJsonStore`、`PotionItemResolver`、`DotnetHostResolver`、`StudioToolsService`/`StudioToolsModels`、`WaymarkPeer*`（`DiscoveryService`/`Codec`/`Flags`/`Packet`/`QueryResult`）。
- `Windows/` — `MainWindow`、`MainWindowDock`、`ConfigWindow`、`HostWindowSwitchboard`、`ReleaseNotesPage`、`AboutPage`/`AboutLayout`、`UiFontHandles`（13/11 号烘焙）、`IWindowHost`、`DalamudWindowHost`、`IUiOverlayRenderer`、`HotkeyIconSkin`、`WorldDraw3D`、`OverlayGrid`、`OverlayLayout*`、`OverlayItemKind`。

## Di

- `AddCore` 顺序固定：Dalamud 服务 → `Configuration` → `RuntimePathLayout` → `[Service]` 与 MemApi → 手工注册（`Clock`→`IClock`+`IComputeClock`）→ `[Module]`。
- 三个 `partial void` 钩子（`AddGeneratedDalamudServices`/`AddGeneratedServices`/`AddGeneratedModules`）由源生成器填充，空扫无告警。

## 每帧、时钟与单线程

- `App` 按 `IFrameworkUpdate.Priority` 升序缓存并逐项 try/catch 派发；`IFrameworkUpdateSuppression` 按类型排除（模拟环境排除 `MemApiAction`）。
- 时间受 `AEAS0008` 约束：帧内用 `frame.Header.SampledAtMs`，帧外用 `IClock`（`Clock` 白名单）；搜索/规划预算须用 `IComputeClock`（虚拟时钟单帧静止）。
- `FrameworkDispatcher.Post` 永不内联，仅 `OnFrameworkUpdate`（优先级 0）排空；`SwitchToFrameworkThread()` 返回 `FrameworkThreadHandoff`，未 `MarkFrameworkThread` 同步抛异常。
- `TimerManager` 为无锁单线程最小堆（`Wait(int)`→`TimerDelay`），`EnsureFrameworkThread` 守卫线程亲和性。
- 后台工作交给 `ManagedBackgroundWorkHost`，在拥有者卸载时释放。独立通道与同步边界须说明 `AEAS0010`/`AEAS0011` 豁免原因（见 `src/AEAssist4.Analyzers/AGENTS.md`）。

## Async 与 Log

- 公共异步出口返 `ContextFreeTask`（例外：`SwitchToFrameworkThread()`→`FrameworkThreadHandoff`、`TimerManager.Wait()`→`TimerDelay`），禁 `AsTask()` 泄露裸 `Task`。
- `CoreLogger` async sink 满静默丢行，热路径先判 `IsDebugEnabled && gate.ShouldLog(...)`；门控仅框架线程、换 rotation/resume/restart 须 `Reset`；`Initialize(logDir)` 后 `SetMinimumLevel` 生效，退出调 `Shutdown()`。
- `CombatLog` 以 `volatile` 会话与 `IsFightActive` 守零分配；`CombatLogSession` 在 `{LogDirectory}/combats/` 按 `combat-log-v1` 写单场 `.jsonl` 滚动 50 份（失败 5s 重试）；`CombatLogWriter`（豁免 `AEAS0010`）用 `Channel(16384, Wait)` 非阻塞 `TryWrite` 写盘，缺口/收尾补 `log.dropped` 与 `combat.end`；`CombatLogToolsLauncher` 托管 `ZipArchive` 打包。

## Diagnostics

- `DebugRpcServer` `SemaphoreSlim(4)` 限流（读完再占槽，第 5 个回 429）；投影经 `Post`+`WaitAsync(2000ms)` 在框架线程执行，超时 503 `framework-thread-timeout`；`Project` 禁阻塞/IO/`await`。
- `Start()` 不外抛；`DebugHttpProtocol.ReadRequest` 区分 `Incomplete`/`Malformed`（单行 8 KB、头 16 KB、body 64 KB，`GET`/`POST`）。
- section 故障隔离：`Project=false`→`NotPublished`、异常→`ProviderFault`、超 `MaxSectionBytes` 替换 `{ "unavailable": "ProviderFault", "oversizeBytes": N }`；重名先胜记 Warning。`DebugLogLevelController` 双向同步 `VerboseLog`。

## Localization、Modules 与 Windows

- `LocalizationService`（避 CS0118）：`UiLanguage` 为空跟 Dalamud，`zh*`→`zh-cn.json`，缺省回 `en.json` 再回 key；切换投递框架线程重建，坏 JSON 记 Warning。
- `[Module]` 注册 `IModule` 单例、`IModuleStartup` 调 `ConfigureServices`；`ModuleManager`（优先级 6）按 `Info.Order` 排序并逐项 try/catch。
- `MainWindow`/`MainWindowDock` 为 `internal sealed [Service]`，标题固定 `###` ID；`IWindowHost` 封装 `WindowSystem`。`SettingSearchCatalog` 双语搜索用同键调 `SettingSearch.Label`/`Mark`。浮层经 `IUiOverlayRenderer` 解耦，`HotkeyIconSkin` 归本层。

## 验证

```powershell
dotnet build src/AEAssist4 -c Release -p:Platform=x64
```
