using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.Actions;

// 框架按职能选择打断技，优先当前目标、其次选可触达且最先结束的敌方读条，并尊重职业专属引导/跳舞保护。
internal sealed class FrameworkInterruptDecision(CombatRoutineSettings settings, IMemApiAction actions)
{
    private const uint PaladinPassageOfArmsStatusId = 1175u;
    private const uint MachinistFlamethrowerStatusId = 1205u;
    private const uint DancerStandardStepStatusId = 1818u;
    private const uint DancerTechnicalStepStatusId = 1819u;
    private const uint DancerImprovisationStatusId = 1827u;
    // 剩余读条不足 0.7 秒时不再尝试打断（NPC 快照含 0.3 秒补偿，真实余量约 0.4 秒）：
    // 提交只在动画锁结束后的 oGCD 窗口放行，再短会在请求落地前结束施法。
    private const long MinInterruptRemainingMs = 700;

    private static readonly ActionCatalogKey HeadGrazeKey = new("host.action.head-graze");
    private static readonly ActionCatalogKey InterjectKey = new("host.action.interject");
    private long _retryAtMs = long.MinValue;

    public static bool OwnsKey(ActionCatalogKey key) => key == HeadGrazeKey || key == InterjectKey;

    public static bool IsInterruptibleCast(in EntitySnapshot entity) => entity is
    {
        IsHostile: true,
        IsCasting: true,
        IsCastInterruptible: true,
        CastActionId: > 0,
        CastRemainingMs: >= MinInterruptRemainingMs
    };

    public void DelayRetryUntil(long atMs) => _retryAtMs = atMs;

    public FrameworkActionChoice? Select(in CombatFrame frame)
    {
        if (!settings.AutoInterrupt || frame.Header.SampledAtMs < _retryAtMs || frame.Encounter.IsPvp != false
            || frame.Player is not { InCombat: true, IsDead: false }
            || IsProtectedByJobState(in frame))
        {
            return null;
        }

        var (key, actionId) = frame.Player.Role switch
        {
            JobRole.RangedDps => (HeadGrazeKey, 7551u), // 伤头
            JobRole.Tank => (InterjectKey, 7538u), // 插言
            _ => default
        };
        if (actionId == 0 || !actions.IsUnlocked(actionId) || !actions.IsLevelEnough(actionId) || actions.GetCooldownMs(actionId) > 0)
            return null;

        var currentTargetId = frame.CurrentTarget.ObjectId ?? 0UL;
        ResolvedActionTarget? target = null;
        var bestIsCurrent = false;
        var bestRemainingMs = long.MaxValue;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (!IsInterruptibleCast(entity) || entity.CastRemainingMs is not { } remainingMs
                || TargetSelection.Admit(frame, entity.ObjectId) != TargetAdmission.Admitted)
                continue;

            var isCurrent = currentTargetId != 0 && entity.ObjectId == currentTargetId;
            if (target is { } existing)
            {
                var better = (isCurrent && !bestIsCurrent)
                    || (isCurrent == bestIsCurrent
                        && (remainingMs < bestRemainingMs || (remainingMs == bestRemainingMs && entity.ObjectId < existing.ObjectId)));
                if (!better)
                    continue;
            }

            var candidate = ResolvedActionTarget.ForObjectId(entity.ObjectId) with { FrozenDataId = entity.DataId };
            if (!actions.IsReadyOnTarget(actionId, entity.ObjectId) || actions.CheckActionRange(actionId, candidate) != ActionRangeCheck.Ok)
                continue;

            bestIsCurrent = isCurrent;
            bestRemainingMs = remainingMs;
            target = candidate;
        }

        return target is { } selected
            ? new(new(key, ContractActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.ForObjectId(selected.ObjectId), Source: "host.action"),
                actionId, Target: selected)
            : null;
    }

    // 职业专属保护：骑士武装戍卫、机工火焰喷射器与舞者跳舞/即兴表演期间跳过自动打断，避免误断引导或破坏舞步。
    private static bool IsProtectedByJobState(in CombatFrame frame) => frame.Player.JobId switch
    {
        JobId.Paladin => HasActiveStatus(in frame, PaladinPassageOfArmsStatusId),
        JobId.Machinist => HasActiveStatus(in frame, MachinistFlamethrowerStatusId),
        JobId.Dancer => frame.JobGauge?.Dancer?.IsDancing == true
            || HasActiveStatus(in frame, DancerStandardStepStatusId)
            || HasActiveStatus(in frame, DancerTechnicalStepStatusId)
            || HasActiveStatus(in frame, DancerImprovisationStatusId),
        _ => false
    };

    private static bool HasActiveStatus(in CombatFrame frame, uint statusId) =>
        frame.Player.ObjectId != 0
        && FrameQuery.Status(frame, frame.Player.ObjectId, statusId) is { RemainingMs: null or > 0 };
}
