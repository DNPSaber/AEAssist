# AEAssist4.Timeline.Scripting — 时间轴 C# 脚本编译与可回收加载

独立编译与隔离加载库（`net10.0`，命名空间 `AEAssist4.Timeline.Scripting`）：在加载期用 Roslyn 动态编译时间轴 `scripts[]` 中的 `.cs` 文件、执行入口类型发现与静态形状分析并按内容 SHA-256 缓存产物，随后以流式读取装入可回收 `AssemblyLoadContext`，并确定性提取 `TimelineCompiledJobPlan` 或 `TimelineCompiledEncounterPlan`。本目录无直属子目录。

引用 `Microsoft.CodeAnalysis.CSharp`（5.6.0）、`AEAssist4.CombatRoutine.Contracts`、`AEAssist4.Jobs` 与编译期分析器 `AEAssist4.Analyzers`；不直接引用 `AEAssist4` Core、Dalamud 或 Lumina（运行期解析已加载的宿主/插件程序集供脚本使用）。

## 本目录顶层类型

- `CompiledTimelineScript.cs` — `CompiledTimelineScript`（`IDisposable`）：持有可回收 `TimelineScriptLoadContext`、`TimelineScriptKind`、`ITimelineJobScript[]`、`ITimelineEncounterScript[]`、`TimelineScriptMetadata`、`TimelineScriptStaticMetadata`、`Warnings`、`CacheDllPath` 与 `FromCache`；`CreateLoadContextWeakReference()` 供卸载回归验证，`Dispose()` 清空两类实例引用并调用 `Unload()`。
- `TimelineScriptKind.cs` — `TimelineScriptKind`（`Job = 0` / `Encounter = 1`）：区分职业对策脚本与副本机制感知脚本。
- `TimelineScriptCompiler.cs` — `TimelineScriptCompiler`：`ComputeSourceHash`（支持可选 `assemblyMvidSelector` 与显式 `loadedDomainAssemblies`）与 `CompileOrLoadFromCache`（按 `TimelineScriptKind` 调度，`Encounter` 源哈希追加 `"kind:encounter"` 而不改变 `Job` 缓存哈希；启用 `AllowUnsafe`，开放完整 API 能力，支持 `CancellationToken`）；按 `SHA256(EntryRuleVersion + ShapeRuleVersion + Contracts/Jobs/Scripting/Roslyn 与宿主 Core/非 TPA 已加载程序集 MVID + 源码)` 在 `Timelines/.cache/{hash}.dll/.pdb/.meta.json` 原子落盘并流式装载，冷编译与缓存命中均按 `StringComparer.Ordinal` 稳定排序类名与确定性静态元数据（缺失 `.meta.json` 或哈希失效时自动回退重算），不锁定磁盘 DLL。
- `TimelineScriptDiagnostic.cs` — `TimelineScriptDiagnosticSeverity`（`Info` / `Warning` / `Error`）、`TimelineScriptDiagnostic`、`TimelineScriptSource`、`TimelineScriptCompileResult`。
- `TimelineScriptLoadContext.cs` — `TimelineScriptLoadContext`（`isCollectible: true`）：共享宿主已加载的契约、Core、Dalamud 及运行期程序集，确保跨 ALC 类型身份一致，卸载时可被 GC 完整回收。
- `TimelineScriptMetadataReferences.cs` — `TimelineScriptMetadataReferences`（`Resolve`、`CollectNonTpaLoadedDomainAssemblies`、`CollectHashDomainAssemblies`、`NormalizeExplicitHashDomainAssemblies`）：放行全部 `TRUSTED_PLATFORM_ASSEMBLIES`（完整 BCL）、契约程序集及当前进程已加载的宿主/插件/游戏程序集；哈希收集路径同时纳入处于 TPA 中的宿主 `AEAssist4` Core 程序集（含未加载时的 PE 头 MVID 回退）；兼容 Loader `LoadFromStream` 导致 `Assembly.Location` 为空时从核心目录或基目录字节镜像读取。
- `TimelineScriptEntryAnalyzer.cs` — `TimelineScriptEntryAnalyzer`（`EntryRuleVersion = "entry-v1"`，`Analyze` 按 `TimelineScriptKind` 校验）：发现并校验至少存在一个带公共无参构造函数的公共非抽象非泛型类实现 `ITimelineJobScript` 或 `ITimelineEncounterScript`（`TLSC007`–`TLSC008`）。
- `TimelineScriptStaticMetadata.cs` — `TimelineSourceSpan`、`ExtractedCommandArg`、`ExtractedCommandInvocation`、`ExtractedVariableWrite`、`ExtractedHandlerEffects`（含 `VariablesRead`/`VariablesWritten`）、`TimelineHandlerStaticMetadata`、`TimelineScriptClassStaticMetadata`（含 `VariableDeclarationSpans`）、`TimelineScriptStaticMetadata`。
- `TimelineScriptShapeAnalyzer.cs` — `TimelineScriptShapeAnalyzer`（`ShapeRuleVersion = "shape-v2"`，`Analyze` 支持 `TimelineScriptKind.Job` 与 `Encounter`）：校验 `Configure(ITimelineJobPlan|ITimelineEncounterPlan)` 平坦流式形状（`TLSC001`）、监听链终端收尾（`TLSC002`，`Encounter` 仅限 `.SetVariable`/`.Observe`）、`.Run`/`.Poll`/`.Observe` 程序集内方法组（`TLSC003`）、全部受控字符串标识符与变量值（含 `DeclareVariable`）为编译期非空常量（`TLSC004`），并按类提取顺序 `RegistrationSpans` 与传递遍历私有辅助方法提取 `ExtractedHandlerEffects`（含 `OnceGuardFlags` 单次门闩、`FlagsCleared` 与变量读写）。
- `TimelineCompiledJobPlan.cs` — `TimelinePlanDiagnosticSeverity`、`TimelinePlanDiagnostic`、`TimelineWatchKind`、`TimelineWatchActionKind`、`TimelineCommandArg`、`TimelineDeclaredFlag`、`TimelineDeclaredInt`、`TimelineDeclaredBurstWindow`、`TimelineCompiledWatch`、`TimelineCompiledJobPlan`、`TimelineScriptPlanExtractionResult`。
- `TimelineScriptPlanExtractor.cs` — `TimelineScriptPlanExtractor`（`Extract`）：干跑 `Configure` 配对源码范围与处理函数副作用、校验 `Phases`/`DeclareFlag`/`DeclareInt`/`phaseBound`、依据配套 `TimelineSchedule` 解析 `OnMechanic`，并按 `TimelinePhaseGraph` BFS 期望时长投影阶段本地爆发窗为 `TimelineBurstWindow[]`。
- `TimelineCompiledEncounterPlan.cs` — `TimelineDeclaredVariable`、`TimelineEncounterSensorActionKind`（`SetVariable`/`Observe`）、`TimelineCompiledEncounterSensor`、`TimelineCompiledEncounterPlan`（`MaxStateCapacity = 256`）、`TimelineEncounterPlanExtractionResult`。
- `TimelineEncounterPlanExtractor.cs` — `TimelineEncounterPlanExtractor`（`Extract`）：干跑 `ITimelineEncounterScript.Configure`，配对 `RegistrationSpans` 与 `HandlerEffects`，合并去重 `defaultValue` + `allowedValues`，校验 `TLEN001`–`TLEN008`（`done_` 保留前缀、256 状态上限、直连/传递状态声明与 `AllowedValues` 值域）。

## 本地约定

1. 编译、入口校验或形状扫描任一步产出错项即拒绝加载，不生成缓存；缓存写入失败不影响本次内存编译产物运行。
2. 时间轴脚本允许使用完整 .NET API、`unsafe`/指针/`async` 与宿主/插件已加载程序集；运行时异常处理与超时熔断归宿主 `TimelineScriptHost` / `EncounterSensorHost`。
3. 释放旧脚本时必须调用 `CompiledTimelineScript.Dispose()` 清空引用并卸载 ALC，防止卸载泄漏。

## 验证

```powershell
dotnet build src/AEAssist4.Timeline.Scripting -c Debug -p:Platform=x64
dotnet build test/AEAssist4.CombatRoutine.Tests -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -automated -noColor -class AEAssist4.CombatRoutine.Tests.TimelineScriptingTests
```
