using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>各职业共享的控制面减伤、防击退、打断与退避命名命令规格及执行原语。</summary>
public static class AcrCommonCommands
{
    private static readonly string[] AllyTargetAllowedValues = ["auto", "cotank", "boss_target", "mt", "st"];

    private static readonly CommandParameterSpec[] TankAllyMitigationParameters =
    [
        new CommandParameterSpec(
            "target",
            TimelineValueKind.Utf8String,
            Required: false,
            DefaultValue: TimelineValue.FromUtf8String("auto"),
            AllowedValues: AllyTargetAllowedValues,
            Description: "Ally selection mode (default auto: explicit friendly target, then co-tank, then lowest-HP ally)."),
    ];

    private static readonly CommandParameterSpec[] HealerAllyMitigationParameters =
    [
        new CommandParameterSpec(
            "target",
            TimelineValueKind.Utf8String,
            Required: false,
            DefaultValue: TimelineValue.FromUtf8String("auto"),
            AllowedValues: AllyTargetAllowedValues,
            Description: "Ally selection mode (default auto: explicit friendly target, then boss target, then lowest-HP tank/ally, then self)."),
    ];

    private enum AllyMitigationTargetMode : byte
    {
        Auto,
        CoTank,
        BossTarget,
        Mt,
        St,
    }

    /// <summary>构造标准减伤命令规格声明。</summary>
    public static CommandSpec MitigationSpec(string summary, string commandName) =>
        new(summary, Category: "mitigation", UsageExample: $"context.InvokeCommand(\"{commandName}\");");

    /// <summary>构造带可选 <c>target</c> 参数的单体友方减伤命令规格声明。</summary>
    public static CommandSpec AllyMitigationSpec(string summary, string commandName, bool tankDefaultCoTank) =>
        new(
            summary,
            Category: "mitigation",
            Parameters: tankDefaultCoTank ? TankAllyMitigationParameters : HealerAllyMitigationParameters,
            UsageExample: $"context.InvokeCommand(\"{commandName}\");");

    /// <summary>构造标准通用功能命令规格声明。</summary>
    public static CommandSpec UtilitySpec(string summary, string commandName) =>
        new(summary, Category: "utility", UsageExample: $"context.InvokeCommand(\"{commandName}\");");

