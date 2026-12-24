using System.Globalization;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Scripting;
using Dalamud.Plugin;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 外部 encounter / job timeline 加载结果。
/// </summary>
public enum EncounterTimelineLoadOutcome
{
    /// <summary>没有结果（默认值）。</summary>
    None,
    /// <summary>解析、计划提取与引用校验全部通过。</summary>
    Loaded,
    /// <summary>文件读不了、JSON 不合 schema / hash，或脚本编译/形状/计划提取失败。</summary>
    InvalidJson,
    /// <summary>JSON 与脚本结构合法，但引用了 rotation 或 encounter 未声明的句柄。</summary>
    InvalidReference
}

/// <summary>待编译的时间轴脚本输入包（已完成路径校验与源码读取）。</summary>
public sealed record TimelineScriptCompileRequest(
    string TimelineFilePath,
    IReadOnlyList<TimelineScriptSource> Sources,
    string CacheDirectory,
    string? CoreAssemblyDirectory,
    TimelineScriptKind Kind = TimelineScriptKind.Job);

/// <summary>后台或同步脚本编译的结果摘要（不直接写日志，交由框架线程统一输出）。</summary>
internal sealed record TimelineScriptCompileOutcome(
    CompiledTimelineScript? CompiledScript,
    string? ScriptInitFailureReason,
    EncounterTimelineLoadOutcome FailureOutcome,
    string FailureDiagnostic,
    IReadOnlyList<TimelineScriptDiagnostic> Warnings);

/// <summary>外部 encounter / job timeline 加载结果。</summary>
public sealed record EncounterTimelineLoadResult(
    EncounterTimelineLoadOutcome Outcome,
    TimelinePublication? Publication,
    string? FilePath,
    string Diagnostic,
    CompiledTimelineScript? CompiledScript = null,
    string? ScriptInitFailureReason = null,
    TimelineScriptCompileRequest? PendingScriptCompile = null,
    CompiledTimelineScript? CompiledEncounterScript = null,
    string? EncounterScriptInitFailureReason = null,
    TimelineScriptCompileRequest? PendingEncounterScriptCompile = null,
    string? EncounterFilePath = null,
    bool IsEncounterOnly = false,
    string? EncounterId = null);

/// <summary>
/// 某个场景下的一份候选时间轴：文件路径 + 它自己声明的 <c>acrId</c> + 显示名（文件名去扩展名）。
/// 显示名同时是用户临时选择用的稳定键；若文档声明了 <c>title</c> / <c>titleI18n</c>，界面通过 <see cref="GetDisplayName"/> 动态按语言展示。
/// </summary>
public sealed record TimelineCandidate(
    // 时间轴 JSON 的完整路径。
    string FilePath,
    // 该文件声明的适用 ACR（rotation id）。
    string AcrId,
    // 稳定选择键（文件名去扩展名）；第三方仓库的文件追加 `@仓库id` 以保证跨仓库唯一。
    string Name,
    // 来源仓库 id（官方为 `_baseline`）。
    string RepositoryId = TimelineRepositoryLayout.BaselineRepositoryId,
    // 来源仓库显示名。
    string RepositoryDisplayName = "AEAssist4",
    // 文档声明的默认标题（来自 `.job.json` 或关联的 `.encounter.json`）。
    string? Title = null,
    // 文档声明的多语言标题映射（`titleI18n`）。
    IReadOnlyDictionary<string, string>? TitleI18n = null,
    // 文档声明的副本 TerritoryId。
    uint? TerritoryId = null,
    // 来源仓库的多语言显示名映射（`displayNameI18n`）。
    IReadOnlyDictionary<string, string>? RepositoryDisplayNameI18n = null)
{
    /// <summary>按指定界面语言解析展示名（优先 <c>titleI18n</c> → <c>title</c> → <see cref="Name"/>，第三方仓库附带来源后缀）。</summary>
    public string GetDisplayName(string? lang)
    {
        var resolved = TimelineLocale.Resolve(TitleI18n, Title, lang);
        if (string.IsNullOrWhiteSpace(resolved))
            return Name;

        if (TimelineRepositoryLayout.IsBaselineRepositoryId(RepositoryId))
            return resolved;

        var repoLabel = TimelineLocale.Resolve(RepositoryDisplayNameI18n, RepositoryDisplayName, lang);
        var suffix = string.IsNullOrWhiteSpace(repoLabel) ? RepositoryId : repoLabel;
        return $"{resolved} (@{suffix})";
    }
}

/// <summary>一次候选扫描使用的仓库作用域（一个 <c>Timelines/</c> 子目录，或旧式扁平布局的根目录）。</summary>
/// <param name="Id">仓库 id；旧式扁平布局与官方仓库都是 <c>_baseline</c>。</param>
/// <param name="DisplayName">界面显示名。</param>
/// <param name="DirectoryPath">仓库目录；旧式扁平布局时为 <c>Timelines/</c> 根目录。</param>
/// <param name="Official">是否官方仓库。</param>
/// <param name="DisplayNameI18n">可选的多语言仓库显示名映射。</param>
internal sealed record TimelineRepositoryScope(
    string Id,
    string DisplayName,
    string DirectoryPath,
    bool Official,
    IReadOnlyDictionary<string, string>? DisplayNameI18n = null,
    string? RootDirectory = null);

/// <summary>
/// 从宿主配置目录下的 <c>Timelines/</c> 加载外部 timeline（schema v4），支持以下布局：
/// <list type="bullet">
/// <item><c>Timelines/encounters/{territoryId|default|category}/*.encounter.json</c></item>
/// <item><c>Timelines/jobs/{territoryId|default|category}/{acrId}/*.job.json</c>（按 <c>encounterId</c> 关联副本轴并校验 <c>encounterHash</c>）</item>
/// <item>单文件职业清单 <c>Timelines/{territoryId|default}/*.json</c></item>
/// </list>
/// 读盘只发生在 rotation 或 territory 变化这些边界上，不在每帧热路径里。
/// </summary>
[Service]
public sealed class EncounterTimelineLoader
{
    /// <summary>时间轴数据在插件配置目录下的子目录名。</summary>
    public const string TimelinesFolderName = "Timelines";

    // 时间轴 JSON 与脚本源码读取上限，防止损坏或恶意的超大文件导致 OOM。
    private const int MaxTimelineJsonBytes = 8 * 1024 * 1024;
    private const int MaxTimelineScriptBytes = 4 * 1024 * 1024;
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;
    private static readonly System.Buffers.SearchValues<char> InvalidEncounterIdChars = System.Buffers.SearchValues.Create(Path.GetInvalidFileNameChars());

    private readonly record struct CachedEncounterIdentity(
        bool Ok,
        string? EncounterId,
        uint? TerritoryId,
        string? Title,
        IReadOnlyDictionary<string, string>? TitleI18n,
        string Diagnostic);

    private readonly IDalamudPluginInterface? _pluginInterface;
    private readonly RuntimePathLayout? _pathLayout;
    // 仅在框架线程（候选扫描与重载）读写，非线程安全。
    private readonly HashSet<string> _identityWarnings = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>无参构造（供离线校验器与单元测试直接使用）。</summary>
    public EncounterTimelineLoader()
        : this(null, null)
    {
    }

    /// <summary>DI 构造（从插件接口与运行时路径布局定位 Core 程序集目录以支持流式加载回退）。</summary>
    [ActivatorUtilitiesConstructor]
    public EncounterTimelineLoader(IDalamudPluginInterface? pluginInterface, RuntimePathLayout? pathLayout = null)
    {
        _pluginInterface = pluginInterface;
        _pathLayout = pathLayout;
    }

    /// <summary>清空候选扫描期间去重过的身份解析警告，供用户点击重载时间轴后重新暴露文件错误。</summary>
    public void ClearIdentityWarnings() => _identityWarnings.Clear();

    /// <summary>
    /// 从配置根目录下的 <c>Timelines/</c> 子目录列出属于该 rotation 的候选时间轴。
    /// </summary>
    public IReadOnlyList<TimelineCandidate> FindCandidates(string configDirectory, uint territoryId, string rotationId)
        => FindCandidatesInTimelinesRoot(Path.Combine(configDirectory, TimelinesFolderName), territoryId, rotationId);

    /// <summary>
    /// 列出某个场景下属于该 rotation 的候选时间轴（直接以 <paramref name="timelinesRoot"/> 为 <c>Timelines/</c> 根目录）。
    /// </summary>
    public IReadOnlyList<TimelineCandidate> FindCandidatesInTimelinesRoot(string timelinesRoot, uint territoryId, string rotationId)
        => FindCandidatesInTimelinesRoots(timelinesRoot, bundledTimelinesRoot: null, territoryId, rotationId);

    /// <summary>
    /// 跨用户可写目录与插件内置只读目录列出候选时间轴：同名仓库 ID 以用户目录为准，
    /// 内置 <c>_baseline</c> 作为官方只读基线参与扫描并在跨仓解析 <c>encounterId</c> 时作为兜底。
    /// </summary>
    public IReadOnlyList<TimelineCandidate> FindCandidatesInTimelinesRoots(
        string timelinesRoot,
        string? bundledTimelinesRoot,
        uint territoryId,
        string rotationId)
    {
        var distinctBundled = NormalizeDistinctRoot(bundledTimelinesRoot, timelinesRoot);
        var candidates = new List<TimelineCandidate>();
        var encounterIdentityCache = new Dictionary<string, CachedEncounterIdentity>(PathComparer);
        foreach (var scope in EnumerateRepositoryScopes(timelinesRoot, distinctBundled))
        {
            var scopeRoot = scope.RootDirectory ?? timelinesRoot;
            var fallbackRoot = string.Equals(scopeRoot, timelinesRoot, PathComparison)
                ? distinctBundled
                : timelinesRoot;
            ScanRepositoryScope(scopeRoot, scope, territoryId, rotationId, candidates, fallbackRoot, encounterIdentityCache);
        }

        return candidates;
    }

