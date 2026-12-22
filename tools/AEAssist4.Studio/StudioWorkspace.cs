using System.Diagnostics.CodeAnalysis;
using System.Text;
using AEAssist4.DutyFlow;
using AEAssist4.Mechanics;

namespace AEAssist4.Studio;

/// <summary>
/// Studio 工作区发现与纯 JSON <c>data/duties/</c> + 极少数覆写 <c>scripts/*/*.cs</c> 目录解析器。
/// </summary>
[SuppressMessage(
    "AEAssist4",
    "AEAS0011",
    Justification = "Offline local studio workspace caches parsed duty/flow catalogs under lock across local HTTP requests.")]
public sealed class StudioWorkspace
{
    private readonly object _indexLock = new();
    private DutyDataCatalog _dutyCatalog = new();
    private DutyFlowCatalog _flowCatalog = new();

    /// <summary>构造并初始化 Studio 工作区。</summary>
    public StudioWorkspace(StudioOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        RepoRoot = DiscoverRepoRoot();
        ScriptsDirectory = ResolveDutiesDirectory(options.ScriptsDirectory, RepoRoot);
        OverridesDirectory = ResolveOverridesDirectory(options.OverridesDirectory, RepoRoot);
        CacheDirectory = ResolveCacheDirectory(options.CacheDirectory);
        CombatLogsDirectory = ResolveCombatLogsDirectory(options.CombatLogsDirectory, RepoRoot);
        CoreAssemblyDirectory = string.IsNullOrWhiteSpace(options.CoreAssemblyDirectory)
            ? AppContext.BaseDirectory
            : Path.GetFullPath(options.CoreAssemblyDirectory);

        ReloadIndex();
    }

    /// <summary>探测到的仓库根目录。</summary>
    public string RepoRoot { get; }

    /// <summary>生效的纯数据 <c>data/duties</c>（或运行目录 <c>Duties</c>）根目录。</summary>
    public string ScriptsDirectory { get; }

    /// <summary>生效的用户覆写根目录。</summary>
    public string OverridesDirectory { get; }

    /// <summary>可选脚本 Roslyn 缓存目录。</summary>
    public string CacheDirectory { get; }

    /// <summary>本地战斗日志默认可读目录。</summary>
    public string CombatLogsDirectory { get; }

    /// <summary>宿主 Core 程序集所在目录。</summary>
    public string CoreAssemblyDirectory { get; }

    /// <summary>当前已加载的纯 JSON 副本目录快照。</summary>
    public DutyDataCatalog DutyCatalog
    {
        get
        {
            lock (_indexLock)
                return _dutyCatalog;
        }
    }

    /// <summary>当前已加载的纯 JSON 流程目录快照。</summary>
    public DutyFlowCatalog FlowCatalog
    {
        get
        {
            lock (_indexLock)
                return _flowCatalog;
        }
    }

    /// <summary>重新从磁盘读取 <c>data/duties/</c>（含 <c>manifest.json</c> 与 <c>flows/*.flow.json</c>）。</summary>
    public DutyDataCatalog ReloadIndex()
    {
        var dutyCat = new DutyDataCatalog();
        if (Directory.Exists(ScriptsDirectory) && File.Exists(Path.Combine(ScriptsDirectory, "manifest.json")))
            dutyCat.LoadFromDirectory(ScriptsDirectory);

        var flowCat = new DutyFlowCatalog();
        var flowsDir = Path.Combine(ScriptsDirectory, "flows");
        if (Directory.Exists(flowsDir))
            flowCat.LoadFromDirectory(flowsDir);

        lock (_indexLock)
        {
            _dutyCatalog = dutyCat;
            _flowCatalog = flowCat;
            return _dutyCatalog;
        }
    }

    /// <summary>按 <paramref name="dutyKey"/> 或 <paramref name="territoryId"/> 查找副本 manifest 条目。</summary>
    public bool TryFindDuty(string? dutyKey, uint territoryId, out DutyManifestEntry entry)
    {
        var manifest = DutyCatalog.Manifest;
        if (manifest is not null)
        {
            if (!string.IsNullOrWhiteSpace(dutyKey))
            {
                var target = dutyKey.Trim();
                for (var i = 0; i < manifest.Entries.Count; i++)
                {
                    if (string.Equals(manifest.Entries[i].DutyKey, target, StringComparison.OrdinalIgnoreCase))
                    {
                        entry = manifest.Entries[i];
                        return true;
                    }
                }
            }

            if (territoryId != 0u)
            {
                for (var i = 0; i < manifest.Entries.Count; i++)
                {
                    if (manifest.Entries[i].TerritoryId == territoryId)
                    {
                        entry = manifest.Entries[i];
                        return true;
                    }
                }
            }
        }

        entry = null!;
        return false;
    }

