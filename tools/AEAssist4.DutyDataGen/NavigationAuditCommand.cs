using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AEAssist4.DutyFlow;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.DutyDataGen;

/// <summary>Boss 子模块在 Roslyn AST 中提取出的动态地形与锚点特征。</summary>
internal readonly record struct ScriptClassFeatures(
    bool HasSetArenaModifier,
    bool UsesComplexPolygon,
    bool UsesPlatformIsland,
    bool UsesAffordance,
    bool UsesReplaceWithIsland,
    bool UsesMapEffect,
    bool UsesMapEffectInArenaModifier,
    bool HasPointAnchorGoal,
    bool HasMandatoryPointAnchor,
    bool HasTerrainHintKeyword,
    List<ushort>? HandledMapEffectIndices = null);

/// <summary>供 DutyDataGen.Lumina audit-arenas 消费的单个 Boss 场地目录条目。</summary>
internal sealed record ArenaCatalogEntry(
    string DutyKey,
    uint TerritoryId,
    string ContentType,
    string ModuleName,
    int StageIndex,
    string Shape,
    float CenterX,
    float CenterZ,
    float HalfWidthOrRadius,
    float HalfLength,
    float RotationRad,
    int CutoutCount,
    float? ReferenceFloorY,
    bool HasSetArenaModifier,
    bool UsesComplexPolygon,
    bool UsesPlatformIsland,
    bool UsesMapEffect,
    bool HasPointAnchorGoal,
    bool HasMandatoryPointAnchor,
    List<ushort>? HandledMapEffectIndices = null);

/// <summary>全量 Boss 场地目录文档。</summary>
internal sealed record ArenaCatalogDocument(
    int SchemaVersion,
    string GeneratedAtUtc,
    string DataDir,
    int EntryCount,
    List<ArenaCatalogEntry> Entries);

/// <summary>单条脚本动态地形静态审计发现。</summary>
internal sealed record NavigationScriptFinding(
    string Severity,
    string Code,
    string DutyKey,
    uint TerritoryId,
    string? ModuleName,
    string? ComponentName,
    string FilePath,
    int Line,
    string Message);

/// <summary>单条 Flow 配置级寻路风险发现。</summary>
internal sealed record NavigationFlowFinding(
    string Severity,
    string Code,
    string DutyKey,
    uint TerritoryId,
    string NodeId,
    string NodeKind,
    string Message);

/// <summary>audit-navigation 输出的综合离线报告。</summary>
internal sealed record NavigationAuditReport(
    int SchemaVersion,
    string GeneratedAtUtc,
    string DataDir,
    double ElapsedSeconds,
    int DutiesLoaded,
    int FlowFilesAudited,
    int ScriptGroupsAudited,
    int CompiledScriptGroups,
    int CachedScriptGroups,
    int ArenaCatalogCount,
    int ScriptFindingCount,
    int FlowFindingCount,
    Dictionary<string, int> ScriptFindingsByCode,
    Dictionary<string, int> FlowFindingsByCode,
    List<NavigationScriptFinding> ScriptFindings,
    List<NavigationFlowFinding> FlowFindings,
    List<string> Errors);

/// <summary>
/// 离线寻路与动态地形静态审计命令（audit-navigation）：
/// 1. 并行编译/实例化 EncounterScript 并按 Boss 类作用域提取动态地形特征，导出 arena-catalog.json；
/// 2. 通过 Roslyn AST 检查单点恢复边界、紧 PointAnchor 缺 RequiresExactOccupancy、跨实体锚点缺边界等风险；
/// 3. 对全部 flow.json 做转场缺落点/大落差缺绕过/长距离直走等配置巡检。
/// </summary>
internal static class NavigationAuditCommand
{
    private const float SlopeMaxDeltaYalms = 15.0f;
    private const float TransitionDropMinDeltaYalms = 4.0f;
    private const float TransitionDropMaxHorizYalms = 45.0f;
    private const float LongDirectWalkThresholdYalms = 35.0f;
    private const float BossArenaFloorMatchRadiusYalms = 35.0f;
    private const float TightPointAnchorDeadbandThreshold = 0.30f;
    private const long MaxScriptFileBytes = 1024L * 1024L;

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly FrozenDictionary<string, Assembly> SharedAssemblies = CreateSharedAssemblies();