    /// <summary>执行自身或自身目标 ID 指向的 oGCD 命令。</summary>
    public static NamedCommandResult ExecuteSelfOgcd(
        ICombatFrame frame,
        in ActionCatalogEntry action,
        JobId expectedJob,
        byte minLevel = 1,
        byte maxLevel = 100,
        bool targetPlayerObjectId = false)
    {
        if (!RoutineGuard.TryActiveLevel(frame, expectedJob, minLevel, maxLevel, out _)
            || !ActionReadyQuery.IsOffCooldownForCommand(frame, action))
        {
            return NamedCommandResult.Rejected;
        }

        var target = targetPlayerObjectId
            ? ActionTarget.ForObjectId(frame.Player.ObjectId)
            : ActionTarget.Self;
        return NamedCommandResult.Execute(IntentBuild.Ogcd(action.Key, target: target).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
    }

    /// <summary>执行打断可打断敌对读条的能力技命令。</summary>
    public static NamedCommandResult ExecuteInterrupt(
        ICombatFrame frame,
        in ActionCatalogEntry interruptAction,
        float maxRangeYalms,
        JobId expectedJob,
        byte minLevel = 1,
        byte maxLevel = 100) =>
        RoutineGuard.TryActiveLevel(frame, expectedJob, minLevel, maxLevel, out _)
        && InterruptQuery.TryInterrupt(frame, interruptAction, maxRangeYalms) is { Outcome: ResolverOutcome.Execute } interrupt
            ? NamedCommandResult.Execute(interrupt.Intent)
            : NamedCommandResult.Rejected;

    /// <summary>执行挑衅（Provoke）命令：优先当前可选中敌对目标，否则挑选射程内最近的可准入敌对目标（首领优先）。</summary>
    public static NamedCommandResult ExecuteProvoke(
        ICombatFrame frame,
        in ActionCatalogEntry provokeAction,
        float maxRangeYalms,
        JobId expectedJob,
        byte minLevel = 15,
        byte maxLevel = 100)
    {
        if (frame.Encounter.InCombat != true
            || !RoutineGuard.TryActiveLevel(frame, expectedJob, minLevel, maxLevel, out _)
            || !ActionReadyQuery.IsOffCooldownForCommand(frame, provokeAction))
        {
            return NamedCommandResult.Rejected;
        }

        if (frame.CurrentTarget.ObjectId is { } currentId
            && FrameQuery.TryCurrentEntity(frame, out var currentEntity)
            && currentEntity.ObjectId == currentId
            && IsProvokeCandidate(frame, in currentEntity, maxRangeYalms, out _))
        {
            return NamedCommandResult.Execute(
                IntentBuild.Ogcd(provokeAction.Key, target: ActionTarget.ForObjectId(currentId)).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
        }

        ulong bestBossId = 0;
        var bestBossDist = float.MaxValue;
        ulong bestAnyId = 0;
        var bestAnyDist = float.MaxValue;

        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (!IsProvokeCandidate(frame, in entity, maxRangeYalms, out var distance))
                continue;

            if (entity.IsBoss == true)
            {
                if (bestBossId == 0 || distance < bestBossDist || (distance == bestBossDist && entity.ObjectId < bestBossId))
                {
                    bestBossId = entity.ObjectId;
                    bestBossDist = distance;
                }
            }
            else if (bestAnyId == 0 || distance < bestAnyDist || (distance == bestAnyDist && entity.ObjectId < bestAnyId))
            {
                bestAnyId = entity.ObjectId;
                bestAnyDist = distance;
            }
        }

        var chosenId = bestBossId != 0 ? bestBossId : bestAnyId;
        return chosenId != 0
            ? NamedCommandResult.Execute(
                IntentBuild.Ogcd(provokeAction.Key, target: ActionTarget.ForObjectId(chosenId)).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
            : NamedCommandResult.Rejected;
    }

    private static bool IsProvokeCandidate(ICombatFrame frame, in EntitySnapshot entity, float maxRangeYalms, out float distance)
    {
        distance = float.MaxValue;
        if (entity is not { ObjectId: > 0, IsHostile: true, IsTargetable: true, IsDead: false })
            return false;

        if (TargetSelection.Admit(frame, entity.ObjectId) != TargetAdmission.Admitted)
            return false;

        if (FrameQuery.HitboxDistanceYalms(frame.Player, entity) is not { } d || d > maxRangeYalms)
            return false;

        distance = d;
        return true;
    }

    /// <summary>向战斗中最高优先级的可达副坦执行退避（Shirk）命令。</summary>
    public static NamedCommandResult ExecuteShirkCoTank(
        ICombatFrame frame,
        in ActionCatalogEntry shirkAction,
        float maxRangeYalms,
        JobId expectedJob,
        byte minLevel = 1,
        byte maxLevel = 100)
    {
        if (frame.Encounter.InCombat != true
            || !RoutineGuard.TryActiveLevel(frame, expectedJob, minLevel, maxLevel, out _)
            || FrameQuery.Action(frame, shirkAction.Key) is not
                { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
        {
            return NamedCommandResult.Rejected;
        }

        PartyMemberSnapshot? target = null;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.Role != JobRole.Tank
                || !PartyQuery.IsAllyReachable(frame, member, maxRangeYalms)
                || (target is { } best && member.Slot >= best.Slot))
            {
                continue;
            }

            target = member;
        }

        return target is { } tank
            ? NamedCommandResult.Execute(IntentBuild.Ogcd(shirkAction.Key, target: ActionTarget.ForObjectId(tank.ObjectId)).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
            : NamedCommandResult.Rejected;
    }

    /// <summary>
    /// 执行指向友方的单体减伤/支援能力技命令：支持可选 <c>target</c> 参数（<c>auto</c>/<c>cotank</c>/<c>boss_target</c>/<c>mt</c>/<c>st</c>）。
    /// </summary>
    public static NamedCommandResult ExecuteAllyMitigation(
        ICombatFrame frame,
        in ActionCatalogEntry action,
        float maxRangeYalms,
        JobId expectedJob,
        byte actionMinLevel = 1,
        byte minLevel = 1,
        byte maxLevel = 100,
        bool preferTankAndSelfFallback = false,
        INamedCommandContext? context = null,
        bool preferCoTankFallback = false)
    {
        if (!RoutineGuard.TryActiveLevel(frame, expectedJob, minLevel, maxLevel, out var level)
            || level < actionMinLevel)
        {
            return NamedCommandResult.Rejected;
        }

        var ready = preferTankAndSelfFallback
            ? ActionReadyQuery.IsOffCooldownForCommand(frame, action)
            : FrameQuery.ActionReadyForExplicitTarget(frame, action.Key);
        if (!ready)
            return NamedCommandResult.Rejected;

        var mode = AllyMitigationTargetMode.Auto;
        if (context is not null && context.TryGetArgument("target", out var targetArg))
        {
            if (targetArg.Kind != TimelineValueKind.Utf8String
                || targetArg.Utf8String is not { } rawMode
                || !TryParseAllyTargetMode(rawMode, out mode))
            {
                return NamedCommandResult.Rejected;
            }
        }

        switch (mode)
        {
            case AllyMitigationTargetMode.Mt:
                if (TryFindPartyPositionAlly(frame, maxRangeYalms, PartyPosition.MT, out var mt))
                    return ExecuteAllyTarget(action.Key, ActionTarget.ForObjectId(mt.ObjectId));
                if (TryResolveBossTarget(frame, maxRangeYalms, preferTankAndSelfFallback, out var mtFallback))
                    return ExecuteAllyTarget(action.Key, mtFallback);
                return TryFindLowestHpCoTank(frame, maxRangeYalms, out var mtCoTank)
                    ? ExecuteAllyTarget(action.Key, ActionTarget.ForObjectId(mtCoTank.ObjectId))
                    : NamedCommandResult.Rejected;

            case AllyMitigationTargetMode.St:
                if (TryFindPartyPositionAlly(frame, maxRangeYalms, PartyPosition.ST, out var st))
                    return ExecuteAllyTarget(action.Key, ActionTarget.ForObjectId(st.ObjectId));
                if (TryResolveBossTarget(frame, maxRangeYalms, preferTankAndSelfFallback, out var stFallback))
                    return ExecuteAllyTarget(action.Key, stFallback);
                return TryFindLowestHpCoTank(frame, maxRangeYalms, out var stCoTank)
                    ? ExecuteAllyTarget(action.Key, ActionTarget.ForObjectId(stCoTank.ObjectId))
                    : NamedCommandResult.Rejected;

            case AllyMitigationTargetMode.CoTank:
                return TryFindLowestHpCoTank(frame, maxRangeYalms, out var coTank)
                    ? ExecuteAllyTarget(action.Key, ActionTarget.ForObjectId(coTank.ObjectId))
                    : NamedCommandResult.Rejected;

            case AllyMitigationTargetMode.BossTarget:
                return TryResolveBossTarget(frame, maxRangeYalms, preferTankAndSelfFallback, out var bossAlly)
                    ? ExecuteAllyTarget(action.Key, bossAlly)
                    : NamedCommandResult.Rejected;

            default:
                if (TryResolveExplicitAlly(frame, maxRangeYalms, preferTankAndSelfFallback, out var explicitTarget))
                    return ExecuteAllyTarget(action.Key, explicitTarget);

                if (preferCoTankFallback)
                {
                    if (TryFindLowestHpCoTank(frame, maxRangeYalms, out var autoCoTank))
                        return ExecuteAllyTarget(action.Key, ActionTarget.ForObjectId(autoCoTank.ObjectId));
                    return TryFindLowestHpAlly(frame, maxRangeYalms, requireKnownHpPercent: true, out var fallbackAlly)
                        ? ExecuteAllyTarget(action.Key, ActionTarget.ForObjectId(fallbackAlly.ObjectId))
                        : NamedCommandResult.Rejected;
                }

                if (preferTankAndSelfFallback)
                {
                    if (TryResolveBossTarget(frame, maxRangeYalms, allowSelf: true, out var autoBossAlly))
                        return ExecuteAllyTarget(action.Key, autoBossAlly);
                    return ExecuteAllyTarget(action.Key, ActionTarget.Self);
                }

                return TryFindLowestHpAlly(frame, maxRangeYalms, requireKnownHpPercent: true, out var chosen)
                    ? ExecuteAllyTarget(action.Key, ActionTarget.ForObjectId(chosen.ObjectId))
                    : NamedCommandResult.Rejected;
        }
    }

    private static NamedCommandResult ExecuteAllyTarget(ActionCatalogKey key, ActionTarget target) =>
        NamedCommandResult.Execute(IntentBuild.Ogcd(key, target: target).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });

    private static bool TryParseAllyTargetMode(string raw, out AllyMitigationTargetMode mode)
    {
        if (string.Equals(raw, "auto", StringComparison.OrdinalIgnoreCase))
        {
            mode = AllyMitigationTargetMode.Auto;
            return true;
        }
        if (string.Equals(raw, "cotank", StringComparison.OrdinalIgnoreCase))
        {
            mode = AllyMitigationTargetMode.CoTank;
            return true;
        }
        if (string.Equals(raw, "boss_target", StringComparison.OrdinalIgnoreCase))
        {
            mode = AllyMitigationTargetMode.BossTarget;
            return true;
        }
        if (string.Equals(raw, "mt", StringComparison.OrdinalIgnoreCase))
        {
            mode = AllyMitigationTargetMode.Mt;
            return true;
        }
        if (string.Equals(raw, "st", StringComparison.OrdinalIgnoreCase))
        {
            mode = AllyMitigationTargetMode.St;
            return true;
        }

        mode = default;
        return false;
    }

    private static bool TryResolveExplicitAlly(
        ICombatFrame frame,
        float maxRangeYalms,
        bool allowSelf,
        out ActionTarget target)
    {
        if (frame.CurrentTarget.ObjectId is { } explicitTarget)
        {
            if (explicitTarget == frame.Player.ObjectId)
            {
                if (allowSelf)
                {
                    target = ActionTarget.Self;
                    return true;
                }
            }
            else
            {
                foreach (ref readonly var member in frame.Party.Span)
                {
                    if (member.ObjectId == explicitTarget && PartyQuery.IsAllyReachable(frame, member, maxRangeYalms))
                    {
                        target = ActionTarget.ForObjectId(member.ObjectId);
                        return true;
                    }
                }
            }
        }

        target = default;
        return false;
    }

    private static bool TryFindPartyPositionAlly(
        ICombatFrame frame,
        float maxRangeYalms,
        PartyPosition position,
        out PartyMemberSnapshot chosen)
    {
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ResolvedPartyPosition == position
                && member.CurrentHp is > 0
                && PartyQuery.IsAllyReachable(frame, member, maxRangeYalms))
            {
                chosen = member;
                return true;
            }
        }

        chosen = default;
        return false;
    }

