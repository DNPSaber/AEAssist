using System.Globalization;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ContentPacks;
using AEAssist4.Framework.Diagnostics;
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
/// 候选只来自官方内容包（<c>Packs/_official/duties/&lt;dutyKey&gt;/timeline/</c>）；<see cref="RepositoryId"/> 固定为兼容身份 <c>_baseline</c>。
/// </summary>
public sealed record TimelineCandidate(
    // 时间轴 JSON 的完整路径。
    string FilePath,
    // 该文件声明的适用 ACR（rotation id）。
    string AcrId,
    // 稳定选择键（文件名去扩展名，如 `m9s`）；官方包内 jobAxis 以 (encounterId, acrId) 唯一，故同名不冲突。
    string Name,
    // 来源身份（官方固定 `_baseline`，保留给测试/UI/状态兼容；不再有第三方仓库）。
    string RepositoryId = "_baseline",
    // 来源显示名（官方固定 "AEAssist4"，保留给状态/UI 兼容）。
    string RepositoryDisplayName = "AEAssist4",
    // 文档声明的默认标题（来自 `.job.json` 或关联的 `.encounter.json`）。
    string? Title = null,
    // 文档声明的多语言标题映射（`titleI18n`）。
    IReadOnlyDictionary<string, string>? TitleI18n = null,
    // 文档声明的副本 TerritoryId。
    uint? TerritoryId = null,
    // 来源显示名的多语言映射（保留给状态/UI 兼容；官方包不填充）。
    IReadOnlyDictionary<string, string>? RepositoryDisplayNameI18n = null,
    // 内容包来源标识（供多源歧义消解与调试）。
    string? SourceId = null,
    // 内容包 id（供多源歧义消解与调试）。
    string? PackId = null)
{
    /// <summary>按指定界面语言解析展示名（优先 <c>titleI18n</c> → <c>title</c> → <see cref="Name"/>；官方来源不加仓库后缀）。</summary>
    public string GetDisplayName(string? lang)
    {
        var resolved = TimelineLocale.Resolve(TitleI18n, Title, lang);
        return string.IsNullOrWhiteSpace(resolved) ? Name : resolved;
    }
}

/// <summary>
/// 从官方内容包加载时间轴（Pack v2，schema v4，bundle-only）：只读 <c>Packs/_official</c>（源码 <c>data/packs/_official</c>）：
/// <list type="bullet">
/// <item><c>duties/&lt;dutyKey&gt;/timeline/encounter.json</c>（encounterAxis 条目）</item>
/// <item><c>duties/&lt;dutyKey&gt;/timeline/jobs/&lt;acrId&gt;/&lt;dutyKey&gt;.job.json</c>（jobAxis 条目，含平铺阶段脚本 <c>P*.cs</c>，按 <c>encounterId</c> 关联副本轴并校验 <c>encounterHash</c>）</item>
/// </list>
/// 旧 <c>Timelines/</c> 根、第三方仓库与旧根回退均已退役，仅保留“旧根已退役”的明确语义：不扫描、不回退。
/// 读盘只发生在 rotation 或 territory 变化这些边界上，不在每帧热路径里。
/// </summary>
[Service]
public sealed class EncounterTimelineLoader
{
    // 官方候选的兼容来源身份（测试/UI/状态沿用 `_baseline`）。
    private const string OfficialRepositoryId = "_baseline";

    // 时间轴 JSON 与脚本源码读取上限，防止损坏或恶意的超大文件导致 OOM。
    private const int MaxTimelineJsonBytes = 8 * 1024 * 1024;
    private const int MaxTimelineScriptBytes = 4 * 1024 * 1024;
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;
    private static readonly System.Buffers.SearchValues<char> InvalidEncounterIdChars = System.Buffers.SearchValues.Create(Path.GetInvalidFileNameChars());

    private readonly string? _pluginAssemblyDirectory;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly IContentPackRuntime? _contentPackRuntime;

    /// <summary>最近一次候选发现或加载时官方内容包的校验失败摘要（无问题为 null），供 UI 状态呈现。</summary>
    public string? LastPackLoadDiagnostic { get; private set; }

    /// <summary>无参构造（供离线校验器与单元测试直接使用）。</summary>
    public EncounterTimelineLoader()
        : this(null, null, null)
    {
    }

    /// <summary>DI 构造（从插件接口、运行时路径布局与统一内容包运行时解析时间轴）。</summary>
    [ActivatorUtilitiesConstructor]
    public EncounterTimelineLoader(
        IDalamudPluginInterface? pluginInterface,
        RuntimePathLayout? pathLayout = null,
        IContentPackRuntime? contentPackRuntime = null)
    {
        // 在主线程构造期预先快照插件目录，确保后台预热线程绝不访问 Dalamud 接口对象。
        _pluginAssemblyDirectory = pluginInterface?.AssemblyLocation?.Directory?.FullName;
        _pathLayout = pathLayout;
        _contentPackRuntime = contentPackRuntime;
    }

    /// <summary>
    /// 列出属于该 rotation/场景的官方候选时间轴：只读取官方内容包 <c>Packs/_official</c> 的
    /// <c>duties/&lt;dutyKey&gt;/timeline/jobs/&lt;acrId&gt;/&lt;dutyKey&gt;.job.json</c>（全部为 bundle 条目）；候选只来自该官方包，不扫描任何旧目录。
    /// <paramref name="configDirectory"/> 可为 Packs 根、包目录或运行时根；缺省时使用注入的运行时布局。
    /// </summary>
    public IReadOnlyList<TimelineCandidate> FindCandidates(string configDirectory, uint territoryId, string rotationId)
        => FindCandidatesInTimelinesRoots(configDirectory, _pathLayout?.OfficialPackDirectory, territoryId, rotationId);