    private static FrozenDictionary<string, Assembly> CreateSharedAssemblies()
    {
        var mechanicsAssembly = typeof(EncounterModule).Assembly;
        var simpleName = mechanicsAssembly.GetName().Name ?? "AEAssist4.Mechanics";
        return new Dictionary<string, Assembly>(1, StringComparer.OrdinalIgnoreCase)
        {
            [simpleName] = mechanicsAssembly
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static readonly string[] TerrainHintKeywords =
    [
        "chasm", "bridge", "tightrope", "tumble", "pit", "hole", "abyss", "cliff", "island", "platform", "drop", "fall"
    ];

    private static readonly HashSet<string> RecoveryLifecycleMethods = new(StringComparer.Ordinal)
    {
        "Update", "OnActorDestroyed", "OnStatusGain", "OnStatusLose", "OnMapEffect", "OnDirectorUpdate", "ResetRun", "OnReset"
    };

    private static readonly HashSet<string> ResetMethodNames = new(StringComparer.Ordinal)
    {
        "Reset", "ResetRun", "OnReset"
    };

    private static readonly Regex RaidDifficultyKeyRegex = new(
        @"^(?<series>[peoma]\d+)(?<diff>n|s\d*)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>打印命令用法。</summary>
    public static void PrintUsage()
    {
        Console.WriteLine("  audit-navigation --data <data/packs/_official> [--duty <k1,k2>] [--out <report.json>] [--catalog-out <arena-catalog.json>] [--cache-dir <dir>] [--no-script-cache]");
    }

    /// <summary>对官方内容包执行全量离线寻路与动态地形静态审计（供 CLI 与门禁测试直调）。</summary>
    internal static NavigationAuditReport AuditPack(
        string dataDir,
        string? cacheDir = null,
        IReadOnlyCollection<string>? dutyFilter = null,
        bool bypassCache = false) =>
        AuditPackWithCatalog(dataDir, cacheDir, dutyFilter, bypassCache).Report;

    /// <summary>CLI 执行入口。</summary>
    public static int Run(string[] args)
    {
        var (opts, dutyFilter) = ParseArgs(args);
        var dataDir = opts.GetValueOrDefault("data");
        if (string.IsNullOrWhiteSpace(dataDir) || !Directory.Exists(dataDir))
        {
            Console.Error.WriteLine("[audit-navigation] Missing or invalid --data <path-to-data/packs/_official>.");
            return 1;
        }

        var outPath = opts.GetValueOrDefault("out");
        var catalogOutPath = opts.GetValueOrDefault("catalog-out");
        var (report, sortedCatalog) = AuditPackWithCatalog(
            dataDir,
            opts.GetValueOrDefault("cache-dir"),
            dutyFilter.Count > 0 ? dutyFilter : null,
            opts.ContainsKey("no-script-cache"));

        if (!string.IsNullOrWhiteSpace(catalogOutPath))
        {
            var catalogDoc = new ArenaCatalogDocument(
                SchemaVersion: 1,
                GeneratedAtUtc: report.GeneratedAtUtc,
                DataDir: report.DataDir,
                EntryCount: sortedCatalog.Count,
                Entries: sortedCatalog);
            Program.WriteTextAtomic(catalogOutPath, JsonSerializer.Serialize(catalogDoc, WriteOptions) + "\n");
            Console.WriteLine($"[audit-navigation] Catalog written: {Path.GetFullPath(catalogOutPath)} ({sortedCatalog.Count} arena entries)");
        }

        if (!string.IsNullOrWhiteSpace(outPath))
        {
            Program.WriteTextAtomic(outPath, JsonSerializer.Serialize(report, WriteOptions) + "\n");
            var mdPath = Path.ChangeExtension(outPath, ".md");
            Program.WriteTextAtomic(mdPath, BuildMarkdownReport(report));
            Console.WriteLine($"[audit-navigation] Report written : {Path.GetFullPath(outPath)} (+ {Path.GetFileName(mdPath)})");
        }

        Console.WriteLine($"[audit-navigation] Done in {report.ElapsedSeconds:F2}s | flows={report.FlowFilesAudited}, scriptGroups={report.ScriptGroupsAudited} (compiled={report.CompiledScriptGroups}, cached={report.CachedScriptGroups}), arenas={report.ArenaCatalogCount}");
        Console.WriteLine($"[audit-navigation] ScriptFindings={report.ScriptFindingCount} ({FormatCounts(report.ScriptFindingsByCode)})");
        Console.WriteLine($"[audit-navigation] FlowFindings  ={report.FlowFindingCount} ({FormatCounts(report.FlowFindingsByCode)})");
        if (report.Errors.Count > 0)
            Console.Error.WriteLine($"[audit-navigation] Errors={report.Errors.Count} (first: {report.Errors[0]})");

        return 0;
    }

    private static (NavigationAuditReport Report, List<ArenaCatalogEntry> Catalog) AuditPackWithCatalog(
        string dataDir,
        string? explicitCacheDir,
        IReadOnlyCollection<string>? dutyFilter,
        bool bypassCache)
    {
        var fullRoot = ResolvePackRoot(dataDir);
        var cacheDir = ResolveDefaultCacheDir(fullRoot, explicitCacheDir);

        HashSet<string>? filterSet = null;
        if (dutyFilter is { Count: > 0 })
            filterSet = new HashSet<string>(dutyFilter, StringComparer.OrdinalIgnoreCase);

        var sw = Stopwatch.StartNew();
        var errors = new ConcurrentQueue<string>();

        // 1. 加载元数据与 manifest
        var metaByKey = LoadMetadata(fullRoot, errors);
        var manifestPath = Path.Combine(fullRoot, "global", "duties", "manifest.json");
        var manifest = File.Exists(manifestPath)
            ? JsonSerializer.Deserialize(File.ReadAllText(manifestPath), MechanicsJsonContext.Default.DutyManifest)
            : null;
        var manifestByKey = new Dictionary<string, DutyManifestEntry>(StringComparer.OrdinalIgnoreCase);
        if (manifest is not null)
        {
            foreach (var e in manifest.Entries)
            {
                if (!string.IsNullOrWhiteSpace(e.DutyKey))
                    manifestByKey.TryAdd(e.DutyKey, e);
            }
        }

        // 2. 扫描 flow.json：提取 BossArena 参考高度并做配置巡检
        var dutiesDir = Path.Combine(fullRoot, "duties");
        var bossFlowPointsByDuty = new Dictionary<string, List<Vector3>>(StringComparer.OrdinalIgnoreCase);
        var flowFindings = new List<NavigationFlowFinding>();
        var flowFilesAudited = 0;

        if (Directory.Exists(dutiesDir))
        {
            var dutyDirs = Directory.GetDirectories(dutiesDir, "*", SearchOption.TopDirectoryOnly);
            Array.Sort(dutyDirs, StringComparer.OrdinalIgnoreCase);
            foreach (var dutyDir in dutyDirs)
            {
                var dutyKey = Path.GetFileName(dutyDir);
                if (dutyKey.StartsWith('.'))
                    continue;
                if (filterSet is not null && !filterSet.Contains(dutyKey))
                    continue;

                var flowPath = Path.Combine(dutyDir, "flow.json");
                if (!File.Exists(flowPath))
                    continue;

                DutyFlowDocument? flowDoc;
                try
                {
                    flowDoc = JsonSerializer.Deserialize(File.ReadAllText(flowPath), DutyFlowJsonContext.Default.DutyFlowDocument);
                }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
                {
                    errors.Enqueue($"[flow:{dutyKey}] Parse failed: {ex.Message}");
                    continue;
                }

                if (flowDoc is null)
                    continue;

                flowFilesAudited++;
                var terrId = flowDoc.TerritoryId != 0u
                    ? flowDoc.TerritoryId
                    : (metaByKey.TryGetValue(dutyKey, out var m) ? m.TerritoryId : 0u);

                var bossPts = new List<Vector3>();
                foreach (var n in flowDoc.Nodes)
                {
                    if (n is not null && n.Kind == DutyFlowNodeKind.BossArena)
                        bossPts.Add(new Vector3(n.Position.X, n.Position.Y, n.Position.Z));
                }
                if (bossPts.Count > 0)
                    bossFlowPointsByDuty[dutyKey] = bossPts;

                flowFindings.AddRange(AuditFlowDocument(dutyKey, terrId, flowDoc));
            }
        }

        // 3. 并行编译并实例化 EncounterScript，导出 ArenaCatalog + Roslyn 审计
        var groups = new List<(string GroupKey, string FullDir, string[] Files)>();
        if (Directory.Exists(dutiesDir))
        {
            var dutyDirs = Directory.GetDirectories(dutiesDir, "*", SearchOption.TopDirectoryOnly);
            Array.Sort(dutyDirs, StringComparer.OrdinalIgnoreCase);
            foreach (var dutyDir in dutyDirs)
            {
                var dutyKey = Path.GetFileName(dutyDir);
                if (dutyKey.StartsWith('.'))
                    continue;
                if (filterSet is not null && !filterSet.Contains(dutyKey))
                    continue;

                var scriptsSubDir = Path.Combine(dutyDir, "scripts");
                if (!Directory.Exists(scriptsSubDir))
                    continue;

                var csFiles = Directory.GetFiles(scriptsSubDir, "*.cs", SearchOption.AllDirectories);
                if (csFiles.Length == 0)
                    continue;

                Array.Sort(csFiles, static (a, b) =>
                {
                    var byName = StringComparer.Ordinal.Compare(Path.GetFileName(a), Path.GetFileName(b));
                    return byName != 0 ? byName : StringComparer.Ordinal.Compare(a, b);
                });
                groups.Add((dutyKey, Path.TrimEndingDirectorySeparator(Path.GetFullPath(scriptsSubDir)), csFiles));
            }
        }

        Directory.CreateDirectory(cacheDir);
        var compiler = new RoslynScriptCompiler();
        var compileOptions = new RoslynScriptCompileOptions
        {
            CacheVersionSalt = "encounter-script-v1",
            AssemblyNamePrefix = "EncScript_",
            LoadContextPrefix = "EncScript",
            SafetyPolicy = ScriptSafetyPolicy.CreateTrustEcsPolicy(),
            AllowUnsafe = false,
            ImplicitGlobalUsingsSource = "global using System;\nglobal using System.Numerics;\n",
            ExtraSharedAssemblies = SharedAssemblies,
            BypassCache = bypassCache
        };

        var catalogBag = new ConcurrentBag<ArenaCatalogEntry>();
        var arenaMapEffectByDuty = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var scriptFindingBag = new ConcurrentBag<NavigationScriptFinding>();
        var compiledCount = 0;
        var cachedCount = 0;
        var maxParallelism = Math.Clamp(Environment.ProcessorCount, 1, 16);

        Parallel.ForEach(
            groups,
            new ParallelOptions { MaxDegreeOfParallelism = maxParallelism },
            group =>
            {
                var sources = ReadScriptSources(group.GroupKey, group.FullDir, group.Files, errors);
                if (sources is null)
                    return;

                var dutyKey = manifestByKey.TryGetValue(group.GroupKey, out var man) ? man.DutyKey : group.GroupKey;
                metaByKey.TryGetValue(dutyKey, out var meta);
                var terrId = meta?.TerritoryId ?? (man?.TerritoryId ?? 0u);
                var contentType = meta?.ContentType.ToString() ?? "Unknown";

                var trees = new (ScriptSource Source, SyntaxTree Tree)[sources.Length];
                for (var i = 0; i < sources.Length; i++)
                    trees[i] = (sources[i], CSharpSyntaxTree.ParseText(sources[i].SourceText, path: sources[i].RelativePath));

                // 先跑纯 AST 规则检查（即使某些脚本实例化失败也不漏报静态规则）
                var astFindings = AnalyzeScriptTrees(dutyKey, terrId, trees);
                foreach (var f in astFindings)
                    scriptFindingBag.Add(f);

                var compileResult = compiler.CompileOrLoadFromCache(sources, cacheDir, compileOptions);
                try
                {
                    if (!compileResult.Success || compileResult.Assembly is null)
                    {
                        errors.Enqueue($"[script:{group.GroupKey}] Compile failed: {compileResult.ErrorSummary ?? "unspecified"}");
                        return;
                    }

                    if (compileResult.FromCache)
                        Interlocked.Increment(ref cachedCount);
                    else
                        Interlocked.Increment(ref compiledCount);

                    Type? scriptType = null;
                    foreach (var type in compileResult.Assembly.GetExportedTypes())
                    {
                        if (type.IsAbstract || type.IsInterface || !typeof(IEncounterScript).IsAssignableFrom(type))
                            continue;
                        if (type.GetConstructor(Type.EmptyTypes) is null)
                            continue;
                        scriptType = type;
                        break;
                    }

                    if (scriptType is null)
                    {
                        errors.Enqueue($"[script:{group.GroupKey}] No public concrete IEncounterScript found.");
                        return;
                    }

                    if (Activator.CreateInstance(scriptType) is not IEncounterScript instance)
                        return;

                    var effectiveDutyKey = !string.IsNullOrWhiteSpace(instance.DutyKey) ? instance.DutyKey : dutyKey;
                    var effectiveTerrId = instance.TerritoryId != 0u ? instance.TerritoryId : terrId;
                    if (meta is null && metaByKey.TryGetValue(effectiveDutyKey, out var resolvedMeta))
                    {
                        meta = resolvedMeta;
                        contentType = resolvedMeta.ContentType.ToString();
                    }

                    bossFlowPointsByDuty.TryGetValue(effectiveDutyKey, out var flowBossPts);

                    if (instance is MultiBossEncounterScript multi)
                    {
                        for (var s = 0; s < multi.BossStageCount; s++)
                        {
                            var mod = multi.GetBossModule(s);
                            var bounds = mod.DefaultBounds;
                            EmitModuleEntryAndFindings(effectiveDutyKey, effectiveTerrId, contentType, mod, s, bounds, flowBossPts, trees, catalogBag, arenaMapEffectByDuty, scriptFindingBag);
                        }
                    }
                    else if (instance is EncounterModule singleMod)
                    {
                        EmitModuleEntryAndFindings(effectiveDutyKey, effectiveTerrId, contentType, singleMod, 0, singleMod.DefaultBounds, flowBossPts, trees, catalogBag, arenaMapEffectByDuty, scriptFindingBag);
                    }
                }
                catch (Exception ex)
                {
                    errors.Enqueue($"[script:{group.GroupKey}] Activation/audit failed: {ex.GetType().Name}: {ex.Message}");
                }
                finally
                {
                    compileResult.LoadContext?.Unload();
                }
            });

        sw.Stop();

        var sortedCatalog = catalogBag
            .OrderBy(static e => e.DutyKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static e => e.StageIndex)
            .ToList();

        foreach (var parityFinding in CheckNormalSavageArenaParity(sortedCatalog, arenaMapEffectByDuty))
            scriptFindingBag.Add(parityFinding);

        var sortedScriptFindings = scriptFindingBag
            .OrderBy(static f => SeverityRank(f.Severity))
            .ThenBy(static f => f.Code, StringComparer.Ordinal)
            .ThenBy(static f => f.DutyKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static f => f.FilePath, StringComparer.Ordinal)
            .ThenBy(static f => f.Line)
            .ToList();

        var sortedFlowFindings = flowFindings
            .OrderBy(static f => SeverityRank(f.Severity))
            .ThenBy(static f => f.Code, StringComparer.Ordinal)
            .ThenBy(static f => f.DutyKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static f => f.NodeId, StringComparer.Ordinal)
            .ToList();

        var sortedErrors = errors.ToArray();
        Array.Sort(sortedErrors, StringComparer.Ordinal);

        var scriptByCode = sortedScriptFindings
            .GroupBy(static f => f.Code, StringComparer.Ordinal)
            .OrderBy(static g => g.Key, StringComparer.Ordinal)
            .ToDictionary(static g => g.Key, static g => g.Count(), StringComparer.Ordinal);

        var flowByCode = sortedFlowFindings
            .GroupBy(static f => f.Code, StringComparer.Ordinal)
            .OrderBy(static g => g.Key, StringComparer.Ordinal)
            .ToDictionary(static g => g.Key, static g => g.Count(), StringComparer.Ordinal);

        var report = new NavigationAuditReport(
            SchemaVersion: 1,
            GeneratedAtUtc: DateTime.UtcNow.ToString("O"),
            DataDir: Path.GetFullPath(fullRoot),
            ElapsedSeconds: Math.Round(sw.Elapsed.TotalSeconds, 2),
            DutiesLoaded: metaByKey.Count,
            FlowFilesAudited: flowFilesAudited,
            ScriptGroupsAudited: groups.Count,
            CompiledScriptGroups: compiledCount,
            CachedScriptGroups: cachedCount,
            ArenaCatalogCount: sortedCatalog.Count,
            ScriptFindingCount: sortedScriptFindings.Count,
            FlowFindingCount: sortedFlowFindings.Count,
            ScriptFindingsByCode: scriptByCode,
            FlowFindingsByCode: flowByCode,
            ScriptFindings: sortedScriptFindings,
            FlowFindings: sortedFlowFindings,
            Errors: [.. sortedErrors]);

        return (report, sortedCatalog);
    }

    /// <summary>对内存 C# 源码执行全部 Roslyn 导航/动态地形静态规则（供单测直调）。</summary>
    internal static List<NavigationScriptFinding> AnalyzeScriptSources(string dutyKey, uint territoryId, ScriptSource[] sources)
    {
        var trees = new (ScriptSource Source, SyntaxTree Tree)[sources.Length];
        for (var i = 0; i < sources.Length; i++)
            trees[i] = (sources[i], CSharpSyntaxTree.ParseText(sources[i].SourceText, path: sources[i].RelativePath));
        return AnalyzeScriptTrees(dutyKey, territoryId, trees);
    }

    /// <summary>按 Boss 类作用域提取动态地形与锚点特征（避免同文件多 Boss 互相掩盖）。</summary>
    internal static ScriptClassFeatures ExtractClassFeatures(string? moduleTypeName, ScriptSource[] sources)
    {
        var trees = new (ScriptSource Source, SyntaxTree Tree)[sources.Length];
        for (var i = 0; i < sources.Length; i++)
            trees[i] = (sources[i], CSharpSyntaxTree.ParseText(sources[i].SourceText, path: sources[i].RelativePath));
        return ExtractClassFeatures(moduleTypeName, trees);
    }

    /// <summary>对单个 flow.json 执行配置级寻路风险巡检（供单测直调）。</summary>
    internal static List<NavigationFlowFinding> AuditFlowDocument(string dutyKey, uint territoryId, DutyFlowDocument doc)
    {
        var findings = new List<NavigationFlowFinding>();
        var nodes = doc.Nodes;
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (node is null)
                continue;

            var effectiveDirect = node.BypassNavmesh || node.NavigationMode == DutyFlowNavigationMode.DirectWalk;
            var isCliffDrop = node.TransitionKind == DutyTransitionKind.CliffDrop;
            var isVerticalLift = node.TransitionKind == DutyTransitionKind.VerticalLift;
            var isInteractWarp = node.Kind == DutyFlowNodeKind.Interactable
                && node.InteractableKind is DutyInteractableKind.Portal or DutyInteractableKind.Lift or DutyInteractableKind.Shortcut;
            var isNonInteractiveTransition = node.Kind == DutyFlowNodeKind.Transition
                && node.DataId == 0u
                && node.InteractableKind is not (DutyInteractableKind.Portal or DutyInteractableKind.Lift or DutyInteractableKind.Shortcut);

            if (isCliffDrop && node.ExpectedDestination is null)
            {
                findings.Add(new NavigationFlowFinding(
                    Severity: "High",
                    Code: "FLOW_CLIFF_DROP_MISSING_DEST",
                    DutyKey: dutyKey,
                    TerritoryId: territoryId,
                    NodeId: node.Id,
                    NodeKind: node.Kind.ToString(),
                    Message: "CliffDrop node has no expectedDestination drop target."));
            }
            else if (node.Kind == DutyFlowNodeKind.Transition && node.ExpectedDestination is null && !isCliffDrop)
            {
                if (!(node.BypassNavmesh && node.DirectMoveDurationSec > 0f))
                {
                    findings.Add(new NavigationFlowFinding(
                        Severity: "High",
                        Code: "FLOW_TRANSITION_MISSING_DEST_NO_DIRECT",
                        DutyKey: dutyKey,
                        TerritoryId: territoryId,
                        NodeId: node.Id,
                        NodeKind: node.Kind.ToString(),
                        Message: "Transition node has no expectedDestination and does not enable bypassNavmesh + directMoveDurationSec > 0."));
                }
            }

            if (node.DirectMoveDurationSec > 0f && !effectiveDirect)
            {
                findings.Add(new NavigationFlowFinding(
                    Severity: "Medium",
                    Code: "FLOW_DIRECT_MOVE_WITHOUT_BYPASS",
                    DutyKey: dutyKey,
                    TerritoryId: territoryId,
                    NodeId: node.Id,
                    NodeKind: node.Kind.ToString(),
                    Message: $"Node sets directMoveDurationSec={node.DirectMoveDurationSec:F2} without bypassNavmesh=true or NavigationMode=DirectWalk."));
            }

            var prevPos = ResolvePreviousPoint(nodes, i);
            var entryPos = node.Waypoints.Count > 0 ? node.Waypoints[0] : node.Position;
            var nodePos = node.Position;

            if (isNonInteractiveTransition)
            {
                if (prevPos.HasValue)
                {
                    var approachDrop = prevPos.Value.Y - entryPos.Y;
                    var allowExplicitDrop = (isCliffDrop && approachDrop > 0f) || isVerticalLift;
                    if (approachDrop > SlopeMaxDeltaYalms && !effectiveDirect && !allowExplicitDrop)
                    {
                        findings.Add(new NavigationFlowFinding(
                            Severity: "High",
                            Code: "FLOW_TRANSITION_LARGE_DROP_NO_BYPASS",
                            DutyKey: dutyKey,
                            TerritoryId: territoryId,
                            NodeId: node.Id,
                            NodeKind: node.Kind.ToString(),
                            Message: $"Transition approach drops {approachDrop:F2}y (> {SlopeMaxDeltaYalms:F0}y auto-slope limit) without bypassNavmesh/DirectWalk or CliffDrop/VerticalLift."));
                    }
                }

                if (node.ExpectedDestination is { } dest)
                {
                    var dropY = nodePos.Y - dest.Y;
                    var horiz = HorizDist(nodePos, dest);
                    var allowExplicitDrop = (isCliffDrop && dropY > 0f) || isVerticalLift;
                    if (horiz <= TransitionDropMaxHorizYalms
                        && dropY >= TransitionDropMinDeltaYalms
                        && !allowExplicitDrop
                        && (!effectiveDirect || node.DirectMoveDurationSec <= 0f))
                    {
                        findings.Add(new NavigationFlowFinding(
                            Severity: "High",
                            Code: "FLOW_TRANSITION_LARGE_DROP_NO_BYPASS",
                            DutyKey: dutyKey,
                            TerritoryId: territoryId,
                            NodeId: node.Id,
                            NodeKind: node.Kind.ToString(),
                            Message: $"Transition drops {dropY:F2}y over {horiz:F1}y horiz to expectedDestination (bypass={node.BypassNavmesh}, directMoveSec={node.DirectMoveDurationSec:F2})."));
                    }
                }
            }
            else if (node.Kind is not (DutyFlowNodeKind.Shortcut or DutyFlowNodeKind.Transition) && !isInteractWarp && prevPos.HasValue)
            {
                var prevNode = i > 0 ? nodes[i - 1] : null;
                var prevIsWarp = prevNode is not null && (prevNode.Kind is DutyFlowNodeKind.Shortcut or DutyFlowNodeKind.Transition
                    || prevNode.TransitionKind is DutyTransitionKind.CliffDrop or DutyTransitionKind.VerticalLift or DutyTransitionKind.InteractWarp or DutyTransitionKind.WalkThroughPortal or DutyTransitionKind.ReturnSpell
                    || (prevNode.Kind == DutyFlowNodeKind.Interactable && prevNode.InteractableKind is DutyInteractableKind.Portal or DutyInteractableKind.Lift or DutyInteractableKind.Shortcut));

                if (!prevIsWarp)
                {
                    var approachDrop = prevPos.Value.Y - entryPos.Y;
                    var allowExplicitDrop = (isCliffDrop && approachDrop > 0f) || isVerticalLift;
                    var dy = MathF.Abs(approachDrop);
                    if (dy > SlopeMaxDeltaYalms && !effectiveDirect && !allowExplicitDrop)
                    {
                        findings.Add(new NavigationFlowFinding(
                            Severity: "Medium",
                            Code: "FLOW_NORMAL_EDGE_EXCEEDS_SLOPE_LIMIT",
                            DutyKey: dutyKey,
                            TerritoryId: territoryId,
                            NodeId: node.Id,
                            NodeKind: node.Kind.ToString(),
                            Message: $"Edge from previous point to node has |dY|={dy:F2}y (> {SlopeMaxDeltaYalms:F0}y auto-slope limit) without bypassNavmesh/DirectWalk or CliffDrop/VerticalLift."));
                    }
                }
            }

            if (effectiveDirect && !isInteractWarp && node.Kind != DutyFlowNodeKind.Shortcut)
            {
                var cursor = prevPos;
                for (var w = 0; w < node.Waypoints.Count; w++)
                {
                    var wp = node.Waypoints[w];
                    if (cursor.HasValue)
                    {
                        var d = HorizDist(cursor.Value, wp);
                        if (d > LongDirectWalkThresholdYalms)
                        {
                            findings.Add(new NavigationFlowFinding(
                                Severity: "Medium",
                                Code: "FLOW_DIRECT_WALK_LONG_SEGMENT",
                                DutyKey: dutyKey,
                                TerritoryId: territoryId,
                                NodeId: $"{node.Id}.waypoints[{w}]",
                                NodeKind: node.Kind.ToString(),
                                Message: $"Direct-walk segment horizontal length {d:F1}y exceeds {LongDirectWalkThresholdYalms:F0}y."));
                        }
                    }
                    cursor = wp;
                }

                if (cursor.HasValue)
                {
                    var d = HorizDist(cursor.Value, nodePos);
                    if (d > LongDirectWalkThresholdYalms)
                    {
                        findings.Add(new NavigationFlowFinding(
                            Severity: "Medium",
                            Code: "FLOW_DIRECT_WALK_LONG_SEGMENT",
                            DutyKey: dutyKey,
                            TerritoryId: territoryId,
                            NodeId: node.Id,
                            NodeKind: node.Kind.ToString(),
                            Message: $"Direct-walk segment horizontal length {d:F1}y exceeds {LongDirectWalkThresholdYalms:F0}y."));
                    }
                }
            }
        }

        return findings;
    }

    private static void EmitModuleEntryAndFindings(
        string dutyKey,
        uint territoryId,
        string contentType,
        EncounterModule mod,
        int stageIndex,
        ArenaBoundsSpec bounds,
        List<Vector3>? flowBossPts,
        (ScriptSource Source, SyntaxTree Tree)[] trees,
        ConcurrentBag<ArenaCatalogEntry> catalogBag,
        ConcurrentDictionary<string, bool> arenaMapEffectByDuty,
        ConcurrentBag<NavigationScriptFinding> scriptFindingBag)
    {
        var moduleName = mod.GetType().Name;
        var features = ExtractClassFeatures(moduleName, trees);
        if (features.UsesMapEffectInArenaModifier)
            arenaMapEffectByDuty[dutyKey] = true;

        float? refFloorY = null;
        if (flowBossPts is { Count: > 0 } && bounds.Shape != ArenaShape.Unbounded)
        {
            var bestDistSq = BossArenaFloorMatchRadiusYalms * BossArenaFloorMatchRadiusYalms;
            foreach (var pt in flowBossPts)
            {
                var dx = pt.X - bounds.CenterXZ.X;
                var dz = pt.Z - bounds.CenterXZ.Y;
                var dSq = dx * dx + dz * dz;
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    refFloorY = pt.Y;
                }
            }
        }

        catalogBag.Add(new ArenaCatalogEntry(
            DutyKey: dutyKey,
            TerritoryId: territoryId,
            ContentType: contentType,
            ModuleName: moduleName,
            StageIndex: stageIndex,
            Shape: bounds.Shape.ToString(),
            CenterX: MathF.Round(bounds.CenterXZ.X, 3),
            CenterZ: MathF.Round(bounds.CenterXZ.Y, 3),
            HalfWidthOrRadius: MathF.Round(bounds.HalfWidthOrRadius, 3),
            HalfLength: MathF.Round(bounds.HalfLength, 3),
            RotationRad: MathF.Round(bounds.RotationRad, 4),
            CutoutCount: bounds.CutoutCount,
            ReferenceFloorY: refFloorY.HasValue ? MathF.Round(refFloorY.Value, 3) : null,
            HasSetArenaModifier: features.HasSetArenaModifier,
            UsesComplexPolygon: features.UsesComplexPolygon,
            UsesPlatformIsland: features.UsesPlatformIsland,
            UsesMapEffect: features.UsesMapEffect,
            HasPointAnchorGoal: features.HasPointAnchorGoal,
            HasMandatoryPointAnchor: features.HasMandatoryPointAnchor,
            HandledMapEffectIndices: features.HandledMapEffectIndices));

        if (bounds.Shape == ArenaShape.Unbounded && ShouldAuditUnboundedBossArena(dutyKey, contentType))
        {
            scriptFindingBag.Add(new NavigationScriptFinding(
                Severity: "Info",
                Code: "NAV_UNBOUNDED_BOSS_ARENA",
                DutyKey: dutyKey,
                TerritoryId: territoryId,
                ModuleName: moduleName,
                ComponentName: null,
                FilePath: string.Empty,
                Line: 0,
                Message: $"Boss module '{moduleName}' (stage {stageIndex}, {contentType}) uses ArenaShape.Unbounded."));
        }
    }

    /// <summary>判断指定副本在出现 <see cref="ArenaShape.Unbounded"/> 时是否应产出 <c>NAV_UNBOUNDED_BOSS_ARENA</c>（含封闭式 Special 如假面狂欢/斗兽奇弈，排除开放世界探索区）。</summary>
    internal static bool ShouldAuditUnboundedBossArena(string dutyKey, string contentType)
    {
        if (contentType is "Dungeon" or "Trial" or "Raid")
            return true;
        if (!string.Equals(contentType, "Special", StringComparison.OrdinalIgnoreCase))
            return false;
        return !IsOpenWorldForayDuty(dutyKey);
    }

    private static bool IsOpenWorldForayDuty(string dutyKey)
    {
        if (string.IsNullOrWhiteSpace(dutyKey))
            return false;
        return dutyKey.StartsWith("eureka_", StringComparison.OrdinalIgnoreCase)
            || dutyKey.StartsWith("ba1", StringComparison.OrdinalIgnoreCase)
            || dutyKey.StartsWith("cll1", StringComparison.OrdinalIgnoreCase)
            || dutyKey.StartsWith("criticalengagement", StringComparison.OrdinalIgnoreCase)
            || dutyKey.StartsWith("occult_", StringComparison.OrdinalIgnoreCase);
    }

    private static List<NavigationScriptFinding> AnalyzeScriptTrees(
        string dutyKey,
        uint territoryId,
        (ScriptSource Source, SyntaxTree Tree)[] trees)
    {
        var findings = new List<NavigationScriptFinding>();

        // 预先按文件收集类节点及其外层 Boss 模块名
        foreach (var (source, tree) in trees)
        {
            var root = tree.GetRoot();
            var classDecls = root.DescendantNodes().OfType<ClassDeclarationSyntax>().ToList();

            foreach (var cls in classDecls)
            {
                var className = cls.Identifier.Text;
                var enclosingBoss = FindEnclosingModuleClass(cls)?.Identifier.Text;

                // 仅检查当前类自身声明的成员（排除嵌套类，以免外层模块误报内部组件逻辑）
                var ownMethods = cls.Members.OfType<MethodDeclarationSyntax>().ToList();
                var ownTokensText = string.Join(" ", ownMethods.Select(static m => m.ToString()));

                // 规则 1/1b：NAV_ARENA_MODIFIER_SINGLE_CAST_RECOVERY / NAV_ARENA_MODIFIER_NEVER_RESTORED_IN_FIGHT
                CheckSingleCastArenaRecovery(dutyKey, territoryId, source.RelativePath, enclosingBoss ?? className, className, ownMethods, findings);

                // 规则 2：NAV_TIGHT_POINT_ANCHOR_MISSING_EXACT
                CheckTightPointAnchors(dutyKey, territoryId, source.RelativePath, enclosingBoss ?? className, className, ownMethods, findings);

                // 规则 3：NAV_MANDATORY_ENTITY_ANCHOR_NO_ARENA_MOD
                CheckMandatoryEntityAnchorWithoutBounds(dutyKey, territoryId, source.RelativePath, enclosingBoss ?? className, className, cls, trees, ownMethods, ownTokensText, findings);

                // 规则 4：NAV_ISLAND_WITHOUT_AFFORDANCE
                CheckIslandWithoutAffordance(dutyKey, territoryId, source.RelativePath, enclosingBoss ?? className, className, cls, trees, ownMethods, findings);
            }
        }

        return findings;
    }

    private static void CheckSingleCastArenaRecovery(
        string dutyKey,
        uint territoryId,
        string relPath,
        string moduleName,
        string componentName,
        List<MethodDeclarationSyntax> ownMethods,
        List<NavigationScriptFinding> findings)
    {
        var modifyCalls = new List<InvocationExpressionSyntax>();
        var recoveryCallsByMethod = new Dictionary<string, int>(StringComparer.Ordinal);
        var helperRecoveryMethods = new HashSet<string>(StringComparer.Ordinal);
        var ownHasMapEffect = false;

        foreach (var method in ownMethods)
        {
            var methodName = method.Identifier.Text;
            if (IsMapEffectHandler(method))
                ownHasMapEffect = true;

            // 排除 wrapper 方法自身定义体（如 internal void SetArenaModifierSynced(...)）
            if (methodName is "SetArenaModifierSynced" or "ClearArenaModifierSynced")
                continue;

            var hasRecovery = false;
            foreach (var inv in method.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var invokedName = GetInvokedMemberName(inv);
                if (invokedName is "ClearArenaModifier" or "ClearArenaModifierSynced" or "ClearAllArenaModifiers" or "ClearAllArenaModifiersSynced")
                {
                    hasRecovery = true;
                    recoveryCallsByMethod[methodName] = recoveryCallsByMethod.GetValueOrDefault(methodName) + 1;
                }
                else if (invokedName is "SetArenaModifier" or "SetArenaModifierSynced")
                {
                    if (IsDefaultRestoreSetArenaModifier(inv))
                    {
                        hasRecovery = true;
                        recoveryCallsByMethod[methodName] = recoveryCallsByMethod.GetValueOrDefault(methodName) + 1;
                    }
                    else
                    {
                        modifyCalls.Add(inv);
                    }
                }
            }

            if (hasRecovery && !RecoveryLifecycleMethods.Contains(methodName) && !ResetMethodNames.Contains(methodName) && methodName != "OnCastFinished")
                helperRecoveryMethods.Add(methodName);
        }

        if (modifyCalls.Count == 0)
            return;

        // 若组件自身 Reset() 包含恢复调用，则在非 Reset 方法（如 Update/OnEventCast）中调用 Reset() 也计入恢复路径。
        var resetRecovers = recoveryCallsByMethod.ContainsKey("Reset")
            || helperRecoveryMethods.Count > 0 && ownMethods.Any(m => m.Identifier.Text == "Reset"
                && m.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv => helperRecoveryMethods.Contains(GetInvokedMemberName(inv))));

        // 检查是否在 Reset/ResetRun/OnReset 之外的方法直接或通过 helper/Reset 调用恢复
        var hasNonResetRecovery = false;
        var hasSafeLifecycleRecovery = false;
        var hasOnCastFinishedRecovery = recoveryCallsByMethod.ContainsKey("OnCastFinished");

        foreach (var method in ownMethods)
        {
            var methodName = method.Identifier.Text;
            if (ResetMethodNames.Contains(methodName) || methodName is "SetArenaModifierSynced" or "ClearArenaModifierSynced")
                continue;

            var methodRecovers = recoveryCallsByMethod.ContainsKey(methodName);
            if (!methodRecovers && (helperRecoveryMethods.Count > 0 || resetRecovers))
            {
                foreach (var inv in method.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    var name = GetInvokedMemberName(inv);
                    if (helperRecoveryMethods.Contains(name) || (resetRecovers && name == "Reset"))
                    {
                        methodRecovers = true;
                        break;
                    }
                }
            }

            if (methodRecovers)
            {
                hasNonResetRecovery = true;
                if (methodName == "OnCastFinished")
                    hasOnCastFinishedRecovery = true;
                else if (RecoveryLifecycleMethods.Contains(methodName))
                    hasSafeLifecycleRecovery = true;
            }
        }

        if (hasSafeLifecycleRecovery)
            return;

        if (hasOnCastFinishedRecovery)
        {
            var line = modifyCalls[0].GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            findings.Add(new NavigationScriptFinding(
                Severity: "High",
                Code: "NAV_ARENA_MODIFIER_SINGLE_CAST_RECOVERY",
                DutyKey: dutyKey,
                TerritoryId: territoryId,
                ModuleName: moduleName,
                ComponentName: componentName,
                FilePath: relPath,
                Line: line,
                Message: $"Component '{componentName}' calls SetArenaModifier and restores bounds only via OnCastFinished without Update/OnActorDestroyed/OnStatusGain/OnMapEffect fallback."));
            return;
        }

        if (!hasNonResetRecovery && !ownHasMapEffect)
        {
            var line = modifyCalls[0].GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            findings.Add(new NavigationScriptFinding(
                Severity: "High",
                Code: "NAV_ARENA_MODIFIER_NEVER_RESTORED_IN_FIGHT",
                DutyKey: dutyKey,
                TerritoryId: territoryId,
                ModuleName: moduleName,
                ComponentName: componentName,
                FilePath: relPath,
                Line: line,
                Message: $"Component '{componentName}' calls SetArenaModifier without any in-fight ClearArenaModifier/default-bounds restore (outside Reset/ResetRun/OnReset) or OnMapEffect handler."));
        }
    }

