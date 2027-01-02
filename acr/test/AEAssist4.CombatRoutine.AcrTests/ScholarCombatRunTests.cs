using System.Numerics;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Scholar;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过真实包加载与宿主调度验证学者从选招到提交的完整行为。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class ScholarCombatRunTests
{
    private const ulong Enemy = 10;
    private const ulong FirstAlly = 20;
    private const string PackageFolder = "ScholarAI";
    private const string RotationKey = "AEAssist.ACR.ScholarAI::ai.sch";

    [Theory]
    [InlineData(1, 17869u, 0u)]
    [InlineData(46, 17869u, 17865u)]
    [InlineData(72, 16541u, 16540u)]
    [InlineData(100, 25865u, 16540u)]
    public void LevelSyncUsesNativeRanksAndKeepsDotOnEnemy(byte level, uint filler, uint dot)
    {
        var run = Run(World(level), 15_000);
        Assert.True(run.Any(a => a.ActualId == filler && a.TargetObjectId == Enemy),
            string.Join(", ", run.Select(a => $"{a.ActualId}@{a.SubmittedAtMs}:{a.TargetObjectId}")));
        if (dot != 0)
            Assert.Single(run, a => a.ActualId == dot && a.TargetObjectId == Enemy);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public void ArtOfWarIIWeighsNearbyEnemiesAtTwoPlusTargets(int enemyCount, bool expectedAoe)
    {
        var world = World();
        var enemies = Enumerable.Range(0, enemyCount).Select(index => Hostile(Enemy + (ulong)index, 3 + index)).ToArray();
        world.SetEntities([Self(), .. enemies]);
        world.SetEnemyList(enemies.Select(e => e.Snapshot.ObjectId).ToArray());
        // 已有满额蛊毒法时检验填充技能选择：2+ 目标选裂阵法（25866），单目标选极炎法（25865）。
        world.SetStatuses(enemies.Select(e => new StatusSnapshot(e.Snapshot.ObjectId, 1895, world.Player.ObjectId, 28_000, 1)).ToArray());

        var run = Run(world, 2_500);

        Assert.Equal(expectedAoe, run.Any(a => a.ActualId == 25866u && a.TargetObjectId == world.Player.ObjectId));
        if (!expectedAoe)
            Assert.Contains(run, a => a.ActualId == 25865u && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void FourTargetsReceiveBiolysisBeforeArtOfWar()
    {
        var world = World();
        var enemies = Enumerable.Range(0, 4).Select(i => Hostile(Enemy + (ulong)i, 1 + i)).ToArray();
        world.SetEntities([Self(), .. enemies]);
        world.SetEnemyList(enemies.Select(e => e.Snapshot.ObjectId).ToArray());

        var run = Run(world, 14_000);

        var firstArt = run.First(a => a.ActualId == 25866u);
        foreach (var enemy in enemies)
            Assert.Contains(run, a => a.ActualId == 16540u && a.TargetObjectId == enemy.Snapshot.ObjectId
                && a.SubmittedAtMs < firstArt.SubmittedAtMs);
    }

    [Theory]
    [InlineData(100, 5, 60_000)]
    [InlineData(100, 4, 18_000)]
    [InlineData(90, 4, 60_000)]
    public void ArtOfWarWinsWhenBiolysisCannotRepayItsGcd(byte level, int count, int duration)
    {
        var world = World(level);
        var enemies = Enumerable.Range(0, count).Select(i => Hostile(Enemy + (ulong)i, 1 + i)).ToArray();
        world.SetEntities([Self(), .. enemies]);
        world.SetEnemyList(enemies.Select(e => e.Snapshot.ObjectId).ToArray());
        var timeline = new TimelineSchedule(duration, [], [], [], []);
        world.SetSchedule(new FightSchedule(timeline));

        var run = Run(world, 2_000, timeline: new StaticCombatTimeline(timeline));

        Assert.Contains(run, a => a.ActualId == 25866u);
        Assert.DoesNotContain(run, a => a.ActualId == 16540u);
    }

    [Fact]
    public void AetherflowRestoresMpAndEnergyDrainGrantsFairyGauge()
    {
        var world = World();
        world.SetPlayer(world.Player with { CurrentMp = 5_000 });
        world.DeclareParty(SimulatedPartySpec.Default);

        var run = Run(world, 20_000, quickEnergyDrain: true);

        Assert.Contains(run, a => a.ActualId == 166u); // 以太超流
        Assert.Contains(run, a => a.ActualId == 167u && a.TargetObjectId == Enemy); // 能量吸收
        Assert.Contains(run, a => a.ActualId == 7436u && a.TargetObjectId == Enemy); // 连环计
        Assert.Contains(run, a => a.ActualId == 37012u && a.TargetObjectId == Enemy); // 埋伏之毒
        Assert.True(Gauge(world).FairyGauge > 0, "Expected Energy Drain to build Fairy Gauge at Lv100.");
        Assert.True(world.PartyBuffDamage > 0, "Expected Chain Stratagem +10% crit to increase party buff damage.");
        Assert.True(world.Player.CurrentMp > 5_000, $"Expected Aetherflow (+2000 MP) to boost MP, got {world.Player.CurrentMp}.");
    }

    [Fact]
    public void AutoReservesAllThreeStacksUntilRefreshThenDrainsAndRefills()
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } });
        world.PutOnRecast(ScholarActions.Aetherflow.CanonicalId, 0); // 以太超流刚进入 60 秒冷却。
        world.PutOnRecast(ScholarActions.ChainStratagem.CanonicalId, 0);
        world.PutOnRecast(ScholarActions.Dissipation.CanonicalId, 0);
        world.SetStatuses([new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, world.Player.ObjectId, 12_000, 1)]);

        var run = Run(world, 65_000, lucidThreshold: 70);

        var refill = Assert.Single(run, a => a.ActualId == 166u);
        var drains = run.Where(a => a.ActualId == 167u).ToArray();
        Assert.Equal(3, drains.Length);
        Assert.All(drains, a => Assert.InRange(a.SubmittedAtMs, 51_500, refill.SubmittedAtMs - 1));
        Assert.Equal(3, Gauge(world).Aetherflow);
    }

    [Fact]
    public void MovingCastsRuinIIInsteadOfCastingBroilIV()
    {
        var world = World();
        world.SetPlayer(world.Player with { IsMoving = true });
        world.SetStatuses([new StatusSnapshot(Enemy, 1895, world.Player.ObjectId, 25_000, 1)]);

        var run = Run(world, 2_600);

        Assert.DoesNotContain(run, a => a.ActualId == 25865u);
        Assert.Contains(run, a => a.ActualId == 17870u && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void GroupHealUsesFairyAndIndomAndDispelTargetsDebuff()
    {
        var first = Ally(FirstAlly, 2, 60, 4);
        var world = World(100, first, Ally(FirstAlly + 1, 3, 62, 5), Ally(FirstAlly + 2, 4, 64, 6));
        world.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } });
        world.SetStatuses([new StatusSnapshot(first.ObjectId, 999, Enemy, 15_000, 1) { CanDispel = true }]);

        var run = Run(world, 6_000);

        Assert.Contains(run, a => a.ActualId == 7568u && a.TargetObjectId == first.ObjectId);
        Assert.Contains(run, a => a.ActualId is 16537u or 16543u or 3583u or 37013u);
        Assert.False(world.TryGetStatus(999, (uint)first.ObjectId, out _));
        Assert.Equal(Enemy, world.CurrentTargetObjectId);
    }

    [Fact]
    public void EmergencyTankHealUsesExcogitationAndLustrateWithoutDroppingEnemyTarget()
    {
        var tank = Ally(FirstAlly, 2, 30, 5);
        var world = World(100, tank);
        world.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true } });

        var run = Run(world, 4_500);

        Assert.Contains(run, a => a.ActualId is 7434u or 189u && a.TargetObjectId == tank.ObjectId);
        Assert.Equal(Enemy, world.CurrentTargetObjectId);
    }

    [Fact]
    public void DisablingFrameworkAoeHoldsArtOfWarAndBanefulImpaction()
    {
        var world = World();
        world.SetEntities([Self(), Hostile(Enemy, 3), Hostile(Enemy + 1, 4), Hostile(Enemy + 2, 5)]);
        world.SetEnemyList([Enemy, Enemy + 1, Enemy + 2]);
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, 3882, world.Player.ObjectId, 20_000, 1)]);

        var run = Run(world, 8_000, aoeEnabled: false);

        Assert.DoesNotContain(run, a => a.ActualId is 16539u or 25866u);
        Assert.Contains(run, a => a.ActualId == 37012u && a.TargetObjectId == Enemy);
        Assert.Contains(run, a => a.ActualId == 25865u && a.TargetObjectId == Enemy);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(19)]
    [InlineData(100)]
    public void MissingFairyIsSummonedOnceEvenWithoutReadyFairyAbilities(byte level)
    {
        var world = World(level);
        world.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(0, 0, 0, ScholarDismissedFairy.Eos) });
        var run = Run(world, 8_000, burstEnabled: false);
        Assert.Single(run, a => a.ActualId == 17215);
        Assert.True(Gauge(world).HasPet);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(100)]
    public void DissipationReturnsFairyAtExpiry(byte level)
    {
        var world = World(level);
        Assert.True(world.TryUseAction(3587, Framework.MemApi.NativeActionKind.Action,
            Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
        Assert.False(Gauge(world).HasPet);
        world.Advance(29_999);
        Assert.False(Gauge(world).HasPet);
        world.Advance(1);
        Assert.True(Gauge(world).HasPet);
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, false, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, true, -1L)]
    [InlineData(true, true, false, false, 0L)]
    [InlineData(true, true, false, false, null)]
    public void AutoSummonEosFiresOnlyWhenFairyIsMissingAndNotDissipated(
        bool fairyAbilitiesBlocked, bool dissipated, bool petPresent, bool expectedSummon, long? dissipationMs = 20_000)
    {
        InRotation(World(), mitigate: false, heal: true, (_, _, rotation) =>
        {
            var entries = rotation.ActionCatalog.Entries;
            var actionStates = entries.Select(entry =>
            {
                var usable = entry.CanonicalId switch
                {
                    16537 or 16538 or 16543 or 16545 => !fairyAbilitiesBlocked && !dissipated,
                    _ => true
                };
                return default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key,
                    Availability = Availability.Available,
                    CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId,
                    IsUnlocked = true,
                    IsOffCooldown = fairyAbilitiesBlocked || entry.CanonicalId is not (16537 or 16538 or 16543 or 16545),
                    IsUsable = usable,
                    IsResourceSufficient = true
                };
            }).ToArray();

            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = new PlayerSnapshot(
                    1, JobId.Scholar, 100, Vector3.Zero, 0f,
                    100_000, 100_000, 10_000, 10_000,
                    IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                    IsDead: false, InCombat: true, CurrentTargetObjectId: null)
                {
                    HitboxRadiusYalms = 0.5f
                },
                JobGauge = new(JobGaugeKind.Scholar, 1, null)
                {
                    Scholar = new(0, 0, 0, ScholarDismissedFairy.Eos)
                    {
                        HasPet = petPresent
                    }
                },
                Statuses = dissipated
                    ? new[] { new StatusSnapshot(1, ScholarJobFacts.DissipationStatus, 1, dissipationMs, 1) { IsPermanent = dissipationMs == 0 } }
                    : Array.Empty<StatusSnapshot>(),
                ActionStates = actionStates,
                ExecutionWindow = new ExecutionWindow(0, 2500, 0, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, true, false, false, false, false)
            };

            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:scholar-gcd").Key;
            var decision = rotation.Resolve(frame, gcdKey, 1);
            if (expectedSummon)
            {
                Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
                Assert.Equal("summon-eos", decision.Intent.ActionKey.Value);
            }
            else
            {
                Assert.NotEqual("summon-eos", decision.Intent.ActionKey.Value);
            }

            return true;
        });
    }

    [Fact]
    public void StandardizedCommandsAndMitigationHandlerScheduleMitigations()
    {
        var ally = Ally(FirstAlly, 2, 100, 5);
        InRotation(World(100, ally), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var expectedCommands = new[]
            {
                "mit.party.sacred_soil",
                "mit.party.expedient",
                "mit.party.fey_illumination",
                "mit.party.seraph",
                "mit.party.seraphism",
                "mit.ally.excogitation",
                "mit.ally.protraction",
                "util.anti_kb"
            };
            var pack = JobCatalog.For(JobId.Scholar)!;
            var entryAsmPath = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder, $"{PackageFolder}.dll");
            var entryAsm = AssemblyLoadContext.Default.LoadFromAssemblyPath(entryAsmPath);
            var pkgType = entryAsm.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
            var pkg = (IRoutinePackage)Activator.CreateInstance(pkgType)!;
            var info = Assert.Single(pkg.GetRotations());
            var rawRotation = pkg.CreateRotation(info.RotationId);
            var manifest = AcrCapabilityExporter.FromRotation(info, rawRotation, pack);
            foreach (var cmd in expectedCommands)
            {
                Assert.Contains(cmd, manifest.CommandNames);
                Assert.Contains(rotation.NamedCommands, c => c.Name == cmd);
            }

            var states = rotation.ActionCatalog.Entries.Select(entry => default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key,
                Availability = Availability.Available,
                CanonicalId = entry.CanonicalId,
                ResolvedId = entry.CanonicalId,
                IsUnlocked = true,
                IsOffCooldown = true,
                IsUsable = true,
                IsResourceSufficient = true
            }).ToArray();

            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = new PlayerSnapshot(
                    1, JobId.Scholar, 100, Vector3.Zero, 0f,
                    100_000, 100_000, 10_000, 10_000,
                    IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                    IsDead: false, InCombat: true, CurrentTargetObjectId: 7)
                {
                    HitboxRadiusYalms = 0.5f
                },
                Party = new[] { ally },
                JobGauge = new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 50, 0, ScholarDismissedFairy.None) { HasPet = true } },
                ActionStates = states
            };

            var epoch = combat.Snapshot.Epoch;
            Assert.Equal("sacred-soil", rotation.InvokeNamedCommand(frame, "mit.party.sacred_soil", epoch).Intent.ActionKey.Value);
            Assert.Equal("expedient", rotation.InvokeNamedCommand(frame, "mit.party.expedient", epoch).Intent.ActionKey.Value);
            Assert.Equal("fey-illumination", rotation.InvokeNamedCommand(frame, "mit.party.fey_illumination", epoch).Intent.ActionKey.Value);
            Assert.Equal("summon-seraph", rotation.InvokeNamedCommand(frame, "mit.party.seraph", epoch).Intent.ActionKey.Value);
            Assert.Equal("seraphism", rotation.InvokeNamedCommand(frame, "mit.party.seraphism", epoch).Intent.ActionKey.Value);
            Assert.Equal("excogitation", rotation.InvokeNamedCommand(frame, "mit.ally.excogitation", epoch).Intent.ActionKey.Value);
            Assert.Equal("protraction", rotation.InvokeNamedCommand(frame, "mit.ally.protraction", epoch).Intent.ActionKey.Value);
            Assert.Equal("surecast", rotation.InvokeNamedCommand(frame, "util.anti_kb", epoch).Intent.ActionKey.Value);

            var multiHit = new MitigationRequest(0, 0, 4_000) { MarkerKind = DamageMarkerKind.MultiHitStack, MarkerTargetObjectId = ally.ObjectId };
            var multiAction = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, multiHit, combat.Snapshot.Epoch));
            Assert.Equal("summon-seraph", multiAction.ActionKey.Value);
            Assert.True(multiAction.IsPreparation);
            var summoned = frame with
            {
                Header = new(1_500, 1, 1),
                JobGauge = new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 50, 20_000, ScholarDismissedFairy.None) { HasPet = true } }
            };
            var shield = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(summoned, multiHit, epoch));
            Assert.Equal("consolation", shield.ActionKey.Value);
            Assert.False(shield.IsPreparation);

            var stack = new MitigationRequest(0, 0, 4_000) { MarkerKind = DamageMarkerKind.Stack, MarkerTargetObjectId = ally.ObjectId };
            var stackAction = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, stack, combat.Snapshot.Epoch));
            Assert.Equal("sacred-soil", stackAction.ActionKey.Value);
            Assert.Equal(ActionTarget.ForLocation(ally.PositionYalms!.Value), stackAction.Target);

            return true;
        });
    }

    [Fact]
    public void SimulatedGaugeFactsHashAndProbeAreConsistent()
    {
        var pack = JobCatalog.For(JobId.Scholar)!;
        Assert.Equal(pack.FactsHash, AEAssist4.Jobs.Scholar.ScholarJobFacts.ComputeFactsHash());

        var world = World();
        Assert.True(world.TryUseAction(166, Framework.MemApi.NativeActionKind.Action,
            Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
        world.Advance(1000);
        Assert.True(world.TryUseAction(16545, Framework.MemApi.NativeActionKind.Action,
            Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);

        Assert.True(world.TryReadGauge(out var payload));
        Assert.True(pack.Client.TryReadTimelineField(payload, "aetherflow", out var aetherflow));
        Assert.Equal(3, aetherflow);
        Assert.True(pack.Client.TryReadTimelineField(payload, "seraphTimerMs", out var seraphMs));
        Assert.Equal(22_000, seraphMs);

        var sink = new ProbeSink();
        pack.Client.CreateProbeTracker().Observe(new() { Trigger = JobProbeTrigger.Frame, HasGauge = true, Gauge = payload }, sink);
        var line = Assert.Single(sink.Rows);
        Assert.Contains("gauge=Scholar", line);
        Assert.Contains("aetherflow=3", line);
        Assert.Contains("seraphTimerMs=22000", line);
        Assert.Contains("hasPet=1", line);
        world.Advance(22_000);
        Assert.Equal(0, Gauge(world).SeraphRemainingMs);
        Assert.True(Gauge(world).HasPet);
    }

    [Fact]
    public void DoesNotDelayChainStratagemWhenPartyScholarHasActiveChain()
    {
        const int allyChainExpiresAt = 15_000;
        var world = World();
        world.SetStatuses([new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 23, allyChainExpiresAt, 1)]);

        var run = Run(world, 20_000);

        var chain = Assert.Single(run, a => a.ActualId == 7436u);
        Assert.True(chain.SubmittedAtMs < allyChainExpiresAt,
            $"Chain Stratagem should not wait for ally Chain Stratagem; submitted at {chain.SubmittedAtMs}ms.");
    }

    [Fact]
    public void TimelineBurstWindowsGateChainStratagemAndDotBlacklistSkipsBiolysis()
    {
        var world = World();
        var timeline = new TimelineSchedule(
            30_000,
            [],
            [new TimelineDotBlacklistEntry((uint)Enemy, "blacklisted")],
            [],
            [new TimelineBurstWindow(10_000, 25_000, TimelineBurstMode.Allowed)]);
        world.SetSchedule(new FightSchedule(timeline));

        var run = Run(world, 15_000, timeline: new StaticCombatTimeline(timeline));

        Assert.DoesNotContain(run, a => a.ActualId == 16540u);
        var chain = Assert.Single(run, a => a.ActualId == 7436u);
        Assert.True(chain.SubmittedAtMs >= 10_000, $"Expected Chain Stratagem to wait until allowed burst window at 10s, fired at {chain.SubmittedAtMs}ms.");
    }

    internal static void InstallScholarPackage(string acrRootDirectory)
    {
        var sourceRoot = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
        Assert.True(Directory.Exists(sourceRoot), $"Built package folder not found: {sourceRoot}");
        var destination = Path.Combine(acrRootDirectory, PackageFolder);
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceRoot, source);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, true);
        }
    }

    [Fact]
    public void SimulationModelReflectsSpellSpeedSacredSoilSeraphismDissolveUnionAndMindPotion()
    {
        var pack = JobCatalog.For(JobId.Scholar)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.MindPotionItemId, potion.ActionId);
        Assert.Contains(SimulatedPotions.MedicatedModifier, pack.World.DamageModifiers);

        var specs = pack.World.ActionsForLevel(100);
        Assert.True(specs.Single(s => s.ActionId == AEAssist4.Jobs.Scholar.ScholarJobFacts.BroilIVId).UsesSpellSpeed);
        Assert.True(specs.Single(s => s.ActionId == AEAssist4.Jobs.Scholar.ScholarJobFacts.ResurrectionId).UsesSpellSpeed);

        var ally = Ally(FirstAlly, 2, 100, 4);
        var world = World(100, ally);
        world.SetEncounter(world.Encounter with { InCombat = true });
        world.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 50, 0, ScholarDismissedFairy.None) { HasPet = true } });
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);

        var self = Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var allyTarget = Framework.MemApi.ResolvedActionTarget.ForObjectId(ally.ObjectId);

        Assert.True(world.TryUseAction(188u, Framework.MemApi.NativeActionKind.Action,
            Framework.MemApi.ResolvedActionTarget.ForLocation(Vector3.Zero)).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Scholar.ScholarJobFacts.SacredSoilCasterStatus, (uint)world.Player.ObjectId, out var soilMs));
        Assert.InRange(soilMs, 14_000, 15_000);

        Assert.True(world.TryUseAction(7437u, Framework.MemApi.NativeActionKind.Action, allyTarget).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Scholar.ScholarJobFacts.FeyUnionCasterStatus, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryUseAction(AEAssist4.Jobs.Scholar.ScholarJobFacts.DissolveUnionId, Framework.MemApi.NativeActionKind.Action, self).Succeeded, world.LastFailureReason);
        Assert.False(world.TryGetStatus(AEAssist4.Jobs.Scholar.ScholarJobFacts.FeyUnionCasterStatus, (uint)world.Player.ObjectId, out _));

        world.Advance(700);
        Assert.True(world.TryUseAction(37014u, Framework.MemApi.NativeActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Scholar.ScholarJobFacts.SeraphismStatus, (uint)world.Player.ObjectId, out _));

        Assert.True(world.TryUseAction(AEAssist4.Jobs.Scholar.ScholarJobFacts.ManifestationId, Framework.MemApi.NativeActionKind.Action, allyTarget).Succeeded, world.LastFailureReason);
        world.Advance(400);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Scholar.ScholarJobFacts.GalvanizeStatus, (uint)ally.ObjectId, out var manifestShieldMs));
        Assert.InRange(manifestShieldMs, 29_000, 30_000);

        world.Advance(2_600);
        Assert.True(world.TryUseAction(AEAssist4.Jobs.Scholar.ScholarJobFacts.AccessionId, Framework.MemApi.NativeActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(400);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Scholar.ScholarJobFacts.GalvanizeStatus, (uint)world.Player.ObjectId, out var accessionShieldMs));
        Assert.InRange(accessionShieldMs, 29_000, 30_000);

        world.Advance(700);
        Assert.True(world.TryUseAction(potion.ActionId, Framework.MemApi.NativeActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(400);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medicatedMs));
        Assert.InRange(medicatedMs, 29_000, 30_000);
    }

    private static ScholarGauge Gauge(SimulatedCombatWorld world)
    {
        Assert.True(world.TryReadGauge(out var payload));
        return Assert.IsType<ScholarGauge>(payload.Scholar);
    }

    [Fact]
    public void ReservesAetherflowAndSkipsDissipationBeforeIncomingHighRaidwideAndPreMitigatesTankBuster()
    {
        var tank = Ally(FirstAlly, 2, 100, 4);
        var timeline = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [new TimelineBurstWindow(0, 25_000, TimelineBurstMode.Allowed)],
            [
                new TimelineEncounterEvent("tb-1", 1_000, 9001, "Buster", 2_500, 3_500,
                    TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High),
                new TimelineEncounterEvent("rw-1", 3_000, 9002, "Heavy Raidwide", 3_000, 6_000,
                    TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High)
            ]);
        var world = World(100, tank);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 0 });
        world.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } });

        var run = Run(world, 4_500, mitigate: true, heal: true, timeline: new StaticCombatTimeline(timeline));

        Assert.Contains(run, a => a.ActualId == 7434u && a.TargetObjectId == tank.ObjectId);
        Assert.Contains(run, a => a.ActualId == 188u);
        Assert.DoesNotContain(run, a => a.ActualId == 3587u);
        Assert.True(run.Count(a => a.ActualId == 167u) <= 2, "Expected at least 1 Aetherflow stack reserved for incoming High raidwide.");
    }

    [Fact]
    public void AutoKeepsAllAetherflowDuringBurstDowntimeAndFightEndUnlessOptedOut()
    {
        var healthyTank = Ally(FirstAlly, 2, 100, 5);
        var timeline = new TimelineSchedule(60_000, [new(30_000, 40_000, TimelineWindowFlags.Untargetable)], [], [], []);
        InRotation(World(100, healthyTank), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;
            var cooldowns = new Dictionary<string, long>
            {
                ["aetherflow"] = 40_000,
                ["chain-stratagem"] = 110_000,
                ["excogitation"] = 30_000,
                ["recitation"] = 60_000,
                ["protraction"] = 60_000,
                ["lustrate"] = 30_000,
                ["dissipation"] = 30_000
            };

            CombatFrame Frame(ScholarGauge gauge) => BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [healthyTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 12_000, 1)],
                gauge: gauge,
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: cooldowns);

            // 连环计爆发、停手前与终战前都不应抢消耗治疗资源。
            Assert.False(ui.ContractSettings["quick-energy-drain"].Bool);
            foreach (var stacks in new byte[] { 1, 2, 3 })
            {
                var frame = Frame(new ScholarGauge(stacks, 0, 0, ScholarDismissedFairy.None) { HasPet = true });
                foreach (var elapsedMs in new[] { 5_000, 29_000, 59_000 })
                {
                    var at = frame with { Encounter = frame.Encounter with { CombatElapsedMs = elapsedMs } };
                    Assert.NotEqual(ScholarActions.EnergyDrain.Key, rotation.Resolve(at, ogcdKey, epoch).Intent.ActionKey);
                }
            }

            // 把「能量吸收保留以太」切到关闭后恢复纯输出倾泻（自动治疗仍开着）。
            Assert.True(ui.SetControl("aetherflow-reserve", SettingValue.FromOptionKey("off")));
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var dpsMode = rotation.Resolve(Frame(new ScholarGauge(1, 0, 0, ScholarDismissedFairy.None) { HasPet = true }), ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, dpsMode.Outcome);
            Assert.Equal(ScholarActions.EnergyDrain.Key, dpsMode.Intent.ActionKey);
            return true;
        }, new StaticCombatTimeline(timeline));
    }

    [Fact]
    public void TankPressureProtectsAllStacksEvenDuringRefresh()
    {
        var pressuredTank = Ally(FirstAlly, 2, 60, 5);
        var emergencyTank = Ally(FirstAlly, 2, 40, 5);
        InRotation(World(100, pressuredTank), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;
            var cooldowns = new Dictionary<string, long>
            {
                ["aetherflow"] = 3_000,
                ["chain-stratagem"] = 110_000,
                ["excogitation"] = 30_000,
                ["recitation"] = 60_000,
                ["protraction"] = 60_000,
                ["lustrate"] = 30_000,
                ["dissipation"] = 30_000
            };

            CombatFrame Frame(PartyMemberSnapshot ally, ScholarGauge gauge) => BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [ally],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 12_000, 1)],
                gauge: gauge,
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: cooldowns);

            // 即使以太超流即将刷新，坦克低血且治疗技能冷却中也保留全部层数。
            var lowTank = rotation.Resolve(Frame(pressuredTank, new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true }), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, lowTank.Intent.ActionKey);

            var fullStacks = rotation.Resolve(Frame(pressuredTank, new ScholarGauge(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true }), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, fullStacks.Intent.ActionKey);

            // 坦克 40% 且治疗技能都在冷却：3 颗全部留给急救，不抢打能量吸收。
            var emergency = rotation.Resolve(Frame(emergencyTank, new ScholarGauge(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true }), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, emergency.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void AutoDrainWindowScalesWithGcdAndUncommittedStacks()
    {
        var healthyTank = Ally(FirstAlly, 2, 100, 5);
        InRotation(World(100, healthyTank), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;
            CombatFrame Frame(byte stacks, long cooldownMs) => BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [healthyTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new ScholarGauge(stacks, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new() { ["aetherflow"] = cooldownMs, ["chain-stratagem"] = 110_000, ["dissipation"] = 30_000 });

            foreach (var (stacks, gcdMs, windowMs) in new (byte, int, int)[] { (1, 2_500, 5_000), (2, 2_500, 6_000), (3, 2_500, 8_500), (3, 2_100, 7_300) })
            {
                var frame = Frame(stacks, windowMs);
                var window = frame.ExecutionWindow with { GcdDurationMs = gcdMs };
                var justBefore = Frame(stacks, windowMs + 1) with { ExecutionWindow = window };
                Assert.NotEqual(ScholarActions.EnergyDrain.Key, rotation.Resolve(justBefore, ogcdKey, epoch).Intent.ActionKey);
                var atBoundary = rotation.Resolve(frame with { ExecutionWindow = window }, ogcdKey, epoch);
                Assert.Equal(ResolverOutcome.Execute, atBoundary.Outcome);
                Assert.Equal(ScholarActions.EnergyDrain.Key, atBoundary.Intent.ActionKey);
            }

            // 已提交的生命活性法尚未回写量谱，按 2 颗可用豆计算窗口。
            var pending = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, ScholarActions.Lustrate.Key, ScholarActions.Lustrate.CanonicalId,
                1, FirstAlly, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var inFlight = Frame(3, 8_000) with { ExecutionHistory = new(new[] { pending }) };
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, rotation.Resolve(inFlight, ogcdKey, epoch).Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void QuickEnergyDrainSpendsOutsideBurstAndReturnsToSelectedReserveWhenDisabled()
    {
        InRotation(World(), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;
            CombatFrame Frame(byte stacks) => BuildScholarResolveFrame(
                rotation.ActionCatalog, [], [Hostile(Enemy, 10, dummy: true).Snapshot], [],
                new ScholarGauge(stacks, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: false, canSubmitOgcd: true,
                cooldownsMs: new() { ["aetherflow"] = 40_000, ["chain-stratagem"] = 90_000, ["dissipation"] = 30_000 });

            foreach (var mode in new[] { "auto", "one", "off" })
            {
                Assert.True(ui.SetControl("aetherflow-reserve", SettingValue.FromOptionKey(mode)));
                Assert.True(ui.SetControl("quick-energy-drain", SettingValue.FromBool(true)));
                ui.PublishFrame();
                rotation.SettingsValues = ui.ContractSettings;
                foreach (var stacks in new byte[] { 3, 2, 1 })
                {
                    var drain = rotation.Resolve(Frame(stacks), ogcdKey, epoch);
                    Assert.Equal(ResolverOutcome.Execute, drain.Outcome);
                    Assert.Equal(ScholarActions.EnergyDrain.Key, drain.Intent.ActionKey);
                }
                Assert.NotEqual(ScholarActions.EnergyDrain.Key, rotation.Resolve(Frame(0), ogcdKey, epoch).Intent.ActionKey);

                Assert.True(ui.SetControl("quick-energy-drain", SettingValue.FromBool(false)));
                ui.PublishFrame();
                rotation.SettingsValues = ui.ContractSettings;
                Assert.Equal(mode, ui.ContractSettings["aetherflow-reserve"].Text);
                Assert.NotEqual(ScholarActions.EnergyDrain.Key, rotation.Resolve(Frame(1), ogcdKey, epoch).Intent.ActionKey);
            }
            return true;
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AutoAndQuickEnergyDrainYieldToHealingAndProtectRaisedPlayers(bool quick)
    {
        var ally = Ally(FirstAlly, 2, 100, 5) with { JobId = JobId.Bard, Role = JobRole.RangedDps };
        InRotation(World(100, ally), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.True(ui.SetControl("quick-energy-drain", SettingValue.FromBool(quick)));
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var cooldowns = new Dictionary<string, long>
            {
                ["aetherflow"] = 3_000, ["chain-stratagem"] = 90_000, ["dissipation"] = 30_000,
                ["recitation"] = 30_000, ["whispering-dawn"] = 30_000, ["fey-blessing"] = 30_000,
                ["excogitation"] = 30_000, ["protraction"] = 30_000, ["sacred-soil"] = 30_000
            };
            CombatFrame Frame(PartyMemberSnapshot[] allies, params StatusSnapshot[] statuses) => BuildScholarResolveFrame(
                rotation.ActionCatalog, allies, [Hostile(Enemy, 10, dummy: true).Snapshot], statuses,
                new ScholarGauge(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: false, canSubmitOgcd: true, cooldownsMs: cooldowns);
            ActionCatalogKey Pick(CombatFrame frame) => rotation.Resolve(frame, ogcdKey, combat.Snapshot.Epoch).Intent.ActionKey;

            // 复活保护中即使血量已抬满也不消耗豆子，队友进入治疗范围才影响决策。
            var selfRaised = new StatusSnapshot(1, 418, 1, 4_000, 1);
            var allyRaised = new StatusSnapshot(FirstAlly, 418, FirstAlly, 4_000, 1);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, Pick(Frame([ally], selfRaised)));
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, Pick(Frame([ally], allyRaised)));
            Assert.Equal(ScholarActions.EnergyDrain.Key, Pick(Frame([ally with { PositionYalms = new Vector3(50, 0, 0) }], allyRaised)));

            // 复活保护已消失，血线仍低时单奶、团奶优先。治疗能力技冷却中也不能抢豆。
            var injured = ally with { CurrentHp = 40 };
            PartyMemberSnapshot[] group = [ally with { CurrentHp = 68 }, Ally(FirstAlly + 1, 3, 68, 6), Ally(FirstAlly + 2, 4, 68, 7)];
            Assert.Equal(ScholarActions.Lustrate.Key, Pick(Frame([injured])));
            Assert.Equal(ScholarActions.Indomitability.Key, Pick(Frame(group)));
            cooldowns["lustrate"] = 20_000;
            cooldowns["indomitability"] = 20_000;
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, Pick(Frame([injured])));
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, Pick(Frame(group)));
            var healthy = Frame([ally]);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, Pick(healthy with { Player = healthy.Player with { CurrentHp = 50 } }));
            var tank = Ally(FirstAlly, 2, 95, 5) with { JobId = JobId.DarkKnight };
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, Pick(Frame([tank], new StatusSnapshot(FirstAlly, 811, FirstAlly, 8_000, 1))));
            Assert.Equal(ScholarActions.EnergyDrain.Key, Pick(healthy));
            return true;
        });
    }

    [Fact]
    public void ReserveSettingIsIndependentFromAutoHealAndSupportsOneStackMode()
    {
        var pressuredTank = Ally(FirstAlly, 2, 60, 5);
        var emergencyTank = Ally(FirstAlly, 2, 40, 5);
        InRotation(World(100, pressuredTank), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;
            var cooldowns = new Dictionary<string, long>
            {
                ["aetherflow"] = 40_000,
                ["chain-stratagem"] = 110_000,
                ["excogitation"] = 30_000,
                ["recitation"] = 60_000,
                ["protraction"] = 60_000,
                ["lustrate"] = 30_000,
                ["dissipation"] = 30_000
            };

            CombatFrame Frame(PartyMemberSnapshot ally, ScholarGauge gauge) => BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [ally],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 12_000, 1)],
                gauge: gauge,
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: cooldowns);

            // 关闭自动治疗后，默认「自动」储备仍独立生效：坦克 60% 时 2 颗全部留给治疗。
            Assert.True(ui.SetControl("heal", SettingValue.FromBool(false)));
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var autoWhileHealOff = rotation.Resolve(Frame(pressuredTank, new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true }), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, autoWhileHealOff.Intent.ActionKey);

            // 切到「保留 1 颗」：不随濒危加码，2 颗时允许泄 1 颗、1 颗时不再泄。
            Assert.True(ui.SetControl("aetherflow-reserve", SettingValue.FromOptionKey("one")));
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var oneModeEmergency = rotation.Resolve(Frame(emergencyTank, new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true }), ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, oneModeEmergency.Outcome);
            Assert.Equal(ScholarActions.EnergyDrain.Key, oneModeEmergency.Intent.ActionKey);
            var oneModeLastStack = rotation.Resolve(Frame(emergencyTank, new ScholarGauge(1, 0, 0, ScholarDismissedFairy.None) { HasPet = true }), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, oneModeLastStack.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void PressureRefreshesAetherflowOverReserveInsteadOfIdling()
    {
        var pressuredTank = Ally(FirstAlly, 2, 60, 5);
        var healthyTank = Ally(FirstAlly, 2, 100, 5);
        var emergencyTank = Ally(FirstAlly, 2, 40, 5);
        InRotation(World(100, pressuredTank), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;
            var cooldowns = new Dictionary<string, long>
            {
                ["chain-stratagem"] = 110_000,
                ["excogitation"] = 30_000,
                ["recitation"] = 60_000,
                ["protraction"] = 60_000,
                ["lustrate"] = 30_000,
                ["dissipation"] = 30_000
            };

            CombatFrame Frame(PartyMemberSnapshot ally, ScholarGauge gauge) => BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [ally],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 12_000, 1)],
                gauge: gauge,
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: cooldowns);

            // 坦克 60% 且以太超流已转好、当前 2 颗（等于储备）：提前续到 3 层，而不是让冷却空转。
            var pressureRefresh = rotation.Resolve(Frame(pressuredTank, new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true }), ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, pressureRefresh.Outcome);
            Assert.Equal(ScholarActions.Aetherflow.Key, pressureRefresh.Intent.ActionKey);

            // 坦克 40% 且当前 2 颗（低于 3 颗急救储备）：同样先续满 3 层。
            var emergencyRefresh = rotation.Resolve(Frame(emergencyTank, new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true }), ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, emergencyRefresh.Outcome);
            Assert.Equal(ScholarActions.Aetherflow.Key, emergencyRefresh.Intent.ActionKey);

            // 健康且以太超流已转好：仍先把最后一颗交给能量吸收再续，避免浪费输出层数。
            var healthyRefresh = rotation.Resolve(Frame(healthyTank, new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true }), ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, healthyRefresh.Outcome);
            Assert.Equal(ScholarActions.EnergyDrain.Key, healthyRefresh.Intent.ActionKey);
            return true;
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReserveConsidersAetherflowCooldownAgainstIncomingHighDamage(bool quick)
    {
        var healthyTank = Ally(FirstAlly, 2, 100, 5);
        var timeline = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [
                new TimelineEncounterEvent("rw-1", 5_000, 9002, "Raidwide", 1_000, 8_000,
                    TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High)
            ]);
        InRotation(World(100, healthyTank), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.True(ui.SetControl("quick-energy-drain", SettingValue.FromBool(quick)));
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            CombatFrame Frame(ScholarGauge gauge, long aetherflowCooldownMs, EntitySnapshot? enemy = null) => BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [healthyTank],
                enemies: [enemy ?? Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 12_000, 1)],
                gauge: gauge,
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new()
                {
                    ["aetherflow"] = aetherflowCooldownMs,
                    ["chain-stratagem"] = 110_000,
                    ["excogitation"] = 30_000,
                    ["recitation"] = 60_000,
                    ["protraction"] = 60_000,
                    ["lustrate"] = 30_000,
                    ["dissipation"] = 30_000
                });

            // 8 秒后 High 团伤（超过 5 秒，不会触发野战治疗阵抢插槽）；以太超流 2 秒后就转好：不需要提前多留，2 颗时可直接泄 1 颗。
            var soonRefresh = rotation.Resolve(Frame(new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true }, 2_000), ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, soonRefresh.Outcome);
            Assert.Equal(ScholarActions.EnergyDrain.Key, soonRefresh.Intent.ActionKey);

            // 8 秒后团伤，刷新后不足 1.5 秒的补豆余量时不再清豆。
            var full = new ScholarGauge(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true };
            Assert.Equal(ScholarActions.EnergyDrain.Key, rotation.Resolve(Frame(full, 6_500), ogcdKey, epoch).Intent.ActionKey);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, rotation.Resolve(Frame(full, 6_501), ogcdKey, epoch).Intent.ActionKey);
            var farRefreshBlocked = rotation.Resolve(Frame(new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true }, 40_000), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, farRefreshBlocked.Intent.ActionKey);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, rotation.Resolve(Frame(full, 40_000), ogcdKey, epoch).Intent.ActionKey);

            // 团伤只剩 500ms 时不要再补野战治疗阵，也不能提前清豆。实际读条优先于时间轴。
            var imminent = Frame(full, 2_000);
            var lastMoment = imminent with { Encounter = imminent.Encounter with { CombatElapsedMs = 12_500 } };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(lastMoment, ogcdKey, epoch).Outcome);
            var liveBoss = HostileWithHp(Enemy, 10, 100_000, 100_000, isBoss: true).Snapshot with
            {
                IsCasting = true, CastActionId = 9002, CastRemainingMs = 500
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(Frame(full, 2_000, liveBoss), ogcdKey, epoch).Outcome);
            return true;
        }, new StaticCombatTimeline(timeline));
    }

    [Fact]
    public void AutoHoldsStacksUntilRefreshRegardlessOfFairyAndMana()
    {
        var healthyTank = Ally(FirstAlly, 2, 100, 5);
        InRotation(World(100, healthyTank), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;
            var cooldowns = new Dictionary<string, long>
            {
                ["aetherflow"] = 40_000,
                ["chain-stratagem"] = 110_000,
                ["excogitation"] = 30_000,
                ["recitation"] = 60_000,
                ["protraction"] = 60_000,
                ["lustrate"] = 30_000,
                ["dissipation"] = 30_000
            };

            CombatFrame Frame(ScholarGauge gauge, uint mp = 10_000, params StatusSnapshot[] extraStatuses)
            {
                var statuses = new List<StatusSnapshot>
                {
                    new(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 12_000, 1)
                };
                statuses.AddRange(extraStatuses);
                var frame = BuildScholarResolveFrame(
                    rotation.ActionCatalog,
                    allies: [healthyTank],
                    enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                    statuses: statuses.ToArray(),
                    gauge: gauge,
                    canSubmitGcd: false,
                    canSubmitOgcd: true,
                    cooldownsMs: cooldowns);
                return frame with { Player = frame.Player with { CurrentMp = mp } };
            }

            // 距刷新尚远时，妖精与蓝量状态不影响全部留豆。
            var normal = rotation.Resolve(Frame(new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true }), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, normal.Intent.ActionKey);

            // 小仙女缺席（非炽天/非炽天附体）：保留 2 颗，不再倾泻。
            var noFairy = rotation.Resolve(Frame(new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = false }), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, noFairy.Intent.ActionKey);

            // 炽天在场也不提前倾泻。
            var seraph = rotation.Resolve(Frame(new ScholarGauge(2, 0, 15_000, ScholarDismissedFairy.None) { HasPet = false }), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, seraph.Intent.ActionKey);

            // 转化期间妖精不在场：保留 2 颗。
            var dissipation = rotation.Resolve(Frame(
                new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = false },
                extraStatuses: new StatusSnapshot(1, ScholarJobFacts.DissipationStatus, 1, 20_000, 1)), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, dissipation.Intent.ActionKey);

            // 蓝量低于或超过 40% 时均保留，临近刷新且队伍健康才清豆。
            var lowMana = rotation.Resolve(Frame(new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true }, mp: 3_500), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, lowMana.Intent.ActionKey);
            var enoughMana = rotation.Resolve(Frame(new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true }, mp: 4_100), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, enoughMana.Intent.ActionKey);
            cooldowns["aetherflow"] = 3_000;
            var refresh = rotation.Resolve(Frame(new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = false }, mp: 3_500), ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, refresh.Outcome);
            Assert.Equal(ScholarActions.EnergyDrain.Key, refresh.Intent.ActionKey);
            return true;
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReserveConsidersCooldownForIncomingTankBusterAndLiveCast(bool quick)
    {
        var tank = Ally(FirstAlly, 2, 100, 5);
        var timeline = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [
                new TimelineEncounterEvent("tb-1", 6_000, 9001, "Tank Buster", 1_000, 2_000,
                    TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High)
            ]);
        var bossSnapshot = HostileWithHp(Enemy, 10, 100_000, 100_000, isBoss: true).Snapshot with
        {
            CurrentTargetObjectId = tank.ObjectId
        };
        var liveBoss = bossSnapshot with
        {
            IsCasting = true,
            CastActionId = 9001,
            CastRemainingMs = 3_000,
            CastTargetObjectId = tank.ObjectId,
            IsCastInterruptible = false
        };

        InRotation(World(100, tank), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.True(ui.SetControl("quick-energy-drain", SettingValue.FromBool(quick)));
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            CombatFrame Frame(ScholarGauge gauge, long aetherflowCooldownMs, EntitySnapshot enemy) => BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [tank],
                enemies: [enemy],
                statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 12_000, 1)],
                gauge: gauge,
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new()
                {
                    ["aetherflow"] = aetherflowCooldownMs,
                    ["chain-stratagem"] = 110_000,
                    ["excogitation"] = 30_000,
                    ["recitation"] = 60_000,
                    ["protraction"] = 60_000,
                    ["lustrate"] = 30_000,
                    ["dissipation"] = 30_000
                });

            // 时间轴死刑 3 秒后落地；以太超流 1.5 秒后就转好 → 不需要多留，2 颗时可泄 1 颗。
            var soonRefresh = rotation.Resolve(Frame(new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true }, 1_500, bossSnapshot), ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, soonRefresh.Outcome);
            Assert.Equal(ScholarActions.EnergyDrain.Key, soonRefresh.Intent.ActionKey);

            // 以太超流无法提前 1.5 秒刷新时，即使满层也要全留。
            var full = new ScholarGauge(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true };
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, rotation.Resolve(Frame(full, 1_501, bossSnapshot), ogcdKey, epoch).Intent.ActionKey);
            var farRefreshBlocked = rotation.Resolve(Frame(new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true }, 40_000, bossSnapshot), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, farRefreshBlocked.Intent.ActionKey);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, rotation.Resolve(Frame(full, 40_000, bossSnapshot), ogcdKey, epoch).Intent.ActionKey);

            // 时间轴死刑已经结束，只剩活体读条。3 秒后命中，2 秒后刷新，留给补豆的时间不足。
            var live = Frame(full, 2_000, liveBoss);
            var liveCastBlocked = rotation.Resolve(live with { Encounter = live.Encounter with { CombatElapsedMs = 20_000 } }, ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, liveCastBlocked.Intent.ActionKey);

            // 距死刑落地只剩 500ms，时间轴和活体读条都继续保护治疗资源。
            var imminent = Frame(full, 1_000, bossSnapshot);
            var lastMoment = imminent with { Encounter = imminent.Encounter with { CombatElapsedMs = 7_500 } };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(lastMoment, ogcdKey, epoch).Outcome);
            var lastCast = Frame(full, 1_000, liveBoss with { CastRemainingMs = 500 });
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(lastCast, ogcdKey, epoch).Outcome);
            return true;
        }, new StaticCombatTimeline(timeline));
    }

    [Fact]
    public void RealDamagePressureUsesAutoHealAndRestrictsEnergyDrain()
    {
        var tank = Ally(FirstAlly, 2, 100, 5);
        var ally2 = Ally(FirstAlly + 1, 3, 100, 6);
        var ally3 = Ally(FirstAlly + 2, 4, 100, 7);
        var world = World(100, tank, ally2, ally3);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 0 });
        world.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } });
        Assert.True(world.ApplyDamage(tank.ObjectId, 40));
        Assert.True(world.ApplyDamage(ally2.ObjectId, 40));
        Assert.True(world.ApplyDamage(ally3.ObjectId, 40));

        InRotation(world, mitigate: false, heal: true, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 6_000; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts, attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            var attempts = combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
            // 3 名队员 60% 时先抬血，恢复健康后才允许在刷新前使用能量吸收。
            var firstHeal = attempts.First(a => a.ActualId is 185u or 186u or 188u or 189u or 3583u or 7434u or 16537u or 16543u or 37013u);
            Assert.DoesNotContain(attempts, a => a.ActualId == 167u && a.SubmittedAtMs <= firstHeal.SubmittedAtMs);
            Assert.True(attempts.Count(a => a.ActualId == 167u) <= 2,
                string.Join(", ", attempts.Select(a => $"{a.ActualId}@{a.SubmittedAtMs}:{a.TargetObjectId}")));
            return true;
        });
    }

    [Fact]
    public void SageShieldPreventsOverwritingWithAdloquiumAndSuccor()
    {
        var singleTank = Ally(FirstAlly, 2, 50, 4);
        var singleWorld = World(100, singleTank);
        singleWorld.SetStatuses(new[] { new StatusSnapshot(singleTank.ObjectId, 2607, FirstAlly + 1, 15_000, 1) });

        var singleRun = Run(singleWorld, 3_000, heal: true);

        Assert.DoesNotContain(singleRun, a => a.ActualId == 185u && a.TargetObjectId == singleTank.ObjectId);
        Assert.Contains(singleRun, a => a.ActualId == 190u && a.TargetObjectId == singleTank.ObjectId);

        PartyMemberSnapshot[] groupAllies =
        [
            Ally(FirstAlly, 2, 60, 4),
            Ally(FirstAlly + 1, 3, 60, 5),
            Ally(FirstAlly + 2, 4, 60, 6)
        ];
        var groupWorld = World(100, groupAllies);
        groupWorld.SetStatuses(new[] { new StatusSnapshot(groupWorld.Player.ObjectId, 2609, FirstAlly + 3, 15_000, 1) });

        var groupRun = Run(groupWorld, 3_000, heal: true);

        Assert.DoesNotContain(groupRun, a => a.ActualId is 186u or 37013u);

        var emergencyWorld = World(100, groupAllies);
        emergencyWorld.SetStatuses(new[]
        {
            new StatusSnapshot(emergencyWorld.Player.ObjectId, 2609, FirstAlly + 3, 15_000, 1),
            new StatusSnapshot(emergencyWorld.Player.ObjectId, 792, emergencyWorld.Player.ObjectId, 10_000, 1)
        });

        var emergencyRun = Run(emergencyWorld, 3_000, heal: true);

        Assert.Contains(emergencyRun, a => a.ActualId is 186u or 37013u);
    }

    [Fact]
    public void WalkingDeadPrioritizesEmergencyHealWhileLivingDeadHoldsCoreSingleHeals()
    {
        var wdTank = Ally(FirstAlly, 2, 60, 4) with { JobId = JobId.DarkKnight };
        var wdWorld = World(100, wdTank);
        wdWorld.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true } });
        wdWorld.SetStatuses(new[] { new StatusSnapshot(wdTank.ObjectId, 811, wdTank.ObjectId, 8_000, 1) });

        var wdRun = Run(wdWorld, 4_500, heal: true);

        Assert.Contains(wdRun, a => a.ActualId is 7434u or 189u && a.TargetObjectId == wdTank.ObjectId);

        var ldTank = Ally(FirstAlly, 2, 20, 4) with { JobId = JobId.DarkKnight };
        var ldWorld = World(100, ldTank);
        ldWorld.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true } });
        ldWorld.SetStatuses(new[] { new StatusSnapshot(ldTank.ObjectId, 810, ldTank.ObjectId, 8_000, 1) });

        var ldRun = Run(ldWorld, 4_500, mitigate: true, heal: true);

        Assert.DoesNotContain(ldRun, a => a.ActualId is 7434u or 189u or 185u or 190u && a.TargetObjectId == ldTank.ObjectId);
    }

    [Fact]
    public void DungeonTrashHoldsSacredSoilWhileMovingAndPlacesOnceSettled()
    {
        var timeline = new TimelineSchedule(
            30_000,
            [],
            [],
            [],
            [],
            [
                new TimelineEncounterEvent("rw-1", 1_000, 9002, "Trash AoE", 4_000, 8_000,
                    TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High)
            ]);
        var world = World();
        world.SetEncounter(world.Encounter with { IsDungeon = true, InBossBattle = false, CombatElapsedMs = 0 });
        world.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } });
        world.SetEntities(new[] { Self(), HostileWithHp(Enemy, 3, 100_000, 100_000) });

        var soilTimes = InRotation(world, mitigate: true, heal: true, (host, combat, _) =>
        {
            combat.IsEnabled = true;
            world.SetPlayer(world.Player with { IsMoving = true });
            for (var elapsed = 0; elapsed < 1_500; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.DoesNotContain(combat.Snapshot.Attempts, a => a.ActualId == 188u);

            world.SetPlayer(world.Player with { IsMoving = false });
            for (var elapsed = 0; elapsed < 700; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.DoesNotContain(combat.Snapshot.Attempts, a => a.ActualId == 188u);

            for (var elapsed = 0; elapsed < 2_500; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, world.LastFailureActionId);
            return combat.Snapshot.Attempts
                .Where(a => a.ActualId == 188u && a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted)
                .Select(a => a.SubmittedAtMs)
                .ToArray();
        }, new StaticCombatTimeline(timeline));

        Assert.NotEmpty(soilTimes);
    }

    [Fact]
    public void DyingDungeonPackHoldsChainStratagemDissipationSeraphAndDotWhileBossAndDisabledToggleCastNormally()
    {
        var trashWorld = World();
        trashWorld.SetEncounter(trashWorld.Encounter with { IsDungeon = true, InBossBattle = false, CombatElapsedMs = 0 });
        trashWorld.SetEntities(new[] { Self(), HostileWithHp(Enemy, 3, 240_000, 1_000_000) });

        var trashRun = Run(trashWorld, 4_500, burstEnabled: true);

        Assert.DoesNotContain(trashRun, a => a.ActualId == 7436u);
        Assert.DoesNotContain(trashRun, a => a.ActualId == 3587u);
        Assert.DoesNotContain(trashRun, a => a.ActualId == 16540u);
        Assert.Contains(trashRun, a => a.ActualId == 25865u && a.TargetObjectId == Enemy);

        var bossWorld = World();
        bossWorld.SetEncounter(bossWorld.Encounter with { IsDungeon = true, InBossBattle = true, CombatElapsedMs = 0 });
        bossWorld.SetEntities(new[] { Self(), HostileWithHp(Enemy, 3, 240_000, 1_000_000, isBoss: true) });

        var bossRun = Run(bossWorld, 4_500, burstEnabled: true);

        Assert.Contains(bossRun, a => a.ActualId == 7436u && a.TargetObjectId == Enemy);
        Assert.Contains(bossRun, a => a.ActualId == 16540u && a.TargetObjectId == Enemy);

        var disabledWorld = World();
        disabledWorld.SetEncounter(disabledWorld.Encounter with { IsDungeon = true, InBossBattle = false, CombatElapsedMs = 0 });
        disabledWorld.SetEntities(new[] { Self(), HostileWithHp(Enemy, 3, 240_000, 1_000_000) });

        var disabledRun = Run(disabledWorld, 4_500, burstEnabled: true, dungeonSaveBurst: false);

        Assert.Contains(disabledRun, a => a.ActualId == 7436u && a.TargetObjectId == Enemy);
        Assert.Contains(disabledRun, a => a.ActualId == 16540u && a.TargetObjectId == Enemy);

        InRotation(World(), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var states = rotation.ActionCatalog.Entries.Select(entry => default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key,
                Availability = Availability.Available,
                CanonicalId = entry.CanonicalId,
                ResolvedId = entry.CanonicalId,
                IsUnlocked = true,
                IsOffCooldown = entry.Key.Value is not ("sacred-soil" or "expedient" or "fey-illumination" or "seraphism"),
                IsUsable = entry.Key.Value is not ("sacred-soil" or "expedient" or "fey-illumination" or "seraphism"),
                IsResourceSufficient = true
            }).ToArray();

            var dyingTrash = HostileWithHp(Enemy, 3, 240_000, 1_000_000).Snapshot;
            var baseFrame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = new PlayerSnapshot(
                    1, JobId.Scholar, 100, Vector3.Zero, 0f,
                    100_000, 100_000, 10_000, 10_000,
                    IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                    IsDead: false, InCombat: true, CurrentTargetObjectId: Enemy)
                {
                    HitboxRadiusYalms = 0.5f
                },
                CurrentTarget = new(Enemy),
                Encounter = default(EncounterSnapshot) with { IsDungeon = true, InBossBattle = false },
                Entities = new[] { Self().Snapshot, dyingTrash },
                JobGauge = new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 50, 0, ScholarDismissedFairy.None) { HasPet = true } },
                ActionStates = states
            };

            var multiHit = new MitigationRequest(0, 0, 4_000) { MarkerKind = DamageMarkerKind.MultiHitStack, MarkerTargetObjectId = 1 };
            Assert.Null(rotation.ResolveMitigation(baseFrame, multiHit, combat.Snapshot.Epoch));

            var bossFrame = baseFrame with
            {
                Encounter = default(EncounterSnapshot) with { IsDungeon = true, InBossBattle = true }
            };
            var bossMitigation = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(bossFrame, multiHit, combat.Snapshot.Epoch));
            Assert.Equal("summon-seraph", bossMitigation.ActionKey.Value);
            return true;
        });
    }

    [Theory]
    [InlineData(CombatDutyMode.Auto)]
    [InlineData(CombatDutyMode.Casual)]
    public void DungeonPresetRestoresHealingReserveAfterHighEndAndQuickDrain(CombatDutyMode mode)
    {
        InRotation(World(), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var frame = BuildScholarResolveFrame(
                rotation.ActionCatalog, [], [Hostile(Enemy, 5, dummy: false).Snapshot],
                [new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 12_000, 1)],
                new ScholarGauge(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: false, canSubmitOgcd: true,
                cooldownsMs: new() { ["aetherflow"] = 40_000, ["chain-stratagem"] = 90_000, ["dissipation"] = 30_000 });
            frame = frame with { Encounter = frame.Encounter with { DutyMode = mode, IsHighEndDuty = false, IsDungeon = true, InBossBattle = true } };

            ActionCatalogKey Pick()
            {
                ui.PublishFrame();
                rotation.SettingsValues = ui.ContractSettings;
                return rotation.Resolve(frame, ogcd, combat.Snapshot.Epoch).Intent.ActionKey;
            }

            // 相同的日常副本爆发窗口，初始和重新应用日常预设都留豆，手动开关可覆盖。
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, Pick());
            Assert.True(ui.ApplyPreset("preset.high_end"));
            Assert.Equal(ScholarActions.EnergyDrain.Key, Pick());
            Assert.True(ui.SetControl("quick-energy-drain", SettingValue.FromBool(true)));
            Assert.True(ui.ApplyPreset("preset.dungeon"));
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, Pick());
            Assert.True(ui.SetControl("quick-energy-drain", SettingValue.FromBool(true)));
            Assert.Equal(ScholarActions.EnergyDrain.Key, Pick());
            return true;
        });
    }

    [Fact]
    public void ScholarDualPresetsAndLightweightContextReadsWorkWithoutThrowing()
    {
        InRotation(World(), mitigate: true, heal: true, (_, _, _) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            Assert.Contains(ui.Definition.Presets, p => p.Key == "preset.high_end");
            Assert.Contains(ui.Definition.Presets, p => p.Key == "preset.dungeon");

            Assert.True(ui.SetControl("quick-energy-drain", SettingValue.FromBool(true)));
            Assert.True(ui.ApplyPreset("preset.high_end"));
            ui.PublishFrame();
            Assert.False(ui.ContractSettings["heal"].Bool);
            Assert.False(ui.ContractSettings["quick-energy-drain"].Bool);
            Assert.False(ui.ContractSettings.ContainsKey("esuna"));
            Assert.Equal("off", ui.ContractSettings["aetherflow-reserve"].Text);

            Assert.True(ui.SetControl("quick-energy-drain", SettingValue.FromBool(true)));
            Assert.True(ui.ApplyPreset("preset.dungeon"));
            ui.PublishFrame();
            Assert.True(ui.ContractSettings["heal"].Bool);
            Assert.False(ui.ContractSettings["quick-energy-drain"].Bool);
            Assert.False(ui.ContractSettings.ContainsKey("esuna"));
            Assert.Equal("auto", ui.ContractSettings["aetherflow-reserve"].Text);
            return true;
        });

        var entryAsmPath = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder, $"{PackageFolder}.dll");
        var entryAsm = AssemblyLoadContext.Default.LoadFromAssemblyPath(entryAsmPath);
        var pkgType = entryAsm.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var pkg = (IRoutinePackage)Activator.CreateInstance(pkgType)!;
        var info = Assert.Single(pkg.GetRotations());
        var frozen = pkg.CreateRotation(info.RotationId).Freeze();

        var states = frozen.ActionCatalog.Entries.Select(entry => default(ActionStateSnapshot) with
        {
            ActionKey = entry.Key,
            Availability = Availability.Available,
            CanonicalId = entry.CanonicalId,
            ResolvedId = entry.CanonicalId,
            IsUnlocked = true,
            IsOffCooldown = true,
            IsUsable = true,
            IsResourceSufficient = true
        }).ToArray();

        var frame = default(CombatFrame) with
        {
            Header = new(500, 1, 1),
            Player = new PlayerSnapshot(
                1, JobId.Scholar, 100, Vector3.Zero, 0f,
                100_000, 100_000, 10_000, 10_000,
                IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                IsDead: false, InCombat: true, CurrentTargetObjectId: Enemy)
            {
                HitboxRadiusYalms = 0.5f
            },
            CurrentTarget = new(Enemy),
            Entities = new[] { Self().Snapshot, Hostile(Enemy, 3, dummy: true).Snapshot },
            JobGauge = new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } },
            ActionStates = states,
            ExecutionWindow = new ExecutionWindow(0, 2500, 0, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, true, true, false, false, false)
        };

        var emptyContext = new ResolverContext(1, default);
        var gcdResult = frozen.ResolverHandlers["Gcd:scholar-gcd"](frame, emptyContext);
        var ogcdResult = frozen.ResolverHandlers["Ogcd:scholar-ogcd"](frame, emptyContext);
        Assert.Equal(ResolverOutcome.Execute, gcdResult.Outcome);
        Assert.Equal(ResolverOutcome.Execute, ogcdResult.Outcome);
    }

    [Fact]
    public void SacredSoilCasterStatus1944SuppressesRedundantHotAndSacredSoil()
    {
        PartyMemberSnapshot[] hotAllies =
        [
            Ally(FirstAlly, 2, 75, 4),
            Ally(FirstAlly + 1, 3, 75, 5),
            Ally(FirstAlly + 2, 4, 75, 6)
        ];
        var hotWorld = World(100, hotAllies);
        hotWorld.SetEncounter(hotWorld.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        hotWorld.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } });
        hotWorld.SetStatuses([new StatusSnapshot(hotWorld.Player.ObjectId, AEAssist4.Jobs.Scholar.ScholarJobFacts.SacredSoilCasterStatus,
            hotWorld.Player.ObjectId, 12_000, 1)]);

        var hotRun = Run(hotWorld, 3_000, mitigate: true, heal: true);
        Assert.DoesNotContain(hotRun, a => a.ActualId == 188u);
        Assert.DoesNotContain(hotRun, a => a.ActualId == 16543u);

        PartyMemberSnapshot[] gcdAllies =
        [
            Ally(FirstAlly, 2, 60, 4),
            Ally(FirstAlly + 1, 3, 60, 5),
            Ally(FirstAlly + 2, 4, 60, 6)
        ];
        var gcdWorld = World(100, gcdAllies);
        gcdWorld.SetEncounter(gcdWorld.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        gcdWorld.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } });
        gcdWorld.SetStatuses([new StatusSnapshot(gcdWorld.Player.ObjectId, AEAssist4.Jobs.Scholar.ScholarJobFacts.SacredSoilCasterStatus,
            gcdWorld.Player.ObjectId, 12_000, 1)]);

        var gcdRun = Run(gcdWorld, 3_000, mitigate: false, heal: true);
        Assert.DoesNotContain(gcdRun, a => a.ActualId is 186u or 37013u);

        var timeline = new TimelineSchedule(
            30_000,
            [],
            [],
            [],
            [],
            [
                new TimelineEncounterEvent("rw-1", 1_000, 9002, "Raidwide", 3_000, 5_000,
                    TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High)
            ]);
        var threatWorld = World(100, hotAllies);
        threatWorld.SetEncounter(threatWorld.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        threatWorld.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } });
        threatWorld.SetStatuses([new StatusSnapshot(threatWorld.Player.ObjectId, AEAssist4.Jobs.Scholar.ScholarJobFacts.SacredSoilCasterStatus,
            threatWorld.Player.ObjectId, 12_000, 1)]);

        var threatRun = Run(threatWorld, 3_000, mitigate: true, heal: true, timeline: new StaticCombatTimeline(timeline));
        Assert.DoesNotContain(threatRun, a => a.ActualId == 188u);

        InRotation(World(100, hotAllies), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var states = rotation.ActionCatalog.Entries.Select(e => default(ActionStateSnapshot) with
            {
                ActionKey = e.Key,
                Availability = Availability.Available,
                CanonicalId = e.CanonicalId,
                ResolvedId = e.CanonicalId,
                IsUnlocked = true,
                IsUsable = true,
                IsOffCooldown = true,
                IsResourceSufficient = true
            }).ToArray();
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                AutoMitigationEnabled = true,
                Player = new PlayerSnapshot(1, JobId.Scholar, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000,
                    false, false, null, null, false, true, Enemy) { HitboxRadiusYalms = 0.5f },
                Statuses = new[] { new StatusSnapshot(1, AEAssist4.Jobs.Scholar.ScholarJobFacts.SacredSoilCasterStatus, 1, 12_000, 1) },
                JobGauge = new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } },
                ActionStates = states
            };
            var mit = rotation.ResolveMitigation(frame, new MitigationRequest(0, 0, 3_500), combat.Snapshot.Epoch);
            Assert.Null(mit);
            return true;
        });
    }

    [Fact]
    public void OptInPotionFiresInTwoMinuteChainWindowAndRespectsWeaveRoom()
    {
        var pack = JobCatalog.For(JobId.Scholar)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);

        var defaultWorld = World();
        defaultWorld.SetEncounter(defaultWorld.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        defaultWorld.Declare(potion);
        defaultWorld.SetPotionItemId(potion.ActionId);
        defaultWorld.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        var defaultRun = Run(defaultWorld, 8_000);
        Assert.DoesNotContain(defaultRun, a => a.ActualId == potion.ActionId);

        var enabledWorld = World();
        enabledWorld.SetEncounter(enabledWorld.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        enabledWorld.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } });
        enabledWorld.Declare(potion);
        enabledWorld.SetPotionItemId(potion.ActionId);
        enabledWorld.DeclareDamageModifiers([.. pack.World.DamageModifiers]);

        var enabledRun = InRotation(enabledWorld, mitigate: false, heal: true, (host, combat, _) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            ui.PublishFrame();
            host.MockFramework.TriggerFrame();

            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 8_000; elapsed += 100)
            {
                enabledWorld.Advance(100);
                enabledWorld.SetEncounter(enabledWorld.Encounter with { CombatElapsedMs = enabledWorld.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            Assert.Equal(0u, enabledWorld.LastFailureActionId);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        });

        Assert.Contains(enabledRun, a => a.ActualId == potion.ActionId);
        Assert.True(enabledWorld.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)enabledWorld.Player.ObjectId, out _));

        InRotation(World(), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;

            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var states = rotation.ActionCatalog.Entries.Select(entry => default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key,
                Availability = Availability.Available,
                CanonicalId = entry.CanonicalId,
                ResolvedId = entry.CanonicalId,
                IsUnlocked = true,
                IsOffCooldown = true,
                IsUsable = true,
                IsResourceSufficient = true,
                NativeAcceptedTargetObjectId = entry.TargetCompatibility == ActionTargetCompatibility.Hostile ? Enemy : null
            }).ToArray();

            var baseFrame = default(CombatFrame) with
            {
                Header = new(1_000, 1, 1),
                Encounter = new EncounterSnapshot(true, 1_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null),
                Player = new PlayerSnapshot(1, JobId.Scholar, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000,
                    false, false, null, null, false, true, Enemy) { HitboxRadiusYalms = 0.5f },
                CurrentTarget = new(Enemy),
                Entities = new[] { Self().Snapshot, Hostile(Enemy, 3, dummy: true).Snapshot },
                JobGauge = new(JobGaugeKind.Scholar, 1, null) { Scholar = new(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } },
                ActionStates = states
            };

            var tightWindow = baseFrame with
            {
                ExecutionWindow = new ExecutionWindow(0, 2_500, 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };
            var tightResult = rotation.Resolve(tightWindow, ogcdKey, combat.Snapshot.Epoch);
            Assert.NotEqual("potion", tightResult.Intent.ActionKey.Value);

            var openWindow = baseFrame with
            {
                AutoPotionEnabled = true,
                ExecutionWindow = new ExecutionWindow(0, 2_500, 1_200, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };
            var openResult = rotation.Resolve(openWindow, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, openResult.Outcome);
            Assert.Equal("potion", openResult.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void AetherflowPendingGuardsDissipationAndInFlightSpenderPreventsDoubleSpend()
    {
        var healthyTank = Ally(FirstAlly, 2, 100, 5);
        InRotation(World(100, healthyTank), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            // 1. 以太超流刚提交且进入 60s CD，量谱尚未回填 3 豆：禁止转化直接吃掉小仙女。
            var pendingAetherflow = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, ScholarActions.Aetherflow.Key, ScholarActions.Aetherflow.CanonicalId,
                1, 1, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var dissipationBlockedFrame = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [healthyTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 12_000, 1)],
                gauge: new ScholarGauge(0, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new() { ["aetherflow"] = 60_000, ["chain-stratagem"] = 110_000 }) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingAetherflow })
            };
            var blockedDissipation = rotation.Resolve(dissipationBlockedFrame, ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.Dissipation.Key, blockedDissipation.Intent.ActionKey);

            // 超过 1500ms 宽限期后，转化可正常释放。
            var afterGrace = dissipationBlockedFrame with { Header = new(2_500, 1, 1) };
            var allowedDissipation = rotation.Resolve(afterGrace, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, allowedDissipation.Outcome);
            Assert.Equal(ScholarActions.Dissipation.Key, allowedDissipation.Intent.ActionKey);

            // 2. 1 豆在途（深谋远虑已提交未确认）：不再双花能量吸收或生命活性法。
            var hurtTank = Ally(FirstAlly, 2, 40, 5);
            var pendingExcog = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, ScholarActions.Excogitation.Key, ScholarActions.Excogitation.CanonicalId,
                1, hurtTank.ObjectId, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var oneFlowInFlight = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [hurtTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 12_000, 1)],
                gauge: new ScholarGauge(1, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new() { ["aetherflow"] = 15_000, ["recitation"] = 60_000, ["protraction"] = 60_000 }) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingExcog })
            };
            var noDoubleSpend = rotation.Resolve(oneFlowInFlight, ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.Lustrate.Key, noDoubleSpend.Intent.ActionKey);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, noDoubleSpend.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void RecitationPendingPetDebounceAndSoilSeraphGuardsWork()
    {
        var ally1 = Ally(FirstAlly, 2, 60, 4);
        var ally2 = Ally(FirstAlly + 1, 3, 60, 5);
        var ally3 = Ally(FirstAlly + 2, 4, 60, 6);
        InRotation(World(100, ally1, ally2, ally3), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:scholar-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            // 1. 秘策刚提交（RecitationStatus 尚未落地）：暂缓不屈不挠之策，且不重复入队秘策。
            var pendingRecitation = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, ScholarActions.Recitation.Key, ScholarActions.Recitation.CanonicalId,
                1, 1, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var recitationPendingFrame = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [ally1, ally2, ally3],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new ScholarGauge(1, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new() { ["whispering-dawn"] = 45_000, ["fey-blessing"] = 45_000, ["sacred-soil"] = 25_000 }) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingRecitation })
            };
            var holdIndom = rotation.Resolve(recitationPendingFrame, ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.Indomitability.Key, holdIndom.Intent.ActionKey);
            Assert.NotEqual(ScholarActions.Recitation.Key, holdIndom.Intent.ActionKey);

            var recitationLandedFrame = recitationPendingFrame with
            {
                Statuses = new[] { new StatusSnapshot(1, ScholarJobFacts.RecitationStatus, 1, 14_500, 1) }
            };
            var releaseIndom = rotation.Resolve(recitationLandedFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, releaseIndom.Outcome);
            Assert.Equal(ScholarActions.Indomitability.Key, releaseIndom.Intent.ActionKey);

            // 2. 仙光的低语与慰藉 2500ms 宠物延迟防抖。
            var healthyGroup1 = Ally(FirstAlly, 2, 62, 4);
            var healthyGroup2 = Ally(FirstAlly + 1, 3, 62, 5);
            var healthyGroup3 = Ally(FirstAlly + 2, 4, 62, 6);
            var pendingDawn = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, ScholarActions.WhisperingDawn.Key, ScholarActions.WhisperingDawn.CanonicalId,
                1, 1, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var pendingConsolation = new ExecutionHistoryEntry(
                2, new AttemptId(1, 2), null, ScholarActions.Consolation.Key, ScholarActions.Consolation.CanonicalId,
                1, 1, null, 400, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var petDelayFrame = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [healthyGroup1, healthyGroup2, healthyGroup3],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new ScholarGauge(0, 0, 15_000, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: true,
                canSubmitOgcd: true,
                cooldownsMs: new() { ["fey-blessing"] = 45_000, ["sacred-soil"] = 25_000, ["indomitability"] = 25_000, ["recitation"] = 60_000 }) with
            {
                Header = new(2_000, 1, 1),
                ExecutionHistory = new(new[] { pendingDawn, pendingConsolation })
            };
            var ogcdPetGuard = rotation.Resolve(petDelayFrame, ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.WhisperingDawn.Key, ogcdPetGuard.Intent.ActionKey);
            Assert.NotEqual(ScholarActions.Consolation.Key, ogcdPetGuard.Intent.ActionKey);
            // hasActiveHot 因仙光的低语在 2500ms 防抖窗内为真，Gcd 不应抢打士气高扬。
            var gcdPetDelayFrame = petDelayFrame with
            {
                ExecutionWindow = new ExecutionWindow(0, 2_500, 0, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, true, false, false, false, false)
            };
            var gcdHotGuard = rotation.Resolve(gcdPetDelayFrame, gcdKey, epoch);
            Assert.NotEqual(ScholarActions.Succor.Key, gcdHotGuard.Intent.ActionKey);

            // 3. 野战治疗阵在途不叠交减伤；炽天召唤在途阻止转化与以太契约。
            var pendingSoil = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, ScholarActions.SacredSoil.Key, ScholarActions.SacredSoil.CanonicalId,
                1, 1, Vector3.Zero, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var mitFrame = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [healthyGroup1],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: false,
                canSubmitOgcd: true) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingSoil })
            };
            var mitResult = rotation.ResolveMitigation(mitFrame, new MitigationRequest(0, 0, 3_500), epoch);
            Assert.Null(mitResult);

            var pendingSeraph = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, ScholarActions.SummonSeraph.Key, ScholarActions.SummonSeraph.CanonicalId,
                1, 1, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var seraphTank = Ally(FirstAlly, 2, 60, 5);
            var seraphPendingFrame = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [seraphTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 12_000, 1)],
                gauge: new ScholarGauge(0, 60, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new() { ["aetherflow"] = 30_000, ["excogitation"] = 30_000, ["recitation"] = 60_000, ["protraction"] = 60_000 }) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingSeraph })
            };
            var afterSeraph = rotation.Resolve(seraphPendingFrame, ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.Dissipation.Key, afterSeraph.Intent.ActionKey);
            Assert.NotEqual(ScholarActions.Aetherpact.Key, afterSeraph.Intent.ActionKey);

            var healthySeraphPending = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [Ally(FirstAlly, 2, 100, 5)],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 12_000, 1)],
                gauge: new ScholarGauge(0, 60, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new() { ["aetherflow"] = 30_000 }) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingSeraph })
            };
            var holdDissipationAfterSeraph = rotation.Resolve(healthySeraphPending, ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.Dissipation.Key, holdDissipationAfterSeraph.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void OpenerDissipationPrecedesAetherflowAtFullMpAndRuinIIWeavesPotionDuringChainStratagem()
    {
        var healthyTank = Ally(FirstAlly, 2, 100, 5);
        InRotation(World(100, healthyTank), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:scholar-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            // 1. 高难满蓝起手先交转化再滞后以太超流，低蓝时仍优先以太超流回蓝。
            var openerFrame = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [healthyTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new ScholarGauge(0, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: false,
                canSubmitOgcd: true) with
            {
                Encounter = new EncounterSnapshot(true, 1_500, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };
            var openerDecision = rotation.Resolve(openerFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, openerDecision.Outcome);
            Assert.Equal(ScholarActions.Dissipation.Key, openerDecision.Intent.ActionKey);

            var lowMpOpener = openerFrame with
            {
                Player = openerFrame.Player with { CurrentMp = 5_000 }
            };
            var lowMpDecision = rotation.Resolve(lowMpOpener, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, lowMpDecision.Outcome);
            Assert.Equal(ScholarActions.Aetherflow.Key, lowMpDecision.Intent.ActionKey);

            // 2. 起手转化后等待连环计落地前不抢泄能量吸收。
            var preChainFrame = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [healthyTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(1, ScholarJobFacts.DissipationStatus, 1, 27_000, 1)],
                gauge: new ScholarGauge(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: false,
                canSubmitOgcd: true) with
            {
                Encounter = new EncounterSnapshot(true, 3_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };
            var holdEnergyDrain = rotation.Resolve(preChainFrame, ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.EnergyDrain.Key, holdEnergyDrain.Intent.ActionKey);

            // 3. 开启爆发药且连环计覆盖、爆发药就绪时以毁坏让出 2.5s 喝药插槽；未开药或已强化药时正常读极炎法。
            var potionWindowFrame = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [healthyTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses:
                [
                    new StatusSnapshot(Enemy, ScholarJobFacts.BiolysisStatus, 1, 25_000, 1),
                    new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 15_000, 1)
                ],
                gauge: new ScholarGauge(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: true,
                canSubmitOgcd: false) with
            {
                Encounter = new EncounterSnapshot(true, 368_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };

            var noPotionGcd = rotation.Resolve(potionWindowFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, noPotionGcd.Outcome);
            Assert.Equal(ScholarActions.Filler.Key, noPotionGcd.Intent.ActionKey);

            App.Resolve<Configuration>().CombatRoutine.AutoPotion = true;
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;

            var weavePotionGcd = rotation.Resolve(potionWindowFrame with { AutoPotionEnabled = true }, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, weavePotionGcd.Outcome);
            Assert.Equal(ScholarActions.RuinII.Key, weavePotionGcd.Intent.ActionKey);

            var medicatedFrame = potionWindowFrame with
            {
                Statuses = potionWindowFrame.Statuses.ToArray()
                    .Append(new StatusSnapshot(1, SimulatedPotions.MedicatedStatusId, 1, 25_000, 1))
                    .ToArray()
            };
            var alreadyMedicatedGcd = rotation.Resolve(medicatedFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, alreadyMedicatedGcd.Outcome);
            Assert.Equal(ScholarActions.Filler.Key, alreadyMedicatedGcd.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void OpenerDissipationWithReadyAetherflowDumpsStacksAndPullLaneSummonsEos()
    {
        var healthyTank = Ally(FirstAlly, 2, 100, 5);
        InRotation(World(100, healthyTank), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var pullKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Pull).Key;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:scholar-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            // 1. 脱战 Pull 通道缺妖精时自动预召朝日小仙女。
            var outOfCombatNoFairy = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [healthyTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new ScholarGauge(0, 0, 0, ScholarDismissedFairy.None) { HasPet = false },
                canSubmitGcd: true,
                canSubmitOgcd: false) with
            {
                Encounter = new EncounterSnapshot(false, null, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };
            var pullResult = rotation.Resolve(outOfCombatNoFairy, pullKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, pullResult.Outcome);
            Assert.Equal(ScholarActions.SummonEos.Key, pullResult.Intent.ActionKey);

            // 2. 起手转化后以太超流已就绪（CD=0）且全队健康：Auto 储备优先放行能量吸收泄豆，不再直接重开以太超流顶掉 2 层豆子。
            var postDissipationReadyFlow = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [healthyTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses:
                [
                    new StatusSnapshot(1, ScholarJobFacts.DissipationStatus, 1, 24_000, 1),
                    new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 16_000, 1)
                ],
                gauge: new ScholarGauge(2, 0, 0, ScholarDismissedFairy.None) { HasPet = false },
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new Dictionary<string, long>
                {
                    ["chain-stratagem"] = 115_000,
                    ["dissipation"] = 175_000
                }) with
            {
                Encounter = new EncounterSnapshot(true, 9_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };
            var dumpResult = rotation.Resolve(postDissipationReadyFlow, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, dumpResult.Outcome);
            Assert.Equal(ScholarActions.EnergyDrain.Key, dumpResult.Intent.ActionKey);

            // 3. 移动且蛊毒法剩余 <= 5s（至多 1 跳损失 <= 85p < 毁坏 100p 损失）时，优先提前补蛊毒法而非打毁坏。
            var movingDotFrame = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [healthyTank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.BiolysisStatus, 1, 4_500, 1)],
                gauge: new ScholarGauge(0, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: true,
                canSubmitOgcd: false) with
            {
                Player = BuildScholarResolveFrame(
                    rotation.ActionCatalog,
                    allies: [healthyTank],
                    enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                    statuses: [],
                    gauge: new ScholarGauge(0, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                    canSubmitGcd: true,
                    canSubmitOgcd: false).Player with { IsMoving = true }
            };
            var moveDotResult = rotation.Resolve(movingDotFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, moveDotResult.Outcome);
            Assert.Equal(ScholarActions.Dot.Key, moveDotResult.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void DissolveUnionAutoCancelsWhenTetheredAllyRecoversAndRespectsSafetyGuards()
    {
        const ulong petSourceId = 9999;
        var tankFull = Ally(FirstAlly, 2, 100, 4);
        var tankThreshold = Ally(FirstAlly, 2, 95, 4);
        var tankHurt = Ally(FirstAlly, 2, 80, 4);
        var timeline = new StaticCombatTimeline(new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [
                new TimelineEncounterEvent("tb-1", 2_500, 9001, "Tank Buster", 1_000, 2_000,
                    TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High)
            ]));
        var idleBoss = HostileWithHp(Enemy, 10, 100_000, 100_000, isBoss: true).Snapshot with
        {
            CurrentTargetObjectId = FirstAlly
        };
        var castingTbBoss = idleBoss with
        {
            IsCasting = true,
            CastActionId = 9001,
            CastRemainingMs = 2_500,
            CastTargetObjectId = FirstAlly,
            IsCastInterruptible = false
        };

        StatusSnapshot[] LiveUnionStatuses(params StatusSnapshot[] extra) =>
        [
            // 真机引导状态剩余时间可能报 0ms；目标身上的“异想的融光”来源是小仙女 ObjectId，本用例不提供学者自身的施放侧状态。
            new StatusSnapshot(FirstAlly, ScholarJobFacts.FeyUnionTargetStatus, petSourceId, 0, 1) { IsPermanent = true },
            .. extra
        ];

        InRotation(World(100, tankFull), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:scholar-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            CombatFrame Frame(
                PartyMemberSnapshot tank,
                EntitySnapshot enemy,
                StatusSnapshot[] statuses,
                bool canSubmitGcd = false,
                bool canSubmitOgcd = true,
                bool? canSubmitIdleOgcd = null,
                ExecutionHistoryEntry[]? history = null)
            {
                var built = BuildScholarResolveFrame(
                    rotation.ActionCatalog,
                    allies: [tank],
                    enemies: [enemy],
                    statuses: statuses,
                    gauge: new ScholarGauge(0, 40, 0, ScholarDismissedFairy.None) { HasPet = true },
                    canSubmitGcd: canSubmitGcd,
                    canSubmitOgcd: canSubmitOgcd,
                    cooldownsMs: new()
                    {
                        ["aetherflow"] = 30_000,
                        ["chain-stratagem"] = 60_000,
                        ["dissipation"] = 30_000,
                        ["excogitation"] = 30_000,
                        ["recitation"] = 60_000,
                        ["protraction"] = 60_000
                    }) with
                {
                    Header = new(2_000, 1, 1),
                    ExecutionHistory = history is null ? default : new(history)
                };
                if (canSubmitIdleOgcd == true)
                {
                    built = built with
                    {
                        ExecutionWindow = built.ExecutionWindow with
                        {
                            GcdRemainingMs = 0,
                            OgcdQueueOpen = true,
                            CanSubmitOgcd = false,
                            CanSubmitGcd = false
                        }
                    };
                }

                return built;
            }

            // 100% 与 95% 血线均自动解除连线，目标为自身。
            var dissolveAt100 = rotation.Resolve(Frame(tankFull, idleBoss, LiveUnionStatuses()), ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, dissolveAt100.Outcome);
            Assert.Equal(ScholarActions.DissolveUnion.Key, dissolveAt100.Intent.ActionKey);
            Assert.Equal(ActionTarget.Self, dissolveAt100.Intent.Target);

            var dissolveAt95 = rotation.Resolve(Frame(tankThreshold, idleBoss, LiveUnionStatuses()), ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, dissolveAt95.Outcome);
            Assert.Equal(ScholarActions.DissolveUnion.Key, dissolveAt95.Intent.ActionKey);

            // 80% 血量仍需继续治疗，不解除。
            var keepAt80 = rotation.Resolve(Frame(tankHurt, idleBoss, LiveUnionStatuses()), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.DissolveUnion.Key, keepAt80.Intent.ActionKey);

            // 死而不僵期间不解除。
            var keepOnWalkingDead = rotation.Resolve(
                Frame(tankFull, idleBoss, LiveUnionStatuses(new StatusSnapshot(FirstAlly, 811, FirstAlly, 8_000, 1))),
                ogcdKey,
                epoch);
            Assert.NotEqual(ScholarActions.DissolveUnion.Key, keepOnWalkingDead.Intent.ActionKey);

            // 5s 内即将命中该目标的死刑读条期间不解除。
            var keepForTb = rotation.Resolve(Frame(tankFull, castingTbBoss, LiveUnionStatuses()), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.DissolveUnion.Key, keepForTb.Intent.ActionKey);

            // 刚施放以太契约 1.5s 防抖期内不立即解除。
            var recentAetherpact = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, ScholarActions.Aetherpact.Key, ScholarActions.Aetherpact.CanonicalId,
                1, FirstAlly, null, 1_000, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.RequestAccepted);
            var keepDuringDebounce = rotation.Resolve(
                Frame(tankFull, idleBoss, LiveUnionStatuses(), history: [recentAetherpact]),
                ogcdKey,
                epoch);
            Assert.NotEqual(ScholarActions.DissolveUnion.Key, keepDuringDebounce.Intent.ActionKey);

            // GCD 就绪时不抢占攻击 GCD（避免卡 GCD）。
            var readyGcd = rotation.Resolve(
                Frame(tankFull, idleBoss, LiveUnionStatuses(new StatusSnapshot(Enemy, ScholarJobFacts.BiolysisStatus, 1, 20_000, 1)),
                    canSubmitGcd: true, canSubmitOgcd: true),
                gcdKey,
                epoch);
            Assert.Equal(ResolverOutcome.Execute, readyGcd.Outcome);
            Assert.Equal(ScholarActions.Filler.Key, readyGcd.Intent.ActionKey);

            // 无敌对目标/空闲窗口时通过 AllowIdleOgcd 解除连线。
            var idleFrame = Frame(tankFull, idleBoss, LiveUnionStatuses(), canSubmitGcd: false, canSubmitOgcd: false, canSubmitIdleOgcd: true) with
            {
                Entities = new[] { Self().Snapshot, PartyEntity(tankFull).Snapshot },
                CurrentTarget = default
            };
            var idleDissolve = rotation.Resolve(idleFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, idleDissolve.Outcome);
            Assert.Equal(ScholarActions.DissolveUnion.Key, idleDissolve.Intent.ActionKey);
            Assert.True(idleDissolve.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

            // 关闭自动治疗开关时不自动解除。
            Assert.True(ui.SetControl("heal", SettingValue.FromBool(false)));
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var healOff = rotation.Resolve(Frame(tankFull, idleBoss, LiveUnionStatuses()), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.DissolveUnion.Key, healOff.Intent.ActionKey);
            return true;
        }, timeline);
    }

    [Fact]
    public void DissolveUnionUsesTargetStatusAndPetOwnership()
    {
        const ulong ownPetId = 9001;
        const ulong otherScholarPetId = 9002;
        const ulong otherScholarId = 777;
        var ownTankFull = Ally(FirstAlly, 2, 100, 4);
        var ownTankHurt = Ally(FirstAlly, 2, 80, 4);
        var ownTankLow = Ally(FirstAlly, 2, 60, 4);
        var otherTankFull = Ally(FirstAlly + 1, 3, 100, 5);
        var otherTankHurt = Ally(FirstAlly + 1, 3, 80, 5);
        var idleBoss = HostileWithHp(Enemy, 10, 100_000, 100_000, isBoss: true).Snapshot with
        {
            CurrentTargetObjectId = FirstAlly
        };
        var ownPet = WithOwner(Entity(ownPetId, CombatEntityCategory.Friendly, new Vector3(2, 0, 0), 100), 1);
        var otherPet = WithOwner(Entity(otherScholarPetId, CombatEntityCategory.Friendly, new Vector3(3, 0, 0), 100), otherScholarId);

        InRotation(World(100, ownTankFull), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            CombatFrame Frame(PartyMemberSnapshot first, PartyMemberSnapshot second, StatusSnapshot[] statuses) =>
                BuildScholarResolveFrame(
                    rotation.ActionCatalog,
                    allies: [first, second],
                    enemies: [idleBoss],
                    statuses: statuses,
                    gauge: new ScholarGauge(0, 40, 0, ScholarDismissedFairy.None) { HasPet = true },
                    canSubmitGcd: false,
                    canSubmitOgcd: true,
                    cooldownsMs: new()
                    {
                        ["aetherflow"] = 30_000,
                        ["chain-stratagem"] = 60_000,
                        ["dissipation"] = 30_000,
                        ["excogitation"] = 30_000,
                        ["recitation"] = 60_000,
                        ["protraction"] = 60_000
                    }) with
                {
                    Header = new(2_000, 1, 1),
                    Entities = new[]
                    {
                        Self().Snapshot, PartyEntity(first).Snapshot, PartyEntity(second).Snapshot,
                        ownPet.Snapshot, otherPet.Snapshot
                    }
                };

            // 学者自身没有 1222，目标身上的 1223 来源是自己的小仙女：满血应解除。
            var ownFull = rotation.Resolve(
                Frame(ownTankFull, otherTankFull, [new StatusSnapshot(FirstAlly, ScholarJobFacts.FeyUnionTargetStatus, ownPetId, 0, 1) { IsPermanent = true }]),
                ogcdKey,
                epoch);
            Assert.Equal(ResolverOutcome.Execute, ownFull.Outcome);
            Assert.Equal(ScholarActions.DissolveUnion.Key, ownFull.Intent.ActionKey);

            // 自己的连线目标仍需治疗，即使另一名学者的连线目标满血也不解除。
            var ownStillHurt = rotation.Resolve(
                Frame(ownTankHurt, otherTankFull,
                [
                    new StatusSnapshot(FirstAlly, ScholarJobFacts.FeyUnionTargetStatus, ownPetId, 0, 1) { IsPermanent = true },
                    new StatusSnapshot(FirstAlly + 1, ScholarJobFacts.FeyUnionTargetStatus, otherScholarPetId, 0, 1) { IsPermanent = true }
                ]),
                ogcdKey,
                epoch);
            Assert.NotEqual(ScholarActions.DissolveUnion.Key, ownStillHurt.Intent.ActionKey);

            // 只有另一名学者的满血连线：不需要也不应由自己解除。
            var foreignOnly = rotation.Resolve(
                Frame(ownTankFull, otherTankFull,
                    [new StatusSnapshot(FirstAlly + 1, ScholarJobFacts.FeyUnionTargetStatus, otherScholarPetId, 0, 1) { IsPermanent = true }]),
                ogcdKey,
                epoch);
            Assert.NotEqual(ScholarActions.DissolveUnion.Key, foreignOnly.Intent.ActionKey);

            // 自己的目标满血、另一名学者的目标残血：只看自己的连线，应解除。
            var ownFullOtherHurt = rotation.Resolve(
                Frame(ownTankFull, otherTankHurt,
                [
                    new StatusSnapshot(FirstAlly, ScholarJobFacts.FeyUnionTargetStatus, ownPetId, 0, 1) { IsPermanent = true },
                    new StatusSnapshot(FirstAlly + 1, ScholarJobFacts.FeyUnionTargetStatus, otherScholarPetId, 0, 1) { IsPermanent = true }
                ]),
                ogcdKey,
                epoch);
            Assert.Equal(ResolverOutcome.Execute, ownFullOtherHurt.Outcome);
            Assert.Equal(ScholarActions.DissolveUnion.Key, ownFullOtherHurt.Intent.ActionKey);

            // 施放侧 1222 挂在小仙女身上时，也不能在已有连线期间重新起链。
            var alreadyTethered = rotation.Resolve(
                Frame(ownTankLow, otherTankFull,
                    [new StatusSnapshot(ownPetId, ScholarJobFacts.FeyUnionCasterStatus, ownPetId, 0, 1) { IsPermanent = true }]),
                ogcdKey,
                epoch);
            Assert.NotEqual(ScholarActions.Aetherpact.Key, alreadyTethered.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void SimulationAutoCastsAetherpactOnLowTankAndDissolvesUnionOnceToppedOff()
    {
        var lowTank = Ally(FirstAlly, 2, 60, 4);
        var fullTank = Ally(FirstAlly, 2, 100, 4);
        var world = World(100, lowTank);
        world.SetEncounter(world.Encounter with { InCombat = true });
        world.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(0, 50, 0, ScholarDismissedFairy.None) { HasPet = true } });
        world.PutOnRecast(ScholarActions.Aetherflow.CanonicalId, 30_000);
        world.PutOnRecast(ScholarActions.Excogitation.CanonicalId, 30_000);
        world.PutOnRecast(ScholarActions.Recitation.CanonicalId, 60_000);
        world.PutOnRecast(ScholarActions.Protraction.CanonicalId, 60_000);
        world.PutOnRecast(ScholarActions.ChainStratagem.CanonicalId, 60_000);
        world.PutOnRecast(ScholarActions.Dissipation.CanonicalId, 60_000);
        world.SetStatuses([new StatusSnapshot(Enemy, ScholarJobFacts.BiolysisStatus, world.Player.ObjectId, 28_000, 1)]);

        InRotation(world, mitigate: false, heal: true, (host, combat, _rotation) =>
        {
            combat.IsEnabled = true;
            for (var elapsed = 0; elapsed < 5_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
                if (world.TryGetStatus(ScholarJobFacts.FeyUnionCasterStatus, (uint)world.Player.ObjectId, out _))
                    break;
            }

            Assert.Contains(combat.Snapshot.Attempts, a => a.ActualId == ScholarActions.Aetherpact.CanonicalId && a.State == ActionAttemptState.Confirmed);
            Assert.True(world.TryGetStatus(ScholarJobFacts.FeyUnionCasterStatus, (uint)world.Player.ObjectId, out _));

            world.SetParty([fullTank]);
            world.SetEntities([Self(), Hostile(Enemy, 3, dummy: true), PartyEntity(fullTank)]);
            for (var elapsed = 0; elapsed < 4_000; elapsed += 100)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
                if (!world.TryGetStatus(ScholarJobFacts.FeyUnionCasterStatus, (uint)world.Player.ObjectId, out _))
                    break;
            }

            Assert.Single(combat.Snapshot.Attempts, a => a.ActualId == ScholarJobFacts.DissolveUnionId && a.State == ActionAttemptState.Confirmed);
            Assert.False(world.TryGetStatus(ScholarJobFacts.FeyUnionCasterStatus, (uint)world.Player.ObjectId, out _));
            Assert.Equal(0u, world.LastFailureActionId);
            return true;
        });
    }

    [Fact]
    public void AetherpactCoversProactiveTankNonTankHighGaugeAndGuards()
    {
        var tankFull = Ally(FirstAlly, 2, 100, 4);
        var tankModerate = Ally(FirstAlly, 2, 78, 4);
        var tankChip = Ally(FirstAlly, 2, 88, 4);
        var tankNearFull = Ally(FirstAlly, 2, 92, 4);
        var dpsFull = Ally(FirstAlly + 1, 3, 100, 5) with { JobId = JobId.Bard, Role = JobRole.RangedDps };
        var dpsHurt = Ally(FirstAlly + 1, 3, 70, 5) with { JobId = JobId.Bard, Role = JobRole.RangedDps };
        var dpsLow = Ally(FirstAlly + 1, 3, 55, 5) with { JobId = JobId.Bard, Role = JobRole.RangedDps };
        var dpsSimilar = Ally(FirstAlly + 1, 3, 74, 5) with { JobId = JobId.Bard, Role = JobRole.RangedDps };
        var dpsChip = Ally(FirstAlly + 1, 3, 84, 5) with { JobId = JobId.Bard, Role = JobRole.RangedDps };
        var dps2Hurt = Ally(FirstAlly + 2, 4, 72, 6) with { JobId = JobId.Dragoon, Role = JobRole.MeleeDps };
        var idleBoss = HostileWithHp(Enemy, 10, 100_000, 100_000, isBoss: true).Snapshot with
        {
            CurrentTargetObjectId = FirstAlly
        };
        var castingTbBoss = idleBoss with
        {
            IsCasting = true,
            CastActionId = 9001,
            CastRemainingMs = 2_500,
            CastTargetObjectId = FirstAlly,
            IsCastInterruptible = false
        };
        var timeline = new StaticCombatTimeline(new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [
                new TimelineEncounterEvent("tb-1", 2_500, 9001, "Tank Buster", 1_000, 2_000,
                    TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High)
            ]));

        InRotation(World(100, tankFull, dpsFull), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:scholar-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            CombatFrame Frame(
                PartyMemberSnapshot[] allies,
                byte fairyGauge,
                EntitySnapshot? enemy = null,
                StatusSnapshot[]? statuses = null,
                bool hasPet = true,
                bool inCombat = true,
                bool canSubmitGcd = false,
                bool canSubmitOgcd = true,
                bool canSubmitIdleOgcd = false,
                ExecutionHistoryEntry[]? history = null,
                Dictionary<string, long>? cooldownOverride = null)
            {
                var cds = cooldownOverride ?? new Dictionary<string, long>
                {
                    ["aetherflow"] = 30_000,
                    ["chain-stratagem"] = 60_000,
                    ["dissipation"] = 30_000,
                    ["excogitation"] = 30_000,
                    ["recitation"] = 60_000,
                    ["protraction"] = 60_000
                };
                var built = BuildScholarResolveFrame(
                    rotation.ActionCatalog,
                    allies: allies,
                    enemies: [enemy ?? idleBoss],
                    statuses: statuses ?? [],
                    gauge: new ScholarGauge(0, fairyGauge, 0, ScholarDismissedFairy.None) { HasPet = hasPet },
                    canSubmitGcd: canSubmitGcd,
                    canSubmitOgcd: canSubmitOgcd,
                    cooldownsMs: cds) with
                {
                    Header = new(2_000, 1, 1),
                    Encounter = new EncounterSnapshot(inCombat, 5_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null),
                    ExecutionHistory = history is null ? default : new(history)
                };
                if (canSubmitIdleOgcd)
                {
                    built = built with
                    {
                        ExecutionWindow = built.ExecutionWindow with
                        {
                            GcdRemainingMs = 0,
                            OgcdQueueOpen = true,
                            CanSubmitOgcd = false,
                            CanSubmitGcd = false
                        }
                    };
                }

                return built;
            }

            // 1. 坦克 78% 血量（高于 65% 常规深谋线）即可用免费以太契约维持，且不抢占已就绪 GCD。
            var proactiveTank = rotation.Resolve(
                Frame([tankModerate, dpsFull], fairyGauge: 30, cooldownOverride: new() { ["aetherflow"] = 30_000, ["chain-stratagem"] = 60_000, ["dissipation"] = 30_000 }),
                ogcdKey,
                epoch);
            Assert.Equal(ResolverOutcome.Execute, proactiveTank.Outcome);
            Assert.Equal(ScholarActions.Aetherpact.Key, proactiveTank.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(FirstAlly), proactiveTank.Intent.Target);

            var readyGcdNotClipped = rotation.Resolve(
                Frame([tankModerate, dpsFull], fairyGauge: 30,
                    statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.BiolysisStatus, 1, 20_000, 1)],
                    canSubmitGcd: true, canSubmitOgcd: true),
                gcdKey,
                epoch);
            Assert.Equal(ResolverOutcome.Execute, readyGcdNotClipped.Outcome);
            Assert.Equal(ScholarActions.Filler.Key, readyGcdNotClipped.Intent.ActionKey);

            // 2. 坦克满血、非坦队友 70% 受伤时，以太契约直接连线该非坦队友。
            var nonTankHeal = rotation.Resolve(Frame([tankFull, dpsHurt], fairyGauge: 30), ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, nonTankHeal.Outcome);
            Assert.Equal(ScholarActions.Aetherpact.Key, nonTankHeal.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(FirstAlly + 1), nonTankHeal.Intent.Target);

            // 3. 非坦明显更残（55% vs 坦克 78%）优先救非坦；血线接近（74% vs 78%）优先维持坦克。
            var muchLowerDps = rotation.Resolve(Frame([tankModerate, dpsLow], fairyGauge: 30), ogcdKey, epoch);
            Assert.Equal(ScholarActions.Aetherpact.Key, muchLowerDps.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(FirstAlly + 1), muchLowerDps.Intent.Target);

            var similarHpPreferTank = rotation.Resolve(Frame([tankModerate, dpsSimilar], fairyGauge: 30), ogcdKey, epoch);
            Assert.Equal(ScholarActions.Aetherpact.Key, similarHpPreferTank.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(FirstAlly), similarHpPreferTank.Intent.Target);

            // 4. 高异想以太（>=80）防溢出：88% 坦克与 84% 非坦均起链；92% 严格低于 95% 解除线不抖动；低以太（40）不在 88% 浪费。
            var lowGaugeSkipChip = rotation.Resolve(Frame([tankChip, dpsFull], fairyGauge: 40), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.Aetherpact.Key, lowGaugeSkipChip.Intent.ActionKey);

            var highGaugeTank = rotation.Resolve(Frame([tankChip, dpsFull], fairyGauge: 80), ogcdKey, epoch);
            Assert.Equal(ScholarActions.Aetherpact.Key, highGaugeTank.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(FirstAlly), highGaugeTank.Intent.Target);

            var highGaugeDps = rotation.Resolve(Frame([tankFull, dpsChip], fairyGauge: 80), ogcdKey, epoch);
            Assert.Equal(ScholarActions.Aetherpact.Key, highGaugeDps.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(FirstAlly + 1), highGaugeDps.Intent.Target);

            var hysteresisSkip = rotation.Resolve(Frame([tankNearFull, dpsFull], fairyGauge: 100), ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.Aetherpact.Key, hysteresisSkip.Intent.ActionKey);

            // 5. 搭档学者已连线最低血量队友时，跳过该目标并顺延连线下一名伤员；行尸走肉目标跳过。
            var otherSchPet = WithOwner(Entity(9002, CombatEntityCategory.Friendly, new Vector3(3, 0, 0), 100), 777);
            var coSchTethered = new StatusSnapshot(FirstAlly + 1, ScholarJobFacts.FeyUnionTargetStatus, 9002, 0, 1) { IsPermanent = true };
            var coSchFrame = Frame([tankFull, dpsLow, dps2Hurt], fairyGauge: 40, statuses: [coSchTethered]);
            coSchFrame = coSchFrame with { Entities = (EntitySnapshot[])[.. coSchFrame.Entities.Span, otherSchPet.Snapshot] };
            var fallbackOther = rotation.Resolve(coSchFrame, ogcdKey, epoch);
            Assert.Equal(ScholarActions.Aetherpact.Key, fallbackOther.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(FirstAlly + 2), fallbackOther.Intent.Target);

            var livingDeadTank = rotation.Resolve(
                Frame([tankModerate, dpsFull], fairyGauge: 80,
                    statuses: [new StatusSnapshot(FirstAlly, 810u, FirstAlly, 6_000, 1)]),
                ogcdKey,
                epoch);
            Assert.NotEqual(ScholarActions.Aetherpact.Key, livingDeadTank.Intent.ActionKey);

            // 6. 满血死宣（1769）触发以太契约且 95% 时不提前解除。
            var doomStatus = new StatusSnapshot(FirstAlly + 1, 1769u, Enemy, 8_000, 1);
            var doomCast = rotation.Resolve(
                Frame([tankFull, dpsFull with { CurrentHp = 90 }], fairyGauge: 30, statuses: [doomStatus]),
                ogcdKey,
                epoch);
            Assert.Equal(ScholarActions.Aetherpact.Key, doomCast.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(FirstAlly + 1), doomCast.Intent.Target);

            var doomHoldDissolve = rotation.Resolve(
                Frame([tankFull, dpsFull with { CurrentHp = 95 }], fairyGauge: 30,
                    statuses: [doomStatus, new StatusSnapshot(FirstAlly + 1, ScholarJobFacts.FeyUnionTargetStatus, 1, 0, 1) { IsPermanent = true }]),
                ogcdKey,
                epoch);
            Assert.NotEqual(ScholarActions.DissolveUnion.Key, doomHoldDissolve.Intent.ActionKey);

            // 7. 死刑 <= 3.5s 落地且异想以太 >= 50 时预挂连线（深谋/生命回生冷却中）；最后 500ms 内仍不提前融光解除。
            var tbPreTether = rotation.Resolve(
                Frame([tankFull, dpsFull], fairyGauge: 50, enemy: castingTbBoss),
                ogcdKey,
                epoch);
            Assert.Equal(ScholarActions.Aetherpact.Key, tbPreTether.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(FirstAlly), tbPreTether.Intent.Target);

            var tbImminentBoss = castingTbBoss with { CastRemainingMs = 500 };
            var tbFinalHoldDissolve = rotation.Resolve(
                Frame([tankFull, dpsFull], fairyGauge: 50, enemy: tbImminentBoss,
                    statuses: [new StatusSnapshot(FirstAlly, ScholarJobFacts.FeyUnionTargetStatus, 1, 0, 1) { IsPermanent = true }]),
                ogcdKey,
                epoch);
            Assert.NotEqual(ScholarActions.DissolveUnion.Key, tbFinalHoldDissolve.Intent.ActionKey);

            // 8. 常规/防溢出以太契约不抢占核心输出/爆发能力技（连环计、以太超流）；但满血死宣仍优先于输出能力技。
            var chainBeatsRoutineAetherpact = rotation.Resolve(
                Frame([tankChip, dpsFull], fairyGauge: 90,
                    cooldownOverride: new()
                    {
                        ["aetherflow"] = 30_000,
                        ["dissipation"] = 30_000,
                        ["excogitation"] = 30_000,
                        ["recitation"] = 60_000,
                        ["protraction"] = 60_000
                    }),
                ogcdKey,
                epoch);
            Assert.Equal(ScholarActions.ChainStratagem.Key, chainBeatsRoutineAetherpact.Intent.ActionKey);

            var aetherflowBeatsRoutineAetherpact = rotation.Resolve(
                Frame([tankModerate, dpsFull], fairyGauge: 40,
                    cooldownOverride: new()
                    {
                        ["chain-stratagem"] = 60_000,
                        ["dissipation"] = 30_000,
                        ["excogitation"] = 30_000,
                        ["recitation"] = 60_000,
                        ["protraction"] = 60_000
                    }),
                ogcdKey,
                epoch);
            Assert.Equal(ScholarActions.Aetherflow.Key, aetherflowBeatsRoutineAetherpact.Intent.ActionKey);

            var doomBeatsDamageOgcd = rotation.Resolve(
                Frame([tankFull, dpsFull with { CurrentHp = 90 }], fairyGauge: 30,
                    statuses: [doomStatus],
                    cooldownOverride: new()
                    {
                        ["dissipation"] = 30_000,
                        ["excogitation"] = 30_000,
                        ["recitation"] = 60_000,
                        ["protraction"] = 60_000
                    }),
                ogcdKey,
                epoch);
            Assert.Equal(ScholarActions.Aetherpact.Key, doomBeatsDamageOgcd.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(FirstAlly + 1), doomBeatsDamageOgcd.Intent.Target);

            // 9. 空闲无敌对目标窗口通过 AllowIdleOgcd 施放以太契约。
            var idleFrame = Frame([tankModerate, dpsFull], fairyGauge: 40, canSubmitGcd: false, canSubmitOgcd: false, canSubmitIdleOgcd: true) with
            {
                Entities = new[] { Self().Snapshot, PartyEntity(tankModerate).Snapshot, PartyEntity(dpsFull).Snapshot },
                CurrentTarget = default
            };
            var idleCast = rotation.Resolve(idleFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, idleCast.Outcome);
            Assert.Equal(ScholarActions.Aetherpact.Key, idleCast.Intent.ActionKey);
            Assert.True(idleCast.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);

            // 9. 安全护栏：无宠、脱战、刚融光解除 1.5s 防抖期均不施放；连线进行中且自动治疗开启时转化不吃掉小仙女。
            Assert.NotEqual(ScholarActions.Aetherpact.Key,
                rotation.Resolve(Frame([tankModerate, dpsFull], fairyGauge: 80, hasPet: false), ogcdKey, epoch).Intent.ActionKey);
            Assert.NotEqual(ScholarActions.Aetherpact.Key,
                rotation.Resolve(Frame([tankModerate, dpsFull], fairyGauge: 80, inCombat: false), ogcdKey, epoch).Intent.ActionKey);

            var recentDissolve = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, ScholarActions.DissolveUnion.Key, ScholarActions.DissolveUnion.CanonicalId,
                1, 1, null, 1_000, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.RequestAccepted);
            Assert.NotEqual(ScholarActions.Aetherpact.Key,
                rotation.Resolve(Frame([tankModerate, dpsFull], fairyGauge: 80, history: [recentDissolve]), ogcdKey, epoch).Intent.ActionKey);

            var activeUnionBlocksDissipation = rotation.Resolve(
                Frame([tankChip, dpsFull], fairyGauge: 40,
                    statuses:
                    [
                        new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 15_000, 1),
                        new StatusSnapshot(FirstAlly, ScholarJobFacts.FeyUnionTargetStatus, 1, 0, 1) { IsPermanent = true }
                    ],
                    cooldownOverride: new()
                    {
                        ["aetherflow"] = 30_000,
                        ["chain-stratagem"] = 60_000,
                        ["excogitation"] = 30_000,
                        ["recitation"] = 60_000,
                        ["protraction"] = 60_000
                    }),
                ogcdKey,
                epoch);
            Assert.NotEqual(ScholarActions.Dissipation.Key, activeUnionBlocksDissipation.Intent.ActionKey);

            // 刚提交以太契约（在途防抖期，1222/1223 尚未落地）也不允许转化立即吃掉小仙女。
            var pendingAetherpact = new ExecutionHistoryEntry(
                1, new AttemptId(1, 2), null, ScholarActions.Aetherpact.Key, ScholarActions.Aetherpact.CanonicalId,
                1, FirstAlly, null, 1_500, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var pendingAetherpactBlocksDissipation = rotation.Resolve(
                Frame([tankChip, dpsFull], fairyGauge: 80,
                    statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 15_000, 1)],
                    history: [pendingAetherpact],
                    cooldownOverride: new()
                    {
                        ["aetherflow"] = 30_000,
                        ["chain-stratagem"] = 60_000,
                        ["excogitation"] = 30_000,
                        ["recitation"] = 60_000,
                        ["protraction"] = 60_000
                    }),
                ogcdKey,
                epoch);
            Assert.NotEqual(ScholarActions.Dissipation.Key, pendingAetherpactBlocksDissipation.Intent.ActionKey);

            // 起手阶段（<15s、0 豆、满蓝）已有自身连线时，CanOpenerDissipation 同步退让，不再死锁以太超流。
            var openerWithActiveUnion = rotation.Resolve(
                Frame([tankChip, dpsFull], fairyGauge: 40,
                    statuses: [new StatusSnapshot(FirstAlly, ScholarJobFacts.FeyUnionTargetStatus, 1, 0, 1) { IsPermanent = true }],
                    cooldownOverride: new()
                    {
                        ["chain-stratagem"] = 60_000,
                        ["excogitation"] = 30_000,
                        ["recitation"] = 60_000,
                        ["protraction"] = 60_000
                    }),
                ogcdKey,
                epoch);
            Assert.Equal(ScholarActions.Aetherflow.Key, openerWithActiveUnion.Intent.ActionKey);

            // 10. 关闭自动治疗开关时完全静默。
            Assert.True(ui.SetControl("heal", SettingValue.FromBool(false)));
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            Assert.NotEqual(ScholarActions.Aetherpact.Key,
                rotation.Resolve(Frame([tankModerate, dpsLow], fairyGauge: 100), ogcdKey, epoch).Intent.ActionKey);
            return true;
        }, timeline);
    }

    [Fact]
    public void SimulationAutoCastsAetherpactOnInjuredNonTank()
    {
        var healthyTank = Ally(FirstAlly, 2, 100, 4);
        var injuredDps = Ally(FirstAlly + 1, 3, 70, 5) with { JobId = JobId.Bard, Role = JobRole.RangedDps };
        var world = World(100, healthyTank, injuredDps);
        world.SetEncounter(world.Encounter with { InCombat = true });
        world.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(0, 40, 0, ScholarDismissedFairy.None) { HasPet = true } });
        world.PutOnRecast(ScholarActions.Aetherflow.CanonicalId, 30_000);
        world.PutOnRecast(ScholarActions.ChainStratagem.CanonicalId, 60_000);
        world.PutOnRecast(ScholarActions.Dissipation.CanonicalId, 60_000);
        world.SetStatuses([new StatusSnapshot(Enemy, ScholarJobFacts.BiolysisStatus, world.Player.ObjectId, 28_000, 1)]);

        var run = Run(world, 4_000, mitigate: false, heal: true);

        Assert.Contains(run, a => a.ActualId == ScholarActions.Aetherpact.CanonicalId && a.TargetObjectId == injuredDps.ObjectId);
        Assert.True(world.TryGetStatus(ScholarJobFacts.FeyUnionCasterStatus, (uint)world.Player.ObjectId, out _));
    }

    [Fact]
    public void DissipationStaysHeldThroughFinalCastMarginOfHighRaidwide()
    {
        var raidwide = new TimelineEncounterEvent("rw", 4_000, 9301, "Raidwide", 3_000, 3_000,
            TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High);
        var timeline = new TimelineSchedule(120_000, [], [], [], [], [raidwide]);
        var healthyTank = Ally(FirstAlly, 2, 100, 5);

        InRotation(World(100, healthyTank), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            var castingBoss = Hostile(Enemy, 8).Snapshot with
            {
                IsBoss = true,
                IsCasting = true,
                CastActionId = 9301,
                CastRemainingMs = 400
            };
            var holdingFrame = BuildScholarResolveFrame(
                rotation.ActionCatalog,
                allies: [healthyTank],
                enemies: [castingBoss],
                statuses: [new StatusSnapshot(Enemy, ScholarJobFacts.ChainStratagemStatus, 1, 15_000, 1)],
                gauge: new ScholarGauge(0, 0, 0, ScholarDismissedFairy.None) { HasPet = true },
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new()
                {
                    ["aetherflow"] = 45_000,
                    ["chain-stratagem"] = 110_000,
                    ["excogitation"] = 30_000,
                    ["recitation"] = 60_000,
                    ["protraction"] = 60_000
                }) with
            {
                Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };

            // 高压团伤最后 400ms 读条末段，转化仍须退让，避免在团伤落地前吃掉小仙女。
            var held = rotation.Resolve(holdingFrame, ogcdKey, epoch);
            Assert.NotEqual(ScholarActions.Dissipation.Key, held.Intent.ActionKey);

            // 团伤落点过去且 Boss 结束读条后，转化正常施放。
            var safeBoss = castingBoss with { IsCasting = false, CastActionId = null, CastRemainingMs = null };
            var safeFrame = holdingFrame with
            {
                Encounter = holdingFrame.Encounter with { CombatElapsedMs = 8_000 },
                Entities = new[] { Self().Snapshot, safeBoss, PartyEntity(healthyTank).Snapshot }
            };
            var allowed = rotation.Resolve(safeFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, allowed.Outcome);
            Assert.Equal(ScholarActions.Dissipation.Key, allowed.Intent.ActionKey);
            return true;
        }, timeline: new StaticCombatTimeline(timeline));
    }

    private static CombatFrame BuildScholarResolveFrame(
        ActionCatalog catalog,
        PartyMemberSnapshot[] allies,
        EntitySnapshot[] enemies,
        StatusSnapshot[] statuses,
        ScholarGauge gauge,
        bool canSubmitGcd,
        bool canSubmitOgcd,
        Dictionary<string, long>? cooldownsMs = null)
    {
        var states = new ActionStateSnapshot[catalog.Entries.Count];
        for (var i = 0; i < catalog.Entries.Count; i++)
        {
            var entry = catalog.Entries[i];
            var cdMs = cooldownsMs is not null && cooldownsMs.TryGetValue(entry.Key.Value, out var value) ? value : 0L;
            var spec = ScholarActionTable.Resolve(entry, 100);
            states[i] = default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key,
                Availability = Availability.Available,
                CanonicalId = entry.CanonicalId,
                ResolvedId = spec?.ActionId ?? entry.CanonicalId,
                CastTimeMs = spec?.CastMs ?? 0,
                IsUnlocked = true,
                IsUsable = cdMs == 0,
                IsOffCooldown = cdMs == 0,
                CooldownRemainingMs = cdMs,
                IsResourceSufficient = true,
                CurrentCharges = entry.Key.Value == "consolation" ? (byte)2 : (byte)1,
                MaximumCharges = entry.Key.Value == "consolation" ? (byte)2 : (byte)1,
                NativeAcceptedTargetObjectId = entry.TargetCompatibility == ActionTargetCompatibility.Hostile ? Enemy : null
            };
        }

        var entities = new EntitySnapshot[1 + enemies.Length + allies.Length];
        entities[0] = Self().Snapshot;
        for (var i = 0; i < enemies.Length; i++)
            entities[1 + i] = enemies[i];
        for (var i = 0; i < allies.Length; i++)
            entities[1 + enemies.Length + i] = PartyEntity(allies[i]).Snapshot;

        return default(CombatFrame) with
        {
            Header = new(500, 1, 1),
            Player = new PlayerSnapshot(1, JobId.Scholar, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000,
                false, false, null, null, false, true, Enemy)
            {
                Role = JobRole.Healer,
                HitboxRadiusYalms = 0.5f
            },
            CurrentTarget = new(Enemy),
            Party = allies,
            Entities = entities,
            Statuses = statuses,
            JobGauge = new(JobGaugeKind.Scholar, 1, null) { Scholar = gauge },
            ActionStates = states,
            Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null),
            ExecutionWindow = new ExecutionWindow(0, 2_500, canSubmitGcd ? 0 : 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, canSubmitGcd, canSubmitOgcd, canSubmitOgcd, false, false),
            AutoMitigationEnabled = true
        };
    }

    private static SimulatedCombatWorld World(byte level = 100, params PartyMemberSnapshot[] allies)
    {
        var pack = JobCatalog.For(JobId.Scholar)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Scholar, Level = 100, Role = JobRole.Healer });
        world.SetEncounter(world.Encounter with { IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        if (level >= 4)
            world.SetGauge(new(JobGaugeKind.Scholar, 1, null) { Scholar = new(0, 0, 0, ScholarDismissedFairy.None) { HasPet = true } });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        world.DeclareRateModifiers([.. pack.World.RateModifiers]);
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        world.SetParty(allies);
        world.SetEntities([Self(), Hostile(Enemy, 3, dummy: true), .. allies.Select(PartyEntity)]);
        return world;
    }

    private static ActionAttempt[] Run(SimulatedCombatWorld world, int duration, bool mitigate = false, bool heal = true,
        int? lucidThreshold = null, bool burstEnabled = true, bool aoeEnabled = true, ICombatTimeline? timeline = null,
        bool? dungeonSaveBurst = null, bool quickEnergyDrain = false) =>
        InRotation(world, mitigate, heal, (host, combat, _) =>
        {
            if (quickEnergyDrain)
            {
                var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
                Assert.True(ui.SetControl("quick-energy-drain", SettingValue.FromBool(true)));
                ui.PublishFrame();
            }

            App.Resolve<Configuration>().CombatRoutine.LucidDreamingMpThresholdPercent = lucidThreshold;
            combat.IsBurstEnabled = burstEnabled;
            combat.IsAoeEnabled = aoeEnabled;
            combat.IsEnabled = true;
            var trackElapsed = world.Encounter.CombatElapsedMs == 0;
            for (var elapsed = 0; elapsed < duration; elapsed += 100)
            {
                world.Advance(100);
                if (trackElapsed)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }
            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts, attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        }, timeline, dungeonSaveBurst);

    private static T InRotation<T>(SimulatedCombatWorld world, bool mitigate, bool heal,
        Func<MockDalamudHost, ICombatRoutineService, IRotationCallbackHost, T> run, ICombatTimeline? timeline = null,
        bool? dungeonSaveBurst = null)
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

                overrides.AddSingleton(timeline);
            }
        });
        try
        {
            var manager = App.Resolve<RotationManager>();
            InstallScholarPackage(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));
            var configuration = App.Resolve<Configuration>();
            configuration.TargetSelector.Enabled = false;
            configuration.CombatRoutine.AutoMitigation = mitigate;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            host.MockFramework.TriggerFrame();
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            if (!heal)
                Assert.True(ui.SetControl("heal", SettingValue.FromBool(false)));
            if (dungeonSaveBurst is { } saveBurst)
                configuration.CombatRoutine.DungeonSaveBurst = saveBurst;
            ui.PublishFrame();
            host.MockFramework.TriggerFrame();
            return run(host, combat, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation).Rotation);
        }
        finally
        {
            core.Dispose();
        }
    }

    private static PartyMemberSnapshot Ally(ulong id, byte slot, uint hp, float x) =>
        new(slot, id, JobId.Paladin, 100, hp, 100, 10_000, 10_000, hp == 0)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(x, 0, 0), Role = JobRole.Tank };

    private static SimEntity Self() => Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100);

    private static SimEntity Hostile(ulong id, float x, bool dummy = false) =>
        Entity(id, CombatEntityCategory.Hostile, new Vector3(x, 0, 0), 100_000, dummy);

    private static SimEntity HostileWithHp(ulong id, float x, uint currentHp, uint maxHp, bool isBoss = false) =>
        new(new EntitySnapshot(id, (uint)id, CombatEntityCategory.Hostile, new Vector3(x, 0, 0), 0.5f, 0, null, false, null, null, true,
            true, currentHp == 0, true, currentHp, maxHp,
            10_000, 10_000, null, IsDummy: false)
        {
            IsBoss = isBoss
        }, $"Actor {id}");

    private static SimEntity PartyEntity(PartyMemberSnapshot member) =>
        Entity(member.ObjectId, CombatEntityCategory.PartyMember, member.PositionYalms!.Value, member.CurrentHp!.Value);

    private static SimEntity WithOwner(SimEntity entity, ulong ownerObjectId) =>
        entity with { Snapshot = entity.Snapshot with { OwnerObjectId = ownerObjectId } };

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp, bool dummy = false) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, hp == 0, true, hp, Math.Max(100, hp),
            10_000, 10_000, null, IsDummy: dummy), $"Actor {id}");

    /// <summary>记录测试中产生的量谱探针行。</summary>
    private sealed class ProbeSink : IJobProbeSink
    {
        public List<string> Rows { get; } = [];
        public void Append(string channel, string line) => Rows.Add(line);
    }

    /// <summary>离线帧不从键盘读取热键。</summary>
    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, false, false, false);
    }

    /// <summary>为学者时间轴集成单测提供静态时间轴快照。</summary>
    private sealed class StaticCombatTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }
}
