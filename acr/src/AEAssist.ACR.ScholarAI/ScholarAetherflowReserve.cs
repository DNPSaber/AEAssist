using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Scholar.ScholarActions;
using static AEAssist4.Jobs.Scholar.ScholarJobFacts;

namespace AEAssist.ACR.ScholarAI;

/// <summary>能量吸收是否以及保留多少颗以太超流给治疗的策略模式。</summary>
internal enum ScholarAetherflowReserveMode : byte
{
    /// <summary>不保留，按纯输出节奏倾泻。</summary>
    Off,
    /// <summary>最多只保留 1 颗应急，不随压力加码；终战、转场与刷新前仍放行。</summary>
    One,
    /// <summary>平时全部留给治疗，安全且临近刷新时才使用能量吸收。</summary>
    Auto,
    /// <summary>快速清豆 QT 生效时不等刷新，仍为治疗让路。</summary>
    QuickDrain,
}

/// <summary>单次以太超流治疗储备判定的原因，供调试面板与规则解释使用。</summary>
internal enum ScholarAetherflowReserveReason : byte
{
    Disabled,
    FightEnding,
    Healthy,
    RefreshSoon,
    IncomingPartyDamage,
    IncomingTankBuster,
    GroupHurt,
    TankLow,
    SingleLow,
    FairyMissing,
    LowMana,
    Emergency,
    RaiseRecovery,
    QuickDrain,
}

/// <summary>单帧以太超流治疗储备判定结果（应保留层数与触发原因）。</summary>
internal readonly record struct ScholarAetherflowReserveDecision(int Stacks, ScholarAetherflowReserveReason Reason);

/// <summary>
/// 统一计算能量吸收的治疗储备。自动与快速清豆共用血线、复活及伤害预警保护。
/// </summary>
internal static class ScholarAetherflowReserve
{
    public const long RefreshReleaseMs = 5_000;
    public const long FightEndReleaseMs = 8_000;
    public const long DowntimeReleaseMs = 4_000;
    private const long PartyThreatHorizonMs = 10_000;
    private const long TankBusterHorizonMs = 5_000;
    private const long ThreatCooldownMarginMs = 1_500;
    private const int LowManaPercent = 40;

    /// <summary>读取以太超流冷却，未知或未解锁时不预测刷新。</summary>
    public static long CooldownMs(ICombatFrame frame) =>
        ActionReadyQuery.IsReady(frame, Aetherflow)
            ? 0L
            : FrameQuery.Action(frame, Aetherflow.Key) is
                { Availability: Availability.Available, IsUnlocked: true, CooldownRemainingMs: > 0 and var remaining }
                ? remaining
                : long.MaxValue;

    /// <summary>终战或即将转场时允许泄豆，不再为后续治疗保留；按当前层数与当前 GCD 预留单插倾泻窗口。</summary>
    public static bool ShouldDumpBeforeEnd(long fightRemainingMs, long nextDowntimeInMs, int stacks = 0, long gcdMs = 2_500)
    {
        var effectiveGcdMs = gcdMs > 0 ? gcdMs : 2_500L;
        var dumpWindowMs = stacks > 0 ? stacks * effectiveGcdMs + 1_000L : 0L;
        return fightRemainingMs <= Math.Max(FightEndReleaseMs, dumpWindowMs)
            || nextDowntimeInMs <= Math.Max(DowntimeReleaseMs, dumpWindowMs);
    }

