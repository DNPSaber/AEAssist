using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Paladin;
using static AEAssist.ACR.PaladinAI.PaladinPolicy;
using static AEAssist4.Jobs.Paladin.PaladinActions;
using static AEAssist4.Jobs.Paladin.PaladinJobFacts;

namespace AEAssist.ACR.PaladinAI;

/// <summary>骑士 GCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class PaladinGcdRules
{
    private const long ShieldLobLeadMs = 500;
    private const long HolySpiritLeadMs = 1_500;

    internal static readonly PriorityRule<PaladinGcdContext>[] ConfiteorBladeRules =
    [
        new("pld.gcd.requiescat-urgent", GcdRequiescatUrgent),
        new("pld.gcd.expiring-procs", GcdExpiringProcs),
        new("pld.gcd.blade-combo", GcdBladeCombo),
    ];

    internal static readonly PriorityRule<PaladinGcdContext>[] AtonementAndHolySpiritRules =
    [
        new("pld.gcd.dump-window", GcdDumpWindow),
        new("pld.gcd.burst-spenders", GcdBurstSpenders),
        new("pld.gcd.filler-spenders", GcdFillerSpenders),
    ];

    internal static readonly PriorityRule<PaladinGcdContext>[] BaseComboAndShieldLobRules =
    [
        new("pld.gcd.combo", GcdCombo),
        new("pld.gcd.ranged-fallback", GcdRangedFallback),
    ];

    internal static readonly PriorityPhase<PaladinGcdContext>[] Phases =
    [
        PriorityPhase<PaladinGcdContext>.Rule("pld.gcd.channel-guard", ChannelGuardRule),
        PriorityPhase<PaladinGcdContext>.Rule("pld.gcd.countdown-pull", GcdCountdownPull, CanEvaluateCountdownPull),
        PriorityPhase<PaladinGcdContext>.Rule("pld.gcd.auto-clemency", GcdAutoClemency, CanEvaluateAutoClemency),
        PriorityPhase<PaladinGcdContext>.Table(null, ConfiteorBladeRules),
        PriorityPhase<PaladinGcdContext>.Table(CanEvaluateAtonementOrHolySpirit, AtonementAndHolySpiritRules),
        PriorityPhase<PaladinGcdContext>.Table(null, BaseComboAndShieldLobRules),
    ];

    /// <summary>按分层优先级阶段评估骑士 GCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in PaladinGcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases(Phases, in ctx, out matchedRuleId);

    private static bool CanEvaluateCountdownPull(in PaladinGcdContext ctx) =>
        ctx.Frame.ExecutionWindow.PrePullOpenMs is > 0;

    private static bool CanEvaluateAutoClemency(in PaladinGcdContext ctx) =>
        SettingQuery.ReadBoolOrDefault(ctx.Context, PaladinSettings.AutoClemency, false);

    private static bool CanEvaluateAtonementOrHolySpirit(in PaladinGcdContext ctx) =>
        ctx.RequiescatStacks > 0
        || HasStatus(ctx.Frame, GoringBladeReadyStatus)
        || HasStatus(ctx.Frame, DivineMightStatus)
        || HasStatus(ctx.Frame, SepulchreReadyStatus)
        || HasStatus(ctx.Frame, SupplicationReadyStatus)
        || HasStatus(ctx.Frame, AtonementReadyStatus)
        || ctx.FightRemainingMs <= 6 * ctx.GcdMs
        || ctx.DowntimeInMs <= 4 * ctx.GcdMs;

    // 武装戍卫通道引导锁：引导期间或刚提交尚未落地时挂起当前 lane，防止打断引导。
    private static ResolverResult ChannelGuardRule(in PaladinGcdContext ctx) =>
        ChannelGuard.HoldIfChannelingOrStarting(ctx.Frame, ChannelGuard.PaladinPassageOfArmsStatus, PassageOfArms.Key)
        ?? ResolverResult.NoDecision;

    private static ResolverResult GcdCountdownPull(in PaladinGcdContext ctx)
    {
        if (ctx.Frame.ExecutionWindow.PrePullOpenMs is not (> 0 and { } countdown))
            return ResolverResult.NoDecision;

        if (!TargetQuery.IsBossOrHighEndTarget(ctx.Frame, ctx.Target))
            return ResolverResult.StopLane;

        if (ctx.Level >= HolySpiritLevel
            && !FrameQuery.CannotHardcast(ctx.Frame)
            && countdown <= HolySpiritLeadMs
            && ReadyOnTarget(ctx.Frame, HolySpirit, ctx.Target, ctx.WithinSpellRange))
            return IntentBuild.Gcd(HolySpirit.Key, ctx.Hostile, prePull: true);

        if (countdown <= ShieldLobLeadMs
            && ReadyOnTarget(ctx.Frame, ShieldLob, ctx.Target, ctx.WithinRangedReach))
            return IntentBuild.Gcd(ShieldLob.Key, ctx.Hostile, prePull: true);

        return ResolverResult.StopLane;
    }

    private static ResolverResult GcdAutoClemency(in PaladinGcdContext ctx)
    {
        if (!SettingQuery.ReadBoolOrDefault(ctx.Context, PaladinSettings.AutoClemency, false)
            || FrameQuery.CannotHardcast(ctx.Frame)
            || ctx.Level < ClemencyLevel
            || ctx.Frame.Player.CurrentMp is not >= 2_000
            || FrameQuery.HpPercent(ctx.Frame.Player) is not { } hp
            || (hp > 30 && (hp > 50 || !AllPartyHealersDead(ctx.Frame)))
            || ctx.Frame.Player.ObjectId == 0
            || !Ready(ctx.Frame, Clemency)
            || !TargetQuery.CanReach(ctx.Frame, Clemency.Key, ctx.Frame.Player.ObjectId, withinGeometryRange: true))
        {
            return ResolverResult.NoDecision;
        }

        return IntentBuild.Gcd(Clemency.Key, ActionTarget.Self);
    }

    private static ResolverResult GcdRequiescatUrgent(in PaladinGcdContext ctx)
    {
        if (ctx.RequiescatStacks <= 0 || ctx.RequiescatRemainingMs > ctx.RequiescatStacks * ctx.GcdMs + ProcMarginMs)
            return ResolverResult.NoDecision;

        return TryPickBladeCombo(in ctx, out var blade)
            ? blade
            : TryPickRequiescatSpell(in ctx, out var spell)
                ? spell
                : ResolverResult.NoDecision;
    }

    private static ResolverResult GcdExpiringProcs(in PaladinGcdContext ctx)
    {
        var urgentThreshold = ctx.GcdMs + ProcMarginMs;

        if (ctx.Hits < 4
            && HasStatus(ctx.Frame, GoringBladeReadyStatus)
            && Remaining(ctx.Frame, GoringBladeReadyStatus) <= urgentThreshold
            && ReadyOnTarget(ctx.Frame, GoringBlade, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(GoringBlade.Key, ctx.Hostile);

        if (HasStatus(ctx.Frame, DivineMightStatus)
            && Remaining(ctx.Frame, DivineMightStatus) <= urgentThreshold
            && TryPickDivineMightSpell(in ctx, out var dm))
            return dm;

        if (ctx.Hits < 3
            && HasStatus(ctx.Frame, SepulchreReadyStatus)
            && Remaining(ctx.Frame, SepulchreReadyStatus) <= urgentThreshold
            && ReadyOnTarget(ctx.Frame, Sepulchre, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(Sepulchre.Key, ctx.Hostile);

        if (ctx.Hits < 3
            && HasStatus(ctx.Frame, SupplicationReadyStatus)
            && Remaining(ctx.Frame, SupplicationReadyStatus) <= urgentThreshold
            && ReadyOnTarget(ctx.Frame, Supplication, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(Supplication.Key, ctx.Hostile);

        if (ctx.Hits < 3
            && HasStatus(ctx.Frame, AtonementReadyStatus)
            && Remaining(ctx.Frame, AtonementReadyStatus) <= urgentThreshold
            && ReadyOnTarget(ctx.Frame, Atonement, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(Atonement.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdBladeCombo(in PaladinGcdContext ctx)
    {
        // 悔罪会覆盖暴乱剑连击段；若当前握有暴乱剑连击且无任何会被覆盖的预备状态、安魂余量充足，先交王权剑保连击并续预备。
        if (ctx.Hits < 3
            && ctx.Level >= RoyalAuthorityLevel
            && ActiveCombo(ctx.Frame) == RiotBlade.CanonicalId
            && HasStatus(ctx.Frame, ConfiteorReadyStatus)
            && !HasStatus(ctx.Frame, DivineMightStatus)
            && !HasStatus(ctx.Frame, AtonementReadyStatus)
            && !HasStatus(ctx.Frame, SupplicationReadyStatus)
            && !HasStatus(ctx.Frame, SepulchreReadyStatus)
            && ctx.RequiescatRemainingMs > (ctx.RequiescatStacks + 1) * ctx.GcdMs + ProcMarginMs
            && ReadyOnTarget(ctx.Frame, RageOfHalone, ctx.Target, ctx.WithinMeleeRange))
        {
            return WeaponSkill(RageOfHalone, ctx.Hostile);
        }

        return TryPickBladeCombo(in ctx, out var result) ? result : ResolverResult.NoDecision;
    }

    private static ResolverResult GcdDumpWindow(in PaladinGcdContext ctx)
    {
        var mini = PaladinMicroRollout.FromGcdContext(in ctx);
        var dumpAny = PaladinMicroRollout.ShouldDumpBeforeFightEnd(in mini);
        var dumpDowntime = ctx.DowntimeSoon;
        if (!dumpAny && !dumpDowntime && !PaladinMicroRollout.ShouldHardcastHolySpiritInEndWindow(in mini))
            return ResolverResult.NoDecision;

        if ((dumpAny || dumpDowntime) && ctx.Hits < 4
            && HasStatus(ctx.Frame, GoringBladeReadyStatus)
            && (dumpAny || Remaining(ctx.Frame, GoringBladeReadyStatus) <= 18_000)
            && ReadyOnTarget(ctx.Frame, GoringBlade, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(GoringBlade.Key, ctx.Hostile);

        if ((dumpAny || dumpDowntime)
            && ctx.RequiescatStacks > 0
            && (dumpAny || ctx.RequiescatRemainingMs <= 18_000)
            && TryPickRequiescatSpell(in ctx, out var reqSpell))
            return reqSpell;

        if ((dumpAny || dumpDowntime) && ctx.Hits < 3
            && HasStatus(ctx.Frame, SepulchreReadyStatus)
            && (dumpAny || Remaining(ctx.Frame, SepulchreReadyStatus) <= 18_000)
            && ReadyOnTarget(ctx.Frame, Sepulchre, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(Sepulchre.Key, ctx.Hostile);

        if ((dumpAny || dumpDowntime)
            && HasStatus(ctx.Frame, DivineMightStatus)
            && (dumpAny || Remaining(ctx.Frame, DivineMightStatus) <= 18_000)
            && TryPickDivineMightSpell(in ctx, out var dm))
            return dm;

        if ((dumpAny || dumpDowntime) && ctx.Hits < 3
            && HasStatus(ctx.Frame, SupplicationReadyStatus)
            && (dumpAny || Remaining(ctx.Frame, SupplicationReadyStatus) <= 18_000)
            && ReadyOnTarget(ctx.Frame, Supplication, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(Supplication.Key, ctx.Hostile);

        if ((dumpAny || dumpDowntime) && ctx.Hits < 3
            && HasStatus(ctx.Frame, AtonementReadyStatus)
            && (dumpAny || Remaining(ctx.Frame, AtonementReadyStatus) <= 18_000)
            && ReadyOnTarget(ctx.Frame, Atonement, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(Atonement.Key, ctx.Hostile);

        if (PaladinMicroRollout.ShouldHardcastHolySpiritInEndWindow(in mini)
            && ReadyOnTarget(ctx.Frame, HolySpirit, ctx.Target, ctx.WithinSpellRange))
            return IntentBuild.Gcd(HolySpirit.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdBurstSpenders(in PaladinGcdContext ctx)
    {
        var burstRemaining = ctx.BurstClock.RemainingMs;
        if (ctx.FightOrFlightRemainingMs <= 0 && burstRemaining <= ProcMarginMs)
            return ResolverResult.NoDecision;

        if (ctx.Hits < 4
            && HasStatus(ctx.Frame, GoringBladeReadyStatus)
            && ReadyOnTarget(ctx.Frame, GoringBlade, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(GoringBlade.Key, ctx.Hostile);

        // 神圣魔法效果提高与安魂祈祷并存时游戏优先耗前者；若仍在安魂期且无悔罪连击，先清掉神圣魔法效果提高或直接打安魂圣灵/圣环。
        if (ctx.RequiescatStacks > 0 && TryPickRequiescatSpell(in ctx, out var reqSpell))
            return reqSpell;

        // 94 级起葬送剑高于强化圣灵。能在战逃内接完且神圣魔法效果提高不会过期时，先推进赎罪连。
        var stepsToSepulchre = HasStatus(ctx.Frame, SepulchreReadyStatus) ? 0
            : HasStatus(ctx.Frame, SupplicationReadyStatus) ? 1 : 2;
        var next = stepsToSepulchre switch { 0 => Sepulchre, 1 => Supplication, _ => Atonement };
        var chainReady = ctx.Hits < 3
            && (stepsToSepulchre < 2 || HasStatus(ctx.Frame, AtonementReadyStatus))
            && ReadyOnTarget(ctx.Frame, next, ctx.Target, ctx.WithinMeleeRange);
        var burstRemainingMs = ctx.FightOrFlightRemainingMs > 0 ? ctx.FightOrFlightRemainingMs : burstRemaining;
        var prioritizeChain = chainReady
            && PaladinActionTable.SepulchrePotency(ctx.Level) > PaladinActionTable.HolySpiritDivineMightPotency(ctx.Level)
            && burstRemainingMs > stepsToSepulchre * ctx.GcdMs + ProcMarginMs
            && Remaining(ctx.Frame, DivineMightStatus) > (stepsToSepulchre + 1) * ctx.GcdMs + ProcMarginMs;
        if (!prioritizeChain && HasStatus(ctx.Frame, DivineMightStatus) && TryPickDivineMightSpell(in ctx, out var dm))
            return dm;

        return chainReady ? IntentBuild.Gcd(next.Key, ctx.Hostile) : ResolverResult.NoDecision;
    }

    private static ResolverResult GcdFillerSpenders(in PaladinGcdContext ctx)
    {
        if (ctx.BurstTransitionPending)
            return ResolverResult.NoDecision;

        if (ctx.RequiescatStacks > 0 && TryPickRequiescatSpell(in ctx, out var reqSpell))
            return reqSpell;

        var combo = ActiveCombo(ctx.Frame);
        var nextFinishesSingleCombo = combo == RiotBlade.CanonicalId && ctx.Level >= DivineMagicMasteryLevel;
        var nextFinishesAreaCombo = combo == TotalEclipse.CanonicalId && ctx.Level >= HolyCircleLevel && CanContinueAreaCombo(in ctx) && Ready(ctx.Frame, Prominence);
        var aboutToOverwrite = nextFinishesSingleCombo || nextFinishesAreaCombo;

        // 战逃反应或团辅即将就绪时（最多提前 5 GCD），只要不覆盖王权剑/日珥斩赋予的新预备，就把高威力葬送剑、祈告剑与神圣魔法效果提高留进爆发。
        var poolHorizonMs = 5 * ctx.GcdMs;
        var fofWaitMs = !ctx.Frame.BurstDisabled && ctx.FightOrFlightRemainingMs <= 0
            ? CooldownRemaining(ctx.Frame, FightOrFlight)
            : long.MaxValue;
        var raidWaitMs = ctx.BurstClock.ExpectedInMs ?? long.MaxValue;
        var holdWaitMs = Math.Min(fofWaitMs, raidWaitMs);
        var holdHighProcForBurst = !aboutToOverwrite && !ctx.DumpBeforeFightEnd && !ctx.DowntimeSoon && holdWaitMs <= poolHorizonMs;

        if (ctx.Hits < 4
            && HasStatus(ctx.Frame, GoringBladeReadyStatus)
            && (!holdHighProcForBurst || !CanCarryPastBurst(ctx.Frame, GoringBladeReadyStatus, holdWaitMs, ctx.GcdMs))
            && ReadyOnTarget(ctx.Frame, GoringBlade, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(GoringBlade.Key, ctx.Hostile);

        if (ctx.Hits < 3
            && HasStatus(ctx.Frame, SepulchreReadyStatus)
            && (!holdHighProcForBurst || !CanCarryPastBurst(ctx.Frame, SepulchreReadyStatus, holdWaitMs, ctx.GcdMs))
            && ReadyOnTarget(ctx.Frame, Sepulchre, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(Sepulchre.Key, ctx.Hostile);

        if (HasStatus(ctx.Frame, DivineMightStatus)
            && (!ctx.WithinMeleeRange || (!holdHighProcForBurst && Remaining(ctx.Frame, DivineMightStatus) <= 2 * ctx.GcdMs + ProcMarginMs))
            && TryPickDivineMightSpell(in ctx, out var dm))
            return dm;

        if (ctx.Hits < 3
            && HasStatus(ctx.Frame, SupplicationReadyStatus)
            && (!holdHighProcForBurst || !CanCarryPastBurst(ctx.Frame, SupplicationReadyStatus, holdWaitMs, ctx.GcdMs))
            && (!aboutToOverwrite || HasStatus(ctx.Frame, AtonementReadyStatus) || nextFinishesSingleCombo)
            && ReadyOnTarget(ctx.Frame, Supplication, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(Supplication.Key, ctx.Hostile);

        if (ctx.Hits < 3
            && HasStatus(ctx.Frame, AtonementReadyStatus)
            && ReadyOnTarget(ctx.Frame, Atonement, ctx.Target, ctx.WithinMeleeRange))
            return IntentBuild.Gcd(Atonement.Key, ctx.Hostile);

        // 仅在下一步王权剑/日珥斩将刷新预备、2+ 目标顺劈或终战/停手临期时，消耗神圣魔法效果提高。
        if (HasStatus(ctx.Frame, DivineMightStatus)
            && (aboutToOverwrite || ctx.DumpBeforeFightEnd || ctx.DowntimeSoon || ctx.Hits >= 2)
            && (!holdHighProcForBurst || !CanCarryPastBurst(ctx.Frame, DivineMightStatus, holdWaitMs, ctx.GcdMs))
            && TryPickDivineMightSpell(in ctx, out var antiOverwriteDm))
            return antiOverwriteDm;

        return ResolverResult.NoDecision;
    }

    private static ResolverResult GcdCombo(in PaladinGcdContext ctx)
    {
        if (ctx.BurstTransitionPending)
            return ResolverResult.NoDecision;

        var combo = ActiveCombo(ctx.Frame);
        if (CanContinueAreaCombo(in ctx) && combo == TotalEclipse.CanonicalId && Ready(ctx.Frame, Prominence))
            return WeaponSkill(Prominence, ctx.Hostile);

        if (ShouldUseAreaCombo(in ctx) && Ready(ctx.Frame, TotalEclipse))
            return WeaponSkill(TotalEclipse, ctx.Hostile);

        if (combo == RiotBlade.CanonicalId && ReadyOnTarget(ctx.Frame, RageOfHalone, ctx.Target, ctx.WithinMeleeRange))
            return WeaponSkill(RageOfHalone, ctx.Hostile);

        if (combo == FastBlade.CanonicalId && ReadyOnTarget(ctx.Frame, RiotBlade, ctx.Target, ctx.WithinMeleeRange))
            return WeaponSkill(RiotBlade, ctx.Hostile);

        return ReadyOnTarget(ctx.Frame, FastBlade, ctx.Target, ctx.WithinMeleeRange)
            ? WeaponSkill(FastBlade, ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult GcdRangedFallback(in PaladinGcdContext ctx)
    {
        if (ctx.BurstTransitionPending)
            return ResolverResult.NoDecision;

        if (HasStatus(ctx.Frame, DivineMightStatus) && TryPickDivineMightSpell(in ctx, out var dm))
            return dm;

        if (!FrameQuery.CannotHardcast(ctx.Frame) && ReadyOnTarget(ctx.Frame, HolySpirit, ctx.Target, ctx.WithinSpellRange))
            return IntentBuild.Gcd(HolySpirit.Key, ctx.Hostile);

        return ctx.AllowShieldLob && ReadyOnTarget(ctx.Frame, ShieldLob, ctx.Target, ctx.WithinRangedReach)
            ? IntentBuild.Gcd(ShieldLob.Key, ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    private static bool TryPickBladeCombo(in PaladinGcdContext ctx, out ResolverResult result)
    {
        if (ReadyOnTarget(ctx.Frame, BladeOfValor, ctx.Target, ctx.WithinSpellRange))
        {
            result = IntentBuild.Gcd(BladeOfValor.Key, ctx.Hostile);
            return true;
        }
        if (ReadyOnTarget(ctx.Frame, BladeOfTruth, ctx.Target, ctx.WithinSpellRange))
        {
            result = IntentBuild.Gcd(BladeOfTruth.Key, ctx.Hostile);
            return true;
        }
        if (ReadyOnTarget(ctx.Frame, BladeOfFaith, ctx.Target, ctx.WithinSpellRange))
        {
            result = IntentBuild.Gcd(BladeOfFaith.Key, ctx.Hostile);
            return true;
        }
        if (HasStatus(ctx.Frame, ConfiteorReadyStatus)
            && ReadyOnTarget(ctx.Frame, Confiteor, ctx.Target, ctx.WithinSpellRange))
        {
            result = IntentBuild.Gcd(Confiteor.Key, ctx.Hostile);
            return true;
        }

        result = ResolverResult.NoDecision;
        return false;
    }

    private static bool TryPickDivineMightSpell(in PaladinGcdContext ctx, out ResolverResult result)
    {
        if (ctx.Hits >= 2
            && ctx.Hits * PaladinActionTable.HolyCircleDivineMightPotency > PaladinActionTable.HolySpiritDivineMightPotency(ctx.Level)
            && Ready(ctx.Frame, HolyCircle))
        {
            result = IntentBuild.Gcd(HolyCircle.Key, ActionTarget.Self);
            return true;
        }

        if (ReadyOnTarget(ctx.Frame, HolySpirit, ctx.Target, ctx.WithinSpellRange))
        {
            result = IntentBuild.Gcd(HolySpirit.Key, ctx.Hostile);
            return true;
        }

        if (ctx.Hits >= 2 && Ready(ctx.Frame, HolyCircle))
        {
            result = IntentBuild.Gcd(HolyCircle.Key, ActionTarget.Self);
            return true;
        }

        result = ResolverResult.NoDecision;
        return false;
    }

    private static bool TryPickRequiescatSpell(in PaladinGcdContext ctx, out ResolverResult result)
    {
        if (ctx.Hits >= 2
            && ctx.Hits * PaladinActionTable.HolyCircleRequiescatPotency > PaladinActionTable.HolySpiritRequiescatPotency(ctx.Level)
            && Ready(ctx.Frame, HolyCircle))
        {
            result = IntentBuild.Gcd(HolyCircle.Key, ActionTarget.Self);
            return true;
        }

        if (ReadyOnTarget(ctx.Frame, HolySpirit, ctx.Target, ctx.WithinSpellRange))
        {
            result = IntentBuild.Gcd(HolySpirit.Key, ctx.Hostile);
            return true;
        }

        if (ctx.Hits >= 2 && Ready(ctx.Frame, HolyCircle))
        {
            result = IntentBuild.Gcd(HolyCircle.Key, ActionTarget.Self);
            return true;
        }

        result = ResolverResult.NoDecision;
        return false;
    }

    private static bool CanContinueAreaCombo(in PaladinGcdContext ctx) =>
        ctx.Hits >= 2
        || (ctx.Hits > 0
            && ctx.WithinMeleeRange
            && ctx.Target is { } target
            && !TargetQuery.IsBossOrHighEndTarget(ctx.Frame, in target));

    private static bool ShouldUseAreaCombo(in PaladinGcdContext ctx)
    {
        if (ctx.Hits >= 3)
            return true;
        if (ctx.Hits != 2)
            return false;
        return !ctx.WithinMeleeRange || ctx.Level < 94;
    }

    private static bool CanCarryPastBurst(ICombatFrame frame, uint statusId, long waitMs, long gcdMs) =>
        Remaining(frame, statusId) > waitMs + 6 * gcdMs + ProcMarginMs;

    private static bool AllPartyHealersDead(ICombatFrame frame)
    {
        var hasHealer = false;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.Role != JobRole.Healer
                && member.JobId is not (JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage))
            {
                continue;
            }

            hasHealer = true;
            if (member.IsDead != true && member.CurrentHp is not 0)
                return false;
        }

        return hasHealer;
    }
}
