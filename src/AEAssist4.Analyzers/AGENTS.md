# AEAssist4.Analyzers — 诊断与增量源生成（Roslyn）

`netstandard2.0`、`IsRoslynComponent=true`，无运行时产物。以 `<ProjectReference ... OutputItemType="Analyzer" ReferenceOutputAssembly="false" />` 接入宿主生产工程（Core、ImGuiEx、Contracts、Jobs、Scripting、Mechanics、DutyFlow）及 `acr/src/` 生产 ACR 与 `ACR.Common`；测试与离线工具除外。14 条诊断默认均为 `Error`（13 个分析器 + `ModuleStartupGenerator` 内建 `AEAS0007`；已删 `AEAS0005`）。

## 本目录顶层类型

无直属源码子目录。

- 诊断分析器（13 个）：`NoChineseInStringLiteralsAnalyzer`（`AEAS0001`）、`NoPluginServiceAttributeAnalyzer`（`AEAS0002`）、`NoFrameworkUpdateSubscriptionAnalyzer`（`AEAS0003`）、`NoDalamudNamespaceSegmentAnalyzer`（`AEAS0004`）、`FrameworkUpdateServiceAnalyzer`（`AEAS0006`）、`NoDirectClockAnalyzer`（`AEAS0008`）、`NoManualImGuiPairingAnalyzer`（`AEAS0009`）、`NoConcurrencyInProductionAnalyzer`（`AEAS0010`）、`NoSharedMutableStateAnalyzer`（`AEAS0011`）、`NoLegacySettingsReadAnalyzer`（`AEAS0012`）、`AsyncCallbackSafetyAnalyzer`（`AEAS0013`）、`HostBoundaryInvariantsAnalyzer`（`AEAS0014`）、`NoFirstSlotStatusQueryAnalyzer`（`AEAS0015`）。
- 增量源生成器（3 个 `IIncrementalGenerator`）：`DalamudHostServiceGenerator`、`ServiceRegistrationGenerator`、`ModuleStartupGenerator`（兼报 `AEAS0007`）。
- 内部支撑：`EquatableArray`、`TypeName`、`IsExternalInit`。

## 诊断规则

| Id | 规则 |
|---|---|
| `AEAS0001` | 字符串字面量禁含中文；中文文案经 i18n 取 `Config/loc/*.json` |
| `AEAS0002` | 禁 `[PluginService]`；服务走 DI 构造注入或 MemApi |
| `AEAS0003` | 禁直接订阅 `IFramework.Update`；每帧逻辑实现 `IFrameworkUpdate`，唯一订阅点 `AEAssist4.App` |
| `AEAS0004` | `AEAssist4.*` 命名空间段不得含 `Dalamud` |
| `AEAS0006` | `IFrameworkUpdate` 实现类（含 `record class`）须标 `[Service]` |
| `AEAS0007` | `[Module]` 仅可标注非抽象 `IModule` / `IModuleStartup` 实现类（含 `record class`），由 `ModuleStartupGenerator` 报告并跳过代码生成 |
| `AEAS0008` | 禁直接取墙钟/单调时钟（含 `DateTime.Today`、`Stopwatch.GetElapsedTime` 与条件成员访问）；帧内用 `frame.Header.SampledAtMs`，帧外用 `IClock`，白名单为 `Clock` |
| `AEAS0009` | 禁手写成对 `ImGui`/`ImGuiP`/`ImDrawListPtr`/`ImPlot` 调用（Begin/End、Push/Pop、TreeNode、Columns、ClipRect 等）；走 `ImRaii` 或 `AEAssist4.ImGuiEx`（豁免面 `AEAssist4.ImGuiEx.*`） |
| `AEAS0010` | 生产侧禁线程与阻塞：`Task.Run`/`new Task`/`Start`/`RunSynchronously`/`StartNew`/`AsParallel`/`Parallel`/`ThreadPool`/`new Thread`/`Timer`/`Channel`/定时 `CTS`（无参及 `CreateLinkedTokenSource` 允许）、裸 `Task`/`ValueTask`/`void` 的 `async`、`Wait`/`Result`/`GetAwaiter().GetResult()`/`Thread.Sleep`（含条件访问与方法组） |
| `AEAS0011` | 生产侧禁互斥与可变静态状态：`lock`/`Monitor`/`Lock`/`SpinLock`/`Concurrent.*`/`[ThreadStatic]`/`AsyncLocal`/`ThreadLocal`/`static event`、可变 `static` 字段及运行期改写的静态集合（允许 `Volatile`/`Interlocked` 快照与只读查找表） |
| `AEAS0012` | 禁调用会抛 `SettingAccessException` 的 `CallbackContextSettingsExtensions.Read*`（`ReadBool`/`ReadInt`/`ReadFloat`/`ReadString`/`ReadOption`/`ReadStringList`/`ReadSteps`）；改用 `SettingQuery.Read*OrDefault` 或 `context.TryGetSetting` |
| `AEAS0013` | 异步回调安全（独立 ID，不被 `0010`/`0011` 静默）：禁隐式 `async void` Lambda/匿名方法；`ContinueWith` 须显式非 ambient `TaskScheduler` 且丢弃时观察异常；禁 `new Progress<T>`；后台回调与 `ConfigureAwait(false)`/`ContextFreeTask` 续体禁调 UI/Dalamud（白名单 `IPluginLog`/`IFramework` 派发与线程查询）/MemApi/ClientStructs/`Configuration.Save`/`SavePluginConfig`；丢弃的 `Task.Run`/`RunOnFrameworkThread`/`RunOnTick` 须含 broad `try/catch` |
| `AEAS0014` | 宿主边界不变量：禁按路径加载程序集；Core 的 `FFXIVClientStructs` 限 `Framework/MemApi/`、`GetIpcSubscriber` 限 `BossModRebornIpc` 与 `MemApiNavigation`；`ImGuiEx` `*Scope` 须异常安全；`HostPreferenceKey` 须有运行时引用（白名单除外） |
| `AEAS0015` | 禁 ACR 生产代码直接使用仅返回首条记录的 `FrameQuery.Status` 判断存在性、来源或剩余时间；改用 `StatusQuery` 或 `FrameQuery.HasOwnedPlayerStatus`/`OwnedStatusRemaining`（豁免 `StatusQuery`、`*DebugPanel` 与仅读 `.Stacks` 的表达式） |