    /// <summary>
    /// 枚举 <c>Timelines/</c> 下的仓库作用域：官方 <c>_baseline</c> 优先，其次旧式扁平布局（隐含 <c>_baseline</c>），
    /// 最后其它第三方仓库按 id 排序；跨双根目录时同名仓库以用户可写目录为准。
    /// </summary>
    private List<TimelineRepositoryScope> EnumerateRepositoryScopes(string timelinesRoot, string? bundledTimelinesRoot)
    {
        var scopesById = new Dictionary<string, TimelineRepositoryScope>(StringComparer.OrdinalIgnoreCase);

        void CollectFromRoot(string root, bool overwriteExisting)
        {
            foreach (var repository in TimelineRepositoryLayout.EnumerateRepositories(root))
            {
                if (!repository.IsValid)
                {
                    WarnIdentityOnce(repository.DirectoryPath, $"timeline repository rejected: {repository.Error}");
                    continue;
                }

                if (!overwriteExisting && scopesById.ContainsKey(repository.Id))
                    continue;

                scopesById[repository.Id] = new TimelineRepositoryScope(
                    repository.Id,
                    repository.DisplayName,
                    repository.DirectoryPath,
                    repository.Official,
                    repository.DisplayNameI18n,
                    root);
            }
        }

        if (!string.IsNullOrWhiteSpace(bundledTimelinesRoot))
            CollectFromRoot(bundledTimelinesRoot, overwriteExisting: true);

        CollectFromRoot(timelinesRoot, overwriteExisting: true);

        var scopes = scopesById.Values.ToList();
        scopes.Sort(static (left, right) =>
        {
            var leftBaseline = TimelineRepositoryLayout.IsBaselineRepositoryId(left.Id) ? 0 : 1;
            var rightBaseline = TimelineRepositoryLayout.IsBaselineRepositoryId(right.Id) ? 0 : 1;
            return leftBaseline != rightBaseline
                ? leftBaseline.CompareTo(rightBaseline)
                : string.CompareOrdinal(left.Id, right.Id);
        });

        // 旧式扁平布局（Timelines/encounters|jobs 直接挂在根下）：
        // 若内置基线已提供 _baseline，但用户可写根目录自身不含 _baseline 且直接放了扁平目录，仍挂载为 "local" 仓库避免静默忽略。
        var hasExplicitBaseline = scopes.Exists(static scope => TimelineRepositoryLayout.IsBaselineRepositoryId(scope.Id));
        var userHasExplicitBaseline = TimelineRepositoryLayout.EnumerateRepositories(timelinesRoot)
            .Any(static r => r.IsValid && TimelineRepositoryLayout.IsBaselineRepositoryId(r.Id));
        if (!hasExplicitBaseline)
        {
            if (HasLegacyFlatLayout(timelinesRoot))
            {
                scopes.Add(new TimelineRepositoryScope(
                    TimelineRepositoryLayout.BaselineRepositoryId,
                    "AEAssist4",
                    timelinesRoot,
                    Official: true,
                    RootDirectory: timelinesRoot));
            }
            else if (!string.IsNullOrWhiteSpace(bundledTimelinesRoot) && HasLegacyFlatLayout(bundledTimelinesRoot))
            {
                scopes.Add(new TimelineRepositoryScope(
                    TimelineRepositoryLayout.BaselineRepositoryId,
                    "AEAssist4",
                    bundledTimelinesRoot,
                    Official: true,
                    RootDirectory: bundledTimelinesRoot));
            }
            else if (scopes.Count == 0)
            {
                scopes.Add(new TimelineRepositoryScope(
                    TimelineRepositoryLayout.BaselineRepositoryId,
                    "AEAssist4",
                    timelinesRoot,
                    Official: true,
                    RootDirectory: timelinesRoot));
            }
        }
        else if (!string.IsNullOrWhiteSpace(bundledTimelinesRoot)
            && !userHasExplicitBaseline
            && HasLegacyFlatLayout(timelinesRoot))
        {
            var flatId = scopesById.ContainsKey("local") ? "local-flat" : "local";
            var flatDisplayName = scopesById.ContainsKey("local") ? "Local (Flat)" : "Local";
            scopes.Add(new TimelineRepositoryScope(
                flatId,
                flatDisplayName,
                timelinesRoot,
                Official: false,
                RootDirectory: timelinesRoot));
        }

        return scopes;
    }

