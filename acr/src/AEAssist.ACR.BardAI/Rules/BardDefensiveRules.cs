using AEAssist.ACR.BardAI.Core;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.BardAI.Rules;

/// <summary>诗人防御与辅助技能规则：响应宿主自动团减请求与时间轴防御命令。</summary>
public static class BardDefensiveRules
{
    /// <summary>检查单帧求值上下文是否允许自动减伤。</summary>
    public static bool IsAutoMitigationAllowed(in BardContext ctx) => ctx.AutoMitigationEnabled;

    /// <summary>响应宿主 AoE 减伤请求：宿主自动减伤开启、行吟就绪且尚未被远敏同类团减覆盖时提交行吟。</summary>
    public static MitigationAction? SelectMitigation(
        ICombatFrame frame,
        ICallbackContext context,
        MitigationRequest request)
    {
        _ = context;
        if (!frame.AutoMitigationEnabled
            || !RoutineGuard.TryActiveLevel(frame, JobId.Bard, 1, 100, out _))
            return null;

        ref readonly var troubadour = ref BardActions.EntryOf(BardAction.Troubadour);
        if (!FrameQuery.ActionReady(frame, troubadour.Key)
            || PendingEffectQuery.IsActionOnDebounce(frame, troubadour.Key, 1_500)
            || !RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remainingMs)
            || remainingMs <= MeleeMitigationQuery.MitigationApplicationMs
            || RangedMitigationQuery.IsCoveredByRangedPartyMitigation(frame, remainingMs))
        {
            return null;
        }

