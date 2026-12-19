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
    /// <summary>按队伍压力自动保留 1/2/3 颗。</summary>
    Auto,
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
}

/// <summary>单帧以太超流治疗储备判定结果（应保留层数与触发原因）。</summary>
internal readonly record struct ScholarAetherflowReserveDecision(int Stacks, ScholarAetherflowReserveReason Reason);

/// <summary>
/// 把能量吸收倾泻约束在治疗储备之上的纯值策略：统一处理模式、血量压力、预警威胁与以太超流冷却，
/// 并在终战/转场或刷新前 5 秒放行，避免为了保豆牺牲刷新节奏。
/// </summary>
internal static class ScholarAetherflowReserve
{
    public const long RefreshReleaseMs = 5_000;
    public const long FightEndReleaseMs = 8_000;
    public const long DowntimeReleaseMs = 4_000;
    private const long PartyThreatHorizonMs = 10_000;
    private const long TankBusterHorizonMs = 5_000;
    private const long ThreatCooldownMarginMs = 1_500;
    private const long ThreatCooldownCapMs = 12_000;
    private const int LowManaPercent = 40;

    /// <summary>读取以太超流冷却：就绪返回 0，动作缺失返回最大值。</summary>
    public static long CooldownMs(ICombatFrame frame) =>
        ActionReadyQuery.IsReady(frame, Aetherflow)
            ? 0L
            : FrameQuery.Action(frame, Aetherflow.Key)?.CooldownRemainingMs ?? long.MaxValue;

    /// <summary>终战或即将转场时允许泄豆，不再为后续治疗保留。</summary>
    public static bool ShouldDumpBeforeEnd(long fightRemainingMs, long nextDowntimeInMs) =>
        fightRemainingMs <= FightEndReleaseMs || nextDowntimeInMs <= DowntimeReleaseMs;

    public static ScholarAetherflowReserveDecision Evaluate(
        ICombatFrame frame,
        HealerPartySnapshot allies,
        ScholarAetherflowReserveMode mode,
        AcrTimelineView timeline,
        long timelineNowMs,
        long aetherflowCooldownMs,
        long fightRemainingMs,
        long nextDowntimeInMs)
    {
        if (mode == ScholarAetherflowReserveMode.Off)
            return new(0, ScholarAetherflowReserveReason.Disabled);
        if (ShouldDumpBeforeEnd(fightRemainingMs, nextDowntimeInMs))
            return new(0, ScholarAetherflowReserveReason.FightEnding);

        if (mode == ScholarAetherflowReserveMode.One)
            return aetherflowCooldownMs <= RefreshReleaseMs
                ? new(0, ScholarAetherflowReserveReason.RefreshSoon)
                : new(1, ScholarAetherflowReserveReason.Healthy);

        var lowest = allies.LowestWithoutLivingDead;
        if (allies.WalkingDead is not null || lowest is { Hp: <= ScholarHealing.LustrateEmergencyHp })
            return new(3, ScholarAetherflowReserveReason.Emergency);

        if (allies.HurtNearPlayer(FairyHealRadius, ScholarHealing.GroupAbilityHp) >= ScholarHealing.GroupSize)
            return new(2, ScholarAetherflowReserveReason.GroupHurt);
        if (allies.LowestTank is { Hp: <= ScholarHealing.TankSustainHp })
            return new(2, ScholarAetherflowReserveReason.TankLow);
        if (lowest is { Hp: <= ScholarHealing.SingleGcdHp })
            return new(2, ScholarAetherflowReserveReason.SingleLow);

        var gauge = frame.JobGauge?.Scholar;
        var seraphActive = gauge is { SeraphRemainingMs: > 0 };
        var fairyUnavailable = !seraphActive
            && !ScholarPolicy.HasStatus(frame, frame.Player.ObjectId, SeraphismStatus)
            && (gauge is { HasPet: false } || ScholarPolicy.HasStatus(frame, frame.Player.ObjectId, DissipationStatus));
        if (fairyUnavailable)
            return new(2, ScholarAetherflowReserveReason.FairyMissing);
        if (IsLowMana(frame))
            return new(2, ScholarAetherflowReserveReason.LowMana);

        var incomingHighParty = HealerThreatQuery.HasIncomingPartyDamage(
            frame,
            timeline,
            timelineNowMs,
            PartyThreatHorizonMs,
            out var partyImpactMs,
            out _,
            out _,
            TimelineEventSeverity.High);
        if (incomingHighParty && aetherflowCooldownMs > Math.Min(partyImpactMs + ThreatCooldownMarginMs, ThreatCooldownCapMs))
            return new(2, ScholarAetherflowReserveReason.IncomingPartyDamage);

        var incomingTankBuster = HealerThreatQuery.TryFindIncomingTankBuster(
            frame,
            timeline,
            timelineNowMs,
            TankBusterHorizonMs,
            HealRange,
            out _,
            out var busterImpactMs,
            out _);
        if (incomingTankBuster && aetherflowCooldownMs > Math.Min(busterImpactMs + ThreatCooldownMarginMs, ThreatCooldownCapMs))
            return new(2, ScholarAetherflowReserveReason.IncomingTankBuster);

        return aetherflowCooldownMs <= RefreshReleaseMs
            ? new(0, ScholarAetherflowReserveReason.RefreshSoon)
            : new(1, ScholarAetherflowReserveReason.Healthy);
    }

    private static bool IsLowMana(ICombatFrame frame)
    {
        if (frame.Player.CurrentMp is not { } currentMp || frame.Player.MaxMp is not { } maxMp || maxMp == 0)
            return false;
        return (ulong)currentMp * 100 <= (ulong)maxMp * LowManaPercent;
    }
}