    /// <summary>兼容别名：按模块键或 TerritoryId 查找副本条目。</summary>
    public bool TryFindEncounter(string? moduleKey, uint territoryId, out DutyManifestEntry entry, out DutyManifestEntry encounter)
    {
        if (TryFindDuty(moduleKey, territoryId, out entry))
        {
            encounter = entry;
            return true;
        }

        encounter = null!;
        return false;
    }

    /// <summary>尝试安全读取磁盘上的 <c>flows/&lt;territoryId&gt;.flow.json</c> UTF-8 原文。</summary>
    public string? TryReadFlowSourceText(uint territoryId, out string fullPath, out string fileName)
    {
        fileName = $"{territoryId}.flow.json";
        if (!StudioPathGuard.TryResolveFlowFilePath(ScriptsDirectory, territoryId, out fullPath, out _, out _))
            return null;

        return File.Exists(fullPath) ? File.ReadAllText(fullPath, Encoding.UTF8) : null;
    }

    /// <summary>检查指定副本的某个源文件当前是否存在用户覆写。</summary>
    public bool HasOverride(string dutyKey, string fileName, out string overridePath)
    {
        overridePath = Path.Combine(OverridesDirectory, dutyKey, fileName);
        return !string.IsNullOrWhiteSpace(dutyKey)
            && !string.IsNullOrWhiteSpace(fileName)
            && File.Exists(overridePath);
    }