    private static string? NormalizeDistinctRoot(string? candidate, string primary)
    {
        if (string.IsNullOrWhiteSpace(candidate))
            return null;

        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidate));
        var primaryFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(primary));
        return string.Equals(full, primaryFull, StringComparison.OrdinalIgnoreCase) ? null : full;
    }

    private static bool HasLegacyFlatLayout(string timelinesRoot)
        => Directory.Exists(Path.Combine(timelinesRoot, TimelineRepositoryLayout.EncountersFolderName))
            || Directory.Exists(Path.Combine(timelinesRoot, TimelineRepositoryLayout.JobsFolderName))
            || Directory.Exists(Path.Combine(timelinesRoot, "default"));

    /// <summary>
    /// 扫描单个仓库作用域，按「职业轴 → 单文件清单 → 独立副本轴」收集候选；
    /// 同时支持 <c>encounters/</c> 与 <c>jobs/</c> 下的分类子目录（如 <c>savage</c>/<c>extreme</c>/<c>ultimate</c>），按文档 <c>territoryId</c> 匹配。
    /// </summary>
    private void ScanRepositoryScope(
        string timelinesRoot,
        TimelineRepositoryScope scope,
        uint territoryId,
        string rotationId,
        List<TimelineCandidate> candidates,
        string? fallbackTimelinesRoot,
        Dictionary<string, CachedEncounterIdentity> encounterIdentityCache)
    {
        var territoryText = territoryId.ToString(CultureInfo.InvariantCulture);
        var coveredEncounters = new HashSet<string>(StringComparer.Ordinal);
        var seenFiles = new HashSet<string>(PathComparer);
        var repository = scope.DirectoryPath;

        // 1. 双文件职业轴：jobs/{territoryId}/{acrId} -> 回退 jobs/default/{acrId}，外加 jobs/{category}/{acrId}
        var jobCandidates = new List<TimelineCandidate>();
        var jobsRoot = Path.Combine(repository, TimelineRepositoryLayout.JobsFolderName);
        var directJobDir = Path.Combine(jobsRoot, territoryText, rotationId);
        if (Directory.Exists(directJobDir))
            ScanJobDirectory(directJobDir, scope, rotationId, requireTerritoryMatch: false, territoryId, timelinesRoot, fallbackTimelinesRoot, repository, seenFiles, coveredEncounters, jobCandidates, encounterIdentityCache);
        else
        {
            var defaultJobDir = Path.Combine(jobsRoot, "default", rotationId);
            if (Directory.Exists(defaultJobDir))
                ScanJobDirectory(defaultJobDir, scope, rotationId, requireTerritoryMatch: false, territoryId, timelinesRoot, fallbackTimelinesRoot, repository, seenFiles, coveredEncounters, jobCandidates, encounterIdentityCache);
        }

        if (Directory.Exists(jobsRoot))
        {
            try
            {
                foreach (var zoneDir in Directory.EnumerateDirectories(jobsRoot))
                {
                    var zoneName = Path.GetFileName(zoneDir);
                    if (!IsCategorySubdirectory(zoneName))
                        continue;

                    var categoryJobDir = Path.Combine(zoneDir, rotationId);
                    if (Directory.Exists(categoryJobDir))
                        ScanJobDirectory(categoryJobDir, scope, rotationId, requireTerritoryMatch: true, territoryId, timelinesRoot, fallbackTimelinesRoot, repository, seenFiles, coveredEncounters, jobCandidates, encounterIdentityCache);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                WarnIdentityOnce(jobsRoot, $"directory scan failed: {ex.Message}");
            }
        }

        jobCandidates.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        candidates.AddRange(jobCandidates);

        // 2. 单文件职业清单：<repo>/{territoryId}/*.json -> 回退 default/
        var singleDir = Path.Combine(repository, territoryText);
        if (!Directory.Exists(singleDir))
            singleDir = Path.Combine(repository, "default");
        if (Directory.Exists(singleDir))
        {
            var singleCandidates = new List<TimelineCandidate>();
            try
            {
                foreach (var file in Directory.EnumerateFiles(singleDir, "*.json"))
                {
                    if (file.EndsWith(".encounter.json", StringComparison.OrdinalIgnoreCase)
                        || file.EndsWith(".job.json", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (!TryReadIdentity(file, out var acrId, out _, out var docTerritoryId, out var title, out var titleI18n, out var diagnostic))
                    {
                        WarnIdentityOnce(file, diagnostic);
                        continue;
                    }
                    if (!string.Equals(acrId, rotationId, StringComparison.Ordinal))
                        continue;
                    if (seenFiles.Add(Path.GetFullPath(file)))
                        singleCandidates.Add(new(file, acrId, QualifyCandidateName(scope, Path.GetFileNameWithoutExtension(file)), scope.Id, scope.DisplayName, title, titleI18n, docTerritoryId, scope.DisplayNameI18n));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                WarnIdentityOnce(singleDir, $"directory scan failed: {ex.Message}");
            }
            singleCandidates.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
            candidates.AddRange(singleCandidates);
        }

        // 3. 独立副本轴：encounters/{territoryId} -> 回退 encounters/default，外加 encounters/{category}/*.encounter.json
        var encounterCandidates = new List<TimelineCandidate>();
        var encountersRoot = Path.Combine(repository, TimelineRepositoryLayout.EncountersFolderName);
        var directEncounterDir = Path.Combine(encountersRoot, territoryText);
        if (Directory.Exists(directEncounterDir))
            ScanEncounterDirectory(directEncounterDir, scope, rotationId, requireTerritoryMatch: false, territoryId, seenFiles, coveredEncounters, encounterCandidates, encounterIdentityCache);
        else
        {
            var defaultEncounterDir = Path.Combine(encountersRoot, "default");
            if (Directory.Exists(defaultEncounterDir))
                ScanEncounterDirectory(defaultEncounterDir, scope, rotationId, requireTerritoryMatch: false, territoryId, seenFiles, coveredEncounters, encounterCandidates, encounterIdentityCache);
        }

        if (Directory.Exists(encountersRoot))
        {
            try
            {
                foreach (var zoneDir in Directory.EnumerateDirectories(encountersRoot))
                {
                    var zoneName = Path.GetFileName(zoneDir);
                    if (!IsCategorySubdirectory(zoneName))
                        continue;

                    ScanEncounterDirectory(zoneDir, scope, rotationId, requireTerritoryMatch: true, territoryId, seenFiles, coveredEncounters, encounterCandidates, encounterIdentityCache);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                WarnIdentityOnce(encountersRoot, $"directory scan failed: {ex.Message}");
            }
        }

        encounterCandidates.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        candidates.AddRange(encounterCandidates);
    }

    private void ScanJobDirectory(
        string jobDir,
        TimelineRepositoryScope scope,
        string rotationId,
        bool requireTerritoryMatch,
        uint expectedTerritoryId,
        string timelinesRoot,
        string? fallbackTimelinesRoot,
        string repositoryDirectory,
        HashSet<string> seenFiles,
        HashSet<string> coveredEncounters,
        List<TimelineCandidate> output,
        Dictionary<string, CachedEncounterIdentity> encounterIdentityCache)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(jobDir, "*.job.json"))
            {
                if (!TryReadIdentity(file, out var acrId, out var encounterId, out var docTerritoryId, out var title, out var titleI18n, out var diagnostic))
                {
                    WarnIdentityOnce(file, diagnostic);
                    continue;
                }
                if (!string.Equals(acrId, rotationId, StringComparison.Ordinal))
                    continue;

                var matchedTerritory = docTerritoryId;
                var needEncounterLookup = (requireTerritoryMatch && matchedTerritory is null)
                    || (titleI18n is null && string.IsNullOrWhiteSpace(title));
                if (needEncounterLookup && !string.IsNullOrWhiteSpace(encounterId))
                {
                    var encPath = FindEncounterFileInScopes(
                        timelinesRoot,
                        repositoryDirectory,
                        expectedTerritoryId.ToString(CultureInfo.InvariantCulture),
                        encounterId,
                        fallbackTimelinesRoot,
                        encounterIdentityCache);
                    if (encPath is not null
                        && TryReadEncounterIdentityCached(encPath, encounterIdentityCache, out _, out var encTerritoryId, out var encTitle, out var encTitleI18n, out _))
                    {
                        matchedTerritory ??= encTerritoryId;
                        if (string.IsNullOrWhiteSpace(title))
                            title = encTitle;
                        titleI18n ??= encTitleI18n;
                    }
                }

                if (requireTerritoryMatch && matchedTerritory != expectedTerritoryId)
                    continue;

                if (!seenFiles.Add(Path.GetFullPath(file)))
                    continue;

                if (!string.IsNullOrWhiteSpace(encounterId))
                    coveredEncounters.Add(encounterId);

                output.Add(new(file, acrId, QualifyCandidateName(scope, Path.GetFileNameWithoutExtension(file)), scope.Id, scope.DisplayName, title, titleI18n, matchedTerritory, scope.DisplayNameI18n));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            WarnIdentityOnce(jobDir, $"directory scan failed: {ex.Message}");
        }
    }

    private void ScanEncounterDirectory(
        string encounterDir,
        TimelineRepositoryScope scope,
        string rotationId,
        bool requireTerritoryMatch,
        uint expectedTerritoryId,
        HashSet<string> seenFiles,
        HashSet<string> coveredEncounters,
        List<TimelineCandidate> output,
        Dictionary<string, CachedEncounterIdentity> encounterIdentityCache)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(encounterDir, "*.encounter.json"))
            {
                if (!TryReadEncounterIdentityCached(file, encounterIdentityCache, out var encounterId, out var docTerritoryId, out var title, out var titleI18n, out var diagnostic))
                {
                    WarnIdentityOnce(file, diagnostic);
                    continue;
                }

                if (requireTerritoryMatch && docTerritoryId != expectedTerritoryId)
                    continue;

                if (encounterId is not null && coveredEncounters.Contains(encounterId))
                    continue;

                if (!seenFiles.Add(Path.GetFullPath(file)))
                    continue;

                output.Add(new(file, rotationId, QualifyCandidateName(scope, Path.GetFileNameWithoutExtension(file)), scope.Id, scope.DisplayName, title, titleI18n, docTerritoryId, scope.DisplayNameI18n));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            WarnIdentityOnce(encounterDir, $"directory scan failed: {ex.Message}");
        }
    }

    private static bool IsCategorySubdirectory(string? name)
        => !string.IsNullOrWhiteSpace(name)
            && !string.Equals(name, "default", StringComparison.OrdinalIgnoreCase)
            && !uint.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    private static string QualifyCandidateName(TimelineRepositoryScope scope, string fileNameStem)
        => TimelineRepositoryLayout.IsBaselineRepositoryId(scope.Id) ? fileNameStem : $"{fileNameStem}@{scope.Id}";

    /// <summary>
    /// 加载一份指定的时间轴文件（副本轴 <c>.encounter.json</c> 或职业清单 <c>.job.json</c>/<c>.json</c>），
    /// 校验声明名单引用后返回 <see cref="TimelinePublication"/>。若包含 <c>scripts[]</c>，将在当前线程同步完成编译、计划提取与引用校验。
    /// </summary>
    public EncounterTimelineLoadResult Load(
        string filePath,
        PackageSessionKey sessionKey,
        IReadOnlySet<string> mutationKeys,
        IReadOnlySet<string> commandNames,
        IReadOnlySet<string> hotkeyKeys,
        IReadOnlySet<string> actionKeys,
        IReadOnlySet<string> factNames,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs = null)
        => LoadCore(filePath, sessionKey, mutationKeys, commandNames, hotkeyKeys, actionKeys, factNames, commandSpecs, compileScripts: true);

    /// <summary>
    /// 仅加载并校验时间轴清单与配套副本轴；若包含 <c>scripts[]</c>，仅完成路径校验与源码读取并返回
    /// <see cref="EncounterTimelineLoadResult.PendingScriptCompile"/>，供宿主在后台线程异步编译并在完成后提取计划与挂载脚本。
    /// </summary>
    public EncounterTimelineLoadResult LoadWithoutScriptCompilation(
        string filePath,
        PackageSessionKey sessionKey,
        IReadOnlySet<string> mutationKeys,
        IReadOnlySet<string> commandNames,
        IReadOnlySet<string> hotkeyKeys,
        IReadOnlySet<string> actionKeys,
        IReadOnlySet<string> factNames,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs = null)
        => LoadCore(filePath, sessionKey, mutationKeys, commandNames, hotkeyKeys, actionKeys, factNames, commandSpecs, compileScripts: false);

    private EncounterTimelineLoadResult LoadCore(
        string filePath,
        PackageSessionKey sessionKey,
        IReadOnlySet<string> mutationKeys,
        IReadOnlySet<string> commandNames,
        IReadOnlySet<string> hotkeyKeys,
        IReadOnlySet<string> actionKeys,
        IReadOnlySet<string> factNames,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs,
        bool compileScripts)
    {
        string json;
        try { json = ReadTextBounded(filePath, MaxTimelineJsonBytes); }
        catch (Exception ex) { return new(EncounterTimelineLoadOutcome.InvalidJson, null, filePath, $"File read failed: {ex.Message}"); }

        JsonDocument document;
        try { document = JsonDocument.Parse(json); }
        catch (JsonException ex) { return new(EncounterTimelineLoadOutcome.InvalidJson, null, filePath, $"Schema error: {ex.Message}"); }

        TimelineSchedule? schedule = null;
        string[]? scriptPaths = null;
        string[]? encounterScriptPaths = null;
        string? encounterFilePath = null;
        string? encounterId = null;
        bool isEncounterOnly;

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return new(EncounterTimelineLoadOutcome.InvalidJson, null, filePath, "Schema error: top-level JSON must be an object.");

            var docKind = root.TryGetProperty("kind", out var kindEl) && kindEl.ValueKind == JsonValueKind.String
                ? kindEl.GetString()
                : null;

            isEncounterOnly = docKind == "encounter"
                || filePath.EndsWith(".encounter.json", StringComparison.OrdinalIgnoreCase)
                || (docKind is null && !root.TryGetProperty("acrId", out _) && root.TryGetProperty("schedule", out _));

            if (isEncounterOnly)
            {
                if (root.TryGetProperty("id", out var encIdEl) && encIdEl.ValueKind == JsonValueKind.String)
                    encounterId = encIdEl.GetString();
                else
                    encounterId = Path.GetFileNameWithoutExtension(filePath);

                try
                {
                    TimelineDocumentValidator.Validate(root, filePath, requireAcrId: false);
                    schedule = TimelineScheduleReader.Read(root.GetProperty("schedule"), filePath);
                    encounterFilePath = filePath;
                    encounterScriptPaths = ReadScriptPaths(root);
                }
                catch (Exception ex) when (IsShapeError(ex))
                {
                    return new(EncounterTimelineLoadOutcome.InvalidJson, null, filePath, $"Schema error: {ex.Message}", EncounterFilePath: filePath, IsEncounterOnly: true, EncounterId: encounterId);
                }
            }
            else
            {
                if (root.TryGetProperty("encounterId", out var encIdEl) && encIdEl.ValueKind == JsonValueKind.String)
                    encounterId = encIdEl.GetString();

                try
                {
                    TimelineDocumentValidator.Validate(root, filePath, requireAcrId: true);
                }
                catch (Exception ex) when (IsShapeError(ex))
                {
                    return new(EncounterTimelineLoadOutcome.InvalidJson, null, filePath, $"Schema error: {ex.Message}", EncounterId: encounterId);
                }

                encounterId ??= root.GetProperty("encounterId").GetString()!;
                if (!IsSafeEncounterId(encounterId))
                {
                    return new(EncounterTimelineLoadOutcome.InvalidJson, null, filePath, $"Schema error: invalid encounterId '{encounterId}'.", EncounterId: encounterId);
                }
                if (!TryResolveEncounterSchedule(
                        filePath,
                        encounterId,
                        out schedule,
                        out encounterFilePath,
                        out encounterScriptPaths,
                        out var encOutcome,
                        out var encDiagnostic))
                {
                    return new(encOutcome, null, filePath, encDiagnostic, EncounterFilePath: encounterFilePath, IsEncounterOnly: false, EncounterId: encounterId);
                }

                var actualHash = TimelineScheduleHash.Of(schedule!);
                var declaredHash = root.GetProperty("encounterHash").GetString();
                if (!string.Equals(declaredHash, actualHash, StringComparison.Ordinal))
                {
                    return new(
                        EncounterTimelineLoadOutcome.InvalidJson,
                        null,
                        filePath,
                        $"Encounter hash mismatch for '{encounterId}': expected '{declaredHash ?? "<missing>"}', actual '{actualHash}'.",
                        EncounterFilePath: encounterFilePath,
                        IsEncounterOnly: false,
                        EncounterId: encounterId);
                }

                scriptPaths = ReadScriptPaths(root);
            }
        }

        // 同目录 `responses/<文件名>.json` 存在且尚未附带 ResponsePayload 时贴回。
        if (schedule is { ResponsePayload: null } existingSchedule)
        {
            var responsePath = Path.Combine(
                Path.GetDirectoryName(filePath) ?? string.Empty,
                "responses",
                Path.GetFileNameWithoutExtension(filePath) + ".json");
            if (File.Exists(responsePath))
            {
                try
                {
                    schedule = TimelineResponseWindows.Bind(existingSchedule, ReadTextBounded(responsePath, MaxTimelineJsonBytes), responsePath);
                }
                catch (Exception ex) when (IsShapeError(ex))
                {
                    return new(EncounterTimelineLoadOutcome.InvalidJson, null, filePath, $"Response error: {ex.Message}", EncounterFilePath: encounterFilePath, IsEncounterOnly: isEncounterOnly, EncounterId: encounterId);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return new(EncounterTimelineLoadOutcome.InvalidJson, null, filePath, $"Response file read failed: {ex.Message}", EncounterFilePath: encounterFilePath, IsEncounterOnly: isEncounterOnly, EncounterId: encounterId);
                }
            }
        }

        var hasJobScripts = !isEncounterOnly && scriptPaths is { Length: > 0 };
        var hasEncounterScripts = encounterScriptPaths is { Length: > 0 };

        if (!hasJobScripts && !hasEncounterScripts)
        {
            return new(
                EncounterTimelineLoadOutcome.Loaded,
                new TimelinePublication(sessionKey, schedule, scriptPaths, EncounterScriptPaths: encounterScriptPaths),
                filePath,
                "Loaded.",
                EncounterFilePath: encounterFilePath,
                IsEncounterOnly: isEncounterOnly,
                EncounterId: encounterId);
        }

        TimelineScriptCompileRequest? encounterCompileRequest = null;
        if (hasEncounterScripts)
        {
            if (!TryPrepareScriptCompileRequest(
                    encounterFilePath!,
                    encounterScriptPaths!,
                    TimelineScriptKind.Encounter,
                    out encounterCompileRequest,
                    out var encScriptOutcome,
                    out var encScriptDiagnostic))
            {
                return new(encScriptOutcome, null, filePath, encScriptDiagnostic, EncounterFilePath: encounterFilePath, IsEncounterOnly: isEncounterOnly, EncounterId: encounterId);
            }
        }

        TimelineScriptCompileRequest? jobCompileRequest = null;
        if (hasJobScripts)
        {
            if (!TryPrepareScriptCompileRequest(
                    filePath,
                    scriptPaths!,
                    TimelineScriptKind.Job,
                    out jobCompileRequest,
                    out var scriptOutcome,
                    out var scriptDiagnostic))
            {
                return new(scriptOutcome, null, filePath, scriptDiagnostic, EncounterFilePath: encounterFilePath, IsEncounterOnly: isEncounterOnly, EncounterId: encounterId);
            }
        }

        if (!compileScripts)
        {
            var provisional = new TimelinePublication(
                sessionKey,
                schedule,
                scriptPaths,
                EncounterScriptPaths: encounterScriptPaths);
            return new(
                EncounterTimelineLoadOutcome.Loaded,
                provisional,
                filePath,
                "Loaded.",
                null,
                null,
                jobCompileRequest,
                null,
                null,
                encounterCompileRequest,
                encounterFilePath,
                isEncounterOnly,
                encounterId);
        }

        CompiledTimelineScript? compiledEncounterScript = null;
        TimelineCompiledEncounterPlan? encounterPlan = null;
        string? encounterInitFailure = null;
        if (encounterCompileRequest is not null)
        {
            var encOutcome = CompilePreparedScripts(encounterCompileRequest);
            EmitScriptWarnings(encOutcome.Warnings);
            if (encOutcome.FailureOutcome != EncounterTimelineLoadOutcome.None)
                return new(encOutcome.FailureOutcome, null, filePath, encOutcome.FailureDiagnostic, EncounterFilePath: encounterFilePath, IsEncounterOnly: isEncounterOnly, EncounterId: encounterId);

            if (encOutcome.ScriptInitFailureReason is not null)
            {
                encounterInitFailure = encOutcome.ScriptInitFailureReason;
            }
            else
            {
                compiledEncounterScript = encOutcome.CompiledScript!;
                var encExtraction = TimelineEncounterPlanExtractor.Extract(compiledEncounterScript, schedule);
                EmitPlanWarnings(encExtraction.Diagnostics);
                if (!encExtraction.Success || encExtraction.Plan is null)
                {
                    compiledEncounterScript.Dispose();
                    return new(
                        EncounterTimelineLoadOutcome.InvalidJson,
                        null,
                        filePath,
                        FormatPlanDiagnostics(encExtraction.Diagnostics),
                        EncounterFilePath: encounterFilePath,
                        IsEncounterOnly: isEncounterOnly,
                        EncounterId: encounterId);
                }

                encounterPlan = encExtraction.Plan;
            }
        }

        CompiledTimelineScript? compiledScript = null;
        TimelineCompiledJobPlan? jobPlan = null;
        string? jobInitFailure = null;
        if (jobCompileRequest is not null)
        {
            var compiledOutcome = CompilePreparedScripts(jobCompileRequest);
            EmitScriptWarnings(compiledOutcome.Warnings);
            if (compiledOutcome.FailureOutcome != EncounterTimelineLoadOutcome.None)
            {
                compiledEncounterScript?.Dispose();
                return new(compiledOutcome.FailureOutcome, null, filePath, compiledOutcome.FailureDiagnostic, EncounterFilePath: encounterFilePath, IsEncounterOnly: isEncounterOnly, EncounterId: encounterId);
            }

            if (compiledOutcome.ScriptInitFailureReason is not null)
            {
                jobInitFailure = compiledOutcome.ScriptInitFailureReason;
            }
            else
            {
                compiledScript = compiledOutcome.CompiledScript!;
                var extraction = TimelineScriptPlanExtractor.Extract(compiledScript, schedule);
                EmitPlanWarnings(extraction.Diagnostics);
                if (!extraction.Success || extraction.Plan is null)
                {
                    compiledScript.Dispose();
                    compiledEncounterScript?.Dispose();
                    return new(EncounterTimelineLoadOutcome.InvalidJson, null, filePath, FormatPlanDiagnostics(extraction.Diagnostics), EncounterFilePath: encounterFilePath, IsEncounterOnly: isEncounterOnly, EncounterId: encounterId);
                }

                if (!ValidateJobPlanReferences(
                        extraction.Plan,
                        mutationKeys,
                        commandNames,
                        commandSpecs,
                        hotkeyKeys,
                        actionKeys,
                        factNames,
                        out var refDiagnostic))
                {
                    compiledScript.Dispose();
                    compiledEncounterScript?.Dispose();
                    return new(EncounterTimelineLoadOutcome.InvalidReference, null, filePath, refDiagnostic, EncounterFilePath: encounterFilePath, IsEncounterOnly: isEncounterOnly, EncounterId: encounterId);
                }

                jobPlan = extraction.Plan;
            }
        }

        var mergedSchedule = schedule is not null && jobPlan is not null && jobPlan.ProjectedBurstWindows.Count > 0
            ? schedule.WithBurstWindows(jobPlan.ProjectedBurstWindows)
            : schedule;

        var publication = new TimelinePublication(
            sessionKey,
            mergedSchedule,
            scriptPaths,
            jobPlan,
            compiledScript,
            encounterScriptPaths,
            encounterPlan,
            compiledEncounterScript);
        return new(
            EncounterTimelineLoadOutcome.Loaded,
            publication,
            filePath,
            "Loaded.",
            compiledScript,
            jobInitFailure,
            null,
            compiledEncounterScript,
            encounterInitFailure,
            null,
            encounterFilePath,
            isEncounterOnly,
            encounterId);
    }

    private static string[]? ReadScriptPaths(JsonElement root)
    {
        if (!root.TryGetProperty("scripts", out var scriptsEl) || scriptsEl.ValueKind != JsonValueKind.Array)
            return null;

        var list = new List<string>(scriptsEl.GetArrayLength());
        foreach (var entry in scriptsEl.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.String
                && entry.GetString() is { } raw
                && TimelineDocumentValidator.TryValidateRelativeScriptPath(raw, out var normalized, out _))
            {
                list.Add(normalized);
            }
        }
        return list.ToArray();
    }

    private bool TryPrepareScriptCompileRequest(
        string timelineFilePath,
        string[] scriptPaths,
        TimelineScriptKind kind,
        out TimelineScriptCompileRequest? compileRequest,
        out EncounterTimelineLoadOutcome failureOutcome,
        out string failureDiagnostic)
    {
        compileRequest = null;
        failureOutcome = EncounterTimelineLoadOutcome.None;
        failureDiagnostic = string.Empty;

        var fullTimelinePath = Path.GetFullPath(timelineFilePath);
        var timelineDir = Path.GetDirectoryName(fullTimelinePath);
        if (string.IsNullOrEmpty(timelineDir))
        {
            failureOutcome = EncounterTimelineLoadOutcome.InvalidReference;
            failureDiagnostic = "Cannot resolve directory for timeline scripts.";
            return false;
        }

        var timelineDirWithSep = timelineDir.EndsWith(Path.DirectorySeparatorChar)
            ? timelineDir
            : timelineDir + Path.DirectorySeparatorChar;

        var sources = new List<TimelineScriptSource>(scriptPaths.Length);
        for (var i = 0; i < scriptPaths.Length; i++)
        {
            var relPath = scriptPaths[i];
            if (!TimelineDocumentValidator.TryValidateRelativeScriptPath(relPath, out var normalizedRel, out var reason))
            {
                failureOutcome = EncounterTimelineLoadOutcome.InvalidReference;
                failureDiagnostic = $"Invalid script path '{relPath}': {reason}.";
                return false;
            }

            var candidatePath = Path.GetFullPath(Path.Combine(timelineDir, normalizedRel));
            if (!IsPathWithinDirectory(candidatePath, timelineDirWithSep))
            {
                failureOutcome = EncounterTimelineLoadOutcome.InvalidReference;
                failureDiagnostic = $"Script path '{relPath}' escapes timeline directory.";
                return false;
            }

            if (!File.Exists(candidatePath))
            {
                failureOutcome = EncounterTimelineLoadOutcome.InvalidReference;
                failureDiagnostic = $"Referenced timeline script not found: '{normalizedRel}'.";
                return false;
            }

            if (EscapesDirectoryViaLink(candidatePath, timelineDirWithSep))
            {
                failureOutcome = EncounterTimelineLoadOutcome.InvalidReference;
                failureDiagnostic = $"Script path '{relPath}' escapes timeline directory via link.";
                return false;
            }

            try
            {
                var sourceText = ReadTextBounded(candidatePath, MaxTimelineScriptBytes);
                sources.Add(new TimelineScriptSource(normalizedRel, candidatePath, sourceText));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failureOutcome = EncounterTimelineLoadOutcome.InvalidJson;
                failureDiagnostic = $"Timeline script read failed '{normalizedRel}': {ex.Message}";
                return false;
            }
        }

        string cacheDir;
        if (TryLocateTimelinesRootAndTerritory(fullTimelinePath, out var timelinesRoot, out _, out _))
        {
            // 插件内置只读时间轴目录的脚本编译缓存写到用户可写 Timelines/.cache，保持插件安装目录只读。
            var cacheRoot = !string.IsNullOrWhiteSpace(_pathLayout?.BundledTimelinesDirectory)
                && !string.IsNullOrWhiteSpace(_pathLayout?.TimelinesDirectory)
                && string.Equals(
                    Path.TrimEndingDirectorySeparator(Path.GetFullPath(timelinesRoot)),
                    Path.TrimEndingDirectorySeparator(Path.GetFullPath(_pathLayout.BundledTimelinesDirectory)),
                    StringComparison.OrdinalIgnoreCase)
                ? _pathLayout.TimelinesDirectory
                : timelinesRoot;
            cacheDir = Path.Combine(cacheRoot, ".cache");
        }
        else
        {
            cacheDir = Path.Combine(timelineDir, ".cache");
        }

        var coreDir = ResolveCoreAssemblyDirectory();
        compileRequest = new TimelineScriptCompileRequest(timelineFilePath, sources, cacheDir, coreDir, kind);
        return true;
    }

    /// <summary>执行已准备好的时间轴脚本编译请求（纯 CPU/缓存 IO，可在后台线程调用）。</summary>
    internal static TimelineScriptCompileOutcome CompilePreparedScripts(
        TimelineScriptCompileRequest request,
        CancellationToken cancellationToken = default)
    {
        var compileResult = TimelineScriptCompiler.CompileOrLoadFromCache(
            request.Sources,
            request.CacheDirectory,
            request.Kind,
            request.CoreAssemblyDirectory,
            cancellationToken: cancellationToken);

        var warnings = new List<TimelineScriptDiagnostic>();
        for (var i = 0; i < compileResult.Diagnostics.Count; i++)
        {
            var d = compileResult.Diagnostics[i];
            if (d.Severity == TimelineScriptDiagnosticSeverity.Warning)
                warnings.Add(d);
        }

        if (!compileResult.Success || compileResult.Compiled is null)
        {
            var allInitFailures = compileResult.Diagnostics.Count > 0;
            for (var i = 0; i < compileResult.Diagnostics.Count; i++)
            {
                if (compileResult.Diagnostics[i].Severity == TimelineScriptDiagnosticSeverity.Error
                    && compileResult.Diagnostics[i].Code != "SCRIPT-INIT")
                {
                    allInitFailures = false;
                    break;
                }
            }

            if (allInitFailures)
            {
                return new(
                    null,
                    compileResult.Diagnostics[0].Message,
                    EncounterTimelineLoadOutcome.None,
                    string.Empty,
                    warnings);
            }

            return new(
                null,
                null,
                EncounterTimelineLoadOutcome.InvalidJson,
                FormatFirstErrorDiagnostics(compileResult.Diagnostics),
                warnings);
        }

        return new(
            compileResult.Compiled,
            null,
            EncounterTimelineLoadOutcome.None,
            string.Empty,
            warnings);
    }

    /// <summary>在框架线程统一输出脚本编译产生的告警诊断。</summary>
    internal static void EmitScriptWarnings(IReadOnlyList<TimelineScriptDiagnostic> warnings)
    {
        for (var i = 0; i < warnings.Count; i++)
            CoreLogger.Warning($"Timeline script warning: {warnings[i]}");
    }

    /// <summary>在框架线程输出计划提取阶段的非错误告警诊断。</summary>
    internal static void EmitPlanWarnings(IReadOnlyList<TimelinePlanDiagnostic> diagnostics)
    {
        for (var i = 0; i < diagnostics.Count; i++)
        {
            var d = diagnostics[i];
            if (d.Severity == TimelinePlanDiagnosticSeverity.Warning)
                CoreLogger.Warning($"Timeline plan warning [{d.Code}] {d.FilePath}:{d.StartLine}: {d.Message}");
        }
    }

    /// <summary>格式化计划提取阶段的错误诊断。</summary>
    internal static string FormatPlanDiagnostics(IReadOnlyList<TimelinePlanDiagnostic> diagnostics)
    {
        var messages = new List<string>(3);
        for (var i = 0; i < diagnostics.Count && messages.Count < 3; i++)
        {
            var d = diagnostics[i];
            if (d.Severity == TimelinePlanDiagnosticSeverity.Error)
                messages.Add($"[{d.Code}] {d.FilePath}:{d.StartLine} {d.Message}");
        }
        return messages.Count > 0
            ? $"Timeline plan extraction error: {string.Join(" | ", messages)}"
            : "Timeline plan extraction failed.";
    }

    /// <summary>
    /// 校验已提取的 <see cref="TimelineCompiledJobPlan"/> 中全部监听链直连与处理函数传递副作用引用，
    /// 确保命令名/参数规格、设置变更键、热键键、确认动作键与命名事实名全部命中 rotation 声明白名单。
    /// </summary>
    internal static bool ValidateJobPlanReferences(
        TimelineCompiledJobPlan plan,
        IReadOnlySet<string> mutationKeys,
        IReadOnlySet<string> commandNames,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs,
        IReadOnlySet<string> hotkeyKeys,
        IReadOnlySet<string> actionKeys,
        IReadOnlySet<string> factNames,
        out string diagnostic)
    {
        for (var i = 0; i < plan.Watches.Count; i++)
        {
            var watch = plan.Watches[i];

            switch (watch.ActionKind)
            {
                case TimelineWatchActionKind.Command:
                {
                    var cmdName = watch.CommandName ?? string.Empty;
                    if (!commandNames.Contains(cmdName))
                    {
                        diagnostic = $"Timeline watch references undeclared command '{cmdName}'.";
                        return false;
                    }

                    if (watch.ConfirmActionKey is not null
                        && FrameworkHostCommands.IsCommand(cmdName)
                        && !FrameworkHostCommands.ProducesActionAttempt(cmdName))
                    {
                        diagnostic = $"Timeline host command '{cmdName}' does not produce an action attempt and cannot use Confirm.";
                        return false;
                    }

                    if (commandSpecs is not null
                        && commandSpecs.TryGetValue(cmdName, out var spec)
                        && !ValidateWatchCommandArgs(cmdName, spec, watch.CommandArgs, out diagnostic))
                    {
                        return false;
                    }

                    if (watch.ConfirmActionKey is { } confirmKey && !actionKeys.Contains(confirmKey))
                    {
                        diagnostic = $"Timeline confirmation references undeclared action '{confirmKey}'.";
                        return false;
                    }
                    break;
                }

                case TimelineWatchActionKind.Mutation:
                {
                    var mutKey = watch.MutationKey ?? string.Empty;
                    if (!mutationKeys.Contains(mutKey))
                    {
                        diagnostic = $"Timeline watch references undeclared mutation '{mutKey}'.";
                        return false;
                    }
                    break;
                }

                case TimelineWatchActionKind.Hotkey:
                {
                    var hkKey = watch.HotkeyKey ?? string.Empty;
                    if (!hotkeyKeys.Contains(hkKey))
                    {
                        diagnostic = $"Timeline watch references undeclared hotkey '{hkKey}'.";
                        return false;
                    }
                    break;
                }
            }

            if (watch.HandlerEffects is { } effects)
            {
                for (var c = 0; c < effects.Commands.Count; c++)
                {
                    var cmd = effects.Commands[c];
                    if (!commandNames.Contains(cmd.CommandName))
                    {
                        diagnostic = $"Timeline script handler references undeclared command '{cmd.CommandName}'.";
                        return false;
                    }

                    if (commandSpecs is not null
                        && commandSpecs.TryGetValue(cmd.CommandName, out var spec)
                        && !ValidateExtractedCommandArgs(cmd.CommandName, spec, cmd.Args, out diagnostic))
                    {
                        return false;
                    }
                }

                for (var m = 0; m < effects.Mutations.Count; m++)
                {
                    var mutKey = effects.Mutations[m];
                    if (!mutationKeys.Contains(mutKey))
                    {
                        diagnostic = $"Timeline script handler references undeclared mutation '{mutKey}'.";
                        return false;
                    }
                }

                for (var h = 0; h < effects.Hotkeys.Count; h++)
                {
                    var hkKey = effects.Hotkeys[h];
                    if (!hotkeyKeys.Contains(hkKey))
                    {
                        diagnostic = $"Timeline script handler references undeclared hotkey '{hkKey}'.";
                        return false;
                    }
                }

                for (var f = 0; f < effects.FactsRead.Count; f++)
                {
                    var factName = effects.FactsRead[f];
                    if (!factNames.Contains(factName))
                    {
                        diagnostic = $"Timeline script handler references undeclared rotation fact '{factName}'.";
                        return false;
                    }
                }
            }
        }

        diagnostic = string.Empty;
        return true;
    }

    private static bool ValidateWatchCommandArgs(
        string commandName,
        CommandSpec spec,
        IReadOnlyList<TimelineCommandArg> args,
        out string diagnostic)
    {
        var parameters = spec.Parameters;
        if (parameters is null || parameters.Count == 0)
        {
            if (args.Count > 0)
            {
                diagnostic = $"Timeline command '{commandName}' does not accept arguments (got '{args[0].Name}').";
                return false;
            }
            diagnostic = string.Empty;
            return true;
        }

        var seen = new HashSet<string>(args.Count, StringComparer.Ordinal);
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (!seen.Add(arg.Name))
            {
                diagnostic = $"Timeline command '{commandName}' specifies duplicate argument '{arg.Name}'.";
                return false;
            }

            var param = FindParameter(parameters, arg.Name);
            if (param is null)
            {
                diagnostic = $"Timeline command '{commandName}' references undeclared argument '{arg.Name}'.";
                return false;
            }

            if (arg.Value.Kind != param.Kind)
            {
                diagnostic = $"Timeline command '{commandName}' argument '{arg.Name}' expected {param.Kind} but got {arg.Value.Kind}.";
                return false;
            }

            if (param.AllowedValues is { Count: > 0 } allowed && arg.Value.Kind == TimelineValueKind.Utf8String)
            {
                var text = arg.Value.Utf8String;
                if (text is null || !ContainsOrdinal(allowed, text))
                {
                    diagnostic = $"Timeline command '{commandName}' argument '{arg.Name}' value '{text}' is not in AllowedValues.";
                    return false;
                }
            }
        }

        for (var i = 0; i < parameters.Count; i++)
        {
            var p = parameters[i];
            if (p.Required && !seen.Contains(p.Name))
            {
                diagnostic = $"Timeline command '{commandName}' is missing required parameter '{p.Name}'.";
                return false;
            }
        }

        diagnostic = string.Empty;
        return true;
    }

    private static bool ValidateExtractedCommandArgs(
        string commandName,
        CommandSpec spec,
        IReadOnlyList<ExtractedCommandArg> args,
        out string diagnostic)
    {
        var parameters = spec.Parameters;
        if (parameters is null || parameters.Count == 0)
        {
            if (args.Count > 0)
            {
                diagnostic = $"Timeline script handler command '{commandName}' does not accept arguments (got '{args[0].Name}').";
                return false;
            }
            diagnostic = string.Empty;
            return true;
        }

        var seenNames = new HashSet<string>(args.Count, StringComparer.Ordinal);
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (!seenNames.Add(arg.Name))
            {
                diagnostic = $"Timeline script handler command '{commandName}' specifies duplicate argument '{arg.Name}'.";
                return false;
            }

            var param = FindParameter(parameters, arg.Name);
            if (param is null)
            {
                diagnostic = $"Timeline script handler command '{commandName}' references undeclared argument '{arg.Name}'.";
                return false;
            }

            if (arg.Kind is { } kind && kind != param.Kind)
            {
                diagnostic = $"Timeline script handler command '{commandName}' argument '{arg.Name}' expected {param.Kind} but got {kind}.";
                return false;
            }

            if (param.AllowedValues is { Count: > 0 } allowed
                && param.Kind == TimelineValueKind.Utf8String
                && arg.ConstantValueDisplay is { } text
                && !ContainsOrdinal(allowed, text))
            {
                diagnostic = $"Timeline script handler command '{commandName}' argument '{arg.Name}' value '{text}' is not in AllowedValues.";
                return false;
            }
        }

        for (var i = 0; i < parameters.Count; i++)
        {
            var p = parameters[i];
            if (p.Required && !seenNames.Contains(p.Name))
            {
                diagnostic = $"Timeline script handler command '{commandName}' is missing required parameter '{p.Name}'.";
                return false;
            }
        }

        diagnostic = string.Empty;
        return true;
    }

    private static CommandParameterSpec? FindParameter(IReadOnlyList<CommandParameterSpec> parameters, string name)
    {
        for (var i = 0; i < parameters.Count; i++)
        {
            if (string.Equals(parameters[i].Name, name, StringComparison.Ordinal))
                return parameters[i];
        }
        return null;
    }

    private static bool ContainsOrdinal(IReadOnlyList<string> list, string value)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i], value, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private string? ResolveCoreAssemblyDirectory()
    {
        if (_pathLayout is not null && !string.IsNullOrWhiteSpace(_pathLayout.CoreDirectory) && Directory.Exists(_pathLayout.CoreDirectory))
            return _pathLayout.CoreDirectory;

        if (!string.IsNullOrWhiteSpace(App.CoreDirectory) && Directory.Exists(App.CoreDirectory))
            return App.CoreDirectory;

        var pluginDir = _pluginInterface?.AssemblyLocation.Directory?.FullName;
        if (!string.IsNullOrWhiteSpace(pluginDir))
        {
            if (File.Exists(Path.Combine(pluginDir, "AEAssist4.dll")))
                return pluginDir;

            var legacyCoreDir = Path.Combine(pluginDir, "Core");
            if (File.Exists(Path.Combine(legacyCoreDir, "AEAssist4.dll")))
                return legacyCoreDir;

            return pluginDir;
        }

        var resolvedCorePath = CoreEntry.ResolveAssemblyFilePath(null, null);
        return resolvedCorePath is null ? AppContext.BaseDirectory : Path.GetDirectoryName(resolvedCorePath);
    }

    private static string FormatFirstErrorDiagnostics(IReadOnlyList<TimelineScriptDiagnostic> diagnostics)
    {
        var messages = new List<string>(3);
        for (var i = 0; i < diagnostics.Count && messages.Count < 3; i++)
        {
            if (diagnostics[i].Severity == TimelineScriptDiagnosticSeverity.Error)
                messages.Add(diagnostics[i].ToString());
        }
        return messages.Count > 0
            ? $"Timeline script compilation/security error: {string.Join(" | ", messages)}"
            : "Timeline script compilation failed.";
    }

    private bool TryResolveEncounterSchedule(
        string jobFilePath,
        string encounterId,
        out TimelineSchedule? schedule,
        out string? encounterFilePath,
        out string[]? encounterScriptPaths,
        out EncounterTimelineLoadOutcome outcome,
        out string diagnostic)
    {
        schedule = null;
        encounterFilePath = null;
        encounterScriptPaths = null;
        outcome = EncounterTimelineLoadOutcome.None;
        diagnostic = string.Empty;

        if (!TryLocateTimelinesRootAndTerritory(jobFilePath, out var timelinesRoot, out var territoryFolder, out var repositoryDirectory))
        {
            outcome = EncounterTimelineLoadOutcome.InvalidReference;
            diagnostic = $"Referenced encounter '{encounterId}' cannot be resolved outside a Timelines directory.";
            return false;
        }

        var fallbackRoot = ResolveFallbackTimelinesRoot(timelinesRoot);
        var encounterPath = FindEncounterFileInScopes(timelinesRoot, repositoryDirectory, territoryFolder, encounterId, fallbackRoot);
        if (encounterPath is null)
        {
            outcome = EncounterTimelineLoadOutcome.InvalidReference;
            diagnostic = $"Referenced encounter '{encounterId}' was not found under '{Path.Combine(repositoryDirectory, TimelineRepositoryLayout.EncountersFolderName)}' or the official baseline repository.";
            return false;
        }

        try
        {
            var encounterJson = ReadTextBounded(encounterPath, MaxTimelineJsonBytes);
            using var doc = JsonDocument.Parse(encounterJson);
            TimelineDocumentValidator.Validate(doc.RootElement, encounterPath, requireAcrId: false);
            schedule = TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), encounterPath);
            encounterFilePath = encounterPath;
            encounterScriptPaths = ReadScriptPaths(doc.RootElement);
            return true;
        }
        catch (Exception ex) when (IsShapeError(ex))
        {
            outcome = EncounterTimelineLoadOutcome.InvalidJson;
            diagnostic = $"Encounter '{encounterId}' schema error: {ex.Message}";
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            outcome = EncounterTimelineLoadOutcome.InvalidJson;
            diagnostic = $"Encounter '{encounterId}' read failed: {ex.Message}";
            return false;
        }
    }

    private string? ResolveFallbackTimelinesRoot(string timelinesRoot)
    {
        if (_pathLayout is null)
            return null;

        var normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(timelinesRoot));
        if (!string.IsNullOrWhiteSpace(_pathLayout.BundledTimelinesDirectory))
        {
            var bundled = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_pathLayout.BundledTimelinesDirectory));
            if (!string.Equals(normalized, bundled, StringComparison.OrdinalIgnoreCase))
                return bundled;
        }

        if (!string.IsNullOrWhiteSpace(_pathLayout.TimelinesDirectory))
        {
            var primary = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_pathLayout.TimelinesDirectory));
            if (!string.Equals(normalized, primary, StringComparison.OrdinalIgnoreCase))
                return primary;
        }

        return null;
    }

    private static string? FindEncounterFileInScopes(
        string timelinesRoot,
        string repositoryDirectory,
        string territoryFolder,
        string encounterId,
        string? fallbackTimelinesRoot = null,
        Dictionary<string, CachedEncounterIdentity>? encounterIdentityCache = null)
    {
        if (!IsSafeEncounterId(encounterId))
            return null;

        // 解析顺序：本仓库 → 同根官方 _baseline 仓库 → 同根旧式扁平布局 → 另一根目录（内置只读基线）的 _baseline 与扁平布局；
        // 每个仓库均先查指定区/default，再查分类子目录（savage/extreme/ultimate 等）。
        var searchDirectories = new List<string>(16);
        void AddSearch(string directory)
        {
            if (!searchDirectories.Contains(directory, PathComparer))
                searchDirectories.Add(directory);
        }

        void AddRepositorySearches(string repoDir)
        {
            var encountersRoot = Path.Combine(repoDir, TimelineRepositoryLayout.EncountersFolderName);
            AddSearch(Path.Combine(encountersRoot, territoryFolder));
            AddSearch(Path.Combine(encountersRoot, "default"));
            if (!Directory.Exists(encountersRoot))
                return;

            try
            {
                foreach (var subDir in Directory.EnumerateDirectories(encountersRoot))
                {
                    if (IsCategorySubdirectory(Path.GetFileName(subDir)))
                        AddSearch(subDir);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        AddRepositorySearches(repositoryDirectory);
        if (!string.Equals(repositoryDirectory, timelinesRoot, PathComparison))
        {
            AddRepositorySearches(Path.Combine(timelinesRoot, TimelineRepositoryLayout.BaselineRepositoryId));
            AddRepositorySearches(timelinesRoot);
        }

        if (!string.IsNullOrWhiteSpace(fallbackTimelinesRoot)
            && !string.Equals(fallbackTimelinesRoot, timelinesRoot, PathComparison))
        {
            AddRepositorySearches(Path.Combine(fallbackTimelinesRoot, TimelineRepositoryLayout.BaselineRepositoryId));
            AddRepositorySearches(fallbackTimelinesRoot);
        }

        foreach (var directory in searchDirectories)
        {
            var encounterPath = FindEncounterFile(directory, encounterId, encounterIdentityCache);
            if (encounterPath is not null)
                return encounterPath;
        }

        return null;
    }

    private static bool TryLocateTimelinesRootAndTerritory(
        string jobFilePath,
        out string timelinesRoot,
        out string territoryFolder,
        out string repositoryDirectory)
    {
        // 布局：<Timelines>/<repo>/jobs/{territory|category}/{acrId}/{name}.job.json；旧式扁平布局没有仓库层。
        var acrDir = Path.GetDirectoryName(Path.GetFullPath(jobFilePath));
        var territoryDir = acrDir is null ? null : Path.GetDirectoryName(acrDir);
        var jobsDir = territoryDir is null ? null : Path.GetDirectoryName(territoryDir);
        var scopeDir = jobsDir is null ? null : Path.GetDirectoryName(jobsDir);

        if (acrDir is not null
            && territoryDir is not null
            && jobsDir is not null
            && scopeDir is not null
            && string.Equals(Path.GetFileName(jobsDir), "jobs", StringComparison.OrdinalIgnoreCase))
        {
            territoryFolder = Path.GetFileName(territoryDir)!;
            if (string.Equals(Path.GetFileName(scopeDir), TimelinesFolderName, StringComparison.OrdinalIgnoreCase))
            {
                timelinesRoot = scopeDir;
                repositoryDirectory = scopeDir;
                return true;
            }

            var parent = Path.GetDirectoryName(scopeDir);
            if (parent is not null && string.Equals(Path.GetFileName(parent), TimelinesFolderName, StringComparison.OrdinalIgnoreCase))
            {
                timelinesRoot = parent;
                repositoryDirectory = scopeDir;
                return true;
            }
        }

        // 回退：向上查找名为 Timelines 的祖先目录，按旧式扁平布局处理。
        var cursor = acrDir;
        while (!string.IsNullOrEmpty(cursor))
        {
            if (string.Equals(Path.GetFileName(cursor), TimelinesFolderName, StringComparison.OrdinalIgnoreCase))
            {
                timelinesRoot = cursor;
                repositoryDirectory = cursor;
                territoryFolder = "default";
                return true;
            }
            cursor = Path.GetDirectoryName(cursor);
        }

        timelinesRoot = string.Empty;
        territoryFolder = string.Empty;
        repositoryDirectory = string.Empty;
        return false;
    }

    private static string? FindEncounterFile(
        string directory,
        string encounterId,
        Dictionary<string, CachedEncounterIdentity>? encounterIdentityCache = null)
    {
        if (!IsSafeEncounterId(encounterId) || !Directory.Exists(directory))
            return null;

        var dirFull = Path.GetFullPath(directory);
        var dirWithSep = dirFull.EndsWith(Path.DirectorySeparatorChar)
            ? dirFull
            : dirFull + Path.DirectorySeparatorChar;
        var direct = Path.GetFullPath(Path.Combine(dirFull, encounterId + ".encounter.json"));
        if (IsPathWithinDirectory(direct, dirWithSep)
            && File.Exists(direct)
            && !EscapesDirectoryViaLink(direct, dirWithSep))
        {
            return direct;
        }

        foreach (var file in Directory.EnumerateFiles(dirFull, "*.encounter.json"))
        {
            if (TryReadEncounterIdentityCached(file, encounterIdentityCache, out var id, out _, out _, out _, out _)
                && string.Equals(id, encounterId, StringComparison.Ordinal))
            {
                return file;
            }
        }

        return null;
    }

    private static bool IsSafeEncounterId(string? encounterId)
    {
        if (string.IsNullOrWhiteSpace(encounterId))
            return false;

        if (encounterId.Contains('\0', StringComparison.Ordinal)
            || encounterId.Contains('/', StringComparison.Ordinal)
            || encounterId.Contains('\\', StringComparison.Ordinal)
            || encounterId.Contains(':', StringComparison.Ordinal)
            || encounterId.Contains("..", StringComparison.Ordinal))
            return false;

        return encounterId.AsSpan().IndexOfAny(InvalidEncounterIdChars) < 0;
    }

    private static bool IsPathWithinDirectory(string candidateFullPath, string directoryWithSep)
        => candidateFullPath.StartsWith(directoryWithSep, PathComparison);

    private static bool EscapesDirectoryViaLink(string candidateFullPath, string directoryWithSep)
    {
        try
        {
            var info = new FileInfo(candidateFullPath);
            if (info.LinkTarget is null && (info.Attributes & FileAttributes.ReparsePoint) == 0)
                return false;

            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            if (target is null)
                return true;

            var resolved = Path.GetFullPath(target.FullName);
            return !IsPathWithinDirectory(resolved, directoryWithSep);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static string ReadTextBounded(string path, int maxBytes)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (stream.Length > maxBytes)
            throw new IOException($"File exceeds maximum allowed size of {maxBytes} bytes.");

        using var memory = new MemoryStream(stream.Length is > 0 and <= int.MaxValue ? (int)stream.Length : 0);
        var buffer = new byte[Math.Min(81920, maxBytes)];
        long total = 0;
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (total > maxBytes)
                throw new IOException($"File exceeds maximum allowed size of {maxBytes} bytes.");
            memory.Write(buffer, 0, read);
        }

        memory.Position = 0;
        using var reader = new StreamReader(memory, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static bool TryReadEncounterIdentityCached(
        string filePath,
        Dictionary<string, CachedEncounterIdentity>? cache,
        out string? encounterId,
        out uint? territoryId,
        out string? title,
        out IReadOnlyDictionary<string, string>? titleI18n,
        out string diagnostic)
    {
        if (cache is null)
            return TryReadEncounterIdentity(filePath, out encounterId, out territoryId, out title, out titleI18n, out diagnostic);

        var key = Path.GetFullPath(filePath);
        if (!cache.TryGetValue(key, out var entry))
        {
            var ok = TryReadEncounterIdentity(key, out var id, out var terr, out var t, out var tI18n, out var diag);
            entry = new CachedEncounterIdentity(ok, id, terr, t, tI18n, diag);
            cache[key] = entry;
        }

        encounterId = entry.EncounterId;
        territoryId = entry.TerritoryId;
        title = entry.Title;
        titleI18n = entry.TitleI18n;
        diagnostic = entry.Diagnostic;
        return entry.Ok;
    }

    private static bool TryReadIdentity(
        string filePath,
        out string acrId,
        out string? encounterId,
        out uint? territoryId,
        out string? title,
        out IReadOnlyDictionary<string, string>? titleI18n,
        out string diagnostic)
    {
        acrId = string.Empty;
        encounterId = null;
        territoryId = null;
        title = null;
        titleI18n = null;
        diagnostic = string.Empty;
        try
        {
            using var document = JsonDocument.Parse(ReadTextBounded(filePath, MaxTimelineJsonBytes));
            var root = document.RootElement;
            if (!root.TryGetProperty("schemaVersion", out var version) || version.ValueKind != JsonValueKind.Number)
            {
                diagnostic = "top-level schemaVersion is missing";
                return false;
            }
            if (version.GetInt32() != TimelineDocumentValidator.SupportedSchemaVersion)
            {
                diagnostic = $"unsupported schemaVersion (expected {TimelineDocumentValidator.SupportedSchemaVersion})";
                return false;
            }
            if (!root.TryGetProperty("acrId", out var identity) || identity.ValueKind != JsonValueKind.String)
            {
                diagnostic = "top-level acrId is missing or not a string";
                return false;
            }
            acrId = identity.GetString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(acrId))
            {
                diagnostic = "top-level acrId is blank";
                return false;
            }
            if (root.TryGetProperty("encounterId", out var encEl) && encEl.ValueKind == JsonValueKind.String)
                encounterId = encEl.GetString();
            if (root.TryGetProperty("territoryId", out var terrEl) && terrEl.ValueKind == JsonValueKind.Number && terrEl.TryGetUInt32(out var tid) && tid > 0)
                territoryId = tid;
            ReadOptionalTitleFields(root, out title, out titleI18n);
            return true;
        }
        catch (Exception ex) when (IsShapeError(ex)) { diagnostic = $"JSON parse failed: {ex.Message}"; return false; }
        catch (IOException ex) { diagnostic = $"file read failed: {ex.Message}"; return false; }
        catch (UnauthorizedAccessException ex) { diagnostic = $"file read failed: {ex.Message}"; return false; }
    }

    private static bool TryReadEncounterIdentity(
        string filePath,
        out string? encounterId,
        out uint? territoryId,
        out string? title,
        out IReadOnlyDictionary<string, string>? titleI18n,
        out string diagnostic)
    {
        encounterId = null;
        territoryId = null;
        title = null;
        titleI18n = null;
        diagnostic = string.Empty;
        try
        {
            using var document = JsonDocument.Parse(ReadTextBounded(filePath, MaxTimelineJsonBytes));
            var root = document.RootElement;
            if (!root.TryGetProperty("schemaVersion", out var version) || version.ValueKind != JsonValueKind.Number)
            {
                diagnostic = "top-level schemaVersion is missing";
                return false;
            }
            if (version.GetInt32() != TimelineDocumentValidator.SupportedSchemaVersion)
            {
                diagnostic = $"unsupported schemaVersion (expected {TimelineDocumentValidator.SupportedSchemaVersion})";
                return false;
            }
            if (root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String)
                encounterId = idEl.GetString();
            else
                encounterId = Path.GetFileNameWithoutExtension(filePath);
            if (root.TryGetProperty("territoryId", out var terrEl) && terrEl.ValueKind == JsonValueKind.Number && terrEl.TryGetUInt32(out var tid) && tid > 0)
                territoryId = tid;
            ReadOptionalTitleFields(root, out title, out titleI18n);
            return true;
        }
        catch (Exception ex) when (IsShapeError(ex)) { diagnostic = $"JSON parse failed: {ex.Message}"; return false; }
        catch (IOException ex) { diagnostic = $"file read failed: {ex.Message}"; return false; }
        catch (UnauthorizedAccessException ex) { diagnostic = $"file read failed: {ex.Message}"; return false; }
    }

    private static void ReadOptionalTitleFields(
        JsonElement root,
        out string? title,
        out IReadOnlyDictionary<string, string>? titleI18n)
    {
        title = null;
        titleI18n = null;
        if (root.ValueKind != JsonValueKind.Object)
            return;

        if (root.TryGetProperty("title", out var titleEl) && titleEl.ValueKind == JsonValueKind.String)
        {
            var text = titleEl.GetString();
            if (!string.IsNullOrWhiteSpace(text))
                title = text.Trim();
        }

        if (root.TryGetProperty("titleI18n", out var mapEl) && mapEl.ValueKind == JsonValueKind.Object)
        {
            Dictionary<string, string>? map = null;
            foreach (var entry in mapEl.EnumerateObject())
            {
                if (string.IsNullOrWhiteSpace(entry.Name) || entry.Value.ValueKind != JsonValueKind.String)
                    continue;
                var value = entry.Value.GetString();
                if (string.IsNullOrWhiteSpace(value))
                    continue;
                map ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                map[entry.Name.Trim()] = value.Trim();
            }

            if (map is { Count: > 0 })
                titleI18n = map;
        }
    }

    private static bool IsShapeError(Exception exception) => exception
        is JsonException or FormatException or ArgumentException or InvalidOperationException
        or KeyNotFoundException or OverflowException or NotSupportedException;

    private void WarnIdentityOnce(string filePath, string diagnostic)
    {
        if (_identityWarnings.Add(filePath))
        {
            CoreLogger.Warning($"Timeline '{Path.GetFileName(filePath)}' was skipped while listing candidates: {diagnostic} [{filePath}]");
            if (CombatLog.IsActive && filePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                var isEnc = filePath.EndsWith(".encounter.json", StringComparison.OrdinalIgnoreCase);
                CombatLog.Warning(
                    isEnc ? CombatLogCategory.Enc : CombatLogCategory.Job,
                    isEnc ? "enc.load" : "job.load",
                    nameof(EncounterTimelineLoader),
                    diagnostic,
                    CombatLog.Field("name", Path.GetFileNameWithoutExtension(filePath)),
                    CombatLog.Field("filePath", filePath),
                    CombatLog.Field("outcome", "Skipped"),
                    CombatLog.Field("diagnostic", diagnostic));
            }
        }
    }
}
