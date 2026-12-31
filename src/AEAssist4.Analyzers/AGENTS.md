# AEAssist4.Analyzers — 诊断与增量源生成（Roslyn）

`netstandard2.0`、`IsRoslynComponent=true`，无运行时产物。作为 Analyzer 接入宿主生产工程（Core、ImGuiEx、Contracts、Jobs、Scripting、Mechanics、DutyFlow、CombatReplay.Core）、`tools/AEAssist4.Studio` 及 `acr/src/` 生产 ACR 与 `ACR.Common`；其余工具与测试除外。14 条诊断（`AEAS0001`–`0004`、`0006`–`0015`）默认 `Error`（13 分析器 + `ModuleStartupGenerator` 的 `AEAS0007`）。

## 顶层类型

无直属源码子目录。

- 分析器：`NoChineseInStringLiteralsAnalyzer`（`0001`）、`NoPluginServiceAttributeAnalyzer`（`0002`）、`NoFrameworkUpdateSubscriptionAnalyzer`（`0003`）、`NoDalamudNamespaceSegmentAnalyzer`（`0004`）、`FrameworkUpdateServiceAnalyzer`（`0006`）、`NoDirectClockAnalyzer`（`0008`）、`NoManualImGuiPairingAnalyzer`（`0009`）、`NoConcurrencyInProductionAnalyzer`（`0010`）、`NoSharedMutableStateAnalyzer`（`0011`）、`NoLegacySettingsReadAnalyzer`（`0012`）、`AsyncCallbackSafetyAnalyzer`（`0013`，含 `AsyncCallbackSymbols`/`AsyncCallbackFlowScanner`/`AsyncCallbackRules`）、`HostBoundaryInvariantsAnalyzer`（`0014`）、`NoFirstSlotStatusQueryAnalyzer`（`0015`）。
- 源生成器：`DalamudHostServiceGenerator`、`ServiceRegistrationGenerator`、`ModuleStartupGenerator`（兼报 `AEAS0007`）。
- 内部支撑：`AnalyzerHelpers`、`EquatableArray`（null-safe）、`TypeName`、`IsExternalInit`。

## 诊断规则

| Id | 规则 |
|---|---|
| `AEAS0001` | 字符串字面量禁中文（含代理对 Ext B–I `U+20000–323AF`）；文案走 `Config/loc/*.json` |
| `AEAS0002` | 禁 `[PluginService]`（精确 `Dalamud.IoC`，含 `using` 别名）；走 DI 或 MemApi |
| `AEAS0003` | 禁直接订阅 `IFramework.Update`；唯一入口 `AEAssist4.App` |
| `AEAS0004` | `AEAssist4.*` 命名空间段禁含 `Dalamud` |
| `AEAS0006` | `IFrameworkUpdate` 实现类（非抽象 `class`/`record class`，排除 `struct`）须标 `[Service]` |
| `AEAS0007` | `[Module]` 仅可标非抽象闭合 `IModule`/`IModuleStartup`（须有无参构造）；无效跳过生成 |
| `AEAS0008` | 禁直接取墙钟/单调时钟（含 `Today`/`GetElapsedTime`）；白名单 `Clock` |
| `AEAS0009` | 禁手写成对 `ImGui`/`ImGuiP`/`ImDrawListPtr`/`ImPlot`（含方法组）；豁免 `AEAssist4.ImGuiEx.*` |
| `AEAS0010` | 禁线程与阻塞：`Task.Run`/`new Task`/`Start`/`RunSynchronously`/`StartNew`/`Yield`/`Delay`/`ContinueWith`/`TCS`/`Parallel`/`AsParallel`/`ThreadPool`/`Thread`/`Timer`/`Channel`/`Semaphore*`/`Mutex`/`*ResetEvent*`/`CountdownEvent`/`Barrier`/`RWLockSlim`/`SpinWait`/`WaitHandle`/定时 `CTS`、裸 `async Task/ValueTask/void`、`Wait`/`Result`/`GetResult`/`Sleep` |
| `AEAS0011` | 禁互斥与可变静态：`lock`/`Monitor`（含方法组）/`Lock`/`SpinLock`/`Concurrent.*`/`[ThreadStatic]`/`AsyncLocal`/`ThreadLocal`/`static event`、非私有可变/`volatile`、宿主非私有 `static readonly T[]`（ACR 仅允许声明只读数组规则表）、静态可变集合（含 `SortedList`/`Hashtable`/`ArrayList`/`Collection`/`ObservableCollection`/`StringBuilder` 与浅读；允许 `Array.IndexOf`/`MemoryExtensions`/`Enumerable` 只读查询）；无命名空间豁免 |
| `AEAS0012` | 禁调用/方法组 `CallbackContextSettingsExtensions.Read*`（忽略 XML `cref`）；改用 `SettingQuery`/`TryGetSetting` |
| `AEAS0013` | 异步回调安全：禁隐式 `async void`；`ContinueWith` 须显式非 ambient 调度器并观察异常；禁 `new Progress<T>`；后台回调与续体禁调 UI（含 `ImGuiNET.*`）/Dalamud（白名单 `IPluginLog`/`IFramework` 派发）/MemApi/ClientStructs/`Save`；丢弃 `Task.Run`/`RunOnFrameworkThread`/`RunOnTick` 须无条件 broad `try/catch`（禁裸 `throw;`） |
| `AEAS0014` | 宿主边界（禁原生单例 `Instance()->` 直接解引用，规则 5 `CompilationEnd`）：禁路径加载程序集（含 `UnsafeLoadFrom`/方法组）；`FFXIVClientStructs` 限 `MemApi/`（含 `global using`）；`IDalamudPluginInterface.GetIpcSubscriber` 限 `MemApi/`；`ImGuiEx` `*Scope` 须异常安全；`HostPreferenceKey` 须有运行时引用（白名单除外） |
| `AEAS0015` | 禁 ACR（含引用 `ACR.Common` 或实现 `ICombatRoutinePackageHost` 的外部包）调用或方法组 `FrameQuery.Status`；豁免 `StatusQuery`、ACR `*DebugPanel`/`PriorityDebugPanelBase` 及仅读 `.Stacks` |