    public static ScholarAetherflowReserveDecision Evaluate(
        ICombatFrame frame,
        HealerPartySnapshot allies,
        ScholarAetherflowReserveMode mode,
        int stacks,
        AcrTimelineView timeline,
        long timelineNowMs,
        long aetherflowCooldownMs,
        long fightRemainingMs,
        long nextDowntimeInMs)
    {
        if (mode == ScholarAetherflowReserveMode.Off)
            return new(0, ScholarAetherflowReserveReason.Disabled);
        var gcdMs = frame.ExecutionWindow.GcdDurationMs is > 0 and var duration ? duration : 2_500L;
        var refreshReleaseMs = Math.Max(RefreshReleaseMs, stacks * gcdMs + 1_000L);
        if (mode == ScholarAetherflowReserveMode.One)
        {
            if (ShouldDumpBeforeEnd(fightRemainingMs, nextDowntimeInMs, stacks, gcdMs))
                return new(0, ScholarAetherflowReserveReason.FightEnding);
            return aetherflowCooldownMs <= refreshReleaseMs
                ? new(0, ScholarAetherflowReserveReason.RefreshSoon)
                : new(1, ScholarAetherflowReserveReason.Healthy);
        }

        // 快照含自身与治疗范围内的存活队友。起身保护消失后仍要独立检查血线。
        foreach (ref readonly var ally in allies.Allies)
        {
            if (StatusQuery.HasActiveStatus(frame, ally.Id, HealerStatusQuery.TranscendentStatus))
                return new(AetherflowCap, ScholarAetherflowReserveReason.RaiseRecovery);
        }
        var lowest = allies.LowestWithoutLivingDead;
        if (allies.WalkingDead is not null || lowest is { Hp: <= ScholarHealing.LustrateEmergencyHp })
            return new(AetherflowCap, ScholarAetherflowReserveReason.Emergency);

        if (allies.HurtNearPlayer(FairyHealRadius, ScholarHealing.GroupAbilityHp) >= ScholarHealing.GroupSize)
            return new(AetherflowCap, ScholarAetherflowReserveReason.GroupHurt);
        if (allies.LowestTank is { Hp: <= ScholarHealing.TankSustainHp })
            return new(AetherflowCap, ScholarAetherflowReserveReason.TankLow);
        if (lowest is { Hp: <= ScholarHealing.SingleGcdHp })
            return new(AetherflowCap, ScholarAetherflowReserveReason.SingleLow);

        // 以太超流转好后还要有时间插入补豆，不能把伤害落地之后的刷新算作可用。
        var incomingHighParty = HealerThreatQuery.NextPartyDamage(
            frame,
            timeline,
            timelineNowMs,
            PartyThreatHorizonMs,
            out var partyImpactMs,
            TimelineEventSeverity.High,
            minLeadMs: 0);
        if (incomingHighParty is not null && aetherflowCooldownMs > partyImpactMs - ThreatCooldownMarginMs)
            return new(AetherflowCap, ScholarAetherflowReserveReason.IncomingPartyDamage);

        var incomingTankBuster = HealerThreatQuery.TryFindIncomingTankBuster(
            frame,
            timeline,
            timelineNowMs,
            TankBusterHorizonMs,
            HealRange,
            out _,
            out var busterImpactMs,
            out _,
            minLeadMs: 0);
        if (incomingTankBuster && aetherflowCooldownMs > busterImpactMs - ThreatCooldownMarginMs)
            return new(AetherflowCap, ScholarAetherflowReserveReason.IncomingTankBuster);

        if (mode == ScholarAetherflowReserveMode.QuickDrain)
            return new(0, ScholarAetherflowReserveReason.QuickDrain);
        if (aetherflowCooldownMs <= refreshReleaseMs)
            return new(0, ScholarAetherflowReserveReason.RefreshSoon);

        var gauge = frame.JobGauge?.Scholar;
        var seraphActive = gauge is { SeraphRemainingMs: > 0 };
        var fairyUnavailable = !seraphActive
            && !ScholarPolicy.HasStatus(frame, frame.Player.ObjectId, SeraphismStatus)
            && (gauge is { HasPet: false } || ScholarPolicy.HasStatus(frame, frame.Player.ObjectId, DissipationStatus));
        if (fairyUnavailable)
            return new(AetherflowCap, ScholarAetherflowReserveReason.FairyMissing);
        if (IsLowMana(frame))
            return new(AetherflowCap, ScholarAetherflowReserveReason.LowMana);

        return new(AetherflowCap, ScholarAetherflowReserveReason.Healthy);
    }

    private static bool IsLowMana(ICombatFrame frame)
    {
        if (frame.Player.CurrentMp is not { } currentMp || frame.Player.MaxMp is not { } maxMp || maxMp == 0)
            return false;
        return (ulong)currentMp * 100 <= (ulong)maxMp * LowManaPercent;
    }
}