    private static void CheckIslandWithoutAffordance(
        string dutyKey,
        uint territoryId,
        string relPath,
        string moduleName,
        string componentName,
        ClassDeclarationSyntax cls,
        (ScriptSource Source, SyntaxTree Tree)[] trees,
        List<MethodDeclarationSyntax> ownMethods,
        List<NavigationScriptFinding> findings)
    {
        InvocationExpressionSyntax? hitCall = null;
        foreach (var method in ownMethods)
        {
            foreach (var inv in method.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (GetInvokedMemberName(inv) == "SubmitPlatformIsland")
                {
                    hitCall = inv;
                    break;
                }
            }
            if (hitCall is not null)
                break;
        }

        if (hitCall is null)
            return;

        var scopeName = FindEnclosingModuleClass(cls)?.Identifier.Text ?? moduleName;
        var features = ExtractClassFeatures(scopeName, trees);
        if (features.UsesAffordance || features.UsesReplaceWithIsland)
            return;

        var line = hitCall.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        findings.Add(new NavigationScriptFinding(
            Severity: "Medium",
            Code: "NAV_ISLAND_WITHOUT_AFFORDANCE",
            DutyKey: dutyKey,
            TerritoryId: territoryId,
            ModuleName: scopeName,
            ComponentName: componentName,
            FilePath: relPath,
            Line: line,
            Message: $"Component '{componentName}' submits PlatformIslandSpec without SubmitAffordance or ReplaceWithIsland in module '{scopeName}'."));
    }