    /// <summary>以任意可解析到官方包的路径（Packs 根/包目录/包内子目录）列出官方候选时间轴。</summary>
    public IReadOnlyList<TimelineCandidate> FindCandidatesInTimelinesRoot(string timelinesRoot, uint territoryId, string rotationId)
        => FindCandidatesInTimelinesRoots(timelinesRoot, _pathLayout?.OfficialPackDirectory, territoryId, rotationId);

    /// <summary>
    /// 从官方内容包索引列出候选：按 <c>acrId</c> 与 <c>territoryId</c> 过滤 <c>jobAxis</c> 条目，
    /// 返回 bundle 内的 <c>duties/&lt;dutyKey&gt;/timeline/jobs/&lt;acrId&gt;/&lt;dutyKey&gt;.job.json</c> 绝对路径；
    /// 候选显示键为文件 stem、标题取自文件、来源身份 <c>_baseline</c>。
    /// 无对应职业轴时，未被覆盖的 <c>encounterAxis</c> 条目按 territory 作为独立副本轴候选返回（候选名取 <c>encounterId ?? dutyKey</c>）。
    /// 不再有旧 <c>Timelines/</c> 根、第三方仓库或旧根回退。
    /// </summary>
    public IReadOnlyList<TimelineCandidate> FindCandidatesInTimelinesRoots(
        string timelinesRoot,
        string? bundledTimelinesRoot,
        uint territoryId,
        string rotationId)
    {
        var result = FindCandidatesInTimelinesRoots(
            timelinesRoot,
            bundledTimelinesRoot,
            territoryId,
            rotationId,
            out var packLoadDiagnostic);
        LastPackLoadDiagnostic = packLoadDiagnostic;
        return result;
    }

    /// <summary>
    /// 纯只读候选发现重载（不修改实例诊断字段，可供进本预热后台线程安全并发调用）。
    /// </summary>
    internal IReadOnlyList<TimelineCandidate> FindCandidatesInTimelinesRoots(
        string timelinesRoot,
        string? bundledTimelinesRoot,
        uint territoryId,
        string rotationId,
        out string? packLoadDiagnostic)
    {
        packLoadDiagnostic = null;
        var candidates = new List<TimelineCandidate>();
        if (string.IsNullOrWhiteSpace(rotationId))
            return candidates;

        if (_contentPackRuntime is not null && ShouldUseRuntimeSnapshotForCandidates(timelinesRoot, bundledTimelinesRoot))
            return FindCandidatesFromRuntimeSnapshot(_contentPackRuntime.Current, territoryId, rotationId, out packLoadDiagnostic);

        string? packDirectory = null;
        if (ContentPackLocator.TryResolvePackDirectory(timelinesRoot, out var resolvedPack)
            || ContentPackLocator.TryResolvePackDirectory(bundledTimelinesRoot, out resolvedPack)
            || (_pathLayout is not null
                && File.Exists(Path.Combine(_pathLayout.OfficialPackDirectory, "pack.json"))
                && (resolvedPack = _pathLayout.OfficialPackDirectory) is not null))
            packDirectory = resolvedPack;
        if (packDirectory is null)
            return candidates;

        if (!ContentPackLocator.TryCreate(packDirectory, out var resolver))
            return candidates;

        packLoadDiagnostic = resolver.LoadIssues.Count > 0
            ? resolver.FormatLoadIssuesSummary()
            : null;
        var jobCandidates = new List<TimelineCandidate>();
        var coveredEncounters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in resolver.GetJobAxes(rotationId, territoryId))
        {
            if (string.IsNullOrWhiteSpace(entry.EncounterId)
                || !resolver.TryResolveJobAxis(entry.EncounterId, entry.AcrId!, out var resolution)
                || resolution.Kind != ContentPackResolutionKind.Pack
                || string.IsNullOrWhiteSpace(resolution.AbsolutePath))
                continue;

            var fileName = Path.GetFileName(resolution.AbsolutePath);
            var stem = fileName.EndsWith(".job.json", StringComparison.OrdinalIgnoreCase)
                ? fileName[..^".job.json".Length]
                : Path.GetFileNameWithoutExtension(fileName);
            TryReadPackJobMetadata(resolution.AbsolutePath, out var title, out var titleI18n);
            jobCandidates.Add(new TimelineCandidate(
                resolution.AbsolutePath,
                entry.AcrId!,
                stem,
                OfficialRepositoryId,
                Title: title,
                TitleI18n: titleI18n,
                TerritoryId: entry.TerritoryId ?? (territoryId != 0u ? territoryId : null)));
            coveredEncounters.Add(entry.EncounterId);
        }

        jobCandidates.Sort(static (left, right) =>
        {
            var byName = string.CompareOrdinal(left.Name, right.Name);
            return byName != 0 ? byName : string.CompareOrdinal(left.FilePath, right.FilePath);
        });
        candidates.AddRange(jobCandidates);

