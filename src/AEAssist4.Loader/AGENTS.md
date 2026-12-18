# AEAssist4.Loader — Dalamud 插件壳

Dalamud 插件入口，对 `AEAssist4` 零编译期依赖，以纯反射将 Core 装入可回收 `AssemblyLoadContext`。唯一契约是 `"AEAssist4.CoreEntry"`（`CoreBridge.CoreEntryTypeName`）与 `Initialize` 服务签名（`CoreBridge.EntrySignature`）。

## 本目录顶层类型与直属子目录

直属 `.cs` 顶层类型与配置：
- `Plugin`（`Plugin.cs`）— `IDalamudPlugin` 入口，构造注入 20 项 Dalamud 服务；订阅 `UiBuilder.Draw` 显示更新窗口并启动 `RuntimeUpdateService.Start()`，确认后在框架线程以 `UpdateOutcome.RuntimeRoot` 调用 `CoreBridge.Load`（失败重置加载闩锁以允许重试，回滚后无可用 Core 时直接报错而不二次空载，已释放则拒绝回滚重载）；`Dispose` 退订并 `Unload()`。
- `CoreBridge`（`CoreBridge.cs`）— `EntrySignature` 与构造参数、`_services` 逐位同序；通过私有 `CoreAssemblyLoadContext` 重写 `Load` 管理可回收 ALC、程序集解析与反射调用，并记录 `LastError`；`Load(runtimeRoot)` 传入运行目录时不再自行探测。
- `AssemblyInfo.cs` — 仅声明 `[assembly: InternalsVisibleTo("AEAssist4.CombatRoutine.Tests")]`。
- `AEAssist4.Loader.json` / `AEAssist4.Loader.csproj` / `DalamudPackager.targets` — 清单源（`Name` 决定 `InternalName`）、`Dalamud.CN.NET.Sdk` 工程（输出 `Output/$(Configuration)/AEAssist4/`，写入 `LoaderReleaseVersion`，接入 `AEAssist4.Analyzers`）与不产 zip 的清单生成目标。

直属子目录：
| 目录 | 职责 |
|---|---|
| `Updater/` | 启动期自动更新与分包管理（`RuntimeUpdateService` 状态机、`LoaderSelfUpdater` 自举升级、`UpdateInstaller` 备份/回滚、`UpdatePlanner` 差分计划、`RuntimeLayout` 目录锚点、`UpdateManifest`/`UpdateState`/`LoaderConfig`/`HttpContentClient`/`UpdateWindow`/`LoaderTheme` 等）。 |
| `images/` | 插件图标资源（`icon.png`）。 |

## 反射加载与 ALC

- Core 以 `LoadFromStream` 从内存字节装入可回收 `AssemblyLoadContext("AEAssist4Core", true)`（`CoreBridge.Load`、`CoreBridge.LoadAssemblyFromFile`），不锁盘、不进 `Default` 上下文。
- Core 路径按 `{loaderDir}/Core/AEAssist4.dll` → `{loaderDir}/AEAssist4/AEAssist4.dll` → `{pluginConfigDir}/Runtime/Core/AEAssist4.dll` 探测，优先经 `EntrySignatureWithReleaseVersion`（20 项服务 + `runtimeRoot` + `releaseVersion`）传给 `CoreEntry.Initialize`，旧版依次回退 `EntrySignatureWithRuntimeRoot` 与 19 项 `LegacyEntrySignature`。
- `CoreBridge.CoreAssemblyLoadContext.Load` 仅对宿主共享前缀（`Dalamud`、`Lumina`、`FFXIVClientStructs`、`InteropGenerator.Runtime`、`Serilog`、`TerraFX.Interop.Windows`）在 `AppDomain.CurrentDomain.GetAssemblies()` 中复用非动态且非可回收（`!IsCollectible`）实例，未命中则回落到 `Core` 目录探测；Core 自有依赖（`Contracts` / `ImGuiEx` / `ME.DI` 等）在 `Load` 阶段直接从已解析 `Core` 目录（含文化子目录）与 `runtimeRoot` 流式加载，在进入 `AssemblyLoadContext.Default` 之前完成隔离，防止热重载跨代次绑定旧契约或触发非可回收上下文引用可回收程序集的异常。

