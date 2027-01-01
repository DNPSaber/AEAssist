using System.Numerics;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulation.Melee;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using MemActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过宿主动态加载蝰蛇剑士职业定义与 ACR，验证连击、双刃、祖灵降临、飞蛇之尾、命令与减伤。</summary>
[Collection("CoreLogger Dalamud sink")]
public sealed class ViperCombatRunTests
{
    private const ulong Enemy = 10;
    private const string PackageFolder = "ViperAI";
    private const string RotationKey = "AEAssist.ACR.ViperAI::ai.vpr";

    private const uint SteelFangsId = 34606;
    private const uint ReavingFangsId = 34607;
    private const uint HuntersStingId = 34608;
    private const uint SwiftskinsStingId = 34609;
    private const uint FlankstingStrikeId = 34610;
    private const uint FlanksbaneFangId = 34611;
    private const uint HindstingStrikeId = 34612;
    private const uint HindsbaneFangId = 34613;
    private const uint SteelMawId = 34614;
    private const uint ReavingMawId = 34615;
    private const uint HuntersBiteId = 34616;
    private const uint SwiftskinsBiteId = 34617;
    private const uint JaggedMawId = 34618;
    private const uint BloodiedMawId = 34619;
    private const uint VicewinderId = 34620;
    private const uint HuntersCoilId = 34621;
    private const uint SwiftskinsCoilId = 34622;
    private const uint VicepitId = 34623;
    private const uint HuntersDenId = 34624;
    private const uint SwiftskinsDenId = 34625;
    private const uint ReawakenId = 34626;
    private const uint FirstGenerationId = 34627;
    private const uint SecondGenerationId = 34628;
    private const uint ThirdGenerationId = 34629;
    private const uint FourthGenerationId = 34630;
    private const uint OuroborosId = 34631;
    private const uint WrithingSnapId = 34632;
    private const uint UncoiledFuryId = 34633;
    private const uint DeathRattleId = 34634;
    private const uint LastLashId = 34635;
    private const uint TwinfangBiteId = 34636;
    private const uint TwinbloodBiteId = 34637;
    private const uint TwinfangThreshId = 34638;
    private const uint TwinbloodThreshId = 34639;
    private const uint FirstLegacyId = 34640;
    private const uint SecondLegacyId = 34641;
    private const uint ThirdLegacyId = 34642;
    private const uint FourthLegacyId = 34643;
    private const uint UncoiledTwinfangId = 34644;
    private const uint UncoiledTwinbloodId = 34645;
    private const uint SerpentsIreId = 34647;
    private const uint TrueNorthId = 7546;
    private const uint ArmsLengthId = 7548;
    private const uint FeintId = 7549;

    internal const uint HuntersInstinctStatus = 3668;
    internal const uint SwiftscaledStatus = 3669;
    private const uint ReawakenedStatus = 3670;
    private const uint ReadyToReawakenStatus = 3671;
    private const uint FeintStatus = 1195;

