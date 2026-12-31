namespace AEAssist4.DutyFlow;

/// <summary>用户自选自动升级候选副本条目（保留精确配置来源标识）。</summary>
public sealed record DutyFlowCandidateSpec(
    string SourceId,
    uint TerritoryId,
    uint ContentFinderConditionId,
    string DutyKey,
    bool Enabled = true);

/// <summary>自动升级候选副本的不可用原因。</summary>
public enum DutyFlowCandidateBlockReason : byte
{
    /// <summary>符合全部入场条件，可供选择。</summary>
    None = 0,

    /// <summary>用户已停用该候选项。</summary>
    Disabled = 1,

    /// <summary>对应来源中未找到有效流程配置或缺少 ContentFinderConditionId。</summary>
    FlowMissing = 2,

    /// <summary>玩家等级低于副本最低进入等级。</summary>
    LevelTooLow = 3,

    /// <summary>玩家当前平均装等低于副本需求装等。</summary>
    ItemLevelTooLow = 4,

    /// <summary>副本不支持当前入口模式（亲信/剧情辅助器/任务搜索器）。</summary>
    EntryModeUnsupported = 5,

    /// <summary>流程要求直接传送（SetPos）模式，但当前未开启。</summary>
    DirectTeleportRequired = 6,

    /// <summary>副本尚未解锁。</summary>
    NotUnlocked = 7,

    /// <summary>玩家已达到设定的自动升级目标等级。</summary>
    TargetLevelReached = 8
}

/// <summary>单条自动升级候选副本的实时准入评估结果。</summary>
public readonly record struct DutyFlowCandidateEvaluation(
    DutyFlowCandidateSpec Spec,
    DutyFlowDocument? Document,
    uint ResolvedConditionId,
    int RequiredItemLevel,
    bool IsEligible,
    DutyFlowCandidateBlockReason BlockReason,
    bool IsSelected);

/// <summary>自动升级候选列表准入评估与择优算法（供状态机与 UI 共用，单一真源）。</summary>
public static class DutyFlowCandidateEvaluator
{
    /// <summary>
    /// 逐条评估候选列表，并按「最高最低等级 → 最高需求装等 → 列表靠前顺序」选出唯一最佳副本下标。
    /// 返回最佳项下标（无可用项或已达目标等级时返回 -1）。
    /// </summary>
    public static int EvaluateCandidates(
        IReadOnlyList<DutyFlowCandidateSpec> candidates,
        Func<DutyFlowCandidateSpec, DutyFlowDocument?> resolveFlow,
        DutyEntryMode entryMode,
        byte playerLevel,
        int playerItemLevel,
        int autoLevelTargetLevel,
        DutyFlowCapabilities hostCapabilities,
        Func<uint, int>? dutyItemLevelRequired = null,
        Func<uint, bool>? isDutyUnlocked = null,
        List<DutyFlowCandidateEvaluation>? destination = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(resolveFlow);
        destination?.Clear();

        var effectiveTargetLevel = DutyCycleOrchestrator.ResolveEffectiveAutoLevelCap(autoLevelTargetLevel);
        var targetReached = playerLevel >= effectiveTargetLevel;
        var bestIndex = -1;
        var bestMinLevel = -1;
        var bestRequiredIlvl = -1;

        for (var i = 0; i < candidates.Count; i++)
        {
            var spec = candidates[i];
            if (!spec.Enabled)
            {
                destination?.Add(new DutyFlowCandidateEvaluation(
                    spec, Document: null, ResolvedConditionId: spec.ContentFinderConditionId, RequiredItemLevel: 0,
                    IsEligible: false, BlockReason: DutyFlowCandidateBlockReason.Disabled, IsSelected: false));
                continue;
            }

            var doc = resolveFlow(spec);
            var resolvedCfc = spec.ContentFinderConditionId != 0u
                ? spec.ContentFinderConditionId
                : (doc?.ContentFinderConditionId ?? 0u);
            var requiredIlvl = resolvedCfc != 0u && dutyItemLevelRequired is not null
                ? Math.Max(0, dutyItemLevelRequired(resolvedCfc))
                : 0;

            DutyFlowCandidateBlockReason reason;
            if (doc is null || resolvedCfc == 0u)
                reason = DutyFlowCandidateBlockReason.FlowMissing;
            else if (targetReached)
                reason = DutyFlowCandidateBlockReason.TargetLevelReached;
            else if (!SupportsEntryMode(doc, entryMode))
                reason = DutyFlowCandidateBlockReason.EntryModeUnsupported;
            else if (doc.RequiresDirectTeleport && !hostCapabilities.HasFlag(DutyFlowCapabilities.DirectTeleport))
                reason = DutyFlowCandidateBlockReason.DirectTeleportRequired;
            else if (playerLevel < doc.MinLevel)
                reason = DutyFlowCandidateBlockReason.LevelTooLow;
            else if (requiredIlvl > 0 && playerItemLevel > 0 && playerItemLevel < requiredIlvl)
                reason = DutyFlowCandidateBlockReason.ItemLevelTooLow;
            else if (isDutyUnlocked is not null && !isDutyUnlocked(resolvedCfc))
                reason = DutyFlowCandidateBlockReason.NotUnlocked;
            else
                reason = DutyFlowCandidateBlockReason.None;

            var eligible = reason == DutyFlowCandidateBlockReason.None;
            if (eligible && doc is not null)
            {
                var isBetter = bestIndex < 0
                    || doc.MinLevel > bestMinLevel
                    || (doc.MinLevel == bestMinLevel && requiredIlvl > bestRequiredIlvl);
                if (isBetter)
                {
                    bestIndex = i;
                    bestMinLevel = doc.MinLevel;
                    bestRequiredIlvl = requiredIlvl;
                }
            }

            destination?.Add(new DutyFlowCandidateEvaluation(
                spec,
                doc,
                resolvedCfc,
                requiredIlvl,
                eligible,
                reason,
                IsSelected: false));
        }

        if (bestIndex >= 0 && destination is not null && bestIndex < destination.Count)
            destination[bestIndex] = destination[bestIndex] with { IsSelected = true };

        return bestIndex;
    }

    /// <summary>从候选列表中选出当前最佳可用项。</summary>
    public static bool SelectBestCandidate(
        IReadOnlyList<DutyFlowCandidateSpec> candidates,
        Func<DutyFlowCandidateSpec, DutyFlowDocument?> resolveFlow,
        DutyEntryMode entryMode,
        byte playerLevel,
        int playerItemLevel,
        int autoLevelTargetLevel,
        DutyFlowCapabilities hostCapabilities,
        Func<uint, int>? dutyItemLevelRequired,
        Func<uint, bool>? isDutyUnlocked,
        out DutyFlowCandidateEvaluation selected)
    {
        var evals = new List<DutyFlowCandidateEvaluation>(candidates.Count);
        var idx = EvaluateCandidates(
            candidates,
            resolveFlow,
            entryMode,
            playerLevel,
            playerItemLevel,
            autoLevelTargetLevel,
            hostCapabilities,
            dutyItemLevelRequired,
            isDutyUnlocked,
            evals);
        if (idx >= 0 && idx < evals.Count)
        {
            selected = evals[idx];
            return true;
        }

        selected = default;
        return false;
    }

    private static bool SupportsEntryMode(DutyFlowDocument doc, DutyEntryMode mode) => mode switch
    {
        DutyEntryMode.Trust => doc.SupportsTrust,
        DutyEntryMode.DutySupport => doc.SupportsDutySupport,
        DutyEntryMode.DutyFinder => doc.SupportsDutyFinder,
        _ => false
    };
}