    private static bool TryFindLowestHpCoTank(
        ICombatFrame frame,
        float maxRangeYalms,
        out PartyMemberSnapshot chosen)
    {
        PartyMemberSnapshot? best = null;
        var lowestHp = int.MaxValue;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.Role != JobRole.Tank
                || member.CurrentHp is not > 0
                || !PartyQuery.IsAllyReachable(frame, member, maxRangeYalms))
            {
                continue;
            }

            var hp = FrameQuery.HpPercent(member) ?? 100;
            if (best is null || hp < lowestHp || (hp == lowestHp && member.Slot < best.Value.Slot))
            {
                best = member;
                lowestHp = hp;
            }
        }

        if (best is { } result)
        {
            chosen = result;
            return true;
        }

        chosen = default;
        return false;
    }

    private static bool TryFindLowestHpAlly(
        ICombatFrame frame,
        float maxRangeYalms,
        bool requireKnownHpPercent,
        out PartyMemberSnapshot chosen)
    {
        PartyMemberSnapshot? best = null;
        var lowestHp = int.MaxValue;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.CurrentHp is not > 0 || !PartyQuery.IsAllyReachable(frame, member, maxRangeYalms))
                continue;

            int hp;
            if (requireKnownHpPercent)
            {
                if (FrameQuery.HpPercent(member) is not { } known)
                    continue;
                hp = known;
            }
            else
            {
                hp = FrameQuery.HpPercent(member) ?? 100;
            }

            if (best is null || hp < lowestHp || (hp == lowestHp && member.Slot < best.Value.Slot))
            {
                best = member;
                lowestHp = hp;
            }
        }

        if (best is { } result)
        {
            chosen = result;
            return true;
        }

        chosen = default;
        return false;
    }

    private static bool TryResolveBossTarget(
        ICombatFrame frame,
        float maxRangeYalms,
        bool allowSelf,
        out ActionTarget target)
    {
        ulong bossTargetId = 0;
        if (frame.CurrentTarget.ObjectId is not null
            && FrameQuery.TryCurrentEntity(frame, out var current)
            && current is { IsHostile: true, IsDead: false, CurrentTargetObjectId: > 0 and var curAggro })
        {
            bossTargetId = curAggro;
        }
        else
        {
            var bestDist = float.MaxValue;
            foreach (ref readonly var entity in frame.Entities.Span)
            {
                if (entity is not { IsHostile: true, IsBoss: true, IsDead: false, CurrentTargetObjectId: > 0 and var aggro })
                    continue;

                var dist = FrameQuery.HitboxDistanceYalms(frame.Player, entity) ?? float.MaxValue;
                if (bossTargetId == 0 || dist < bestDist)
                {
                    bossTargetId = aggro;
                    bestDist = dist;
                }
            }
        }

        if (bossTargetId != 0)
        {
            if (bossTargetId == frame.Player.ObjectId)
            {
                if (allowSelf)
                {
                    target = ActionTarget.Self;
                    return true;
                }
            }
            else
            {
                foreach (ref readonly var member in frame.Party.Span)
                {
                    if (member.ObjectId == bossTargetId
                        && member.CurrentHp is > 0
                        && PartyQuery.IsAllyReachable(frame, member, maxRangeYalms))
                    {
                        target = ActionTarget.ForObjectId(member.ObjectId);
                        return true;
                    }
                }
            }
        }

        if (TryFindLowestHpCoTank(frame, maxRangeYalms, out var fallbackTank))
        {
            target = ActionTarget.ForObjectId(fallbackTank.ObjectId);
            return true;
        }

        if (TryFindLowestHpAlly(frame, maxRangeYalms, requireKnownHpPercent: false, out var fallbackAlly))
        {
            target = ActionTarget.ForObjectId(fallbackAlly.ObjectId);
            return true;
        }

        target = default;
        return false;
    }
}