        // 独立副本轴（无对应职业轴）：按 territory 匹配 encounterAxis 条目；已被职业轴覆盖的 encounterId 不重复列出。
        var encounterCandidates = new List<TimelineCandidate>();
        foreach (var entry in resolver.GetEncounterAxes(territoryId))
        {
            var encounterId = entry.EncounterId ?? entry.Variant;
            if (string.IsNullOrWhiteSpace(encounterId) || coveredEncounters.Contains(encounterId))
                continue;
            if (!resolver.TryResolveEncounterAxis(encounterId, out var resolution)
                || resolution.Kind != ContentPackResolutionKind.Pack
                || string.IsNullOrWhiteSpace(resolution.AbsolutePath))
                continue;
            var candidateName = !string.IsNullOrWhiteSpace(entry.EncounterId)
                ? entry.EncounterId
                : entry.DutyKey;
            TryReadPackJobMetadata(resolution.AbsolutePath, out var title, out var titleI18n);
            encounterCandidates.Add(new TimelineCandidate(
                resolution.AbsolutePath,
                rotationId,
                candidateName,
                OfficialRepositoryId,
                Title: title,
                TitleI18n: titleI18n,
                TerritoryId: entry.TerritoryId ?? (territoryId != 0u ? territoryId : null)));
        }
        encounterCandidates.Sort(static (left, right) =>
        {
            var byName = string.CompareOrdinal(left.Name, right.Name);
            return byName != 0 ? byName : string.CompareOrdinal(left.FilePath, right.FilePath);
        });
        candidates.AddRange(encounterCandidates);
        return candidates
            .OrderBy(c => c.Name, StringComparer.Ordinal)
            .ThenBy(c => c.FilePath, StringComparer.Ordinal)
            .ToList();
    }

    private bool ShouldUseRuntimeSnapshotForCandidates(string timelinesRoot, string? bundledTimelinesRoot)
    {
        if (string.IsNullOrWhiteSpace(timelinesRoot))
            return true;

        // 调用方显式传入隔离临时包目录（自带 pack.json）时允许按该目录独立查询。
        if (ContentPackLocator.TryResolvePackDirectory(timelinesRoot, out var explicitPack))
        {
            if (_pathLayout is not null
                && (PathsMatch(explicitPack, _pathLayout.OfficialPackDirectory)
                    || PathsMatch(explicitPack, _pathLayout.PacksDirectory)))
            {
                return true;
            }

            if (_contentPackRuntime?.Current.OfficialPackDirectory is { } officialDir
                && PathsMatch(explicitPack, officialDir))
            {
                return true;
            }

            return false;
        }

        return bundledTimelinesRoot is not null || _pathLayout is not null;
    }

    private static IReadOnlyList<TimelineCandidate> FindCandidatesFromRuntimeSnapshot(
        ContentPackRuntimeSnapshot snapshot,
        uint territoryId,
        string rotationId,
        out string? packLoadDiagnostic)
    {
        packLoadDiagnostic = snapshot.LoadIssues.Count > 0
            ? snapshot.FormatLoadIssuesSummary()
            : null;

        var candidates = new List<TimelineCandidate>();
        var coveredEncounters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. 叠加层职业轴（已授权受管包 / Active 本地稿 / 临时回放）
        foreach (var entry in snapshot.JobAxisEntries)
        {
            if (!string.Equals(entry.AcrId, rotationId, StringComparison.OrdinalIgnoreCase))
                continue;
            if (territoryId != 0u && entry.TerritoryId is not (null or 0u) && entry.TerritoryId != territoryId)
                continue;
            if (string.IsNullOrWhiteSpace(entry.EncounterId) || string.IsNullOrWhiteSpace(entry.AbsolutePath))
                continue;

            var fileName = Path.GetFileName(entry.AbsolutePath);
            var stem = fileName.EndsWith(".job.json", StringComparison.OrdinalIgnoreCase)
                ? fileName[..^".job.json".Length]
                : Path.GetFileNameWithoutExtension(fileName);
            TryReadPackJobMetadata(entry.AbsolutePath, out var title, out var titleI18n);
            candidates.Add(new TimelineCandidate(
                entry.AbsolutePath,
                entry.AcrId!,
                stem,
                entry.IsOfficial ? OfficialRepositoryId : entry.SourceId,
                entry.IsOfficial ? "AEAssist4" : entry.SourceId,
                Title: title,
                TitleI18n: titleI18n,
                TerritoryId: entry.TerritoryId ?? (territoryId != 0u ? territoryId : null),
                SourceId: entry.SourceId,
                PackId: entry.PackId));
            coveredEncounters.Add(entry.EncounterId);
        }

        // 2. 官方包 Pack v2 惰性职业轴（仅加载匹配 rotationId + territoryId 的分片）
        if (snapshot.OfficialResolver is { } officialResolver)
        {
            foreach (var entry in officialResolver.GetJobAxes(rotationId, territoryId))
            {
                if (string.IsNullOrWhiteSpace(entry.EncounterId))
                    continue;
                if (coveredEncounters.Contains(entry.EncounterId))
                    continue;
                if (!officialResolver.TryResolveJobAxis(entry.EncounterId, entry.AcrId!, OfficialPackTrustAnchor.OfficialPackId, out var resolution)
                    || resolution.Kind != ContentPackResolutionKind.Pack
                    || string.IsNullOrWhiteSpace(resolution.AbsolutePath))
                {
                    continue;
                }

                var fileName = Path.GetFileName(resolution.AbsolutePath);
                var stem = fileName.EndsWith(".job.json", StringComparison.OrdinalIgnoreCase)
                    ? fileName[..^".job.json".Length]
                    : Path.GetFileNameWithoutExtension(fileName);
                TryReadPackJobMetadata(resolution.AbsolutePath, out var title, out var titleI18n);
                candidates.Add(new TimelineCandidate(
                    resolution.AbsolutePath,
                    entry.AcrId!,
                    stem,
                    OfficialRepositoryId,
                    "AEAssist4",
                    Title: title,
                    TitleI18n: titleI18n,
                    TerritoryId: entry.TerritoryId ?? (territoryId != 0u ? territoryId : null),
                    SourceId: OfficialPackTrustAnchor.OfficialPackId,
                    PackId: OfficialPackTrustAnchor.OfficialPackId));
                coveredEncounters.Add(entry.EncounterId);
            }
        }

        // 3. 叠加层独立副本轴
        foreach (var entry in snapshot.EncounterAxisEntries)
        {
            if (territoryId != 0u && entry.TerritoryId is not (null or 0u) && entry.TerritoryId != territoryId)
                continue;
            var encounterId = entry.EncounterId ?? entry.Variant;
            if (string.IsNullOrWhiteSpace(encounterId) || coveredEncounters.Contains(encounterId))
                continue;
            if (string.IsNullOrWhiteSpace(entry.AbsolutePath))
                continue;

            var fileName = Path.GetFileName(entry.AbsolutePath);
            var stem = fileName.EndsWith(".encounter.json", StringComparison.OrdinalIgnoreCase)
                ? fileName[..^".encounter.json".Length]
                : Path.GetFileNameWithoutExtension(fileName);
            TryReadPackJobMetadata(entry.AbsolutePath, out var title, out var titleI18n);
            candidates.Add(new TimelineCandidate(
                entry.AbsolutePath,
                rotationId,
                stem,
                entry.IsOfficial ? OfficialRepositoryId : entry.SourceId,
                entry.IsOfficial ? "AEAssist4" : entry.SourceId,
                Title: title,
                TitleI18n: titleI18n,
                TerritoryId: entry.TerritoryId ?? (territoryId != 0u ? territoryId : null),
                SourceId: entry.SourceId,
                PackId: entry.PackId));
            coveredEncounters.Add(encounterId);
        }

        // 4. 官方包 Pack v2 惰性独立副本轴
        if (snapshot.OfficialResolver is { } officialEncResolver)
        {
            foreach (var entry in officialEncResolver.GetEncounterAxes(territoryId))
            {
                var encounterId = entry.EncounterId ?? entry.Variant;
                if (string.IsNullOrWhiteSpace(encounterId) || coveredEncounters.Contains(encounterId))
                    continue;
                if (!officialEncResolver.TryResolveEncounterAxis(encounterId, OfficialPackTrustAnchor.OfficialPackId, out var resolution)
                    || resolution.Kind != ContentPackResolutionKind.Pack
                    || string.IsNullOrWhiteSpace(resolution.AbsolutePath))
                {
                    continue;
                }

                var candidateName = !string.IsNullOrWhiteSpace(entry.EncounterId)
                    ? entry.EncounterId
                    : entry.DutyKey;
                TryReadPackJobMetadata(resolution.AbsolutePath, out var title, out var titleI18n);
                candidates.Add(new TimelineCandidate(
                    resolution.AbsolutePath,
                    rotationId,
                    candidateName,
                    OfficialRepositoryId,
                    "AEAssist4",
                    Title: title,
                    TitleI18n: titleI18n,
                    TerritoryId: entry.TerritoryId ?? (territoryId != 0u ? territoryId : null),
                    SourceId: OfficialPackTrustAnchor.OfficialPackId,
                    PackId: OfficialPackTrustAnchor.OfficialPackId));
            }
        }

        return candidates
            .OrderBy(c => c.Name, StringComparer.Ordinal)
            .ThenBy(c => c.SourceId ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.FilePath, StringComparer.Ordinal)
            .ToList();
    }

    private static bool PathsMatch(string left, string right)
        => string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
            PathComparison);

    private bool TryFindRuntimeEntryByFilePath(string filePath, out ResolvedPackEntry? entry)
    {
        entry = null;
        if (_contentPackRuntime is null || string.IsNullOrWhiteSpace(filePath))
            return false;

        var full = Path.GetFullPath(filePath);
        var entries = _contentPackRuntime.Current.AllEntries;
        for (var i = 0; i < entries.Count; i++)
        {
            if (string.Equals(Path.GetFullPath(entries[i].AbsolutePath), full, PathComparison))
            {
                entry = entries[i];
                return true;
            }
        }

        return false;
    }

    private static void TryReadPackJobMetadata(string filePath, out string? title, out IReadOnlyDictionary<string, string>? titleI18n)
    {
        title = null;
        titleI18n = null;
        try
        {
            using var document = JsonDocument.Parse(ReadTextBounded(filePath, MaxTimelineJsonBytes));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return;
            if (root.TryGetProperty("title", out var titleElement) && titleElement.ValueKind == JsonValueKind.String)
                title = titleElement.GetString();
            if (root.TryGetProperty("titleI18n", out var i18nElement) && i18nElement.ValueKind == JsonValueKind.Object)
            {
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var property in i18nElement.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(property.Value.GetString()))
                        map[property.Name] = property.Value.GetString()!;
                }

                if (map.Count > 0)
                    titleI18n = map;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            BoundaryDiagnostics.Record(ex);
            // 元数据读取失败不阻断候选发现；标题回退文件名。
        }
    }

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
        => LoadCore(filePath, sessionKey, mutationKeys, commandNames, hotkeyKeys, actionKeys, factNames, commandSpecs, compileScripts: true, updateLastPackDiagnostic: true, out _);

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
        => LoadCore(filePath, sessionKey, mutationKeys, commandNames, hotkeyKeys, actionKeys, factNames, commandSpecs, compileScripts: false, updateLastPackDiagnostic: true, out _);

    /// <summary>
    /// 纯只读无脚本编译加载重载（不修改实例诊断字段，可供后台进本预热线程安全调用）。
    /// </summary>
    internal EncounterTimelineLoadResult LoadWithoutScriptCompilationPure(
        string filePath,
        PackageSessionKey sessionKey,
        IReadOnlySet<string> mutationKeys,
        IReadOnlySet<string> commandNames,
        IReadOnlySet<string> hotkeyKeys,
        IReadOnlySet<string> actionKeys,
        IReadOnlySet<string> factNames,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs,
        out string? packLoadDiagnostic)
        => LoadCore(filePath, sessionKey, mutationKeys, commandNames, hotkeyKeys, actionKeys, factNames, commandSpecs, compileScripts: false, updateLastPackDiagnostic: false, out packLoadDiagnostic);

    /// <summary>
    /// 把副本轴哈希与可选 forecast 伴随的内容版本混合为稳定的预报内容版本（> 0）；
    /// 轴或伴随内容变化时版本随之变化，用于预报投影缓存失效；不改变 <c>TimelineScheduleHash</c> 与加载结果。
    /// </summary>
    private static long MixForecastRevision(TimelineSchedule schedule, EncounterForecastAnnotation? annotation)
    {
        const ulong offsetBasis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        var hash = offsetBasis;
        foreach (var ch in TimelineScheduleHash.Of(schedule))
        {
            hash ^= ch;
            hash *= prime;
        }

        hash ^= (ulong)(annotation?.ContentRevision ?? 0L);
        hash *= prime;
        return (long)(hash & 0x7FFFFFFFFFFFFFFFUL) | 1L;
    }

    private EncounterTimelineLoadResult LoadCore(
        string filePath,
        PackageSessionKey sessionKey,
        IReadOnlySet<string> mutationKeys,
        IReadOnlySet<string> commandNames,
        IReadOnlySet<string> hotkeyKeys,
        IReadOnlySet<string> actionKeys,
        IReadOnlySet<string> factNames,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs,
        bool compileScripts,
        bool updateLastPackDiagnostic,
        out string? packLoadDiagnostic)
    {
        packLoadDiagnostic = null;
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
        string? resolvedEncounterDutyKey = null;
        ContentPackResolver? packResolver = null;
        TryFindRuntimeEntryByFilePath(filePath, out var runtimeAxisEntry);
        var isNonOfficialRuntimeAxis = runtimeAxisEntry is { IsOfficial: false };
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
                || string.Equals(Path.GetFileName(filePath), "encounter.json", StringComparison.OrdinalIgnoreCase)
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
                        updateLastPackDiagnostic,
                        out schedule,
                        out encounterFilePath,
                        out encounterScriptPaths,
                        out packResolver,
                        out resolvedEncounterDutyKey,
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

        // 同目录 `responses/<文件名>.json` 存在且尚未附带 ResponsePayload 时贴回（仅官方或非受管直读路径；非官方包禁裸盘回退）。
        if (!isNonOfficialRuntimeAxis && schedule is { ResponsePayload: null } existingSchedule)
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

        // 可选同目录同名 `<slug>.forecast.json`：只读加载并绑定当前副本轴；错误/失配/歧义整份隔离，
        // 不进入 TimelineScheduleHash，也不影响 v4 轴与脚本装载结果。
        EncounterForecastAnnotation? forecastAnnotation = null;
        string? forecastSourcePath = null;
        string? forecastIsolationReason = null;
        long forecastContentRevision = 0;
        if (schedule is not null)
        {
            forecastContentRevision = MixForecastRevision(schedule, annotation: null);
            if (encounterFilePath is not null && !string.IsNullOrEmpty(encounterId))
            {
                if (packResolver is null
                    && Path.GetDirectoryName(encounterFilePath) is { Length: > 0 } encounterDir
                    && ContentPackLocator.TryCreate(encounterDir, out var encounterPackResolver))
                {
                    packResolver = encounterPackResolver;
                    packLoadDiagnostic = encounterPackResolver.LoadIssues.Count > 0
                        ? encounterPackResolver.FormatLoadIssuesSummary()
                        : null;
                    if (updateLastPackDiagnostic)
                        LastPackLoadDiagnostic = packLoadDiagnostic;
                }

                var canonicalDutyKey = ResolveCanonicalDutyKey(packResolver, encounterId, resolvedEncounterDutyKey);
                IReadOnlyList<string>? forecastManifestCandidates = null;
                if (packResolver is not null
                    && packResolver.TryResolve(canonicalDutyKey, ContentPackRoles.Forecast, encounterId, out var packForecast)
                    && packForecast.Kind == ContentPackResolutionKind.Pack
                    && !string.IsNullOrWhiteSpace(packForecast.AbsolutePath))
                {
                    forecastManifestCandidates = [packForecast.AbsolutePath];
                }

                EncounterForecastAttachResult forecastResult;
                if (isNonOfficialRuntimeAxis)
                {
                    if (_contentPackRuntime is not null
                        && _contentPackRuntime.TryResolve(canonicalDutyKey, ContentPackRoles.Forecast, variant: encounterId, sourceId: runtimeAxisEntry!.SourceId, out var forecastEntry, out _)
                        && forecastEntry is not null
                        && !string.IsNullOrWhiteSpace(forecastEntry.AbsolutePath))
                    {
                        forecastResult = new EncounterForecastLoader().BindCandidates(
                            [forecastEntry.AbsolutePath],
                            schedule,
                            encounterId,
                            canonicalDutyKey);
                    }
                    else
                    {
                        forecastResult = EncounterForecastAttachResult.Missing;
                    }
                }
                else
                {
                    forecastResult = new EncounterForecastLoader().LoadCompanion(
                        encounterFilePath,
                        schedule,
                        encounterId,
                        expectedDutyKey: canonicalDutyKey,
                        manifestCandidates: forecastManifestCandidates);
                }
                forecastAnnotation = forecastResult.Annotation;
                forecastSourcePath = forecastResult.SourcePath;
                forecastIsolationReason = forecastResult.IsolationReason;
                forecastContentRevision = MixForecastRevision(schedule, forecastAnnotation);
                if (forecastResult.Isolated)
                    CoreLogger.Warning($"Timeline forecast annotation isolated: {forecastResult.IsolationReason}");
            }
        }

        var hasJobScripts = !isEncounterOnly && scriptPaths is { Length: > 0 };
        var hasEncounterScripts = encounterScriptPaths is { Length: > 0 };

        if (!hasJobScripts && !hasEncounterScripts)
        {
            return new(
                EncounterTimelineLoadOutcome.Loaded,
                new TimelinePublication(
                    sessionKey,
                    schedule,
                    scriptPaths,
                    EncounterScriptPaths: encounterScriptPaths,
                    ForecastAnnotation: forecastAnnotation,
                    ForecastSourcePath: forecastSourcePath,
                    ForecastIsolationReason: forecastIsolationReason,
                    ForecastContentRevision: forecastContentRevision),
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
                    packResolver,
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
                    packResolver,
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
                EncounterScriptPaths: encounterScriptPaths,
                ForecastAnnotation: forecastAnnotation,
                ForecastSourcePath: forecastSourcePath,
                ForecastIsolationReason: forecastIsolationReason,
                ForecastContentRevision: forecastContentRevision);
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
            compiledEncounterScript,
            forecastAnnotation,
            forecastSourcePath,
            forecastIsolationReason,
            forecastContentRevision);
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
        ContentPackResolver? packResolver,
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

        if (kind == TimelineScriptKind.Job && packResolver is null)
            ContentPackLocator.TryCreate(timelineDir, out packResolver);

        var sources = new List<TimelineScriptSource>(scriptPaths.Length);
        TryFindRuntimeEntryByFilePath(fullTimelinePath, out var runtimeAxisEntry);
        var isNonOfficialRuntimeAxis = runtimeAxisEntry is { IsOfficial: false };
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

            // Pack v2 + B6 授权隔离：非官方受管/草稿条目的职业阶段脚本必须显式授权 jobAxisScripts 且经内容包索引与哈希复核，绝不回退裸盘。
            var effectivePath = candidatePath;
            string? packScriptPath = null;
            string? packScriptFailure = null;
            var packResolved = false;
            if (isNonOfficialRuntimeAxis)
            {
                if (kind == TimelineScriptKind.Job && !runtimeAxisEntry!.AllowJobAxisScripts)
                {
                    failureOutcome = EncounterTimelineLoadOutcome.InvalidReference;
                    failureDiagnostic = $"Job axis script '{normalizedRel}' requires explicit '{ContentPackAuthorizationScopes.JobAxisScripts}' authorization for content pack '{runtimeAxisEntry!.PackId}'.";
                    return false;
                }

                if (runtimeAxisEntry!.OriginKind == ContentPackOriginKind.ReplayOverride)
                {
                    // 会话临时回放覆写位于隔离临时目录：仍执行相对路径与符号链接防逃逸检查。
                    if (kind == TimelineScriptKind.Job)
                    {
                        if (!File.Exists(candidatePath) || EscapesDirectoryViaLink(candidatePath, timelineDirWithSep))
                        {
                            failureOutcome = EncounterTimelineLoadOutcome.InvalidReference;
                            failureDiagnostic = $"Replay override script '{normalizedRel}' missing or escapes directory.";
                            return false;
                        }
                        effectivePath = candidatePath;
                        packResolved = true;
                    }
                    else
                    {
                        if (_contentPackRuntime is null
                            || !TryResolveRuntimeEncounterScriptPath(_contentPackRuntime.Current, runtimeAxisEntry, normalizedRel, out packScriptPath)
                            || string.IsNullOrWhiteSpace(packScriptPath))
                        {
                            failureOutcome = EncounterTimelineLoadOutcome.InvalidReference;
                            failureDiagnostic = $"Referenced replay encounter script '{normalizedRel}' is not staged.";
                            return false;
                        }
                        effectivePath = packScriptPath!;
                        packResolved = true;
                    }
                }
                else
                {
                    var ok = kind == TimelineScriptKind.Job
                        ? TryResolveRuntimeFoldedJobScriptPath(runtimeAxisEntry, normalizedRel, out packScriptPath, out packScriptFailure)
                        : (_contentPackRuntime is not null
                           && TryResolveRuntimeEncounterScriptPath(_contentPackRuntime.Current, runtimeAxisEntry, normalizedRel, out packScriptPath));
                    if (!ok || string.IsNullOrWhiteSpace(packScriptPath))
                    {
                        failureOutcome = EncounterTimelineLoadOutcome.InvalidReference;
                        failureDiagnostic = packScriptFailure is not null
                            ? $"Pack integrity check failed for timeline script '{normalizedRel}': {packScriptFailure}."
                            : $"Referenced timeline script '{normalizedRel}' is not authorized in content pack '{runtimeAxisEntry.PackId}'.";
                        return false;
                    }
                    effectivePath = packScriptPath!;
                    packResolved = true;
                }
            }
            else
            {
                packResolved = kind == TimelineScriptKind.Job
                    && packResolver is not null
                    && TryResolvePackJobScriptPath(packResolver, timelineFilePath, normalizedRel, out packScriptPath, out packScriptFailure)
                    && !string.IsNullOrWhiteSpace(packScriptPath);
                if (!packResolved && packScriptFailure is not null)
                {
                    failureOutcome = EncounterTimelineLoadOutcome.InvalidReference;
                    failureDiagnostic = $"Pack integrity check failed for timeline script '{normalizedRel}': {packScriptFailure}.";
                    return false;
                }
                if (packResolved)
                    effectivePath = packScriptPath!;
            }

            if (!packResolved && !File.Exists(candidatePath))
            {
                failureOutcome = EncounterTimelineLoadOutcome.InvalidReference;
                failureDiagnostic = $"Referenced timeline script not found: '{normalizedRel}'.";
                return false;
            }

            if (!packResolved && EscapesDirectoryViaLink(candidatePath, timelineDirWithSep))
            {
                failureOutcome = EncounterTimelineLoadOutcome.InvalidReference;
                failureDiagnostic = $"Script path '{relPath}' escapes timeline directory via link.";
                return false;
            }

            try
            {
                var sourceText = ReadTextBounded(effectivePath, MaxTimelineScriptBytes);
                sources.Add(new TimelineScriptSource(normalizedRel, effectivePath, sourceText));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failureOutcome = EncounterTimelineLoadOutcome.InvalidJson;
                failureDiagnostic = $"Timeline script read failed '{normalizedRel}': {ex.Message}";
                return false;
            }
        }

        string cacheDir;
        if (TryLocatePackRootFromJobPath(fullTimelinePath, out var packRoot, out _))
        {
            // jobAxis 位于只读包根（Packs/_official/duties/<dutyKey>/timeline/jobs/...）；编译缓存写用户可写 Packs 根下 .cache
            // （无 RuntimePathLayout 的临时/解压运行根写包根下 .cache）。
            var cacheRoot = !string.IsNullOrWhiteSpace(_pathLayout?.PacksDirectory)
                ? _pathLayout.PacksDirectory
                : packRoot;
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

    /// <summary>按 job JSON 内平铺相对路径（如 <c>P01_P1.cs</c>）在官方内容包折叠 <c>jobAxis.files[]</c> 中定位并复核 SHA-256。</summary>
    private static bool TryResolveRuntimeFoldedJobScriptPath(
        ResolvedPackEntry axisEntry,
        string normalizedRel,
        out string? resolvedPath,
        out string? integrityFailure)
    {
        resolvedPath = null;
        integrityFailure = null;
        if (string.IsNullOrWhiteSpace(axisEntry.PackDirectory))
            return false;

        var normRel = normalizedRel.Replace('\\', '/');
        var axisDir = Path.GetDirectoryName(axisEntry.RelativePath.Replace('\\', '/'))?.Replace('\\', '/') ?? string.Empty;
        var expectedBundleRel = string.IsNullOrEmpty(axisDir) ? normRel : $"{axisDir}/{normRel}";

        for (var i = 0; i < axisEntry.Files.Count; i++)
        {
            var f = axisEntry.Files[i];
            var candidateRel = f.Path.Replace('\\', '/');
            if (!string.Equals(candidateRel, expectedBundleRel, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!ContentPackPathPolicy.TryResolveWithinRoot(axisEntry.PackDirectory, candidateRel, out var fullPath, out var pathCode, out _))
            {
                integrityFailure = pathCode;
                return false;
            }

            if (!File.Exists(fullPath))
            {
                integrityFailure = "FILE_NOT_FOUND";
                return false;
            }

            if (!string.IsNullOrEmpty(f.Sha256)
                && !string.Equals(ContentPackPathPolicy.Sha256File(fullPath), f.Sha256, StringComparison.Ordinal))
            {
                integrityFailure = "hash-mismatch";
                return false;
            }

            resolvedPath = fullPath;
            return true;
        }

        return false;
    }

    private static bool TryResolveRuntimeEncounterScriptPath(
        ContentPackRuntimeSnapshot snapshot,
        ResolvedPackEntry axisEntry,
        string normalizedRel,
        out string? resolvedPath)
    {
        resolvedPath = null;
        var normRel = normalizedRel.Replace('\\', '/');
        var axisDir = Path.GetDirectoryName(axisEntry.RelativePath.Replace('\\', '/'))?.Replace('\\', '/') ?? string.Empty;
        var expectedBundleRel = string.IsNullOrEmpty(axisDir) ? normRel : $"{axisDir}/{normRel}";

        var entries = snapshot.AllEntries;
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (!string.Equals(e.Role, ContentPackRoles.EncounterScript, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!string.Equals(e.SourceId, axisEntry.SourceId, StringComparison.OrdinalIgnoreCase))
                continue;
            var candidateRel = e.RelativePath.Replace('\\', '/');
            if (string.Equals(candidateRel, expectedBundleRel, StringComparison.OrdinalIgnoreCase))
            {
                resolvedPath = e.AbsolutePath;
                return true;
            }
        }

        return false;
    }

    private static bool TryResolvePackJobScriptPath(
        ContentPackResolver resolver,
        string timelineFilePath,
        string normalizedRel,
        out string? resolvedPath,
        out string? integrityFailure)
    {
        resolvedPath = null;
        integrityFailure = null;
        var timelineDir = Path.GetDirectoryName(Path.GetFullPath(timelineFilePath));
        if (string.IsNullOrEmpty(timelineDir))
            return false;

        var combinedFull = Path.GetFullPath(Path.Combine(timelineDir, normalizedRel));
        string packRelative;
        if (TryLocatePackRootFromJobPath(timelineFilePath, out var packRoot, out _)
            || ContentPackLocator.TryResolvePackDirectory(timelineDir, out packRoot))
        {
            var rel = Path.GetRelativePath(packRoot, combinedFull).Replace('\\', '/');
            if (rel.StartsWith("../", StringComparison.Ordinal) || rel == ".." || Path.IsPathRooted(rel))
                return false;
            packRelative = rel;
        }
        else
        {
            var combined = combinedFull.Replace('\\', '/');
            const string dutiesMarker = "/duties/";
            var index = combined.LastIndexOf(dutiesMarker, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
                return false;
            packRelative = combined[(index + 1)..];
        }

        if (resolver.TryResolveJobScriptByRelativePath(packRelative, out var resolution)
            && resolution.Kind == ContentPackResolutionKind.Pack
            && !string.IsNullOrWhiteSpace(resolution.AbsolutePath))
        {
            resolvedPath = resolution.AbsolutePath;
            return true;
        }

        if (!string.IsNullOrWhiteSpace(resolution.Reason)
            && resolution.Reason.StartsWith("pack-entry-invalid:", StringComparison.Ordinal))
        {
            integrityFailure = resolution.Reason;
        }

        return false;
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

        var pluginDir = _pluginAssemblyDirectory;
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

    private static string ResolveCanonicalDutyKey(
        ContentPackResolver? packResolver,
        string encounterId,
        string? resolvedDutyKey)
    {
        if (!string.IsNullOrWhiteSpace(resolvedDutyKey))
            return resolvedDutyKey;
        if (packResolver is not null
            && packResolver.TryResolveEncounterAxis(encounterId, out var resolution)
            && !string.IsNullOrWhiteSpace(resolution.DutyKey))
            return resolution.DutyKey;
        return encounterId;
    }

    private bool TryResolveEncounterSchedule(
        string jobFilePath,
        string encounterId,
        bool updateLastPackDiagnostic,
        out TimelineSchedule? schedule,
        out string? encounterFilePath,
        out string[]? encounterScriptPaths,
        out ContentPackResolver? packResolver,
        out string? encounterDutyKey,
        out EncounterTimelineLoadOutcome outcome,
        out string diagnostic)
    {
        schedule = null;
        encounterFilePath = null;
        encounterScriptPaths = null;
        packResolver = null;
        encounterDutyKey = null;
        outcome = EncounterTimelineLoadOutcome.None;
        diagnostic = string.Empty;

        if (!TryLocatePackRootFromJobPath(jobFilePath, out var packRoot, out _))
        {
            if (_contentPackRuntime is not null
                && _contentPackRuntime.TryResolveEncounterAxis(encounterId, out var runtimeEnc)
                && runtimeEnc is not null
                && !string.IsNullOrWhiteSpace(runtimeEnc.AbsolutePath))
            {
                try
                {
                    var runtimeEncJson = ReadTextBounded(runtimeEnc.AbsolutePath, MaxTimelineJsonBytes);
                    using var runtimeDoc = JsonDocument.Parse(runtimeEncJson);
                    var runtimeRoot = runtimeDoc.RootElement;
                    if (runtimeRoot.ValueKind != JsonValueKind.Object)
                    {
                        outcome = EncounterTimelineLoadOutcome.InvalidJson;
                        diagnostic = $"Schema error: encounter '{encounterId}' top-level JSON must be an object.";
                        return false;
                    }
                    TimelineDocumentValidator.Validate(runtimeRoot, runtimeEnc.AbsolutePath, requireAcrId: false);
                    schedule = TimelineScheduleReader.Read(runtimeRoot.GetProperty("schedule"), runtimeEnc.AbsolutePath);
                    encounterFilePath = runtimeEnc.AbsolutePath;
                    encounterScriptPaths = ReadScriptPaths(runtimeRoot);
                    encounterDutyKey = runtimeEnc.DutyKey;
                    return true;
                }
                catch (Exception ex) when (IsShapeError(ex) || ex is JsonException or IOException or UnauthorizedAccessException)
                {
                    outcome = EncounterTimelineLoadOutcome.InvalidJson;
                    diagnostic = $"Encounter '{encounterId}' load failed: {ex.Message}";
                    return false;
                }
            }

            outcome = EncounterTimelineLoadOutcome.InvalidReference;
            diagnostic = $"Referenced encounter '{encounterId}' is not inside the official content pack timeline layout.";
            return false;
        }

        // encounterAxis 只从同一官方内容包解析（bundle-only，无旧根回退）。
        string? encounterPath = null;
        if (ContentPackLocator.TryCreate(packRoot, out var contentPackResolver))
        {
            packResolver = contentPackResolver;
            if (updateLastPackDiagnostic)
            {
                LastPackLoadDiagnostic = contentPackResolver.LoadIssues.Count > 0
                    ? contentPackResolver.FormatLoadIssuesSummary()
                    : null;
            }
            if (contentPackResolver.TryResolveEncounterAxis(encounterId, out var packEncounterResolution)
                && packEncounterResolution.Kind == ContentPackResolutionKind.Pack
                && !string.IsNullOrWhiteSpace(packEncounterResolution.AbsolutePath))
            {
                encounterPath = packEncounterResolution.AbsolutePath;
                encounterDutyKey = packEncounterResolution.DutyKey;
            }
        }
        else if (updateLastPackDiagnostic)
        {
            LastPackLoadDiagnostic = null;
        }

        if (encounterPath is null)
        {
            if (packResolver is { LoadIssues.Count: > 0 })
            {
                outcome = EncounterTimelineLoadOutcome.InvalidJson;
                diagnostic = $"Official content pack failed validation for encounter '{encounterId}': {packResolver.FormatLoadIssuesSummary()}";
                return false;
            }

            outcome = EncounterTimelineLoadOutcome.InvalidReference;
            diagnostic = $"Referenced encounter '{encounterId}' is not present in the official content pack.";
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

    private static bool TryLocatePackRootFromJobPath(
        string jobFilePath,
        out string packRoot,
        out string dutyKeyFolder)
    {
        // Pack v2 布局：<packRoot>/duties/<dutyKey>/timeline/jobs/<acrId>/<dutyKey>.job.json
        var acrDir = Path.GetDirectoryName(Path.GetFullPath(jobFilePath));
        var jobsDir = acrDir is null ? null : Path.GetDirectoryName(acrDir);
        var timelineDir = jobsDir is null ? null : Path.GetDirectoryName(jobsDir);
        var dutyDir = timelineDir is null ? null : Path.GetDirectoryName(timelineDir);
        var dutiesDir = dutyDir is null ? null : Path.GetDirectoryName(dutyDir);
        var packDir = dutiesDir is null ? null : Path.GetDirectoryName(dutiesDir);

        if (acrDir is not null
            && jobsDir is not null
            && timelineDir is not null
            && dutyDir is not null
            && dutiesDir is not null
            && packDir is not null
            && string.Equals(Path.GetFileName(jobsDir), "jobs", StringComparison.OrdinalIgnoreCase)
            && string.Equals(Path.GetFileName(timelineDir), "timeline", StringComparison.OrdinalIgnoreCase)
            && string.Equals(Path.GetFileName(dutiesDir), "duties", StringComparison.OrdinalIgnoreCase)
            && (File.Exists(Path.Combine(packDir, "pack.json")) || IsOfficialPackDirectoryPath(packDir)))
        {
            packRoot = Path.TrimEndingDirectorySeparator(packDir);
            dutyKeyFolder = Path.GetFileName(dutyDir)!;
            return true;
        }

        packRoot = string.Empty;
        dutyKeyFolder = string.Empty;
        return false;
    }

    /// <summary>判断目录路径是否匹配官方包目录命名形态：<c>.../Packs/_official</c> 或 <c>.../data/packs/_official</c>。</summary>
    private static bool IsOfficialPackDirectoryPath(string? packDir)
    {
        if (string.IsNullOrWhiteSpace(packDir))
            return false;
        var normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(packDir));
        if (!string.Equals(Path.GetFileName(normalized), "_official", StringComparison.OrdinalIgnoreCase))
            return false;
        var packsDir = Path.GetDirectoryName(normalized);
        return packsDir is not null && string.Equals(Path.GetFileName(packsDir), "packs", StringComparison.OrdinalIgnoreCase);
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
            BoundaryDiagnostics.Record(ex);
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



    private static bool IsShapeError(Exception exception) => exception
        is JsonException or FormatException or ArgumentException or InvalidOperationException
        or KeyNotFoundException or OverflowException or NotSupportedException;

}
