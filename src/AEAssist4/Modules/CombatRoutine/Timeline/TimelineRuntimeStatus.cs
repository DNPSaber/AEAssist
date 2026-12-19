using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 时间轴可选 C# 脚本的当前运行时状态。
/// </summary>
public enum TimelineScriptRuntimeState : byte
{
    /// <summary>当前时间轴未携带脚本。</summary>
    None,
    /// <summary>脚本已加载且处于正常运行状态。</summary>
    Active,
    /// <summary>脚本因异常或单帧超时触发熔断停用。</summary>
    Tripped
}

/// <summary>
/// 宿主侧时间轴当前运行时状态快照（供 UI 直显、诊断树与实测复盘导出读取）。
/// </summary>
public sealed record TimelineRuntimeStatus(
    string? ActiveName,
    string? ActiveFilePath,
    EncounterTimelineLoadOutcome LoadOutcome,
    string? LastDiagnostic,
    string? CurrentPhaseId,
    long PhaseElapsedMs,
    TimelineScriptRuntimeState ScriptState,
    string? ScriptTripReason,
    string TimelinesRootDirectory,
    int RecapEventCount,
    string? ActiveTitle = null,
    IReadOnlyDictionary<string, string>? ActiveTitleI18n = null,
    uint? ActiveTerritoryId = null,
    string? CurrentPhaseName = null,
    IReadOnlyDictionary<string, string>? CurrentPhaseNameI18n = null,
    string? ActiveRepositoryId = null,
    string? ActiveRepositoryDisplayName = null,
    IReadOnlyDictionary<string, string>? ActiveRepositoryDisplayNameI18n = null)
{
    /// <summary>按指定界面语言解析当前时间轴的展示名（优先 <c>titleI18n</c> → <c>title</c> → <see cref="ActiveName"/>）。</summary>
    public string? GetDisplayName(string? lang)
    {
        if (string.IsNullOrWhiteSpace(ActiveName)
            && string.IsNullOrWhiteSpace(ActiveTitle)
            && ActiveTitleI18n is not { Count: > 0 })
        {
            return null;
        }

        var resolved = TimelineLocale.Resolve(ActiveTitleI18n, ActiveTitle, lang);
        if (string.IsNullOrWhiteSpace(resolved))
            return ActiveName;

        if (string.IsNullOrWhiteSpace(ActiveRepositoryId)
            || TimelineRepositoryLayout.IsBaselineRepositoryId(ActiveRepositoryId))
        {
            return resolved;
        }

        var repoLabel = TimelineLocale.Resolve(ActiveRepositoryDisplayNameI18n, ActiveRepositoryDisplayName, lang);
        var suffix = string.IsNullOrWhiteSpace(repoLabel) ? ActiveRepositoryId : repoLabel;
        return $"{resolved} (@{suffix})";
    }

    /// <summary>按指定界面语言解析当前阶段展示名（优先 <c>phase.nameI18n</c> → <c>phase.name</c> → <see cref="CurrentPhaseId"/>）。</summary>
    public string? GetCurrentPhaseDisplayName(string? lang)
    {
        var resolved = TimelineLocale.Resolve(CurrentPhaseNameI18n, CurrentPhaseName, lang);
        return string.IsNullOrWhiteSpace(resolved) ? CurrentPhaseId : resolved;
    }
}
