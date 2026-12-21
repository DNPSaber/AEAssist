using System.Numerics;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using MemActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过宿主加载绝枪战士职业定义与 ACR，验证循环、续剑优先级、资源防溢出、减伤、命令与拉怪行为。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class GunbreakerCombatRunTests
{
    private const ulong Enemy = 10;
    private const string PackageFolder = "GunbreakerAI";
    private const string RotationKey = "AEAssist.ACR.GunbreakerAI::ai.gnb";

    private const uint KeenEdgeId = 16137;
    private const uint NoMercyId = 16138;
    private const uint BrutalShellId = 16139;
    private const uint DemonSliceId = 16141;
    private const uint RoyalGuardId = 16142;
    private const uint LightningShotId = 16143;
    private const uint DangerZoneId = 16144;
    private const uint SolidBarrelId = 16145;
    private const uint GnashingFangId = 16146;
    private const uint SavageClawId = 16147;
    private const uint DemonSlaughterId = 16149;
    private const uint WickedTalonId = 16150;
    private const uint AuroraId = 16151;
    private const uint SuperbolideId = 16152;
    private const uint SonicBreakId = 16153;
    private const uint JugularRipId = 16156;
    private const uint AbdomenTearId = 16157;
    private const uint EyeGougeId = 16158;
    private const uint BowShockId = 16159;
    private const uint HeartOfLightId = 16160;
    private const uint HeartOfStoneId = 16161;
    private const uint BurstStrikeId = 16162;
    private const uint FatedCircleId = 16163;
    private const uint BloodfestId = 16164;
    private const uint BlastingZoneId = 16165;
    private const uint HeartOfCorundumId = 25758;
    private const uint HypervelocityId = 25759;
    private const uint DoubleDownId = 25760;
    private const uint FatedBrandId = 36936;
    private const uint ReignOfBeastsId = 36937;
    private const uint NobleBloodId = 36938;
    private const uint LionHeartId = 36939;
    private const uint ProvokeId = 7533;
    private const uint ReprisalId = 7535;
    private const uint ShirkId = 7537;
    private const uint InterjectId = 7538;
    private const uint RampartId = 7531;
    private const uint ArmsLengthId = 7548;
    private const uint CamouflageId = 16140;
    private const uint NebulaId = 16148;
    private const uint GreatNebulaId = 36935;

    private const uint NoMercyStatus = 1831;
    private const uint RoyalGuardStatus = 1833;
    private const uint AuroraStatus = 1835;
    private const uint SuperbolideStatus = 1836;
    private const uint ReadyToRipStatus = 1842;
    private const uint ReadyToTearStatus = 1843;
    private const uint ReadyToGougeStatus = 1844;
    private const uint HeartOfCorundumStatus = 2683;
    private const uint ClarityOfCorundumStatus = 2684;
    private const uint ReadyToBlastStatus = 2686;
    private const uint GreatNebulaStatus = 3838;
    private const uint ReadyToRazeStatus = 3839;
    private const uint ReadyToReignStatus = 3840;
    private const uint ReprisalStatus = 1193;

    [Fact]
    public void FactsHashMatchesComputedFacts()
    {
        var pack = JobCatalog.For(JobId.Gunbreaker)!;
        Assert.Equal(AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts.ComputeFactsHash(), pack.FactsHash);
        Assert.Matches("^[0-9a-f]{64}$", pack.FactsHash);
    }

    [Fact]
    public void GaugeModelExposesAmmoAndComboStepCustomFieldsAndClampsPayload()
    {
        var pack = JobCatalog.For(JobId.Gunbreaker)!;
        Assert.Equal("gunbreaker", pack.Id);
        Assert.Equal(JobId.Gunbreaker, pack.Job);
        Assert.Equal(JobGaugeKind.Gunbreaker, pack.GaugeKind);
        Assert.Equal((RoyalGuardId, RoyalGuardStatus), pack.Client.TankStance);
        Assert.Equal(["ammo", "ammoComboStep"], pack.Client.TimelineGaugeFields);

        var model = pack.World.CreateGaugeModel();
        Assert.Equal(2, model.CustomGaugeFields.Count);
        Assert.Equal(("ammo", (byte)0, 0, 6), (model.CustomGaugeFields[0].Name, model.CustomGaugeFields[0].Slot, model.CustomGaugeFields[0].MinValue, model.CustomGaugeFields[0].MaxValue));
        Assert.Equal(("ammoComboStep", (byte)1, 0, 5), (model.CustomGaugeFields[1].Name, model.CustomGaugeFields[1].Slot, model.CustomGaugeFields[1].MinValue, model.CustomGaugeFields[1].MaxValue));

        Assert.True(model.TryWriteCustomField(0, 3));
        Assert.True(model.TryWriteCustomField(1, 4));
        Assert.False(model.TryWriteCustomField(0, 7));
        Assert.False(model.TryWriteCustomField(1, 6));

        var clone = model.Clone();
        Assert.True(clone.TryWriteCustomField(0, 1));
        Assert.True(model.TryReadCustomField(0, out var origAmmo));
        Assert.Equal(3, origAmmo);

        model.SetPayload(new JobGaugePayload(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new GunbreakerGauge(9, 9) });
        Assert.True(model.TryReadCustomField(0, out var clampedAmmo));
        Assert.True(model.TryReadCustomField(1, out var clampedStep));
        Assert.Equal(6, clampedAmmo);
        Assert.Equal(5, clampedStep);
    }

    [Theory]
    [InlineData(5, new uint[] { KeenEdgeId, BrutalShellId, KeenEdgeId })]
    [InlineData(30, new uint[] { KeenEdgeId, BrutalShellId, SolidBarrelId })]
    [InlineData(60, new uint[] { KeenEdgeId, BrutalShellId, SolidBarrelId })]
    [InlineData(100, new uint[] { KeenEdgeId, BrutalShellId, SolidBarrelId })]
    public void LevelSyncChoosesAvailableComboAndNoMercyActions(byte level, uint[] expectedCombo)
    {
        var attempts = Run(World(level), level >= 100 ? 32_000 : 12_000);
        var baseGcds = attempts.Where(a => a.ActualId is KeenEdgeId or BrutalShellId or SolidBarrelId);
        Assert.Equal(expectedCombo, baseGcds.Take(expectedCombo.Length).Select(a => a.ActualId));
        Assert.Contains(attempts, a => a.ActualId == NoMercyId);
        if (level >= 80)
            Assert.Contains(attempts, a => a.ActualId == BlastingZoneId);
        else if (level >= 18)
            Assert.Contains(attempts, a => a.ActualId == DangerZoneId);
    }

    [Fact]
    public void BloodfestAddsTemporaryCapacityAtFullAmmo()
    {
        foreach (var level in new byte[] { 87, 88 })
        {
            var world = World(level);
            byte cap = level < 88 ? (byte)2 : (byte)3;
            world.SetGauge(new(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new(cap, 0) });
            var player = world.Player.ObjectId;
            world.SetStatuses([new(player, NoMercyStatus, player, 20_000, 1), new(player, 3886, player, 20_000, 1)]);
            world.PutOnRecast(GnashingFangId, 0);
            world.PutOnRecast(GnashingFangId, 0);
            world.PutOnRecast(NoMercyId, 0);
            var attempts = Run(world, 2200);
            Assert.Contains(attempts, a => a.ActualId == BloodfestId);
            Assert.True(world.TryReadCustomGaugeField(0, out var ammo));
            Assert.Equal(2 * cap, ammo);
            world.Advance(31_000);
            Assert.True(world.TryReadCustomGaugeField(0, out var expired));
            Assert.Equal(cap, expired);
        }
    }

    [Fact]
    public void BurstUsesNoMercyBloodfestDoubleDownGnashingFangSonicBreakAndReignWithAllContinuations()
    {
        var world = World();
        var attempts = Run(world, 28_000);
        var noMercy = Assert.Single(attempts, a => a.ActualId == NoMercyId);
        var afterBurst = attempts.Where(a => a.SubmittedAtMs >= noMercy.SubmittedAtMs).ToArray();

        Assert.Contains(afterBurst, a => a.ActualId == BloodfestId);
        Assert.Contains(afterBurst, a => a.ActualId == DoubleDownId);
        Assert.Contains(afterBurst, a => a.ActualId == SonicBreakId);
        Assert.Contains(afterBurst, a => a.ActualId == BowShockId);
        Assert.Contains(afterBurst, a => a.ActualId == BlastingZoneId);

        Assert.Contains(afterBurst, a => a.ActualId == GnashingFangId);
        Assert.Contains(afterBurst, a => a.ActualId == SavageClawId);
        Assert.Contains(afterBurst, a => a.ActualId == WickedTalonId);
        Assert.Contains(afterBurst, a => a.ActualId == JugularRipId);
        Assert.Contains(afterBurst, a => a.ActualId == AbdomenTearId);
        Assert.Contains(afterBurst, a => a.ActualId == EyeGougeId);

        Assert.Contains(afterBurst, a => a.ActualId == ReignOfBeastsId);
        Assert.Contains(afterBurst, a => a.ActualId == NobleBloodId);
        Assert.Contains(afterBurst, a => a.ActualId == LionHeartId);
    }

    [Fact]
    public void CartridgeSpenderWaitsUntilSolidBarrelWouldOvercap()
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new(3, 0) });
        world.PutOnRecast(NoMercyId, 0);
        world.PutOnRecast(BloodfestId, 0);
        world.PutOnRecast(DoubleDownId, 0);
        world.PutOnRecast(GnashingFangId, 0);
        world.PutOnRecast(GnashingFangId, 0);

        var gcds = Run(world, 6500).Where(a => a.ActionKind == ActionKind.Gcd).ToArray();
        Assert.Equal(new[] { KeenEdgeId, BrutalShellId, BurstStrikeId }, gcds.Take(3).Select(a => a.ActualId));
    }

    [Theory]
    [InlineData(25, DemonSliceId)]
    [InlineData(26, KeenEdgeId)]
    [InlineData(40, DemonSliceId)]
    [InlineData(93, DemonSliceId)]
    [InlineData(94, KeenEdgeId)]
    public void TwoTargetComboUsesSyncedLevelThresholds(byte level, uint firstGcd)
    {
        var attempts = Run(World(level, enemies: 2), 2_000);
        Assert.Equal(firstGcd, Assert.Single(attempts, a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Theory]
    [InlineData(69, 4, DemonSliceId)]
    [InlineData(70, 4, GnashingFangId)]
    [InlineData(72, 4, FatedCircleId)]
    [InlineData(93, 3, GnashingFangId)]
    [InlineData(94, 3, FatedCircleId)]
    [InlineData(100, 2, GnashingFangId)]
    [InlineData(100, 3, FatedCircleId)]
    public void NoMercyChoosesCartridgeActionByLevelAndPackSize(byte level, int enemies, uint expected)
    {
        var world = World(level, enemies);
        var player = world.Player.ObjectId;
        world.SetGauge(new(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new(1, 0) });
        world.SetStatuses([new(player, NoMercyStatus, player, 15_000, 1)]);
        if (level >= 76)
            world.PutOnRecast(BloodfestId, 0);
        var attempts = Run(world, 2_000);
        Assert.Equal(expected, Assert.Single(attempts, a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Fact]
    public void LargePackSkipsSonicBreakAndStillUsesAreaBurst()
    {
        var attempts = Run(World(enemies: 6), 23_000);
        Assert.Contains(attempts, a => a.ActualId == DoubleDownId);
        Assert.Contains(attempts, a => a.ActualId == LionHeartId);
        Assert.DoesNotContain(attempts, a => a.ActualId is SonicBreakId or GnashingFangId or BurstStrikeId);
    }

    [Fact]
    public void AreaRotationUsesDemonSliceSlaughterFatedCircleAndFatedBrand()
    {
        var world = World(enemies: 4);
        world.SetGauge(new(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new(3, 0) });
        world.PutOnRecast(NoMercyId, 0);
        world.PutOnRecast(BloodfestId, 0);
        world.PutOnRecast(DoubleDownId, 0);
        world.PutOnRecast(GnashingFangId, 0);
        world.PutOnRecast(GnashingFangId, 0);

        var self = world.Player.ObjectId;
        var attempts = Run(world, 9_000);
        Assert.Contains(attempts, a => a.ActualId == DemonSliceId && a.TargetObjectId == self);
        Assert.Contains(attempts, a => a.ActualId == DemonSlaughterId && a.TargetObjectId == self);
        Assert.Contains(attempts, a => a.ActualId == FatedCircleId && a.TargetObjectId == self);
        Assert.Contains(attempts, a => a.ActualId == FatedBrandId && a.TargetObjectId == self);
        Assert.DoesNotContain(attempts, a => a.ActualId is KeenEdgeId or BrutalShellId or SolidBarrelId or BurstStrikeId or HypervelocityId);
    }

    [Fact]
    public void DisablingFrameworkAoeKeepsGunbreakerOnSingleTargetInAPack()
    {
        var attempts = RunWithFrames(World(enemies: 4), 32_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });

        Assert.DoesNotContain(attempts, a => a.ActualId is DemonSliceId or DemonSlaughterId or FatedCircleId or FatedBrandId);
        Assert.Contains(attempts, a => a.ActualId == DoubleDownId);
        Assert.Contains(attempts, a => a.ActualId == BowShockId);
        Assert.Contains(attempts, a => a.ActualId == ReignOfBeastsId && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == SolidBarrelId && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == GnashingFangId && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == BlastingZoneId && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void DisablingFrameworkAoeStillExecutesDoubleDownAndBowShockOnSingleTarget()
    {
        var attempts = RunWithFrames(World(enemies: 1), 32_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });

        Assert.DoesNotContain(attempts, a => a.ActualId is DemonSliceId or DemonSlaughterId or FatedCircleId or FatedBrandId);
        Assert.Contains(attempts, a => a.ActualId == DoubleDownId);
        Assert.Contains(attempts, a => a.ActualId == BowShockId);
    }

    [Fact]
    public void AoeDisabledStillUsesNoMercyAtFiveYalms()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(4f, 0, 0), 100_000).Snapshot with
            {
                InCombat = true
            };
            var noMercy = catalog.Entries.Single(e => e.CanonicalId == NoMercyId);
            var frame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AoeDisabled = true,
                CurrentTarget = new(Enemy),
                ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId == noMercy.CanonicalId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false))
            };

            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(noMercy.Key, result.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void ContinuationOgcdsFireImmediatelyInNextWeaveSlot()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetStatuses([new(player, ReadyToBlastStatus, player, 10_000, 1)]);
        world.PutOnRecast(NoMercyId, 0);
        world.PutOnRecast(BloodfestId, 0);

        var attempts = Run(world, 3_500);
        var hyper = Assert.Single(attempts, a => a.ActualId == HypervelocityId);
        Assert.Equal(Enemy, hyper.TargetObjectId);
    }

    [Fact]
    public void WorldModelsBowShockTargetDotAndStrengthPotion()
    {
        var pack = JobCatalog.For(JobId.Gunbreaker)!;
        var world = World(enemies: 2);
        world.SetHitRates(new SimulatedHitRates(0, 1.5, 0, 1.25));
        var player = world.Player.ObjectId;
        var selfTarget = ResolvedActionTarget.ForObjectId(player);

        // 1. 音速破/弓形冲波（16159）为自身圆 AoE，DoT（1838）挂在范围内敌对目标而非玩家自身，并吃无情 1.20x 快照。
        Assert.True(world.TryUseAction(NoMercyId, MemActionKind.Action, selfTarget).Succeeded, world.LastFailureReason);
        world.Advance(700);
        var dotBefore = world.WeightedDotPotency;
        Assert.True(world.TryUseAction(BowShockId, MemActionKind.Action, selfTarget).Succeeded, world.LastFailureReason);
        world.Advance(3_500);
        Assert.False(world.TryGetStatus(AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts.BowShockDotStatus, (uint)player, out _));
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts.BowShockDotStatus, (uint)Enemy, out _));
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts.BowShockDotStatus, (uint)(Enemy + 1), out _));
        Assert.Equal(2 * 60f * 1.20f, world.WeightedDotPotency - dotBefore, precision: 2);

        // 2. 刚力宝药（49234）施加 30s 强化药（49）并提供 1.10x 增伤。
        world.Advance(17_000);
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.StrengthPotionItemId, potion.ActionId);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        Assert.True(world.TryUseAction(potion.ActionId, MemActionKind.Potion, selfTarget).Succeeded, world.LastFailureReason);
        world.Advance(1_600);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)player, out var medicatedMs));
        Assert.InRange(medicatedMs, 28_000, 30_000);

        var ratedBefore = world.TotalRatedPotency;
        Assert.True(world.TryUseAction(KeenEdgeId, MemActionKind.Action,
            ResolvedActionTarget.ForObjectId(Enemy)).Succeeded, world.LastFailureReason);
        world.Advance(2_500);
        Assert.Equal(300f * 1.10f, world.TotalRatedPotency - ratedBefore, precision: 2);
    }

    [Theory]
    [InlineData(true, true, 120_000, true)]
    [InlineData(true, true, 300_000, false)]
    [InlineData(false, true, 120_000, false)]
    [InlineData(true, false, 120_000, false)]
    public void PotionRequiresAnOptInConfiguredItemAndEvenMinuteBurst(bool enabled, bool configured, long elapsed, bool expected)
    {
        var pack = JobCatalog.For(JobId.Gunbreaker)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        var world = World();
        world.SetEncounter(world.Encounter with { CombatElapsedMs = elapsed });
        if (configured)
        {
            world.Declare(potion);
            world.SetPotionItemId(potion.ActionId);
        }

        TimelineSchedule? offWindowTimeline = enabled && configured && !expected
            ? new TimelineSchedule(
                lengthMs: 180_000,
                segments: [],
                dotBlacklist: [],
                targets: [],
                burstWindows: [new TimelineBurstWindow(120_000, 145_000, TimelineBurstMode.Allowed)])
            : null;

        var attempts = RunWithTimeline(world, offWindowTimeline, 8_000, null, ("potion", enabled));
        if (expected)
        {
            var used = Assert.Single(attempts, a => a.ActionKind == ActionKind.Potion);
            var noMercy = Assert.Single(attempts, a => a.ActualId == NoMercyId);
            Assert.Equal(potion.ActionId, used.ActualId);
            Assert.True(used.SubmittedAtMs > noMercy.SubmittedAtMs);
            Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medicatedMs));
            Assert.True(medicatedMs > 0);
        }
        else
        {
            Assert.DoesNotContain(attempts, a => a.ActionKind == ActionKind.Potion);
        }
    }

    [Fact]
    public void PotionEnforcesWeaveRoomAntiDoubleDrinkAndDowntimeGuards()
    {
        InRotation(World(), (_, loaded) =>
        {
            Assert.True(loaded.Ui.SetControl("potion", SettingValue.FromBool(true)));
            loaded.Ui.PublishFrame();
            var rotation = loaded.Rotation;
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;

            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                Encounter = default(EncounterSnapshot) with
                {
                    InCombat = true,
                    CombatElapsedMs = 122_000,
                    IsDutyStarted = true
                },
                Statuses = new[] { new StatusSnapshot(1, NoMercyStatus, 1, 15_000, 1) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.Kind == ActionKind.Potion
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };

            var weaveReady = baseFrame with
            {
                ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 1_600 }
            };
            var allowed = rotation.Resolve(weaveReady, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, allowed.Outcome);
            Assert.Equal(ActionKind.Potion, allowed.Intent.Kind);

            var shortWindow = baseFrame with
            {
                ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 700 }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(shortWindow, ogcdKey, 2).Outcome);

            var medicatedFrame = weaveReady with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(1, NoMercyStatus, 1, 15_000, 1),
                    new StatusSnapshot(1, SimulatedPotions.MedicatedStatusId, 1, 28_000, 1)
                }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(medicatedFrame, ogcdKey, 3).Outcome);

            var potionEntry = catalog.Entries.Single(e => e.Kind == ActionKind.Potion);
            var recentPotionFrame = weaveReady with
            {
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, potionEntry.Key, 49234, 1, 1, null, 500, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
                })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(recentPotionFrame, ogcdKey, 4).Outcome);

            var imminentDowntime = weaveReady with
            {
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 10_000 }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(imminentDowntime, ogcdKey, 5).Outcome);
            return true;
        });
    }

    [Fact]
    public void StandardizedCommandsAndSpecsAreRegisteredAndExecutable()
    {
        var expectedCommands = new[]
        {
            "ShirkOtherTank",
            "mit.party.reprisal",
            "mit.party.heart_of_light",
            "mit.self.rampart",
            "mit.self.nebula",
            "mit.self.camouflage",
            "mit.self.heart_of_corundum",
            "mit.self.aurora",
            "mit.self.superbolide",
            "mit.ally.heart_of_corundum",
            "mit.ally.aurora",
            "util.anti_kb",
            "util.interrupt"
        };

        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
        var assemblyPath = Path.Combine(packageDir, "GunbreakerAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var rotation = package.CreateRotation(info.RotationId);
        var pack = JobCatalog.For(JobId.Gunbreaker)!;
        var manifest = AcrCapabilityExporter.FromRotation(info, rotation, pack);
        var frozen = rotation.Freeze();

        foreach (var cmd in expectedCommands)
        {
            Assert.Contains(cmd, manifest.CommandNames);
            Assert.True(frozen.CommandHandlers.ContainsKey(cmd), $"Missing command handler for '{cmd}'.");
            var registered = Assert.Single(frozen.Commands, c => c.Name == cmd);
            Assert.NotNull(registered.Spec);
            Assert.False(string.IsNullOrWhiteSpace(registered.Spec!.Summary));
        }

        var frame = BuildCommandFrame(frozen.ActionCatalog);
        var ctx = new NamedCommandContext(0, default);

        Assert.Equal("reprisal", frozen.CommandHandlers["mit.party.reprisal"](frame, ctx).Intent.ActionKey.Value);
        Assert.Equal("heart-of-light", frozen.CommandHandlers["mit.party.heart_of_light"](frame, ctx).Intent.ActionKey.Value);
        Assert.Equal("rampart", frozen.CommandHandlers["mit.self.rampart"](frame, ctx).Intent.ActionKey.Value);
        Assert.Equal("nebula", frozen.CommandHandlers["mit.self.nebula"](frame, ctx).Intent.ActionKey.Value);
        Assert.Equal("camouflage", frozen.CommandHandlers["mit.self.camouflage"](frame, ctx).Intent.ActionKey.Value);
        Assert.Equal("heart-of-stone", frozen.CommandHandlers["mit.self.heart_of_corundum"](frame, ctx).Intent.ActionKey.Value);
        Assert.Equal("aurora", frozen.CommandHandlers["mit.self.aurora"](frame, ctx).Intent.ActionKey.Value);
        Assert.Equal("superbolide", frozen.CommandHandlers["mit.self.superbolide"](frame, ctx).Intent.ActionKey.Value);
        Assert.Equal("arms-length", frozen.CommandHandlers["util.anti_kb"](frame, ctx).Intent.ActionKey.Value);

        var allyCorundum = frozen.CommandHandlers["mit.ally.heart_of_corundum"](frame, ctx);
        Assert.Equal(NamedCommandOutcome.Execute, allyCorundum.Outcome);
        Assert.Equal("heart-of-stone", allyCorundum.Intent.ActionKey.Value);
        Assert.Equal(2ul, allyCorundum.Intent.Target.Value);

        var allyAurora = frozen.CommandHandlers["mit.ally.aurora"](frame, ctx);
        Assert.Equal(NamedCommandOutcome.Execute, allyAurora.Outcome);
        Assert.Equal("aurora", allyAurora.Intent.ActionKey.Value);
        Assert.Equal(2ul, allyAurora.Intent.Target.Value);
    }

    [Theory]
    [InlineData(3, false, "reprisal")]
    [InlineData(12, false, "heart-of-light")]
    [InlineData(3, true, null)]
    public void PartyMitigationRespectsRangeAndExistingCoverage(float distance, bool covered, string? expected)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 7535 or 16160);
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Gunbreaker, IsDead = false, ObjectId = 1, Level = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                Entities = new[] { Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 100_000).Snapshot },
                Statuses = covered ? new[] { new StatusSnapshot(Enemy, ReprisalStatus, 11, 5000, 1) } : Array.Empty<StatusSnapshot>(),
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId, IsUnlocked = true, IsUsable = true
                }).ToArray()
            };

            var action = rotation.ResolveMitigation(frame, new MitigationRequest(Enemy, 1000, 2500), 1);
            Assert.Equal(expected, action?.ActionKey.Value);
            if (action is { } selected)
                Assert.Equal(ActionTarget.Self, selected.Target);
            return true;
        });
    }

    [Theory]
    [InlineData(true, true, 0u, 0, "heart-of-stone")]
    [InlineData(false, true, 0u, 0, "rampart")]
    [InlineData(false, false, 0u, 0, "nebula")]
    [InlineData(true, true, 1191u, 3_000, null)]
    [InlineData(true, true, 1191u, 500, "heart-of-stone")]
    public void TankBusterDefensePrefersShortCooldownAndRespectsExistingCoverage(
        bool corundumReady, bool rampartReady, uint statusId, long statusRemaining, string? expected)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 16161 or 7531 or 16148);
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with { JobId = JobId.Gunbreaker, IsDead = false, ObjectId = 1, Level = 100, HitboxRadiusYalms = 0.5f },
                Statuses = statusId == 0 ? Array.Empty<StatusSnapshot>() : new[] { new StatusSnapshot(1, statusId, 1, statusRemaining, 1) },
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId switch { 16161 => HeartOfCorundumId, 16148 => 36935u, _ => entry.CanonicalId },
                    IsUnlocked = true,
                    IsUsable = entry.CanonicalId switch { 16161 => corundumReady, 7531 => rampartReady, _ => true }
                }).ToArray()
            };

            var action = rotation.ResolveTankBusterMitigation(frame, new MitigationRequest(Enemy, 1000, 2_500), 1);
            Assert.Equal(expected, action?.ActionKey.Value);
            if (action is { } selected)
                Assert.Equal(ActionTarget.Self, selected.Target);
            return true;
        });
    }

    [Theory]
    [InlineData(5, 0L, true)]
    [InlineData(29, 1_000L, true)]
    [InlineData(5, 4_000L, false)]
    [InlineData(32, 0L, false)]
    public void AllyTankBusterProtectsMarkedMemberWithHeartOfCorundum(float distance, long clarityMs, bool expected)
    {
        var ally = PartyAlly(2, 20, 100, distance);
        InRotation(World(), (_, loaded) =>
        {
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Gunbreaker, IsDead = false, ObjectId = 1, Level = 100,
                    PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                Party = new[] { ally },
                Statuses = clarityMs > 0 ? new[] { new StatusSnapshot(ally.ObjectId, ClarityOfCorundumStatus, 21, clarityMs, 1) } : [],
                ActionStates = new[]
                {
                    default(ActionStateSnapshot) with
                    {
                        ActionKey = new("heart-of-stone"),
                        Availability = Availability.Available,
                        IsUnlocked = true,
                        IsUsable = false,
                        IsOffCooldown = true,
                        ResolvedId = HeartOfCorundumId
                    }
                }
            };
            var request = new MitigationRequest(Enemy, 1000, 2_500) { TargetObjectId = ally.ObjectId };
            var action = loaded.Rotation.ResolveTankBusterMitigation(frame, request, 1);
            if (expected)
                Assert.Equal(new MitigationAction(new("heart-of-stone"), ActionTarget.ForObjectId(ally.ObjectId)), action);
            else
                Assert.Null(action);
            return true;
        });
    }

    [Fact]
    public void EarlyBossTankBusterPreparesLongCooldownThenStacksHeartOfCorundum()
    {
        const uint rampartStatus = 1191;
        const uint greatNebulaId = 36935;
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 16161 or 7531 or 16148).ToArray();
            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true,
                IsDummy = false
            };

            ActionStateSnapshot[] BuildStates(bool rampartReady, bool corundumReady) =>
                entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key,
                    Availability = Availability.Available,
                    CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId switch { 16161 => HeartOfCorundumId, 16148 => greatNebulaId, _ => entry.CanonicalId },
                    IsUnlocked = true,
                    IsUsable = entry.CanonicalId switch { 7531 => rampartReady, 16161 => corundumReady, _ => true }
                }).ToArray();

            CombatFrame BuildFrame(long sampledAtMs, bool rampartReady, bool corundumReady, StatusSnapshot[] statuses) =>
                default(CombatFrame) with
                {
                    Header = new(sampledAtMs, 1, 1),
                    Encounter = default(EncounterSnapshot) with { IsHighEndDuty = true },
                    Player = default(PlayerSnapshot) with
                    {
                        JobId = JobId.Gunbreaker, IsDead = false, ObjectId = 1, Level = 100, CurrentHp = 100_000, MaxHp = 100_000, HitboxRadiusYalms = 0.5f
                    },
                    Entities = new[] { boss },
                    Statuses = statuses,
                    ActionStates = BuildStates(rampartReady, corundumReady)
                };

            var request = new MitigationRequest(Enemy, 1000, 4_500);

            // remaining = 4_000ms > 2_400ms：先开启铁壁并标记 IsPreparation；若铁壁不可用则顺延大星云。
            var openRampart = rotation.ResolveTankBusterMitigation(BuildFrame(500, rampartReady: true, corundumReady: true, []), request, 1);
            Assert.Equal("rampart", openRampart?.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, openRampart?.Target);
            Assert.True(openRampart?.IsPreparation);

            var openNebula = rotation.ResolveTankBusterMitigation(BuildFrame(500, rampartReady: false, corundumReady: true, []), request, 1);
            Assert.Equal("nebula", openNebula?.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, openNebula?.Target);
            Assert.True(openNebula?.IsPreparation);

            // remaining = 3_000ms > 2_400ms 且已有铁壁覆盖：暂不提前交短减。
            var wait = rotation.ResolveTankBusterMitigation(
                BuildFrame(1_500, rampartReady: false, corundumReady: true, [new StatusSnapshot(1, rampartStatus, 1, 15_000, 1)]),
                request, 1);
            Assert.Null(wait);

            // remaining = 2_000ms <= 2_400ms：在长减覆盖下叠加刚玉之心。
            var stackShort = rotation.ResolveTankBusterMitigation(
                BuildFrame(2_500, rampartReady: false, corundumReady: true, [new StatusSnapshot(1, rampartStatus, 1, 14_000, 1)]),
                request, 1);
            Assert.Equal("heart-of-stone", stackShort?.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, stackShort?.Target);
            Assert.False(stackShort?.IsPreparation);
            return true;
        });
    }

    [Fact]
    public void PersonalMitigationHoldsCorundumForIncomingBossCastYetPreservesEmergencyThresholds()
    {
        const uint camouflageId = 16140;
        const uint rampartId = 7531;
        const uint nebulaId = 16148;
        const uint greatNebulaId = 36935;
        const uint auroraStatus = 1835;
        const uint superbolideStatus = 1836;

        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a =>
                a.CanonicalId is SuperbolideId or AuroraId or HeartOfStoneId or camouflageId or rampartId or nebulaId).ToArray();

            CombatFrame BuildFrame(uint hpPercent, long castRemainingMs, bool auroraReady, StatusSnapshot[] statuses) =>
                default(CombatFrame) with
                {
                    Header = new(500, 1, 1),
                    AutoMitigationEnabled = true,
                    Encounter = default(EncounterSnapshot) with { InCombat = true },
                    Player = default(PlayerSnapshot) with
                    {
                        JobId = JobId.Gunbreaker,
                        IsDead = false,
                        ObjectId = 1,
                        Level = 100,
                        CurrentHp = hpPercent * 1_000,
                        MaxHp = 100_000,
                        PositionYalms = Vector3.Zero,
                        HitboxRadiusYalms = 0.5f
                    },
                    Entities = new[]
                    {
                        Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
                        {
                            IsBoss = true,
                            IsDummy = false,
                            InCombat = true,
                            IsCasting = true,
                            IsCastInterruptible = false,
                            CastActionId = 9999,
                            CastRemainingMs = castRemainingMs,
                            CastTargetObjectId = 1
                        }
                    },
                    Statuses = statuses,
                    ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                    {
                        ActionKey = entry.Key,
                        Availability = Availability.Available,
                        CanonicalId = entry.CanonicalId,
                        ResolvedId = entry.CanonicalId switch
                        {
                            HeartOfStoneId => HeartOfCorundumId,
                            nebulaId => greatNebulaId,
                            _ => entry.CanonicalId
                        },
                        IsUnlocked = true,
                        IsUsable = entry.CanonicalId != AuroraId || auroraReady
                    }).ToArray()
                };

            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            // hp = 60% 且 Boss 4_000ms 定向死刑读条中：暂留刚玉之心与长减。
            var held = rotation.Resolve(BuildFrame(60, 4_000, auroraReady: false, []), ogcdKey, 1);
            Assert.Equal(ResolverOutcome.NoDecision, held.Outcome);

            // 关闭自动无敌：极危血量先交极光，不自动交超火流星。
            Assert.True(loaded.Ui.SetControl("auto-invuln", SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var withoutAutoInvuln = rotation.Resolve(BuildFrame(10, 4_000, auroraReady: true, []), ogcdKey, 1);
            Assert.NotEqual("superbolide", withoutAutoInvuln.Intent.ActionKey.Value);

            // 默认开启：普通极危血量恢复超火流星兜底。
            Assert.True(loaded.Ui.SetControl("auto-invuln", SettingValue.FromBool(true)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;

            // hp = 10% 极危血量：即使存在 4_000ms Boss 死刑读条，仍依次触发超火流星、极光、刚玉之心。
            var superbolide = rotation.Resolve(BuildFrame(10, 4_000, auroraReady: true, []), ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, superbolide.Outcome);
            Assert.Equal("superbolide", superbolide.Intent.ActionKey.Value);

            var aurora = rotation.Resolve(
                BuildFrame(10, 4_000, auroraReady: true, [new StatusSnapshot(1, superbolideStatus, 1, 8_000, 1)]),
                ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, aurora.Outcome);
            Assert.Equal("aurora", aurora.Intent.ActionKey.Value);

            var corundum = rotation.Resolve(
                BuildFrame(10, 4_000, auroraReady: true,
                    [new StatusSnapshot(1, superbolideStatus, 1, 8_000, 1), new StatusSnapshot(1, auroraStatus, 1, 15_000, 1)]),
                ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, corundum.Outcome);
            Assert.Equal("heart-of-stone", corundum.Intent.ActionKey.Value);

            // 机制把血压到恰好 1：自动无敌被暂缓，但仍然可以使用极光等非无敌自保。
            var oneHpBase = BuildFrame(10, 4_000, auroraReady: true, []);
            var oneHpFrame = oneHpBase with
            {
                Player = oneHpBase.Player with { CurrentHp = 1, MaxHp = 100_000 }
            };
            var oneHp = rotation.Resolve(oneHpFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, oneHp.Outcome);
            Assert.Equal("aurora", oneHp.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void HighSeverityRaidwideStacksReprisalAndHeartOfLight()
    {
        const uint heartOfLightStatus = 1839;
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is ReprisalId or HeartOfLightId).ToArray();

            CombatFrame BuildFrame(bool reprisalReady, StatusSnapshot[] statuses) =>
                default(CombatFrame) with
                {
                    Header = new(500, 1, 1),
                    Player = default(PlayerSnapshot) with
                    {
                        JobId = JobId.Gunbreaker, IsDead = false, ObjectId = 1, Level = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                    },
                    Entities = new[] { Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000).Snapshot },
                    Statuses = statuses,
                    ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                    {
                        ActionKey = entry.Key,
                        Availability = Availability.Available,
                        CanonicalId = entry.CanonicalId,
                        ResolvedId = entry.CanonicalId,
                        IsUnlocked = true,
                        IsUsable = entry.CanonicalId != ReprisalId || reprisalReady
                    }).ToArray()
                };

            var request = new MitigationRequest(Enemy, 1000, 2_500) { Severity = TimelineEventSeverity.High };

            var reprisal = rotation.ResolveMitigation(BuildFrame(reprisalReady: true, []), request, 1);
            Assert.Equal("reprisal", reprisal?.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, reprisal?.Target);
            Assert.True(reprisal?.IsPreparation);

            var heartOfLight = rotation.ResolveMitigation(
                BuildFrame(reprisalReady: false, [new StatusSnapshot(Enemy, ReprisalStatus, 1, 10_000, 1)]),
                request, 1);
            Assert.Equal("heart-of-light", heartOfLight?.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, heartOfLight?.Target);
            Assert.False(heartOfLight?.IsPreparation);

            var bothCovered = rotation.ResolveMitigation(
                BuildFrame(reprisalReady: false,
                    [new StatusSnapshot(Enemy, ReprisalStatus, 1, 10_000, 1), new StatusSnapshot(1, heartOfLightStatus, 1, 10_000, 1)]),
                request, 1);
            Assert.Null(bothCovered);
            return true;
        });
    }

    [Fact]
    public void HostMitigationControlsSelfDefenseAndRoyalGuardRemainsIndependent()
    {
        var world = World(hp: 10);
        var defaults = Run(world, 5000);
        Assert.DoesNotContain(defaults, a => a.ActualId is SuperbolideId or RoyalGuardId or AuroraId or HeartOfCorundumId);

        var stanceOnly = RunWithFrames(World(hp: 10), 5000, (_, _) =>
            App.Resolve<Configuration>().CombatRoutine.AutoTankStance = true);
        Assert.Single(stanceOnly, a => a.ActualId == RoyalGuardId && a.TargetObjectId == world.Player.ObjectId);
        Assert.DoesNotContain(stanceOnly, a => a.ActualId is SuperbolideId or AuroraId or HeartOfCorundumId);

        var enabled = RunWithFrames(World(hp: 10), 5000, (_, elapsed) =>
        {
            if (elapsed == 100)
            {
                var settings = App.Resolve<Configuration>().CombatRoutine;
                settings.AutoMitigation = true;
                settings.DisableAutoMitigationInHighEndDuty = false;
            }
        }, ("auto-invuln", true));
        Assert.Single(enabled, a => a.ActualId == SuperbolideId && a.TargetObjectId == world.Player.ObjectId);
        Assert.Contains(enabled, a => a.ActualId == AuroraId);
        Assert.Contains(enabled, a => a.ActualId == HeartOfCorundumId);
        Assert.DoesNotContain(enabled, a => a.ActualId == RoyalGuardId);

        // 自动减伤开启但无敌开关关闭：仍交极光/刚玉之心，但不交超火流星。
        var withoutAutoInvuln = RunWithFrames(World(hp: 10), 5000, (_, elapsed) =>
        {
            if (elapsed == 100)
            {
                var settings = App.Resolve<Configuration>().CombatRoutine;
                settings.AutoMitigation = true;
                settings.DisableAutoMitigationInHighEndDuty = false;
            }
        }, ("auto-invuln", false));
        Assert.DoesNotContain(withoutAutoInvuln, a => a.ActualId == SuperbolideId);
        Assert.Contains(withoutAutoInvuln, a => a.ActualId == AuroraId);

        // 无敌开关开启，但血量被机制压到恰好 1：不自动交超火流星。
        var oneHpWithAutoInvuln = RunWithFrames(World(hp: 1), 5000, (_, elapsed) =>
        {
            if (elapsed == 100)
            {
                var settings = App.Resolve<Configuration>().CombatRoutine;
                settings.AutoMitigation = true;
                settings.DisableAutoMitigationInHighEndDuty = false;
            }
        }, ("auto-invuln", true));
        Assert.DoesNotContain(oneHpWithAutoInvuln, a => a.ActualId == SuperbolideId);
        Assert.Contains(oneHpWithAutoInvuln, a => a.ActualId == AuroraId);
    }

    [Theory]
    [InlineData(100, 12f, LightningShotId)]
    [InlineData(100, 4f, DemonSliceId)]
    [InlineData(5, 2f, KeenEdgeId)]
    public void AutoPullUsesAvailableWeaponSkillAtSelectedTrashMob(byte level, float distance, uint expected)
    {
        var world = AutoPullWorld(level, distance);
        Assert.Empty(Run(world, 1000));
        var attempt = Assert.Single(Run(world, 1000, ("auto-pull", true)));
        Assert.Equal(expected, attempt.ActualId);
        Assert.Equal(expected == DemonSliceId ? world.Player.ObjectId : Enemy, attempt.TargetObjectId);
    }

    [Fact]
    public void GunbreakerOverlayPanesExposeControlsAlongsideFrameworkTogglesAndHotkeys()
    {
        var result = InRotation(World(), (_, loaded) =>
        {
            var controlsPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Controls);
            var hotkeysPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Hotkeys);

            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.high_end");
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.dungeon");
            Assert.True(loaded.Ui.SetControl("auto-invuln", SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
            Assert.False(loaded.Ui.ContractSettings["auto-invuln"].Bool);
            Assert.True(loaded.Ui.ApplyPreset("preset.high_end"));
            loaded.Ui.PublishFrame();
            Assert.False(loaded.Ui.ContractSettings["auto-pull"].Bool);
            Assert.True(loaded.Ui.ContractSettings["auto-invuln"].Bool);
            Assert.False(loaded.Ui.ContractSettings["dungeon-save-burst"].Bool);

            Assert.True(loaded.Ui.SetControl("auto-invuln", SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
            Assert.False(loaded.Ui.ContractSettings["auto-invuln"].Bool);
            Assert.True(loaded.Ui.ApplyPreset("preset.dungeon"));
            loaded.Ui.PublishFrame();
            Assert.True(loaded.Ui.ContractSettings["auto-pull"].Bool);
            Assert.True(loaded.Ui.ContractSettings["dungeon-save-burst"].Bool);
            Assert.True(loaded.Ui.ContractSettings["auto-invuln"].Bool);
            Assert.False(loaded.Ui.ContractSettings["potion"].Bool);

            return (controlsPane.ItemKeys.ToArray(), hotkeysPane.ItemKeys.ToArray());
        });

        Assert.Contains("auto-pull", result.Item1);
        Assert.Contains("countdown-pull", result.Item1);
        Assert.Contains("potion", result.Item1);
        Assert.DoesNotContain("auto-interrupt", result.Item1);
        Assert.Contains("dungeon-save-burst", result.Item1);
        Assert.Contains("auto-invuln", result.Item1);
        Assert.Contains("host.combat.auto-mitigation", result.Item1);
        Assert.Contains("host.combat.burst", result.Item1);
        Assert.Contains("host.combat.aoe", result.Item1);
        Assert.Contains("host.combat.auto-interrupt", result.Item1);
        Assert.Equal(6, result.Item2.Length);
        Assert.Contains("shirk-other-tank", result.Item2);
        Assert.Contains("mit.party.reprisal", result.Item2);
        Assert.Contains("mit.party.heart_of_light", result.Item2);
        Assert.Contains("mit.self.rampart", result.Item2);
        Assert.Contains("util.anti_kb", result.Item2);
        Assert.Contains("mit.self.superbolide", result.Item2);
    }

    [Fact]
    public void UtilInterruptCommandWeavesInterjectAndHostControlsAutoInterrupt()
    {
        InRotation(World(), (combat, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var castingEnemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
            {
                InCombat = true,
                IsCasting = true,
                IsCastInterruptible = true,
                CastActionId = 1000,
                CastRemainingMs = 2_000
            };

            var frame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [castingEnemy]) with
            {
                CurrentTarget = new(Enemy)
            };

            Assert.NotEqual("interject", rotation.Resolve(frame, ogcdKey, 1).Intent.ActionKey.Value);

            var cmdOk = rotation.InvokeNamedCommand(frame, "util.interrupt", 1);
            Assert.Equal(NamedCommandOutcome.Execute, cmdOk.Outcome);
            Assert.Equal("interject", cmdOk.Intent.ActionKey.Value);

            var nonInterruptible = frame with
            {
                Entities = new[] { frame.Entities.Span[0], castingEnemy with { IsCastInterruptible = false } }
            };
            Assert.Equal(NamedCommandOutcome.Rejected, rotation.InvokeNamedCommand(nonInterruptible, "util.interrupt", 1).Outcome);
            return true;
        });
    }

    [Theory]
    [InlineData(false, false, true, false)]
    [InlineData(false, false, false, true)]
    [InlineData(true, false, true, true)]
    [InlineData(false, true, true, true)]
    public void DungeonDyingPackHoldsNoMercyAndBloodfestWhileBossShootsNormally(
        bool inBossBattle, bool targetIsBoss, bool dungeonSaveBurst, bool expectsBurst)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var lowEnemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 15).Snapshot with
            {
                InCombat = true,
                IsBoss = targetIsBoss,
                IsDummy = false
            };

            var frame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, isDungeon: true, inBossBattle: inBossBattle, enemies: [lowEnemy]) with
            {
                CurrentTarget = new(Enemy)
            };
            Assert.True(loaded.Ui.SetControl("dungeon-save-burst", SettingValue.FromBool(dungeonSaveBurst)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;

            var noMercyResult = rotation.Resolve(frame, ogcdKey, 1);
            if (expectsBurst)
            {
                Assert.Equal(ResolverOutcome.Execute, noMercyResult.Outcome);
                Assert.Equal("no-mercy", noMercyResult.Intent.ActionKey.Value);
            }
            else
            {
                Assert.Equal(ResolverOutcome.NoDecision, noMercyResult.Outcome);
            }

            // 无情已在身上时，残血小怪仍应保留血壤；开关关闭或 Boss 战则正常释放血壤。
            var bloodfestFrame = frame with
            {
                Statuses = new[] { new StatusSnapshot(1, NoMercyStatus, 1, 12_000, 1) },
                ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId == BloodfestId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 0L, false))
            };
            var bloodfestResult = rotation.Resolve(bloodfestFrame, ogcdKey, 1);
            if (expectsBurst)
            {
                Assert.Equal(ResolverOutcome.Execute, bloodfestResult.Outcome);
                Assert.Equal("bloodfest", bloodfestResult.Intent.ActionKey.Value);
            }
            else
            {
                Assert.Equal(ResolverOutcome.NoDecision, bloodfestResult.Outcome);
            }

            return true;
        });
    }

    [Fact]
    public void TrashMitigationWaitsForSettledMotionAndRotatesExclusively()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            EntitySnapshot[] pack =
            [
                Trash(10, 2f, victim: 1).Snapshot with { CurrentHp = 80, MaxHp = 100 },
                Trash(11, 2.5f, victim: 1).Snapshot with { CurrentHp = 80, MaxHp = 100 },
                Trash(12, 3f, victim: 1).Snapshot with { CurrentHp = 80, MaxHp = 100 },
                Trash(13, 3.5f, victim: 1).Snapshot with { CurrentHp = 80, MaxHp = 100 },
            ];

            var baseFrame = BuildFrame(catalog, hp: 90, mp: 10_000, inCombat: true, isDungeon: true, enemies: pack) with
            {
                AutoMitigationEnabled = true,
                CurrentTarget = new(10),
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is NebulaId or RampartId or ArmsLengthId or CamouflageId or ReprisalId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };

            Assert.True(rotation.OnEnter().Succeeded);

            // 1. 移动途中与刚停下不足 1000ms 时暂缓小怪减伤。
            var movingFrame = baseFrame with
            {
                Header = new(500, 1, 1),
                Player = baseFrame.Player with { IsMoving = true }
            };
            rotation.OnUpdate(movingFrame, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(movingFrame, ogcdKey, 1).Outcome);

            var justStopped = baseFrame with
            {
                Header = new(1_000, 1, 1),
                Player = baseFrame.Player with { IsMoving = false }
            };
            rotation.OnUpdate(justStopped, 2);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(justStopped, ogcdKey, 2).Outcome);

            // 2. 停稳达到 1000ms 后按 Nebula → Rampart → ArmsLength → Camouflage → Reprisal 互斥轮转。
            var settled = baseFrame with
            {
                Header = new(2_000, 1, 1),
                Player = baseFrame.Player with { IsMoving = false }
            };
            rotation.OnUpdate(settled, 3);

            var first = rotation.Resolve(settled, ogcdKey, 3);
            Assert.Equal(ResolverOutcome.Execute, first.Outcome);
            Assert.Equal("nebula", first.Intent.ActionKey.Value);

            // 已有大星云或超火流星生效时互斥锁阻断叠加。
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(settled with
            {
                Statuses = new[] { new StatusSnapshot(1, GreatNebulaStatus, 1, 10_000, 1) }
            }, ogcdKey, 3).Outcome);

            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(settled with
            {
                Statuses = new[] { new StatusSnapshot(1, SuperbolideStatus, 1, 8_000, 1) }
            }, ogcdKey, 3).Outcome);

            var second = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is RampartId or ArmsLengthId or CamouflageId or ReprisalId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("rampart", second.Intent.ActionKey.Value);

            var third = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is ArmsLengthId or CamouflageId or ReprisalId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("arms-length", third.Intent.ActionKey.Value);

            var fourth = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is CamouflageId or ReprisalId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("camouflage", fourth.Intent.ActionKey.Value);

            var fifth = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == ReprisalId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("reprisal", fifth.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void AllyEmergencyPreventsCorundumAndAuroraDoubleSpendInSameWindow()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var ally = PartyAlly(2, 20, 35, 5f);
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;

            var baseFrame = BuildFrame(catalog, hp: 90, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                Header = new(5_000, 1, 1),
                AutoMitigationEnabled = true,
                CurrentTarget = new(Enemy),
                Party = new[] { ally },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is HeartOfStoneId or AuroraId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };

            // 1. 刚玉与极光同时就绪时优先交刚玉之心。
            var first = rotation.Resolve(baseFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, first.Outcome);
            Assert.Equal("heart-of-stone", first.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(ally.ObjectId), first.Intent.Target);

            // 2. 同窗 1500ms 内（即使刚玉进冷却且尚未看到状态）禁止对同一队友立刻追交极光。
            var auroraOnlyStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId == AuroraId ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 20_000L, false));
            var recentCorundum = default(ExecutionHistoryEntry) with
            {
                Sequence = 1,
                ActorObjectId = 1,
                TargetObjectId = ally.ObjectId,
                ActionKey = new("heart-of-stone"),
                OccurredAtMs = 4_200,
                State = ExecutionHistoryState.Confirmed
            };
            var blockedByHistory = baseFrame with
            {
                ActionStates = auroraOnlyStates,
                ExecutionHistory = new(new[] { recentCorundum })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(blockedByHistory, ogcdKey, 1).Outcome);

            // 3. 刚玉/澄澈状态仍在队友身上时，即便超出 1500ms 仍不叠交极光。
            var blockedByStatus = baseFrame with
            {
                Header = new(7_000, 1, 1),
                ActionStates = auroraOnlyStates,
                Statuses = new[] { new StatusSnapshot(ally.ObjectId, HeartOfCorundumStatus, 1, 5_000, 1) }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(blockedByStatus, ogcdKey, 1).Outcome);

            // 4. 刚玉结束且超过 1500ms 后若队友依然残血，下一轮补极光。
            var nextRoundAurora = baseFrame with
            {
                Header = new(7_000, 1, 1),
                ActionStates = auroraOnlyStates,
                ExecutionHistory = new(new[] { recentCorundum })
            };
            var followUp = rotation.Resolve(nextRoundAurora, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, followUp.Outcome);
            Assert.Equal("aurora", followUp.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(ally.ObjectId), followUp.Intent.Target);

            // 5. 队友已有极光覆盖时，常规急救援护不重复再交刚玉；但若为 Boss 死刑点名仍正常保搭档。
            var withAurora = baseFrame with
            {
                Header = new(7_500, 1, 1),
                Statuses = new[] { new StatusSnapshot(ally.ObjectId, AuroraStatus, 1, 14_000, 1) }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(withAurora, ogcdKey, 1).Outcome);

            var busterWithAurora = rotation.ResolveTankBusterMitigation(
                withAurora,
                new MitigationRequest(Enemy, 7_500, 10_000) { TargetObjectId = ally.ObjectId },
                1);
            Assert.Equal(new MitigationAction(new("heart-of-stone"), ActionTarget.ForObjectId(ally.ObjectId)), busterWithAurora);
            return true;
        });
    }

    [Theory]
    [InlineData(ExecutionHistoryState.Cancelled)]
    [InlineData(ExecutionHistoryState.Rejected)]
    [InlineData(ExecutionHistoryState.TimedOut)]
    public void AllyEmergencyAllowsImmediateAuroraRetryAfterTerminalHistoryState(ExecutionHistoryState terminalState)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var ally = PartyAlly(2, 20, 35, 5f);
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var auroraOnlyStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId == AuroraId ? ((byte)1, (byte)2, 0L, true) : ((byte)1, (byte)1, 20_000L, false));

            var baseFrame = BuildFrame(catalog, hp: 90, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                Header = new(5_000, 1, 1),
                AutoMitigationEnabled = true,
                CurrentTarget = new(Enemy),
                Party = new[] { ally },
                ActionStates = auroraOnlyStates
            };

            var submittedAurora = default(ExecutionHistoryEntry) with
            {
                Sequence = 1,
                ActorObjectId = 1,
                TargetObjectId = ally.ObjectId,
                ActionKey = new("aurora"),
                ActualId = AuroraId,
                OccurredAtMs = 4_200,
                State = ExecutionHistoryState.Submitted
            };
            var pendingFrame = baseFrame with
            {
                ExecutionHistory = new(new[] { submittedAurora })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(pendingFrame, ogcdKey, 1).Outcome);

            var terminatedAurora = submittedAurora with
            {
                Sequence = 2,
                OccurredAtMs = 4_300,
                State = terminalState
            };
            var retryFrame = baseFrame with
            {
                ExecutionHistory = new(new[] { submittedAurora, terminatedAurora })
            };
            var retry = rotation.Resolve(retryFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, retry.Outcome);
            Assert.Equal("aurora", retry.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(ally.ObjectId), retry.Intent.Target);
            return true;
        });
    }

    [Fact]
    public void NativeUnreachableMeleeFallsBackToRangedInsteadOfDeadlocking()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy)
            };

            var spyFrame = new ReachabilityFrame(baseFrame, (action, targetId) =>
            {
                if (targetId != Enemy)
                    return null;
                return action.Value == "lightning-shot" ? true : false;
            });

            var gcd = rotation.Resolve(spyFrame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
            Assert.Equal("lightning-shot", gcd.Intent.ActionKey.Value);

            // oGCD 窗口中若近战不可达，应跳过危险领域等近战限定能力技。
            var ogcdSpy = new ReachabilityFrame(baseFrame with
            {
                Statuses = new[] { new StatusSnapshot(1, NoMercyStatus, 1, 10_000, 1) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == DangerZoneId ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, (action, _) => action.Value is "keen-edge" or "danger-zone" ? false : null);

            var ogcd = rotation.Resolve(ogcdSpy, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.NoDecision, ogcd.Outcome);
            return true;
        });
    }

    [Fact]
    public void PendingBurstContinuationWeaveReserveAndSuperbolideGuardsWorkAsExpected()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                JobGauge = new(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new(3, 0) }
            };
            Assert.True(loaded.Ui.SetControl("auto-invuln", SettingValue.FromBool(true)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;

            // 1. 无情待落地期间：阻止 GCD 晶壤消费/连击，并阻断血壤/弓形冲波/危险领域抢跑。
            var recentNoMercy = default(ExecutionHistoryEntry) with
            {
                Sequence = 1,
                ActorObjectId = 1,
                TargetObjectId = 1,
                ActionKey = AEAssist4.Jobs.Gunbreaker.GunbreakerActions.NoMercy.Key,
                ActualId = NoMercyId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var pendingNoMercyStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId is NoMercyId or DoubleDownId or GnashingFangId
                    ? ((byte)1, (byte)1, 30_000L, false)
                    : ((byte)1, (byte)1, 0L, true));
            var pendingNoMercyFrame = baseFrame with
            {
                Player = baseFrame.Player with { Combo = new ComboSnapshot(BrutalShellId, 20_000) },
                ActionStates = pendingNoMercyStates,
                ExecutionHistory = new ExecutionHistory(new[] { recentNoMercy })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(pendingNoMercyFrame, gcdKey, 1).Outcome);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(pendingNoMercyFrame, ogcdKey, 1).Outcome);

            // 2. 血壤待落地期间：阻止提前打晶壤消费/连击，且不重交血壤。
            var recentBloodfest = default(ExecutionHistoryEntry) with
            {
                Sequence = 2,
                ActorObjectId = 1,
                TargetObjectId = Enemy,
                ActionKey = AEAssist4.Jobs.Gunbreaker.GunbreakerActions.Bloodfest.Key,
                ActualId = BloodfestId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var pendingBloodfestFrame = baseFrame with
            {
                Player = baseFrame.Player with { Combo = new ComboSnapshot(BrutalShellId, 20_000) },
                Statuses = new[] { new StatusSnapshot(1, NoMercyStatus, 1, 20_000, 1) },
                ActionStates = pendingNoMercyStates,
                ExecutionHistory = new ExecutionHistory(new[] { recentBloodfest })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(pendingBloodfestFrame, gcdKey, 1).Outcome);

            var bloodfestOnlyStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId == BloodfestId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false));
            Assert.Equal(ResolverOutcome.NoDecision,
                rotation.Resolve(pendingBloodfestFrame with { ActionStates = bloodfestOnlyStates }, ogcdKey, 1).Outcome);

            // 3. 续剑单插保留：仅剩 1 个插槽且爆发击刚提交尚未收到 ReadyToBlast 时，挂起非紧急 oGCD，但紧急超火流星照常放行；状态落地后立刻接超高速。
            var recentBurstStrike = default(ExecutionHistoryEntry) with
            {
                Sequence = 3,
                ActorObjectId = 1,
                TargetObjectId = Enemy,
                ActionKey = AEAssist4.Jobs.Gunbreaker.GunbreakerActions.BurstStrike.Key,
                ActualId = BurstStrikeId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var singleWeaveReserveFrame = baseFrame with
            {
                ExecutionWindow = baseFrame.ExecutionWindow with
                {
                    CanSubmitGcd = false,
                    RemainingWeaveCapacity = 1
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is DangerZoneId or HeartOfStoneId or HypervelocityId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false)),
                ExecutionHistory = new ExecutionHistory(new[] { recentBurstStrike })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(singleWeaveReserveFrame, ogcdKey, 1).Outcome);

            var emergencySuperbolideFrame = singleWeaveReserveFrame with
            {
                AutoMitigationEnabled = true,
                Player = singleWeaveReserveFrame.Player with { CurrentHp = 10 },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is SuperbolideId or DangerZoneId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };
            var emergencyResult = rotation.Resolve(emergencySuperbolideFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, emergencyResult.Outcome);
            Assert.Equal(AEAssist4.Jobs.Gunbreaker.GunbreakerActions.Superbolide.Key, emergencyResult.Intent.ActionKey);

            var continuationReadyFrame = singleWeaveReserveFrame with
            {
                Statuses = new[] { new StatusSnapshot(1, ReadyToBlastStatus, 1, 10_000, 1) }
            };
            var continuationResult = rotation.Resolve(continuationReadyFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, continuationResult.Outcome);
            Assert.Equal(AEAssist4.Jobs.Gunbreaker.GunbreakerActions.Hypervelocity.Key, continuationResult.Intent.ActionKey);

            // 4. 超火流星提交防抖：状态落地前阻断重交与长减伤叠加。
            var recentSuperbolide = default(ExecutionHistoryEntry) with
            {
                Sequence = 4,
                ActorObjectId = 1,
                TargetObjectId = 1,
                ActionKey = AEAssist4.Jobs.Gunbreaker.GunbreakerActions.Superbolide.Key,
                ActualId = SuperbolideId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var pendingSuperbolideFrame = BuildFrame(catalog, hp: 10, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AutoMitigationEnabled = true,
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is SuperbolideId or CamouflageId or RampartId or NebulaId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false)),
                ExecutionHistory = new ExecutionHistory(new[] { recentSuperbolide })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(pendingSuperbolideFrame, ogcdKey, 1).Outcome);
            return true;
        });
    }

    [Fact]
    public void OpenerHoldsBlastingZoneForNoMercyAndPreventsBloodfestWeaveTheft()
    {
        var pack = JobCatalog.For(JobId.Gunbreaker)!;
        var potionSpec = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        var world = World();
        world.Declare(potionSpec);
        world.SetPotionItemId(potionSpec.ActionId);

        InRotation(world, (_, loaded) =>
        {
            Assert.True(loaded.Ui.SetControl("potion", SettingValue.FromBool(true)));
            loaded.Ui.PublishFrame();
            var rotation = loaded.Rotation;
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true,
                IsDummy = false,
                InCombat = true
            };
            var bard = new PartyMemberSnapshot(2, 1003, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = JobRole.RangedDps
            };

            var baseFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [boss]) with
            {
                CurrentTarget = new(Enemy),
                Party = new[] { bard },
                Encounter = default(EncounterSnapshot) with
                {
                    InCombat = true,
                    CombatElapsedMs = 700,
                    IsDutyStarted = true,
                    IsHighEndDuty = true
                },
                ExecutionWindow = default(ExecutionWindow) with
                {
                    GcdDurationMs = 2_500,
                    GcdRemainingMs = 1_900,
                    RemainingWeaveCapacity = 2,
                    CanSubmitGcd = false,
                    OgcdQueueOpen = true,
                    CanSubmitOgcd = true
                }
            };

            // 1. 起手第 1 GCD 后（Ammo=0 且存在团辅队友）：先交血壤开启 60s 冷却，并扣住爆破领域等待无情。
            var gcd1States = BuildActionStates(catalog, entry =>
                entry.CanonicalId is NoMercyId or BloodfestId or DangerZoneId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false));
            var gcd1Result = rotation.Resolve(baseFrame with { ActionStates = gcd1States }, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, gcd1Result.Outcome);
            Assert.Equal("bloodfest", gcd1Result.Intent.ActionKey.Value);

            var holdDangerZoneStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId is NoMercyId or DangerZoneId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false));
            Assert.Equal(ResolverOutcome.NoDecision,
                rotation.Resolve(baseFrame with { ActionStates = holdDangerZoneStates }, ogcdKey, 2).Outcome);

            // 2. 起手第 2 GCD 且爆发药就绪时：无情按 Asap 抢入前半插以在同一 GCD 内双插爆发药。
            var gcd2PotionStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId == NoMercyId || entry.Kind == ActionKind.Potion
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false));
            var gcd2Frame = baseFrame with
            {
                Encounter = baseFrame.Encounter with { CombatElapsedMs = 3_200 },
                JobGauge = new(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new(3, 0) },
                ActionStates = gcd2PotionStates
            };
            var noMercyAsap = rotation.Resolve(gcd2Frame, ogcdKey, 3);
            Assert.Equal(ResolverOutcome.Execute, noMercyAsap.Outcome);
            Assert.Equal("no-mercy", noMercyAsap.Intent.ActionKey.Value);
            Assert.Equal(WeaveTiming.Asap, noMercyAsap.Intent.Weave);

            // 3. 非起手期仅剩 1 个插槽且无情将在下个 GCD 前转好时：禁止血壤抢占最后一插导致无情漂移。
            var weaveReserveStates = BuildActionStates(catalog, entry => entry.CanonicalId switch
            {
                BloodfestId => ((byte)1, (byte)1, 0L, true),
                NoMercyId => ((byte)1, (byte)1, 300L, false),
                _ => ((byte)1, (byte)1, 30_000L, false)
            });
            var weaveReserveFrame = baseFrame with
            {
                Encounter = baseFrame.Encounter with { CombatElapsedMs = 183_800 },
                JobGauge = new(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new(2, 0) },
                ExecutionWindow = baseFrame.ExecutionWindow with { GcdRemainingMs = 1_300, RemainingWeaveCapacity = 1 },
                ActionStates = weaveReserveStates
            };
            Assert.Equal(ResolverOutcome.NoDecision,
                rotation.Resolve(weaveReserveFrame, ogcdKey, 4).Outcome);
            return true;
        });
    }

    [Fact]
    public void NoMercyAndShortDowntimePrioritizeAreaReignAndSkipShortSonicBreak()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            EntitySnapshot[] threeEnemies =
            [
                Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, -1f), 100_000).Snapshot,
                Entity(Enemy + 1, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0f), 100_000).Snapshot,
                Entity(Enemy + 2, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 1f), 100_000).Snapshot,
            ];

            // 1. 三目标无情窗内：狮心三连期望威力高于单体音速破。
            var areaBurstFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: threeEnemies) with
            {
                CurrentTarget = new(Enemy),
                Statuses = new[]
                {
                    new StatusSnapshot(1, NoMercyStatus, 1, 15_000, 1),
                    new StatusSnapshot(1, AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts.ReadyToBreakStatus, 1, 20_000, 1),
                    new StatusSnapshot(1, ReadyToReignStatus, 1, 20_000, 1)
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is SonicBreakId or ReignOfBeastsId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };
            var areaResult = rotation.Resolve(areaBurstFrame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, areaResult.Outcome);
            Assert.Equal("reign-of-beasts", areaResult.Intent.ActionKey.Value);

            // 2. 即将停手（<= 6s）且持有晶壤时：倾泻爆发击而非只剩 1-2 跳的音速破。
            var shortDowntimeFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [threeEnemies[0]]) with
            {
                CurrentTarget = new(Enemy),
                JobGauge = new(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new(1, 0) },
                Statuses = new[]
                {
                    new StatusSnapshot(1, AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts.ReadyToBreakStatus, 1, 20_000, 1)
                },
                WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 4_000 },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is SonicBreakId or BurstStrikeId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };
            var dumpResult = rotation.Resolve(shortDowntimeFrame, gcdKey, 2);
            Assert.Equal(ResolverOutcome.Execute, dumpResult.Outcome);
            Assert.Equal("burst-strike", dumpResult.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void EndFightNoMercyBlastingZonePriorityLv60ThreeTargetCartridgeAndDotBlacklistWork()
    {
        var timeline = new TimelineSchedule(lengthMs: 20_000, segments: [], dotBlacklist: [new TimelineDotBlacklistEntry((uint)Enemy)], targets: [], burstWindows: []);
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy1 = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var enemy2 = Entity(Enemy + 1, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 1f), 100_000).Snapshot;

            // 1. 终战剩余 5s（> 1s）仍开启免费 +20% 无情（不再在 <= 8s 被误拦截）。
            var endNmFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy1]) with
            {
                CurrentTarget = new(Enemy),
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 15_000, IsDutyStarted = true },
                JobGauge = new(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new(2, 0) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == NoMercyId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };
            var nmRes = rotation.Resolve(endNmFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, nmRes.Outcome);
            Assert.Equal("no-mercy", nmRes.Intent.ActionKey.Value);

            // 2. 单体无情内 30s 爆破领域（800p）优先于 60s 弓形冲波（450p）；2 目标切回弓形冲波（900p）。
            var stOgcdFrame = endNmFrame with
            {
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 5_000, IsDutyStarted = true },
                Statuses = new[] { new StatusSnapshot(1, AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts.NoMercyStatus, 1, 18_000, 1) },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is DangerZoneId or BowShockId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };
            Assert.Equal("danger-zone", rotation.Resolve(stOgcdFrame, ogcdKey, 2).Intent.ActionKey.Value);

            var twoTargetOgcdFrame = stOgcdFrame with { Entities = new[] { stOgcdFrame.Entities.Span[0], enemy1, enemy2 } };
            Assert.Equal("bow-shock", rotation.Resolve(twoTargetOgcdFrame, ogcdKey, 3).Intent.ActionKey.Value);

            // 3. DoT 黑名单目标跳过音速破，改打狮心连/爆发击。
            var dotBlacklistedFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy1]) with
            {
                CurrentTarget = new(Enemy),
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 2_000, IsDutyStarted = true },
                JobGauge = new(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new(1, 0) },
                Statuses = new[]
                {
                    new StatusSnapshot(1, AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts.NoMercyStatus, 1, 18_000, 1),
                    new StatusSnapshot(1, AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts.ReadyToBreakStatus, 1, 20_000, 1)
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is SonicBreakId or BurstStrikeId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };
            Assert.Equal("burst-strike", rotation.Resolve(dotBlacklistedFrame, gcdKey, 4).Intent.ActionKey.Value);

            // 4. 起手第 1 GCD 血壤赋予心有灵狮但尚未开无情时，不应提前误判为自身爆发期从而放行无情抢跑团辅。
            var bard = new PartyMemberSnapshot(2, 1002, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = JobRole.RangedDps,
                PositionYalms = new Vector3(2, 0, 0),
                IsTargetable = true
            };
            var openerAfterBloodfestFrame = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy1]) with
            {
                CurrentTarget = new(Enemy),
                Party = new[] { bard },
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 1_500, IsDutyStarted = true, IsHighEndDuty = true },
                JobGauge = new(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new(3, 0) },
                Statuses = new[]
                {
                    new StatusSnapshot(1, AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts.BloodfestCapStatus, 1, 29_000, 1),
                    new StatusSnapshot(1, AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts.ReadyToReignStatus, 1, 29_000, 1)
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == NoMercyId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(openerAfterBloodfestFrame, ogcdKey, 5).Outcome);
            return true;
        }, timeline: timeline);
    }

    private static CombatFrame BuildFrame(
        ActionCatalog catalog,
        uint hp,
        uint mp,
        bool inCombat,
        bool isDungeon = false,
        bool inBossBattle = false,
        EntitySnapshot[]? enemies = null)
    {
        var player = new PlayerSnapshot(
            1, JobId.Gunbreaker, 100, Vector3.Zero, 0f, hp, 100, mp, 10_000,
            IsMoving: false, IsDead: false, InCombat: inCombat)
        {
            Role = JobRole.Tank,
            HitboxRadiusYalms = 0.5f
        };
        var playerEntity = Entity(1, CombatEntityCategory.Friendly, Vector3.Zero, hp).Snapshot;
        var allEntities = enemies is { Length: > 0 }
            ? new[] { playerEntity }.Concat(enemies).ToArray()
            : [playerEntity];

        return default(CombatFrame) with
        {
            Header = new(1_000, 1, 1),
            Encounter = default(EncounterSnapshot) with
            {
                InCombat = inCombat,
                CombatElapsedMs = inCombat ? 15_000 : null,
                IsDungeon = isDungeon,
                InBossBattle = inBossBattle,
                IsDutyStarted = true
            },
            Player = player,
            Entities = allEntities,
            ActionStates = BuildActionStates(catalog, _ => ((byte)1, (byte)1, 0L, true)),
            ExecutionWindow = default(ExecutionWindow) with
            {
                GcdDurationMs = 2_500,
                RemainingWeaveCapacity = 2,
                CanSubmitGcd = true,
                OgcdQueueOpen = true,
                CanSubmitOgcd = true
            }
        };
    }

    private static ActionStateSnapshot[] BuildActionStates(
        ActionCatalog catalog,
        Func<ActionCatalogEntry, (byte Charges, byte MaxCharges, long CooldownRemainingMs, bool Usable)> stateSelector)
    {
        var states = new ActionStateSnapshot[catalog.Entries.Count];
        for (var i = 0; i < catalog.Entries.Count; i++)
        {
            var entry = catalog.Entries[i];
            var (charges, maxCharges, cdRemaining, usable) = stateSelector(entry);
            var resolved = entry.CanonicalId switch
            {
                DangerZoneId => BlastingZoneId,
                HeartOfStoneId => HeartOfCorundumId,
                NebulaId => GreatNebulaId,
                _ => entry.CanonicalId
            };
            states[i] = default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key,
                Availability = Availability.Available,
                CanonicalId = entry.CanonicalId,
                ResolvedId = resolved,
                IsUnlocked = true,
                IsUsable = usable,
                IsOffCooldown = cdRemaining == 0,
                IsResourceSufficient = true,
                CooldownDurationMs = 30_000,
                CooldownRemainingMs = cdRemaining,
                CurrentCharges = charges,
                MaximumCharges = maxCharges,
                NextChargeRemainingMs = cdRemaining,
                CastTimeMs = 0,
                AnimationLockMs = 600,
                RangeYalms = 3,
                TargetCompatibility = entry.TargetCompatibility
            };
        }

        return states;
    }

    private sealed class ReachabilityFrame(CombatFrame inner, Func<ActionCatalogKey, ulong, bool?> reachability) : ICombatFrame
    {
        public CombatFrameHeader Header => inner.Header;
        public PlayerSnapshot Player => inner.Player;
        public CurrentTargetSnapshot CurrentTarget => inner.CurrentTarget;
        public ReadOnlyMemory<PartyMemberSnapshot> Party => inner.Party;
        public ReadOnlyMemory<EntitySnapshot> Entities => inner.Entities;
        public ReadOnlyMemory<StatusSnapshot> Statuses => inner.Statuses;
        public JobGaugePayload? JobGauge => inner.JobGauge;
        public ReadOnlyMemory<ActionStateSnapshot> ActionStates => inner.ActionStates;
        public bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId) => reachability(action, targetObjectId);
        public EncounterSnapshot Encounter => inner.Encounter;
        public ExecutionWindow ExecutionWindow => inner.ExecutionWindow;
        public CombatEventBatch Events => inner.Events;
        public ExecutionHistory ExecutionHistory => inner.ExecutionHistory;
        public PriorityRequestHistory PriorityRequestHistory => inner.PriorityRequestHistory;
        public TargetMemorySnapshot TargetMemory => inner.TargetMemory;
        public ActionStateIndex ActionIndex => inner.ActionIndex;
        public StatusIndex StatusIndex => inner.StatusIndex;
        public EntityIndex EntityIndex => inner.EntityIndex;
        public EnemyListSnapshot EnemyList => inner.EnemyList;
        public ReadOnlyMemory<BlockedTarget> BlockedTargets => inner.BlockedTargets;
        public AoeTargetingDecision AoeTargeting => inner.AoeTargeting;
        public bool AutoMitigationEnabled => inner.AutoMitigationEnabled;
        public bool BurstDisabled => inner.BurstDisabled;
        public bool AoeDisabled => inner.AoeDisabled;
        public bool IsProactiveAttack => ((ICombatFrame)inner).IsProactiveAttack;
        public WorldHints WorldHints => inner.WorldHints;
    }

    private static PartyMemberSnapshot PartyAlly(byte slot, ulong id, uint hp, float distance) =>
        new(slot, id, JobId.WhiteMage, 100, hp, 100, 10_000, 10_000, hp == 0)
        {
            Role = JobRole.Healer, PositionYalms = new Vector3(distance, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };

    private static CombatFrame BuildCommandFrame(ActionCatalog catalog)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.Gunbreaker, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: 7)
        {
            HitboxRadiusYalms = 0.5f
        };
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, 1, JobId.Gunbreaker, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f, IsTargetable = true
        });
        harness.Party.Add(new PartyMemberSnapshot(2, 2, JobId.Warrior, 100, 70_000, 100_000, 10_000, 10_000, false)
        {
            Role = JobRole.Tank, PositionYalms = new Vector3(2, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        });
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        return captured;
    }

    private static SimulatedCombatWorld World(byte level = 100, int enemies = 1, float distance = 2.5f, uint hp = 100)
    {
        var pack = JobCatalog.For(JobId.Gunbreaker)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Gunbreaker, Level = 100, Role = JobRole.Tank, CurrentHp = hp });
        world.SetEncounter(world.Encounter with { IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        var hostiles = Enumerable.Range(0, enemies).Select(index =>
            Entity(Enemy + (ulong)index, CombatEntityCategory.Hostile, new Vector3(distance, 0, index - 1), 100_000));
        world.SetEntities([Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, hp), .. hostiles]);
        return world;
    }

    private static SimulatedCombatWorld AutoPullWorld(byte level = 100, float distance = 12f)
    {
        var world = World(level);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, IsDutyStarted = true, IsDungeon = true });
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Trash(Enemy, distance)
        ]);
        world.SetEnemyList([]);
        world.SetStatuses([new(world.Player.ObjectId, RoyalGuardStatus, world.Player.ObjectId, 30_000, 1)]);
        return world;
    }

    private static SimEntity Trash(ulong id, float distance, ulong? victim = null, bool boss = false)
    {
        var enemy = Entity(id, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 100_000);
        return enemy with
        {
            Snapshot = enemy.Snapshot with { IsBoss = boss, IsDummy = false, InCombat = victim.HasValue, CurrentTargetObjectId = victim }
        };
    }

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, false, true, hp, Math.Max(100, hp),
            10_000, 10_000, null, IsDummy: id == Enemy), $"Actor {id}");

    private static ActionAttempt[] Run(SimulatedCombatWorld world, int duration, params (string Key, bool Enabled)[] toggles) =>
        RunWithTimeline(world, null, duration, null, toggles);

    private static ActionAttempt[] RunWithFrames(SimulatedCombatWorld world, int duration,
        Action<SimulatedCombatWorld, int>? beforeFrame, params (string Key, bool Enabled)[] toggles) =>
        RunWithTimeline(world, null, duration, beforeFrame, toggles);

    private static ActionAttempt[] RunWithTimeline(SimulatedCombatWorld world, TimelineSchedule? timeline, int duration,
        Action<SimulatedCombatWorld, int>? beforeFrame, params (string Key, bool Enabled)[] toggles) =>
        InRotation(world, (host, loaded) =>
        {
            var ui = loaded.Ui;
            foreach (var (key, enabled) in toggles)
                Assert.True(ui.SetControl(key, SettingValue.FromBool(enabled)));
            ui.PublishFrame();
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < duration; elapsed += 100)
            {
                world.Advance(100);
                beforeFrame?.Invoke(world, elapsed + 100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts,
                attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        }, timeline);

    private static T InRotation<T>(SimulatedCombatWorld world, Func<MockDalamudHost, LoadedRotation, T> run,
        TimelineSchedule? timeline = null)
    {
        var pack = JobCatalog.For(JobId.Gunbreaker)!;
        using var directory = new TemporaryDirectory();
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
            if (timeline is not null)
            {
                for (var i = overrides.Count - 1; i >= 0; i--)
                {
                    if (overrides[i].ServiceType == typeof(ICombatTimeline))
                        overrides.RemoveAt(i);
                }
                overrides.AddSingleton<ICombatTimeline>(new StaticTimeline(timeline));
            }
        });

        try
        {
            var manager = App.Resolve<RotationManager>();
            InstallBuiltPackage(manager.AcrRootDirectory, PackageFolder);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));
            App.Resolve<Configuration>().TargetSelector.Enabled = false;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            host.MockFramework.TriggerFrame();
            return run(host, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation));
        }
        finally
        {
            core.Dispose();
        }
    }

    internal static void InstallBuiltPackage(string acrRootDirectory, string folder)
    {
        var sourceRoot = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        var destination = Path.Combine(acrRootDirectory, folder);
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, source);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, true);
        }
    }

    private sealed class StaticTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }

    /// <summary>离线环境热键空输入。</summary>
    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, Control: false, Shift: false, Alt: false);
    }
}
