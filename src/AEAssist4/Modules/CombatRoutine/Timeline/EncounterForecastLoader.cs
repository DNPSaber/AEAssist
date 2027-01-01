using System.Text;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ContentPacks;

namespace AEAssist4.CombatRoutine;

/// <summary>forecast v1 伴随文件装载结果；隔离时 <see cref="Annotation"/> 为 null 且 <see cref="IsolationReason"/> 说明来源与原因。</summary>
internal sealed record EncounterForecastAttachResult(
    EncounterForecastAnnotation? Annotation,
    string? SourcePath,
    string? IsolationReason,
    bool Isolated)
{
    /// <summary>没有伴随文件（按旧轴运行，不构成失败）。</summary>
    public static EncounterForecastAttachResult Missing => new(null, null, null, false);

    /// <summary>解析/哈希/阶段/槽位/歧义失败：整份隔离并记录原因。</summary>
    public static EncounterForecastAttachResult Isolate(string? sourcePath, string reason) => new(null, sourcePath, reason, true);

    /// <summary>strategyId 不匹配：不适用但不算错误，也不标记隔离；保留原因供诊断。</summary>
    public static EncounterForecastAttachResult NotApplicable(string? sourcePath, string reason) => new(null, sourcePath, reason, false);
}

/// <summary>
/// 可选 <c>forecast.json</c>（Pack v2 副本目录内）或 <c>&lt;slug&gt;.forecast.json</c>（外部独立副本轴）伴随文件装载与绑定：
/// 只读同目录伴随文件（或清单提供的候选路径），不经由 <see cref="TimelineScheduleHash"/> 参与轴哈希，
/// 也不作为轴候选；失败整份隔离，保留 v4 与现场提示。
/// </summary>
internal sealed class EncounterForecastLoader
{
    private const int MaxForecastJsonBytes = 2 * 1024 * 1024;
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    /// <summary>由 encounter/job 轴路径推导同目录伴随文件路径（<c>encounter.json</c> → <c>forecast.json</c>，外部 <c>&lt;slug&gt;.encounter.json</c> → <c>&lt;slug&gt;.forecast.json</c>）。</summary>
    public static string? DiscoverCompanionPath(string encounterFilePath)
    {
        if (string.IsNullOrWhiteSpace(encounterFilePath))
            return null;
        var directory = Path.GetDirectoryName(encounterFilePath);
        if (string.IsNullOrEmpty(directory))
            return null;
        var fileName = Path.GetFileName(encounterFilePath);
        if (string.Equals(fileName, "encounter.json", StringComparison.OrdinalIgnoreCase))
            return Path.Combine(directory, "forecast.json");
        var slash = fileName.IndexOf(".encounter.json", StringComparison.OrdinalIgnoreCase);
        var slug = slash > 0
            ? fileName[..slash]
            : Path.GetFileNameWithoutExtension(fileName);
        return slug.Length == 0 ? null : Path.Combine(directory, slug + ".forecast.json");
    }

    internal EncounterForecastAttachResult LoadForAxis(
        string encounterPath, TimelineSchedule schedule, string encounterId, string dutyKey,
        ContentPackResolver? resolver, ContentPackRuntimeSnapshot? snapshot, ResolvedPackEntry? axis)
    {
        string? candidate = null;
        try
        {
            EncounterForecastAttachResult result;
            if (axis is { IsOfficial: false })
            {
                if (snapshot is null
                    || !snapshot.TryResolve(dutyKey, ContentPackRoles.Forecast, encounterId, axis.SourceId, out var entry, out _)
                    || entry is null || entry.PackId != axis.PackId)
                    return EncounterForecastAttachResult.Missing;

                candidate = entry.AbsolutePath;
                if (!string.Equals(ContentPackPathPolicy.Sha256File(candidate), entry.Sha256, StringComparison.OrdinalIgnoreCase))
                    return EncounterForecastAttachResult.Isolate(candidate, "Forecast file differs from the authorized revision.");
                result = BindCandidates([candidate], schedule, encounterId, dutyKey);
            }
            else
            {
                if (resolver is not null)
                {
                    if (resolver.TryResolve(dutyKey, ContentPackRoles.Forecast, encounterId, out var indexed))
                        candidate = indexed.AbsolutePath;
                    else if (indexed.Reason != "not-found")
                    {
                        // A failed indexed read must never fall back to the same file as a loose companion.
                        return EncounterForecastAttachResult.Isolate(DiscoverCompanionPath(encounterPath),
                            $"Indexed forecast rejected: {indexed.Reason}.");
                    }
                }

                result = LoadCompanion(encounterPath, schedule, encounterId, dutyKey,
                    manifestCandidates: candidate is null ? null : [candidate]);
            }

            if (result.Annotation?.LiveCasts is not { } profile)
                return result;

            string? scriptHash = null;
            if (snapshot is not null && snapshot.TryResolve(dutyKey, ContentPackRoles.EncounterScript, "main", null, out var active, out _))
                scriptHash = active?.Sha256;
            else if (axis is not { IsOfficial: false } && resolver is not null
                && resolver.TryResolve(dutyKey, ContentPackRoles.EncounterScript, "main", out var script))
                scriptHash = script.Entry?.Sha256;

            return string.Equals(profile.ScriptHash, scriptHash, StringComparison.OrdinalIgnoreCase)
                ? result
                : EncounterForecastAttachResult.Isolate(result.SourcePath, "Forecast does not match the selected encounter script group.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            return EncounterForecastAttachResult.Isolate(candidate, $"Forecast binding failed: {ex.Message}");
        }
    }

    /// <summary>
    /// 读取同目录同名伴随文件并绑定到当前所选副本轴（dutyKey 映射、encounterId、encounterHash、阶段/槽位、攻略）。
    /// 缺失返回 <see cref="EncounterForecastAttachResult.Missing"/>；错误/失配/歧义返回隔离结果。
    /// </summary>
    public EncounterForecastAttachResult LoadCompanion(
        string encounterFilePath,
        TimelineSchedule schedule,
        string encounterId,
        string? expectedDutyKey = null,
        string? strategyId = null,
        IReadOnlyList<string>? manifestCandidates = null)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var candidates = new List<string>();
        if (DiscoverCompanionPath(encounterFilePath) is { } companion && File.Exists(companion))
            candidates.Add(Path.GetFullPath(companion));
        if (manifestCandidates is not null)
        {
            for (var index = 0; index < manifestCandidates.Count; index++)
            {
                var path = manifestCandidates[index];
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    continue;
                var full = Path.GetFullPath(path);
                if (!candidates.Any(existing => string.Equals(existing, full, PathComparison)))
                    candidates.Add(full);
            }
        }

        if (candidates.Count == 0)
            return EncounterForecastAttachResult.Missing;
        return BindCandidates(candidates, schedule, encounterId, expectedDutyKey ?? encounterId, strategyId);
    }