## 宿主服务顺序

- 服务列表为 `IDalamudHost` 除 `IUiBuilder` 外的 20 项属性，自 `IDalamudPluginInterface` 起至 `IDtrBar` 止（`CoreBridge.EntrySignature`）；新增须追加末尾并同步 `Plugin`、`CoreBridge`、`IDalamudHost`、`DalamudServiceHost`、`CoreEntry`。`AEAssist4.sln` 先建 Core 再建 Loader。

## 运行时自动更新（`Updater/`）

- 版本索引默认取 COS `.../AEAssist4/Release/versions.json`，契约见 [auto-update-manifest-v1.md](../../docs/contracts/auto-update-manifest-v1.md)，流程见 [runtime-auto-update.md](../../docs/runtime-auto-update.md)。可选包优先走 `versions.json → modules.<id>` 独立频道（`modules/<id>/<version>/manifest.json`），缺省时回退到所选 Core 清单内的 `optionalModules`。
- 启动先读索引与目标清单并停在管理窗口（默认选 `latest`，`selectedVersion` 记上次选择；不自动跳过窗口）；先自动执行只升不降的 `LoaderSelfUpdater`（Windows 占用走 `*.loader-old-*` 改名旁路），用户可在面板独立安装/更新/卸载 Core 与可选包后再确认加载 Core，失败保留窗口。
- `RuntimeLayout.Resolve` 为运行时根唯一判定点（可写就地更新，否则 `{PluginConfigDir}/Runtime`），Core 固定落 `{运行时根}/Core`；仅替换/删除当前作用域受 `runtime-state.json` 管理的文件，含 `.acr-source.json` 的外部 ACR 整包跳过，官方时间轴只管 `Timelines/_baseline/`。
- 事务回滚：Core 写 `pendingApply`（备份至 `{ConfigDir}/RuntimeBackup/<releaseId>`，加载确认后清理），可选包写 `pendingModuleApply`（应用后即刻清理），崩溃残留由 `Rollback`/`RollbackModule` 恢复。
- 配置 `{ConfigDir}/loader.config.json`，Debug 强制跳过在线更新；支持 `AEASSIST4_INDEX_URL`、`AEASSIST4_SKIP_UPDATE=1`。`UpdateWindow`/`LoaderTheme` 纯 `ImGui` + `ImRaii` 实现（不依赖 `ImGuiEx`），网络/哈希异步在后台任务执行（`[SuppressMessage]` 豁免 `AEAS0010`/`AEAS0011`）。

## 失败路径与约定

- 加载失败不外抛，五条路径记 `_log.Error` 并写入 `CoreBridge.LastError`（由 `Plugin` 同步透传到 `RuntimeUpdateService` 记录至 `Updater.log` 并在触发回滚时记录原因），同时由 `CoreBridge.Load` 的 `finally` 释放半成品 ALC（DLL 缺失、`CoreEntry` 缺失、签名不匹配、返回非 `IDisposable`、异常捕获）；成功判据为日志 `AEAssist4 loaded successfully`。
- 流式加载下 `Assembly.Location` 为空，Core 路径与日志走注入目录；私有 NuGet 依赖须 `<CopyLocalLockFileAssemblies>true` 落盘。
- 零业务逻辑与 Core 编译引用；`InternalName` 不可改；禁 `[PluginService]`（`AEAS0002`）；csproj 不触发 Core 构建。

## 验证

```powershell
dotnet build src/AEAssist4.Loader -c Debug -p:Platform=x64
dotnet build tools/AEAssist4.ReleaseTool -c Debug -p:Platform=x64
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host
```

单测位于 `test/AEAssist4.CombatRoutine.Tests/Loader/` 与 `ReleaseTool/`；改 `EntrySignature` 须进游戏实测加载与卸载。