    /// <summary>汇总同系列 Raid 普通/零式场地动态边界与 MapEffect 覆盖差异。</summary>
    internal static List<NavigationScriptFinding> CheckNormalSavageArenaParity(
        IReadOnlyList<ArenaCatalogEntry> catalog,
        IReadOnlyDictionary<string, bool>? arenaMapEffectByDuty = null)
    {
        var findings = new List<NavigationScriptFinding>();
        var groupedBySeries = new Dictionary<string, Dictionary<string, (uint TerritoryId, string ModuleName, bool IsSavage, bool AnyModifier, bool AnyModWithMapEffect)>>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in catalog)
        {
            if (string.IsNullOrWhiteSpace(entry.DutyKey))
                continue;
            var match = RaidDifficultyKeyRegex.Match(entry.DutyKey);
            if (!match.Success)
                continue;

            var series = match.Groups["series"].Value.ToLowerInvariant();
            var diff = match.Groups["diff"].Value.ToLowerInvariant();
            var isSavage = diff.StartsWith('s');

            if (!groupedBySeries.TryGetValue(series, out var byDuty))
            {
                byDuty = new Dictionary<string, (uint, string, bool, bool, bool)>(StringComparer.OrdinalIgnoreCase);
                groupedBySeries[series] = byDuty;
            }

            var hasMod = entry.HasSetArenaModifier;
            var hasModMap = arenaMapEffectByDuty is not null
                ? entry.HasSetArenaModifier && arenaMapEffectByDuty.TryGetValue(entry.DutyKey, out var flag) && flag
                : entry.HasSetArenaModifier && entry.UsesMapEffect;

            if (byDuty.TryGetValue(entry.DutyKey, out var existing))
            {
                byDuty[entry.DutyKey] = (
                    existing.TerritoryId != 0u ? existing.TerritoryId : entry.TerritoryId,
                    existing.ModuleName,
                    existing.IsSavage,
                    existing.AnyModifier || hasMod,
                    existing.AnyModWithMapEffect || hasModMap);
            }
            else
            {
                byDuty[entry.DutyKey] = (entry.TerritoryId, entry.ModuleName, isSavage, hasMod, hasModMap);
            }
        }

