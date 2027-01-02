using System.Numerics;
using System.Runtime.Loader;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Dancer;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using AEAssist4.Timeline.Validator.Generation.Job;
using AEAssist4.Timeline.Validator.Validation;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过真实包加载和宿主调度验证舞者从选伴、双色/四色起舞到爆发倾泻、减伤命令与包产物的全链路行为。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class DancerCombatRunTests
{
    private const ulong Enemy = 10;
    private const ulong FirstAlly = 20;
    private const string PackageFolder = "DancerAI";
    private const string RotationKey = "AEAssist.ACR.DancerAI::ai.dnc";

    private const uint CascadeId = 15989;
    private const uint FountainId = 15990;
    private const uint ReverseCascadeId = 15991;
    private const uint FountainfallId = 15992;
    private const uint WindmillId = 15993;
    private const uint BladeshowerId = 15994;
    private const uint StandardStepId = 15997;
    private const uint TechnicalStepId = 15998;
    private const uint DoubleStandardFinishId = 16192;
    private const uint QuadrupleTechnicalFinishId = 16196;
    private const uint SaberDanceId = 16005;
    private const uint ClosedPositionId = 16006;
    private const uint FanDanceId = 16007;
    private const uint FanDanceIIId = 16008;
    private const uint FanDanceIIIId = 16009;
    private const uint DevilmentId = 16011;
    private const uint ShieldSambaId = 16012;
    private const uint FlourishId = 16013;
    private const uint ImprovisationId = 16014;
    private const uint ImprovisedFinishId = 25789;
    private const uint CuringWaltzId = 16015;
    private const uint TillanaId = 25790;
    private const uint FanDanceIVId = 25791;
    private const uint StarfallDanceId = 25792;
    private const uint LastDanceId = 36983;
    private const uint FinishingMoveId = 36984;
    private const uint DanceOfTheDawnId = 36985;
    private const uint ArmsLengthId = 7548;
    private const uint HeadGrazeId = 7551;

    private const uint SilkenSymmetryStatus = 2693;
    private const uint SilkenFlowStatus = 2694;
    private const uint StandardFinishStatus = 1821;
    private const uint TechnicalFinishStatus = 1822;
    private const uint ClosedPositionStatus = 1823;
    private const uint ImprovisationStatus = 1827;
    private const uint ImprovisedFinishStatus = 2697;
    private const uint TacticianStatus = 1951;

    [Fact]
    public void JobDefinitionExposesMatchingFactsHashGaugeClientTimelineFieldsAndProbe()
    {
        var pack = JobCatalog.For(JobId.Dancer)!;
        Assert.Equal("dancer", pack.Id);
        Assert.Equal(JobId.Dancer, pack.Job);
        Assert.Equal(JobGaugeKind.Dancer, pack.GaugeKind);

        Assert.Equal(AEAssist4.Jobs.Dancer.DancerJobFacts.ComputeFactsHash(), pack.FactsHash);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Dancer, Level = 100, Role = JobRole.RangedDps });
        world.DeclareRange(pack.World.ActionsForLevel(100));
        world.SetGauge(new(JobGaugeKind.Dancer, 1, null)
        {
            Dancer = new(65, 3, 2, true, 15999)
        });

        Assert.True(world.TryReadGauge(out var payload));
        Assert.True(pack.Client.TryReadTimelineField(payload, "esprit", out var esprit));
        Assert.Equal(65, esprit);
        Assert.True(pack.Client.TryReadTimelineField(payload, "feathers", out var feathers));
        Assert.Equal(3, feathers);
        Assert.True(pack.Client.TryReadTimelineField(payload, "completedSteps", out var steps));
        Assert.Equal(2, steps);
        Assert.True(pack.Client.TryReadTimelineField(payload, "isDancing", out var dancing));
        Assert.Equal(1, dancing);
        Assert.True(pack.Client.TryReadTimelineField(payload, "nextStepActionId", out var nextStep));
        Assert.Equal(15999, nextStep);
        Assert.False(pack.Client.TryReadTimelineField(default, "esprit", out _));

        var sink = new ProbeSink();
        pack.Client.CreateProbeTracker().Observe(new() { Trigger = Jobs.JobProbeTrigger.Frame, HasGauge = true, Gauge = payload }, sink);
        Assert.Contains("gauge=Dancer | esprit=65 | feathers=3 | completedSteps=2 | isDancing=1 | nextStepActionId=15999",
            Assert.Single(sink.Rows));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(76)]
    [InlineData(100)]
    public void LevelSyncUsesNativeKitAndCompletesDancesCleanly(byte level)
    {
        var world = World(level, Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps));
        world.DeclareParty(SimulatedPartySpec.Default);

        var run = Run(world, 25_000);

        if (level < 15)
        {
            Assert.Contains(run, a => a.ActualId == CascadeId);
            Assert.DoesNotContain(run, a => a.ActualId == StandardStepId);
            return;
        }

        if (level < 70)
        {
            Assert.Contains(run, a => a.ActualId == StandardStepId);
            Assert.Contains(run, a => a.ActualId == DoubleStandardFinishId);
            Assert.DoesNotContain(run, a => a.ActualId == TechnicalStepId);
            return;
        }

        Assert.Contains(run, a => a.ActualId == ClosedPositionId && a.TargetObjectId == FirstAlly);
        Assert.Contains(run, a => a.ActualId == TechnicalStepId);
        Assert.Contains(run, a => a.ActualId == QuadrupleTechnicalFinishId);
        Assert.Contains(run, a => a.ActualId == DevilmentId);
        Assert.Contains(run, a => a.ActualId == FlourishId);
        Assert.Contains(run, a => a.ActualId == SaberDanceId || a.ActualId == DanceOfTheDawnId);
        Assert.True(world.PartyBuffDamage > 0, "Expected Technical Finish +5% party buff to contribute party buff damage.");

        if (level == 100)
        {
            Assert.Contains(run, a => a.ActualId == TillanaId);
            Assert.Contains(run, a => a.ActualId == StarfallDanceId);
            Assert.Contains(run, a => a.ActualId == FinishingMoveId);
            Assert.Contains(run, a => a.ActualId == LastDanceId);
            Assert.Contains(run, a => a.ActualId == DanceOfTheDawnId);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AutoClosedPositionFollowsMeleeOverRangedOverCasterOverTank(bool includeMelee)
    {
        PartyMemberSnapshot[] party = includeMelee
            ?
            [
                Ally(FirstAlly, 2, JobId.Paladin, JobRole.Tank),
                Ally(FirstAlly + 1, 3, JobId.WhiteMage, JobRole.Healer),
                Ally(FirstAlly + 2, 4, JobId.Pictomancer, JobRole.MagicDps),
                Ally(FirstAlly + 3, 5, JobId.Bard, JobRole.RangedDps),
                Ally(FirstAlly + 4, 6, JobId.Dragoon, JobRole.MeleeDps)
            ]
            :
            [
                Ally(FirstAlly, 2, JobId.Paladin, JobRole.Tank),
                Ally(FirstAlly + 1, 3, JobId.WhiteMage, JobRole.Healer),
                Ally(FirstAlly + 2, 4, JobId.Pictomancer, JobRole.MagicDps),
                Ally(FirstAlly + 3, 5, JobId.Bard, JobRole.RangedDps)
            ];

        var world = World(100, party);
        var run = Run(world, 10_000);

        var expectedTarget = includeMelee ? FirstAlly + 4 : FirstAlly + 3;
        var partnerCast = Assert.Single(run, a => a.ActualId == ClosedPositionId);
        Assert.Equal(expectedTarget, partnerCast.TargetObjectId);
        Assert.True(world.TryGetStatus(ClosedPositionStatus, (uint)world.Player.ObjectId, out _));
    }

    [Theory]
    [InlineData(ResolverLane.Ogcd, true, ClosedPositionId, ResolverOutcome.Execute)]
    [InlineData(ResolverLane.Ogcd, false, ClosedPositionId, ResolverOutcome.NoDecision)]
    [InlineData(ResolverLane.Pull, true, ClosedPositionId, ResolverOutcome.Execute)]
    [InlineData(ResolverLane.Pull, false, ClosedPositionId, ResolverOutcome.NoDecision)]
    [InlineData(ResolverLane.Pull, true, ClosedPositionId + 1, ResolverOutcome.NoDecision)]
    public void ClosedPositionChecksTheChosenAllyWhenAnEnemyIsSelected(
        ResolverLane lane, bool offCooldown, uint resolvedId, ResolverOutcome expected)
    {
        var ally = Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps);
        var world = World(100, ally);
        if (lane == ResolverLane.Pull)
            world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, DutyState = DutyState.InProgress });
        InRotation(world, mitigate: false, (_, combat, rotation) =>
        {
            var frame = combat.Snapshot.LastFrame with
            {
                CurrentTarget = new(Enemy),
                ActionIndex = default,
                ActionStates = new[] { default(ActionStateSnapshot) with
                {
                    ActionKey = DancerActions.ClosedPosition.Key, CanonicalId = ClosedPositionId,
                    Availability = Availability.Available, ResolvedId = resolvedId,
                    IsUnlocked = true, IsUsable = false, IsOffCooldown = offCooldown, IsResourceSufficient = true
                } }
            };
            if (lane == ResolverLane.Pull)
                frame = frame with { ExecutionWindow = OpenDancerWindow() with { CanSubmitOgcd = false } };
            var key = rotation.ResolverRegistrations.Single(r => r.Lane == lane).Key;
            var result = rotation.Resolve(frame, key, combat.Snapshot.Epoch);
            Assert.Equal(expected, result.Outcome);
            if (expected == ResolverOutcome.Execute)
            {
                Assert.Equal(DancerActions.ClosedPosition.Key, result.Intent.ActionKey);
                Assert.Equal(ActionTarget.ForObjectId(FirstAlly), result.Intent.Target);
            }
            return true;
        });
    }

    [Fact]
    public void AutoClosedPositionPrefersCasterOverTankWhenNoMeleeOrRangedPresent()
    {
        var world = World(100,
            Ally(FirstAlly, 2, JobId.Paladin, JobRole.Tank),
            Ally(FirstAlly + 1, 3, JobId.WhiteMage, JobRole.Healer),
            Ally(FirstAlly + 2, 4, JobId.Pictomancer, JobRole.MagicDps));

        var run = Run(world, 10_000);

        var partnerCast = Assert.Single(run, a => a.ActualId == ClosedPositionId);
        Assert.Equal(FirstAlly + 2, partnerCast.TargetObjectId);
    }

    [Theory]
    [InlineData(1, true, false)]
    [InlineData(2, true, true)]
    [InlineData(3, true, true)]
    [InlineData(3, false, false)]
    public void AoeFillerRequiresTwoPlusNearbyTargetsAndRespectsAoeToggle(int enemyCount, bool aoeEnabled, bool expectAoeFiller)
    {
        var world = World(50);
        var enemies = Enumerable.Range(0, enemyCount).Select(i => Hostile(Enemy + (ulong)i, 3f + i * 0.5f)).ToArray();
        world.SetEntities([Self(), .. enemies]);
        world.SetEnemyList(enemies.Select(e => e.Snapshot.ObjectId).ToArray());
        // 冷却标准舞步以确保观测到基础连击分支（风车 vs 瀑泻）。
        world.PutOnRecast(StandardStepId, 20_000);

        var run = Run(world, 4_000, burstEnabled: false, aoeEnabled: aoeEnabled);

        Assert.Equal(expectAoeFiller, run.Any(a => a.ActualId is WindmillId or BladeshowerId));
        if (!expectAoeFiller)
            Assert.Contains(run, a => a.ActualId is CascadeId or FountainId);
    }

    [Fact]
    public void DisablingAoeSuppressesPureAoeWhileAllowingSingleTargetSplashDances()
    {
        var world = World(100);
        var enemies = Enumerable.Range(0, 3).Select(i => Hostile(Enemy + (ulong)i, 3f + i * 0.5f)).ToArray();
        world.SetEntities([Self(), .. enemies]);
        world.SetEnemyList(enemies.Select(e => e.Snapshot.ObjectId).ToArray());

        var run = Run(world, 35_000, burstEnabled: true, aoeEnabled: false);

        Assert.DoesNotContain(run, a => a.ActualId is WindmillId or BladeshowerId
            or DancerJobFacts.RisingWindmillId or DancerJobFacts.BloodshowerId or FanDanceIIId);
        Assert.Contains(run, a => a.ActualId is TechnicalStepId);
        Assert.Contains(run, a => a.ActualId is QuadrupleTechnicalFinishId);
        Assert.Contains(run, a => a.ActualId is FinishingMoveId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReservesSharedRecastThenUsesTheDanceAsSoonAsItIsReady(bool finishingMove)
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.PutOnRecast(StandardStepId, DancerJobFacts.StandardStepRecastMs - 1_000);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(FlourishId, 20_000);
        world.PutOnRecast(DevilmentId, 60_000);
        if (finishingMove)
        {
            world.SetStatuses([
                new(player, TechnicalFinishStatus, player, 18_000, 1),
                new(player, DancerJobFacts.FinishingMoveReadyStatus, player, 20_000, 1),
                new(player, DancerJobFacts.FlourishingFinishStatus, player, 20_000, 1)
            ]);
        }

        var first = Run(world, 4_000).First(a => a.ActionKind == ActionKind.Gcd);
        var expected = finishingMove ? FinishingMoveId : StandardStepId;
        Assert.Equal(expected, first.ActualId);
        Assert.InRange(world.UseLog.First(a => a.ActionId == expected).AtMs, 1_000, 1_200);
    }

    [Theory]
    [InlineData(2_500, 0, 1_000, false, null)]
    [InlineData(2_500, 0, 1_001, false, "cascade")]
    [InlineData(2_490, 400, 1_396, true, null)]
    [InlineData(2_490, 400, 1_397, true, "tillana")]
    [InlineData(1_500, 0, 1_000, true, null)]
    [InlineData(1_500, 0, 1_001, true, "tillana")]
    [InlineData(null, 0, 1_000, false, null)]
    [InlineData(2_500, 0, 0, true, "finishing-move")]
    [InlineData(2_500, 0, 0, false, "standard-step", 5_000)]
    [InlineData(2_500, 0, 0, false, "cascade", 4_999)]
    [InlineData(2_500, 400, 0, false, "cascade", 5_399)]
    [InlineData(2_500, 0, 800, true, "tillana", 3_299)]
    [InlineData(2_500, 0, 800, true, null, 3_300)]
    [InlineData(2_500, 0, 1_000, false, null, 6_000)]
    [InlineData(2_500, 0, 1_000, false, "cascade", 5_999)]
    [InlineData(2_500, 0, 800, false, "cascade", 60_000, 4_000)]
    [InlineData(2_500, 0, 800, true, "tillana", 60_000, 2_000)]
    [InlineData(2_500, 0, 800, false, null, 60_000, 60_000, true)]
    [InlineData(2_500, 0, 800, false, "cascade", 60_000, 60_000, false, 21f)]
    [InlineData(2_500, 400, 700, false, null, 60_000, 60_000, false, 3f, 100)]
    [InlineData(2_500, 400, 700, false, "fountain", 60_000, 60_000, false, 3f, 401)]
    [InlineData(2_500, 400, 15_000, false, "cascade", 60_000, 60_000, false, 3f, 400)]
    [InlineData(2_500, 400, 15_000, false, "fountain", 60_000, 60_000, false, 3f, 401)]
    public void SharedRecastReservationUsesCurrentGcdAndLeavesRoomForTechnicalStep(
        int? duration, int remaining, int cooldown, bool finishingMove, string? expected,
        int techRemaining = 60_000, int downtimeIn = 60_000, bool aoeDisabled = false, float distance = 3f,
        int comboMs = 0)
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetEntities([Self(), Hostile(Enemy, distance, dummy: true)]);
        world.PutOnRecast(TechnicalStepId, DancerJobFacts.TechnicalStepRecastMs - techRemaining);
        world.PutOnRecast(StandardStepId, DancerJobFacts.StandardStepRecastMs - cooldown);
        if (finishingMove)
            world.SetStatuses([
                new(player, DancerJobFacts.FinishingMoveReadyStatus, player, 20_000, 1),
                new(player, DancerJobFacts.FlourishingFinishStatus, player, 20_000, 1)
            ]);

        var frozen = LoadFrozenDancerRotation();
        var gcd = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        Assert.True(publisher.TryPublish(frame =>
        {
            var combatFrame = frame with
            {
                Player = comboMs > 0 ? frame.Player with { Combo = new ComboSnapshot(CascadeId, comboMs) } : frame.Player,
                ExecutionWindow = OpenDancerWindow() with { GcdDurationMs = duration, GcdRemainingMs = remaining },
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = downtimeIn },
                AoeDisabled = aoeDisabled
            };
            var result = gcd(combatFrame, new ResolverContext(1, default));
            Assert.Equal(expected is null ? ResolverOutcome.StopLane : ResolverOutcome.Execute, result.Outcome);
            if (expected is not null)
                Assert.Equal(expected, result.Intent.ActionKey.Value);

            if (!finishingMove)
                return;

            // 结束动作仅作为标准舞步的变招提供时，预留相同，出手用原动作键。
            var replaced = gcd(WithFinishingMoveOnStandardStep(combatFrame), new ResolverContext(1, default));
            Assert.Equal(result.Outcome, replaced.Outcome);
            if (expected is not null)
                Assert.Equal(expected == "finishing-move" ? "standard-step" : expected, replaced.Intent.ActionKey.Value);
        }));
    }

    private static CombatFrame WithFinishingMoveOnStandardStep(CombatFrame frame)
    {
        var states = frame.ActionStates.ToArray();
        var step = Array.FindIndex(states, s => s.CanonicalId == StandardStepId);
        var move = Array.FindIndex(states, s => s.CanonicalId == FinishingMoveId);
        states[step] = states[move] with { ActionKey = DancerActions.StandardStep.Key, CanonicalId = StandardStepId };
        states[move] = default;
        return frame with { ActionIndex = default, ActionStates = states };
    }

    [Theory]
    [InlineData(StandardStepId, "standard-step", "cascade")]
    [InlineData(FinishingMoveId, "finishing-move", "starfall-dance")]
    [InlineData(FinishingMoveId, "standard-step", "starfall-dance", true)]
    [InlineData(FlourishId, "flourish", "fan-dance")]
    public void DanceAndFlourishBridgeOnlyTheReservedCooldownOnTheSameGcd(
        uint action, string ready, string fallback, bool replacement = false)
    {
        var world = World();
        var player = world.Player.ObjectId;
        var weave = action == FlourishId;
        world.PutOnRecast(TechnicalStepId, 10_000);
        world.PutOnRecast(DevilmentId, 10_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.SetGauge(new(JobGaugeKind.Dancer, 1, null) { Dancer = new(5, 3, 0, false, 0) });
        if (action == FinishingMoveId)
            world.SetStatuses([
                new(player, TechnicalFinishStatus, player, 11_824, 1),
                new(player, DancerJobFacts.FinishingMoveReadyStatus, player, 23_992, 1),
                new(player, DancerJobFacts.FlourishingStarfallStatus, player, 12_443, 1)
            ]);
        else if (weave)
            world.SetStatuses([new(player, TechnicalFinishStatus, player, 18_172, 1)]);

        var frozen = LoadFrozenDancerRotation();
        var lane = weave ? ResolverLane.Ogcd : ResolverLane.Gcd;
        var resolve = frozen.ResolverHandlers[frozen.Resolvers.Single(r => r.Lane == lane).Key];
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        var cycle = 1L;
        var lead = weave ? 97 : 10;
        Check(0, false, fallback); // 只有零读数不能开始等待。
        Reserve(lead);
        Check(0, false, null);
        world.Advance(5);
        Check(0, true, ready);
        Check(0, false, fallback); // 已出手，历史不再生效。

        Reserve(lead);
        cycle++;
        Check(0, false, fallback);
        Reserve(lead);
        Check(0, false, null);
        world.Advance(99);
        Check(0, false, null);
        world.Advance(1);
        Check(0, false, fallback);

        // 不能超过原有 0.4 GCD 或一次安全穿插的预算。
        var limit = weave ? 880 : 0;
        Reserve(weave ? 97 : 990, limit);
        Check(0, false, null, weave ? 783 : 0);
        world.Advance(weave ? 3 : 10);
        Check(0, false, fallback, weave ? 780 : 0);

        void Reserve(int cooldown, int? remaining = null)
        {
            cycle++;
            Check(cooldown, false, null, remaining ?? (weave ? 1_648 : 0));
            world.Advance(cooldown);
        }

        void Check(int cooldown, bool usable, string? expected, int? remaining = null)
        {
            Assert.True(publisher.TryPublish(frame =>
            {
                var states = frame.ActionStates.ToArray();
                var index = Array.FindIndex(states, s => s.CanonicalId == action);
                states[index] = states[index] with
                {
                    CooldownRemainingMs = cooldown, IsUsable = usable, IsOffCooldown = usable,
                    IsResourceSufficient = true, CurrentCharges = usable ? (byte)1 : (byte)0
                };
                var window = OpenDancerWindow() with
                {
                    GcdCycle = cycle, GcdRemainingMs = remaining ?? (weave ? 1_551 : 0), CanSubmitGcd = !weave,
                    CanSubmitOgcd = weave, EstimatedLatencyMs = 80, SafetyMarginMs = 100, WeaveLockBudgetMs = 600
                };
                var input = frame with { ActionIndex = default, ActionStates = states, ExecutionWindow = window };
                if (replacement)
                    input = WithFinishingMoveOnStandardStep(input);
                var result = resolve(input, new ResolverContext(1, default));
                Assert.Equal(expected is null ? ResolverOutcome.StopLane : ResolverOutcome.Execute, result.Outcome);
                if (expected is not null)
                    Assert.Equal(expected, result.Intent.ActionKey.Value);
            }));
        }
    }

    [Theory]
    [InlineData("last-dance", 3_360, "last-dance", "dance-of-the-dawn")]
    [InlineData("standard-step", 960, null, "cascade")]
    [InlineData("technical-step", 1_440, null, "cascade")]
    public void DanceGcdWindowsUseTheLastCombatGcdThroughDanceAndResetOnLeavingCombat(
        string window, int boundary, string? withinWindow, string outsideWindow)
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(TechnicalStepId, 10_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);

        var frozen = LoadFrozenDancerRotation();
        var gcd = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        var lifecycle = new LifecycleContext(1, default);
        var settings = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["strong-align"] = SettingValue.FromBool(true)
        });
        var cycle = 0L;

        Assert.Equal("cascade", Resolve(2_400).Intent.ActionKey.Value);

        world.Advance(2_400);
        Assert.Equal("emboite", Resolve(1_000, dancing: true).Intent.ActionKey.Value);
        world.Advance(1_000);

        SetCooldown(boundary);
        AssertDecision(Resolve(1_500), withinWindow);
        SetCooldown(boundary + 1);
        AssertDecision(Resolve(1_500), outsideWindow);

        // 脱战后再次遇到收尾周期，应使用 2.5 秒缺省值而非上一场战斗的 2.4 秒。
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null });
        Resolve(null, observeOnly: true);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        AssertDecision(Resolve(1_500), withinWindow);

        void SetCooldown(int cooldown)
        {
            if (window == "technical-step")
                world.PutOnRecast(TechnicalStepId, DancerJobFacts.TechnicalStepRecastMs - cooldown);
            else
                world.PutOnRecast(StandardStepId, DancerJobFacts.StandardStepRecastMs - cooldown);
            if (window == "last-dance")
            {
                world.SetGauge(new(JobGaugeKind.Dancer, 1, null) { Dancer = new(50, 0, 0, false, 0) });
                world.SetStatuses([
                    new(player, TechnicalFinishStatus, player, 18_000, 1),
                    new(player, DancerJobFacts.LastDanceReadyStatus, player, 12_000, 1),
                    new(player, DancerJobFacts.DanceOfTheDawnReadyStatus, player, 20_000, 1)
                ]);
            }
        }

        ResolverResult Resolve(int? duration, bool dancing = false, bool observeOnly = false)
        {
            var result = ResolverResult.NoDecision;
            var gcdCycle = ++cycle;
            Assert.True(publisher.TryPublish(frame =>
            {
                var states = frame.ActionStates.ToArray();
                for (var i = 0; i < states.Length; i++)
                {
                    // 常规战技的动作快照也可能带有当前舞步的 1.0/1.5 秒公共复唱。
                    if (states[i].CanonicalId == CascadeId && duration is int gcdDuration)
                        states[i] = states[i] with { CooldownDurationMs = gcdDuration };
                    if (dancing && states[i].CanonicalId == 15999u)
                        states[i] = states[i] with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 };
                }

                var combatFrame = frame with
                {
                    ActionIndex = default,
                    ActionStates = states,
                    ExecutionWindow = OpenDancerWindow() with { GcdCycle = gcdCycle, GcdDurationMs = duration }
                };
                if (dancing)
                {
                    combatFrame = combatFrame with
                    {
                        JobGauge = new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(0, 0, 0, true, 15999u) },
                        Statuses = new StatusSnapshot[] { new(player, DancerJobFacts.StandardStepStatus, player, 14_000, 1) }
                    };
                }
                frozen.Update?.Invoke(combatFrame, lifecycle);
                if (!observeOnly)
                    result = gcd(combatFrame, settings);
            }));
            return result;
        }

        void AssertDecision(ResolverResult result, string? action)
        {
            var expected = action is not null ? ResolverOutcome.Execute
                : window == "standard-step" ? ResolverOutcome.StopLane : ResolverOutcome.NoDecision;
            Assert.Equal(expected, result.Outcome);
            if (action is not null)
                Assert.Equal(action, result.Intent.ActionKey.Value);
        }
    }

    [Theory]
    [InlineData(90, 0, 4_300, DancerJobFacts.FlourishingStarfallStatus, 4_950, StarfallDanceId)]
    [InlineData(100, 0, 4_300, DancerJobFacts.FlourishingStarfallStatus, 4_950, StarfallDanceId)]
    [InlineData(100, 0, 4_300, DancerJobFacts.FlourishingStarfallStatus, 5_200, StandardStepId)]
    [InlineData(90, 500, 2_500, DancerJobFacts.FlourishingFinishStatus, 12_500, TillanaId)]
    [InlineData(100, 500, 2_500, DancerJobFacts.DanceOfTheDawnReadyStatus, 12_500, DanceOfTheDawnId)]
    [InlineData(100, 500, 2_500, DancerJobFacts.FlourishingStarfallStatus, 6_000, StarfallDanceId)]
    [InlineData(100, 500, 8_000, DancerJobFacts.FlourishingStarfallStatus, 9_000, StandardStepId)]
    public void StandardStepConsidersTheFinishAndTheNextWeaponskillAtTheEndOfBurst(
        byte level, int stepCd, int buffMs, uint proc, int procMs, uint first)
    {
        var world = World(level);
        var player = world.Player.ObjectId;
        // 第一帧在 100ms。起跳后 3.5s 收尾，5s 才能再用战技。
        world.PutOnRecast(StandardStepId, DancerJobFacts.StandardStepRecastMs - stepCd - 100);
        world.PutOnRecast(TechnicalStepId, 16_000);
        world.PutOnRecast(DevilmentId, 16_000);
        world.PutOnRecast(FlourishId, 16_000);
        if (proc == DancerJobFacts.DanceOfTheDawnReadyStatus)
            world.SetGauge(new(JobGaugeKind.Dancer, 1, null) { Dancer = new(50, 0, 0, false, 0) });
        world.SetStatuses([new(player, TechnicalFinishStatus, player, buffMs + 100, 1),
            new(player, proc, player, procMs + 100, 1)]);

        var run = Run(world, 6_000);

        Assert.Equal(first, run.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
        Assert.DoesNotContain(world.QueuedFires, fire => !fire.Succeeded);
        if (proc == DancerJobFacts.FlourishingStarfallStatus)
            Assert.Contains(world.UseLog, use => use.ActionId == StarfallDanceId);
    }

    [Theory]
    [InlineData(DancerJobFacts.FinishingMoveReadyStatus, 200, StandardStepId)]
    [InlineData(DancerJobFacts.FinishingMoveReadyStatus, 400, StandardStepId)]
    [InlineData(DancerJobFacts.FinishingMoveReadyStatus, 401, FinishingMoveId)]
    [InlineData(DancerJobFacts.LastDanceReadyStatus, 200, CascadeId)]
    [InlineData(DancerJobFacts.LastDanceReadyStatus, 400, CascadeId)]
    [InlineData(DancerJobFacts.LastDanceReadyStatus, 401, LastDanceId)]
    public void QueuedDanceProcMustSurviveUntilTheGcdFires(uint proc, int procMs, uint first)
    {
        var world = World();
        world.PutOnRecast(CascadeId, 2_000); // 首帧 GCD 剩 400ms。
        world.PutOnRecast(TechnicalStepId, 16_000);
        world.PutOnRecast(DevilmentId, 16_000);
        world.PutOnRecast(FlourishId, 16_000);
        if (proc == DancerJobFacts.LastDanceReadyStatus)
            world.PutOnRecast(StandardStepId, 15_000);
        world.SetStatuses([new(world.Player.ObjectId, proc, world.Player.ObjectId, procMs + 100, 1)]);

        Run(world, 900);

        Assert.DoesNotContain(world.QueuedFires, fire => !fire.Succeeded);
        Assert.Equal(first, world.UseLog.First().ActionId);
    }

    [Theory]
    [InlineData(2_000, 500, FinishingMoveId)]
    [InlineData(2_000, 0, FinishingMoveId)]
    [InlineData(2_000, 1_001, CascadeId)]
    [InlineData(500, 500, CascadeId)]
    [InlineData(2_000, 500, TillanaId, true)]
    public void FinalGcdWaitsForFinishingMoveOnlyOverFillerAndOnlyIfItFits(
        int fightMs, int cooldown, uint first, bool tillana = false)
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.PutOnRecast(TechnicalStepId, 16_000);
        world.PutOnRecast(DevilmentId, 16_000);
        world.PutOnRecast(FlourishId, 16_000);
        world.PutOnRecast(StandardStepId, DancerJobFacts.StandardStepRecastMs - cooldown - 100);
        var statuses = new List<StatusSnapshot> { new(player, DancerJobFacts.FinishingMoveReadyStatus, player, 20_000, 1) };
        if (tillana)
            statuses.Add(new(player, DancerJobFacts.FlourishingFinishStatus, player, 20_000, 1));
        world.SetStatuses([.. statuses]);
        var timeline = new StaticCombatTimeline(new TimelineSchedule(fightMs + 100, [], [], [], []));

        Run(world, Math.Min(1_500, fightMs), timeline: timeline);

        var cast = Assert.Single(world.UseLog, a => a.ActionId == first);
        Assert.Equal(first == FinishingMoveId ? cooldown + 100 : 100, cast.AtMs);
    }

    [Fact]
    public void StandardStepReservationStillAllowsAnExpiringProc()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.PutOnRecast(StandardStepId, DancerJobFacts.StandardStepRecastMs - 1_000);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.SetStatuses([new(player, SilkenSymmetryStatus, player, 800, 1)]);

        Assert.Equal(ReverseCascadeId, Run(world, 2_000).First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Fact]
    public void StandardStepCanCompleteBothStepsWithoutDelayingTechnicalStep()
    {
        var world = World();
        world.PutOnRecast(TechnicalStepId, DancerJobFacts.TechnicalStepRecastMs - 5_100);
        world.PutOnRecast(FlourishId, 20_000);
        world.PutOnRecast(DevilmentId, 60_000);

        Run(world, 8_000);

        var dances = world.UseLog.Where(a => a.ActionId is StandardStepId or DoubleStandardFinishId or TechnicalStepId).ToArray();
        Assert.Equal(new[] { StandardStepId, DoubleStandardFinishId, TechnicalStepId }, dances.Select(a => a.ActionId));
        Assert.Equal(5_100, dances[^1].AtMs);
    }

    [Fact]
    public void TechnicalFinishSpendsStoredLastDanceOnTheFirstGcdWhenStandardStepIsDue()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.PutOnRecast(StandardStepId, DancerJobFacts.StandardStepRecastMs - 8_000);
        world.SetStatuses([new StatusSnapshot(player, DancerJobFacts.LastDanceReadyStatus, player, 20_000, 1)]);

        var run = Run(world, 18_000);
        var gcds = run.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId).ToArray();
        var finish = Array.IndexOf(gcds, QuadrupleTechnicalFinishId);
        Assert.InRange(finish, 0, gcds.Length - 2);
        Assert.Equal(LastDanceId, gcds[finish + 1]);
        Assert.Contains(FinishingMoveId, gcds.Skip(finish + 2));
    }

    [Theory]
    [InlineData(2_500, 0, 3_500, false, "last-dance")]
    [InlineData(2_500, 0, 3_501, false, "dance-of-the-dawn")]
    [InlineData(2_400, 0, 3_360, true, "last-dance")]
    [InlineData(2_400, 0, 3_361, true, "dance-of-the-dawn")]
    [InlineData(1_500, 400, 3_900, true, "last-dance")]
    [InlineData(1_500, 400, 3_901, true, "dance-of-the-dawn")]
    [InlineData(null, 0, 3_500, true, "last-dance")]
    [InlineData(2_500, 0, 0, true, "dance-of-the-dawn", false)]
    [InlineData(2_500, 0, 0, true, "dance-of-the-dawn", true, 2_000)]
    [InlineData(2_500, 0, 0, true, "dance-of-the-dawn", true, 20_000, 2_000)]
    [InlineData(2_500, 0, 0, false, "dance-of-the-dawn", true, 20_000, 6_500)]
    [InlineData(2_500, 0, 0, false, "dance-of-the-dawn", true, 20_000, 9_000)]
    [InlineData(2_500, 0, 0, false, "last-dance", true, 20_000, 9_001)]
    [InlineData(2_500, 400, 3_300, false, "dance-of-the-dawn", true, 20_000, 9_800)]
    [InlineData(2_500, 400, 3_300, false, "last-dance", true, 20_000, 9_801)]
    [InlineData(2_500, 0, 0, true, "last-dance", true, 20_000, 3_000)]
    [InlineData(2_500, 0, 3_100, true, "dance-of-the-dawn", true, 20_000, 3_000)]
    [InlineData(2_500, 400, 0, true, "finishing-move", true, 0, 2_800)]
    public void LastDanceUsesSharedRecastAtTheNextGcdOnlyDuringOwnTechnicalFinish(
        int? duration, int remaining, int cooldown, bool finishingMove, string expected,
        bool ownFinish = true, int dawnRemaining = 20_000, int downtimeIn = 60_000)
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.PutOnRecast(TechnicalStepId, 10_000);
        world.PutOnRecast(StandardStepId, DancerJobFacts.StandardStepRecastMs - cooldown);
        world.SetGauge(new(JobGaugeKind.Dancer, 1, null) { Dancer = new(50, 0, 0, false, 0) });
        var statuses = new List<StatusSnapshot>
        {
            new(player, TechnicalFinishStatus, ownFinish ? player : FirstAlly, 18_000, 1),
            new(player, DancerJobFacts.LastDanceReadyStatus, player, 12_000, 1),
        };
        if (dawnRemaining > 0)
            statuses.Add(new(player, DancerJobFacts.DanceOfTheDawnReadyStatus, player, dawnRemaining, 1));
        if (finishingMove)
            statuses.Add(new(player, DancerJobFacts.FinishingMoveReadyStatus, player, 25_000, 1));
        world.SetStatuses([.. statuses]);

        var frozen = LoadFrozenDancerRotation();
        var gcd = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        Assert.True(publisher.TryPublish(frame =>
        {
            var combatFrame = frame with
            {
                ExecutionWindow = OpenDancerWindow() with { GcdDurationMs = duration, GcdRemainingMs = remaining },
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = downtimeIn }
            };
            var result = gcd(combatFrame, new ResolverContext(1, default));
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expected, result.Intent.ActionKey.Value);

            if (!finishingMove)
                return;

            // 仅通过标准舞步的变招提供结束动作时，仍使用相同的共享复唱边界。
            var replaced = gcd(WithFinishingMoveOnStandardStep(combatFrame), new ResolverContext(1, default));
            Assert.Equal(ResolverOutcome.Execute, replaced.Outcome);
            Assert.Equal(expected == "finishing-move" ? "standard-step" : expected, replaced.Intent.ActionKey.Value);
        }));
    }

    [Theory]
    [InlineData(6_000, true, StarfallDanceId)]
    [InlineData(8_000, false, StandardStepId)]
    [InlineData(10_000, false, LastDanceId)]
    public void TechnicalFinishOnlySpendsLastDanceEarlyIfStandardStepStillFits(
        int fightDuration, bool starfallReady, uint expectedFirst)
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.PutOnRecast(TechnicalStepId, 10_000);
        world.PutOnRecast(DevilmentId, 10_000);
        world.PutOnRecast(FlourishId, 10_000);
        var statuses = new List<StatusSnapshot>
        {
            new(player, TechnicalFinishStatus, player, 18_000, 1),
            new(player, DancerJobFacts.LastDanceReadyStatus, player, 12_000, 1)
        };
        if (starfallReady)
            statuses.Add(new(player, DancerJobFacts.FlourishingStarfallStatus, player, 20_000, 1));
        world.SetStatuses([.. statuses]);
        var timeline = new StaticCombatTimeline(new TimelineSchedule(fightDuration, [], [], [], []));

        var run = Run(world, 500, timeline: timeline);

        Assert.Equal(expectedFirst, run.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Fact]
    public void UsesLastDanceBeforeFinishingMoveGrantsAnother()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.PutOnRecast(FlourishId, 0);
        world.SetStatuses([
            new StatusSnapshot(player, DancerJobFacts.LastDanceReadyStatus, player, 12_000, 1),
            new StatusSnapshot(player, DancerJobFacts.FinishingMoveReadyStatus, player, 25_000, 1),
        ]);

        Run(world, 7_000);

        Assert.Equal(new[] { LastDanceId, FinishingMoveId, LastDanceId },
            world.UseLog.Select(x => x.ActionId).Where(id => id is LastDanceId or FinishingMoveId));
    }

    [Theory]
    [InlineData(1_500, TillanaId)]
    [InlineData(1_501, StandardStepId)]
    [InlineData(0, CascadeId, false)]
    [InlineData(1_500, CascadeId, false)]
    [InlineData(1_501, StandardStepId, false)]
    public void BurstLeavesAWeaveForFlourishOnlyWhenDueByTheFirstDanceStep(
        int flourishRemaining, uint expectedFirst, bool hasTillana = true)
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.PutOnRecast(TechnicalStepId, 10_000);
        world.PutOnRecast(DevilmentId, 10_000);
        // 首次框架更新在 100ms，入参是该帧百花剩余的复唱。
        world.PutOnRecast(FlourishId, DancerJobFacts.FlourishRecastMs - flourishRemaining - 100);
        var statuses = new List<StatusSnapshot> { new(player, TechnicalFinishStatus, player, 18_000, 1) };
        if (hasTillana)
            statuses.Add(new(player, DancerJobFacts.FlourishingFinishStatus, player, 27_000, 1));
        world.SetStatuses([.. statuses]);

        var run = Run(world, 6_000);
        Assert.Equal(expectedFirst, run.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
        if (expectedFirst != StandardStepId)
        {
            var actions = world.UseLog.Select(a => a.ActionId)
                .Where(id => id == expectedFirst || id is FlourishId or StandardStepId or FinishingMoveId);
            Assert.Equal(new[] { expectedFirst, FlourishId, FinishingMoveId }, actions.Take(3));
        }
    }

    [Theory]
    [InlineData(TillanaId, 960, false, "flourish")]
    [InlineData(TillanaId, 960, true, "fan-dance-iii")]
    [InlineData(TechnicalStepId, 960, false, null)]
    [InlineData(TechnicalStepId, 4_500, false, null)]
    [InlineData(TechnicalStepId, 4_501, false, "flourish")]
    public void FlourishHoldsForTechnicalStepButNotItsTillanaReplacement(
        uint resolvedId, int cooldownMs, bool fanReady, string? expected)
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.PutOnRecast(DevilmentId, 10_000);
        if (resolvedId == TillanaId)
        {
            // 大舞已结束，按钮显示提拉纳的公共冷却，百花已就绪。
            world.SetGauge(new(JobGaugeKind.Dancer, 1, null) { Dancer = new(0, 2, 0, false, 0) });
            var statuses = new List<StatusSnapshot>
            {
                new(player, TechnicalFinishStatus, player, 17_000, 1),
                new(player, DancerJobFacts.FlourishingFinishStatus, player, 27_000, 1)
            };
            if (fanReady)
                statuses.Add(new(player, DancerJobFacts.ThreefoldFanDanceStatus, player, 20_000, 1));
            world.SetStatuses([.. statuses]);
        }

        var frozen = LoadFrozenDancerRotation();
        var ogcd = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        Assert.True(publisher.TryPublish(frame =>
        {
            var states = frame.ActionStates.ToArray();
            var tech = Array.FindIndex(states, s => s.ActionKey == DancerActions.TechnicalStep.Key);
            states[tech] = states[tech] with
            {
                ResolvedId = resolvedId, IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = cooldownMs
            };
            var result = ogcd(frame with
            {
                ActionStates = states, ExecutionWindow = OpenDancerWindow() with { GcdRemainingMs = 960 }
            }, new ResolverContext(1, default));
            if (expected is null)
                Assert.NotEqual(DancerActions.Flourish.Key, result.Intent.ActionKey);
            else
            {
                Assert.Equal(ResolverOutcome.Execute, result.Outcome);
                Assert.Equal(expected, result.Intent.ActionKey.Value);
            }
        }));
    }

    [Theory]
    [InlineData(39, 1_566, 844, 1_500, "hold")]
    [InlineData(39, 1_566, 844, 1_500, "hold", true)]
    [InlineData(39, 1_566, 818, 1_500, "fan-dance")]
    [InlineData(39, 1_566, 819, 1_500, "hold")]
    [InlineData(1_518, 2_183, 872, 1_500, "fan-dance")]
    [InlineData(8, 673, 1_866, 2_500, "hold")]
    [InlineData(100, 10_000, 1_866, 2_500, "hold")]
    [InlineData(101, 10_000, 1_866, 2_500, "fan-dance")]
    [InlineData(0, 0, 1_866, 2_500, "devilment")]
    [InlineData(39, 0, 844, 1_500, "hold")]
    [InlineData(39, 0, 1_866, 2_500, "flourish")]
    [InlineData(90_000, 100, 980, 2_500, "hold")]
    [InlineData(90_000, 0, 980, 2_500, "flourish")]
    public void BurstWeavesReserveOnlyTimeThatFitsBeforeTheNextGcd(
        int devilmentMs, int flourishMs, int remainingMs, int durationMs, string expected, bool strongAlign = false)
    {
        var actual = ResolveBurstWeave(devilmentMs, flourishMs, remainingMs, durationMs, strongAlign: strongAlign);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(1_000, false, "none")]
    [InlineData(1_001, false, "fan-dance")]
    [InlineData(1_000, true, "none")]
    [InlineData(1_001, true, "fan-dance-ii")]
    public void FlourishPreventsNewFeatherSpendsForOneSecond(int flourishMs, bool aoe, string expected)
    {
        Assert.Equal(expected, ResolveBurstWeave(90_000, flourishMs, aoe: aoe));
        Assert.Equal(expected, ResolveBurstWeave(90_000, flourishMs, aoe: aoe, feathers: 4));
    }

    [Fact]
    public void BurstWeavesRespectExistingProcsAndBurstGuards()
    {
        // 同时有扇舞·急和即将转好的百花时，收尾单插先保探戈，普通窗口先清急。
        Assert.Equal("hold", ResolveBurstWeave(39, 1_566, 844, 1_500, fanThree: true));
        Assert.Equal("fan-dance-iii", ResolveBurstWeave(39, 1_566, fanThree: true));
        Assert.Equal("fan-dance-iii", ResolveBurstWeave(40, 5_000, fanThree: true));
        Assert.Equal("hold", ResolveBurstWeave(40, 5_001, fanThree: true));
        Assert.Equal("fan-dance-iii", ResolveBurstWeave(90_000, 40, fanThree: true));
        Assert.Equal("fan-dance-iii", ResolveBurstWeave(90_000, 0, fanThree: true));

        // 临期扇舞·终仍可抢救，不能穿插百花时不应拦截无关技能。
        Assert.Equal("fan-dance-iv", ResolveBurstWeave(40, 50, fanFourMs: 1_000));
        Assert.Equal("fan-dance-iv", ResolveBurstWeave(39, 1_566, 844, 1_500, fanFourMs: 1_000));
        Assert.Equal("fan-dance-iv", ResolveBurstWeave(90_000, 101, fanFourMs: 12_000));
        Assert.Equal("fan-dance-iv", ResolveBurstWeave(90_000, 95, 850, fanFourMs: 12_000));
        Assert.Equal("fan-dance", ResolveBurstWeave(40, 50, burstDisabled: true));
        Assert.Equal("fan-dance", ResolveBurstWeave(40, 50, downtimeMs: 3_000));
    }

    private static string ResolveBurstWeave(int devilmentMs, int flourishMs, int remainingMs = 1_866,
        int durationMs = 2_500, bool strongAlign = false, bool aoe = false, bool fanThree = false,
        int fanFourMs = 0, bool burstDisabled = false, int downtimeMs = 60_000, byte feathers = 3)
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.PutOnRecast(TechnicalStepId, 10_000);
        world.PutOnRecast(DevilmentId, DancerJobFacts.DevilmentRecastMs - devilmentMs);
        world.PutOnRecast(FlourishId, DancerJobFacts.FlourishRecastMs - flourishMs);
        world.SetGauge(new(JobGaugeKind.Dancer, 1, null) { Dancer = new(0, feathers, 0, false, 0) });
        if (aoe)
        {
            world.SetEntities([Self(), Hostile(Enemy, 3), Hostile(Enemy + 1, 4)]);
            world.SetEnemyList([Enemy, Enemy + 1]);
        }

        var statuses = new List<StatusSnapshot>
        {
            new(player, TechnicalFinishStatus, player, durationMs == 1_500 ? 19_400 : 18_000, 1)
        };
        if (fanThree)
            statuses.Add(new(player, DancerJobFacts.ThreefoldFanDanceStatus, player, 20_000, 1));
        if (fanFourMs > 0)
            statuses.Add(new(player, DancerJobFacts.FourfoldFanDanceStatus, player, fanFourMs, 1));
        world.SetStatuses([.. statuses]);

        var frozen = LoadFrozenDancerRotation();
        var ogcd = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        var settings = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["strong-align"] = SettingValue.FromBool(strongAlign)
        });
        var result = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var slots = Math.Min(2, (remainingMs - 180) / 600);
            var window = OpenDancerWindow() with
            {
                GcdDurationMs = durationMs, GcdRemainingMs = remainingMs, CanSubmitGcd = false,
                EstimatedLatencyMs = 80, SafetyMarginMs = 100, WeaveLockBudgetMs = 600,
                WeavesThatFit = slots, AllowedWeaves = slots, RemainingWeaveCapacity = slots
            };
            result = ogcd(frame with
            {
                BurstDisabled = burstDisabled, ExecutionWindow = window,
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = downtimeMs }
            }, settings);
        }));
        return result.Outcome switch
        {
            ResolverOutcome.StopLane => "hold",
            ResolverOutcome.NoDecision => "none",
            _ => result.Intent.ActionKey.Value
        };
    }

    [Fact]
    public void FlourishPreservesAnExistingFanDanceThreeAtLevel72()
    {
        var world = World(72);
        var player = world.Player.ObjectId;
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.SetStatuses([new StatusSnapshot(player, DancerJobFacts.ThreefoldFanDanceStatus, player, 10_000, 1)]);

        Run(world, 6_000);

        Assert.Equal(new[] { FanDanceIIIId, FlourishId, FanDanceIIIId },
            world.UseLog.Select(x => x.ActionId).Where(id => id is FanDanceIIIId or FlourishId).Take(3));
    }

    [Theory]
    [InlineData(70, 3, false, false, false)]
    [InlineData(80, 4, true, false, false)]
    [InlineData(80, 4, true, true, true)]
    [InlineData(50, 1, true, true, true)]
    public void PoolsEspritAndFeathersUntilBurstOrCapRisk(
        byte esprit, byte feathers, bool saber, bool fan, bool inBurst)
    {
        var world = World();
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.SetGauge(new(JobGaugeKind.Dancer, 1, null) { Dancer = new(esprit, feathers, 0, false, 0) });
        if (inBurst)
            world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, TechnicalFinishStatus, world.Player.ObjectId, 10_000, 1)]);

        var run = Run(world, 2_200);

        Assert.Equal(saber, run.Any(a => a.ActualId == SaberDanceId));
        Assert.Equal(fan, run.Any(a => a.ActualId == FanDanceId));
    }

    [Theory]
    [InlineData(null, 80, 30_000, CascadeId)]
    [InlineData(null, 90, 30_000, SaberDanceId)]
    [InlineData("auto", 80, 31_000, SaberDanceId)]
    [InlineData("70", 65, 60_000, CascadeId)]
    [InlineData("70", 70, 60_000, SaberDanceId)]
    [InlineData("85", 80, 60_000, CascadeId)]
    [InlineData("80", 80, 30_000, SaberDanceId)]
    [InlineData("50", 45, 10_000, CascadeId)]
    [InlineData("50", 50, 10_000, SaberDanceId)]
    [InlineData("90", 50, 60_000, SaberDanceId, true)]
    [InlineData("50", 50, 1_000, TechnicalStepId, false, true)]
    public void SaberDanceThresholdControlsFillerWithoutOverridingBurstOrAlignment(
        string? threshold, byte esprit, int techRemainingMs, uint expected, bool inBurst = false, bool strongAlign = false)
    {
        var world = SaberDanceWorld(esprit, techRemainingMs);
        if (inBurst)
            world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, TechnicalFinishStatus, world.Player.ObjectId, 10_000, 1)]);

        var run = Run(world, 2_200, configure: ui =>
        {
            if (threshold is not null)
                Assert.True(ui.SetSetting("saber-dance-threshold", SettingValue.FromOptionKey(threshold)));
            if (strongAlign)
                Assert.True(ui.SetSetting("strong-align", SettingValue.FromBool(true)));
        });

        Assert.Equal(expected, run.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Theory]
    [InlineData("auto", null, SaberDanceId)]
    [InlineData("85", null, CascadeId)]
    [InlineData("85", 5_000, SaberDanceId)]
    public void SaberDanceWithBurstDisabledRespectsManualThresholdUntilFightEnd(
        string threshold, int? fightMs, uint expected)
    {
        var world = SaberDanceWorld(70, 60_000);
        var timeline = fightMs is { } ms ? new StaticCombatTimeline(new TimelineSchedule(ms, [], [], [], [])) : null;
        var run = Run(world, 2_200, burstEnabled: false, timeline: timeline, configure: ui =>
            Assert.True(ui.SetSetting("saber-dance-threshold", SettingValue.FromOptionKey(threshold))));

        Assert.Equal(expected, run.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Fact]
    public void SaberDanceTargetForecastUsesTheCurrentThresholdEvenInTheSameFrame()
    {
        var world = SaberDanceWorld(70, 10_000);
        var enemies = new[] { Hostile(Enemy, 3, dummy: true), Hostile(Enemy + 1, 5, dummy: true) };
        world.SetEntities([Self(), .. enemies]);
        var frozen = LoadFrozenDancerRotation();
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        var targets = new AoeTargetingContext(enemies.Select(e => new AoeTargetCandidate(e.Snapshot, 1)).ToArray(),
            enemies.Select(e => e.Snapshot).ToArray(), ReadOnlyMemory<EntitySnapshot>.Empty, Enemy);

        Assert.True(publisher.TryPublish(frame =>
        {
            var sample = frame with { ExecutionWindow = OpenDancerWindow(), AoeDisabled = false };
            AoeTargetingDecision Select(string threshold) => frozen.AoeTargeting!(sample,
                new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
                {
                    ["saber-dance-threshold"] = SettingValue.FromOptionKey(threshold)
                }), targets);

            Assert.False(Select("auto").IsValid);
            Assert.Equal(DancerActions.SaberDance.Key, Select("70").ActionKey);
            Assert.False(Select("85").IsValid);
            Assert.False(Select("42").IsValid);

            var command = frozen.CommandHandlers["dnc.set_saber_dance_threshold"];
            NamedCommandOutcome Set(TimelineValue value) => command(sample, new NamedCommandContext(1, default,
                arguments: new Dictionary<string, TimelineValue> { ["value"] = value })).Outcome;
            Assert.Equal(NamedCommandOutcome.Completed, Set(TimelineValue.FromUtf8String("50")));
            Assert.Equal(DancerActions.SaberDance.Key, Select("85").ActionKey);
            Assert.Equal(NamedCommandOutcome.Rejected, Set(TimelineValue.FromUtf8String("51")));
            Assert.Equal(NamedCommandOutcome.Rejected, Set(TimelineValue.FromInt64(70)));
            Assert.Equal(NamedCommandOutcome.Rejected, command(sample, new NamedCommandContext(1, default)).Outcome);
            Assert.Equal(DancerActions.SaberDance.Key, Select("85").ActionKey);
            Assert.Equal(NamedCommandOutcome.Completed, Set(TimelineValue.FromUtf8String("auto")));
            Assert.False(Select("70").IsValid);
            Assert.Equal(NamedCommandOutcome.Completed, Set(TimelineValue.FromUtf8String("restore")));
            Assert.Equal(DancerActions.SaberDance.Key, Select("70").ActionKey);

            Assert.Equal(NamedCommandOutcome.Completed, Set(TimelineValue.FromUtf8String("50")));
            frozen.Update!(sample with { Encounter = sample.Encounter with { InCombat = false } }, new LifecycleContext(1, default));
            Assert.False(Select("85").IsValid);
        }));
    }

    [Fact]
    public void CompiledThresholdCommandSpendsEarlyAndRestoresPlayerSettingOnPhaseChange()
    {
        var world = SaberDanceWorld(65, 10_000);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null });
        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.True(ui.SetSetting("saber-dance-threshold", SettingValue.FromOptionKey("85")));
            ui.PublishFrame();
            combat.SelectTimeline("dnc-esprit");
            world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
            world.PutOnRecast(CascadeId, 1_000);
            combat.IsBurstEnabled = true;
            combat.IsEnabled = true;
            for (var elapsed = 100; elapsed <= 5_000; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { CombatElapsedMs = elapsed });
                // P2 再给相同的伶俐，排除第一发剑舞耗掉资源导致第二发无法施放。
                if (elapsed == 3_000)
                    world.SetGauge(new(JobGaugeKind.Dancer, 1, null) { Dancer = new(65, 0, 0, false, 0) });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
                Assert.Equal("85", ui.ContractSettings["saber-dance-threshold"].Text);
            }

            Assert.Equal("dnc-esprit", combat.ActiveTimelineName);
            Assert.Equal(new[] { SaberDanceId, CascadeId },
                world.UseLog.Where(a => a.ActionId is SaberDanceId or CascadeId).Select(a => a.ActionId).Take(2));
            return 0;
        }, prepareTimeline: WriteThresholdTimeline);
    }

    [Fact]
    public void L5ForwardsTheRequiredSaberDanceThresholdArgument()
    {
        using var directory = new TemporaryDirectory();
        WriteThresholdTimeline(directory.Path);
        var report = TimelineValidatorRunner.Run(new ValidationRequest
        {
            EncounterPath = Path.Combine(directory.Path, "dnc-esprit", "timeline", "encounter.json"),
            JobPath = Path.Combine(directory.Path, "dnc-esprit", "timeline", "jobs", "ai.dnc", "dnc-esprit.job.json"),
            Level = "L5",
            FastSimulation = true,
        });
        Assert.True(report.Passed, report.Summary + Environment.NewLine + string.Join(Environment.NewLine, report.Findings.Select(f => f.Message)));
    }

    private static void WriteThresholdTimeline(string dutiesRoot)
    {
        var timelineDir = Directory.CreateDirectory(Path.Combine(dutiesRoot, "dnc-esprit", "timeline")).FullName;
        var job = Directory.CreateDirectory(Path.Combine(timelineDir, "jobs", "ai.dnc")).FullName;
        var graph = new TimelinePhaseGraph("p1",
        [
            new TimelinePhase("p1", "Phase 1", null, [], [], [new TimelinePhaseTransition("p2", TimelinePhaseTrigger.Time(2_500))], []),
            new TimelinePhase("p2", "Phase 2", null, [], [], [], []),
        ]);
        var schedule = new TimelineSchedule(60_000, [], [], [], [], [], graph);
        var encounter = new EncounterGenerationResult("dnc-esprit", "Dancer", 1, 1, 1, 1, "7.5", schedule, [], []);
        File.WriteAllText(Path.Combine(timelineDir, "encounter.json"), MultiLogPhaseAnalyzer.SerializeEncounterJson(encounter));
        File.WriteAllText(Path.Combine(job, "dnc-esprit.job.json"), JobTimelineSerializer.Serialize(new JobTimelineDocument
        {
            SchemaVersion = 4, Kind = "job", AcrId = "ai.dnc", Id = "dnc-esprit-job", Title = "Dancer",
            EncounterId = "dnc-esprit", EncounterHash = TimelineScheduleHash.Of(schedule), Scripts = ["Threshold.cs"],
        }));
        File.WriteAllText(Path.Combine(job, "Threshold.cs"), """
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class Threshold : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.AtPhaseTime("p1", 500).UseCommand("dnc.set_saber_dance_threshold", "value", TimelineValue.FromUtf8String("50"));
                }
            }
            """);
    }

    [Fact]
    public void StandardizedCommandsAndMitigationBehaveProperly()
    {
        var pack = JobCatalog.For(JobId.Dancer)!;
        var packageDir = PackageDirectory();
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(packageDir, "DancerAI.dll"));
        var packageType = asm.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var rotation = package.CreateRotation(info.RotationId);
        var manifest = AcrCapabilityExporter.FromRotation(info, rotation, pack);
        var frozen = rotation.Freeze();

        string[] expectedCommands = ["mit.party.shield_samba", "mit.party.improvisation", "mit.party.curing_waltz", "util.anti_kb", "util.interrupt", "dnc.set_saber_dance_threshold"];
        foreach (var cmd in expectedCommands)
        {
            Assert.Contains(cmd, manifest.CommandNames);
            Assert.True(frozen.CommandHandlers.ContainsKey(cmd), $"Missing command handler for '{cmd}'.");
            Assert.NotNull(frozen.Commands.Single(c => c.Name == cmd).Spec);
        }

        // 未被远敏团减覆盖时自动减伤选择防守之桑巴；已被策动覆盖时跳过。
        var world = World(100, Ally(FirstAlly, 2, JobId.Warrior, JobRole.Tank));
        InRotation(world, mitigate: true, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            world.Advance(100);
            host.MockFramework.TriggerFrame();
            var frame = combat.Snapshot.LastFrame;
            var ctx = new TestCallbackContext();

            var action = frozen.Mitigation!(frame, ctx, new MitigationRequest(Enemy, 1, frame.Header.SampledAtMs + 2_000) { MarkerKind = DamageMarkerKind.Stack, MarkerTargetObjectId = 1 });
            Assert.NotNull(action);
            Assert.Equal("shield-samba", action!.Value.ActionKey.Value);

            world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, TacticianStatus, FirstAlly, 10_000, 1)]);
            host.MockFramework.TriggerFrame();
            var covered = frozen.Mitigation!(combat.Snapshot.LastFrame, ctx, new MitigationRequest(Enemy, 1, combat.Snapshot.LastFrame.Header.SampledAtMs + 2_000) { MarkerKind = DamageMarkerKind.Stack, MarkerTargetObjectId = 1 });
            Assert.Null(covered);
            return 0;
        });
    }

    [Fact]
    public void MitigationFallsBackToImprovisationWhenShieldSambaOnCooldown()
    {
        var pack = JobCatalog.For(JobId.Dancer)!;
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(PackageDirectory(), "DancerAI.dll"));
        var packageType = asm.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var frozen = package.CreateRotation(info.RotationId).Freeze();

        var world = World(100, Ally(FirstAlly, 2, JobId.Warrior, JobRole.Tank));
        world.PutOnRecast(ShieldSambaId, 0);
        world.PutOnRecast(TechnicalStepId, 0);
        world.PutOnRecast(StandardStepId, 0);
        InRotation(world, mitigate: true, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            world.Advance(100);
            host.MockFramework.TriggerFrame();
            var frame = combat.Snapshot.LastFrame;
            var ctx = new TestCallbackContext();

            var request = new MitigationRequest(Enemy, 1, frame.Header.SampledAtMs + 2_000) { MarkerKind = DamageMarkerKind.Stack, MarkerTargetObjectId = 1 };
            var improvAction = frozen.Mitigation!(frame, ctx, request);
            Assert.NotNull(improvAction);
            Assert.Equal("improvisation", improvAction!.Value.ActionKey.Value);
            Assert.True(improvAction.Value.IsPreparation);
            var late = request with { ImpactAtMs = frame.Header.SampledAtMs + 1_000 };
            Assert.False(frozen.Mitigation(frame, ctx, late)?.IsPreparation);

            // 停手引导即兴表演期间遇到团伤时，自动减伤打断引导并补即兴表演结束套盾。
            world.SetEntities([Self(), PartyEntity(Ally(FirstAlly, 2, JobId.Warrior, JobRole.Tank))]);
            world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, ImprovisationStatus, world.Player.ObjectId, 12_000, 1)]);
            world.Advance(1_000);
            host.MockFramework.TriggerFrame();
            var finishAction = frozen.Mitigation!(combat.Snapshot.LastFrame, ctx, request);
            Assert.NotNull(finishAction);
            Assert.Equal("improvised-finish", finishAction!.Value.ActionKey.Value);
            Assert.False(finishAction.Value.IsPreparation);
            return 0;
        });
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(600_000, true)]
    [InlineData(-1, false)]
    public void CuringWaltzChecksPartyMembersNearDancePartner(int remainingMs, bool expectCuringWaltz)
    {
        var partner = new PartyMemberSnapshot(2, FirstAlly, JobId.Dragoon, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            Role = JobRole.MeleeDps,
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(20, 0, 0)
        };
        var lowAlly = new PartyMemberSnapshot(3, FirstAlly + 1, JobId.WhiteMage, 100, 50_000, 100_000, 10_000, 10_000, false)
        {
            Role = JobRole.Healer,
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(21, 0, 0)
        };
        var world = World(100, partner, lowAlly);
        world.PutOnRecast(ShieldSambaId, 0);
        world.PutOnRecast(ImprovisationId, 0);

        var pack = JobCatalog.For(JobId.Dancer)!;
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(PackageDirectory(), "DancerAI.dll"));
        var packageType = asm.GetTypes().Single(static t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var frozen = package.CreateRotation(info.RotationId).Freeze();
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        Assert.True(publisher.TryPublish(frame =>
        {
            var combatFrame = frame with
            {
                Statuses = new StatusSnapshot[]
                {
                    new(FirstAlly, DancerJobFacts.DancePartnerStatus, world.Player.ObjectId, remainingMs, 1) { IsPermanent = remainingMs == 0 }
                },
                ExecutionWindow = OpenDancerWindow()
            };
            var action = frozen.Mitigation!(combatFrame, new TestCallbackContext(),
                new MitigationRequest(Enemy, 1, combatFrame.Header.SampledAtMs + 1_500)
                {
                    MarkerKind = DamageMarkerKind.Stack,
                    MarkerTargetObjectId = 1
                });
            if (expectCuringWaltz)
            {
                Assert.NotNull(action);
                Assert.Equal("curing-waltz", action!.Value.ActionKey.Value);
            }
            else
            {
                Assert.Null(action);
            }
        }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AutoImprovisationWeavesInFillerAndRespectsToggle(bool autoImprovisation)
    {
        var world = World(100);
        // 跳过开场技巧舞步爆发期，直接进入纯填充窗口验证 120s 即兴表演双插与开关控制。
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);

        InRotation(world, mitigate: true, (host, combat, _) =>
        {
            var loadedRotation = Assert.IsType<LoadedRotation>(App.Resolve<RotationManager>().Snapshot.CurrentRotation);
            loadedRotation.Ui.SetSetting("auto-improvisation", SettingValue.FromBool(autoImprovisation));
            loadedRotation.Ui.PublishFrame();
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < 12_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            var ids = world.UseLog.Select(x => x.ActionId).ToArray();
            if (autoImprovisation)
            {
                var improvIndex = Array.IndexOf(ids, ImprovisationId);
                var finishIndex = Array.IndexOf(ids, ImprovisedFinishId);
                Assert.True(improvIndex >= 0, "Expected Improvisation to be used during filler.");
                Assert.True(finishIndex > improvIndex, "Expected Improvised Finish immediately after Improvisation.");
                Assert.True(world.TryGetStatus(ImprovisedFinishStatus, (uint)world.Player.ObjectId, out long _));
            }
            else
            {
                Assert.DoesNotContain(ImprovisationId, ids);
                Assert.DoesNotContain(ImprovisedFinishId, ids);
            }

            return 0;
        });
    }

    [Fact]
    public void DowntimeChannelsImprovisationAndFinishesWhenTargetBecomesAttackable()
    {
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 20_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        // Boss 暂时不可选中（停手空窗）。
        world.SetEntities([
            Self(),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, dummy: true, inCombat: true) with
            {
                Snapshot = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, dummy: true, inCombat: true).Snapshot with
                {
                    IsTargetable = false
                }
            }
        ]);

        InRotation(world, mitigate: true, (host, combat, _) =>
        {
            var loadedRotation = Assert.IsType<LoadedRotation>(App.Resolve<RotationManager>().Snapshot.CurrentRotation);
            loadedRotation.Ui.SetSetting("auto-improvisation", SettingValue.FromBool(true));
            loadedRotation.Ui.PublishFrame();
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < 4_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Contains(world.UseLog, x => x.ActionId == ImprovisationId);
            Assert.True(world.TryGetStatus(ImprovisationStatus, (uint)world.Player.ObjectId, out long _));
            Assert.DoesNotContain(world.UseLog, x => x.ActionId == ImprovisedFinishId);

            // Boss 恢复可选中后立即接即兴表演结束套盾，再恢复常规战技。
            world.SetEntities([Self(), Hostile(Enemy, 3, dummy: true)]);
            for (var elapsed = 0; elapsed < 3_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.Contains(world.UseLog, x => x.ActionId == ImprovisedFinishId);
            Assert.True(world.TryGetStatus(ImprovisedFinishStatus, (uint)world.Player.ObjectId, out long _));
            return 0;
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DowntimeStartsStandardStepWithoutAttackableEnemyAndFinishesWhenTargetReturns(bool invincible)
    {
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        var enemy = Hostile(Enemy, 3, dummy: true);
        world.SetEntities([Self(), invincible
            ? enemy with { Snapshot = enemy.Snapshot with { IsInvincible = true } }
            : UntargetableEnemy()]);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 4_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Contains(world.UseLog, x => x.ActionId == StandardStepId);
            Assert.DoesNotContain(world.UseLog, x => x.ActionId == TechnicalStepId);
            Assert.DoesNotContain(world.UseLog, x => x.ActionId == DoubleStandardFinishId);
            Assert.True(world.TryGetStatus(DancerJobFacts.StandardStepStatus, (uint)world.Player.ObjectId, out long _));

            world.SetEntities([Self(), enemy]);
            for (var elapsed = 0; elapsed < 3_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.Contains(world.UseLog, x => x.ActionId == DoubleStandardFinishId);
            Assert.True(world.TryGetStatus(StandardFinishStatus, (uint)world.Player.ObjectId, out long _));
            return 0;
        });
    }

    [Fact]
    public void DowntimeStandardStepToggleOffSkipsDance()
    {
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.SetEntities([Self(), UntargetableEnemy()]);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            var loadedRotation = Assert.IsType<LoadedRotation>(App.Resolve<RotationManager>().Snapshot.CurrentRotation);
            loadedRotation.Ui.SetSetting("auto-downtime-dance", SettingValue.FromBool(false));
            loadedRotation.Ui.PublishFrame();
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 4_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.DoesNotContain(world.UseLog, x => x.ActionId == StandardStepId);
            return 0;
        });
    }

    [Fact]
    public void TimelineDowntimeDelaysStandardStepUntilFinishCanLandOnReturn()
    {
        // 停手窗 [0, 10s)：10 秒的停手不在开头起舞，等到回场前约 6 秒再起舞，让双色收尾正好落在回场时。
        var timeline = new StaticCombatTimeline(new TimelineSchedule(120_000,
            [new TimelineSegment(0, 10_000, TimelineWindowFlags.Untargetable)], [], [], []));
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.SetEntities([Self(), UntargetableEnemy()]);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 14_000; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                var returned = world.CombatElapsedMs >= 10_000;
                world.SetEntities(returned ? [Self(), Hostile(Enemy, 3, dummy: true)] : [Self(), UntargetableEnemy()]);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            var cast = Assert.Single(world.UseLog, x => x.ActionId == StandardStepId);
            Assert.InRange(cast.AtMs, 3_800, 4_800);
            Assert.Equal(0u, world.LastFailureActionId);
            Assert.Contains(world.UseLog, x => x.ActionId == DoubleStandardFinishId);
            return 0;
        }, timeline);
    }

    [Fact]
    public void SelectingAnIdleEnemyWithoutCountdownDoesNotStartADanceOrAttack()
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null });
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, inCombat: false)
        ]);

        Assert.Empty(Run(world, 2_000));
    }

    [Fact]
    public void DowntimeStandardStepSkipsWhenAttackableHostileIsStillInRange()
    {
        // 未选中目标：场上仍有 3 米内可选中存活敌人，不属于停手。
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.SetEntities([Self(), Hostile(Enemy, 3, dummy: true)]);
        world.SetCurrentTarget(null);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 3_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.DoesNotContain(world.UseLog, x => x.ActionId == StandardStepId);
            return 0;
        });

        // 当前目标临时切到队友：场上仍有 3 米内可选中存活敌人，同样不属于停手。
        var ally = Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps);
        var allyTargetWorld = World(100, ally);
        allyTargetWorld.PutOnRecast(TechnicalStepId, 60_000);
        allyTargetWorld.PutOnRecast(FlourishId, 30_000);
        allyTargetWorld.PutOnRecast(DevilmentId, 60_000);
        allyTargetWorld.SetCurrentTarget(FirstAlly);

        InRotation(allyTargetWorld, mitigate: false, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 3_000; elapsed += 100)
            {
                allyTargetWorld.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.DoesNotContain(allyTargetWorld.UseLog, x => x.ActionId == StandardStepId);
            return 0;
        });
    }

    [Fact]
    public void DowntimeStandardStepStillStartsWhenAllHostilesAreBeyondAttackRange()
    {
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.SetEntities([Self(), Hostile(Enemy, 30, dummy: true)]);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 4_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Contains(world.UseLog, x => x.ActionId == StandardStepId);
            return 0;
        });
    }

    [Fact]
    public void DowntimeStandardStepWaitsWhenFlourishTransitionIsPending()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.SetEntities([Self(), UntargetableEnemy()]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult pending = ResolverResult.NoDecision;
        ResolverResult settled = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var flourishEntry = new ExecutionHistoryEntry(
                Sequence: 1,
                AttemptId: new AttemptId(1, 1),
                RequestId: null,
                ActionKey: DancerActions.Flourish.Key,
                ActualId: FlourishId,
                ActorObjectId: world.Player.ObjectId,
                TargetObjectId: Enemy,
                TargetLocationYalms: null,
                OccurredAtMs: frame.Header.SampledAtMs - 500,
                State: ExecutionHistoryState.Submitted,
                Evidence: ExecutionEvidenceKind.RequestAccepted);
            pending = gcdHandler(frame with
            {
                ExecutionWindow = OpenDancerWindow(),
                ExecutionHistory = new ExecutionHistory(new[] { flourishEntry }),
            }, new ResolverContext(1, default));
            settled = gcdHandler(frame with { ExecutionWindow = OpenDancerWindow() }, new ResolverContext(1, default));
        }));

        Assert.NotEqual("standard-step", pending.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, settled.Outcome);
        Assert.Equal("standard-step", settled.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    public void WorldHintsDowntimeEndDelaysStandardStepForBothDowntimeHintForms(long? nextDowntimeInMs)
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.SetEntities([Self(), UntargetableEnemy()]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult waiting = ResolverResult.NoDecision;
        ResolverResult due = ResolverResult.NoDecision;
        ResolverResult noForecast = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var window = OpenDancerWindow();
            waiting = gcdHandler(frame with
            {
                ExecutionWindow = window,
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = nextDowntimeInMs, NextDowntimeEndInMs = 10_000 },
            }, new ResolverContext(1, default));
            due = gcdHandler(frame with
            {
                ExecutionWindow = window,
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = nextDowntimeInMs, NextDowntimeEndInMs = 4_000 },
            }, new ResolverContext(1, default));
            noForecast = gcdHandler(frame with { ExecutionWindow = window }, new ResolverContext(1, default));
        }));

        Assert.NotEqual("standard-step", waiting.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, due.Outcome);
        Assert.Equal("standard-step", due.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, noForecast.Outcome);
        Assert.Equal("standard-step", noForecast.Intent.ActionKey.Value);
    }

    [Fact]
    public void PullWindowOpenWithoutCountdownPullUnblocksOpeningAttackAndPrioritizesDanceSteps()
    {
        var frozen = LoadFrozenDancerRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var noCountdownPullCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:dancer-gcd"];

        var sim = World(100);
        sim.SetEncounter(sim.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null });
        sim.SetEntities([
            Entity(sim.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, dummy: true, inCombat: false)
        ]);
        var publisher = new CombatFramePublisher(sim, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        CombatFrame baseFrame = default;
        Assert.True(publisher.TryPublish(f => baseFrame = f));

        var idleFrame = baseFrame with { ExecutionWindow = OpenDancerWindow() };
        frozen.Update?.Invoke(idleFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(idleFrame, noCountdownPullCtx).Outcome);

        var activeCountdownFrame = idleFrame with
        {
            Encounter = idleFrame.Encounter with { CountdownRemainingMs = 100 },
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = 100 }
        };
        frozen.Update?.Invoke(activeCountdownFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(activeCountdownFrame, noCountdownPullCtx).Outcome);

        var pullWindowFrame = idleFrame with
        {
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = null }
        };
        frozen.Update?.Invoke(pullWindowFrame, lifecycleCtx);
        var decision = gcd(pullWindowFrame, noCountdownPullCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Contains(decision.Intent.ActionKey.Value, new[] { "technical-step", "standard-step", "cascade" });

        // 正在起舞时即使 PullWindowOpen，仍优先完成舞步。
        var dancingStates = pullWindowFrame.ActionStates.ToArray();
        for (var i = 0; i < dancingStates.Length; i++)
        {
            if (dancingStates[i].ActionKey.Value is "emboite" or "entrechat" or "jete" or "pirouette")
                dancingStates[i] = dancingStates[i] with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 };
        }
        var dancingPullFrame = pullWindowFrame with
        {
            ActionStates = dancingStates,
            JobGauge = new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(0, 0, 0, true, 15999u) },
            Statuses = new StatusSnapshot[] { new(sim.Player.ObjectId, DancerJobFacts.StandardStepStatus, sim.Player.ObjectId, 14_000, 1) }
        };
        frozen.Update?.Invoke(dancingPullFrame, lifecycleCtx);
        var stepDecision = gcd(dancingPullFrame, noCountdownPullCtx);
        Assert.Equal(ResolverOutcome.Execute, stepDecision.Outcome);
        Assert.Equal("emboite", stepDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void CountdownOpenerWaitsWhenOutOfFinishRangeEarlyAndCompletesOnApproach()
    {
        var ally = Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps);
        var world = World(100, ally);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 16_000 });
        world.SetEntities([
            Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(20, 0, 0), 100_000, dummy: true, inCombat: false),
            PartyEntity(ally)
        ]);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;

            for (long elapsed = 0; elapsed <= 16_400; elapsed += 200)
            {
                if (elapsed == 13_000)
                {
                    world.SetEntities([
                        Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
                        Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, dummy: true, inCombat: false),
                        PartyEntity(ally)
                    ]);
                }

                world.Advance(200);
                if (elapsed >= 16_000 && world.Encounter.InCombat != true)
                {
                    world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, CountdownRemainingMs = null });
                }
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            var ids = world.UseLog.Select(x => x.ActionId).ToArray();
            Assert.Contains(StandardStepId, ids);
            Assert.Contains(DoubleStandardFinishId, ids);
            Assert.True(world.TryGetStatus(StandardFinishStatus, (uint)world.Player.ObjectId, out long _));
            Assert.Equal(0u, world.LastFailureActionId);
            return 0;
        });
    }

    [Fact]
    public void CountdownOpenerPreDancesStandardStepAndPullsWithDoubleStandardFinish()
    {
        var ally = Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps);
        var world = World(100, ally);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 16_000 });
        world.SetEntities([
            Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, dummy: true, inCombat: false),
            PartyEntity(ally)
        ]);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;

            for (long elapsed = 0; elapsed <= 16_400; elapsed += 200)
            {
                world.Advance(200);
                if (elapsed >= 16_000 && world.Encounter.InCombat != true)
                {
                    world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, CountdownRemainingMs = null });
                }
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            var ids = world.UseLog.Select(x => x.ActionId).ToArray();
            Assert.Contains(ClosedPositionId, ids);
            Assert.Contains(StandardStepId, ids);
            Assert.Contains(DoubleStandardFinishId, ids);
            Assert.True(world.TryGetStatus(StandardFinishStatus, (uint)world.Player.ObjectId, out long _));
            Assert.Equal(0u, world.LastFailureActionId);
            return 0;
        });
    }

    [Fact]
    public void PackageOutputHygieneAndSymmetricLocalizationMatchProductionContract()
    {
        var dir = PackageDirectory();
        Assert.True(File.Exists(Path.Combine(dir, "DancerAI.dll")));
        Assert.True(File.Exists(Path.Combine(dir, "AEAssist4.ACR.Common.dll")));
        Assert.True(File.Exists(Path.Combine(dir, "timeline-api.json")));
        Assert.True(File.Exists(Path.Combine(dir, "timeline-api.md")));

        var files = Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName)
            .ToArray();
        Assert.DoesNotContain("AEAssist4.CombatRoutine.Contracts.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("AEAssist4.Jobs.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("AEAssist4.ImGuiEx.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(files, f => f is not null && f.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase));

        var srcDir = Path.Combine(RepositoryRoots.OutputRoot(), "acr", "src", "AEAssist.ACR.DancerAI", "loc");
        using var zh = JsonDocument.Parse(File.ReadAllText(Path.Combine(srcDir, "zh-CN.json")));
        using var en = JsonDocument.Parse(File.ReadAllText(Path.Combine(srcDir, "en.json")));
        var zhKeys = zh.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var enKeys = en.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(zhKeys, enKeys);
        Assert.NotEmpty(zhKeys);
    }

    [Fact]
    public void SkipsFanDanceFourAtTwentyYalmsAndUsesTwentyFiveYalmFanDanceThree()
    {
        var world = World(100);
        var player = world.Player.ObjectId;
        world.SetEntities([Self(), Hostile(Enemy, 21f, dummy: true)]);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.SetStatuses([
            new StatusSnapshot(player, DancerJobFacts.FourfoldFanDanceStatus, player, 20_000, 1),
            new StatusSnapshot(player, DancerJobFacts.ThreefoldFanDanceStatus, player, 20_000, 1),
        ]);

        var run = Run(world, 1_500);

        Assert.DoesNotContain(run, static a => a.ActualId == FanDanceIVId);
        Assert.Contains(run, static a => a.ActualId == FanDanceIIIId);
    }

    [Fact]
    public void AttacksWhenProactiveAttackIsDisabledAndTankAlreadyEngagedTarget()
    {
        var world = World(100);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null });
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, inCombat: true),
        ]);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            Assert.False(App.Resolve<Configuration>().CombatRoutine.ProactiveAttackEnabled);
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 1_500; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.NotEmpty(world.UseLog);
            return 0;
        });
    }

    [Fact]
    public void OutOfCombatPullAppliesClosedPositionWithAllowIdleOgcdAndSkipsWhenDutyComplete()
    {
        var frozen = LoadFrozenDancerRotation();
        var pullIndex = Array.FindIndex(frozen.Resolvers.ToArray(), static r => r.Lane == ResolverLane.Pull);
        var alwaysIndex = Array.FindIndex(frozen.Resolvers.ToArray(), static r => r.Lane == ResolverLane.Always);
        var gcdIndex = Array.FindIndex(frozen.Resolvers.ToArray(), static r => r.Lane == ResolverLane.Gcd);
        Assert.True(pullIndex >= 0, "Expected Dancer to register ResolverLane.Pull.");
        Assert.True(alwaysIndex > pullIndex && gcdIndex > alwaysIndex, "Expected Pull before Always and Gcd.");

        var pullHandler = frozen.ResolverHandlers[frozen.Resolvers[pullIndex].Key];
        var world = World(100, Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps));
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null, DutyState = DutyState.InProgress });

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult pullPartner = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var idleFrame = frame with { ExecutionWindow = OpenDancerWindow() with { CanSubmitOgcd = false } };
            pullPartner = pullHandler(idleFrame, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, pullPartner.Outcome);
        Assert.Equal("closed-position", pullPartner.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(FirstAlly), pullPartner.Intent.Target);
        Assert.True(pullPartner.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

        world.Advance(100);
        world.SetEncounter(world.Encounter with { InCombat = false, DutyState = DutyState.Complete });
        ResolverResult completeResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var idleFrame = frame with { ExecutionWindow = OpenDancerWindow() with { CanSubmitOgcd = false } };
            completeResult = pullHandler(idleFrame, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.NoDecision, completeResult.Outcome);
    }

    [Fact]
    public void PermanentZeroRemainingClosedPositionWithSentinelSourceSuppressesRecastWhileForeignSourceDoesNot()
    {
        var frozen = LoadFrozenDancerRotation();
        var pullHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Pull).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        var world = World(100, Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps));
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null, DutyState = DutyState.InProgress });
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, ClosedPositionStatus, 0xE0000000UL, 0, 1) { IsPermanent = true }]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult pullSentinel = ResolverResult.NoDecision;
        ResolverResult ogcdSentinel = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var idleFrame = frame with { ExecutionWindow = OpenDancerWindow() with { CanSubmitOgcd = false } };
            pullSentinel = pullHandler(idleFrame, new ResolverContext(1, default));

            var combatFrame = frame with
            {
                Encounter = frame.Encounter with { InCombat = true, CombatElapsedMs = 1_000 },
                ExecutionWindow = OpenDancerWindow() with { CanSubmitGcd = false },
            };
            ogcdSentinel = ogcdHandler(combatFrame, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.NoDecision, pullSentinel.Outcome);
        Assert.NotEqual("closed-position", ogcdSentinel.Intent.ActionKey.Value);

        // 他人施加的同 ID 状态不得遮蔽自身闭式舞姿选伴需求。
        world.Advance(100);
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, ClosedPositionStatus, FirstAlly + 99, 0, 1) { IsPermanent = true }]);
        ResolverResult pullForeign = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var idleFrame = frame with { ExecutionWindow = OpenDancerWindow() with { CanSubmitOgcd = false } };
            pullForeign = pullHandler(idleFrame, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, pullForeign.Outcome);
        Assert.Equal("closed-position", pullForeign.Intent.ActionKey.Value);
    }

    [Fact]
    public void SkipsImprovisationWhileMovingAndHoldsDanceFinishOutOfRangeUntilExpiring()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        // 1. 移动中双插窗口不开启 Improvisation。
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult movingOgcd = ResolverResult.NoDecision;
        ResolverResult stillOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var window = OpenDancerWindow() with { GcdRemainingMs = 2_000 };
            movingOgcd = ogcdHandler(frame with { AutoMitigationEnabled = true, Player = frame.Player with { IsMoving = true }, ExecutionWindow = window }, new ResolverContext(1, default));
            stillOgcd = ogcdHandler(frame with { AutoMitigationEnabled = true, Player = frame.Player with { IsMoving = false }, ExecutionWindow = window }, new ResolverContext(1, default));
        }));

        Assert.NotEqual("improvisation", movingOgcd.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, stillOgcd.Outcome);
        Assert.Equal("improvisation", stillOgcd.Intent.ActionKey.Value);

        // 2. 步满超 15m（且舞步 buff 未临期）时不空挥结束舞步；临期（<= 2.5s）才强制结束。
        world.Advance(100);
        world.SetEntities([Self(), Hostile(Enemy, 18f, dummy: true)]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(0, 0, 2, true, 0) });
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.StandardStepStatus, world.Player.ObjectId, 10_000, 1)]);

        ResolverResult outOfRangeGcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            outOfRangeGcd = gcdHandler(frame with { ExecutionWindow = OpenDancerWindow() }, new ResolverContext(1, default));
        }));
        Assert.Equal(ResolverOutcome.NoDecision, outOfRangeGcd.Outcome);

        world.Advance(100);
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.StandardStepStatus, world.Player.ObjectId, 2_000, 1)]);
        ResolverResult expiringGcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            expiringGcd = gcdHandler(frame with { ExecutionWindow = OpenDancerWindow() }, new ResolverContext(1, default));
        }));
        Assert.Equal(ResolverOutcome.Execute, expiringGcd.Outcome);
        Assert.Equal("double-standard-finish", expiringGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void SavesBurstCooldownsOnDyingDungeonTrashAndAcceptsEmptyResolverContext()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        var world = World(100);
        world.SetEncounter(world.Encounter with { IsDungeon = true, InBossBattle = false, InCombat = true, CombatElapsedMs = 10_000 });
        world.SetEntities([
            Self(),
            new(new EntitySnapshot(Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 0.5f, 0,
                null, false, null, null, true, true, false, true, 20_000, 100_000, 10_000, 10_000, null, IsDummy: false) { IsBoss = false }, "Dungeon Trash"),
        ]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult trashGcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenDancerWindow() };
            trashGcd = gcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, trashGcd.Outcome);
        Assert.NotEqual("technical-step", trashGcd.Intent.ActionKey.Value);
        Assert.NotEqual("standard-step", trashGcd.Intent.ActionKey.Value);

        // 技巧舞步进入冷却后，Devilment / Flourish / Improvisation 仍因残血小怪被保留。
        world.Advance(100);
        world.PutOnRecast(TechnicalStepId, 10_000);
        ResolverResult trashOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenDancerWindow() with { GcdRemainingMs = 2_000 } };
            trashOgcd = ogcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.NoDecision, trashOgcd.Outcome);

        // Boss 战同血量正常释放技巧舞步。
        world.Advance(100);
        world.PutOnRecast(TechnicalStepId, DancerJobFacts.TechnicalStepRecastMs);
        world.SetEncounter(world.Encounter with { IsDungeon = true, InBossBattle = true, InCombat = true, CombatElapsedMs = 10_000 });
        world.SetEntities([
            Self(),
            new(new EntitySnapshot(Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 0.5f, 0,
                null, false, null, null, true, true, false, true, 20_000, 100_000, 10_000, 10_000, null, IsDummy: false) { IsBoss = true }, "Boss"),
        ]);

        ResolverResult bossGcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenDancerWindow() };
            bossGcd = gcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, bossGcd.Outcome);
        Assert.Equal("technical-step", bossGcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void AutoInterruptUsesHeadGrazeWhenEnabledAndRespectsToggleCommandAndPresets()
    {
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.SetEntities([
            Self(),
            new(Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(12, 0, 0), 100_000).Snapshot with
            {
                IsCasting = true,
                IsCastInterruptible = true,
                CastActionId = 1000,
                CastRemainingMs = 2_000
            }, "Interruptible Enemy")
        ]);

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            var loaded = Assert.IsType<LoadedRotation>(App.Resolve<RotationManager>().Snapshot.CurrentRotation);
            var rotation = loaded.Rotation;
            var ogcdKey = rotation.ResolverRegistrations.Single(static r => r.Lane == ResolverLane.Ogcd).Key;

            var controlsPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Controls);
            Assert.DoesNotContain("auto-interrupt", controlsPane.ItemKeys);
            Assert.Contains("host.combat.auto-interrupt", controlsPane.ItemKeys);

            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.high_end");
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.dungeon");

            Assert.True(loaded.Ui.ApplyPreset("preset.high_end"));
            loaded.Ui.PublishFrame();
            Assert.False(loaded.Ui.ContractSettings["auto-pre-dance"].Bool);
            Assert.True(loaded.Ui.ContractSettings["auto-partner"].Bool);

            Assert.True(loaded.Ui.ApplyPreset("preset.dungeon"));
            loaded.Ui.PublishFrame();
            Assert.True(loaded.Ui.ContractSettings["auto-pre-dance"].Bool);

            combat.IsEnabled = true;
            world.Advance(100);
            host.MockFramework.TriggerFrame();
            var frame = combat.Snapshot.LastFrame with { ExecutionWindow = OpenDancerWindow() };

            // 自动打断统一由宿主共通技能接管，ACR 自身 oGCD 不再重复发出伤头；手动 util.interrupt 命令仍可执行并在不可打断时拒绝。
            Assert.NotEqual("head-graze", rotation.Resolve(frame, ogcdKey, combat.Snapshot.Epoch).Intent.ActionKey.Value);
            Assert.True(combat.IsAutoInterruptEnabled);
            combat.IsAutoInterruptEnabled = false;
            Assert.False(combat.IsAutoInterruptEnabled);

            var cmdOk = rotation.InvokeNamedCommand(frame, "util.interrupt", combat.Snapshot.Epoch);
            Assert.Equal(NamedCommandOutcome.Execute, cmdOk.Outcome);
            Assert.Equal("head-graze", cmdOk.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(Enemy), cmdOk.Intent.Target);

            var nonInterruptible = frame with
            {
                Entities = new[] { frame.Entities.Span[0], frame.Entities.Span[1] with { IsCastInterruptible = false } }
            };
            Assert.Equal(NamedCommandOutcome.Rejected, rotation.InvokeNamedCommand(nonInterruptible, "util.interrupt", combat.Snapshot.Epoch).Outcome);
            return 0;
        });
    }

    [Fact]
    public void ImprovisationChannelGuardHoldsNormalRotationWithoutBlockingImprovisedFinish()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, ImprovisationStatus, world.Player.ObjectId, 12_000, 1)]);
        world.SetEntities([
            Self(),
            new(Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000).Snapshot with
            {
                IsCasting = true,
                IsCastInterruptible = true,
                CastActionId = 1000,
                CastRemainingMs = 2_000
            }, "Caster")
        ]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult blockedGcd = ResolverResult.NoDecision;
        ResolverResult blockedOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var states = frame.ActionStates.ToArray();
            for (var i = 0; i < states.Length; i++)
            {
                if (states[i].ActionKey == DancerActions.ImprovisedFinish.Key)
                {
                    states[i] = states[i] with
                    {
                        IsUsable = false,
                        IsOffCooldown = false,
                        CooldownRemainingMs = 500
                    };
                }
            }

            var framed = frame with
            {
                ActionStates = states,
                ExecutionWindow = OpenDancerWindow(),
                AutoMitigationEnabled = true
            };
            blockedGcd = gcdHandler(framed, new ResolverContext(1, default));
            blockedOgcd = ogcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.StopLane, blockedGcd.Outcome);
        Assert.Equal(ResolverOutcome.StopLane, blockedOgcd.Outcome);

        // 当即兴表演结束就绪且存在可攻击目标时，不被 ChannelGuard 误阻断。
        world.Advance(100);
        ResolverResult finishOgcd = ResolverResult.NoDecision;
        ResolverResult finishIdleGcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var states = frame.ActionStates.ToArray();
            for (var i = 0; i < states.Length; i++)
            {
                if (states[i].ActionKey == DancerActions.ImprovisedFinish.Key)
                {
                    states[i] = states[i] with
                    {
                        Availability = Availability.Available,
                        ResolvedId = ImprovisedFinishId,
                        IsUnlocked = true,
                        IsUsable = true,
                        IsOffCooldown = true,
                        IsResourceSufficient = true,
                        CooldownRemainingMs = 0
                    };
                }
            }

            var readyFrame = frame with
            {
                ActionStates = states,
                ExecutionWindow = OpenDancerWindow(),
                AutoMitigationEnabled = true
            };
            finishOgcd = ogcdHandler(readyFrame, new ResolverContext(1, default));

            var idleFrame = readyFrame with
            {
                ExecutionWindow = OpenDancerWindow() with { CanSubmitOgcd = false }
            };
            finishIdleGcd = gcdHandler(idleFrame, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, finishOgcd.Outcome);
        Assert.Equal("improvised-finish", finishOgcd.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, finishIdleGcd.Outcome);
        Assert.Equal("improvised-finish", finishIdleGcd.Intent.ActionKey.Value);
        Assert.True(finishIdleGcd.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
    }

    [Theory]
    [InlineData(SilkenSymmetryStatus, false, FanDanceId)]
    [InlineData(SilkenFlowStatus, false, FanDanceId)]
    [InlineData(DancerJobFacts.FlourishingSymmetryStatus, true, FanDanceIIId)]
    [InlineData(DancerJobFacts.FlourishingFlowStatus, true, FanDanceIIId)]
    public void FourFeathersMakeRoomForOneFeatherWhenAProcIsAvailable(uint proc, bool aoe, uint spender)
    {
        var world = World();
        var player = world.Player.ObjectId;
        if (aoe)
            world.SetEntities([Self(), Hostile(Enemy, 3f), Hostile(Enemy + 1, 4f)]);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        // 剑舞先消耗伶俐，让产羽触发在本次插入窗口中仍然有效。
        world.SetGauge(new(JobGaugeKind.Dancer, 1, null) { Dancer = new(80, 4, 0, false, 0) });
        world.SetStatuses([new StatusSnapshot(player, proc, player, 15_000, 1)]);

        Run(world, 2_200);

        Assert.Equal(new[] { spender }, world.UseLog.Select(a => a.ActionId).Where(id => id is FanDanceId or FanDanceIIId));
    }

    [Theory]
    [InlineData(0, 20_000, false, "fan-dance-iv")]
    [InlineData(1_000, 20_000, false, "fan-dance-iv")]
    [InlineData(1_001, 20_000, false, "fan-dance")]
    [InlineData(15_000, 3_000, false, "fan-dance-iv")]
    [InlineData(15_000, 20_000, true, "fan-dance-iv")]
    public void FourFeathersRespectProcExpiryFanFourUrgencyAndPendingSpend(
        int procMs, int fanFourMs, bool pendingSpend, string expected)
    {
        var frozen = LoadFrozenDancerRotation();
        var ogcd = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];
        var world = World();
        var player = world.Player.ObjectId;
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.SetGauge(new(JobGaugeKind.Dancer, 1, null) { Dancer = new(0, 4, 0, false, 0) });
        world.SetStatuses([
            new StatusSnapshot(player, DancerJobFacts.FourfoldFanDanceStatus, player, fanFourMs, 1),
            new StatusSnapshot(player, SilkenSymmetryStatus, player, procMs, 1)
        ]);
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with
            {
                ExecutionWindow = OpenDancerWindow() with { GcdRemainingMs = 1_000, CanSubmitGcd = false }
            };
            // 已提交扇舞·序但量谱尚未扣层时，不能因仍显示四层再消耗一次。
            if (pendingSpend)
                framed = framed with
                {
                    ExecutionHistory = new ExecutionHistory(new[]
                    {
                        new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("fan-dance"), FanDanceId,
                            Enemy, null, null, frame.Header.SampledAtMs, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
                    })
                };
            var result = ogcd(framed, new ResolverContext(1, default));
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expected, result.Intent.ActionKey.Value);
        }));
    }

    [Fact]
    public void TillanaAvoidsEspritOvercapAndFourFeathersWithProcPreemptNonUrgentFanDanceFour()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.SetStatuses([
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.FlourishingFinishStatus, world.Player.ObjectId, 20_000, 1),
            new StatusSnapshot(world.Player.ObjectId, SilkenFlowStatus, world.Player.ObjectId, 15_000, 1),
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.FourfoldFanDanceStatus, world.Player.ObjectId, 20_000, 1)
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(60, 4, 0, false, 0) });

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult saberFirst = ResolverResult.NoDecision;
        ResolverResult fanFirst = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenDancerWindow() };
            saberFirst = gcdHandler(framed, new ResolverContext(1, default));
            fanFirst = ogcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, saberFirst.Outcome);
        Assert.Equal("saber-dance", saberFirst.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, fanFirst.Outcome);
        Assert.Equal("fan-dance", fanFirst.Intent.ActionKey.Value);

        world.Advance(100);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(50, 4, 0, false, 0) });
        world.SetStatuses([
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.FlourishingFinishStatus, world.Player.ObjectId, 20_000, 1),
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.FourfoldFanDanceStatus, world.Player.ObjectId, 20_000, 1),
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.ThreefoldFanDanceStatus, world.Player.ObjectId, 20_000, 1)
        ]);

        ResolverResult tillanaNext = ResolverResult.NoDecision;
        ResolverResult fanThreeFirst = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var framed = frame with { ExecutionWindow = OpenDancerWindow() };
            tillanaNext = gcdHandler(framed, new ResolverContext(1, default));
            fanThreeFirst = ogcdHandler(framed, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, tillanaNext.Outcome);
        Assert.Equal("tillana", tillanaNext.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, fanThreeFirst.Outcome);
        Assert.Equal("fan-dance-iii", fanThreeFirst.Intent.ActionKey.Value);
    }

    [Fact]
    public void UntimelinedDungeonBossAtOrBelowFivePercentHoldsLongCooldowns()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        var world = World(100);
        world.SetEncounter(world.Encounter with { IsDungeon = true, InBossBattle = true, InCombat = true, CombatElapsedMs = 45_000 });
        world.SetEntities([
            Self(),
            new(new EntitySnapshot(Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 0.5f, 0,
                null, false, null, null, true, true, false, true, 4_000, 100_000, 10_000, 10_000, null, IsDummy: false) { IsBoss = true }, "Dying Boss"),
        ]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult bossGcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            bossGcd = gcdHandler(frame with { ExecutionWindow = OpenDancerWindow() }, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.Execute, bossGcd.Outcome);
        Assert.NotEqual("technical-step", bossGcd.Intent.ActionKey.Value);
        Assert.NotEqual("standard-step", bossGcd.Intent.ActionKey.Value);

        world.Advance(100);
        world.PutOnRecast(TechnicalStepId, 10_000);
        ResolverResult bossOgcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            bossOgcd = ogcdHandler(frame with { ExecutionWindow = OpenDancerWindow() with { GcdRemainingMs = 2_000 } }, new ResolverContext(1, default));
        }));

        Assert.Equal(ResolverOutcome.NoDecision, bossOgcd.Outcome);
    }

    [Fact]
    public void JobWorldExposesPotionAndSimulationAppliesDanceOfTheDawnReadyAndImprovisedFinishDuration()
    {
        var pack = JobCatalog.For(JobId.Dancer)!;
        Assert.Equal(SimulatedPotions.Dexterity, pack.World.Potion);
        Assert.Contains(SimulatedPotions.MedicatedModifier, pack.World.DamageModifiers);

        var specs = pack.World.ActionsForLevel(100).ToDictionary(s => s.ActionId);
        Assert.Contains(specs[ImprovisedFinishId].AppliedStatuses!,
            s => s.StatusId == ImprovisedFinishStatus && s.DurationMs == DancerJobFacts.ImprovisedFinishDurationMs);
        Assert.Equal(30_000, DancerJobFacts.ImprovisedFinishDurationMs);
        Assert.Contains(DancerJobFacts.DanceOfTheDawnReadyStatus, specs[DanceOfTheDawnId].ConsumedStatuses!);
        Assert.Contains(DancerJobFacts.StandardStepStatus, specs[DoubleStandardFinishId].ConsumedStatuses!);
        Assert.Contains(DancerJobFacts.TechnicalStepStatus, specs[QuadrupleTechnicalFinishId].ConsumedStatuses!);

        var world = World(100);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(50, 0, 4, true, 0) });
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.TechnicalStepStatus, world.Player.ObjectId, 10_000, 1)]);
        Assert.True(world.TryUseAction(QuadrupleTechnicalFinishId,
            AEAssist4.Framework.MemApi.NativeActionKind.Action,
            AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);

        Assert.True(world.TryGetStatus(DancerJobFacts.DanceOfTheDawnReadyStatus, (uint)world.Player.ObjectId, out _));
        Assert.Single(specs[DanceOfTheDawnId].ConsumedStatuses!);
    }

    [Fact]
    public void PotionSettingIsOptInAndConsumesDexterityPotionDuringBurstWithWeaveRoom()
    {
        var defaultWorld = World(100);
        defaultWorld.Declare(SimulatedPotions.Dexterity);
        defaultWorld.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        var defaultRun = Run(defaultWorld, 20_000, potion: false);
        Assert.DoesNotContain(defaultRun, static a => a.ActualId == SimulatedPotions.DexterityPotionItemId);

        var enabledWorld = World(100);
        enabledWorld.Declare(SimulatedPotions.Dexterity);
        enabledWorld.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        var enabledRun = Run(enabledWorld, 20_000, potion: true);
        Assert.Equal(1, enabledRun.Count(static a => a.ActualId == SimulatedPotions.DexterityPotionItemId));
        Assert.True(enabledWorld.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)enabledWorld.Player.ObjectId, out _));

        // Direct weave-room check on loaded oGCD resolver: 600ms remaining blocks potion, 1200ms allows it.
        var frozen = LoadFrozenDancerRotation();
        var ogcdKey = frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key;
        var ogcdHandler = frozen.ResolverHandlers[ogcdKey];

        var sim = World(100);
        sim.Declare(SimulatedPotions.Dexterity);
        sim.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        sim.PutOnRecast(DevilmentId, 0);
        sim.SetStatuses([new StatusSnapshot(sim.Player.ObjectId, TechnicalFinishStatus, sim.Player.ObjectId, 18_000, 1)]);
        var publisher = new CombatFramePublisher(sim, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true),
        });

        ResolverResult tightResult = ResolverResult.NoDecision;
        ResolverResult openResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var tightWindow = OpenDancerWindow() with { GcdRemainingMs = 600 };
            tightResult = ogcdHandler(frame with { ExecutionWindow = tightWindow, AutoPotionEnabled = true }, potionCtx);

            var openWindow = OpenDancerWindow() with { GcdRemainingMs = 1_200 };
            openResult = ogcdHandler(frame with { ExecutionWindow = openWindow, AutoPotionEnabled = true }, potionCtx);
        }));

        Assert.NotEqual("potion", tightResult.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, openResult.Outcome);
        Assert.Equal("potion", openResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void PredictiveDanceStepsUseLocalDispatchAndGuardImprovisationFlourishDevilmentAndFeathers()
    {
        var frozen = LoadFrozenDancerRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcdKey = frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key;
        var ogcdKey = frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key;
        var gcd = frozen.ResolverHandlers[gcdKey];
        var ogcd = frozen.ResolverHandlers[ogcdKey];

        var sim = World(100);
        var publisher = new CombatFramePublisher(sim, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        CombatFrame baseFrame = default;
        Assert.True(publisher.TryPublish(f => baseFrame = f));

        // 1. 舞步以 ConfirmPolicy.LocalDispatch 提交，且在 1000ms 回滚窗内不重复按同一未回包的舞步。
        var dancingGauge = new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(0, 0, 0, true, 15999u) };
        var stepActionStates = baseFrame.ActionStates.ToArray();
        for (var i = 0; i < stepActionStates.Length; i++)
        {
            if (stepActionStates[i].ActionKey.Value is "emboite" or "entrechat" or "jete" or "pirouette")
                stepActionStates[i] = stepActionStates[i] with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 };
        }
        var step1Frame = baseFrame with
        {
            Header = baseFrame.Header with { SampledAtMs = 5_000 },
            ActionStates = stepActionStates,
            JobGauge = dancingGauge,
            Statuses = new StatusSnapshot[] { new(sim.Player.ObjectId, DancerJobFacts.StandardStepStatus, sim.Player.ObjectId, 14_000, 1) },
            ExecutionWindow = OpenDancerWindow()
        };
        frozen.Update?.Invoke(step1Frame, lifecycleCtx);
        var step1Decision = gcd(step1Frame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, step1Decision.Outcome);
        Assert.Equal("emboite", step1Decision.Intent.ActionKey.Value);
        Assert.Equal(ConfirmPolicy.LocalDispatch, step1Decision.Intent.ConfirmPolicy);

        var step1PendingFrame = step1Frame with
        {
            Header = step1Frame.Header with { SampledAtMs = 5_200 },
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("emboite"), 15999u,
                    sim.Player.ObjectId, null, null, 5_000, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(step1PendingFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(step1PendingFrame, resolverCtx).Outcome);

        // 超过 1000ms 回滚窗仍未推进时安全回退重按。
        var step1RollbackFrame = step1PendingFrame with
        {
            Header = step1PendingFrame.Header with { SampledAtMs = 6_100 }
        };
        frozen.Update?.Invoke(step1RollbackFrame, lifecycleCtx);
        var rollbackDecision = gcd(step1RollbackFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, rollbackDecision.Outcome);
        Assert.Equal("emboite", rollbackDecision.Intent.ActionKey.Value);

        // 2. 即兴表演刚提交但状态 1827 尚未落地时，HoldIfChannelingOrStarting 阻断 GCD/oGCD。
        var improvStartFrame = baseFrame with
        {
            Header = baseFrame.Header with { SampledAtMs = 7_000 },
            ExecutionWindow = OpenDancerWindow(),
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(2, new AttemptId(1, 2), null, new("improvisation"), ImprovisationId,
                    sim.Player.ObjectId, null, null, 6_800, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(improvStartFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.StopLane, gcd(improvStartFrame, resolverCtx).Outcome);
        Assert.Equal(ResolverOutcome.StopLane, ogcd(improvStartFrame, resolverCtx).Outcome);

        // 3. 百花争艳刚提交但结束动作未落地时，禁止重开标准舞步；探戈刚提交时，禁止重开标准舞步。
        var noTechOrFinish = baseFrame.ActionStates.ToArray();
        for (var i = 0; i < noTechOrFinish.Length; i++)
        {
            if (noTechOrFinish[i].ActionKey.Value is "technical-step" or "finishing-move" or "tillana" or "starfall-dance" or "last-dance" or "saber-dance" or "dance-of-the-dawn")
                noTechOrFinish[i] = noTechOrFinish[i] with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 };
        }
        var flourishPendingFrame = baseFrame with
        {
            Header = baseFrame.Header with { SampledAtMs = 8_000 },
            ActionStates = noTechOrFinish,
            ExecutionWindow = OpenDancerWindow(),
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(3, new AttemptId(1, 3), null, new("flourish"), FlourishId,
                    sim.Player.ObjectId, null, null, 7_700, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(flourishPendingFrame, lifecycleCtx);
        var flourishGcd = gcd(flourishPendingFrame, resolverCtx);
        Assert.NotEqual("standard-step", flourishGcd.Intent.ActionKey.Value);

        var devilmentPendingFrame = flourishPendingFrame with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(4, new AttemptId(1, 4), null, new("devilment"), DevilmentId,
                    sim.Player.ObjectId, null, null, 7_700, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(devilmentPendingFrame, lifecycleCtx);
        var devilmentGcd = gcd(devilmentPendingFrame, resolverCtx);
        Assert.NotEqual("standard-step", devilmentGcd.Intent.ActionKey.Value);

        // 4. 扇舞·破（1s CD）防抖/冷却期间，只有 1 枚幻扇且多目标时严禁降级打成扇舞·序双花。
        var aoeEntities = new EntitySnapshot[]
        {
            Hostile(Enemy, 2f).Snapshot,
            Hostile(Enemy + 1, 2.5f).Snapshot
        };
        var fanStates = baseFrame.ActionStates.ToArray();
        for (var i = 0; i < fanStates.Length; i++)
        {
            var key = fanStates[i].ActionKey.Value;
            if (key == "fan-dance-ii")
                fanStates[i] = fanStates[i] with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 700 };
            else if (key == "fan-dance")
                fanStates[i] = fanStates[i] with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 };
            else if (key is "devilment" or "flourish")
                fanStates[i] = fanStates[i] with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 };
        }
        var fanDoubleSpendFrame = baseFrame with
        {
            Header = baseFrame.Header with { SampledAtMs = 9_000 },
            Entities = aoeEntities,
            ActionStates = fanStates,
            JobGauge = new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new(0, 1, 0, false, 0) },
            Statuses = new StatusSnapshot[] { new(sim.Player.ObjectId, TechnicalFinishStatus, sim.Player.ObjectId, 15_000, 1) },
            ExecutionWindow = OpenDancerWindow(),
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(5, new AttemptId(1, 5), null, new("fan-dance-ii"), FanDanceIIId,
                    sim.Player.ObjectId, null, null, 8_700, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(fanDoubleSpendFrame, lifecycleCtx);
        var fanOgcd = ogcd(fanDoubleSpendFrame, resolverCtx);
        if (fanOgcd.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual("fan-dance", fanOgcd.Intent.ActionKey.Value);
    }

    [Fact]
    public void CompletedStepDoesNotBlockTheSameActionAsTheNextStep()
    {
        // 真实游戏的舞步顺序由随机图标决定，连续两步可能是同一动作；量谱已推进后，
        // 上一步在回滚窗内的确认记录不能被当成“当前待回包的下一步”。
        var world = World();
        var player = world.Player.ObjectId;
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Dancer, 1, null)
        {
            Dancer = new(0, 0, 0, true, 15999u)
        });
        world.SetStatuses([new(player, DancerJobFacts.StandardStepStatus, player, 14_000, 1)]);

        var frozen = LoadFrozenDancerRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var gcd = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        Assert.True(publisher.TryPublish(frame =>
        {
            var states = frame.ActionStates.ToArray();
            for (var i = 0; i < states.Length; i++)
            {
                if (states[i].ActionKey.Value == "emboite")
                    states[i] = states[i] with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 };
            }
            var combatFrame = frame with
            {
                Header = frame.Header with { SampledAtMs = 6_500 },
                ActionStates = states,
                ExecutionWindow = OpenDancerWindow()
            };
            var startFrame = combatFrame with { Header = combatFrame.Header with { SampledAtMs = 5_000 } };
            frozen.Update?.Invoke(startFrame, lifecycleCtx);

            var completedFrame = combatFrame with
            {
                // 第一步已完成，随机出的下一步仍是同一个动作；确认记录与量谱推进按同一帧时间落地。
                Header = combatFrame.Header with { SampledAtMs = 6_100 },
                JobGauge = new JobGaugePayload(JobGaugeKind.Dancer, 1, null)
                {
                    Dancer = new(0, 0, 1, true, 15999u)
                },
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("emboite"), 15999u,
                        player, null, null, 6_100, ExecutionHistoryState.Confirmed,
                        ExecutionEvidenceKind.RequestAccepted)
                })
            };
            frozen.Update?.Invoke(completedFrame, lifecycleCtx);
            var result = gcd(completedFrame, new ResolverContext(1, default));
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal("emboite", result.Intent.ActionKey.Value);
        }));
    }

    [Fact]
    public void PlanDispatchedStepRemainsPendingWhileGaugeHasNotAdvanced()
    {
        // 起手 plan 直接派发舞步时不会经过 CommitGcdDecision；量谱尚未推进前，
        // 仍必须依赖历史记录防重，不能因为新增量谱水位过滤而丢掉这条保护。
        var world = World();
        var player = world.Player.ObjectId;
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Dancer, 1, null)
        {
            Dancer = new(0, 0, 0, true, 15999u)
        });
        world.SetStatuses([new(player, DancerJobFacts.StandardStepStatus, player, 14_000, 1)]);

        var frozen = LoadFrozenDancerRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var gcd = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        Assert.True(publisher.TryPublish(frame =>
        {
            var states = frame.ActionStates.ToArray();
            for (var i = 0; i < states.Length; i++)
            {
                if (states[i].ActionKey.Value == "emboite")
                    states[i] = states[i] with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 };
            }
            var startFrame = frame with
            {
                Header = frame.Header with { SampledAtMs = 5_000 },
                ActionStates = states,
                ExecutionWindow = OpenDancerWindow()
            };
            frozen.Update?.Invoke(startFrame, lifecycleCtx);

            var pendingFrame = startFrame with
            {
                Header = startFrame.Header with { SampledAtMs = 5_300 },
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("emboite"), 15999u,
                        player, null, null, 5_100, ExecutionHistoryState.Submitted,
                        ExecutionEvidenceKind.RequestAccepted)
                })
            };
            frozen.Update?.Invoke(pendingFrame, lifecycleCtx);
            var result = gcd(pendingFrame, new ResolverContext(1, default));
            Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        }));
    }

    [Fact]
    public void FirstObservationMidDanceKeepsInFlightStepProtection()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Dancer, 1, null)
        {
            Dancer = new(0, 0, 0, true, 15999u)
        });
        world.SetStatuses([new(player, DancerJobFacts.StandardStepStatus, player, 14_000, 1)]);

        var frozen = LoadFrozenDancerRotation();
        var gcd = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        Assert.True(publisher.TryPublish(frame =>
        {
            var states = frame.ActionStates.ToArray();
            for (var i = 0; i < states.Length; i++)
            {
                if (states[i].ActionKey.Value == "emboite")
                    states[i] = states[i] with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 };
            }
            var combatFrame = frame with
            {
                Header = frame.Header with { SampledAtMs = 5_000 },
                ActionStates = states,
                ExecutionWindow = OpenDancerWindow(),
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("emboite"), 15999u,
                        player, null, null, 4_900, ExecutionHistoryState.Submitted,
                        ExecutionEvidenceKind.RequestAccepted)
                })
            };
            frozen.Update?.Invoke(combatFrame, new LifecycleContext(1, default));
            var result = gcd(combatFrame, new ResolverContext(1, default));
            Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
        }));
    }

    [Fact]
    public void ClosedPositionFallsBackToPartyEntityWhenMemberDeathFieldIsUnknown()
    {
        var ally = new PartyMemberSnapshot(2, FirstAlly, JobId.Dragoon, 100, 100_000, 100_000, 10_000, 10_000, null)
        {
            Role = JobRole.MeleeDps,
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(4, 0, 0)
        };
        var world = World(100, ally);

        var frozen = LoadFrozenDancerRotation();
        var ogcd = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        Assert.True(publisher.TryPublish(frame =>
        {
            var combatFrame = frame with
            {
                Party = new[] { ally },
                ExecutionWindow = OpenDancerWindow()
            };
            var result = ogcd(combatFrame, new ResolverContext(1, default));
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal("closed-position", result.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(FirstAlly), result.Intent.Target);
        }));
    }

    [Theory]
    [InlineData(null, 1_000, true, 0, false)]
    [InlineData(false, 1_000, true, 80, false)]
    [InlineData(true, 1_000, true, 0, true)]
    [InlineData(true, 1_000, true, 80, true)]
    [InlineData(true, 2_000, true, 80, false)]
    [InlineData(true, 1_000, false, 80, false)]
    public void StrongAlignmentReservesTheNextGcdForTechnicalStep(
        bool? strongAlign, int cooldownMs, bool burstEnabled, byte esprit, bool wait)
    {
        var world = World();
        // 模拟器接收已过去的复唱时间，用例给出的是剩余时间。
        world.PutOnRecast(TechnicalStepId, DancerJobFacts.TechnicalStepRecastMs - cooldownMs);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.SetGauge(new(JobGaugeKind.Dancer, 1, null) { Dancer = new(esprit, 0, 0, false, 0) });

        InRotation(world, mitigate: false, (host, combat, _) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            if (strongAlign is { } value)
                Assert.True(ui.SetSetting("strong-align", SettingValue.FromBool(value)));
            ui.PublishFrame();
            combat.IsBurstEnabled = burstEnabled;
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 4_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            var first = world.UseLog.First(entry => entry.ActionId is TechnicalStepId or CascadeId or SaberDanceId);
            if (wait)
            {
                Assert.Equal(TechnicalStepId, first.ActionId);
                Assert.InRange(first.AtMs, cooldownMs, cooldownMs + 500);
            }
            else
            {
                Assert.Contains(first.ActionId, new[] { CascadeId, SaberDanceId });
                Assert.True(first.AtMs < cooldownMs);
            }

            Assert.Equal(0u, world.LastFailureActionId);
            return 0;
        });
    }

    [Theory]
    [InlineData(2_500, 0, 1_000, SilkenSymmetryStatus, "reverse-cascade")]
    [InlineData(2_500, 0, 1_000, TechnicalFinishStatus, null)]
    [InlineData(2_500, 400, 1_900, 0, null)]
    [InlineData(2_500, 400, 1_901, 0, "cascade")]
    [InlineData(2_000, 400, 1_600, 0, null)]
    [InlineData(2_000, 400, 1_601, 0, "cascade")]
    [InlineData(2_500, 0, 1_000, 0, null, true)]
    [InlineData(2_500, 0, 1_000, 0, "cascade", false, 21f)]
    public void StrongAlignmentRespectsQueueTimingUrgentProcsAndTechnicalStepGuards(
        int duration, int remaining, int techRemaining, uint statusId, string? expected,
        bool aoeDisabled = false, float distance = 3f)
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetEntities([Self(), Hostile(Enemy, distance, dummy: true)]);
        world.PutOnRecast(TechnicalStepId, DancerJobFacts.TechnicalStepRecastMs - techRemaining);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        if (statusId == TechnicalFinishStatus)
            world.SetStatuses([new StatusSnapshot(player, statusId, FirstAlly, 8_000, 1)]);
        else if (statusId != 0)
            world.SetStatuses([new StatusSnapshot(player, statusId, player, 2_000, 1)]);
        var frozen = LoadFrozenDancerRotation();
        var gcd = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        var settings = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["strong-align"] = SettingValue.FromBool(true)
        });

        Assert.True(publisher.TryPublish(frame =>
        {
            var window = OpenDancerWindow() with { GcdDurationMs = duration, GcdRemainingMs = remaining };
            var result = gcd(frame with { ExecutionWindow = window, AoeDisabled = aoeDisabled }, settings);
            if (expected is null)
            {
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
                return;
            }

            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(expected, result.Intent.ActionKey.Value);
        }));
    }

    [Theory]
    [InlineData("flow", true, true, false, false, "fountainfall", 0)]
    [InlineData("combo", true, true, false, false, "fountain")]
    [InlineData("saber", true, true, false, false, "saber-dance")]
    [InlineData("combo", true, false, false, false, "fountain")]
    [InlineData("combo", false, true, false, false, "fountain")]
    [InlineData("combo", true, true, true, false, "fountain")]
    [InlineData("combo", true, true, false, true, "fountain")]
    [InlineData("combo", true, true, false, false, "fountain", 0, true)]
    [InlineData("combo", true, true, false, false, "fountain", 2_500, false, 1_490)]
    [InlineData("combo", true, true, false, false, "fountain", 2_500, false, 12, 2)]
    public void StrongAlignmentBridgesTechnicalStepReadinessAtZeroCooldown(
        string scenario, bool strongAlign, bool observeCooldown, bool disableAtZero, bool replacedAtZero, string filler,
        int gcdDuration = 2_500, bool advanceCycle = false, int initialCooldown = 10, int earlyZeroMs = 0)
    {
        var world = World();
        world.SetEntities([Self(), Hostile(Enemy, 5.7f, dummy: true)]);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(FlourishId, 53_000);
        world.PutOnRecast(DevilmentId, 114_000);
        world.SetGauge(new(JobGaugeKind.Dancer, 1, null)
        {
            Dancer = new(scenario == "saber" ? (byte)100 : (byte)0, 0, 0, false, 0)
        });
        if (scenario == "flow")
            world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, SilkenFlowStatus, world.Player.ObjectId, 28_000, 1)]);

        var frozen = LoadFrozenDancerRotation();
        var gcd = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        var settings = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["strong-align"] = SettingValue.FromBool(strongAlign)
        });

        var gcdCycle = OpenDancerWindow().GcdCycle;
        var bridges = strongAlign && observeCooldown && !disableAtZero && !replacedAtZero && !advanceCycle;
        var graceMs = Math.Min(100, 1_500 - initialCooldown);
        if (observeCooldown)
        {
            Check(initialCooldown, false, strongAlign ? null : filler);
            if (initialCooldown > 10 && earlyZeroMs == 0)
            {
                world.Advance(initialCooldown - 10);
                Check(10, false, null);
            }
            world.Advance(earlyZeroMs == 0 ? 10 : initialCooldown - earlyZeroMs);
        }

        if (advanceCycle)
            gcdCycle++;

        Check(0, false, bridges ? null : filler);
        world.Advance(graceMs - 1);
        Check(0, false, bridges ? null : filler);
        world.Advance(1);
        Check(0, false, filler);
        world.Advance(1);
        Check(0, false, filler);
        world.Advance(1);
        Check(0, true, "technical-step");

        if (bridges)
        {
            // 在下一次转好前重新观察正 CD，验证技能能在保护期间直接出手。
            world.Advance(DancerJobFacts.TechnicalStepRecastMs - 10);
            Check(10, false, null);
            world.Advance(10);
            Check(0, false, null);
            world.Advance(1);
            Check(0, true, "technical-step");
        }

        void Check(int cooldown, bool usable, string? expected)
        {
            Assert.True(publisher.TryPublish(frame =>
            {
                var states = frame.ActionStates.ToArray();
                var step = Array.FindIndex(states, static s => s.CanonicalId == TechnicalStepId);
                Assert.True(step >= 0);
                states[step] = states[step] with
                {
                    ResolvedId = replacedAtZero && cooldown == 0 && !usable ? TillanaId : TechnicalStepId,
                    CooldownRemainingMs = cooldown,
                    IsUsable = usable,
                    IsOffCooldown = usable,
                    CurrentCharges = usable ? (byte)1 : (byte)0,
                    IsResourceSufficient = true
                };
                var result = gcd(frame with
                {
                    ActionIndex = default,
                    ActionStates = states,
                    BurstDisabled = disableAtZero && cooldown == 0 && !usable,
                    Player = frame.Player with { Combo = scenario == "combo" ? new ComboSnapshot(CascadeId, 27_430) : null },
                    ExecutionWindow = OpenDancerWindow() with { GcdCycle = gcdCycle, GcdDurationMs = gcdDuration }
                }, settings);
                Assert.Equal(expected is null ? ResolverOutcome.NoDecision : ResolverOutcome.Execute, result.Outcome);
                if (expected is not null)
                    Assert.Equal(expected, result.Intent.ActionKey.Value);
            }));
        }
    }

    [Fact]
    public void TimelineDancePrepLeadStartsTechnicalStepEarlyAndHoldsFarBurstWindows()
    {
        // 1. 起舞后 1.5s 出第一步，四步各 1s，归入 5.5s 的提前量。
        var nearWindow = new StaticCombatTimeline(new TimelineSchedule(
            120_000, [], [], [], [new TimelineBurstWindow(5_600, 29_900, TimelineBurstMode.Allowed)]));
        var world = World();
        var nearRun = Run(world, 6_000, timeline: nearWindow);
        Assert.Equal(TechnicalStepId, nearRun.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
        Assert.Equal(5_600, world.UseLog.Single(a => a.ActionId == QuadrupleTechnicalFinishId).AtMs);

        // 2. 距爆发窗超过 5.5s 时继续保留技巧舞步。
        var farWindow = new StaticCombatTimeline(new TimelineSchedule(
            120_000, [], [], [], [new TimelineBurstWindow(15_000, 35_000, TimelineBurstMode.Allowed)]));
        var farRun = Run(World(100), 12_000, timeline: farWindow);
        var techCast = Assert.Single(farRun, a => a.ActualId == TechnicalStepId);
        Assert.InRange(techCast.SubmittedAtMs, 9_500, 12_000);
    }

    [Fact]
    public void BurstPotionSkipsBurstTailAndPrePullCountdownConsumesPotion()
    {
        // 1. 技巧舞步结束/进攻之探戈仅剩不足 10s 尾窗且非终战期时不浪费巧力药。
        var frozen = LoadFrozenDancerRotation();
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        var sim = World(100);
        sim.Declare(SimulatedPotions.Dexterity);
        sim.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        sim.PutOnRecast(TechnicalStepId, 20_000);
        sim.PutOnRecast(DevilmentId, 0);
        sim.PutOnRecast(FlourishId, 0);
        sim.SetStatuses([new StatusSnapshot(sim.Player.ObjectId, TechnicalFinishStatus, sim.Player.ObjectId, 1_500, 1)]);

        var publisher = new CombatFramePublisher(sim, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true),
        });

        ResolverResult tailResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var openWindow = OpenDancerWindow() with { GcdRemainingMs = 1_500 };
            tailResult = ogcdHandler(frame with { ExecutionWindow = openWindow }, potionCtx);
        }));
        Assert.NotEqual("potion", tailResult.Intent.ActionKey.Value);

        // 2. 倒计时开启爆发药时于开怪前自动饮用巧力药并衔接双色标准舞步结束。
        var ally = Ally(FirstAlly, 2, JobId.Dragoon, JobRole.MeleeDps);
        var pullWorld = World(100, ally);
        pullWorld.Declare(SimulatedPotions.Dexterity);
        pullWorld.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        pullWorld.SetEncounter(pullWorld.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 16_000 });
        pullWorld.SetEntities([
            Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000, dummy: true, inCombat: false),
            PartyEntity(ally)
        ]);

        InRotation(pullWorld, mitigate: false, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;

            for (long elapsed = 0; elapsed <= 16_400; elapsed += 200)
            {
                pullWorld.Advance(200);
                if (elapsed >= 16_000 && pullWorld.Encounter.InCombat != true)
                    pullWorld.SetEncounter(pullWorld.Encounter with { InCombat = true, CombatElapsedMs = 0, CountdownRemainingMs = null });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            var useLogIds = pullWorld.UseLog.Select(x => x.ActionId).ToArray();
            var potIndex = Array.IndexOf(useLogIds, SimulatedPotions.DexterityPotionItemId);
            var finishIndex = Array.IndexOf(useLogIds, DoubleStandardFinishId);
            Assert.True(potIndex >= 0, "Expected pre-pull Dexterity Potion when potion toggle is enabled.");
            Assert.True(finishIndex > potIndex, "Expected Double Standard Finish pull after pre-pull potion.");
            Assert.Equal(0u, pullWorld.LastFailureActionId);
            return 0;
        }, potion: true);
    }

    [Fact]
    public void StandardStepConsumesExistingLastDanceFirstAndRespectsWorldHintsDowntime()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];

        // 1. 技巧舞步冷却在 6.5s~9s 之间且已有落幕舞预备时，先打落幕舞再起标准舞步，不覆盖 540 威力。
        var world = World(100);
        world.PutOnRecast(TechnicalStepId, 112_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 112_000);
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.LastDanceReadyStatus, world.Player.ObjectId, 20_000, 1)]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult beforeStandard = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            beforeStandard = gcdHandler(frame with { ExecutionWindow = OpenDancerWindow() }, new ResolverContext(1, default));
        }));
        Assert.Equal(ResolverOutcome.Execute, beforeStandard.Outcome);
        Assert.Equal("last-dance", beforeStandard.Intent.ActionKey.Value);

        // 2. 无轴战斗中 WorldHints 报告 4s 内即将停手时，止损保留标准舞步。
        world.Advance(100);
        world.PutOnRecast(TechnicalStepId, 60_000);
        world.SetStatuses([]);
        ResolverResult downtimeHold = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var hintFrame = frame with
            {
                ExecutionWindow = OpenDancerWindow(),
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 4_000 }
            };
            downtimeHold = gcdHandler(hintFrame, new ResolverContext(1, default));
        }));
        Assert.Equal(ResolverOutcome.Execute, downtimeHold.Outcome);
        Assert.NotEqual("standard-step", downtimeHold.Intent.ActionKey.Value);
    }

    [Fact]
    public void FlourishPreemptsBurstPotionAndBurstPrioritizesDawnAndFanDanceIv()
    {
        var frozen = LoadFrozenDancerRotation();
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];

        // 1. 爆发窗内百花争艳与巧力药同就绪时，优先穿插百花争艳不延误 60s 主冷却。
        var world = World(100);
        world.Declare(SimulatedPotions.Dexterity);
        world.SetPotionItemId(SimulatedPotions.DexterityPotionItemId);
        world.PutOnRecast(TechnicalStepId, 10_000);
        world.PutOnRecast(DevilmentId, 10_000);
        world.SetStatuses([
            new StatusSnapshot(world.Player.ObjectId, ClosedPositionStatus, world.Player.ObjectId, 600_000, 1),
            new StatusSnapshot(world.Player.ObjectId, TechnicalFinishStatus, world.Player.ObjectId, 18_000, 1),
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.DevilmentStatus, world.Player.ObjectId, 18_000, 1),
        ]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true),
        });

        ResolverResult flourishFirst = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            flourishFirst = ogcdHandler(frame with { ExecutionWindow = OpenDancerWindow() with { GcdRemainingMs = 1_500 } }, potionCtx);
        }));
        Assert.Equal(ResolverOutcome.Execute, flourishFirst.Outcome);
        Assert.Equal("flourish", flourishFirst.Intent.ActionKey.Value);

        // 2. 爆发窗满四扇且无产羽预备时，高威扇舞·终（460p）优先于扇舞·序（180p）。
        world.Advance(100);
        world.PutOnRecast(FlourishId, 5_000);
        world.PutItemOnRecast(SimulatedPotions.DexterityPotionItemId, 10_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Dancer, 1, null)
        {
            Dancer = new DancerGauge(Feathers: 4, Esprit: 0, CompletedSteps: 0, IsDancing: false, NextStepActionId: 0)
        });
        world.SetStatuses([
            new StatusSnapshot(world.Player.ObjectId, ClosedPositionStatus, world.Player.ObjectId, 600_000, 1),
            new StatusSnapshot(world.Player.ObjectId, TechnicalFinishStatus, world.Player.ObjectId, 15_000, 1),
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.FourfoldFanDanceStatus, world.Player.ObjectId, 20_000, 1),
        ]);

        ResolverResult fd4First = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            fd4First = ogcdHandler(frame with { ExecutionWindow = OpenDancerWindow() with { GcdRemainingMs = 1_500 } }, potionCtx);
        }));
        Assert.Equal(ResolverOutcome.Execute, fd4First.Outcome);
        Assert.Equal("fan-dance-iv", fd4First.Intent.ActionKey.Value);

        // 3. 大舞后高伶俐（>= 80）且同时持有落幕舞与拂晓舞时，先打拂晓舞泄 50 伶俐防止落幕舞溢出。
        world.Advance(100);
        world.PutOnRecast(StandardStepId, 29_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Dancer, 1, null)
        {
            Dancer = new DancerGauge(Feathers: 0, Esprit: 90, CompletedSteps: 0, IsDancing: false, NextStepActionId: 0)
        });
        world.SetStatuses([
            new StatusSnapshot(world.Player.ObjectId, ClosedPositionStatus, world.Player.ObjectId, 600_000, 1),
            new StatusSnapshot(world.Player.ObjectId, TechnicalFinishStatus, world.Player.ObjectId, 18_000, 1),
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.LastDanceReadyStatus, world.Player.ObjectId, 18_000, 1),
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.DanceOfTheDawnReadyStatus, world.Player.ObjectId, 25_000, 1),
        ]);

        ResolverResult dawnFirst = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            dawnFirst = gcdHandler(frame with { ExecutionWindow = OpenDancerWindow() }, new ResolverContext(1, default));
        }));
        Assert.Equal(ResolverOutcome.Execute, dawnFirst.Outcome);
        Assert.Equal("dance-of-the-dawn", dawnFirst.Intent.ActionKey.Value);
    }

    [Fact]
    public void AutoPreDanceOnlyTriggersInsideActiveDutyNotInOverworldOrCompletedDuty()
    {
        var frozen = LoadFrozenDancerRotation();
        var pullHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Pull).Key];
        var world = World(100);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null });
        world.SetCurrentTarget(null);
        world.SetEntities([Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: false)]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        var ctx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-pre-dance"] = SettingValue.FromBool(true),
        });

        ResolverResult EvaluateForEncounter(EncounterSnapshot encounter)
        {
            ResolverResult res = ResolverResult.NoDecision;
            Assert.True(publisher.TryPublish(frame =>
            {
                res = pullHandler(frame with { ExecutionWindow = OpenDancerWindow(), Encounter = encounter }, ctx);
            }));
            return res;
        }

        var overworld = world.Encounter with
        {
            InCombat = false,
            DutyState = DutyState.None,
            InMission = false,
            IsDungeon = null,
            InDeepDungeon = false
        };
        Assert.Equal(ResolverOutcome.NoDecision, EvaluateForEncounter(overworld).Outcome);

        var completedDuty = world.Encounter with
        {
            InCombat = false,
            DutyState = DutyState.Complete,
            InMission = false,
            IsDungeon = true,
            InDeepDungeon = false
        };
        Assert.Equal(ResolverOutcome.NoDecision, EvaluateForEncounter(completedDuty).Outcome);

        var activeDuty = world.Encounter with
        {
            InCombat = false,
            DutyState = DutyState.InProgress,
            InMission = true,
            IsDungeon = true,
            InDeepDungeon = false
        };
        var activeResult = EvaluateForEncounter(activeDuty);
        Assert.Equal(ResolverOutcome.Execute, activeResult.Outcome);
        Assert.Equal("standard-step", activeResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void FlourishAlignsWithDevilmentDuringTwoMinuteBurstWithoutDelayingOddMinuteFlourish()
    {
        var frozen = LoadFrozenDancerRotation();
        var ogcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Ogcd).Key];
        var gcdHandler = frozen.ResolverHandlers[frozen.Resolvers.Single(static r => r.Lane == ResolverLane.Gcd).Key];

        var world = World(100);
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, ClosedPositionStatus, world.Player.ObjectId, 600_000, 1)]);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        ResolverResult EvalOgcd()
        {
            ResolverResult res = ResolverResult.NoDecision;
            Assert.True(publisher.TryPublish(frame =>
            {
                res = ogcdHandler(frame with { ExecutionWindow = OpenDancerWindow() with { GcdRemainingMs = 1_500 } }, new ResolverContext(1, default));
            }));
            return res;
        }

        // (a) 技巧舞步 buff 生效（18s），探戈尚有 3s CD，百花就绪 → 暂缓百花等待探戈先开。
        world.PutOnRecast(TechnicalStepId, 2_000);
        world.PutOnRecast(DevilmentId, DancerJobFacts.DevilmentRecastMs - 3_000);
        world.PutOnRecast(FlourishId, DancerJobFacts.FlourishRecastMs);
        world.SetStatuses([
            new StatusSnapshot(world.Player.ObjectId, ClosedPositionStatus, world.Player.ObjectId, 600_000, 1),
            new StatusSnapshot(world.Player.ObjectId, TechnicalFinishStatus, world.Player.ObjectId, 18_000, 1),
        ]);
        var waitDevilment = EvalOgcd();
        Assert.NotEqual("flourish", waitDevilment.Intent.ActionKey.Value);

        // (b) 探戈生效后 → 立即释放百花。
        world.Advance(100);
        world.PutOnRecast(DevilmentId, 2_000);
        world.PutOnRecast(FlourishId, DancerJobFacts.FlourishRecastMs);
        world.SetStatuses([
            new StatusSnapshot(world.Player.ObjectId, ClosedPositionStatus, world.Player.ObjectId, 600_000, 1),
            new StatusSnapshot(world.Player.ObjectId, TechnicalFinishStatus, world.Player.ObjectId, 17_000, 1),
            new StatusSnapshot(world.Player.ObjectId, DancerJobFacts.DevilmentStatus, world.Player.ObjectId, 18_000, 1),
        ]);
        var withDevilment = EvalOgcd();
        Assert.Equal(ResolverOutcome.Execute, withDevilment.Outcome);
        Assert.Equal("flourish", withDevilment.Intent.ActionKey.Value);

        // (c) 60s 奇数百花（距大舞 52s、距探戈 58s，无爆发 buff）→ 立即正常释放不误等。
        world.Advance(100);
        world.PutOnRecast(TechnicalStepId, DancerJobFacts.TechnicalStepRecastMs - 52_000);
        world.PutOnRecast(DevilmentId, DancerJobFacts.DevilmentRecastMs - 58_000);
        world.PutOnRecast(FlourishId, DancerJobFacts.FlourishRecastMs);
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, ClosedPositionStatus, world.Player.ObjectId, 600_000, 1)]);
        var oddMinute = EvalOgcd();
        Assert.Equal(ResolverOutcome.Execute, oddMinute.Outcome);
        Assert.Equal("flourish", oddMinute.Intent.ActionKey.Value);

        // (d) 89 级同步本爆发期（大舞/探戈生效、百花与小舞同时就绪）→ 不抢先跳小舞锁死百花 5s，留出穿插窗。
        var syncedWorld = World(89);
        syncedWorld.PutOnRecast(TechnicalStepId, 2_000);
        syncedWorld.PutOnRecast(DevilmentId, 2_000);
        syncedWorld.PutOnRecast(FlourishId, DancerJobFacts.FlourishRecastMs);
        syncedWorld.PutOnRecast(StandardStepId, DancerJobFacts.StandardStepRecastMs);
        syncedWorld.SetStatuses([
            new StatusSnapshot(syncedWorld.Player.ObjectId, ClosedPositionStatus, syncedWorld.Player.ObjectId, 600_000, 1),
            new StatusSnapshot(syncedWorld.Player.ObjectId, TechnicalFinishStatus, syncedWorld.Player.ObjectId, 17_000, 1),
            new StatusSnapshot(syncedWorld.Player.ObjectId, DancerJobFacts.DevilmentStatus, syncedWorld.Player.ObjectId, 18_000, 1),
        ]);
        var syncedPublisher = new CombatFramePublisher(syncedWorld, new TargetMemory());
        syncedPublisher.ConfigureActions([.. frozen.ActionCatalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        ResolverResult syncedGcd = ResolverResult.NoDecision;
        Assert.True(syncedPublisher.TryPublish(frame =>
        {
            syncedGcd = gcdHandler(frame with { ExecutionWindow = OpenDancerWindow() }, new ResolverContext(1, default));
        }));
        Assert.NotEqual("standard-step", syncedGcd.Intent.ActionKey.Value);
    }

    private static FrozenRotation LoadFrozenDancerRotation()
    {
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(PackageDirectory(), "DancerAI.dll"));
        var packageType = asm.GetTypes().Single(static t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private static ExecutionWindow OpenDancerWindow() => new(
        GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 0, GcdQueueOpenMs: 500,
        AnimationLockRemainingMs: 0, EstimatedLatencyMs: 0, SafetyMarginMs: 0,
        WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
        ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
        RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true,
        CanSubmitOgcd: true, SecondHalfOpen: false, ClosedForCycle: false);

    internal static string PackageDirectory() =>
        Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);

    internal static void InstallPackageInto(string acrRootDirectory)
    {
        var sourceRoot = PackageDirectory();
        var destination = Path.Combine(acrRootDirectory, PackageFolder);
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, source);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }
    }

    private static SimulatedCombatWorld World(byte level = 100, params PartyMemberSnapshot[] allies)
    {
        var pack = JobCatalog.For(JobId.Dancer)!;
        var world = new SimulatedCombatWorld();
        world.DeclareProcSeed(1);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Dancer, Level = 100, Role = JobRole.RangedDps });
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        world.DeclareRateModifiers([.. pack.World.RateModifiers]);
        world.SetGauge(pack.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        world.SetParty(allies);
        world.SetEntities([Self(), Hostile(Enemy, 3, dummy: true), .. allies.Select(PartyEntity)]);
        return world;
    }

    private static SimulatedCombatWorld SaberDanceWorld(byte esprit, int techRemainingMs)
    {
        var world = World();
        world.PutOnRecast(TechnicalStepId, DancerJobFacts.TechnicalStepRecastMs - techRemainingMs);
        world.PutOnRecast(StandardStepId, 15_000);
        world.PutOnRecast(FlourishId, 30_000);
        world.PutOnRecast(DevilmentId, 60_000);
        world.SetGauge(new(JobGaugeKind.Dancer, 1, null) { Dancer = new(esprit, 0, 0, false, 0) });
        return world;
    }

    private static ActionAttempt[] Run(SimulatedCombatWorld world, int duration, bool mitigate = false,
        bool burstEnabled = true, bool aoeEnabled = true, ICombatTimeline? timeline = null, bool potion = false,
        Action<IRotationUiSession>? configure = null) =>
        InRotation(world, mitigate, (host, combat, _) =>
        {
            if (configure is not null)
            {
                var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
                configure(ui);
                ui.PublishFrame();
            }
            combat.IsBurstEnabled = burstEnabled;
            combat.IsAoeEnabled = aoeEnabled;
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < duration; elapsed += 100)
            {
                world.Advance(100);
                if (world.Encounter.InCombat == true && (timeline is not null || world.Encounter.CombatElapsedMs is not null))
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts, attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        }, timeline, potion);

    private static T InRotation<T>(SimulatedCombatWorld world, bool mitigate,
        Func<MockDalamudHost, ICombatRoutineService, IRotationCallbackHost, T> run, ICombatTimeline? timeline = null, bool potion = false,
        Action<string>? prepareTimeline = null)
    {
        var pack = JobCatalog.For(JobId.Dancer)!;
        using var directory = new TemporaryDirectory();
        if (prepareTimeline is not null)
        {
            prepareTimeline(TimelinePackTestFixture.DutiesRoot(directory.Path));
            TimelinePackTestFixture.EnsureIndex(directory.Path);
        }
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            if (prepareTimeline is not null)
                overrides.AddSingleton(TimelinePackTestFixture.CreateLayout(directory.Path));
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
            if (timeline is not null)
            {
                for (var i = overrides.Count - 1; i >= 0; i--)
                {
                    if (overrides[i].ServiceType == typeof(ICombatTimeline))
                        overrides.RemoveAt(i);
                }
                overrides.AddSingleton(timeline);
            }
        });
        try
        {
            var manager = App.Resolve<RotationManager>();
            InstallPackageInto(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));
            var configuration = App.Resolve<Configuration>();
            configuration.TargetSelector.Enabled = false;
            configuration.CombatRoutine.AutoMitigation = mitigate;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            host.MockFramework.TriggerFrame();
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            configuration.CombatRoutine.AutoPotion = potion;
            ui.PublishFrame();
            host.MockFramework.TriggerFrame();
            return run(host, combat, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation).Rotation);
        }
        finally
        {
            core.Dispose();
        }
    }

    private static PartyMemberSnapshot Ally(ulong id, byte slot, JobId job, JobRole role) =>
        new(slot, id, job, 100, 100_000, 100_000, 10_000, 10_000, false)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(2 + slot, 0, 0), Role = role };

    private static SimEntity Self() => Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000);

    private static SimEntity Hostile(ulong id, float x, bool dummy = false) =>
        Entity(id, CombatEntityCategory.Hostile, new Vector3(x, 0, 0), 100_000, dummy);

    private static SimEntity UntargetableEnemy()
    {
        var enemy = Hostile(Enemy, 3, dummy: true);
        return enemy with { Snapshot = enemy.Snapshot with { IsTargetable = false } };
    }

    private static SimEntity PartyEntity(PartyMemberSnapshot member) =>
        Entity(member.ObjectId, CombatEntityCategory.PartyMember, member.PositionYalms!.Value, member.CurrentHp!.Value);

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp, bool dummy = false, bool inCombat = true) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, hp == 0, inCombat, hp, Math.Max(100_000, hp),
            10_000, 10_000, null, IsDummy: dummy), $"Actor {id}");

    private sealed class ProbeSink : Jobs.IJobProbeSink
    {
        public List<string> Rows { get; } = [];
        public void Append(string channel, string line) => Rows.Add(line);
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, false, false, false);
    }

    private sealed class StaticCombatTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }

    private sealed class TestCallbackContext : ICallbackContext
    {
        public long ExecutionEpoch => 0;
        public InvocationIdentity Invocation => default;
        public bool TryGetSetting(string key, out SettingValue value)
        {
            value = SettingValue.FromBool(true);
            return true;
        }
    }
}
