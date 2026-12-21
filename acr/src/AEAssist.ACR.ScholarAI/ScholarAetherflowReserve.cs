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
        AcrTimelineView timeline,
        long timelineNowMs,
        long aetherflowCooldownMs,
        long fightRemainingMs,
        long nextDowntimeInMs)
    {
        if (mode == ScholarAetherflowReserveMode.Off)
            return new(0, ScholarAetherflowReserveReason.Disabled);
        var gauge = frame.JobGauge?.Scholar;
        var stacks = gauge?.Aetherflow ?? 0;
        var gcdMs = frame.ExecutionWindow.GcdDurationMs is > 0 and var duration ? duration : 2_500L;
        if (ShouldDumpBeforeEnd(fightRemainingMs, nextDowntimeInMs, stacks, gcdMs))
            return new(0, ScholarAetherflowReserveReason.FightEnding);

        var refreshReleaseMs = Math.Max(RefreshReleaseMs, stacks * gcdMs + 1_000L);
        if (mode == ScholarAetherflowReserveMode.One)
            return aetherflowCooldownMs <= refreshReleaseMs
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

        // 队伍健康且无迫近高压威胁时，以太超流即将转好或已就绪即先放行泄豆，避免起手转化后立刻用以太超流顶掉 2 层豆子。
        if (aetherflowCooldownMs <= refreshReleaseMs)
            return new(0, ScholarAetherflowReserveReason.RefreshSoon);

        var seraphActive = gauge is { SeraphRemainingMs: > 0 };
        var fairyUnavailable = !seraphActive
            && !ScholarPolicy.HasStatus(frame, frame.Player.ObjectId, SeraphismStatus)
            && (gauge is { HasPet: false } || ScholarPolicy.HasStatus(frame, frame.Player.ObjectId, DissipationStatus));
        if (fairyUnavailable)
            return new(2, ScholarAetherflowReserveReason.FairyMissing);
        if (IsLowMana(frame))
            return new(2, ScholarAetherflowReserveReason.LowMana);

        return new(1, ScholarAetherflowReserveReason.Healthy);
    }

    private static bool IsLowMana(ICombatFrame frame)
    {
        if (frame.Player.CurrentMp is not { } currentMp || frame.Player.MaxMp is not { } maxMp || maxMp == 0)
            return false;
        return (ulong)currentMp * 100 <= (ulong)maxMp * LowManaPercent;
    }
}