        foreach (var (series, byDuty) in groupedBySeries.OrderBy(static kv => kv.Key, StringComparer.OrdinalIgnoreCase))
        {
            var normals = byDuty.Where(static kv => !kv.Value.IsSavage).ToList();
            var savages = byDuty.Where(static kv => kv.Value.IsSavage).ToList();
            if (normals.Count == 0 || savages.Count == 0)
                continue;

            var normalHasMod = normals.Any(static kv => kv.Value.AnyModifier);
            var normalHasModMap = normals.Any(static kv => kv.Value.AnyModWithMapEffect);
            var savageHasMod = savages.Any(static kv => kv.Value.AnyModifier);
            var savageHasModMap = savages.Any(static kv => kv.Value.AnyModWithMapEffect);

            var checkMapEffectGap = normalHasModMap != savageHasModMap;
            var checkModifierGap = normalHasMod != savageHasMod;
            if (!checkMapEffectGap && !checkModifierGap)
                continue;

            if (savageHasModMap && !normalHasModMap)
            {
                var refKey = savages.First(static kv => kv.Value.AnyModWithMapEffect).Key;
                foreach (var n in normals.Where(static kv => !kv.Value.AnyModWithMapEffect))
                {
                    var detail = n.Value.AnyModifier
                        ? "uses SetArenaModifier without OnMapEffect"
                        : "does not use SetArenaModifier or OnMapEffect";
                    findings.Add(new NavigationScriptFinding(
                        Severity: "Medium",
                        Code: "NAV_NORMAL_SAVAGE_ARENA_PARITY_GAP",
                        DutyKey: n.Key,
                        TerritoryId: n.Value.TerritoryId,
                        ModuleName: n.Value.ModuleName,
                        ComponentName: null,
                        FilePath: string.Empty,
                        Line: 0,
                        Message: $"Series '{series}' counterpart '{refKey}' uses SetArenaModifier + OnMapEffect, but '{n.Key}' {detail}."));
                }
            }
            else if (normalHasModMap && !savageHasModMap)
            {
                var refKey = normals.First(static kv => kv.Value.AnyModWithMapEffect).Key;
                foreach (var s in savages.Where(static kv => !kv.Value.AnyModWithMapEffect))
                {
                    var detail = s.Value.AnyModifier
                        ? "uses SetArenaModifier without OnMapEffect"
                        : "does not use SetArenaModifier or OnMapEffect";
                    findings.Add(new NavigationScriptFinding(
                        Severity: "Medium",
                        Code: "NAV_NORMAL_SAVAGE_ARENA_PARITY_GAP",
                        DutyKey: s.Key,
                        TerritoryId: s.Value.TerritoryId,
                        ModuleName: s.Value.ModuleName,
                        ComponentName: null,
                        FilePath: string.Empty,
                        Line: 0,
                        Message: $"Series '{series}' counterpart '{refKey}' uses SetArenaModifier + OnMapEffect, but '{s.Key}' {detail}."));
                }
            }
            else if (savageHasMod && !normalHasMod)
            {
                var refKey = savages.First(static kv => kv.Value.AnyModifier).Key;
                foreach (var n in normals.Where(static kv => !kv.Value.AnyModifier))
                {
                    findings.Add(new NavigationScriptFinding(
                        Severity: "Medium",
                        Code: "NAV_NORMAL_SAVAGE_ARENA_PARITY_GAP",
                        DutyKey: n.Key,
                        TerritoryId: n.Value.TerritoryId,
                        ModuleName: n.Value.ModuleName,
                        ComponentName: null,
                        FilePath: string.Empty,
                        Line: 0,
                        Message: $"Series '{series}' counterpart '{refKey}' uses SetArenaModifier, but '{n.Key}' does not."));
                }
            }
            else if (normalHasMod && !savageHasMod)
            {
                var refKey = normals.First(static kv => kv.Value.AnyModifier).Key;
                foreach (var s in savages.Where(static kv => !kv.Value.AnyModifier))
                {
                    findings.Add(new NavigationScriptFinding(
                        Severity: "Medium",
                        Code: "NAV_NORMAL_SAVAGE_ARENA_PARITY_GAP",
                        DutyKey: s.Key,
                        TerritoryId: s.Value.TerritoryId,
                        ModuleName: s.Value.ModuleName,
                        ComponentName: null,
                        FilePath: string.Empty,
                        Line: 0,
                        Message: $"Series '{series}' counterpart '{refKey}' uses SetArenaModifier, but '{s.Key}' does not."));
                }
            }
        }