    internal static void InstallViperPackage(string acrRootDirectory)
    {
        var sourceRoot = Path.Combine(
            RepositoryRoots.OutputRoot(),
            "Output",
            RepositoryRoots.Configuration,
            "ACR",
            PackageFolder);
        if (!File.Exists(Path.Combine(sourceRoot, "ViperAI.dll")))
            throw new FileNotFoundException("The built package 'ViperAI' was not found.", Path.Combine(sourceRoot, "ViperAI.dll"));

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

    [Fact]
    public void JobDefinitionMetadataTimelineFieldsAndFactsHashMatch()
    {
        var pack = JobCatalog.For(JobId.Viper)!;
        Assert.Equal("viper", pack.Id);
        Assert.Equal(JobId.Viper, pack.Job);
        Assert.Equal(JobGaugeKind.Viper, pack.GaugeKind);

        Assert.Equal(AEAssist4.Jobs.Viper.ViperJobFacts.ComputeFactsHash(), pack.FactsHash);

        var payload = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
        {
            Viper = new ViperGauge(2, 60, 4, ViperDreadCombo.HuntersCoil, ViperSerpentCombo.SecondLegacy)
        };
        Assert.True(pack.Client.TryReadTimelineField(in payload, "rattlingCoil", out var coil));
        Assert.True(pack.Client.TryReadTimelineField(in payload, "serpentOffering", out var offering));
        Assert.True(pack.Client.TryReadTimelineField(in payload, "anguineTribute", out var tribute));
        Assert.True(pack.Client.TryReadTimelineField(in payload, "dreadCombo", out var dread));
        Assert.True(pack.Client.TryReadTimelineField(in payload, "serpentCombo", out var serpent));
        Assert.Equal((2L, 60L, 4L, 2L, 4L), (coil, offering, tribute, dread, serpent));
    }

    [Fact]
    public void VenomStatusIdsBloodbathComboVenomDurationAndPotionAreModeled()
    {
        var pack = JobCatalog.For(JobId.Viper)!;
        Assert.Equal(3658u, AEAssist4.Jobs.Viper.ViperJobFacts.SwiftskinsVenomStatus);
        Assert.Equal(3659u, AEAssist4.Jobs.Viper.ViperJobFacts.FellhuntersVenomStatus);

        var world = World(100);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var enemy = ResolvedActionTarget.ForObjectId(Enemy);

        // Bloodbath (7542) applies status 84 for 20s.
        Assert.True(world.TryUseAction(7542, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(400);
        Assert.True(world.TryGetStatus(84, (uint)world.Player.ObjectId, out var bloodbathRemaining));
        Assert.InRange(bloodbathRemaining, 19_000, 20_000);

        // Single combo finisher grants 60s venom buff.
        world.Advance(2_500);
        Assert.True(world.TryUseAction(SteelFangsId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(2_500);
        Assert.True(world.TryUseAction(HuntersStingId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(2_500);
        Assert.True(world.TryUseAction(FlankstingStrikeId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Viper.ViperJobFacts.HindstungVenomStatus, (uint)world.Player.ObjectId, out var singleVenomMs));
        Assert.InRange(singleVenomMs, 59_000, 60_000);

        // AoE combo finisher grants 60s venom buff.
        world.Advance(2_500);
        Assert.True(world.TryUseAction(SteelMawId, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(2_500);
        Assert.True(world.TryUseAction(HuntersBiteId, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(2_500);
        Assert.True(world.TryUseAction(JaggedMawId, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Viper.ViperJobFacts.GrimskinsVenomStatus, (uint)world.Player.ObjectId, out var aoeVenomMs));
        Assert.InRange(aoeVenomMs, 59_000, 60_000);

        // Potion (Dexterity) + MedicatedModifier.
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.Dexterity.ActionId, potion.ActionId);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        world.Advance(2_500);
        Assert.True(world.TryUseAction(potion.ActionId, MemActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(1_500);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medRemaining));
        Assert.InRange(medRemaining, 28_000, 30_000);
    }

    [Theory]
    [InlineData(5, new uint[] { SteelFangsId, HuntersStingId, SteelFangsId })]
    [InlineData(20, new uint[] { SteelFangsId, SwiftskinsStingId, ReavingFangsId, HuntersStingId })]
    [InlineData(30, new uint[] { SteelFangsId, SwiftskinsStingId, HindstingStrikeId })]
    public void LevelSyncChoosesAvailableComboActions(byte level, uint[] expectedPrefix)
    {
        var attempts = Run(World(level), 10_000);
        var gcds = attempts.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId).ToArray();
        Assert.True(gcds.Length >= expectedPrefix.Length);
        Assert.Equal(expectedPrefix, gcds.Take(expectedPrefix.Length));
        if (level < 90)
            Assert.DoesNotContain(attempts, a => a.ActualId == ReawakenId);
    }

    [Fact]
    public void BaseComboMaintainsBuffsVenomsAndDeathRattle()
    {
        var world = World();
        world.PutOnRecast(VicewinderId, 0);
        world.PutOnRecast(SerpentsIreId, 0);

        var attempts = Run(world, 24_000);

        Assert.Contains(attempts, a => a.ActualId == HuntersStingId);
        Assert.Contains(attempts, a => a.ActualId == SwiftskinsStingId);
        Assert.Contains(attempts, a => a.ActualId is FlankstingStrikeId or FlanksbaneFangId or HindstingStrikeId or HindsbaneFangId);
        Assert.Contains(attempts, a => a.ActualId == DeathRattleId && a.TargetObjectId == Enemy);
        Assert.True(world.TryGetStatus(HuntersInstinctStatus, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryGetStatus(SwiftscaledStatus, (uint)world.Player.ObjectId, out _));
    }

    [Fact]
    public void VicewinderUnlocksCoilsAndDoubleWeavesTwinfangAndTwinblood()
    {
        var world = World();
        world.PutOnRecast(SerpentsIreId, 0);

        var attempts = Run(world, 11_000);

        Assert.Contains(attempts, a => a.ActualId == VicewinderId);
        Assert.Contains(attempts, a => a.ActualId == HuntersCoilId);
        Assert.Contains(attempts, a => a.ActualId == SwiftskinsCoilId);
        Assert.Contains(attempts, a => a.ActualId == TwinfangBiteId);
        Assert.Contains(attempts, a => a.ActualId == TwinbloodBiteId);
    }

    [Fact]
    public void ReawakenExecutesFourGenerationsFourLegaciesAndOuroboros()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetStatuses([
            new(player, HuntersInstinctStatus, player, 40_000, 1),
            new(player, SwiftscaledStatus, player, 40_000, 1)
        ]);
        world.SetGauge(new(JobGaugeKind.Viper, 1, null) { Viper = new(0, 50, 0, ViperDreadCombo.None, ViperSerpentCombo.None) });
        world.PutOnRecast(VicewinderId, 0);
        world.PutOnRecast(SerpentsIreId, 0);

        var attempts = Run(world, 14_000);

        var gcds = attempts.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId).ToArray();
        Assert.Equal(
            new[] { ReawakenId, FirstGenerationId, SecondGenerationId, ThirdGenerationId, FourthGenerationId, OuroborosId },
            gcds.Take(6));
        Assert.Single(attempts, a => a.ActualId == FirstLegacyId);
        Assert.Single(attempts, a => a.ActualId == SecondLegacyId);
        Assert.Single(attempts, a => a.ActualId == ThirdLegacyId);
        Assert.Single(attempts, a => a.ActualId == FourthLegacyId);
    }

    [Theory]
    [InlineData(2_000, true, 12f, true)]
    [InlineData(null, true, 12f, false)]
    [InlineData(2_000, false, 12f, false)]
    [InlineData(2_000, true, 40f, false)]
    public void CountdownWrithingSnapDefaultsOnAndRequiresEligibleTarget(int? countdownMs,
        bool dummy, float distance, bool shouldPull)
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = countdownMs });
        var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 100_000);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            enemy with { Snapshot = enemy.Snapshot with { InCombat = false, IsDummy = dummy } }
        ]);

        var attempts = RunWithTimeline(world, null, 1_900, null);
        if (!shouldPull)
        {
            if (countdownMs is null)
                Assert.Empty(attempts);
            else
                // 最后 100ms 开怪窗口（PullWindowOpen）允许无预拉抢开，仅验证 100ms 之前保持静默。
                Assert.DoesNotContain(attempts, a => a.SubmittedAtMs < 1_900);
            return;
        }

        var opener = Assert.Single(attempts);
        Assert.Equal(WrithingSnapId, opener.ActualId);
        Assert.InRange(opener.SubmittedAtMs, 1_500, 1_999);
    }

    [Fact]
    public void NullCountdownOutOfCombatWithBossDoesNotPullEvenWhenCountdownPullEnabled()
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = null });
        var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(12f, 0, 0), 100_000);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            boss with { Snapshot = boss.Snapshot with { InCombat = false, IsBoss = true } }
        ]);

        var attempts = RunWithTimeline(world, null, 1_900, null);
        Assert.Empty(attempts);
    }

    [Fact]
    public void PullWindowOpenWithoutCountdownPullUnblocksOpeningAttack()
    {
        var frozen = FreezeViperRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var emptyCtx = new ResolverContext(1, default);
        var gauge = new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None);
        var gcd = frozen.ResolverHandlers["Gcd:viper-gcd"];

        var idleFrame = BuildViperFrame(frozen.ActionCatalog, gauge, inCombat: false, isDummy: true, prePullOpenMs: null);
        frozen.Update?.Invoke(idleFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(idleFrame, emptyCtx).Outcome);

        var activeCountdownFrame = idleFrame with
        {
            Encounter = idleFrame.Encounter with { CountdownRemainingMs = 800 },
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = 800 },
        };
        frozen.Update?.Invoke(activeCountdownFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(activeCountdownFrame, emptyCtx).Outcome);

        var pullWindowFrame = idleFrame with
        {
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = null }
        };
        frozen.Update?.Invoke(pullWindowFrame, lifecycleCtx);
        var decision = gcd(pullWindowFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
        Assert.Contains(decision.Intent.ActionKey.Value, new[] { "vicewinder", "steel-fangs" });

        var zeroCountdownFrame = idleFrame with
        {
            Encounter = idleFrame.Encounter with { CountdownRemainingMs = 0 },
            ExecutionWindow = idleFrame.ExecutionWindow with { PullWindowOpen = true, PrePullOpenMs = 0 }
        };
        frozen.Update?.Invoke(zeroCountdownFrame, lifecycleCtx);
        var zeroDecision = gcd(zeroCountdownFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, zeroDecision.Outcome);
        Assert.True(zeroDecision.Intent.PrePull);
    }

    [Fact]
    public void OutOfMeleeUsesUncoiledFuryWithFollowupsThenWrithingSnap()
    {
        var world = World(distance: 12f);
        world.SetGauge(new(JobGaugeKind.Viper, 1, null) { Viper = new(1, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None) });

        var attempts = Run(world, 7_000);

        Assert.Equal(UncoiledFuryId, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
        Assert.Contains(attempts, a => a.ActualId == UncoiledTwinfangId);
        Assert.Contains(attempts, a => a.ActualId == UncoiledTwinbloodId);
        Assert.Contains(attempts, a => a.ActualId == WrithingSnapId);
    }

    [Theory]
    [InlineData(80, 0, WrithingSnapId)]
    [InlineData(100, 1, UncoiledFuryId)]
    public void MovingJustOutsideMeleePreservesVicewinderCombo(byte level, byte coils, uint expected)
    {
        var world = World(level, distance: 5f);
        world.SetGauge(new(JobGaugeKind.Viper, 1, null)
        {
            Viper = new(coils, 0, 0, ViperDreadCombo.Dreadwinder, ViperSerpentCombo.None)
        });

        var attempts = Run(world, 1_500);
        Assert.Equal(expected, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Fact]
    public void LastLashOutsideItsRadiusDoesNotBlockRangedGcd()
    {
        var world = World(level: 60, distance: 12f);
        world.SetGauge(new(JobGaugeKind.Viper, 1, null)
        {
            Viper = new(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.LastLash)
        });

        var attempts = Run(world, 1_500);
        Assert.Equal(WrithingSnapId, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Fact]
    public void AreaPackUsesMawComboVicepitLastLashAndThreshFollowups()
    {
        var world = World(enemies: 4);
        var player = world.Player.ObjectId;
        world.PutOnRecast(SerpentsIreId, 0);

        var attempts = Run(world, 30_000);

        Assert.Contains(attempts, a => a.ActualId == VicepitId && a.TargetObjectId == player);
        Assert.Contains(attempts, a => a.ActualId == HuntersDenId && a.TargetObjectId == player);
        Assert.Contains(attempts, a => a.ActualId == SwiftskinsDenId && a.TargetObjectId == player);
        Assert.Contains(attempts, a => a.ActualId == TwinfangThreshId && a.TargetObjectId == player);
        Assert.Contains(attempts, a => a.ActualId == TwinbloodThreshId && a.TargetObjectId == player);
        Assert.Contains(attempts, a => a.ActualId == SteelMawId && a.TargetObjectId == player);
        Assert.Contains(attempts, a => a.ActualId is JaggedMawId or BloodiedMawId && a.TargetObjectId == player);
        Assert.Contains(attempts, a => a.ActualId == LastLashId && a.TargetObjectId == player);
    }

    [Fact]
    public void FullGaugesWithAoeDisabledSpendSingleTargetSplashWithoutPureAoe()
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.Viper, 1, null)
        {
            Viper = new(3, 100, 0, ViperDreadCombo.None, ViperSerpentCombo.None)
        });
        var attempts = RunWithFrames(world, 16_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });

        Assert.Contains(attempts, a => a.ActualId is ReawakenId or UncoiledFuryId);
        Assert.DoesNotContain(attempts, a => a.ActualId is SteelMawId or ReavingMawId or HuntersBiteId or SwiftskinsBiteId
            or JaggedMawId or BloodiedMawId or VicepitId or HuntersDenId or SwiftskinsDenId
            or LastLashId or TwinfangThreshId or TwinbloodThreshId);
    }

    [Fact]
    public void DisablingFrameworkAoeAvoidsAllAreaAndSplashActions()
    {
        var attempts = RunWithFrames(World(enemies: 4), 16_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });

        Assert.DoesNotContain(attempts, a => a.ActualId is SteelMawId or ReavingMawId or HuntersBiteId or SwiftskinsBiteId
            or JaggedMawId or BloodiedMawId or VicepitId or HuntersDenId or SwiftskinsDenId
            or LastLashId or TwinfangThreshId or TwinbloodThreshId);
        Assert.Contains(attempts, a => a.ActualId == ReawakenId);
        Assert.Contains(attempts, a => a.ActualId == VicewinderId && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == TwinfangBiteId && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void OgcdDoesNotEmitBloodbathBecauseHostManagesIt()
    {
        var frozen = FreezeViperRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:viper-ogcd"];
        var emptyCtx = new ResolverContext(1, default);
        var bloodbathEntry = frozen.ActionCatalog.Entries.Single(e => e.CanonicalId == 7542u);
        var baseFrame = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            distance: 4f,
            actionOverride: DisableViperProcs);
        var frame = baseFrame with
        {
            AoeDisabled = true,
            AutoMitigationEnabled = true,
            Player = baseFrame.Player with { CurrentHp = 30_000, MaxHp = 100_000 },
            ActionStates = new[] { ReadyState(bloodbathEntry) },
            ActionIndex = default
        };

        var result = ogcd(frame, emptyCtx);
        Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
    }

    [Theory]
    [InlineData(5f, false, true)]
    [InlineData(12f, false, false)]
    [InlineData(5f, true, false)]
    public void MitigationSelectsFeintWithinRangeWhenNotCovered(float distance, bool covered, bool expected)
    {
        InRotation(World(distance: distance), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var feintEntry = rotation.ActionCatalog.Entries.Single(e => e.CanonicalId == FeintId);
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Viper, IsDead = false, ObjectId = 1, Level = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                CurrentTarget = new CurrentTargetSnapshot(Enemy),
                Entities = new[] { Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 100_000).Snapshot },
                Statuses = covered ? new[] { new StatusSnapshot(Enemy, FeintStatus, 11, 5000, 1) } : Array.Empty<StatusSnapshot>(),
                ActionStates = new[]
                {
                    default(ActionStateSnapshot) with
                    {
                        ActionKey = feintEntry.Key, Availability = Availability.Available, CanonicalId = FeintId,
                        ResolvedId = FeintId, IsUnlocked = true, IsUsable = true, IsOffCooldown = true
                    }
                }
            };

            var action = rotation.ResolveMitigation(frame, new MitigationRequest(Enemy, 1000, 2500), 1);
            if (expected)
            {
                Assert.NotNull(action);
                Assert.Equal(feintEntry.Key, action!.Value.ActionKey);
                Assert.Equal(ActionTarget.ForObjectId(Enemy), action.Value.Target);
            }
            else
            {
                Assert.Null(action);
            }
            return true;
        });
    }

    [Fact]
    public void StandardizedCommandsAndDebugPanelExposeExpectedContract()
    {
        InRotation(World(), (_, loaded) =>
        {
            var commands = loaded.Rotation.NamedCommands;
            Assert.All(["mit.party.feint", "util.true_north", "util.anti_kb"], name =>
            {
                var cmd = Assert.Single(commands, c => c.Name == name);
                Assert.NotNull(cmd.Spec);
            });

            var controlsPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Controls);
            Assert.DoesNotContain("countdown-pull", controlsPane.ItemKeys);
            Assert.DoesNotContain("potion", controlsPane.ItemKeys);
            Assert.DoesNotContain("dungeon-save-burst", controlsPane.ItemKeys);

            var hotkeysPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Hotkeys);
            Assert.Equal("hotkeys", hotkeysPane.Key);
            Assert.Equal(["mit.party.feint", "util.true_north", "util.anti_kb"], hotkeysPane.ItemKeys);

            var autoSnap = Assert.Single(loaded.Ui.Definition.Controls);
            Assert.Equal("auto-ranged-filler", autoSnap.Key);
            Assert.True(autoSnap.DefaultValue.Bool);
            Assert.Empty(loaded.Ui.Definition.Settings);
            Assert.Empty(loaded.Ui.Definition.Presets);

            var panel = Assert.Single(loaded.Rotation.StandalonePanels);
            Assert.Equal("vpr.debug", panel.PanelKey);

            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Viper, IsDead = false, ObjectId = 1, Level = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                CurrentTarget = new CurrentTargetSnapshot(Enemy),
                Entities = new[] { Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot },
                ActionStates = loaded.Rotation.ActionCatalog.Entries
                    .Where(e => e.CanonicalId is FeintId or TrueNorthId or ArmsLengthId)
                    .Select(e => default(ActionStateSnapshot) with
                    {
                        ActionKey = e.Key, Availability = Availability.Available, CanonicalId = e.CanonicalId,
                        ResolvedId = e.CanonicalId, IsUnlocked = true, IsUsable = true, IsOffCooldown = true
                    }).ToArray()
            };

            Assert.Equal(FeintId, ResolveCommandActionId(loaded, frame, "mit.party.feint"));
            Assert.Equal(TrueNorthId, ResolveCommandActionId(loaded, frame, "util.true_north"));
            Assert.Equal(ArmsLengthId, ResolveCommandActionId(loaded, frame, "util.anti_kb"));
            return true;
        });
    }

    [Fact]
    public void TimelineBurstHoldAndFightEndDumpWorkAsExpected()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetParty([new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetStatuses([
            new(player, HuntersInstinctStatus, player, 40_000, 1),
            new(player, SwiftscaledStatus, player, 40_000, 1)
        ]);
        world.SetGauge(new(JobGaugeKind.Viper, 1, null) { Viper = new(1, 50, 0, ViperDreadCombo.None, ViperSerpentCombo.None) });
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 135_000 });

        var schedule = new TimelineSchedule(
            lengthMs: 200_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new(140_000, 160_000, TimelineBurstMode.Allowed)]);

        var attempts = RunWithTimeline(world, schedule, 10_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 135_000 + elapsed }));

        var reawaken = attempts.FirstOrDefaultReawaken();
        Assert.NotNull(reawaken);
        Assert.True(reawaken!.Value.SubmittedAtMs >= 3_000);
    }

    [Fact]
    public void SoloDummyOpenerWeavesSerpentsIreAfterVicewinderAndSpendsResources()
    {
        var world = World();
        var attempts = Run(world, 30_000);

        var gcds = attempts.Where(a => a.ActionKind == ActionKind.Gcd).Select(a => a.ActualId).ToArray();
        Assert.True(gcds.Length >= 4);
        Assert.Equal(new[] { VicewinderId, SwiftskinsCoilId, HuntersCoilId, ReawakenId }, gcds.Take(4));

        var ire = Assert.Single(attempts, a => a.ActualId == SerpentsIreId);
        var swiftskin = attempts.First(a => a.ActualId == SwiftskinsCoilId);
        Assert.True(ire.SubmittedAtMs < swiftskin.SubmittedAtMs,
            $"Expected Serpent's Ire ({ire.SubmittedAtMs}ms) to weave before Swiftskin's Coil ({swiftskin.SubmittedAtMs}ms).");

        // 无团辅木桩场景应积极打出强碎灵蛇与飞蛇之尾，不长期囤积资源。
        Assert.Equal(2, attempts.Count(a => a.ActualId == VicewinderId));
        Assert.Contains(attempts, a => a.ActualId == UncoiledFuryId);
    }

    [Fact]
    public void SerpentsIreWaitsForUncoiledFuryWhenRattlingCoilAtCap()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetStatuses([
            new(player, HuntersInstinctStatus, player, 40_000, 1),
            new(player, SwiftscaledStatus, player, 40_000, 1)
        ]);
        world.SetGauge(new(JobGaugeKind.Viper, 1, null) { Viper = new(3, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None) });
        world.PutOnRecast(VicewinderId, 0);

        var attempts = Run(world, 8_000);
        var uncoiled = attempts.FirstOrDefault(a => a.ActualId == UncoiledFuryId);
        var ire = attempts.FirstOrDefault(a => a.ActualId == SerpentsIreId);
        Assert.NotEqual(default, uncoiled);
        Assert.NotEqual(default, ire);
        Assert.True(uncoiled.SubmittedAtMs < ire.SubmittedAtMs,
            $"Expected Uncoiled Fury ({uncoiled.SubmittedAtMs}ms) to spend a coil before Serpent's Ire ({ire.SubmittedAtMs}ms).");
    }

    [Fact]
    public void NativeUnreachableOverridesTwoMeterMeleeAndDowngradesToUncoiledFuryOrWrithingSnap()
    {
        var frozen = FreezeViperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:viper-gcd"];
        var emptyCtx = new ResolverContext(1, default);

        var withCoilBase = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(1, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            distance: 2f,
            actionOverride: DisableViperProcs);
        var withCoilFrame = new ReachabilityFrame(
            withCoilBase,
            (key, _) => key.Value is "uncoiled-fury" or "writhing-snap" ? true : false);
        var coilResult = gcd(withCoilFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, coilResult.Outcome);
        Assert.Equal("uncoiled-fury", coilResult.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(Enemy), coilResult.Intent.Target);

        var noCoilBase = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            distance: 2f,
            actionOverride: DisableViperProcs);
        var noCoilFrame = new ReachabilityFrame(
            noCoilBase,
            (key, _) => key.Value == "writhing-snap" ? true : false);
        var snapResult = gcd(noCoilFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, snapResult.Outcome);
        Assert.Equal("writhing-snap", snapResult.Intent.ActionKey.Value);

        var feintCmd = frozen.CommandHandlers["mit.party.feint"](
            new ReachabilityFrame(noCoilBase, (_, _) => false),
            new NamedCommandContext(0, default));
        Assert.Equal(NamedCommandOutcome.Rejected, feintCmd.Outcome);
    }

    [Fact]
    public void AutoRangedFillerToggleSuppressesWrithingSnapWhilePreservingUncoiledFury()
    {
        var frozen = FreezeViperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:viper-gcd"];
        var fillerOffCtx = new ResolverContext(1, default,
            new Dictionary<string, SettingValue> { [MobilitySettingKeys.AutoRangedFiller] = SettingValue.FromBool(false) });

        var noCoil = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            distance: 8f,
            actionOverride: DisableViperProcs);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(noCoil, fillerOffCtx).Outcome);

        var withCoil = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(1, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            distance: 8f,
            actionOverride: DisableViperProcs);
        Assert.Equal("uncoiled-fury", gcd(withCoil, fillerOffCtx).Intent.ActionKey.Value);
    }

    [Fact]
    public void TargetBeyondTwentyYalmsDoesNotSubmitWrithingSnapOrUncoiledFury()
    {
        var frozen = FreezeViperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:viper-gcd"];
        var emptyCtx = new ResolverContext(1, default);

        // 22m（hitbox 距离 21m > 20m）不死磕 20m 飞蛇技能。
        var farFrame = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(2, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            distance: 22f,
            actionOverride: DisableViperProcs);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(farFrame, emptyCtx).Outcome);

        // 18m 内但原生判定飞蛇技能不可达，同样返回 NoDecision。
        var midBase = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(2, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            distance: 18f,
            actionOverride: DisableViperProcs);
        var midBlocked = new ReachabilityFrame(midBase, (_, _) => false);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(midBlocked, emptyCtx).Outcome);
    }

    [Fact]
    public void ReawakenOutsideThreeYalmsWithNearbyFiveYalmEnemyDoesNotPenetrateToVicepit()
    {
        var frozen = FreezeViperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:viper-gcd"];
        var emptyCtx = new ResolverContext(1, default);

        // 主目标在 4.5m（hitbox 3.5m > 3m 近战），旁有 4.5m 怪（<= 5m 圈），处于祖灵降临期间：
        // 严禁穿透到 Vicepit 或 SteelMaw 破坏祖灵连段。
        var frame = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(0, 0, 5, ViperDreadCombo.None, ViperSerpentCombo.None),
            distance: 4.5f,
            extraHostileDistance: 4.5f,
            statuses:
            [
                new StatusSnapshot(1, ReawakenedStatus, 1, 20_000, 1),
                new StatusSnapshot(1, HuntersInstinctStatus, 1, 30_000, 1),
                new StatusSnapshot(1, SwiftscaledStatus, 1, 30_000, 1)
            ],
            actionOverride: state =>
            {
                if (state.CanonicalId == FirstGenerationId)
                    return state with { IsUsable = true };
                return DisableViperProcs(state);
            });

        var result = gcd(frame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.Equal("writhing-snap", result.Intent.ActionKey.Value);
        Assert.NotEqual("vicepit", result.Intent.ActionKey.Value);
        Assert.NotEqual("steel-maw", result.Intent.ActionKey.Value);

        // 若远程也不可达，直接返回 NoDecision 而不是穿透打 Vicepit。
        var blocked = new ReachabilityFrame(frame, (_, _) => false);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(blocked, emptyCtx).Outcome);
    }

    [Fact]
    public void DungeonDyingTrashHoldsSerpentsIreReawakenAndReservesViceChargeWhileBossReleases()
    {
        var frozen = FreezeViperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:viper-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:viper-ogcd"];
        var emptyCtx = new ResolverContext(1, default);

        ActionStateSnapshot ConfigureStates(ActionStateSnapshot state, byte viceCharges, long nextChargeMs, bool reawakenReady = true)
        {
            var baseState = DisableViperProcs(state);
            if (baseState.CanonicalId == ReawakenId)
                return baseState with { IsUsable = reawakenReady };
            if (baseState.CanonicalId is VicewinderId or VicepitId)
            {
                return baseState with
                {
                    IsUsable = viceCharges > 0,
                    CurrentCharges = viceCharges,
                    MaximumCharges = 2,
                    NextChargeRemainingMs = nextChargeMs
                };
            }

            return baseState;
        }

        // 1. 4 人本残血小怪（15% HP）：保留蛇灵气、50 灵力祖灵降临、飞蛇之尾与 1/2 层强碎灵蛇。
        var dyingTrashFrame = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(2, 50, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 15_000,
            targetMaxHp: 100_000,
            statuses:
            [
                new StatusSnapshot(1, HuntersInstinctStatus, 1, 30_000, 1),
                new StatusSnapshot(1, SwiftscaledStatus, 1, 30_000, 1)
            ],
            actionOverride: state => ConfigureStates(state, 1, 30_000));
        var trashGcd = gcd(dyingTrashFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, trashGcd.Outcome);
        Assert.Equal("steel-fangs", trashGcd.Intent.ActionKey.Value);
        Assert.NotEqual("serpents-ire", ogcd(dyingTrashFrame, emptyCtx).Intent.ActionKey.Value);

        // 2. 4 人本健康小怪：双层 Vicewinder/Vicepit 在 1/2 层保留，2/2 满层时交 1 留 1。
        var healthyOneCharge = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 100_000,
            targetMaxHp: 100_000,
            statuses:
            [
                new StatusSnapshot(1, HuntersInstinctStatus, 1, 30_000, 1),
                new StatusSnapshot(1, SwiftscaledStatus, 1, 30_000, 1)
            ],
            actionOverride: state => ConfigureStates(state, 1, 30_000, reawakenReady: false));
        Assert.Equal("steel-fangs", gcd(healthyOneCharge, emptyCtx).Intent.ActionKey.Value);

        var healthyTwoCharges = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 100_000,
            targetMaxHp: 100_000,
            statuses:
            [
                new StatusSnapshot(1, HuntersInstinctStatus, 1, 30_000, 1),
                new StatusSnapshot(1, SwiftscaledStatus, 1, 30_000, 1)
            ],
            actionOverride: state => ConfigureStates(state, 2, 0, reawakenReady: false));
        Assert.Equal("vicewinder", gcd(healthyTwoCharges, emptyCtx).Intent.ActionKey.Value);

        // 3. Boss 战（即使低血量）正常开启祖灵降临与蛇灵气，且空上下文倒计时/爆发药也不抛异常。
        var bossFrame = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(2, 90, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            isDungeon: true,
            inBossBattle: true,
            isBoss: true,
            isDummy: false,
            targetHp: 15_000,
            targetMaxHp: 100_000,
            statuses:
            [
                new StatusSnapshot(1, HuntersInstinctStatus, 1, 30_000, 1),
                new StatusSnapshot(1, SwiftscaledStatus, 1, 30_000, 1)
            ],
            actionOverride: state => ConfigureStates(state, 1, 30_000));
        Assert.Equal("reawaken", gcd(bossFrame, emptyCtx).Intent.ActionKey.Value);
        Assert.Equal("serpents-ire", ogcd(bossFrame, emptyCtx).Intent.ActionKey.Value);

        var prePullFrame = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            distance: 10f,
            inCombat: false,
            prePullOpenMs: 300,
            isDummy: true,
            actionOverride: DisableViperProcs);
        var prePullDecision = gcd(prePullFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, prePullDecision.Outcome);
        Assert.Equal("writhing-snap", prePullDecision.Intent.ActionKey.Value);
    }

    private static ActionStateSnapshot DisableViperProcs(ActionStateSnapshot state) =>
        state.CanonicalId is HuntersCoilId or SwiftskinsCoilId or HuntersDenId or SwiftskinsDenId
            or HuntersStingId or SwiftskinsStingId or FlankstingStrikeId or FlanksbaneFangId
            or HindstingStrikeId or HindsbaneFangId or HuntersBiteId or SwiftskinsBiteId
            or JaggedMawId or BloodiedMawId or DeathRattleId or LastLashId
            or TwinfangBiteId or TwinbloodBiteId or TwinfangThreshId or TwinbloodThreshId
            or FirstLegacyId or SecondLegacyId or ThirdLegacyId or FourthLegacyId
            or UncoiledTwinfangId or UncoiledTwinbloodId
            or FirstGenerationId or SecondGenerationId or ThirdGenerationId or FourthGenerationId or OuroborosId
            ? state with { IsUsable = false }
            : state;

    private static FrozenRotation FreezeViperRotation()
    {
        var packageDir = Path.Combine(
            RepositoryRoots.OutputRoot(),
            "Output",
            RepositoryRoots.Configuration,
            "ACR",
            PackageFolder);
        var assemblyPath = Path.Combine(packageDir, "ViperAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private static CombatFrame BuildViperFrame(
        ActionCatalog catalog,
        ViperGauge gauge,
        float distance = 2.5f,
        float? extraHostileDistance = null,
        bool inCombat = true,
        bool isDungeon = false,
        bool inBossBattle = false,
        bool isBoss = false,
        bool isDummy = false,
        uint targetHp = 100_000,
        uint targetMaxHp = 100_000,
        long? prePullOpenMs = null,
        StatusSnapshot[]? statuses = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.Viper, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: inCombat, CurrentTargetObjectId: Enemy);
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, 1, JobId.Viper, 100, 100_000, 100_000, 10_000, 10_000, false));
        harness.Gauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null) { Viper = gauge };
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? 5_000 : null, prePullOpenMs, 1, 1,
            DutyState.InProgress, 1, false, !isDungeon, false, 100)
        {
            IsDungeon = isDungeon,
            InBossBattle = inBossBattle
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(Enemy);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 0.5f, 0f,
            false, false, null, null, true, true, false, inCombat, targetHp, targetMaxHp, 0, 0, null, IsDummy: isDummy)
        {
            IsBoss = isBoss
        });
        if (extraHostileDistance is { } extraDist)
        {
            harness.Entities.Add(new EntitySnapshot(
                Enemy + 1, (uint)(Enemy + 1), CombatEntityCategory.Hostile, new Vector3(0, 0, extraDist), 0.5f, 0f,
                false, false, null, null, true, true, false, inCombat, targetHp, targetMaxHp, 0, 0, null, IsDummy: false));
        }

        harness.Statuses.Clear();
        if (statuses is not null)
            harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        if (actionOverride is not null)
        {
            var overridden = captured.ActionStates.ToArray();
            for (var i = 0; i < overridden.Length; i++)
                overridden[i] = actionOverride(overridden[i]);
            captured = captured with { ActionStates = overridden };
        }

        return captured with
        {
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_500,
                GcdRemainingMs: 0,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: 2,
                AllowedWeaves: 2,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: 2,
                CanSubmitGcd: true,
                OgcdQueueOpen: true,
                CanSubmitOgcd: true,
                SecondHalfOpen: false,
                ClosedForCycle: false,
                PrePullOpenMs: prePullOpenMs)
        };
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
        public bool AutoTrueNorthEnabled => inner.AutoTrueNorthEnabled;
        public bool BurstDisabled => inner.BurstDisabled;
        public bool AoeDisabled => inner.AoeDisabled;
        public bool IsProactiveAttack => ((ICombatFrame)inner).IsProactiveAttack;
    }

    private static ActionStateSnapshot ReadyState(ActionCatalogEntry entry) =>
        default(ActionStateSnapshot) with
        {
            ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
            ResolvedId = entry.CanonicalId, IsUnlocked = true, IsUsable = true, IsOffCooldown = true
        };

    private static CombatFrame FollowupFrame() => default(CombatFrame) with
    {
        Header = new(1_500, 10, 1),
        Encounter = default(EncounterSnapshot) with { InCombat = true },
        Player = default(PlayerSnapshot) with
        {
            JobId = JobId.Viper, IsDead = false, ObjectId = 1, Level = 100,
            PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
        },
        CurrentTarget = new CurrentTargetSnapshot(Enemy),
        Entities = new[] { Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot }
    };

    // Issue #5：即使快照仍将双牙标为可用，也不能在排队窗或 GCD 已停转时继续等它。
    [Theory]
    [InlineData(499, 2980, TwinfangBiteId, ViperDreadCombo.SwiftskinsCoil, HuntersCoilId)]
    [InlineData(0, 2980, TwinbloodBiteId, ViperDreadCombo.None, SteelFangsId)]
    [InlineData(0, 0, TwinfangBiteId, ViperDreadCombo.None, SteelFangsId)]
    [InlineData(0, 0, TwinbloodThreshId, ViperDreadCombo.HuntersDen, SwiftskinsDenId)]
    public void ReadyTwinFollowupCannotStallQueuedOrIdleGcd(int remaining, int duration, uint followup,
        ViperDreadCombo combo, uint nextGcd)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd).Key;
            var actions = rotation.ActionCatalog.Entries;
            var window = new CombatScheduler().CalculateWindow(new ExecutionHostState(1_500, 1, remaining, duration, 0, false, GcdCycle: 123));
            Assert.True(window.CanSubmitGcd);
            var frame = FollowupFrame() with
            {
                ExecutionWindow = window,
                ActionStates = actions.Where(e => e.CanonicalId == followup || e.CanonicalId == nextGcd).Select(ReadyState).ToArray(),
                JobGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null) { Viper = new(1, 10, 0, combo, ViperSerpentCombo.None) },
            };
            var result = rotation.Resolve(frame, gcd, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(actions.Single(e => e.CanonicalId == nextGcd).Key, result.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void LegacyDoesNotBlockTheNextGenerationWhenWeaveWindowCloses()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd).Key;
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var actions = rotation.ActionCatalog.Entries;
            var scheduler = new CombatScheduler();
            var frame = FollowupFrame() with
            {
                ExecutionWindow = scheduler.CalculateWindow(new ExecutionHostState(1_500, 1, 1_100, 1_680, 0, false)),
                ActionStates = actions.Where(e => e.CanonicalId is FirstLegacyId or SecondGenerationId).Select(ReadyState).ToArray(),
                Statuses = new[] { new StatusSnapshot(1, ReawakenedStatus, 1, 10_000, 1) },
                JobGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null) { Viper = new(0, 0, 4, ViperDreadCombo.None, ViperSerpentCombo.FirstLegacy) },
            };
            Assert.True(frame.ExecutionWindow.CanSubmitOgcd);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, gcd, 1).Outcome);
            Assert.Equal(actions.Single(e => e.CanonicalId == FirstLegacyId).Key, rotation.Resolve(frame, ogcd, 1).Intent.ActionKey);

            var queued = frame with { ExecutionWindow = scheduler.CalculateWindow(new ExecutionHostState(2_200, 1, 400, 1_680, 0, false)) };
            Assert.True(queued.ExecutionWindow.CanSubmitGcd);
            Assert.False(queued.ExecutionWindow.CanSubmitOgcd);
            var result = rotation.Resolve(queued, gcd, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(actions.Single(e => e.CanonicalId == SecondGenerationId).Key, result.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void ReawakenWindowPrioritizesLegacyAndSuppressesLowValueFillerOgcds()
    {
        var frozen = FreezeViperRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:viper-ogcd"];
        var emptyCtx = new ResolverContext(1, default);

        var baseFrame = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(2, 0, 4, ViperDreadCombo.None, ViperSerpentCombo.FirstLegacy),
            statuses: new[]
            {
                new StatusSnapshot(1, ReawakenedStatus, 1, 20_000, 1),
                new StatusSnapshot(1, 3665u, 1, 50_000, 1), // Poised for Twinfang
                new StatusSnapshot(1, 3657u, 1, 20_000, 1), // Hunter's Venom
                new StatusSnapshot(1, HuntersInstinctStatus, 1, 30_000, 1),
                new StatusSnapshot(1, SwiftscaledStatus, 1, 30_000, 1)
            },
            actionOverride: state => state.CanonicalId is FirstLegacyId or UncoiledTwinfangId or TwinfangBiteId or SerpentsIreId
                ? state with { IsUsable = true, IsOffCooldown = true }
                : DisableViperProcs(state));

        var legacyPriorityFrame = baseFrame with
        {
            AutoMitigationEnabled = true,
            Player = baseFrame.Player with { CurrentHp = 30_000, MaxHp = 100_000 }
        };
        var legacyResult = ogcd(legacyPriorityFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, legacyResult.Outcome);
        Assert.Equal("first-legacy", legacyResult.Intent.ActionKey.Value);

        // 祖灵连 1–4 期间即使 SerpentCombo 尚未回包或已消费，也不允许无关能力技（双牙/飞蛇双牙/蛇灵气）插队。
        var midReawakenFrame = legacyPriorityFrame with
        {
            JobGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
            {
                Viper = new ViperGauge(2, 0, 4, ViperDreadCombo.None, ViperSerpentCombo.None)
            }
        };
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(midReawakenFrame, emptyCtx).Outcome);
    }

    [Fact]
    public void ActivePoisedIsNotOverwrittenByUncoiledFuryAndFollowupsHoldGcdWhileWeaveOpen()
    {
        var frozen = FreezeViperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:viper-gcd"];
        var emptyCtx = new ResolverContext(1, default);
        var scheduler = new CombatScheduler();

        // 1. 远程 12m 持有飞蛇之尾续剑预备：预输入前段（400ms）暂缓飞蛇之牙且绝不覆写续剑预备，排队尾段（150ms）打飞蛇之牙止损。
        var poisedHoldFrame = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(2, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            distance: 12f,
            statuses: new[]
            {
                new StatusSnapshot(1, 3665u, 1, 50_000, 1) // Poised for Twinfang
            },
            actionOverride: DisableViperProcs) with
        {
            ExecutionWindow = scheduler.CalculateWindow(new ExecutionHostState(1_500, 1, 400, 3_500, 0, false))
        };
        var poisedHoldResult = gcd(poisedHoldFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.NoDecision, poisedHoldResult.Outcome);

        var poisedFrame = poisedHoldFrame with
        {
            ExecutionWindow = scheduler.CalculateWindow(new ExecutionHostState(1_750, 1, 150, 3_500, 0, false))
        };
        var poisedResult = gcd(poisedFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, poisedResult.Outcome);
        Assert.Equal("writhing-snap", poisedResult.Intent.ActionKey.Value);

        // 2. 100 级 15m 远程 0 层飞蛇之魂时正常以飞蛇之牙止损不发呆。
        var snapOnlyFrame = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            distance: 15f,
            actionOverride: DisableViperProcs);
        var snapResult = gcd(snapOnlyFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, snapResult.Outcome);
        Assert.Equal("writhing-snap", snapResult.Intent.ActionKey.Value);

        // 3. 能力技窗口开放且持有飞蛇/双牙续剑就绪时，GCD 主动让位不吞续剑。
        var weaveOpenWindow = scheduler.CalculateWindow(new ExecutionHostState(1_500, 1, 1_500, 3_000, 0, false));
        Assert.True(weaveOpenWindow.CanSubmitOgcd);
        var pendingTwinFrame = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(1, 10, 0, ViperDreadCombo.SwiftskinsCoil, ViperSerpentCombo.None),
            statuses: new[] { new StatusSnapshot(1, 3657u, 1, 20_000, 1) },
            actionOverride: state => state.CanonicalId == TwinfangBiteId
                ? state with { IsUsable = true, IsOffCooldown = true }
                : DisableViperProcs(state)) with
        {
            ExecutionWindow = weaveOpenWindow
        };
        Assert.Equal(ResolverOutcome.NoDecision, gcd(pendingTwinFrame, emptyCtx).Outcome);
    }

    [Fact]
    public void SwiftskinsCoilAndDenPrioritizeTwinbloodWhenVenomStatusIsDelayed()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var catalog = rotation.ActionCatalog.Entries;
            var swiftskinsCoilKey = catalog.Single(e => e.CanonicalId == SwiftskinsCoilId).Key;
            var swiftskinsDenKey = catalog.Single(e => e.CanonicalId == SwiftskinsDenId).Key;
            var twinbloodBiteKey = catalog.Single(e => e.CanonicalId == TwinbloodBiteId).Key;
            var twinbloodThreshKey = catalog.Single(e => e.CanonicalId == TwinbloodThreshId).Key;

            var singleActionStates = catalog
                .Where(e => e.CanonicalId is TwinfangBiteId or TwinbloodBiteId)
                .Select(ReadyState)
                .ToArray();
            var aoeActionStates = catalog
                .Where(e => e.CanonicalId is TwinfangThreshId or TwinbloodThreshId)
                .Select(ReadyState)
                .ToArray();

            var baseFrame = FollowupFrame();

            // 单体：第 2 段疾速盘蛇后 DreadCombo 已归零，且延迟状态下尚无威能 buff，仍应先打双牙乱击。
            var singleFrame = baseFrame with
            {
                ActionStates = singleActionStates,
                JobGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
                {
                    Viper = new ViperGauge(1, 10, 0, ViperDreadCombo.None, ViperSerpentCombo.None)
                },
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, swiftskinsCoilKey, SwiftskinsCoilId,
                        1, Enemy, null, 1_000, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.RequestAccepted)
                })
            };
            var singleResult = rotation.Resolve(singleFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, singleResult.Outcome);
            Assert.Equal(twinbloodBiteKey, singleResult.Intent.ActionKey);

            // 群体：疾速盘蝰后状态延迟时同样应先打双牙乱闪。
            var aoeFrame = baseFrame with
            {
                ActionStates = aoeActionStates,
                JobGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
                {
                    Viper = new ViperGauge(1, 10, 0, ViperDreadCombo.SwiftskinsDen, ViperSerpentCombo.None)
                },
                ExecutionHistory = new ExecutionHistory(new[]
                {
                    new ExecutionHistoryEntry(2, new AttemptId(1, 2), null, swiftskinsDenKey, SwiftskinsDenId,
                        1, null, null, 1_000, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.RequestAccepted)
                })
            };
            var aoeResult = rotation.Resolve(aoeFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, aoeResult.Outcome);
            Assert.Equal(twinbloodThreshKey, aoeResult.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void BurstPotionUsesDexterityPotionInBurstLandsMedicatedNoDoubleDrinkAndRespectsWeaveRoom()
    {
        var pack = JobCatalog.For(JobId.Viper)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        var world = World(100);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);

        var medicatedObserved = false;
        var attempts = RunWithTimeline(world, null, 25_000, (scenario, _) =>
        {
            if (scenario.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)scenario.Player.ObjectId, out var rem) && rem > 0)
                medicatedObserved = true;
        }, potion: true);

        var potionAttempt = Assert.Single(attempts, a => a.ActionKind == ActionKind.Potion);
        Assert.Equal(potion.ActionId, potionAttempt.ActualId);
        Assert.True(medicatedObserved, "Expected Medicated (49) status to land after drinking Dexterity potion.");

        var frozen = FreezeViperRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true)
        });
        var readyBase = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(0, 50, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            isDummy: true,
            statuses: [new(1, ReadyToReawakenStatus, 1, 20_000, 1)],
            actionOverride: s => s.ActionKey.Value == "potion"
                ? s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 }
                : s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 });

        var shortWeave = readyBase with
        {
            ExecutionWindow = readyBase.ExecutionWindow with { CanSubmitGcd = false, CanSubmitOgcd = true, GcdRemainingMs = 700 }
        };
        frozen.Update?.Invoke(shortWeave, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:viper-ogcd"](shortWeave, potionCtx).Outcome);

        var sufficientWeave = readyBase with
        {
            ExecutionWindow = readyBase.ExecutionWindow with { CanSubmitGcd = false, CanSubmitOgcd = true, GcdRemainingMs = 1_200 }
        };
        frozen.Update?.Invoke(sufficientWeave, lifecycleCtx);
        var allowed = frozen.ResolverHandlers["Ogcd:viper-ogcd"](sufficientWeave with { AutoPotionEnabled = true }, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, allowed.Outcome);
        Assert.Equal("potion", allowed.Intent.ActionKey.Value);
    }

    [Fact]
    public void SerpentsIrePendingGuardBlocksViceComboUntilReadyToReawakenOrReawakenLands()
    {
        var frozen = FreezeViperRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var emptyCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:viper-gcd"];

        // 蛇灵气刚提交但祖灵降临预备（3671）尚未落地、飞蛇之魂为 2/3 时，禁止先打强碎灵蛇导致飞蛇之魂溢出。
        var irePendingFrame = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(2, 20, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            statuses: new[]
            {
                new StatusSnapshot(1, HuntersInstinctStatus, 1, 25_000, 1),
                new StatusSnapshot(1, SwiftscaledStatus, 1, 25_000, 1)
            },
            actionOverride: state => state.CanonicalId == VicewinderId
                ? state with { CurrentCharges = 2, MaximumCharges = 2, IsUnlocked = true, IsUsable = true, IsOffCooldown = true }
                : state.CanonicalId == ReawakenId
                    ? state with { IsUsable = false }
                    : DisableViperProcs(state)) with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("serpents-ire"), SerpentsIreId,
                    1, null, null, 4_700, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(irePendingFrame, lifecycleCtx);
        var pendingDecision = gcd(irePendingFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, pendingDecision.Outcome);
        Assert.NotEqual("vicewinder", pendingDecision.Intent.ActionKey.Value);
        Assert.NotEqual("vicepit", pendingDecision.Intent.ActionKey.Value);

        // 一旦 Reawaken 跟进完成或 ReadyToReawaken 落地，解除护栏。
        var ireFollowedUpFrame = irePendingFrame with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("serpents-ire"), SerpentsIreId,
                    1, null, null, 4_700, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect),
                new ExecutionHistoryEntry(2, new AttemptId(1, 2), null, new("reawaken"), ReawakenId,
                    1, null, null, 4_900, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect)
            })
        };
        frozen.Update?.Invoke(ireFollowedUpFrame, lifecycleCtx);
        var clearedDecision = gcd(ireFollowedUpFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, clearedDecision.Outcome);
        Assert.Equal("vicewinder", clearedDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void FillerReawakenUsesReadyToReawakenAndFiftyOfferingWhenSerpentsIreCooldownOverSixtySeconds()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd).Key;
            var actions = rotation.ActionCatalog.Entries;
            var reawakenEntry = actions.Single(e => e.CanonicalId == ReawakenId);
            var steelFangsEntry = actions.Single(e => e.CanonicalId == SteelFangsId);
            var ireEntry = actions.Single(e => e.CanonicalId == SerpentsIreId);
            var party = new[]
            {
                new PartyMemberSnapshot(1, 1, JobId.Viper, 100, 100_000, 100_000, 10_000, 10_000, false),
                new PartyMemberSnapshot(2, 2, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false),
            };
            var healthyBuffs = new[]
            {
                new StatusSnapshot(1, HuntersInstinctStatus, 1, 30_000, 1),
                new StatusSnapshot(1, SwiftscaledStatus, 1, 30_000, 1),
            };

            // 1. 蛇灵气剩余冷却 > 60s（距下次 2m 团辅 > 35s）且持有 50 灵力值时，立即在填充期打出祖灵降临。
            var fiftyOfferingFrame = FollowupFrame() with
            {
                Party = party,
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 55_000, IsHighEndDuty = true },
                Statuses = healthyBuffs,
                JobGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
                {
                    Viper = new(0, 50, 0, ViperDreadCombo.None, ViperSerpentCombo.None)
                },
                ActionStates = new[]
                {
                    ReadyState(reawakenEntry),
                    ReadyState(steelFangsEntry),
                    ReadyState(ireEntry) with { IsOffCooldown = false, CooldownRemainingMs = 65_000 },
                }
            };
            var fiftyResult = rotation.Resolve(fiftyOfferingFrame, gcd, 1);
            Assert.Equal(ResolverOutcome.Execute, fiftyResult.Outcome);
            Assert.Equal(reawakenEntry.Key, fiftyResult.Intent.ActionKey);

            // 2. 蛇灵气剩余冷却 > 50s 且持有祖灵降临预备（即使灵力 < 50）时，同样立即消耗预备不空转至临期。
            var readyBuffFrame = fiftyOfferingFrame with
            {
                Statuses = new[]
                {
                    new StatusSnapshot(1, HuntersInstinctStatus, 1, 30_000, 1),
                    new StatusSnapshot(1, SwiftscaledStatus, 1, 30_000, 1),
                    new StatusSnapshot(1, ReadyToReawakenStatus, 1, 25_000, 1),
                },
                JobGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
                {
                    Viper = new(0, 10, 0, ViperDreadCombo.None, ViperSerpentCombo.None)
                },
            };
            var readyBuffResult = rotation.Resolve(readyBuffFrame, gcd, 1);
            Assert.Equal(ResolverOutcome.Execute, readyBuffResult.Outcome);
            Assert.Equal(reawakenEntry.Key, readyBuffResult.Intent.ActionKey);

            // 3. 蛇灵气剩余冷却 <= 60s 且无预备、灵力仅 50 时，继续留给即将到来的 2m 团辅窗。
            var holdBeforeTwoMinFrame = fiftyOfferingFrame with
            {
                ActionStates = new[]
                {
                    ReadyState(reawakenEntry),
                    ReadyState(steelFangsEntry),
                    ReadyState(ireEntry) with { IsOffCooldown = false, CooldownRemainingMs = 55_000 },
                }
            };
            var holdResult = rotation.Resolve(holdBeforeTwoMinFrame, gcd, 1);
            Assert.Equal(ResolverOutcome.Execute, holdResult.Outcome);
            Assert.Equal(steelFangsEntry.Key, holdResult.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void SerpentsIreAcceptsSixSecondPreBurstLeadWithoutDelayingPullWeave()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var ireEntry = rotation.ActionCatalog.Entries.Single(e => e.CanonicalId == SerpentsIreId);
            var scheduler = new CombatScheduler();

            var pullWeaveFrame = FollowupFrame() with
            {
                Party = new[]
                {
                    new PartyMemberSnapshot(1, 1, JobId.Viper, 100, 100_000, 100_000, 10_000, 10_000, false),
                    new PartyMemberSnapshot(2, 2, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false),
                },
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 700, IsHighEndDuty = true },
                ExecutionWindow = scheduler.CalculateWindow(new ExecutionHostState(700, 1, 2_300, 3_000, 0, false)),
                JobGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
                {
                    Viper = new(1, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None)
                },
                ActionStates = new[] { ReadyState(ireEntry) }
            };

            var result = rotation.Resolve(pullWeaveFrame, ogcd, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(ireEntry.Key, result.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void BurstPotionDefersOpenerOnKnownLongTimelineAndDrinksAtTwoMinutes()
    {
        var longSchedule = new TimelineSchedule(
            lengthMs: 515_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: []);

        InRotation(World(), (_, loaded) =>
        {
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            loaded.Ui.PublishFrame();

            var rotation = loaded.Rotation;
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var potionEntry = rotation.ActionCatalog.Entries.Single(e => e.Key.Value == "potion");
            var scheduler = new CombatScheduler();

            var openerFrame = FollowupFrame() with
            {
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 8_000, IsHighEndDuty = true },
                ExecutionWindow = scheduler.CalculateWindow(new ExecutionHostState(8_000, 1, 1_200, 2_500, 0, false)),
                Statuses = new[] { new StatusSnapshot(1, ReadyToReawakenStatus, 1, 20_000, 1) },
                JobGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
                {
                    Viper = new(0, 50, 0, ViperDreadCombo.None, ViperSerpentCombo.None)
                },
                ActionStates = new[] { ReadyState(potionEntry) }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(openerFrame, ogcd, 1).Outcome);

            var twoMinFrame = openerFrame with
            {
                Header = new(124_000, 20, 1),
                Encounter = openerFrame.Encounter with { CombatElapsedMs = 124_000 },
                ExecutionWindow = scheduler.CalculateWindow(new ExecutionHostState(124_000, 1, 1_200, 2_500, 0, false)),
            };
            var twoMinResult = rotation.Resolve(twoMinFrame with { AutoPotionEnabled = true }, ogcd, 1);
            Assert.Equal(ResolverOutcome.Execute, twoMinResult.Outcome);
            Assert.Equal(potionEntry.Key, twoMinResult.Intent.ActionKey);
            return true;
        }, timeline: longSchedule);
    }

    [Theory]
    [InlineData(515_900)]
    [InlineData(510_000)]
    public void BurstPotionDeferralUsesOpeningWindowStartAndDoesNotFlipMidWindow(long lengthMs)
    {
        var longSchedule = new TimelineSchedule(
            lengthMs: lengthMs,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows:
            [
                new(5_000, 25_000, TimelineBurstMode.Allowed),
                new(125_000, 145_000, TimelineBurstMode.Allowed)
            ]);

        InRotation(World(), (_, loaded) =>
        {
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            loaded.Ui.PublishFrame();

            var rotation = loaded.Rotation;
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var potionEntry = rotation.ActionCatalog.Entries.Single(e => e.Key.Value == "potion");

            // 开场窗起点剩余 ≥ 505s：8s 与 16s（后者已跌破阈值）都应保持跳过。
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(OpenerPotionFrame(potionEntry, 8_000), ogcd, 1).Outcome);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(OpenerPotionFrame(potionEntry, 16_000), ogcd, 1).Outcome);

            // 2m 窗内正常使用爆发药。
            var twoMinResult = rotation.Resolve(OpenerPotionFrame(potionEntry, 128_000), ogcd, 1);
            Assert.Equal(ResolverOutcome.Execute, twoMinResult.Outcome);
            Assert.Equal(potionEntry.Key, twoMinResult.Intent.ActionKey);
            return true;
        }, timeline: longSchedule);
    }

    [Fact]
    public void ShortTimelineKeepsOpenerPotion()
    {
        var shortSchedule = new TimelineSchedule(
            lengthMs: 400_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows:
            [
                new(5_000, 25_000, TimelineBurstMode.Allowed),
                new(125_000, 145_000, TimelineBurstMode.Allowed)
            ]);

        InRotation(World(), (_, loaded) =>
        {
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            loaded.Ui.PublishFrame();

            var rotation = loaded.Rotation;
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var potionEntry = rotation.ActionCatalog.Entries.Single(e => e.Key.Value == "potion");

            var openerResult = rotation.Resolve(OpenerPotionFrame(potionEntry, 16_000), ogcd, 1);
            Assert.Equal(ResolverOutcome.Execute, openerResult.Outcome);
            Assert.Equal(potionEntry.Key, openerResult.Intent.ActionKey);
            return true;
        }, timeline: shortSchedule);
    }

    private static CombatFrame OpenerPotionFrame(ActionCatalogEntry potionEntry, long elapsedMs)
    {
        var scheduler = new CombatScheduler();
        return FollowupFrame() with
        {
            AutoPotionEnabled = true,
            Header = new(elapsedMs, 20, 1),
            Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = elapsedMs, IsHighEndDuty = true },
            ExecutionWindow = scheduler.CalculateWindow(new ExecutionHostState(elapsedMs, 1, 1_200, 2_500, 0, false)),
            Statuses = new[] { new StatusSnapshot(1, ReadyToReawakenStatus, 1, 20_000, 1) },
            JobGauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
            {
                Viper = new(0, 50, 0, ViperDreadCombo.None, ViperSerpentCombo.None)
            },
            ActionStates = new[] { ReadyState(potionEntry) }
        };
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ForcedFrontPositionalWindowUsesHostAutoTrueNorthFallbackWhenEnabled(bool autoTrueNorth)
    {
        var world = World(level: 100);
        world.EnforcePositionals = true;
        world.EffectLandDelayMs = 150;
        var boss = new SimEntity(
            new EntitySnapshot(
                Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 5f), 2.0f, 0f,
                false, false, null, null, true, true, false, true,
                10_000_000, 10_000_000, 0, 0, 1, IsDummy: false)
            {
                IsBoss = true,
                IsOmnidirectional = false,
            },
            "Boss");
        world.SetEntities([
            new SimEntity(new(world.Player.ObjectId, (uint)world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0f,
                null, false, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null), "Self"),
            boss
        ]);

        var scenario = new MeleeEncounterScenario("vpr-forced-front")
        {
            ChaseBoss = true,
            FollowDesiredPositional = true,
            ForcedSectors = [new ForcedSectorWindow(0, 45_000, JobActionPositional.Front)],
            Imperfection = MovementImperfectionProfile.Ideal,
            MovementSeed = 11,
        };

        var report = InRotation(world, (host, _) =>
        {
            App.Resolve<Configuration>().CombatRoutine.AutoTrueNorth = autoTrueNorth;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsAoeEnabled = true;
            combat.IsBurstEnabled = true;
            combat.IsEnabled = true;
            var driver = new MeleeEncounterDriver(world, scenario);
            var service = Assert.IsType<CombatRoutineService>(combat);

            for (var elapsed = 0; elapsed < 45_000; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                driver.StepWithService(service, 100);
                host.MockFramework.TriggerFrame();
                Assert.Equal(0u, world.LastFailureActionId);
            }

            return driver.BuildReport();
        });

        Assert.True(report.PositionalAttempts >= 2);
        if (autoTrueNorth)
        {
            Assert.True(report.TrueNorthCasts >= 1);
            Assert.True(report.PositionalTrueNorthSaves >= 1);
            Assert.Equal(0, report.TrueNorthWastedCasts);
        }
        else
        {
            Assert.Equal(0, report.TrueNorthCasts);
        }
    }

    [Fact]
    public void ReawakenOpeningSlotWeavesSerpentsIreAndWorldHintsDowntimeHoldsReawakenAndLastGcdPrefersUncoiledFury()
    {
        var frozen = FreezeViperRotation();
        var gcd = frozen.ResolverHandlers["Gcd:viper-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:viper-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 祖灵降临首拍后（AnguineTribute == MaxTribute=5 且无传承追击）允许织入蛇灵气，避免 11.2s 冷却漂移。
        var reawakenOpenBase = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(1, 10, 5, ViperDreadCombo.None, ViperSerpentCombo.None),
            statuses:
            [
                new StatusSnapshot(1, ReawakenedStatus, 1, 29_000, 1),
                new StatusSnapshot(1, HuntersInstinctStatus, 1, 30_000, 1),
                new StatusSnapshot(1, SwiftscaledStatus, 1, 30_000, 1)
            ],
            actionOverride: s => s.CanonicalId == SerpentsIreId
                ? s with { IsUsable = true, IsOffCooldown = true }
                : DisableViperProcs(s));
        var reawakenOpenFrame = reawakenOpenBase with
        {
            Header = reawakenOpenBase.Header with { SampledAtMs = 120_700 },
            Encounter = reawakenOpenBase.Encounter with { CombatElapsedMs = 120_700 }
        };
        var ireResult = ogcd(reawakenOpenFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, ireResult.Outcome);
        Assert.Equal("serpents-ire", ireResult.Intent.ActionKey.Value);

        // 2. WorldHints 指示 3s 后停手且无临期预备时，暂缓消耗 50 灵力开祖灵降临。
        var downtimeReawakenBase = BuildViperFrame(
            frozen.ActionCatalog,
            new ViperGauge(1, 60, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
            statuses:
            [
                new StatusSnapshot(1, HuntersInstinctStatus, 1, 30_000, 1),
                new StatusSnapshot(1, SwiftscaledStatus, 1, 30_000, 1)
            ],
            actionOverride: DisableViperProcs);
        var downtimeReawakenFrame = downtimeReawakenBase with
        {
            Header = downtimeReawakenBase.Header with { SampledAtMs = 60_000 },
            Encounter = downtimeReawakenBase.Encounter with { CombatElapsedMs = 60_000 },
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 3_000 }
        };
        var downtimeGcd = gcd(downtimeReawakenFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, downtimeGcd.Outcome);
        Assert.NotEqual("reawaken", downtimeGcd.Intent.ActionKey.Value);

        // 3. 终战最后 1 GCD（FightRemainingMs < BaseGcdMs）时，1020p 飞蛇之尾优于 750p 祖灵降临首拍。
        var shortTimeline = new TimelineSchedule(
            lengthMs: 61_500,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: []);
        InRotation(World(), (_, loaded) =>
        {
            var gcdKey = loaded.Rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd).Key;
            var lastGcdBase = BuildViperFrame(
                loaded.Rotation.ActionCatalog,
                new ViperGauge(1, 60, 0, ViperDreadCombo.None, ViperSerpentCombo.None),
                statuses:
                [
                    new StatusSnapshot(1, HuntersInstinctStatus, 1, 30_000, 1),
                    new StatusSnapshot(1, SwiftscaledStatus, 1, 30_000, 1)
                ],
                actionOverride: DisableViperProcs);
            var lastGcdFrame = lastGcdBase with
            {
                Header = lastGcdBase.Header with { SampledAtMs = 60_000 },
                Encounter = lastGcdBase.Encounter with { CombatElapsedMs = 60_000 }
            };
            var lastGcdResult = loaded.Rotation.Resolve(lastGcdFrame, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, lastGcdResult.Outcome);
            Assert.Equal("uncoiled-fury", lastGcdResult.Intent.ActionKey.Value);
            return true;
        }, timeline: shortTimeline);
    }

    private static uint ResolveCommandActionId(LoadedRotation loaded, CombatFrame frame, string commandName)
    {
        var result = loaded.Rotation.InvokeNamedCommand(frame, commandName, 1);
        Assert.Equal(NamedCommandOutcome.Execute, result.Outcome);
        return loaded.Rotation.ActionCatalog.Entries.Single(e => e.Key == result.Intent.ActionKey).CanonicalId;
    }

    private static SimulatedCombatWorld World(byte level = 100, int enemies = 1, float distance = 2.5f)
    {
        var pack = JobCatalog.For(JobId.Viper)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Viper, Level = 100, Role = JobRole.MeleeDps });
        world.SetEncounter(world.Encounter with { IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        world.SetGauge(pack.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        var hostiles = Enumerable.Range(0, enemies).Select(index =>
            Entity(Enemy + (ulong)index, CombatEntityCategory.Hostile, new Vector3(distance, 0, index - 1), 100_000));
        world.SetEntities([Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100), .. hostiles]);
        return world;
    }

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, false, true, hp, Math.Max(100, hp),
            10_000, 10_000, null, IsDummy: id == Enemy), $"Actor {id}");

    private static ActionAttempt[] Run(SimulatedCombatWorld world, int duration) =>
        RunWithFrames(world, duration, null);

    private static ActionAttempt[] RunWithFrames(SimulatedCombatWorld world, int duration,
        Action<SimulatedCombatWorld, int>? beforeFrame) =>
        RunWithTimeline(world, null, duration, beforeFrame);

    private static ActionAttempt[] RunWithTimeline(SimulatedCombatWorld world, TimelineSchedule? timeline, int duration,
        Action<SimulatedCombatWorld, int>? beforeFrame, bool? potion = null) =>
        InRotation(world, (host, loaded) =>
        {
            if (potion is { } potionEnabled)
                App.Resolve<Configuration>().CombatRoutine.AutoPotion = potionEnabled;
            loaded.Ui.PublishFrame();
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
        }, timeline: timeline);

    private static T InRotation<T>(SimulatedCombatWorld world, Func<MockDalamudHost, LoadedRotation, T> run,
        TimelineSchedule? timeline = null)
    {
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
            InstallViperPackage(manager.AcrRootDirectory);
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

    private sealed class StaticTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, false, false, false);
    }
}

file static class ViperTestAssertExtensions
{
    public static ActionAttempt? FirstOrDefaultReawaken(this ActionAttempt[] attempts) =>
        attempts.Cast<ActionAttempt?>().FirstOrDefault(a => a!.Value.ActualId == 34626u);
}
