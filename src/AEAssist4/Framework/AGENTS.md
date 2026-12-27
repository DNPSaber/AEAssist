# Core / Framework — 机制层

命名空间 `AEAssist4.Framework.*`，只放框架机制。

## 本目录顶层类型

- `CoreVersionInfo`（`CoreVersionInfo.cs`）— 主窗口版本展示及实际运行版本号。
- `ReleaseNotes` / `ReleaseNote`（`ReleaseNotes.cs`）— 读取内嵌发布历史及旧版升级快照；`Windows/ReleaseNotesPage` 在主窗口展示后保存已读版本。
- `RuntimePathLayout`（`RuntimePathLayout.cs`）— 统一解析安装目录与持久化用户数据目录（`ACR/`、`Packs/`（`BundledPacksDirectory`/`OfficialPackDirectory`/`OfficialDutiesDirectory`/`OfficialTimelineDirectory`）、`Tools/`、`Log/`，支持 `Configuration.DataRootOverride` 覆盖与双层 `Bundled*` 基线；开发布局兼容 `Output/<Cfg>/`）；旧 `Timelines/`、`Duties/` 字段已删除。

## 直属子目录

- `Async/` — `ContextFreeTask` 与 awaiter。
- `Automation/` — 副本动作选择、提交复核，新月岛辅助技能与特殊迷宫探索多变技能目录、触发条件和 ACR 后补位。
- `Di/` — 组合根 `ServiceRegistrar` 与 `[Service]`。
- `Diagnostics/` — `IDebugStateProvider`、回环 HTTP `DebugRpcServer` 与 `runtime` section。
- `Lifecycle/` — `IFrameworkUpdate`、`IFrameworkUpdateSuppression`。
- `Localization/` — `ILocalization`、`LocalizationService`。
- `Log/` — `CoreLogger`、五个限流门控（`LogChangeGate` / `LogKeyChangeGate` / `LogPeriodicGate` / `LogKeyPeriodicGate` / `LogOnceSet`）、日志脱敏（`LogSanitizer` / `LogSanitizerTracker`）与结构化战斗日志（`CombatLog`、`CombatLogSession`、`CombatLogWriter`、`CombatLogToolsLauncher`、`CombatLogField`/`CombatLogStartInfo`）。
- `MemApi/` 与 `MemApiInterface/` — Dalamud 适配层与接口/DTO（共用命名空间 `AEAssist4.Framework.MemApi`），见 `MemApi/AGENTS.md`。
- `Modules/` — `IModule` / `IModuleStartup` / `ModuleManager` / `ModuleInfo`、`ICombatFrameTargetSelector`、`IAoeTargetingProvider`。
- `OnlineData/` — `OnlineDataCenter`（AoE、死刑、无敌 ID 名单与支持 `FullDuration`/`OnExpire` 分类的 `NoCastingStatusTable` 停手规则表）、`OnlineJsonResource<T>`（后台刷新并缓存最后有效快照）、`GitHubContributorsService`（后台拉取并缓存 GitHub 贡献者名单与头像）、`EnemyAoeRecorder`（本地全队 AoE 采集）；仅随真实插件入口启动、随 Core 卸载停止。
- `Services/` — `Clock`（兼实现 `IClock` 与 `IComputeClock`）、`FrameworkDispatcher`、`HostCommandService`（`/ae` 斜杠命令）、`HostChatFormatter`、`TimerManager`、`AtomicJsonStore`、`PotionItemResolver`、`DotnetHostResolver`（解析 `dotnet`/apphost 与 CoreCLR `DOTNET_ROOT`）、`StudioToolsService` / `StudioToolsModels`（按需从 GitHub Release 下载/更新独立 `AEAssist4-Tools.zip`）、`WaymarkPeer*`（`WaymarkPeerDiscoveryService` / `Codec` / `Flags` / `Packet` / `QueryResult`）。
- `Windows/` — `MainWindow`、`MainWindowDock`（恢复图标）、`ConfigWindow`（宿主设置页，画在主窗口内）、`HostWindowSwitchboard`（跨窗口/浮层开关总机）、`ReleaseNotesPage`（更新日志页）、`AboutPage` / `AboutLayout`（关于页与贡献者网格布局）、`UiFontHandles`（13/11 号小字烘焙句柄）、`IWindowHost`、`DalamudWindowHost`、`IUiOverlayRenderer`、`HotkeyIconSkin`、`WorldDraw3D`、`OverlayGrid`、`OverlayLayout*`、`OverlayItemKind`。

## Di

- `AddCore` 注册顺序固定：Dalamud 单服务 → `Configuration` 工厂（为 `RuntimePathLayout` 提供 `DataRootOverride`）→ `RuntimePathLayout` → `[Service]` 与 MemApi → 手工注册（如 `Clock` 同时映射到 `IClock` 与 `IComputeClock`）→ `[Module]`。
- 三个 `partial void` 钩子（`AddGeneratedDalamudServices` / `AddGeneratedServices` / `AddGeneratedModules`）由源生成器填充；扫不到目标时钩子保持为空且无编译告警。

## 每帧、时钟与单线程

