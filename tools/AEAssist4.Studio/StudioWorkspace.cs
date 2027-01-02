using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using AEAssist4.ContentPacks;
using AEAssist4.DutyFlow;
using AEAssist4.Mechanics;

namespace AEAssist4.Studio;

/// <summary>
/// Studio 工作区发现与 Pack v2 目录解析器：
/// 只读基线取官方包 <c>_official</c>（优先内置 Packs，其次用户 Packs），
/// WIP 流程与覆写写入独立可写工作区 <c>&lt;WorkspaceDirectory&gt;/&lt;ProjectId&gt;/duties/</c>（绝不直写 <c>Packs/local</c> 或 <c>_official</c>）。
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
    private IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> _localizedNamesByKey =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyDictionary<uint, IReadOnlyDictionary<string, string>> _localizedNamesByTerritory =
        new Dictionary<uint, IReadOnlyDictionary<string, string>>();

    /// <summary>构造并初始化 Studio 工作区。</summary>
    public StudioWorkspace(StudioOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        RepoRoot = DiscoverRepoRoot();
        PacksDirectory = ResolvePacksDirectory(options.PacksDirectory, RepoRoot);
        BundledPacksDirectory = ResolveBundledPacksDirectory(options.BundledPacksDirectory, PacksDirectory);
        WorkspaceDirectory = ResolveWorkspaceDirectory(options.WorkspaceDirectory, PacksDirectory);
        ProjectId = ResolveProjectId(options.ProjectId);
        ProjectDirectory = Path.GetFullPath(Path.Combine(WorkspaceDirectory, ProjectId));
        OfficialPackDirectory = ResolveOfficialPackDirectory(BundledPacksDirectory, PacksDirectory);
        UserPackDirectory = ProjectDirectory;
        OfficialDutiesDirectory = Path.GetFullPath(Path.Combine(OfficialPackDirectory, "duties"));
        UserDutiesDirectory = Path.GetFullPath(Path.Combine(ProjectDirectory, "duties"));
        OverridesDirectory = ResolveOverridesDirectory(options.OverridesDirectory, ProjectDirectory);
        CacheDirectory = ResolveCacheDirectory(options.CacheDirectory);
        CombatLogsDirectory = ResolveCombatLogsDirectory(options.CombatLogsDirectory, RepoRoot);
        CoreAssemblyDirectory = string.IsNullOrWhiteSpace(options.CoreAssemblyDirectory)
            ? AppContext.BaseDirectory
            : Path.GetFullPath(options.CoreAssemblyDirectory);

        ReloadIndex();
    }

    /// <summary>探测到的仓库根目录。</summary>
    public string RepoRoot { get; }

    /// <summary>用户可写 <c>Packs/</c> 根目录。</summary>
    public string PacksDirectory { get; }

    /// <summary>可选的只读内置 <c>Packs/</c> 根目录（与 <see cref="PacksDirectory"/> 相同时为 null）。</summary>
    public string? BundledPacksDirectory { get; }

    /// <summary>可写 Studio 工作区根目录（<c>{DataRoot}/StudioWorkspace</c>）。</summary>
    public string WorkspaceDirectory { get; }

    /// <summary>当前工作区项目 id（默认 <c>default</c>）。</summary>
    public string ProjectId { get; }

    /// <summary>当前工作区项目目录（<c>&lt;WorkspaceDirectory&gt;/&lt;ProjectId&gt;</c>）。</summary>
    public string ProjectDirectory { get; }

    /// <summary>只读官方包根目录（<c>Packs/_official</c>，优先内置 Packs 根）。</summary>
    public string OfficialPackDirectory { get; }

    /// <summary>当前可写工作区项目根目录（兼容属性，等同于 <see cref="ProjectDirectory"/>）。</summary>
    public string UserPackDirectory { get; }

    /// <summary>只读官方包 duties 目录（<c>Packs/_official/duties</c>）。</summary>
    public string OfficialDutiesDirectory { get; }

    /// <summary>工作区可写 duties 目录（<c>&lt;WorkspaceDirectory&gt;/&lt;ProjectId&gt;/duties</c>）。</summary>
    public string UserDutiesDirectory { get; }

    /// <summary>流程文件保存目标根目录（始终为用户包 duties 目录）。</summary>
    public string WritableDutiesDirectory => UserDutiesDirectory;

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

    /// <summary>重新从磁盘读取官方包与用户包目录（含 <c>global/duties/manifest.json</c> 与 <c>duties/&lt;dutyKey&gt;/flow.json</c>）。</summary>
    public DutyDataCatalog ReloadIndex()
    {
        var dutyCat = new DutyDataCatalog();
        dutyCat.LoadFromDirectories(OfficialPackDirectory, UserPackDirectory);

        var flowCat = new DutyFlowCatalog();
        flowCat.LoadFromDirectories(OfficialDutiesDirectory, UserDutiesDirectory);

        var (byKey, byTerritory) = LoadLocalizedNamesFromMetadata(OfficialPackDirectory);
        if (Directory.Exists(UserPackDirectory))
        {
            var (userByKey, userByTerritory) = LoadLocalizedNamesFromMetadata(UserPackDirectory);
            if (userByKey.Count > 0 || userByTerritory.Count > 0)
            {
                var mergedByKey = new Dictionary<string, IReadOnlyDictionary<string, string>>(byKey, StringComparer.OrdinalIgnoreCase);
                foreach (var kv in userByKey) mergedByKey[kv.Key] = kv.Value;
                var mergedByTid = new Dictionary<uint, IReadOnlyDictionary<string, string>>(byTerritory);
                foreach (var kv in userByTerritory) mergedByTid[kv.Key] = kv.Value;
                byKey = mergedByKey;
                byTerritory = mergedByTid;
            }
        }

        lock (_indexLock)
        {
            _dutyCatalog = dutyCat;
            _flowCatalog = flowCat;
            _localizedNamesByKey = byKey;
            _localizedNamesByTerritory = byTerritory;
            return _dutyCatalog;
        }
    }

    /// <summary>按副本键名或 TerritoryId 查询多语言名称字典（无本地化条目时返回 null）。</summary>
    public IReadOnlyDictionary<string, string>? GetLocalizedNames(string? dutyKey, uint territoryId)
    {
        lock (_indexLock)
        {
            if (!string.IsNullOrWhiteSpace(dutyKey)
                && _localizedNamesByKey.TryGetValue(dutyKey.Trim(), out var byKeyNames))
            {
                return byKeyNames;
            }

            if (territoryId != 0u
                && _localizedNamesByTerritory.TryGetValue(territoryId, out var byTidNames))
            {
                return byTidNames;
            }

            return null;
        }
    }

    private static (
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> ByKey,
        IReadOnlyDictionary<uint, IReadOnlyDictionary<string, string>> ByTerritory)
        LoadLocalizedNamesFromMetadata(string packDirectory)
    {
        var byKey = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var byTerritory = new Dictionary<uint, IReadOnlyDictionary<string, string>>();
        var metadataPath = Path.Combine(packDirectory, "global", "duties", "metadata.json");
        if (!File.Exists(metadataPath))
            return (byKey, byTerritory);

        try
        {
            using var stream = File.OpenRead(metadataPath);
            using var doc = JsonDocument.Parse(stream);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("duties", out var dutiesEl)
                || dutiesEl.ValueKind != JsonValueKind.Array)
                return (byKey, byTerritory);

            foreach (var item in dutiesEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;
                if (!item.TryGetProperty("localizedNames", out var locEl) || locEl.ValueKind != JsonValueKind.Object)
                    continue;

                var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var prop in locEl.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.String)
                        continue;
                    var val = prop.Value.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(prop.Name) && !string.IsNullOrWhiteSpace(val))
                        names[prop.Name.Trim().ToLowerInvariant()] = val;
                }

                if (names.Count == 0)
                    continue;

                if (item.TryGetProperty("dutyKey", out var keyEl) && keyEl.ValueKind == JsonValueKind.String)
                {
                    var key = keyEl.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(key))
                        byKey[key] = names;
                }

                if (item.TryGetProperty("territoryId", out var tidEl)
                    && tidEl.ValueKind == JsonValueKind.Number
                    && tidEl.TryGetUInt32(out var tid)
                    && tid != 0u)
                    byTerritory[tid] = names;
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[Studio] Warning: failed to read localized duty metadata '{metadataPath}': {ex.Message}");
        }

        return (byKey, byTerritory);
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

    /// <summary>尝试安全读取磁盘上的 <c>duties/&lt;dutyKey&gt;/flow.json</c> UTF-8 原文（优先用户包，回退官方只读基线）。</summary>
    public string? TryReadFlowSourceText(string dutyKey, out string fullPath, out string fileName)
    {
        fileName = "flow.json";
        if (StudioPathGuard.TryResolveFlowFilePath(UserDutiesDirectory, dutyKey, out var userPath, out _, out _)
            && File.Exists(userPath))
        {
            fullPath = userPath;
            return File.ReadAllText(userPath, Encoding.UTF8);
        }

        if (!StudioPathGuard.TryResolveFlowFilePath(OfficialDutiesDirectory, dutyKey, out fullPath, out _, out _))
            return null;

        return File.Exists(fullPath) ? File.ReadAllText(fullPath, Encoding.UTF8) : null;
    }

    /// <summary>按 TerritoryId 解析对应 <c>dutyKey</c> 并安全读取磁盘上的 <c>duties/&lt;dutyKey&gt;/flow.json</c> UTF-8 原文。</summary>
    public string? TryReadFlowSourceText(uint territoryId, out string fullPath, out string fileName)
    {
        fullPath = string.Empty;
        fileName = "flow.json";
        string? dutyKey = null;
        if (FlowCatalog.TryGetByTerritory(territoryId, out var flowDoc))
            dutyKey = flowDoc.DutyKey;
        else if (TryFindDuty(null, territoryId, out var entry))
            dutyKey = entry.DutyKey;

        return string.IsNullOrWhiteSpace(dutyKey)
            ? null
            : TryReadFlowSourceText(dutyKey, out fullPath, out fileName);
    }

    /// <summary>检查指定副本目录下是否存在任意用户覆写文件（.cs 或 .json）。</summary>
    public bool HasAnyOverrideForDuty(string dutyKey)
    {
        if (!IsSafeDutyKey(dutyKey))
            return false;

        if (!StudioPathGuard.TryResolveContainedRelativePath(OverridesDirectory, dutyKey, out var dir))
            return false;
        return Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*.*", SearchOption.TopDirectoryOnly)
            .Any(static p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>收集指定副本的基线 JSON 与可选 <c>scripts/&lt;dutyKey&gt;/*.cs</c> 源文件（自动叠加用户覆写）。</summary>
    public List<ResolvedSourceItem> CollectDutySources(
        DutyManifestEntry duty,
        IReadOnlyDictionary<string, string>? inMemoryOverridesByFileName = null)
    {
        ArgumentNullException.ThrowIfNull(duty);
        if (!IsSafeDutyKey(duty.DutyKey))
            return [];

        var relPaths = new List<string>(8);
        if (!string.IsNullOrWhiteSpace(duty.StrategiesFile))
            relPaths.Add(duty.StrategiesFile.Replace('\\', '/'));
        if (!string.IsNullOrWhiteSpace(duty.WaymarksFile))
            relPaths.Add(duty.WaymarksFile.Replace('\\', '/'));

        var effectiveScriptDir = duty.GetEffectiveScriptDirectory().Replace('\\', '/');
        if (StudioPathGuard.TryResolveContainedRelativePath(OfficialPackDirectory, effectiveScriptDir, out var scriptDir)
            && Directory.Exists(scriptDir))
        {
            foreach (var csFile in Directory.EnumerateFiles(scriptDir, "*.cs", SearchOption.TopDirectoryOnly).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase))
                relPaths.Add($"{effectiveScriptDir}/{Path.GetFileName(csFile)}");
        }

        var diskOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!StudioPathGuard.TryResolveContainedRelativePath(OverridesDirectory, duty.DutyKey, out var dutyOverrideDir))
            return [];
        if (Directory.Exists(dutyOverrideDir))
        {
            foreach (var file in Directory.GetFiles(dutyOverrideDir, "*.cs", SearchOption.TopDirectoryOnly).OrderBy(static p => p, StringComparer.OrdinalIgnoreCase))
                diskOverrides[Path.GetFileName(file)] = file;
        }

        var result = new List<ResolvedSourceItem>(relPaths.Count + diskOverrides.Count);
        var consumedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rel in relPaths)
        {
            if (!StudioPathGuard.TryResolveContainedRelativePath(OfficialPackDirectory, rel, out var baselineFull))
                continue;

            var fileName = Path.GetFileName(rel);
            consumedNames.Add(fileName);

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

    private static bool IsSafeDutyKey(string? dutyKey)
    {
        if (string.IsNullOrWhiteSpace(dutyKey) || dutyKey.Length > 64)
            return false;
        var trimmed = dutyKey.Trim();
        if (trimmed is "." or ".."
            || trimmed.EndsWith('.')
            || trimmed.EndsWith(' ')
            || trimmed.Contains("..", StringComparison.Ordinal)
            || trimmed.IndexOf('/') >= 0
            || trimmed.IndexOf('\\') >= 0
            || trimmed.IndexOf(':') >= 0
            || trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return false;
        }

        return true;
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
                    || File.Exists(Path.Combine(dir.FullName, "data", "packs", "_official", "global", "duties", "manifest.json"))
                    || File.Exists(Path.Combine(dir.FullName, "data", "packs", "_official", "pack.json")))
                {
                    return dir.FullName;
                }
            }
        }

        return Directory.GetCurrentDirectory();
    }

    private static string ResolvePacksDirectory(string? explicitDir, string repoRoot)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
            return Path.GetFullPath(explicitDir);

        string[] candidates =
        [
            Path.Combine(Directory.GetCurrentDirectory(), "Packs"),
            Path.Combine(AppContext.BaseDirectory, "Packs"),
            Path.Combine(repoRoot, "Output", "Release", "Packs"),
            Path.Combine(repoRoot, "Output", "Debug", "Packs"),
            Path.Combine(repoRoot, "data", "packs"),
        ];

        // A stale staging folder may predate the static manifest used by this editor.
        foreach (var root in candidates)
        {
            var official = Path.Combine(root, "_official");
            if (ContentPackPathPolicy.TryResolveWithinRoot(official, "global/duties/manifest.json",
                    out var manifest, out _, out _) && File.Exists(manifest))
                return Path.GetFullPath(root);
        }
        foreach (var c in candidates)
        {
            if (Directory.Exists(c) && Directory.EnumerateDirectories(c).Any())
                return Path.GetFullPath(c);
        }

        return Path.GetFullPath(Path.Combine(repoRoot, "data", "packs"));
    }

    private static string? ResolveBundledPacksDirectory(string? explicitDir, string packsDirectory)
    {
        if (string.IsNullOrWhiteSpace(explicitDir))
            return null;

        var fullBundled = Path.TrimEndingDirectorySeparator(Path.GetFullPath(explicitDir));
        var fullUser = Path.TrimEndingDirectorySeparator(Path.GetFullPath(packsDirectory));
        return string.Equals(fullBundled, fullUser, StringComparison.OrdinalIgnoreCase) ? null : fullBundled;
    }

    /// <summary>收集当前工作区项目下的全部纯净内容文件（排除备份/临时/录制样本/隐藏文件），用于显式发布本地稿。</summary>
    public List<(string RootAlias, string RelativePath, string Content)> CollectProjectFilesForDraft()
    {
        var files = new List<(string RootAlias, string RelativePath, string Content)>();
        foreach (var rootFolder in new[] { "global", "duties" })
        {
            var rootPath = Path.Combine(ProjectDirectory, rootFolder);
            if (!Directory.Exists(rootPath) || OfficialPackTrustAnchor.IsReparsePoint(rootPath))
                continue;

            CollectCleanFilesRecursive(ProjectDirectory, rootPath, files);
        }

        files.Sort(static (a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.Ordinal));
        return files;
    }

    private static void CollectCleanFilesRecursive(
        string projectRoot,
        string currentDir,
        List<(string RootAlias, string RelativePath, string Content)> results)
    {
        if (OfficialPackTrustAnchor.IsReparsePoint(currentDir))
            return;

        foreach (var file in Directory.EnumerateFiles(currentDir, "*", SearchOption.TopDirectoryOnly))
        {
            if (OfficialPackTrustAnchor.IsReparsePoint(file) || ContentPackWorkspacePublisher.IsExcludedWorkspaceArtifact(file))
                continue;

            var rel = Path.GetRelativePath(projectRoot, file).Replace('\\', '/');
            results.Add(("bundle", rel, File.ReadAllText(file, Encoding.UTF8)));
        }

        foreach (var subDir in Directory.EnumerateDirectories(currentDir, "*", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(subDir);
            if (name.StartsWith('.') || string.Equals(name, "overworld", StringComparison.OrdinalIgnoreCase))
                continue;

            CollectCleanFilesRecursive(projectRoot, subDir, results);
        }
    }

    private static string ResolveWorkspaceDirectory(string? explicitDir, string packsDirectory)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
            return Path.GetFullPath(explicitDir);

        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(packsDirectory));
        return !string.IsNullOrEmpty(parent)
            ? Path.GetFullPath(Path.Combine(parent, "StudioWorkspace"))
            : Path.GetFullPath(Path.Combine(packsDirectory, "StudioWorkspace"));
    }

    private static string ResolveProjectId(string? projectId)
    {
        var resolved = string.IsNullOrWhiteSpace(projectId) ? "default" : projectId.Trim();
        if (!TryValidateProjectId(resolved, out var error))
            throw new ArgumentException(error, nameof(projectId));
        return resolved;
    }

    /// <summary>校验工作区项目 id（仅允许 ASCII 字母数字开头、≤64、`[A-Za-z0-9._-]`，禁止 `_official` 与 `local`）。</summary>
    public static bool TryValidateProjectId(string? raw, out string error)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            error = "project id cannot be empty";
            return false;
        }

        var id = raw.Trim();
        if (string.Equals(id, "_official", StringComparison.OrdinalIgnoreCase)
            || string.Equals(id, "local", StringComparison.OrdinalIgnoreCase))
        {
            error = $"project id '{id}' is reserved";
            return false;
        }

        if (id.Length > 64 || id is "." or ".." || !char.IsAsciiLetterOrDigit(id[0]))
        {
            error = "project id must start with an ASCII letter or digit and be at most 64 characters";
            return false;
        }

        foreach (var ch in id)
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('.' or '_' or '-'))
            {
                error = "project id may only contain ASCII letters, digits, '.', '_' and '-'";
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    /// <summary>校验可导出/发布的用户包 id：与 <see cref="ContentPackPathPolicy.IsValidPackId"/> 同口径，拒绝 <c>_official</c> 与 <c>local</c>。</summary>
    public static bool TryValidateUserPackId(string? raw, out string error)
        => ContentPackWorkspacePublisher.TryValidateWritablePackOrDraftId(raw, "packId", out error);

    private static string ResolveOfficialPackDirectory(string? bundledPacksDirectory, string packsDirectory)
    {
        var bundledOfficial = string.IsNullOrWhiteSpace(bundledPacksDirectory)
            ? null
            : Path.Combine(bundledPacksDirectory, "_official");
        var userOfficial = Path.Combine(packsDirectory, "_official");
        if (!string.IsNullOrWhiteSpace(bundledOfficial)
            && (File.Exists(Path.Combine(bundledOfficial, "global", "duties", "manifest.json"))
                || File.Exists(Path.Combine(bundledOfficial, "pack.json"))))
            return Path.GetFullPath(bundledOfficial);
        if (File.Exists(Path.Combine(userOfficial, "global", "duties", "manifest.json"))
            || File.Exists(Path.Combine(userOfficial, "pack.json")))
            return Path.GetFullPath(userOfficial);
        return Path.GetFullPath(bundledOfficial ?? userOfficial);
    }

    private static string ResolveOverridesDirectory(string? explicitDir, string userPackDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
            return Path.GetFullPath(explicitDir);

        return Path.GetFullPath(Path.Combine(userPackDir, "overrides"));
    }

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
            Path.Combine(repoRoot, "Output", "Release", "Log", "combats"),
            Path.Combine(repoRoot, "Output", "Debug", "Log", "combats"),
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
