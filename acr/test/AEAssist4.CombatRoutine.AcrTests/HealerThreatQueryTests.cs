using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 验证 <see cref="HealerThreatQuery"/> 的施放提前量窗口（650ms）与持续至落地窗口（0ms）的语义分离与零分配约束。
/// </summary>
public sealed class HealerThreatQueryTests
{
    private const ulong BossId = 100;
    private const ulong MainTankId = 20;
    private const ulong OffTankId = 30;
    private const uint TankBusterActionId = 5003;
    private const uint RaidwideActionId = 6001;

    [Theory]
    [InlineData(651L, true, true)]
    [InlineData(650L, false, true)]
    [InlineData(400L, false, true)]
    [InlineData(1L, false, true)]
    [InlineData(0L, false, false)]
    public void TankBusterLiveCastSeparatesCastLeadFromActiveUntilImpact(
        long castRemainingMs,
        bool expectedCastable,
        bool expectedActiveUntilImpact)
    {
        var forecastCastMs = castRemainingMs > 0 ? 4_000L : 500L;
        var (frame, view) = BuildTankBusterFrame(castRemainingMs, forecastAtMs: 1_000, forecastCastMs: forecastCastMs, timelineNowMs: 2_000);

        var castableFound = HealerThreatQuery.TryFindIncomingTankBuster(
            frame, view, 2_000, 4_500, 30f, out var castTarget, out var castImpact, out var castDamage);
        Assert.Equal(expectedCastable, castableFound);
        if (expectedCastable)
        {
            Assert.Equal(OffTankId, castTarget);
            Assert.Equal(castRemainingMs, castImpact);
            Assert.Equal(TimelineDamageType.Physical, castDamage);
        }

        var activeFound = HealerThreatQuery.TryFindActiveTankBusterUntilImpact(
            frame, view, 2_000, 4_500, 30f, out var activeTarget, out var activeImpact, out var activeDamage);
        Assert.Equal(expectedActiveUntilImpact, activeFound);
        if (expectedActiveUntilImpact)
        {
            Assert.Equal(OffTankId, activeTarget);
            Assert.Equal(castRemainingMs, activeImpact);
            Assert.Equal(TimelineDamageType.Physical, activeDamage);
        }
    }

    [Fact]
    public void TankBusterTimelineForecastSeparatesCastLeadFromActiveUntilImpact()
    {
        var (baseFrame, _) = BuildTankBusterFrame(castRemainingMs: 0, forecastAtMs: 1_000, forecastCastMs: 1_400, timelineNowMs: 2_000);
        ICombatFrame idle = baseFrame with { Entities = ReadOnlyMemory<EntitySnapshot>.Empty };

        var early = new TimelineEncounterEvent("early", 1_000, TankBusterActionId, "First", 1_400, 1_400,
            TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High);
        var next = new TimelineEncounterEvent("next", 4_000, TankBusterActionId + 1, "Second", 1_500, 1_500,
            TimelineEncounterEventKind.TankBuster, TimelineDamageType.Magical, TimelineEventSeverity.High);
        var view = new AcrTimelineView();
        view.SetSchedule(new TimelineSchedule(120_000, [], [], [], [], [early, next]));

        Assert.True(HealerThreatQuery.TryFindIncomingTankBuster(
            idle, view, 2_000, 4_000, 30f, out _, out var castableImpact, out var castableDamage));
        Assert.Equal(3_500L, castableImpact);
        Assert.Equal(TimelineDamageType.Magical, castableDamage);

        Assert.True(HealerThreatQuery.TryFindActiveTankBusterUntilImpact(
            idle, view, 2_000, 4_000, 30f, out _, out var activeImpact, out var activeDamage));
        Assert.Equal(400L, activeImpact);
        Assert.Equal(TimelineDamageType.Physical, activeDamage);
    }

    [Theory]
    [InlineData(651L, true, true)]
    [InlineData(650L, false, true)]
    [InlineData(400L, false, true)]
    [InlineData(1L, false, true)]
    [InlineData(0L, false, false)]
    public void PartyDamageLiveCastSeparatesCastLeadFromActiveUntilImpact(
        long castRemainingMs,
        bool expectedCastable,
        bool expectedActiveUntilImpact)
    {
        var (frame, view) = BuildPartyDamageFrame(castRemainingMs);

        var castableFound = HealerThreatQuery.HasIncomingPartyDamage(
            frame, view, 2_000, 4_500, out var castImpact, out var castKind, out var castSeverity);
        Assert.Equal(expectedCastable, castableFound);
        if (expectedCastable)
        {
            Assert.Equal(castRemainingMs, castImpact);
            Assert.Equal(TimelineEncounterEventKind.Raidwide, castKind);
            Assert.Equal(TimelineEventSeverity.High, castSeverity);
        }

        var activeFound = HealerThreatQuery.HasActivePartyDamageUntilImpact(
            frame, view, 2_000, 4_500, out var activeImpact, out var activeKind, out var activeSeverity);
        Assert.Equal(expectedActiveUntilImpact, activeFound);
        if (expectedActiveUntilImpact)
        {
            Assert.Equal(castRemainingMs, activeImpact);
            Assert.Equal(TimelineEncounterEventKind.Raidwide, activeKind);
            Assert.Equal(TimelineEventSeverity.High, activeSeverity);
        }

        var activeEvent = HealerThreatQuery.NextActivePartyDamageUntilImpact(
            frame, view, 2_000, 4_500, out var nextActiveImpact);
        Assert.Equal(expectedActiveUntilImpact, activeEvent is not null);
        if (expectedActiveUntilImpact)
            Assert.Equal(castRemainingMs, nextActiveImpact);
    }