- `App` 按 `IFrameworkUpdate.Priority` 升序缓存并逐项 try/catch 派发；`IFrameworkUpdateSuppression` 按实现类型排除每帧服务（模拟环境排除 `MemApiAction`）。
- 时间入口受 `AEAS0008` 约束：帧内用 `frame.Header.SampledAtMs`，帧外用 `IClock`（`Clock` 唯一白名单）；搜索/规划预算须用 `IComputeClock`（不可用可被模拟器替换的 `IClock`，否则虚拟时钟在单帧搜索期静止导致预算永不过期）。
- `FrameworkDispatcher.Post` 永不内联，唯一排空点是其 `OnFrameworkUpdate`（优先级 0）；`SwitchToFrameworkThread()` 返回 `FrameworkThreadHandoff`，未 `MarkFrameworkThread` 时同步抛异常。
- `TimerManager` 为无锁单线程最小堆（`Wait(int)` 返回 `TimerDelay`），靠 `EnsureFrameworkThread` 守卫线程亲和性。
- 后台 IO 接缝须在类型或方法上以 `[SuppressMessage]` 显式豁免 `AEAS0010`/`AEAS0011`（清单见 `src/AEAssist4.Analyzers/AGENTS.md`）。

## Async 与 Log

- 公共异步出口返回 `ContextFreeTask`（例外：`SwitchToFrameworkThread()` → `FrameworkThreadHandoff`、`TimerManager.Wait()` → `TimerDelay`），禁止通过 `AsTask()` 泄露裸 `Task`。
- `CoreLogger` 主日志 async sink 满时静默丢行，热路径先判断 `CoreLogger.IsDebugEnabled && gate.ShouldLog(...)` 再格式化；限流门控仅限框架线程使用、状态归实例字段，换 rotation / resume / restart 时 `Reset`。`Initialize(logDir)` 后 `SetMinimumLevel` 生效，退出须调 `Shutdown()` 刷盘。
- `CombatLog` 静态门面以 `volatile` 会话与 `IsFightActive` 拦截热路径零分配。`CombatLogSession` 在 `{LogDirectory}/combats/` 按 `combat-log-v1`（见 `docs/combat-log-schema-v1.md`）写单场 `.jsonl` 并滚动保留 `50` 份，创建失败后间隔 `5s` 重试。`CombatLogWriter`（豁免 `AEAS0010`）以 `Channel(16384, Wait)` 后台流式落盘（`FileShare.ReadWrite | FileShare.Delete`），事件用非阻塞 `TryWrite`，满时丢写累计，在序号缺口或收尾时补写 `log.dropped`，保底写出 `combat.end`。`CombatLogToolsLauncher` 以纯托管 `ZipArchive` 流式打包并调用 `explorer.exe /select,` 定位压缩包（`tools/pack-combat-logs.bat` 保留供离线手动使用）。

## Diagnostics

- `DebugRpcServer` 线程池接受连接，`SemaphoreSlim(4)` 限流（读完请求再占槽位防 RST，第 5 个回 429）；投影经 `Post` + `WaitAsync(2000ms)` 在框架线程执行，超时回 503 `framework-thread-timeout`；`Project` 禁阻塞/IO/`await`。
- `Start()` 不外抛，绑定失败仅写状态并记 Error；端口取配置不扫描。`DebugHttpProtocol.ReadRequest` 区分 `Incomplete` 与 `Malformed` 且不抛异常（单行 8 KB、头块 16 KB、body 64 KB，支持 `GET`/`POST` + `Content-Length`）。
- 各 section 独立隔离故障：`Project` 返回 `false` 为 `NotPublished`，抛异常为 `ProviderFault`，超 `MaxSectionBytes` 时在 `sections` 内替换为 `{ "unavailable": "ProviderFault", "oversizeBytes": N }`（不写入 `failures`）；重名先注册胜出并记 Warning。`DebugLogLevelController` 与 `CombatRoutine.VerboseLog` 双向同步。

## Localization、Modules 与 Windows

- `LocalizationService`（避开 `Localization` 触发 CS0118）：`Configuration.UiLanguage` 为空跟随 Dalamud `UiLanguage`；`zh*` → `zh-cn.json`，其余 `{lang}.json`，缺省回退 `en.json` 再回 key；语言切换投递到框架线程重建，坏 JSON 记 Warning 跳过；显式覆盖时忽略游戏语言回调，设置页调 `Reload()` 立即重载。
- `[Module]` 标 `IModule` 注册单例、`IModuleStartup` 由生成器调 `ConfigureServices`；`ModuleManager`（优先级 6）按 `Info.Order` 排序并选中首项，逐模块 `Update()` 与聊天回调均 try/catch。
- `Window` 子类（`MainWindow` / `MainWindowDock`，位于 `Framework/Windows/`、`internal sealed`、`[Service]`），标题固定 `###` ID（`"AEAssist4##MainWindow"`、`"AEAssist4###MainWindowDock"`）。`IWindowHost` 封装 `WindowSystem`（进程外 `WindowSystem.Draw()` 会阻塞，模拟环境替换之）。
- `SettingSearchCatalog` 双语搜索：在 `InterfaceSearchItems`、`CombatSearchItems` 或 `ModuleSearchItems` 注册，绘制行用同一键调用 `SettingSearch.Label` 或 `Mark`。
- 动态浮层经 `IUiOverlayRenderer` 解耦；`HotkeyIconSkin` 归本层供面板热键页与浮层共用，不反向依赖 `Modules`。

## 验证

```powershell
dotnet build src/AEAssist4 -c Debug -p:Platform=x64
```