        return findings;
    }

    private static void CheckTightPointAnchors(
        string dutyKey,
        uint territoryId,
        string relPath,
        string moduleName,
        string componentName,
        List<MethodDeclarationSyntax> ownMethods,
        List<NavigationScriptFinding> findings)
    {
        foreach (var method in ownMethods)
        {
            foreach (var creation in method.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            {
                if (creation.Initializer is null)
                    continue;
                if (creation is ObjectCreationExpressionSyntax oc && GetSimpleTypeName(oc.Type) != "GoalHintSpec")
                    continue;

                var isPointAnchor = false;
                var isMandatory = false;
                var hasExactTrue = false;
                float? deadbandVal = null;
                float? radiusVal = null;

                foreach (var expr in creation.Initializer.Expressions.OfType<AssignmentExpressionSyntax>())
                {
                    var prop = expr.Left.ToString().Trim();
                    var rhs = expr.Right;
                    switch (prop)
                    {
                        case "Kind":
                            if (rhs.ToString().Contains("PointAnchor", StringComparison.Ordinal))
                                isPointAnchor = true;
                            break;
                        case "IsMandatory":
                            if (rhs.IsKind(SyntaxKind.TrueLiteralExpression))
                                isMandatory = true;
                            break;
                        case "RequiresExactOccupancy":
                            if (rhs.IsKind(SyntaxKind.TrueLiteralExpression))
                                hasExactTrue = true;
                            break;
                        case "DeadbandYalms":
                            if (TryEvaluateFloatLiteral(rhs, out var db))
                                deadbandVal = db;
                            break;
                        case "RadiusYalms":
                            if (TryEvaluateFloatLiteral(rhs, out var rv))
                                radiusVal = rv;
                            break;
                    }
                }

                var effectiveTol = deadbandVal ?? radiusVal;
                if (isPointAnchor && isMandatory && !hasExactTrue && effectiveTol.HasValue && effectiveTol.Value > 0f && effectiveTol.Value < TightPointAnchorDeadbandThreshold)
                {
                    var line = creation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    findings.Add(new NavigationScriptFinding(
                        Severity: "Medium",
                        Code: "NAV_TIGHT_POINT_ANCHOR_MISSING_EXACT",
                        DutyKey: dutyKey,
                        TerritoryId: territoryId,
                        ModuleName: moduleName,
                        ComponentName: componentName,
                        FilePath: relPath,
                        Line: line,
                        Message: $"Mandatory PointAnchor has tight tolerance ({effectiveTol.Value:F2}y < {TightPointAnchorDeadbandThreshold:F2}y) without RequiresExactOccupancy = true."));
                }
            }

            foreach (var inv in method.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (inv.Expression is not MemberAccessExpressionSyntax ma
                    || ma.Name.Identifier.ValueText != "CreatePointAnchor"
                    || ma.Expression is not TypeSyntax receiverType
                    || GetSimpleTypeName(receiverType) != "GoalSpec")
                {
                    continue;
                }

                var args = inv.ArgumentList.Arguments;
                var explicitExactFalse = false;
                float? deadbandVal = null;
                for (var i = 0; i < args.Count; i++)
                {
                    var arg = args[i];
                    var name = arg.NameColon?.Name.Identifier.ValueText;
                    if (name == "requiresExactOccupancy" || (name is null && i == 4))
                    {
                        if (arg.Expression.IsKind(SyntaxKind.FalseLiteralExpression))
                            explicitExactFalse = true;
                    }
                    else if (name == "deadbandYalms" || (name is null && i == 1))
                    {
                        if (TryEvaluateFloatLiteral(arg.Expression, out var db))
                            deadbandVal = db;
                    }
                }

                if (explicitExactFalse && deadbandVal.HasValue && deadbandVal.Value > 0f && deadbandVal.Value < TightPointAnchorDeadbandThreshold)
                {
                    var line = inv.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    findings.Add(new NavigationScriptFinding(
                        Severity: "Medium",
                        Code: "NAV_TIGHT_POINT_ANCHOR_MISSING_EXACT",
                        DutyKey: dutyKey,
                        TerritoryId: territoryId,
                        ModuleName: moduleName,
                        ComponentName: componentName,
                        FilePath: relPath,
                        Line: line,
                        Message: $"GoalSpec.CreatePointAnchor has tight tolerance ({deadbandVal.Value:F2}y < {TightPointAnchorDeadbandThreshold:F2}y) with requiresExactOccupancy = false."));
                }
            }
        }
    }

    private static void CheckMandatoryEntityAnchorWithoutBounds(
        string dutyKey,
        uint territoryId,
        string relPath,
        string moduleName,
        string componentName,
        ClassDeclarationSyntax cls,
        (ScriptSource Source, SyntaxTree Tree)[] trees,
        List<MethodDeclarationSyntax> ownMethods,
        string ownTokensText,
        List<NavigationScriptFinding> findings)
    {
        ObjectCreationExpressionSyntax? hitCreation = null;
        foreach (var method in ownMethods)
        {
            foreach (var creation in method.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
            {
                if (GetSimpleTypeName(creation.Type) != "GoalHintSpec" || creation.Initializer is null)
                    continue;

                var isPointAnchor = false;
                var isMandatory = false;
                var pointsToEntity = false;

                foreach (var expr in creation.Initializer.Expressions.OfType<AssignmentExpressionSyntax>())
                {
                    var prop = expr.Left.ToString().Trim();
                    var rhsText = expr.Right.ToString();
                    switch (prop)
                    {
                        case "Kind":
                            if (rhsText.Contains("PointAnchor", StringComparison.Ordinal))
                                isPointAnchor = true;
                            break;
                        case "IsMandatory":
                            if (expr.Right.IsKind(SyntaxKind.TrueLiteralExpression))
                                isMandatory = true;
                            break;
                        case "TargetEntityId":
                            if (rhsText != "0" && rhsText != "0u" && rhsText != "0UL" && rhsText != "0ul")
                                pointsToEntity = true;
                            break;
                        case "TargetXZ":
                            if (rhsText.Contains(".PosXZ", StringComparison.Ordinal) || rhsText.Contains(".Position", StringComparison.Ordinal))
                                pointsToEntity = true;
                            break;
                    }
                }

                if (isPointAnchor && isMandatory && pointsToEntity)
                {
                    hitCreation = creation;
                    break;
                }
            }
            if (hitCreation is not null)
                break;
        }

        if (hitCreation is null)
            return;

        var scopeName = FindEnclosingModuleClass(cls)?.Identifier.Text ?? moduleName;
        var features = ExtractClassFeatures(scopeName, trees);
        if (features.HasSetArenaModifier || features.UsesComplexPolygon || features.UsesPlatformIsland)
            return;

        var hasHint = features.UsesMapEffect
            || features.HasTerrainHintKeyword
            || ContainsTerrainKeyword(componentName)
            || ContainsTerrainKeyword(ownTokensText);
        if (!hasHint)
            return;

        var line = hitCreation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        findings.Add(new NavigationScriptFinding(
            Severity: "Medium",
            Code: "NAV_MANDATORY_ENTITY_ANCHOR_NO_ARENA_MOD",
            DutyKey: dutyKey,
            TerritoryId: territoryId,
            ModuleName: scopeName,
            ComponentName: componentName,
            FilePath: relPath,
            Line: line,
            Message: $"Mandatory entity-targeted PointAnchor in '{componentName}' has map-effect/terrain clues without SetArenaModifier, ComplexPolygonArena, or PlatformIslandSpec in module '{scopeName}'."));
    }

    private static ScriptClassFeatures ExtractClassFeatures(
        string? moduleTypeName,
        (ScriptSource Source, SyntaxTree Tree)[] trees)
    {
        var hasSetArena = false;
        var usesComplex = false;
        var usesIsland = false;
        var usesAffordance = false;
        var usesReplaceWithIsland = false;
        var usesMapEffect = false;
        var usesMapEffectInArenaModifier = false;
        var hasPointAnchor = false;
        var hasMandatoryPointAnchor = false;
        var hasTerrainKeyword = false;

        List<ClassDeclarationSyntax> targetClasses = [];
        var allClassesByName = new Dictionary<string, List<ClassDeclarationSyntax>>(StringComparer.Ordinal);
        foreach (var (_, tree) in trees)
        {
            var root = tree.GetRoot();
            foreach (var cls in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                var name = cls.Identifier.Text;
                if (!allClassesByName.TryGetValue(name, out var list))
                {
                    list = [];
                    allClassesByName[name] = list;
                }
                list.Add(cls);
            }
        }

        if (!string.IsNullOrWhiteSpace(moduleTypeName) && allClassesByName.TryGetValue(moduleTypeName, out var roots))
        {
            var seenClasses = new HashSet<ClassDeclarationSyntax>();
            var queue = new Queue<ClassDeclarationSyntax>();
            foreach (var rootCls in roots)
            {
                if (seenClasses.Add(rootCls))
                {
                    targetClasses.Add(rootCls);
                    queue.Enqueue(rootCls);
                }
            }

            // 追踪模块直接或间接实例化的同文件/同包顶层组件类（如 M4S 外置 EncounterComponent），避免因未嵌套导致漏判 OnMapEffect。
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                foreach (var creation in cur.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
                {
                    var createdName = GetSimpleTypeName(creation.Type);
                    if (string.IsNullOrEmpty(createdName) || !allClassesByName.TryGetValue(createdName, out var candidates))
                        continue;

                    foreach (var cand in candidates)
                    {
                        if (IsEncounterModuleClass(cand))
                            continue;
                        if (seenClasses.Add(cand))
                        {
                            targetClasses.Add(cand);
                            queue.Enqueue(cand);
                        }
                    }
                }
            }
        }

        IEnumerable<SyntaxNode> nodesToScan = targetClasses.Count > 0
            ? targetClasses
            : trees.Select(static t => t.Tree.GetRoot());

        var handledIndexSet = new HashSet<ushort>();
        var hasOpaqueMapEffectHandler = false;

        foreach (var scope in nodesToScan)
        {
            foreach (var inv in scope.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var name = GetInvokedMemberName(inv);
                if (name is "SetArenaModifier" or "ClearArenaModifier" or "SetArenaModifierSynced" or "ClearArenaModifierSynced")
                    hasSetArena = true;
                else if (name is "SubmitPlatformIsland")
                    usesIsland = true;
                else if (name is "SubmitAffordance")
                    usesAffordance = true;
                else if (name is "ReplaceWithIsland")
                    usesReplaceWithIsland = true;
            }

            foreach (var id in scope.DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                var text = id.Identifier.Text;
                if (text is "ComplexPolygonArena" or "FromComplexPolygon")
                    usesComplex = true;
                else if (text is "PlatformIslandSpec")
                    usesIsland = true;
                else if (text is "AffordanceSpec")
                    usesAffordance = true;
                else if (text is "ReplaceWithIsland")
                    usesReplaceWithIsland = true;
                else if (text is "OnMapEffect" or "OnLegacyMapEffect")
                    usesMapEffect = true;
                else if (text is "TileGridMapEffectComponent" or "ArenaObstacleTracker")
                {
                    usesMapEffect = true;
                    hasSetArena = true;
                    hasOpaqueMapEffectHandler = true;
                }
                else if (text == "PointAnchor")
                    hasPointAnchor = true;
            }

            foreach (var method in scope.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                if (IsMapEffectHandler(method))
                {
                    usesMapEffect = true;
                    if (!TryCollectHandledMapEffectIndices(method, handledIndexSet))
                        hasOpaqueMapEffectHandler = true;
                }
            }

            foreach (var creation in scope.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
            {
                if (GetSimpleTypeName(creation.Type) != "GoalHintSpec" || creation.Initializer is null)
                    continue;
                var isPt = false;
                var isMand = false;
                foreach (var assign in creation.Initializer.Expressions.OfType<AssignmentExpressionSyntax>())
                {
                    var prop = assign.Left.ToString().Trim();
                    if (prop == "Kind" && assign.Right.ToString().Contains("PointAnchor", StringComparison.Ordinal))
                        isPt = true;
                    else if (prop == "IsMandatory" && assign.Right.IsKind(SyntaxKind.TrueLiteralExpression))
                        isMand = true;
                }
                if (isPt)
                {
                    hasPointAnchor = true;
                    if (isMand)
                        hasMandatoryPointAnchor = true;
                }
            }

            if (!hasTerrainKeyword && ContainsTerrainKeyword(scope.ToString()))
                hasTerrainKeyword = true;

            // 按每个类声明的直接成员（不跨嵌套类聚合）判断是否同一组件既改边界又处理 MapEffect。
            var classDeclsInScope = scope is ClassDeclarationSyntax
                ? scope.DescendantNodesAndSelf().OfType<ClassDeclarationSyntax>()
                : scope.DescendantNodes().OfType<ClassDeclarationSyntax>();
            foreach (var cls in classDeclsInScope)
            {
                var classModifiesArena = false;
                var classUsesMapEffect = false;
                foreach (var member in cls.Members)
                {
                    if (member is TypeDeclarationSyntax)
                        continue;
                    if (member is MethodDeclarationSyntax md && IsMapEffectHandler(md))
                        classUsesMapEffect = true;
                    if (!classModifiesArena)
                    {
                        var isWrapper = member is MethodDeclarationSyntax md2
                            && md2.Identifier.Text is "SetArenaModifierSynced" or "ClearArenaModifierSynced";
                        if (!isWrapper)
                        {
                            foreach (var inv in member.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
                            {
                                var invName = GetInvokedMemberName(inv);
                                if (invName is "SetArenaModifier" or "SetArenaModifierSynced" or "ClearArenaModifier" or "ClearArenaModifierSynced")
                                {
                                    classModifiesArena = true;
                                    break;
                                }
                            }
                        }
                    }
                    if (!classUsesMapEffect || !classModifiesArena)
                    {
                        foreach (var id in member.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
                        {
                            if (id.Identifier.Text is "TileGridMapEffectComponent" or "ArenaObstacleTracker")
                            {
                                classUsesMapEffect = true;
                                classModifiesArena = true;
                                break;
                            }
                        }
                    }
                }
                if (classModifiesArena && classUsesMapEffect)
                    usesMapEffectInArenaModifier = true;
            }
        }

        List<ushort>? handledIndices = (!hasOpaqueMapEffectHandler && handledIndexSet.Count > 0)
            ? handledIndexSet.OrderBy(static x => x).ToList()
            : null;

        return new ScriptClassFeatures(
            HasSetArenaModifier: hasSetArena,
            UsesComplexPolygon: usesComplex,
            UsesPlatformIsland: usesIsland,
            UsesAffordance: usesAffordance,
            UsesReplaceWithIsland: usesReplaceWithIsland,
            UsesMapEffect: usesMapEffect,
            UsesMapEffectInArenaModifier: usesMapEffectInArenaModifier,
            HasPointAnchorGoal: hasPointAnchor,
            HasMandatoryPointAnchor: hasMandatoryPointAnchor,
            HasTerrainHintKeyword: hasTerrainKeyword,
            HandledMapEffectIndices: handledIndices);
    }

    private static bool IsEncounterModuleClass(ClassDeclarationSyntax cls)
    {
        if (cls.BaseList is null)
            return false;
        var baseText = cls.BaseList.ToString();
        return baseText.Contains("EncounterModule", StringComparison.Ordinal)
            || baseText.Contains("MultiBossEncounterScript", StringComparison.Ordinal)
            || baseText.Contains("BossModule", StringComparison.Ordinal);
    }

    private static bool IsMapEffectHandler(MethodDeclarationSyntax method) =>
        method.Identifier.Text is "OnMapEffect" or "OnLegacyMapEffect"
        && (method.ExpressionBody is not null
            || method.Body?.Statements.Any(static s => s is not (EmptyStatementSyntax or ReturnStatementSyntax)) == true);

    /// <summary>尝试提取 <c>OnMapEffect</c> 方法显式匹配的常量 Index；若含区间/表驱动/动态计算则返回 <c>false</c> 以避免误报部分覆盖。</summary>
    private static bool TryCollectHandledMapEffectIndices(MethodDeclarationSyntax method, HashSet<ushort> output)
    {
        SyntaxNode? body = (SyntaxNode?)method.Body ?? method.ExpressionBody;
        if (body is null)
            return false;

        var paramName = method.ParameterList.Parameters.FirstOrDefault()?.Identifier.Text;
        if (string.IsNullOrEmpty(paramName))
            return false;

        var foundAny = false;
        var hasRangeOrDynamic = false;

        bool IsIndexExpr(ExpressionSyntax expr) =>
            expr is MemberAccessExpressionSyntax ma
            && ma.Name.Identifier.Text == "Index"
            && ma.Expression is IdentifierNameSyntax id
            && id.Identifier.Text == paramName;

        // 1. switch (mapEffect.Index) { case 0x01: ... }
        foreach (var sw in body.DescendantNodesAndSelf().OfType<SwitchStatementSyntax>())
        {
            if (!IsIndexExpr(sw.Expression))
                continue;
            foreach (var sec in sw.Sections)
            {
                foreach (var label in sec.Labels)
                {
                    if (label is CaseSwitchLabelSyntax csl)
                    {
                        if (TryEvaluateUShortLiteral(csl.Value, out var val))
                        {
                            output.Add(val);
                            foundAny = true;
                        }
                        else
                        {
                            hasRangeOrDynamic = true;
                        }
                    }
                    else if (label is CasePatternSwitchLabelSyntax cpsl)
                    {
                        if (!TryCollectPatternUShorts(cpsl.Pattern, output, ref foundAny))
                            hasRangeOrDynamic = true;
                    }
                }
            }
        }

        // 2. mapEffect.Index switch { 0x01 => ..., _ => ... }
        foreach (var swExpr in body.DescendantNodesAndSelf().OfType<SwitchExpressionSyntax>())
        {
            if (!IsIndexExpr(swExpr.GoverningExpression))
                continue;
            foreach (var arm in swExpr.Arms)
            {
                if (arm.Pattern is DiscardPatternSyntax)
                    continue;
                if (!TryCollectPatternUShorts(arm.Pattern, output, ref foundAny))
                    hasRangeOrDynamic = true;
            }
        }

        // 3. mapEffect.Index == 0x01 / 0x01 == mapEffect.Index / mapEffect.Index != 0x01 / mapEffect.Index < / >= ...
        foreach (var bin in body.DescendantNodesAndSelf().OfType<BinaryExpressionSyntax>())
        {
            var leftIsIdx = IsIndexExpr(bin.Left);
            var rightIsIdx = IsIndexExpr(bin.Right);
            if (!leftIsIdx && !rightIsIdx)
                continue;

            var other = leftIsIdx ? bin.Right : bin.Left;
            if (bin.IsKind(SyntaxKind.EqualsExpression) || bin.IsKind(SyntaxKind.NotEqualsExpression))
            {
                if (TryEvaluateUShortLiteral(other, out var val))
                {
                    output.Add(val);
                    foundAny = true;
                }
                else
                {
                    hasRangeOrDynamic = true;
                }
            }
            else if (bin.IsKind(SyntaxKind.LessThanExpression)
                || bin.IsKind(SyntaxKind.LessThanOrEqualExpression)
                || bin.IsKind(SyntaxKind.GreaterThanExpression)
                || bin.IsKind(SyntaxKind.GreaterThanOrEqualExpression))
            {
                hasRangeOrDynamic = true;
            }
        }

        // 4. mapEffect.Index is 0x01 or 0x02 / is >= 0 and <= 7
        foreach (var isPat in body.DescendantNodesAndSelf().OfType<IsPatternExpressionSyntax>())
        {
            if (!IsIndexExpr(isPat.Expression))
                continue;
            if (!TryCollectPatternUShorts(isPat.Pattern, output, ref foundAny))
                hasRangeOrDynamic = true;
        }

        return foundAny && !hasRangeOrDynamic;
    }

    private static bool TryCollectPatternUShorts(PatternSyntax pattern, HashSet<ushort> output, ref bool foundAny)
    {
        switch (pattern)
        {
            case ConstantPatternSyntax cp:
                if (TryEvaluateUShortLiteral(cp.Expression, out var v))
                {
                    output.Add(v);
                    foundAny = true;
                    return true;
                }
                return false;
            case BinaryPatternSyntax bp when bp.IsKind(SyntaxKind.OrPattern):
                return TryCollectPatternUShorts(bp.Left, output, ref foundAny)
                    & TryCollectPatternUShorts(bp.Right, output, ref foundAny);
            case UnaryPatternSyntax up when up.IsKind(SyntaxKind.NotPattern):
                return TryCollectPatternUShorts(up.Pattern, output, ref foundAny);
            case ParenthesizedPatternSyntax pp:
                return TryCollectPatternUShorts(pp.Pattern, output, ref foundAny);
            default:
                return false;
        }
    }

    private static bool TryEvaluateUShortLiteral(ExpressionSyntax expr, out ushort value)
    {
        value = 0;
        if (expr is ParenthesizedExpressionSyntax paren)
            return TryEvaluateUShortLiteral(paren.Expression, out value);
        if (expr is CastExpressionSyntax cast)
            return TryEvaluateUShortLiteral(cast.Expression, out value);
        if (expr is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.NumericLiteralExpression))
        {
            switch (lit.Token.Value)
            {
                case byte b: value = b; return true;
                case ushort us: value = us; return true;
                case int i when i is >= 0 and <= ushort.MaxValue: value = (ushort)i; return true;
                case uint u when u <= ushort.MaxValue: value = (ushort)u; return true;
                case long l when l is >= 0 and <= ushort.MaxValue: value = (ushort)l; return true;
                case ulong ul when ul <= ushort.MaxValue: value = (ushort)ul; return true;
            }
        }
        return false;
    }

    private static bool IsDefaultRestoreSetArenaModifier(InvocationExpressionSyntax inv)
    {
        if (inv.ArgumentList.Arguments.Count < 4)
            return false;
        var argText = inv.ArgumentList.Arguments[3].Expression.ToString();
        return argText.Contains("DefaultBounds", StringComparison.Ordinal)
            || argText.Contains("DefaultArena", StringComparison.Ordinal)
            || argText.Contains("BaseArena", StringComparison.Ordinal);
    }

    private static ClassDeclarationSyntax? FindEnclosingModuleClass(ClassDeclarationSyntax cls)
    {
        SyntaxNode? current = cls;
        ClassDeclarationSyntax? candidate = null;
        while (current is not null)
        {
            if (current is ClassDeclarationSyntax c && c.BaseList is not null)
            {
                var baseText = c.BaseList.ToString();
                if (baseText.Contains("EncounterModule", StringComparison.Ordinal)
                    || baseText.Contains("BossModule", StringComparison.Ordinal))
                {
                    candidate = c;
                }
            }
            current = current.Parent;
        }
        return candidate;
    }

    private static bool ContainsTerrainKeyword(string text)
    {
        foreach (var kw in TerrainHintKeywords)
        {
            if (text.Contains(kw, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string GetInvokedMemberName(InvocationExpressionSyntax inv) => inv.Expression switch
    {
        IdentifierNameSyntax id => id.Identifier.Text,
        MemberAccessExpressionSyntax ma => ma.Name.Identifier.Text,
        GenericNameSyntax gn => gn.Identifier.Text,
        _ => string.Empty
    };

    private static string GetSimpleTypeName(TypeSyntax type) => type switch
    {
        IdentifierNameSyntax id => id.Identifier.Text,
        QualifiedNameSyntax qn => qn.Right.Identifier.Text,
        GenericNameSyntax gn => gn.Identifier.Text,
        _ => type.ToString()
    };

    private static bool TryEvaluateFloatLiteral(ExpressionSyntax expr, out float value)
    {
        value = 0f;
        if (expr is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.NumericLiteralExpression))
        {
            switch (lit.Token.Value)
            {
                case float f: value = f; return true;
                case double d: value = (float)d; return true;
                case int i: value = i; return true;
                case long l: value = l; return true;
            }
        }
        if (expr is PrefixUnaryExpressionSyntax unary && unary.IsKind(SyntaxKind.UnaryMinusExpression)
            && TryEvaluateFloatLiteral(unary.Operand, out var inner))
        {
            value = -inner;
            return true;
        }
        return false;
    }

    private static DutyFlowVector3? ResolvePreviousPoint(List<DutyFlowNode> nodes, int index)
    {
        if (index <= 0)
            return null;
        var prev = nodes[index - 1];
        if (prev is null)
            return null;
        var prevIsWarp = prev.Kind is DutyFlowNodeKind.Shortcut or DutyFlowNodeKind.Transition
            || prev.TransitionKind is DutyTransitionKind.CliffDrop or DutyTransitionKind.VerticalLift or DutyTransitionKind.InteractWarp or DutyTransitionKind.WalkThroughPortal or DutyTransitionKind.ReturnSpell
            || (prev.Kind == DutyFlowNodeKind.Interactable && prev.InteractableKind is DutyInteractableKind.Portal or DutyInteractableKind.Lift or DutyInteractableKind.Shortcut);
        if (prevIsWarp && prev.ExpectedDestination is { } dest)
            return dest;
        return prev.Position;
    }

    private static float HorizDist(DutyFlowVector3 a, DutyFlowVector3 b)
    {
        var dx = b.X - a.X;
        var dz = b.Z - a.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private static ScriptSource[]? ReadScriptSources(
        string groupKey,
        string fullDir,
        string[] files,
        ConcurrentQueue<string> errors)
    {
        var sources = new ScriptSource[files.Length];
        for (var i = 0; i < files.Length; i++)
        {
            try
            {
                var info = new FileInfo(files[i]);
                if (info.Length > MaxScriptFileBytes)
                {
                    errors.Enqueue($"[script:{groupKey}] File exceeds size limit: {Path.GetFileName(files[i])}");
                    return null;
                }
                var rel = Path.GetRelativePath(fullDir, files[i]).Replace('\\', '/');
                sources[i] = new ScriptSource(rel, files[i], File.ReadAllText(files[i]));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errors.Enqueue($"[script:{groupKey}] Failed to read '{Path.GetFileName(files[i])}': {ex.Message}");
                return null;
            }
        }
        return sources;
    }

    private static Dictionary<string, DutyMetadataEntry> LoadMetadata(string fullRoot, ConcurrentQueue<string> errors)
    {
        var map = new Dictionary<string, DutyMetadataEntry>(StringComparer.OrdinalIgnoreCase);
        var path = Path.Combine(fullRoot, "global", "duties", "metadata.json");
        if (!File.Exists(path))
        {
            errors.Enqueue($"[metadata] Missing {path}");
            return map;
        }
        try
        {
            var doc = JsonSerializer.Deserialize(File.ReadAllText(path), MechanicsJsonContext.Default.DutiesMetadataDocument);
            if (doc is null)
                return map;
            foreach (var d in doc.Duties)
            {
                if (!string.IsNullOrWhiteSpace(d.DutyKey))
                    map.TryAdd(d.DutyKey, d);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            errors.Enqueue($"[metadata] Parse failed: {ex.Message}");
        }
        return map;
    }

    private static (Dictionary<string, string> Options, List<string> Duties) ParseArgs(string[] args)
    {
        var allowedValues = new HashSet<string>(["data", "out", "catalog-out", "cache-dir"], StringComparer.OrdinalIgnoreCase);
        var allowedFlags = new HashSet<string>(["no-script-cache"], StringComparer.OrdinalIgnoreCase);
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var duties = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 1; i < args.Length; i++)
        {
            var tok = args[i];
            if (!tok.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Unexpected positional argument: '{tok}'.");
            var key = tok[2..];
            if (allowedFlags.Contains(key))
            {
                map[key] = "true";
                continue;
            }
            if (string.Equals(key, "duty", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Length)
                    throw new ArgumentException("Missing value for '--duty'.");
                foreach (var p in args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (seen.Add(p))
                        duties.Add(p);
                }
                continue;
            }
            if (!allowedValues.Contains(key))
                throw new ArgumentException($"Unknown option: '--{key}'.");
            if (i + 1 >= args.Length)
                throw new ArgumentException($"Missing value for '--{key}'.");
            map[key] = args[++i];
        }

        return (map, duties);
    }

    private static string ResolvePackRoot(string dir)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
        if (string.Equals(Path.GetFileName(full), "duties", StringComparison.OrdinalIgnoreCase))
        {
            var parent = Directory.GetParent(full);
            if (parent is not null && Directory.Exists(Path.Combine(parent.FullName, "global", "duties")))
                return parent.FullName;
        }
        return full;
    }

    private static string ResolveDefaultCacheDir(string fullRoot, string? explicitCacheDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitCacheDir))
            return Path.GetFullPath(explicitCacheDir);

        var parent1 = Directory.GetParent(fullRoot);
        var parent2 = parent1?.Parent;
        var parent3 = parent2?.Parent;
        if (parent1 is not null && parent2 is not null && parent3 is not null
            && string.Equals(parent1.Name, "packs", StringComparison.OrdinalIgnoreCase)
            && string.Equals(parent2.Name, "data", StringComparison.OrdinalIgnoreCase))
        {
            return Path.Combine(parent3.FullName, "artifacts", "script-validate-cache");
        }

        return Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "script-validate-cache");
    }

    private static int SeverityRank(string severity) => severity switch
    {
        "High" => 0,
        "Medium" => 1,
        _ => 2
    };

    private static string FormatCounts(Dictionary<string, int> counts) =>
        counts.Count == 0 ? "none" : string.Join(", ", counts.Select(static kv => $"{kv.Key}={kv.Value}"));

    private static string BuildMarkdownReport(NavigationAuditReport r)
    {
        var sb = new StringBuilder(8192);
        sb.AppendLine("# 离线寻路与动态地形静态审计报告 (`audit-navigation`)");
        sb.AppendLine();
        sb.AppendLine($"- 生成时间（UTC）：`{r.GeneratedAtUtc}`");
        sb.AppendLine($"- 数据目录：`{r.DataDir}`");
        sb.AppendLine($"- 耗时：`{r.ElapsedSeconds:F2}s`");
        sb.AppendLine($"- Flow 审计：`{r.FlowFilesAudited}` 份，发现 **`{r.FlowFindingCount}`** 项");
        sb.AppendLine($"- 脚本审计：`{r.ScriptGroupsAudited}` 组（compiled=`{r.CompiledScriptGroups}`, cached=`{r.CachedScriptGroups}`），导出场地目录 **`{r.ArenaCatalogCount}`** 条，发现 **`{r.ScriptFindingCount}`** 项");
        sb.AppendLine($"- 错误数：`{r.Errors.Count}`");
        sb.AppendLine();

        sb.AppendLine("## Flow 配置级发现汇总");
        sb.AppendLine();
        if (r.FlowFindingsByCode.Count == 0)
        {
            sb.AppendLine("无发现。");
        }
        else
        {
            sb.AppendLine("| 规则码 | 数量 |");
            sb.AppendLine("|---|---:|");
            foreach (var kv in r.FlowFindingsByCode)
                sb.AppendLine($"| `{kv.Key}` | {kv.Value} |");
            sb.AppendLine();
            sb.AppendLine("| 级别 | 规则码 | 副本 | 节点 | 说明 |");
            sb.AppendLine("|---|---|---|---|---|");
            foreach (var f in r.FlowFindings)
                sb.AppendLine($"| {f.Severity} | `{f.Code}` | `{f.DutyKey}` ({f.TerritoryId}) | `{f.NodeId}` ({f.NodeKind}) | {f.Message} |");
        }

        sb.AppendLine();
        sb.AppendLine("## 脚本静态审计发现汇总");
        sb.AppendLine();
        if (r.ScriptFindingsByCode.Count == 0)
        {
            sb.AppendLine("无发现。");
        }
        else
        {
            sb.AppendLine("| 规则码 | 数量 |");
            sb.AppendLine("|---|---:|");
            foreach (var kv in r.ScriptFindingsByCode)
                sb.AppendLine($"| `{kv.Key}` | {kv.Value} |");
            sb.AppendLine();
            sb.AppendLine("| 级别 | 规则码 | 副本 | 模块/组件 | 位置 | 说明 |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (var f in r.ScriptFindings)
            {
                var loc = string.IsNullOrEmpty(f.FilePath) ? "-" : $"{f.FilePath}:{f.Line}";
                var target = f.ComponentName is null ? (f.ModuleName ?? "-") : $"{f.ModuleName}.{f.ComponentName}";
                sb.AppendLine($"| {f.Severity} | `{f.Code}` | `{f.DutyKey}` ({f.TerritoryId}) | `{target}` | `{loc}` | {f.Message} |");
            }
        }

        if (r.Errors.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## 错误列表");
            sb.AppendLine();
            foreach (var e in r.Errors)
                sb.AppendLine($"- {e}");
        }

        return sb.ToString();
    }
}
