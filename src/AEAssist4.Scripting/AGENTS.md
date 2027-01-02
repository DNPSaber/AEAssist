# AEAssist4.Scripting — 统一 Roslyn 动态脚本编译、安全扫描与可回收加载底座

独立编译与隔离加载库（`net10.0`，命名空间 `AEAssist4.Scripting`）：
1. **通用隔离脚本底座**：提供按需 Roslyn 编译 + SHA-256 磁盘 `.cache/` 缓存 + 严格 O(1) 内存负缓存（`RoslynScriptCompiler`）、拒绝暴露 `AEAssist4` Core 的可回收 `AssemblyLoadContext`（`CollectibleScriptLoadContext`）、安全元数据引用解析器（`ScriptMetadataReferenceResolver`），以及基于 Roslyn `SemanticModel` 的严格白名单安全扫描器（`ScriptSafetyPolicy` / `ScriptSafetyScanner`）。
2. **时间轴脚本能力**：提供时间轴 `scripts[]` 的编译、入口发现、静态形状分析、可回收加载及 `TimelineCompiledJobPlan` / `TimelineCompiledEncounterPlan` 确定性提取能力。

引用 `Microsoft.CodeAnalysis.CSharp`（5.6.0）、`AEAssist4.CombatRoutine.Contracts`、`AEAssist4.Jobs` 与编译期分析器 `AEAssist4.Analyzers`；不引用 `AEAssist4` Core、Dalamud 或 Lumina。本目录无直属源码子目录。

## 通用底座类型

- `ScriptDiagnostic.cs` — `ScriptDiagnosticSeverity`、`ScriptSource`、`ScriptDiagnostic`、`RoslynScriptCompileResult`（含 `FromNegativeCache`）。
- `CollectibleScriptLoadContext.cs` — `CollectibleScriptLoadContext`（`isCollectible: true`）：默认仅共享 `Contracts`/`Jobs`/`Scripting` 与调用方显式授权的程序集，默认拒绝解析 `AEAssist4` Core；提供 `IsIsolatedContext(AssemblyLoadContext?)`。
- `ScriptMetadataReferenceResolver.cs` — `ScriptMetadataReferenceResolver.ResolveSafe(...)`：仅放行不含 `AEAssist4` Core 的 `TRUSTED_PLATFORM_ASSEMBLIES`、受控契约程序集及调用方显式传入的程序集引用（兼容 `LoadFromStream` 空 `Assembly.Location` 字节镜像回退）。
- `ScriptSafetyPolicy.cs` — `ScriptSafetyPolicy`（`Default`、`CreateTrustPolicy()`）：基于允许命名空间白名单、禁用命名空间前缀、禁用完全限定类型名、可选禁用成员名（如 `SetPos`/`SetPosition`）、`BlockUnsafe`、`BlockDynamic`、`BlockExternMethods` 定义安全策略，版本号 `PolicyVersion` 参与缓存哈希。
- `ScriptSafetyScanner.cs` — `ScriptSafetyScanner.Scan(CSharpCompilation, ScriptSafetyPolicy?)`：基于 Roslyn `SemanticModel` 递归穿透 `using` 别名、`using static`、`global::`、`var`、泛型实参、扩展方法与委托绑定，发射 `SSEC001`（unsafe/指针）、`SSEC002`（禁用成员）、`SSEC003`（禁用/非白名单命名空间与类型）、`SSEC004`（dynamic）、`SSEC005`（extern/P/Invoke）。
- `ScriptSharedHelpers.cs` — `ScriptSharedHelpers`：确定性源码排序与路径归一化、UTF-8 哈希追加、文件级元数据引用缓存（`FileRefCacheKey`）、64 分段并发锁与可回收 ALC 过滤。
- `RoslynScriptCompiler.cs` — `RoslynScriptCompiler`/`RoslynScriptCompileOptions`（实例级有界 O(1) 负缓存，符合 `AEAS0011`）：`ComputeSourceHash`、`CompileOrLoadFromCache`、`TryGetNegativeCache`、`LatchNegativeCache`、`ClearNegativeCache`。先执行 `ScriptSafetyScanner.Scan`，违规源码绝不 Emit 或落盘；编译/安全/加载失败立即锁存至内存负缓存（不锁存瞬态 IO 引用解析失败），后续同指纹查询 0ms 直接返回失败。

## 时间轴脚本类型

- `CompiledTimelineScript.cs` / `TimelineScriptKind.cs` / `TimelineScriptDiagnostic.cs`
- `TimelineScriptCompiler.cs` / `TimelineScriptLoadContext.cs` / `TimelineScriptMetadataReferences.cs`
- `TimelineScriptEntryAnalyzer.cs` / `TimelineScriptShapeAnalyzer.cs` / `TimelineScriptStaticMetadata.cs`
- `TimelineCompiledJobPlan.cs` / `TimelineScriptPlanExtractor.cs`
- `TimelineCompiledEncounterPlan.cs` / `TimelineEncounterPlanExtractor.cs`

## 验证

```powershell
dotnet build src/AEAssist4.Scripting -c Release -p:Platform=x64
```
