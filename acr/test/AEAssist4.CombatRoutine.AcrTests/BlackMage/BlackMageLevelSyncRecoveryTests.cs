using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Simulation;
using Xunit;
using MemApiActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>Level-synced ice recovery against a pack of enemies.</summary>
public sealed class BlackMageLevelSyncRecoveryTests
{
    [Theory]
    [InlineData(27, 399u, null)]
    [InlineData(27, 400u, "blizzard")]
    [InlineData(34, 500u, "blizzard")]
    [InlineData(34, 799u, "blizzard")]
    [InlineData(34, 800u, "blizzard-ii")]
    [InlineData(27, 3_000u, "fire-ii")]
    [InlineData(35, 800u, "blizzard-ii")]
    public void NeutralPackUsesAffordableIceSpell(byte level, uint mp, string? expected)
    {
        using var fixture = new BlmWindowFixture();
        var frame = PackFrame(level, mp, default);
        fixture.Observe(frame);
        var decision = fixture.LegacyGcd(frame);

        if (expected is null)
        {
            Assert.Equal(ResolverOutcome.NoDecision, decision.Outcome);
            return;
        }

        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Equal(expected, decision.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(27, 400u, 2_400f)]
    [InlineData(34, 100u, 0f)]
    public void StarvedFirePackSubmitsTransposeBeforeDroppingFire(byte level, uint mp, float gcdDurationMs)
    {
        using var fixture = new BlmWindowFixture();
        var frame = PackFrame(level, mp, FireGauge);
        var host = new BlmExecutionHost { TargetId = frame.Player.ObjectId };
        var result = BlmWindowScheduler.Execute(new CombatScheduler(), host, frame, fixture.Proxy,
            nowMs: 5_000, gcdDurationMs: gcdDurationMs);
        Assert.True(result.Succeeded, result.ErrorCode.ToString());
        Assert.Equal("transpose", Assert.Single(host.RequestedKeys));

        var ice = new BlackMageGauge(0, 1, 0, 0, 0, 0, false, true, false, false);
        var refreshed = PackFrame(level, mp, ice, cooldown: 4_300, nowMs: 5_700);
        fixture.Observe(refreshed);
        Assert.Equal("blizzard-ii", fixture.LegacyGcd(refreshed).Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(0, "manafont")]
    [InlineData(119_500, null)]
    [InlineData(117_000, "transpose")]
    public void ManafontTakesPriorityUntilItsEffectArrives(long cooldown, string? expected)
    {
        using var fixture = new BlmWindowFixture();
        var frame = PackFrame(34, 100, FireGauge, manafontCooldown: cooldown);
        fixture.Observe(frame);
        Assert.Equal(ResolverOutcome.NoDecision, fixture.LegacyGcd(frame).Outcome);
        var decision = fixture.Proxy.Resolve(frame, "Always:blackmage-idle-ogcd", BlmWindowFixture.Epoch);
        if (expected is null)
            Assert.Equal(ResolverOutcome.NoDecision, decision.Outcome);
        else
            Assert.Equal(expected, decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void RecoveredPackCanTransposeBackToFireInTheIdleWindow()
    {
        using var fixture = new BlmWindowFixture();
        var ice = new BlackMageGauge(0, 2, 0, 0, 0, 0, false, true, false, false);
        var frame = PackFrame(34, 9_000, ice);
        var host = new BlmExecutionHost { TargetId = frame.Player.ObjectId };
        var result = BlmWindowScheduler.Execute(new CombatScheduler(), host, frame, fixture.Proxy, nowMs: 5_000);
        Assert.True(result.Succeeded, result.ErrorCode.ToString());
        Assert.Equal("transpose", Assert.Single(host.RequestedKeys));
    }

    [Theory]
    [InlineData(27)]
    [InlineData(34)]
    public void CompletedBlizzardIIWaitsOnlyUntilAstralFireClears(byte level)
    {
        using var fixture = new BlmWindowFixture();
        var frame = PackFrame(level, 500, FireGauge);
        fixture.Observe(frame with
        {
            Player = frame.Player with { IsCasting = true, CastActionId = BlackMageActions.BlizzardII.CanonicalId, CastRemainingMs = 50 }
        });
        var stale = PackFrame(level, 500, FireGauge, nowMs: 5_060);
        fixture.Observe(stale);
        Assert.Equal(ResolverOutcome.NoDecision, fixture.LegacyGcd(stale).Outcome);
        Assert.Equal(ResolverOutcome.NoDecision, fixture.Proxy.Resolve(stale, "Always:blackmage-idle-ogcd", BlmWindowFixture.Epoch).Outcome);
        var neutral = PackFrame(level, 500, default, nowMs: 5_200);
        fixture.Observe(neutral);
        Assert.Equal("blizzard", fixture.LegacyGcd(neutral).Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(27, 800u, 700, false)]
    [InlineData(34, 1_599u, 1_200, false)]
    [InlineData(27, 800u, 1_201, true)]
    [InlineData(34, 1_599u, null, true)]
    public void BlizzardIIEffectBlocksTransposeWeavesOnlyDuringGaugeGrace(
        byte level, uint mp, int? effectAgeMs, bool expectTranspose)
    {
        using var fixture = new BlmWindowFixture();
        const long nowMs = 6_500;
        if (effectAgeMs is { } age)
        {
            var hit = PackFrame(level, mp, FireGauge, nowMs: nowMs - age, swiftcastOnCooldown: true);
            var effect = new CombatEvent(CombatEventKind.ActionEffect, hit.Player.ObjectId,
                BlackMageActions.BlizzardII.CanonicalId, nowMs - age, 0, 1, BlmWindowFixture.DummyId);
            fixture.Observe(hit with
            {
                Events = new CombatEventBatch(nowMs - age - 50, nowMs - age, default, new[] { effect })
            });
        }

        var frame = PackFrame(level, mp, FireGauge, nowMs: nowMs, swiftcastOnCooldown: true);
        var host = new BlmExecutionHost { TargetId = frame.Player.ObjectId };
        BlmWindowScheduler.Execute(new CombatScheduler(), host, frame, fixture.Proxy, nowMs, gcdRemainingMs: 1_100f);
        if (expectTranspose)
            Assert.Equal("transpose", Assert.Single(host.RequestedKeys));
        else
            Assert.DoesNotContain("transpose", host.RequestedKeys);
    }

    [Theory]
    [InlineData(100u, 4_800, null)]
    [InlineData(100u, 3_800, null)]
    [InlineData(100u, 3_799, "blizzard-ii")]
    [InlineData(100u, 2_000, "blizzard-ii")]
    [InlineData(800u, 0, "blizzard-ii")]
    public void FirePackRespectsTransposeGraceAndMpBoundary(uint mp, long cooldown, string? expected)
    {
        using var fixture = new BlmWindowFixture();
        var frame = PackFrame(34, mp, FireGauge, cooldown);
        fixture.Observe(frame);
        var decision = fixture.LegacyGcd(frame);
        if (expected is null)
            Assert.Equal(ResolverOutcome.NoDecision, decision.Outcome);
        else
            Assert.Equal(expected, decision.Intent.ActionKey.Value);
    }

    [Fact]
    public void QueuedBlizzardIIDoesNotRaceAnAvailableOrSubmittedTranspose()
    {
        using var fixture = new BlmWindowFixture();
        var frame = PackFrame(27, 400, FireGauge);
        var queued = frame with { ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = 369 } };
        fixture.Observe(queued);
        Assert.Equal(ResolverOutcome.NoDecision, fixture.LegacyGcd(queued).Outcome);
        Assert.False(fixture.Proxy.InvokeOutlook(queued, BlmWindowFixture.Epoch).HasPlan);

        var submitted = new ExecutionHistoryEntry(1, new(1, 1), null, BlackMageActions.Transpose.Key,
            BlackMageActions.Transpose.CanonicalId, 1, 1, null, 4_950, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var pending = frame with { ExecutionHistory = new ExecutionHistory(new[] { submitted }) };
        fixture.Observe(pending);
        Assert.Equal(ResolverOutcome.NoDecision, fixture.LegacyGcd(pending).Outcome);
        Assert.Equal(ResolverOutcome.NoDecision, fixture.Proxy.Resolve(pending, "Always:blackmage-idle-ogcd", BlmWindowFixture.Epoch).Outcome);

        var rejected = submitted with { Sequence = 2, OccurredAtMs = 4_980, State = ExecutionHistoryState.Rejected };
        var retry = frame with { ExecutionHistory = new ExecutionHistory(new[] { submitted, rejected }) };
        fixture.Observe(retry);
        Assert.Equal("blizzard-ii", fixture.LegacyGcd(retry).Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.NoDecision, fixture.Proxy.Resolve(retry, "Always:blackmage-idle-ogcd", BlmWindowFixture.Epoch).Outcome);
    }

    [Fact]
    public void FirePackDoesNotWaitWhenTheOgcdLaneIsClosedOrAspectMasteryIsUnlocked()
    {
        using var fixture = new BlmWindowFixture();
        var frame = PackFrame(27, 400, FireGauge);
        var closed = frame with { ExecutionWindow = frame.ExecutionWindow with { OgcdQueueOpen = false } };
        fixture.Observe(closed);
        Assert.Equal("blizzard-ii", fixture.LegacyGcd(closed).Intent.ActionKey.Value);

        var unlocked = PackFrame(35, 400, FireGauge);
        fixture.Observe(unlocked);
        Assert.Equal("blizzard-ii", fixture.LegacyGcd(unlocked).Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(1_000, false)]
    [InlineData(2_100, true)]
    public void NeutralRecoveryRespectsCastLimitsInCandidateAndOutlookPaths(int limitMs, bool allowed)
    {
        using var fixture = new BlmWindowFixture();
        var frame = PackFrame(34, 500, default) with
        {
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxCastTimeMs = limitMs },
        };
        fixture.Observe(frame);
        var candidates = fixture.Proxy.BuildCandidates(frame, BlmWindowFixture.WindowResolverKey, BlmWindowFixture.Epoch);
        var outlook = fixture.Proxy.InvokeOutlook(frame, BlmWindowFixture.Epoch);
        Assert.Equal(allowed, outlook.HasPlan);
        if (!allowed)
        {
            Assert.Equal(CandidateBuildOutcome.NoCandidates, candidates.Outcome);
            return;
        }

        Assert.Equal("blizzard", candidates.Batch.First.Intent.ActionKey.Value);
        Assert.True(outlook.Plan.Gcd.TryGetStep(0, out var step));
        Assert.Equal("blizzard", step.ActionKey.Value);
    }

    [Theory]
    [InlineData(27)]
    [InlineData(34)]
    public void BlizzardIIFromFireLeavesThePlayerNeutralUntilAnotherIceSpell(byte level)
    {
        var world = CreateWorld(level, FireGauge, 100);
        var neutral = Cast(world, BlackMageActions.BlizzardII.CanonicalId);
        Assert.False(neutral.InAstralFire || neutral.InUmbralIce);
        Assert.False(world.IsReady(BlackMageActions.BlizzardII.CanonicalId));
        Assert.False(world.HasPlayerStatus(BlackMageJobFacts.ThunderheadStatus));

        world.SetPlayer(world.Player with { CurrentMp = 500 });
        Assert.False(world.IsReady(BlackMageActions.BlizzardII.CanonicalId));
        Assert.Equal(1, Cast(world, BlackMageActions.Blizzard.CanonicalId).UmbralIceStacks);
        Assert.Equal(100u, world.Player.CurrentMp);
        Assert.True(world.HasPlayerStatus(BlackMageJobFacts.ThunderheadStatus));
        Assert.Equal(2, Cast(world, BlackMageActions.BlizzardII.CanonicalId).UmbralIceStacks);
        Assert.Equal(2_600u, world.Player.CurrentMp);
    }

    [Theory]
    [InlineData(34, 2, 3_000)]
    [InlineData(35, 3, 1_500)]
    public void ManafontRespectsTheFireCapBeforeBlizzardII(byte level, byte cap, long castMs)
    {
        var world = CreateWorld(level, FireGauge, 100);
        Assert.Equal(cap, Cast(world, BlackMageActions.Manafont.CanonicalId, self: true).AstralFireStacks);
        Assert.Equal(castMs, world.GetCastTimeMs(BlackMageActions.BlizzardII.CanonicalId));
    }

    [Theory]
    [InlineData(19, 1, 1)]
    [InlineData(20, 1, 2)]
    [InlineData(34, 1, 2)]
    [InlineData(35, 3, 3)]
    public void AreaSpellsRespectAspectMasteryAtSyncedLevel(byte level, byte entry, byte cap)
    {
        var world = CreateWorld(level, default, 5_000);
        Assert.Equal(entry, Cast(world, BlackMageActions.FireII.CanonicalId).AstralFireStacks);
        Assert.Equal(3_500u, world.Player.CurrentMp);
        Assert.Equal(cap, Cast(world, BlackMageActions.FireII.CanonicalId).AstralFireStacks);
        Assert.Equal(500u, world.Player.CurrentMp);
        world.RemovePlayerStatus(BlackMageJobFacts.ThunderheadStatus);
        var opposite = (byte)(level < 35 ? 0 : 3);
        Assert.Equal(opposite, Cast(world, BlackMageActions.BlizzardII.CanonicalId).UmbralIceStacks);
        Assert.Equal(level >= 35, world.HasPlayerStatus(BlackMageJobFacts.ThunderheadStatus));

        world = CreateWorld(level, default, 800);
        Assert.Equal(entry, Cast(world, BlackMageActions.BlizzardII.CanonicalId).UmbralIceStacks);
        Assert.Equal(0u, world.Player.CurrentMp);
        Assert.Equal(cap, Cast(world, BlackMageActions.BlizzardII.CanonicalId).UmbralIceStacks);
        Assert.Equal(opposite, Cast(world, BlackMageActions.FireII.CanonicalId).AstralFireStacks);
    }

    private static SimulatedCombatWorld CreateWorld(byte level, BlackMageGauge gauge, uint mp)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.BlackMage, Level = level, Role = JobRole.MagicDps, CurrentMp = mp });
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        world.SetPassiveMpRegen(false);
        world.DeclareRange(JobCatalog.For(JobId.BlackMage)!.World.ActionsForLevel(level));
        world.SetGauge(new(JobGaugeKind.BlackMage, 1, null) { BlackMage = gauge });
        var enemy = PackFrame(level, mp, gauge).Entities.Span[0];
        world.SetEntities([new SimEntity(enemy, "Enemy")]);
        world.SetCurrentTarget(enemy.ObjectId);
        return world;
    }

    private static BlackMageGauge Cast(SimulatedCombatWorld world, uint id, bool self = false)
    {
        var target = ResolvedActionTarget.ForObjectId(self ? world.Player.ObjectId : BlmWindowFixture.DummyId);
        Assert.True(world.TryUseAction(id, MemApiActionKind.Action, target).Succeeded, world.LastFailureReason);
        world.Advance(4_000);
        Assert.True(world.TryReadGauge(out var gauge));
        return Assert.IsType<BlackMageGauge>(gauge.BlackMage);
    }

    private static BlackMageGauge FireGauge => new(0, 0, 2, 0, 0, 0, false, false, true, false);

    private static CombatFrame PackFrame(byte level, uint mp, BlackMageGauge gauge, long cooldown = 0,
        long manafontCooldown = 60_000, long nowMs = 5_000, bool swiftcastOnCooldown = false)
    {
        var neutral = !gauge.InAstralFire && !gauge.InUmbralIce;
        var frame = BlmWindowFixture.BuildFrame(gauge, mp, nowMs: nowMs, actionOverride: state =>
            state.ActionKey.Value switch
            {
                "blizzard-ii" => state with { IsUsable = !neutral || mp >= 800, CastTimeMs = 3_000 },
                "blizzard" when neutral && mp < 400 => state with { IsUsable = false },
                "swiftcast" when swiftcastOnCooldown => state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 60_000, CooldownRemainingMs = 55_000 },
                "manafont" when manafontCooldown > 0 => state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = manafontCooldown },
                "transpose" when cooldown > 0 => state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 5_000, CooldownRemainingMs = cooldown },
                _ => state
            });
        var target = frame.Entities.Span[0];
        var synced = level < 35;
        return frame with
        {
            Player = frame.Player with { Level = synced ? (byte)100 : level },
            Encounter = frame.Encounter with { IsLevelSynced = synced, SyncedLevel = synced ? level : null },
            Entities = new[] { target, target with { ObjectId = 11, PositionYalms = new Vector3(1, 0, 10) },
                target with { ObjectId = 12, PositionYalms = new Vector3(2, 0, 10) } },
            EntityIndex = default,
            ExecutionWindow = frame.ExecutionWindow with { OgcdQueueOpen = true },
        };
    }
}