    /// <summary>检查指定副本目录下是否存在任意用户覆写文件（.cs 或 .json）。</summary>
    public bool HasAnyOverrideForDuty(string dutyKey)
    {
        if (string.IsNullOrWhiteSpace(dutyKey))
            return false;

        var dir = Path.Combine(OverridesDirectory, dutyKey);
        return Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*.*", SearchOption.TopDirectoryOnly)
            .Any(static p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>收集指定副本的基线 JSON 与可选 <c>scripts/&lt;dutyKey&gt;/*.cs</c> 源文件（自动叠加用户覆写）。</summary>
    public List<ResolvedSourceItem> CollectDutySources(
        DutyManifestEntry duty,
        IReadOnlyDictionary<string, string>? inMemoryOverridesByFileName = null)
    {
        ArgumentNullException.ThrowIfNull(duty);

        var relPaths = new List<string>(8);
        if (!string.IsNullOrWhiteSpace(duty.MechanicsFile))
            relPaths.Add(duty.MechanicsFile.Replace('\\', '/'));
        if (!string.IsNullOrWhiteSpace(duty.StrategiesFile))
            relPaths.Add(duty.StrategiesFile.Replace('\\', '/'));
        if (!string.IsNullOrWhiteSpace(duty.WaymarksFile))
            relPaths.Add(duty.WaymarksFile.Replace('\\', '/'));

        var scriptDir = Path.Combine(ScriptsDirectory, "scripts", duty.DutyKey);
        if (Directory.Exists(scriptDir))
        {
            foreach (var csFile in Directory.EnumerateFiles(scriptDir, "*.cs", SearchOption.TopDirectoryOnly).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase))
                relPaths.Add($"scripts/{duty.DutyKey}/{Path.GetFileName(csFile)}");
        }

        var diskOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var dutyOverrideDir = Path.Combine(OverridesDirectory, duty.DutyKey);
        if (Directory.Exists(dutyOverrideDir))
        {
            foreach (var file in Directory.GetFiles(dutyOverrideDir, "*.cs", SearchOption.TopDirectoryOnly).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase))
                diskOverrides[Path.GetFileName(file)] = file;
        }

        var result = new List<ResolvedSourceItem>(relPaths.Count + diskOverrides.Count);
        var consumedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rel in relPaths)
        {
            var fileName = Path.GetFileName(rel);
            consumedNames.Add(fileName);

            var baselineFull = Path.Combine(ScriptsDirectory, rel.Replace('/', Path.DirectorySeparatorChar));
            var hasDiskOverride = diskOverrides.TryGetValue(fileName, out var diskOverridePath);

            if (inMemoryOverridesByFileName is not null && inMemoryOverridesByFileName.TryGetValue(fileName, out var draftText))
            {
                result.Add(new ResolvedSourceItem(
                    fileName, rel, hasDiskOverride ? diskOverridePath! : baselineFull, draftText,
                    hasDiskOverride, hasDiskOverride ? diskOverridePath : null, baselineFull));
                continue;
            }

            if (hasDiskOverride && File.Exists(diskOverridePath))
            {
                result.Add(new ResolvedSourceItem(
                    fileName, $"overrides/{duty.DutyKey}/{fileName}", diskOverridePath!,
                    File.ReadAllText(diskOverridePath!, Encoding.UTF8), true, diskOverridePath, baselineFull));
                continue;
            }

            if (File.Exists(baselineFull))
            {
                result.Add(new ResolvedSourceItem(
                    fileName, rel, baselineFull, File.ReadAllText(baselineFull, Encoding.UTF8),
                    false, null, baselineFull));
            }
        }

        foreach (var kv in diskOverrides)
        {
            if (!consumedNames.Add(kv.Key))
                continue;

            var text = inMemoryOverridesByFileName is not null && inMemoryOverridesByFileName.TryGetValue(kv.Key, out var draft)
                ? draft
                : File.ReadAllText(kv.Value, Encoding.UTF8);

            result.Add(new ResolvedSourceItem(kv.Key, $"overrides/{duty.DutyKey}/{kv.Key}", kv.Value, text, true, kv.Value, null));
        }

        if (inMemoryOverridesByFileName is not null)
        {
            foreach (var kv in inMemoryOverridesByFileName)
            {
                if (!consumedNames.Add(kv.Key))
                    continue;

                var virtualFull = Path.Combine(dutyOverrideDir, kv.Key);
                result.Add(new ResolvedSourceItem(kv.Key, $"overrides/{duty.DutyKey}/{kv.Key}", virtualFull, kv.Value, false, null, null));
            }
        }

        return result;
    }

    private static string DiscoverRepoRoot()
    {
        var probes = new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
        for (var p = 0; p < probes.Length; p++)
        {
            var dir = new DirectoryInfo(probes[p]);
            for (var depth = 0; depth < 10 && dir is not null; depth++, dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln"))
                    || File.Exists(Path.Combine(dir.FullName, "data", "duties", "manifest.json")))
                {
                    return dir.FullName;
                }
            }
        }

        return Directory.GetCurrentDirectory();
    }

    private static string ResolveDutiesDirectory(string? explicitDir, string repoRoot)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
            return Path.GetFullPath(explicitDir);

        string[] candidates =
        [
            Path.Combine(Directory.GetCurrentDirectory(), "data", "duties"),
            Path.Combine(repoRoot, "data", "duties"),
            Path.Combine(AppContext.BaseDirectory, "Duties"),
            Path.Combine(repoRoot, "Output", "Release", "Duties"),
            Path.Combine(repoRoot, "Output", "Debug", "Duties"),
        ];

        foreach (var c in candidates)
        {
            if (File.Exists(Path.Combine(c, "manifest.json")))
                return Path.GetFullPath(c);
        }

        return Path.GetFullPath(Path.Combine(repoRoot, "data", "duties"));
    }

    private static string ResolveOverridesDirectory(string? explicitDir, string repoRoot) =>
        !string.IsNullOrWhiteSpace(explicitDir)
            ? Path.GetFullPath(explicitDir)
            : Path.GetFullPath(Path.Combine(repoRoot, "Config", "Mechanics", "Overrides"));

    private static string ResolveCacheDirectory(string? explicitDir) =>
        !string.IsNullOrWhiteSpace(explicitDir)
            ? Path.GetFullPath(explicitDir)
            : Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ae4-studio-cache"));

    private static string ResolveCombatLogsDirectory(string? explicitDir, string repoRoot)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
            return Path.GetFullPath(explicitDir);

        string[] candidates =
        [
            Path.Combine(repoRoot, "Output", "Debug", "Log", "combats"),
            Path.Combine(repoRoot, "Output", "Release", "Log", "combats"),
            Path.Combine(repoRoot, "Log", "combats"),
            Path.Combine(repoRoot, "Log"),
        ];

        foreach (var c in candidates)
        {
            if (Directory.Exists(c))
                return Path.GetFullPath(c);
        }

        return Path.GetFullPath(Path.Combine(repoRoot, "Log"));
    }

    /// <summary>单个已解析的副本文件条目（合并基线与用户覆写信息）。</summary>
    public sealed record ResolvedSourceItem(
        string FileName,
        string RelativePath,
        string FullPath,
        string SourceText,
        bool HasOverride,
        string? OverridePath,
        string? BaselinePath);
}