    [Fact]
    public void ActiveUntilImpactHelpersAllocateZeroBytes()
    {
        var (tbRaw, tbView) = BuildTankBusterFrame(castRemainingMs: 400, forecastAtMs: 1_000, forecastCastMs: 4_000, timelineNowMs: 2_000);
        var (partyRaw, partyView) = BuildPartyDamageFrame(castRemainingMs: 400);
        ICombatFrame tbFrame = tbRaw;
        ICombatFrame partyFrame = partyRaw;

        // 预热一次消除首调 JIT 干扰。
        HealerThreatQuery.TryFindActiveTankBusterUntilImpact(tbFrame, tbView, 2_000, 4_500, 30f, out _, out _, out _);
        HealerThreatQuery.HasActivePartyDamageUntilImpact(partyFrame, partyView, 2_000, 4_500, out _, out _, out _);
        HealerThreatQuery.NextActivePartyDamageUntilImpact(partyFrame, partyView, 2_000, 4_500, out _);

        var before = GC.GetAllocatedBytesForCurrentThread();
        HealerThreatQuery.TryFindActiveTankBusterUntilImpact(tbFrame, tbView, 2_000, 4_500, 30f, out _, out _, out _);
        HealerThreatQuery.HasActivePartyDamageUntilImpact(partyFrame, partyView, 2_000, 4_500, out _, out _, out _);
        HealerThreatQuery.NextActivePartyDamageUntilImpact(partyFrame, partyView, 2_000, 4_500, out _);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static (CombatFrame Frame, AcrTimelineView View) BuildTankBusterFrame(
        long castRemainingMs,
        long forecastAtMs,
        long forecastCastMs,
        long timelineNowMs)
    {
        _ = timelineNowMs;
        var buster = new TimelineEncounterEvent("tb", forecastAtMs, TankBusterActionId, "Buster", forecastCastMs, forecastCastMs,
            TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High);
        var view = new AcrTimelineView();
        view.SetSchedule(new TimelineSchedule(120_000, [], [], [], [], [buster]));

        var mainTank = new PartyMemberSnapshot(2, MainTankId, JobId.Paladin, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            Role = JobRole.Tank,
            IsTargetable = true,
            PositionYalms = new Vector3(5, 0, 0),
            HitboxRadiusYalms = 0.5f
        };
        var offTank = new PartyMemberSnapshot(3, OffTankId, JobId.Warrior, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            Role = JobRole.Tank,
            IsTargetable = true,
            PositionYalms = new Vector3(8, 0, 0),
            HitboxRadiusYalms = 0.5f
        };

        var boss = default(EntitySnapshot) with
        {
            ObjectId = BossId,
            DataId = 9001,
            Category = CombatEntityCategory.Hostile,
            PositionYalms = new Vector3(0, 0, 8),
            HitboxRadiusYalms = 2.5f,
            IsHostile = true,
            IsTargetable = true,
            IsDead = false,
            InCombat = true,
            IsBoss = true,
            CurrentHp = 1_000_000,
            MaxHp = 1_000_000,
            CurrentTargetObjectId = MainTankId,
            IsCasting = true,
            CastActionId = TankBusterActionId,
            CastRemainingMs = castRemainingMs,
            CastTargetObjectId = OffTankId
        };

        var frame = default(CombatFrame) with
        {
            Header = new(2_000, 1, 1),
            Player = new PlayerSnapshot(1, JobId.Scholar, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
                false, false, null, null, false, true, BossId)
            {
                Role = JobRole.Healer,
                HitboxRadiusYalms = 0.5f
            },
            Party = new[] { mainTank, offTank },
            Entities = new[] { boss }
        };

        return (frame, view);
    }

    private static (CombatFrame Frame, AcrTimelineView View) BuildPartyDamageFrame(long castRemainingMs)
    {
        var forecastCastMs = castRemainingMs > 0 ? 4_000L : 500L;
        var raidwide = new TimelineEncounterEvent("rw", 1_000, RaidwideActionId, "Raidwide", forecastCastMs, forecastCastMs,
            TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High);
        var view = new AcrTimelineView();
        view.SetSchedule(new TimelineSchedule(120_000, [], [], [], [], [raidwide]));

        var boss = default(EntitySnapshot) with
        {
            ObjectId = BossId,
            DataId = 9001,
            Category = CombatEntityCategory.Hostile,
            PositionYalms = new Vector3(0, 0, 8),
            HitboxRadiusYalms = 2.5f,
            IsHostile = true,
            IsTargetable = true,
            IsDead = false,
            InCombat = true,
            IsBoss = true,
            CurrentHp = 1_000_000,
            MaxHp = 1_000_000,
            CurrentTargetObjectId = MainTankId,
            IsCasting = true,
            CastActionId = RaidwideActionId,
            CastRemainingMs = castRemainingMs
        };

        var frame = default(CombatFrame) with
        {
            Header = new(2_000, 1, 1),
            Player = new PlayerSnapshot(1, JobId.WhiteMage, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
                false, false, null, null, false, true, BossId)
            {
                Role = JobRole.Healer,
                HitboxRadiusYalms = 0.5f
            },
            Entities = new[] { boss }
        };

        return (frame, view);
    }
}