## 源生成器与中文边界

- 三生成器统一输出 `#nullable enable` 与 `global::` 全限定名，按需输出 DI/Extensions `using`。`DalamudHostServiceGenerator` 扫 `IDalamudHost`（含 `AllInterfaces`）；`ServiceRegistrationGenerator` 跳过抽象/开放泛型/不可赋值 `[Service]`；`ModuleStartupGenerator` 对无效 `[Module]` 报 `AEAS0007`。
- `AEAS0001` 匹配 `U+4E00–9FFF`、`U+3400–4DBF`、`U+F900–FAFF`、`U+3000–303F`、`U+FF00–FF60`、`U+FFE0–FFEF`（排半角片假名）与代理对 `U+20000–323AF`；XML 注释与 `'中'` 不触发。

## 约束豁免清单（仅显式 `[SuppressMessage]`）

- **`AEAS0010`/`0011`（宿主）**：`Mechanics`：`AsyncTacticalComputeHost`（0010）。`Scripting`：`RoslynScriptCompiler`/`ScriptSharedHelpers`/`TimelineScriptCompiler`（0011）。`AEAssist4`：`App`（0011）、`EncounterHost`（0010/0011）、`ContentPackLifecycleService`（0011）、`ContentPackInstallService`（0010/0011）、`ContentPackLocator`（0011）、`ContentPackResolver`（0011）、`ContentPackRuntimeSnapshot.OfficialLazyCache`（0011）、`AtomicJsonStore`（0010/0011）、`DebugRpcServer`（0010）、`CombatLogWriter`（0010）、`OnlineDataCenter`（0010）、`OnlineJsonResource`（0010）、`GitHubContributorsService`（0010）、`EnemyAoeRecorder`（0010）、`MemApiCombatEventCapture`（0010）、`MemApiEnemyActionEffects`（0010）、`MemApiMovement`（0010）、`ReadOnlyPacketInterceptor`（0010）、`MemApiCombat`/`MemApiDamageVfx`/`MemApiNavigation`（0011）、`VariantActionCatalog`（0011）、`FrameworkDispatcher`（0011）、`CollectiblePluginLoadContextBase`（0011）、`StudioToolsService`（0010/0011）、`SettingSearch`/`UiFontHandles`/`AcrComponentRenderer`（0011）、`DutyFlowService.AsyncPreviewFlowLoader`（0010/0011）、`DutyFlowScriptHost.AsyncFlowScriptCompiler`（0010/0011）、`DutyFlowRepositoryService`（0010/0011）、`CombatJitPrewarmer`（0010/0011）、`HotkeyFormatter`/`HotkeyIconResolver`（0011）；方法级：`ContextFreeTask`/`TimelineSessionCoordinator`/`MechanicsSolveDispatcher.PrewarmSolverAsync`/`RotationUiService`/`RotationUiStore`/`RotationManager`（0010）。
- **`AEAS0011`（`ImGuiEx`）**：`UiAutomationProbe`、`SettingRow`、`UiAnim`、`UiFx`、`UiGlass`、`UiScroll`、`Card`、`CardHeightCache`、`IslandPanel`、`NavRailLayout`、`SegmentedTabs`、`UiFont`、`UiInput`、`UiMouse`、`UiWindow`、`UiColors`。
- **`AEAS0011`（`acr/src/`）**：`BlackMageContinuationEngine`、`BlackMageTuning`、`DancerTuning`、`DarkKnightResidualOverride`、`MachinistTuning`、`MonkResidualOverride`、`NinjaResidualOverride`、`PictomancerTuning`、`ReaperResidualOverride`、`RedMageTuning`、`SamuraiResidualOverride`、`SummonerTuning`、`ViperResidualOverride`、`WarriorResidualOverride`。
- **`AEAS0008`**：白名单 `Clock`；豁免 `StopwatchComputeClock`、`EncounterSensorHost`、`TimelineScriptHost`、`OnlineJsonResource`、`GitHubContributorsService`、`DutyFlowRepositoryService`、`ContentPackInstallService`、`StudioToolsService`；方法级 `CombatLogSession`/`CombatLogToolsLauncher`/`TimelineSessionCoordinator`/`DutyFlowPackageInstaller`/`ContentPackLifecycleService`。
- **`AEAS0014`**：`CollectiblePluginLoadContextBase`；`AllowlistedUnwiredPreferences`：`AllowMovementActions`、`TargetSwitchDelayMs`。
- **`AEAS0001`**：`AEAssist4.Jobs/Simulation/SimulatedGaugeField.cs`。

## 验证

- 本工程 `NoWarn`：`RS1033`、`RS2008`、`RS1036`；Roslyn 钉死 `4.8.0`。`AEAS0001`–`0015` 均为 `Error` 级别且 3 个源生成器均为 `IIncrementalGenerator`，源码变更与分析器 DLL 变更均触发增量 `CoreCompile` 重跑。
- 测试目录：`test/AEAssist4.CombatRoutine.Tests/Analyzers/`（含 `NoFirstSlotStatusQueryAnalyzerTests` 与 `IncrementalGeneratorsTests`）。

```powershell
dotnet build src/AEAssist4.Analyzers -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -automated -noColor -class "*Analyzer*" -class "*IncrementalGeneratorsTests"
```