## 源生成器

- `DalamudHostServiceGenerator`：经 `SyntaxProvider` 匹配 `IDalamudHost` 接口声明 → `AddGeneratedDalamudServices`。
- `ServiceRegistrationGenerator`：`[Service]`（`class` / `record class`）→ `AddGeneratedServices`；实现 `IFrameworkUpdate` 时追加 `TryAddEnumerable` 并复用单例。
- `ModuleStartupGenerator`：`[Module]`（`class` / `record class`）→ 校验非抽象且实现 `IModule` / `IModuleStartup`（不满足报 `AEAS0007` 并跳过生成），`IModule` 注册单例，`IModuleStartup` 调用 `ConfigureServices` → `AddGeneratedModules`。
- 生成器只按元数据名匹配、不引用 Core：所有类型统一输出 `global::` 完全限定名（保留嵌套类型与泛型类型参数），消除跨命名空间 `using` 歧义。

## 中文判定边界（`AEAS0001`）

`NoChineseInStringLiteralsAnalyzer.IsChinese` 匹配：`U+4E00–9FFF`、`U+3400–4DBF`、`U+F900–FAFF`、`U+3000–303F`、`U+FF00–FF60` 与 `U+FFE0–FFEF`（全角 ASCII 与全角符号，已排除 `U+FF61–FF9F` 半角片假名）。XML 注释与字符字面量 `'中'` 不触发。

## 约束豁免台账（`AEAS0008` / `AEAS0010` / `AEAS0011` / `AEAS0014`）

宿主与生产 ACR 运行于框架线程。确需后台线程、墙钟元数据或跨边界接缝时，仅允许通过 `[SuppressMessage("AEAssist4", "AEAS00xx", Justification = "...")]`（`Justification` 仅用 ASCII）或局部 `#pragma warning disable` 显式豁免，不按命名空间放行：

- **`AEAS0010` / `AEAS0011`**：`AEAssist4.Mechanics`：`AsyncTacticalComputeHost`（0010，惰性单后台线程）。`AEAssist4`：`EncounterHost`（0010，后台预热脚本）、`AtomicJsonStore`（0010/0011）、`DebugRpcServer`（0010）、`CombatLogWriter`（0010）、`OnlineDataCenter`（0010）、`OnlineJsonResource`（0010）、`GitHubContributorsService`（0010）、`EnemyAoeRecorder`（0010）、`MemApiCombatEventCapture`（0010）、`MemApiEnemyActionEffects`（0010）、`MemApiMovement`（0010，主线程 Hook）、`AcrRepositoryService`（0010/0011）、`TimelineRepositoryService`（0010/0011）、`FrameworkDispatcher`（0011）、`CollectiblePluginLoadContextBase`（0011）；方法级：`ContextFreeTask`/`TimelineSessionCoordinator`/`RotationUiService`/`RotationUiStore`（0010）。
- **`AEAS0008`**：白名单为 `Clock`。豁免：`StopwatchComputeClock`（`Mechanics`）、`EncounterSensorHost`、`TimelineScriptHost`、`OnlineJsonResource`、`GitHubContributorsService`、`AcrRepositoryService`、`TimelineRepositoryService`；方法级：`CombatLogSession`、`TimelineSessionCoordinator`、`TimelineRepositoryInstaller`。
- **`AEAS0014`**：`CollectiblePluginLoadContextBase`（ALC 装载豁免）；`AllowlistedUnwiredPreferences`：`AllowMovementActions`、`TargetSwitchDelayMs`。
- 验证规则命中须用 `-t:Rebuild`。

## 工程约定与验证

- `NoWarn`：`AEAS0001`、`RS1033`、`RS2008`、`RS1036`；引用 `Microsoft.CodeAnalysis.CSharp` 4.8.0（`PrivateAssets="all"`）。
- 消费方排查生成产物可临时设 `<EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>`。
- 自动化单元测试位于 `test/AEAssist4.CombatRoutine.Tests/Analyzers/`（`AnalyzerTestHarness`、`HostRulesAnalyzerTests`、`HostBoundaryInvariantsAnalyzerTests`、`ConcurrencyAndSharedStateAnalyzerTests`、`AsyncCallbackSafetyAnalyzerTests`、`IncrementalGeneratorsTests`）。

```powershell
dotnet build src/AEAssist4.Analyzers -c Debug -p:Platform=x64
dotnet build test/AEAssist4.CombatRoutine.Tests -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -automated -noColor -class "*Analyzer*" -class "*IncrementalGeneratorsTests"
```