        return new MitigationAction(troubadour.Key, ActionTarget.Self);
    }

    /// <summary>为光阴神的礼赞凯歌选择可达的带可驱散减益队友，无命中时回退自身。</summary>
    public static ActionTarget SelectWardensPaeanTarget(ICombatFrame frame)
    {
        return TrySelectAutomaticWardensPaeanTarget(frame, out var target) ? target : ActionTarget.Self;
    }

    /// <summary>自动模式仅在自身或可达队友确实存在可驱散减益时使用光阴神，避免手动模式的自身回退导致空放。</summary>
    public static ResolverResult SelectAutoWardensPaean(in BardContext ctx)
    {
        if (ctx.Forecast
            || !ctx.AutoCleanseEnabled
            || ctx.Frame.Encounter.InCombat != true
            || ctx.Frame.Encounter.IsPvp == true
            || ctx.Timeline.IsActionLockedAt(ctx.TimelineNowMs)
            || ctx.Frame.HasAnyDispellableStatus == false)
        {
            return ResolverResult.NoDecision;
        }

        ref readonly var action = ref BardActions.EntryOf(BardAction.WardensPaean);
        if (!ctx.IsReady(BardAction.WardensPaean, ctx.Frame.Player.ObjectId)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, action.Key, 1_500)
            || !TrySelectAutomaticWardensPaeanTarget(ctx.Frame, out var target))
        {
            return ResolverResult.NoDecision;
        }

        var targetObjectId = target.Kind == ActionTargetKind.Self ? ctx.Frame.Player.ObjectId : target.Value;
        if (!ctx.IsReady(BardAction.WardensPaean, targetObjectId))
            return ResolverResult.NoDecision;

        return ctx.Ogcd(BardAction.WardensPaean, target);
    }

    private static bool TrySelectAutomaticWardensPaeanTarget(ICombatFrame frame, out ActionTarget target)
    {
        if (FrameQuery.HasDispellableDebuff(frame, frame.Player.ObjectId))
        {
            target = ActionTarget.Self;
            return true;
        }

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (!FrameQuery.HasDispellableDebuff(frame, member.ObjectId)
                || !PartyQuery.IsAllyReachable(frame, member, 30f)
                || !TargetQuery.IsReachableOrUnknown(
                    frame, BardActions.EntryOf(BardAction.WardensPaean).Key, member.ObjectId))
                continue;

            target = ActionTarget.ForObjectId(member.ObjectId);
            return true;
        }

        target = default;
        return false;
    }

    /// <summary>按指定目标模式为光阴神的礼赞凯歌解析友方目标（支持 auto/self/target_of_target/mt/st/slot）。</summary>
    public static bool TrySelectWardensPaeanTarget(
        ICombatFrame frame,
        string targetMode,
        int? slot,
        out ActionTarget target)
    {
        switch (targetMode)
        {
            case "auto":
                target = SelectWardensPaeanTarget(frame);
                return true;

            case "self":
                target = ActionTarget.Self;
                return true;

            case "target_of_target":
                return TrySelectTargetOfTarget(frame, out target);

            case "mt":
                return TrySelectTankTarget(frame, wantSecondTank: false, out target);

            case "st":
                return TrySelectTankTarget(frame, wantSecondTank: true, out target);

            case "slot":
                return TrySelectPartySlotTarget(frame, slot, out target);

            default:
                target = default;
                return false;
        }
    }

    private static bool TrySelectTargetOfTarget(ICombatFrame frame, out ActionTarget target)
    {
        if (!FrameQuery.TryCurrentEntity(frame, out var currentTarget)
            || currentTarget.CurrentTargetObjectId is not { } totId
            || totId == 0)
        {
            target = default;
            return false;
        }

        if (totId == frame.Player.ObjectId)
        {
            target = ActionTarget.Self;
            return true;
        }

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId != totId)
                continue;

            if (PartyQuery.IsAllyReachable(frame, member, 30f))
            {
                target = ActionTarget.ForObjectId(totId);
                return true;
            }

            target = default;
            return false;
        }

        if (FrameQuery.TryFindEntity(frame, totId, out var entity)
            && entity.IsHostile != true
            && entity.IsDead == false
            && entity.IsTargetable == true
            && !PartyQuery.IsBlocked(frame, totId)
            && FrameQuery.HitboxDistanceYalms(frame.Player, entity) is { } distance
            && distance <= 30f)
        {
            target = ActionTarget.ForObjectId(totId);
            return true;
        }

        target = default;
        return false;
    }

    private static bool TrySelectTankTarget(ICombatFrame frame, bool wantSecondTank, out ActionTarget target)
    {
        var hasFirst = false;
        var hasSecond = false;
        PartyMemberSnapshot first = default;
        PartyMemberSnapshot second = default;

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (!IsTankMember(in member))
                continue;

            if (!hasFirst || member.Slot < first.Slot)
            {
                if (hasFirst)
                {
                    second = first;
                    hasSecond = true;
                }

                first = member;
                hasFirst = true;
            }
            else if (!hasSecond || member.Slot < second.Slot)
            {
                second = member;
                hasSecond = true;
            }
        }

        if (wantSecondTank ? !hasSecond : !hasFirst)
        {
            target = default;
            return false;
        }

        var chosen = wantSecondTank ? second : first;
        if (chosen.ObjectId == frame.Player.ObjectId)
        {
            target = ActionTarget.Self;
            return true;
        }

        if (PartyQuery.IsAllyReachable(frame, chosen, 30f))
        {
            target = ActionTarget.ForObjectId(chosen.ObjectId);
            return true;
        }

        target = default;
        return false;
    }

    private static bool TrySelectPartySlotTarget(ICombatFrame frame, int? slot, out ActionTarget target)
    {
        if (slot is not (>= 1 and <= 8))
        {
            target = default;
            return false;
        }

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.Slot != slot.Value)
                continue;

            if (member.ObjectId == frame.Player.ObjectId)
            {
                target = ActionTarget.Self;
                return true;
            }

            if (PartyQuery.IsAllyReachable(frame, member, 30f))
            {
                target = ActionTarget.ForObjectId(member.ObjectId);
                return true;
            }

            target = default;
            return false;
        }

        if (slot.Value == 1)
        {
            target = ActionTarget.Self;
            return true;
        }

        target = default;
        return false;
    }

    private static bool IsTankMember(in PartyMemberSnapshot member) =>
        member.Role == JobRole.Tank
        || (member.Role is null
            && member.JobId is JobId.Paladin or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker
                or JobId.Gladiator or JobId.Marauder);
}