    /// <summary>从显式候选路径集合装载并绑定（供测试与清单角色发现使用）；多候选须内容一致否则按歧义隔离。</summary>
    public EncounterForecastAttachResult BindCandidates(
        IReadOnlyList<string> candidatePaths,
        TimelineSchedule schedule,
        string encounterId,
        string expectedDutyKey,
        string? strategyId = null)
    {
        ArgumentNullException.ThrowIfNull(candidatePaths);
        ArgumentNullException.ThrowIfNull(schedule);

        var parsed = new List<(string Path, EncounterForecastAnnotation Annotation)>();
        for (var index = 0; index < candidatePaths.Count; index++)
        {
            var path = candidatePaths[index];
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return EncounterForecastAttachResult.Isolate(path, $"forecast file not readable: '{path}'.");
            string json;
            try
            {
                var info = new FileInfo(path);
                if (info.Length > MaxForecastJsonBytes)
                    return EncounterForecastAttachResult.Isolate(path, $"forecast file exceeds size limit: '{path}'.");
                json = File.ReadAllText(path, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return EncounterForecastAttachResult.Isolate(path, $"forecast file read failed: '{path}': {ex.Message}");
            }

            if (!EncounterForecastDocument.TryParse(json, out var annotation, out var issues, path) || annotation is null)
            {
                var detail = issues.Count > 0 ? string.Join("; ", issues.Select(issue => $"{issue.Code}: {issue.Message}")) : "parse failed";
                return EncounterForecastAttachResult.Isolate(path, $"forecast rejected: {detail}");
            }

            parsed.Add((path, annotation));
        }

        if (parsed.Count == 0)
            return EncounterForecastAttachResult.Missing;

        // 多候选指向同一内容/同一哈希时去重为一份；内容不同则无法唯一绑定，整份隔离。
        var first = parsed[0];
        for (var index = 1; index < parsed.Count; index++)
        {
            if (parsed[index].Annotation.ContentRevision != first.Annotation.ContentRevision)
            {
                return EncounterForecastAttachResult.Isolate(
                    first.Path,
                    $"forecast annotation is ambiguous: multiple candidates with different content ('{first.Path}', '{parsed[index].Path}').");
            }
        }

        var expectedHash = TimelineScheduleHash.Of(schedule);
        var bindingIssues = EncounterForecastDocument.Bind(
            first.Annotation,
            expectedDutyKey,
            encounterId,
            expectedHash,
            schedule,
            strategyId,
            out var applicable);
        var errors = bindingIssues.Where(issue => issue.IsError).ToArray();
        if (errors.Length > 0)
        {
            var detail = string.Join("; ", errors.Select(issue => $"{issue.Code}: {issue.Message}"));
            return EncounterForecastAttachResult.Isolate(first.Path, $"forecast isolated: {detail}");
        }

        if (!applicable)
        {
            var reason = string.Join("; ", bindingIssues.Where(issue => !issue.IsError).Select(issue => $"{issue.Code}: {issue.Message}"));
            return EncounterForecastAttachResult.NotApplicable(first.Path, reason);
        }

        return new EncounterForecastAttachResult(first.Annotation, first.Path, null, false);
    }
}
