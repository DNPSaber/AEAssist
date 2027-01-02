using System.Numerics;
using System.Runtime.Loader;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Astrologian;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过真实包加载和宿主调度验证占星术士从选招、抽卡/发卡到减伤命令与时间轴联动的全链路行为。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class AstrologianCombatRunTests
{
    private const ulong Enemy = 10;
    private const ulong FirstAlly = 20;
    private const string PackageFolder = "AstrologianAI";
    private const string RotationKey = "AEAssist.ACR.AstrologianAI::ai.ast";

    private const uint MaleficId = 3596;
    private const uint MaleficIVId = 16555;
    private const uint FallMaleficId = 25871;
    private const uint CombustIIId = 3608;
    private const uint CombustIIIId = 16554;
    private const uint GravityIIId = 25872;
    private const uint LightspeedId = 3606;
    private const uint DivinationId = 16552;
    private const uint OracleId = 37029;
    private const uint AstralDrawId = 37017;
    private const uint PlayIId = 37019;
    private const uint MinorArcanaId = 37022;
    private const uint EarthlyStarId = 7439;
    private const uint StellarDetonationId = 8324;
    private const uint EssentialDignityId = 3614;
    private const uint CelestialOppositionId = 16553;
    private const uint CelestialIntersectionId = 16556;
    private const uint ExaltationId = 25873;
    private const uint CollectiveUnconsciousId = 3613;
    private const uint NeutralSectId = 16559;
    private const uint SunSignId = 37031;
    private const uint MacrocosmosId = 25874;
    private const uint MicrocosmosId = 25875;
    private const uint BeneficIIId = 3610;
    private const uint HeliosConjunctionId = 37030;
    private const uint EsunaId = 7568;
    private const uint SurecastId = 7559;

    private const uint CombustIIIStatus = 1881;
    private const uint DiviningStatus = 3893;
    private const uint BalanceStatus = 3887;
    private const uint SpearStatus = 3889;
    private const uint EarthlyDominanceStatus = 1224;
    private const uint GiantDominanceStatus = 1248;
    private const uint SuntouchedStatus = 3895;
    private const uint MacrocosmosStatus = 2718;

    [Fact]
    public void JobDefinitionExposesMatchingFactsHashGaugeClientTimelineFieldsAndProbe()
    {
        var pack = JobCatalog.For(JobId.Astrologian)!;
        Assert.Equal("astrologian", pack.Id);
        Assert.Equal(JobId.Astrologian, pack.Job);
        Assert.Equal(JobGaugeKind.Astrologian, pack.GaugeKind);

        Assert.Equal(AEAssist4.Jobs.Astrologian.AstrologianJobFacts.ComputeFactsHash(), pack.FactsHash);

        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Astrologian, Level = 100, Role = JobRole.Healer });
        world.DeclareRange(pack.World.ActionsForLevel(100));
        world.SetGauge(new(JobGaugeKind.Astrologian, 1, null)
        {
            Astrologian = new(AstrologianCard.Balance, AstrologianCard.Arrow, AstrologianCard.Spire, AstrologianCard.Lord, AstrologianDraw.Umbral)
        });

        Assert.True(world.TryReadGauge(out var payload));
        Assert.True(pack.Client.TryReadTimelineField(payload, "card1", out var card1));
        Assert.Equal((long)AstrologianCard.Balance, card1);
        Assert.True(pack.Client.TryReadTimelineField(payload, "crownCard", out var crown));
        Assert.Equal((long)AstrologianCard.Lord, crown);
        Assert.True(pack.Client.TryReadTimelineField(payload, "activeDraw", out var draw));
        Assert.Equal((long)AstrologianDraw.Umbral, draw);
        Assert.False(pack.Client.TryReadTimelineField(default, "card1", out _));

        var sink = new ProbeSink();
        pack.Client.CreateProbeTracker().Observe(new() { Trigger = Jobs.JobProbeTrigger.Frame, HasGauge = true, Gauge = payload }, sink);
        Assert.Contains("gauge=Astrologian | card1=1 | card2=3 | card3=6 | crownCard=7 | activeDraw=1", Assert.Single(sink.Rows));
    }

    [Theory]
    [InlineData(1, MaleficId, 0u)]
    [InlineData(46, MaleficId, CombustIIId)]
    [InlineData(72, MaleficIVId, CombustIIIId)]
    [InlineData(100, FallMaleficId, CombustIIIId)]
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
    public void GravityIIRequiresThreeOrMoreTargets(int enemyCount, bool expectedGravity)
    {
        var world = World();
        var enemies = Enumerable.Range(0, enemyCount).Select(i => Hostile(Enemy + (ulong)i, 3 + i)).ToArray();
        world.SetEntities([Self(), .. enemies]);
        world.SetEnemyList(enemies.Select(e => e.Snapshot.ObjectId).ToArray());
        world.SetStatuses([new StatusSnapshot(Enemy, CombustIIIStatus, world.Player.ObjectId, 20_000, 1)]);

        var run = Run(world, 3_000);

        Assert.Equal(expectedGravity, run.Any(a => a.ActualId == GravityIIId));
    }

    [Fact]
    public void DisablingFrameworkAoeHoldsGravityOracleEarthlyStarAndLordOfCrowns()
    {
        var world = World();
        world.SetEntities([Self(), Hostile(Enemy, 3), Hostile(Enemy + 1, 4), Hostile(Enemy + 2, 5)]);
        world.SetEnemyList([Enemy, Enemy + 1, Enemy + 2]);
        world.SetGauge(new(JobGaugeKind.Astrologian, 1, null)
        {
            Astrologian = new(AstrologianCard.Balance, AstrologianCard.Arrow, AstrologianCard.Spire, AstrologianCard.Lord, AstrologianDraw.Umbral)
        });
        world.SetStatuses([
            new StatusSnapshot(Enemy, CombustIIIStatus, world.Player.ObjectId, 20_000, 1),
            new StatusSnapshot(world.Player.ObjectId, DiviningStatus, world.Player.ObjectId, 20_000, 1)
        ]);

        var run = Run(world, 12_000, aoeEnabled: false);

        Assert.DoesNotContain(run, a => a.ActualId is 3615u or GravityIIId);
        Assert.Contains(run, a => a.ActualId == FallMaleficId && a.TargetObjectId == Enemy);
        Assert.Contains(run, a => a.ActualId == PlayIId);
        Assert.Contains(run, a => a.ActualId == OracleId && a.TargetObjectId == Enemy);
        Assert.Contains(run, a => a.ActualId == MinorArcanaId);
        Assert.Contains(run, a => a.ActualId == EarthlyStarId);
    }

    [Fact]
    public void PreloadedAstralCardsWaitForDivinationAndNextAstralDrawIsHeld()
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        world.SetGauge(new(JobGaugeKind.Astrologian, 1, null)
        {
            Astrologian = new(AstrologianCard.Balance, AstrologianCard.Arrow, AstrologianCard.Spire,
                AstrologianCard.Lord, AstrologianDraw.Umbral)
        });

        var run = Run(world, 80_000);

        var divination = Assert.Single(run, a => a.ActualId == DivinationId);
        var lord = Assert.Single(run, a => a.ActualId == MinorArcanaId);
        Assert.True(lord.SubmittedAtMs >= divination.SubmittedAtMs);
        Assert.True(run.First(a => a.ActualId == PlayIId).SubmittedAtMs >= divination.SubmittedAtMs);
        Assert.True(world.TryReadGauge(out var payload));
        Assert.True(payload.Astrologian is { Card1: AstrologianCard.Balance, CrownCard: AstrologianCard.Lord });
    }

    [Fact]
    public void AstralAndUmbralDrawCycleCardsAndPlayToPreferredRoles()
    {
        var dragoon = Ally(FirstAlly, 2, 100, 5, JobId.Dragoon, JobRole.MeleeDps);
        var bard = Ally(FirstAlly + 1, 3, 100, 6, JobId.Bard, JobRole.RangedDps);
        var tank = Ally(FirstAlly + 2, 4, 100, 7, JobId.Paladin, JobRole.Tank);
        var world = World(100, dragoon, bard, tank);
        world.SetStatuses([new StatusSnapshot(Enemy, CombustIIIStatus, world.Player.ObjectId, 25_000, 1)]);

        // 运行 65 秒覆盖起手星极抽卡（0s）与第二轮灵极抽卡（55s）。
        var run = Run(world, 65_000);

        Assert.True(run.Count(a => a.ActualId == AstralDrawId) >= 2);
        var playEvents = run.Where(a => a.ActualId == PlayIId).ToArray();
        Assert.True(playEvents.Length >= 2);
        Assert.Equal(dragoon.ObjectId, playEvents[0].TargetObjectId);
        Assert.Equal(bard.ObjectId, playEvents[1].TargetObjectId);
        Assert.Contains(run, a => a.ActualId == MinorArcanaId);
        Assert.True(world.TryGetStatus(SpearStatus, (uint)bard.ObjectId, out _) || playEvents[1].TargetObjectId == bard.ObjectId);
    }

    [Theory]
    [InlineData(true, 1, 1)]
    [InlineData(false, 0, 0)]
    public void FrameworkBurstControlsDivinationAndOracleFollowup(bool burstEnabled, int divinationCount, int oracleCount)
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        world.SetStatuses([new StatusSnapshot(Enemy, CombustIIIStatus, world.Player.ObjectId, 25_000, 1)]);
        var run = Run(world, 12_000, burstEnabled: burstEnabled);

        Assert.Equal(divinationCount, run.Count(a => a.ActualId == DivinationId));
        Assert.Equal(oracleCount, run.Count(a => a.ActualId == OracleId));
        if (divinationCount > 0)
        {
            var div = Assert.Single(run, a => a.ActualId == DivinationId);
            var oracle = Assert.Single(run, a => a.ActualId == OracleId);
            Assert.True(div.SubmittedAtMs >= 4_400, $"Expected opener Divination around 4.5s, fired at {div.SubmittedAtMs}ms.");
            Assert.True(oracle.SubmittedAtMs >= div.SubmittedAtMs);
        }
    }

    [Fact]
    public void LightspeedEnablesInstantFallMaleficWhileMoving()
    {
        var world = World();
        world.SetPlayer(world.Player with { IsMoving = true });
        world.SetStatuses([new StatusSnapshot(Enemy, CombustIIIStatus, world.Player.ObjectId, 25_000, 1)]);

        var run = Run(world, 6_000);

        Assert.Contains(run, a => a.ActualId == LightspeedId);
        Assert.Contains(run, a => a.ActualId == FallMaleficId && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void GroupHealingAndEsunaWorkWithoutChangingHostileTarget()
    {
        var first = Ally(FirstAlly, 2, 60, 4, JobId.Paladin, JobRole.Tank);
        var second = Ally(FirstAlly + 1, 3, 60, 5, JobId.Dragoon, JobRole.MeleeDps);
        var third = Ally(FirstAlly + 2, 4, 62, 6, JobId.Bard, JobRole.RangedDps);
        var world = World(100, first, second, third);
        world.SetStatuses([
            new StatusSnapshot(first.ObjectId, 999, Enemy, 15_000, 1) { CanDispel = true },
            new StatusSnapshot(Enemy, CombustIIIStatus, world.Player.ObjectId, 25_000, 1)
        ]);

        var run = Run(world, 6_000);

        Assert.Contains(run, a => a.ActualId == EsunaId && a.TargetObjectId == first.ObjectId);
        Assert.Contains(run, a => a.ActualId is CelestialOppositionId or HeliosConjunctionId);
        Assert.False(world.TryGetStatus(999, (uint)first.ObjectId, out _));
        Assert.Equal(Enemy, world.CurrentTargetObjectId);
    }

    [Fact]
    public void EmergencySingleHealPrioritizesEssentialDignityAndBeneficII()
    {
        var critical = Ally(FirstAlly, 2, 25, 4, JobId.Paladin, JobRole.Tank);
        var world = World(100, critical);
        world.SetStatuses([new StatusSnapshot(Enemy, CombustIIIStatus, world.Player.ObjectId, 25_000, 1)]);

        var run = Run(world, 3_000);

        Assert.Contains(run, a => a.ActualId == EssentialDignityId && a.TargetObjectId == critical.ObjectId);
        Assert.Contains(run, a => a.ActualId == BeneficIIId && a.TargetObjectId == critical.ObjectId);
        Assert.Equal(Enemy, world.CurrentTargetObjectId);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void AllyMitigationUsesHostSettingIndependentlyOfHealing(bool mitigate, bool heal)
    {
        var tank = Ally(FirstAlly, 2, 50, 5, JobId.Paladin, JobRole.Tank);
        var world = World(100, tank);
        world.SetStatuses([new StatusSnapshot(Enemy, CombustIIIStatus, world.Player.ObjectId, 25_000, 1)]);

        var run = Run(world, 4_000, mitigate, heal);
        var protection = run.Where(a => a.ActualId is ExaltationId or CelestialIntersectionId).ToArray();
        var recovery = run.Where(a => a.ActualId is EssentialDignityId or BeneficIIId).ToArray();

        Assert.Equal(mitigate, protection.Length != 0);
        Assert.Equal(heal, recovery.Length != 0);
        Assert.All(protection.Concat(recovery), a => Assert.Equal(tank.ObjectId, a.TargetObjectId));
    }

    [Theory]
    [InlineData(DamageMarkerKind.MultiHitStack, false, "collective-unconscious")]
    [InlineData(DamageMarkerKind.Stack, false, "collective-unconscious")]
    [InlineData(DamageMarkerKind.Stack, true, "sun-sign")]
    public void MitigationSelectsMacrocosmosCollectiveUnconsciousOrSunSign(
        DamageMarkerKind markerKind, bool hasSuntouched, string expectedKey)
    {
        InRotation(World(), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var entries = rotation.ActionCatalog.Entries
                .Where(e => e.CanonicalId is MacrocosmosId or CollectiveUnconsciousId or SunSignId or NeutralSectId);
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.Astrologian,
                    IsDead = false,
                    ObjectId = 1,
                    Level = 100,
                    PositionYalms = Vector3.Zero,
                    HitboxRadiusYalms = 0.5f
                },
                Statuses = hasSuntouched
                    ? new[] { new StatusSnapshot(1, SuntouchedStatus, 1, 15_000, 1) }
                    : Array.Empty<StatusSnapshot>(),
                ActionStates = entries.Select(e => default(ActionStateSnapshot) with
                {
                    ActionKey = e.Key,
                    Availability = Availability.Available,
                    CanonicalId = e.CanonicalId,
                    ResolvedId = e.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = e.CanonicalId != SunSignId || hasSuntouched
                }).ToArray()
            };
            var request = new MitigationRequest(0, 0, 5_000) { MarkerKind = markerKind, MarkerTargetObjectId = 1 };
            var action = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(frame, request, combat.Snapshot.Epoch));
            Assert.Equal(expectedKey, action.ActionKey.Value);
            Assert.False(action.IsPreparation);
            var withoutCollective = frame with
            {
                ActionStates = frame.ActionStates.ToArray().Where(e => e.CanonicalId != CollectiveUnconsciousId).ToArray()
            };
            var fallback = Assert.IsType<MitigationAction>(rotation.ResolveMitigation(withoutCollective, request, combat.Snapshot.Epoch));
            Assert.Equal(hasSuntouched ? "sun-sign" : "neutral-sect", fallback.ActionKey.Value);
            Assert.Equal(!hasSuntouched, fallback.IsPreparation);
            return true;
        });
    }

    [Fact]
    public void StandardizedCommandsRegisterCommandSpecAndExecuteCleanly()
    {
        var packageDir = PackageDirectory();
        var assemblyPath = Path.Combine(packageDir, "AstrologianAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var rotation = package.CreateRotation(info.RotationId);
        var manifest = AcrCapabilityExporter.FromRotation(info, rotation, JobCatalog.For(JobId.Astrologian)!);
        var frozen = rotation.Freeze();

        string[] expectedCommands =
        [
            "mit.party.collective_unconscious",
            "mit.party.neutral_sect",
            "mit.party.macrocosmos",
            "ast.detonate_star",
            "mit.party.earthly_star",
            "mit.ally.exaltation",
            "mit.ally.celestial_intersection",
            "util.anti_kb"
        ];

        foreach (var cmd in expectedCommands)
        {
            Assert.Contains(cmd, manifest.CommandNames);
            Assert.True(frozen.CommandHandlers.ContainsKey(cmd), $"Missing command handler for {cmd}");
            var decl = frozen.Commands.Single(c => c.Name == cmd);
            Assert.NotNull(decl.Spec);
        }

        var tank = Ally(FirstAlly, 2, 80, 5, JobId.Paladin, JobRole.Tank);
        var frame = default(CombatFrame) with
        {
            Header = new(1, 1, 1),
            Player = default(PlayerSnapshot) with
            {
                JobId = JobId.Astrologian,
                IsDead = false,
                ObjectId = 1,
                Level = 100,
                PositionYalms = Vector3.Zero,
                HitboxRadiusYalms = 0.5f
            },
            Party = new[] { tank },
            ActionStates = frozen.ActionCatalog.Entries.Select(e => default(ActionStateSnapshot) with
            {
                ActionKey = e.Key,
                Availability = Availability.Available,
                CanonicalId = e.CanonicalId,
                ResolvedId = e.CanonicalId,
                IsUnlocked = true,
                IsUsable = true,
                IsOffCooldown = true,
                IsResourceSufficient = true
            }).ToArray()
        };

        var emptyCtx = new NamedCommandContext(0, default);
        Assert.Equal("collective-unconscious", frozen.CommandHandlers["mit.party.collective_unconscious"](frame, emptyCtx).Intent.ActionKey.Value);
        Assert.Equal("neutral-sect", frozen.CommandHandlers["mit.party.neutral_sect"](frame, emptyCtx).Intent.ActionKey.Value);
        Assert.Equal("macrocosmos", frozen.CommandHandlers["mit.party.macrocosmos"](frame, emptyCtx).Intent.ActionKey.Value);
        var place = frozen.CommandHandlers["mit.party.earthly_star"];
        var detonate = frozen.CommandHandlers["ast.detonate_star"];
        Assert.Equal(NamedCommandResult.Rejected, place(frame, emptyCtx));
        Assert.Equal(NamedCommandResult.Rejected, detonate(frame, emptyCtx));
        frame = WithStarTarget(frame);
        var placed = place(frame, emptyCtx);
        Assert.Equal("earthly-star", placed.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForLocation(new Vector3(8, 0, 0)), placed.Intent.Target);
        var invincible = frame with { Entities = new[] { frame.Entities.Span[0] with { IsInvincible = true } } };
        Assert.Equal(placed.Intent.Target, place(invincible, emptyCtx).Intent.Target);
        var linked = new NamedCommandContext(0, default,
            new Dictionary<string, SettingValue> { ["divination_star"] = SettingValue.FromBool(true) });
        Assert.Equal(NamedCommandResult.Rejected, place(frame, linked));
        foreach (var phase in new[] { EarthlyDominanceStatus, GiantDominanceStatus })
        {
            var active = frame with { Statuses = new[] { new StatusSnapshot(1, phase, 1, 9_000, 1) } };
            Assert.Equal(NamedCommandResult.Rejected, place(active, linked));
            if (phase == EarthlyDominanceStatus)
                Assert.Equal(NamedCommandResult.Rejected, place(active, emptyCtx));
            var manual = detonate(active, linked);
            Assert.Equal("stellar-detonation", manual.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, manual.Intent.Target);
        }
        Assert.Equal("exaltation", frozen.CommandHandlers["mit.ally.exaltation"](frame, emptyCtx).Intent.ActionKey.Value);
        Assert.Equal("celestial-intersection", frozen.CommandHandlers["mit.ally.celestial_intersection"](frame, emptyCtx).Intent.ActionKey.Value);
        Assert.Equal("surecast", frozen.CommandHandlers["util.anti_kb"](frame, emptyCtx).Intent.ActionKey.Value);
    }

    [Fact]
    public void DoesNotDelayDivinationWhenPartyAstrologianHasActiveDivination()
    {
        const int allyDivinationExpiresAt = 15_000;
        var world = World();
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, AstrologianJobFacts.DivinationStatus, 23, allyDivinationExpiresAt, 1)]);

        var run = Run(world, 20_000);

        var div = Assert.Single(run, a => a.ActualId == DivinationId);
        Assert.True(div.SubmittedAtMs < allyDivinationExpiresAt,
            $"Divination should not wait for ally Divination; submitted at {div.SubmittedAtMs}ms.");
    }

    [Fact]
    public void TimelineBurstWindowsGateDivinationAndDotBlacklistSkipsDot()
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

        Assert.DoesNotContain(run, a => a.ActualId == CombustIIIId);
        var div = Assert.Single(run, a => a.ActualId == DivinationId);
        Assert.True(div.SubmittedAtMs >= 10_000, $"Expected Divination to wait until allowed burst window at 10s, fired at {div.SubmittedAtMs}ms.");
    }

    private static CombatFrame WithStarTarget(CombatFrame frame) => frame with
    {
        CurrentTarget = new(Enemy),
        Entities = new[] { default(EntitySnapshot) with
        {
            ObjectId = Enemy, Category = CombatEntityCategory.Hostile, IsHostile = true,
            IsDead = false, IsTargetable = true, PositionYalms = new Vector3(8, 0, 0)
        } }
    };

    [Theory]
    [InlineData(EarthlyDominanceStatus, 9_000, 70, false, false)]
    [InlineData(EarthlyDominanceStatus, 9_000, 38, false, false)]
    [InlineData(EarthlyDominanceStatus, 18_000, 38, false, false)]
    [InlineData(GiantDominanceStatus, 8_000, 70, false, true)]
    [InlineData(GiantDominanceStatus, 8_000, 38, true, false)]
    public void StarDetonationRespectsPhaseAndDivinationMode(uint phase, long remaining, uint hp, bool linked, bool detonate)
    {
        var world = World(100, Ally(FirstAlly, 2, hp, 4), Ally(FirstAlly + 1, 3, hp, 5), Ally(FirstAlly + 2, 4, hp, 6));
        world.SetStatuses([
            new StatusSnapshot(Enemy, CombustIIIStatus, world.Player.ObjectId, 25_000, 1),
            new StatusSnapshot(world.Player.ObjectId, phase, world.Player.ObjectId, remaining, 1)
        ]);
        var run = Run(world, 5_000, linked: linked);
        Assert.Equal(detonate, run.Any(a => a.ActualId == StellarDetonationId));
    }

    [Fact]
    public void LinkedStarWaitsForDivinationAndExpiresInsideTheBuffWithoutDetonation()
    {
        var world = World();
        var timeline = new TimelineSchedule(90_000, [], [], [],
            [new TimelineBurstWindow(20_000, 45_000, TimelineBurstMode.Allowed)]);
        world.SetSchedule(new FightSchedule(timeline));
        var run = Run(world, 42_000, timeline: new StaticCombatTimeline(timeline), linked: true);
        var placed = Assert.Single(run, a => a.ActualId == EarthlyStarId).SubmittedAtMs;
        var divination = Assert.Single(run, a => a.ActualId == DivinationId).SubmittedAtMs;
        Assert.InRange(placed, 10_000L, divination - 1);
        Assert.InRange(placed + 20_000, divination, divination + 19_999);
        Assert.DoesNotContain(run, a => a.ActualId == StellarDetonationId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LinkedStarFollowsBurstToggleAndPrecedesOpener(bool burstEnabled)
    {
        var run = Run(World(), 25_000, burstEnabled: burstEnabled, linked: true);
        Assert.DoesNotContain(run, a => a.ActualId == StellarDetonationId);
        if (!burstEnabled)
        {
            Assert.DoesNotContain(run, a => a.ActualId is EarthlyStarId or DivinationId);
            return;
        }
        var placed = Assert.Single(run, a => a.ActualId == EarthlyStarId);
        var divination = Assert.Single(run, a => a.ActualId == DivinationId);
        Assert.True(placed.SubmittedAtMs < divination.SubmittedAtMs);
        Assert.True(placed.SubmittedAtMs + 20_000 >= divination.SubmittedAtMs);
    }

    // 用真实热键、命令和调度链验证战前预放也能手动引爆；不能只直接调用命令处理器。
    [Theory]
    [InlineData(false, 4_000L, EarthlyDominanceStatus)]
    [InlineData(false, null, GiantDominanceStatus)]
    [InlineData(true, null, EarthlyDominanceStatus)]
    [InlineData(false, null, 0u)]
    public void DetonateHotkeyOnlyTriggersAnExistingStar(bool inCombat, long? countdown, uint phase)
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = inCombat, CountdownRemainingMs = countdown });
        var self = Self();
        world.SetEntities([self with { Snapshot = self.Snapshot with { InCombat = inCombat } }]);
        world.SetCurrentTarget(null);
        if (phase != 0)
            world.SetStatuses([new(world.Player.ObjectId, phase, world.Player.ObjectId, 8_000, 1)]);

        InRotation(world, mitigate: false, heal: true, (host, combat, _) =>
        {
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;
            var input = Assert.IsType<HeadlessHotkeyInput>(App.Resolve<ICombatHotkeyInput>());
            for (var tick = 0; tick < 16; tick++)
            {
                input.Detonate = tick == 2;
                world.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            var attempts = combat.Snapshot.Attempts;
            Assert.DoesNotContain(attempts, a => a.ActualId == EarthlyStarId);
            if (phase == 0)
                Assert.DoesNotContain(attempts, a => a.ActualId == StellarDetonationId);
            else
                Assert.Single(attempts, a => a.ActualId == StellarDetonationId && a.State == ActionAttemptState.Confirmed);
            return true;
        }, linked: true);
    }

    [Fact]
    public void DetonateOverlayButtonAcceptsAnActiveStarOutOfCombat()
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null });
        world.SetStatuses([new(world.Player.ObjectId, EarthlyDominanceStatus, world.Player.ObjectId, 9_000, 1)]);
        InRotation(world, mitigate: false, heal: true, (host, combat, _) =>
        {
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;
            world.Advance(100);
            host.MockFramework.TriggerFrame();
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            var dispatcher = App.Resolve<IBindingDispatcher>();
            Assert.True(ui.InvokeHotkey("ast.detonate_star", candidate => dispatcher.Dispatch(
                new Binding(BindingKind.Command, candidate.Name), ui.SessionKey, candidate.HotkeyKey).Accepted));
            for (var tick = 0; tick < 12; tick++)
            {
                world.Advance(100);
                host.MockFramework.TriggerFrame();
            }
            Assert.Single(combat.Snapshot.Attempts, a => a.ActualId == StellarDetonationId && a.State == ActionAttemptState.Confirmed);
            return true;
        }, linked: true);
    }

    [Fact]
    public void CountdownPlacesStarBeforePullAndReservesTheNextOneForSecondDivination()
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 8_000 });
        var self = Self();
        var enemy = Hostile(Enemy, 3, dummy: true);
        world.SetEntities([self with { Snapshot = self.Snapshot with { InCombat = false } },
            enemy with { Snapshot = enemy.Snapshot with { InCombat = false } }]);
        InRotation(world, mitigate: false, heal: true, (host, combat, _) =>
        {
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;
            var stars = new HashSet<long>();
            var buffs = new HashSet<long>();
            for (var elapsed = -8_000; elapsed < 145_000; elapsed += 100)
            {
                world.Advance(100);
                if (elapsed == 0)
                    world.SetEntities([self, enemy]);
                world.SetEncounter(world.Encounter with
                {
                    InCombat = elapsed >= 0,
                    CountdownRemainingMs = elapsed < 0 ? -elapsed : null,
                    CombatElapsedMs = elapsed >= 0 ? elapsed : null
                });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
                foreach (var attempt in combat.Snapshot.Attempts)
                {
                    if (attempt.State != ActionAttemptState.Confirmed)
                        continue;
                    if (attempt.ActualId == EarthlyStarId)
                        stars.Add(attempt.SubmittedAtMs);
                    if (attempt.ActualId == DivinationId)
                        buffs.Add(attempt.SubmittedAtMs);
                    Assert.NotEqual(StellarDetonationId, attempt.ActualId);
                }
            }
            Assert.Equal(2, stars.Count);
            Assert.Equal(2, buffs.Count);
            Assert.InRange(buffs.Min() - stars.Min(), 8_000L, 13_000L);
            Assert.InRange(buffs.Max() - stars.Max(), 7_000L, 13_000L);
            return true;
        }, linked: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TrashStarRequiresContinuousPlayerStandstillEvenWhenChangingTargets(bool groupHealing)
    {
        InRotation(World(), mitigate: false, heal: groupHealing, (_, combat, rotation) =>
        {
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var frame = WithStarTarget(default(CombatFrame) with
            {
                Player = default(PlayerSnapshot) with
                {
                    ObjectId = 1, JobId = JobId.Astrologian, Level = 100, IsDead = false,
                    PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f, CurrentHp = 100, MaxHp = 100
                },
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 60_000 },
                Party = groupHealing ? new[] { Ally(20, 2, 60, 3), Ally(21, 3, 60, 4), Ally(22, 4, 60, 5) } : Array.Empty<PartyMemberSnapshot>(),
                ActionStates = rotation.ActionCatalog.Entries.Where(e => e.CanonicalId == EarthlyStarId)
                    .Select(e => default(ActionStateSnapshot) with
                    {
                        ActionKey = e.Key, Availability = Availability.Available, CanonicalId = e.CanonicalId,
                        ResolvedId = e.CanonicalId, IsUnlocked = true, IsUsable = true
                    }).ToArray()
            });
            var enemy = frame.Entities.Span[0];
            bool Places(long ms, bool moving, ulong id = Enemy, bool boss = false, bool dummy = false)
            {
                var sample = frame with
                {
                    Header = new(ms, 1, 1),
                    Player = frame.Player with { IsMoving = moving },
                    CurrentTarget = new(id),
                    Entities = new[] { enemy with { ObjectId = id, IsBoss = boss, IsDummy = dummy, IsMoving = true } }
                };
                var result = rotation.Resolve(sample, ogcd, combat.Snapshot.Epoch);
                return result.Outcome == ResolverOutcome.Execute && result.Intent.ActionKey.Value == "earthly-star";
            }

            Assert.False(Places(100, true));
            Assert.False(Places(200, false));
            Assert.False(Places(1_699, false));
            Assert.False(Places(1_700, true));
            Assert.False(Places(1_800, false));
            Assert.False(Places(3_299, false, Enemy + 1));
            Assert.True(Places(3_300, false, Enemy + 1));
            Assert.False(Places(3_301, true));
            Assert.True(Places(3_302, true, boss: true));
            Assert.True(Places(3_303, true, dummy: true));
            return true;
        });
    }

    [Fact]
    public void StarPrepullUsesCurrentHostileAndWaitsUntilFiveAndAHalfSeconds()
    {
        InRotation(World(), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var pull = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Always).Key;
            var frame = WithStarTarget(default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    ObjectId = 1, JobId = JobId.Astrologian, Level = 100, IsDead = false, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                Encounter = default(EncounterSnapshot) with { InCombat = false, CountdownRemainingMs = 6_000 },
                ActionStates = rotation.ActionCatalog.Entries.Where(e => e.CanonicalId is DivinationId or EarthlyStarId)
                    .Select(e => default(ActionStateSnapshot) with
                    {
                        ActionKey = e.Key, Availability = Availability.Available, CanonicalId = e.CanonicalId,
                        ResolvedId = e.CanonicalId, IsUnlocked = true, IsUsable = true, CooldownRemainingMs = 0
                    }).ToArray()
            });
            var epoch = combat.Snapshot.Epoch;
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame, pull, epoch).Outcome);
            frame = frame with { Header = new(1_000, 1, 1), Encounter = frame.Encounter with { CountdownRemainingMs = 5_500 } };
            frame = frame with
            {
                Player = frame.Player with { IsMoving = true },
                Entities = new[] { frame.Entities.Span[0] with { IsBoss = false, IsDummy = false } }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(frame with { CurrentTarget = default }, pull, epoch).Outcome);
            var placed = rotation.Resolve(frame, pull, epoch);
            Assert.Equal("earthly-star", placed.Intent.ActionKey.Value);
            Assert.True(placed.Intent.PrePull);
            Assert.Equal(ActionTarget.ForLocation(new Vector3(8, 0, 0)), placed.Intent.Target);
            return true;
        }, linked: true);
    }

    [Fact]
    public void HoroscopeDoesNotDoubleTapImmediatelyAndPreMitigatesIncomingMultiHitAndTankBuster()
    {
        var tank = Ally(FirstAlly, 2, 100, 4, JobId.Paladin, JobRole.Tank);
        var timeline = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [
                new TimelineEncounterEvent("tb-1", 1_000, 9001, "Buster", 2_500, 3_500,
                    TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High),
                new TimelineEncounterEvent("mh-1", 1_500, 9002, "MultiHit", 3_000, 4_500,
                    TimelineEncounterEventKind.MultiHit, TimelineDamageType.Magical, TimelineEventSeverity.High)
            ]);
        var world = World(100, tank);
        world.SetStatuses([new StatusSnapshot(Enemy, CombustIIIStatus, world.Player.ObjectId, 25_000, 1)]);
        var run = Run(world, 4_000, mitigate: true, heal: true, timeline: new StaticCombatTimeline(timeline));

        Assert.Contains(run, a => a.ActualId == ExaltationId && a.TargetObjectId == tank.ObjectId);
        Assert.Contains(run, a => a.ActualId == MacrocosmosId);

        InRotation(World(), mitigate: true, heal: true, (_, _, rotation) =>
        {
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var allies = new[]
            {
                Ally(FirstAlly, 2, 70, 4, JobId.Paladin, JobRole.Tank),
                Ally(FirstAlly + 1, 3, 70, 5, JobId.Dragoon, JobRole.MeleeDps),
                Ally(FirstAlly + 2, 4, 72, 6, JobId.Bard, JobRole.RangedDps)
            };
            var states = rotation.ActionCatalog.Entries.Select(e => default(ActionStateSnapshot) with
            {
                ActionKey = e.Key,
                Availability = Availability.Available,
                CanonicalId = e.CanonicalId,
                ResolvedId = e.CanonicalId == 16557u ? 16558u : e.CanonicalId,
                IsUnlocked = true,
                IsUsable = e.CanonicalId is 16557u,
                IsOffCooldown = e.CanonicalId is 16557u
            }).ToArray();

            var unupgradedFrame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = new PlayerSnapshot(1, JobId.Astrologian, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000, false, false, null, null, false, true, Enemy) { HitboxRadiusYalms = 0.5f },
                Party = allies,
                Entities = new[] { Self().Snapshot, PartyEntity(allies[0]).Snapshot, PartyEntity(allies[1]).Snapshot, PartyEntity(allies[2]).Snapshot },
                Statuses = new[] { new StatusSnapshot(1, 1890u, 1, 8_000, 1) },
                ActionStates = states,
                ExecutionWindow = new ExecutionWindow(0, 2500, 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };

            // 持有未升级 Horoscope(1890) 且剩余 8s（非危急血线）时不应立即引爆。
            Assert.NotEqual("horoscope", rotation.Resolve(unupgradedFrame, ogcdKey, 1).Intent.ActionKey.Value);

            var upgradedFrame = unupgradedFrame with
            {
                Statuses = new[] { new StatusSnapshot(1, 1891u, 1, 20_000, 1) }
            };
            var upgradedDecision = rotation.Resolve(upgradedFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, upgradedDecision.Outcome);
            Assert.Equal("horoscope", upgradedDecision.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void MacrocosmosIsNotUsedAsPlainGroupHealWithoutIncomingRaidwide()
    {
        var first = Ally(FirstAlly, 2, 45, 4, JobId.Paladin, JobRole.Tank);
        var second = Ally(FirstAlly + 1, 3, 50, 5, JobId.Dragoon, JobRole.MeleeDps);
        var third = Ally(FirstAlly + 2, 4, 55, 6, JobId.Bard, JobRole.RangedDps);
        var world = World(100, first, second, third);
        world.SetStatuses([new StatusSnapshot(Enemy, CombustIIIStatus, world.Player.ObjectId, 25_000, 1)]);

        var run = Run(world, 4_000, mitigate: false, heal: true);

        Assert.DoesNotContain(run, a => a.ActualId == MacrocosmosId);
        Assert.Contains(run, a => a.ActualId == HeliosConjunctionId);
    }

    [Theory]
    [InlineData(TimelineEncounterEventKind.Raidwide, TimelineEventSeverity.High, 3_000, null, true)]
    [InlineData(TimelineEncounterEventKind.MultiHit, TimelineEventSeverity.Medium, 3_000, null, true)]
    [InlineData(TimelineEncounterEventKind.Bleed, TimelineEventSeverity.Medium, 3_000, null, true)]
    [InlineData(TimelineEncounterEventKind.Raidwide, TimelineEventSeverity.Medium, 3_000, null, false)]
    [InlineData(TimelineEncounterEventKind.Raidwide, TimelineEventSeverity.High, 500, null, false)]
    [InlineData(TimelineEncounterEventKind.Raidwide, TimelineEventSeverity.High, 8_000, null, false)]
    [InlineData(null, null, 0, 3_000L, true)]
    [InlineData(null, null, 0, 500L, false)]
    [InlineData(null, null, 0, 8_000L, false)]
    public void MacrocosmosOnlyPreplacesWithinIncomingRaidwideWindow(
        TimelineEncounterEventKind? kind,
        TimelineEventSeverity? severity,
        long impactInMs,
        long? worldHintRaidwideMs,
        bool expected)
    {
        const long nowMs = 1_000;
        var impactAtMs = nowMs + impactInMs;
        var offsetMs = Math.Max(0, impactAtMs - 1_000);
        var impactOffsetMs = impactAtMs - offsetMs;
        var timeline = kind is { } eventKind && severity is { } eventSeverity
            ? new TimelineSchedule(
                60_000,
                [],
                [],
                [],
                [],
                [
                    new TimelineEncounterEvent("rw-1", offsetMs, 9003, "Raidwide", 1_000, impactOffsetMs,
                        eventKind, TimelineDamageType.Magical, eventSeverity)
                ])
            : null;

        InRotation(World(), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:astrologian-gcd").Key;
            var states = rotation.ActionCatalog.Entries.Select(e => default(ActionStateSnapshot) with
            {
                ActionKey = e.Key,
                Availability = Availability.Available,
                CanonicalId = e.CanonicalId,
                ResolvedId = e.CanonicalId,
                IsUnlocked = true,
                IsUsable = e.CanonicalId is MacrocosmosId,
                IsOffCooldown = e.CanonicalId is MacrocosmosId
            }).ToArray();

            var frame = default(CombatFrame) with
            {
                Header = new(nowMs, 1, 1),
                Player = new PlayerSnapshot(1, JobId.Astrologian, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000, false, false, null, null, false, true, Enemy) { HitboxRadiusYalms = 0.5f },
                Encounter = new EncounterSnapshot(true, nowMs, null, 1, 1, DutyState.InProgress, 0, false, true, false, null),
                Entities = new[] { Self().Snapshot, Hostile(Enemy, 8).Snapshot },
                ActionStates = states,
                ExecutionWindow = new ExecutionWindow(1, 2500, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, true, false, false, false, false),
                WorldHints = worldHintRaidwideMs is { } hintMs
                    ? new WorldHints { IsAvailable = true, NextRaidwideInMs = hintMs }
                    : default
            };

            var decision = rotation.Resolve(frame, gcdKey, combat.Snapshot.Epoch);
            Assert.Equal(expected, decision.Outcome == ResolverOutcome.Execute && decision.Intent.ActionKey.Value == "macrocosmos");
            return true;
        }, timeline: timeline is null ? null : new StaticCombatTimeline(timeline));
    }

    [Fact]
    public void MicrocosmosHoldsForWorldHintRaidwideAndDetonatesOnceSafe()
    {
        InRotation(World(), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var allies = new[]
            {
                Ally(FirstAlly, 2, 60, 4, JobId.Paladin, JobRole.Tank),
                Ally(FirstAlly + 1, 3, 60, 5, JobId.Dragoon, JobRole.MeleeDps),
                Ally(FirstAlly + 2, 4, 60, 6, JobId.Bard, JobRole.RangedDps)
            };
            var states = rotation.ActionCatalog.Entries.Select(e => default(ActionStateSnapshot) with
            {
                ActionKey = e.Key,
                Availability = Availability.Available,
                CanonicalId = e.CanonicalId,
                ResolvedId = e.CanonicalId,
                IsUnlocked = true,
                IsUsable = e.CanonicalId is MicrocosmosId,
                IsOffCooldown = e.CanonicalId is MicrocosmosId
            }).ToArray();

            var holdingFrame = default(CombatFrame) with
            {
                Header = new(1_000, 1, 1),
                Player = new PlayerSnapshot(1, JobId.Astrologian, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000, false, false, null, null, false, true, Enemy) { HitboxRadiusYalms = 0.5f },
                Encounter = new EncounterSnapshot(true, 1_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null),
                Party = allies,
                Entities = new[] { Self().Snapshot, PartyEntity(allies[0]).Snapshot, PartyEntity(allies[1]).Snapshot, PartyEntity(allies[2]).Snapshot },
                Statuses = new[] { new StatusSnapshot(1, MacrocosmosStatus, 1, 12_000, 1) },
                ActionStates = states,
                ExecutionWindow = new ExecutionWindow(1, 2500, 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false),
                WorldHints = new WorldHints { IsAvailable = true, NextRaidwideInMs = 2_000 }
            };

            Assert.NotEqual("microcosmos", rotation.Resolve(holdingFrame, ogcdKey, combat.Snapshot.Epoch).Intent.ActionKey.Value);

            var safeFrame = holdingFrame with { WorldHints = default };
            var decision = rotation.Resolve(safeFrame, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, decision.Outcome);
            Assert.Equal("microcosmos", decision.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void MicrocosmosAndEarthlyStarHoldThroughFinalRaidwideCastMargin()
    {
        var raidwide = new TimelineEncounterEvent("rw", 4_000, 9201, "Raidwide", 3_000, 3_000,
            TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High);
        var timeline = new TimelineSchedule(120_000, [], [], [], [], [raidwide]);
        var allies = new[]
        {
            Ally(FirstAlly, 2, 60, 4, JobId.Paladin, JobRole.Tank),
            Ally(FirstAlly + 1, 3, 60, 5, JobId.Dragoon, JobRole.MeleeDps),
            Ally(FirstAlly + 2, 4, 60, 6, JobId.Bard, JobRole.RangedDps)
        };

        InRotation(World(100, allies), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;
            var castingBoss = Hostile(Enemy, 8).Snapshot with
            {
                IsBoss = true,
                IsCasting = true,
                CastActionId = 9201,
                CastRemainingMs = 400
            };

            // 1. 团伤最后 400ms 读条末段时，小宇宙必须继续保留，不得抢在伤害前引爆。
            var microFrame = BuildAstrologianResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: allies,
                enemies: [castingBoss],
                statuses: [new StatusSnapshot(1, MacrocosmosStatus, 1, 10_000, 1)],
                gauge: new AstrologianGauge(AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianDraw.Astral),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new()
                {
                    ["divination"] = 90_000,
                    ["astral-draw"] = 40_000,
                    ["lightspeed"] = 60_000,
                    ["celestial-opposition"] = 60_000,
                    ["earthly-star"] = 60_000,
                    ["horoscope"] = 60_000,
                    ["essential-dignity"] = 40_000,
                    ["celestial-intersection"] = 30_000,
                    ["minor-arcana"] = 30_000,
                    ["play-i"] = 30_000,
                    ["play-ii"] = 30_000,
                    ["play-iii"] = 30_000,
                    ["oracle"] = 30_000
                }) with
            {
                Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };
            Assert.NotEqual("microcosmos", rotation.Resolve(microFrame, ogcdKey, epoch).Intent.ActionKey.Value);

            var safeBoss = castingBoss with { IsCasting = false, CastActionId = null, CastRemainingMs = null };
            var safeMicroFrame = microFrame with
            {
                Header = new(1_000, 1, 2),
                Encounter = microFrame.Encounter with { CombatElapsedMs = 8_000 },
                Entities = new[]
                {
                    Self().Snapshot,
                    safeBoss,
                    PartyEntity(allies[0]).Snapshot,
                    PartyEntity(allies[1]).Snapshot,
                    PartyEntity(allies[2]).Snapshot
                }
            };
            Assert.Equal("microcosmos", rotation.Resolve(safeMicroFrame, ogcdKey, epoch).Intent.ActionKey.Value);

            // 2. 满血团伤最后 400ms 读条末段时，成熟巨星（剩余 5s）必须保留到吃伤后再引爆，避免空炸。
            var healthyTank = Ally(FirstAlly, 2, 100, 4, JobId.Paladin, JobRole.Tank);
            var starFrame = BuildAstrologianResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [healthyTank],
                enemies: [castingBoss],
                statuses: [new StatusSnapshot(1, GiantDominanceStatus, 1, 5_000, 1)],
                gauge: new AstrologianGauge(AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianDraw.Astral),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new()
                {
                    ["divination"] = 90_000,
                    ["astral-draw"] = 40_000,
                    ["lightspeed"] = 60_000,
                    ["minor-arcana"] = 30_000,
                    ["play-i"] = 30_000,
                    ["play-ii"] = 30_000,
                    ["play-iii"] = 30_000,
                    ["oracle"] = 30_000
                }) with
            {
                Header = new(1_500, 1, 3),
                Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };
            Assert.NotEqual("stellar-detonation", rotation.Resolve(starFrame, ogcdKey, epoch).Intent.ActionKey.Value);

            var safeStarFrame = starFrame with
            {
                Header = new(2_000, 1, 4),
                Encounter = starFrame.Encounter with { CombatElapsedMs = 8_000 },
                Entities = new[] { Self().Snapshot, safeBoss, PartyEntity(healthyTank).Snapshot }
            };
            var detonatedStar = rotation.Resolve(safeStarFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, detonatedStar.Outcome);
            Assert.Equal("stellar-detonation", detonatedStar.Intent.ActionKey.Value);
            return true;
        }, timeline: new StaticCombatTimeline(timeline));
    }

    [Fact]
    public void NonUrgentSupportCardsYieldToBurstOgcdsAndReadyGcdThenWeaveWhenFree()
    {
        var chippedTank = Ally(FirstAlly, 2, 80, 4, JobId.Paladin, JobRole.Tank);
        InRotation(World(100, chippedTank), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:astrologian-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            var burstFrame = BuildAstrologianResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [chippedTank],
                enemies: [Hostile(Enemy, 8, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, CombustIIIStatus, 1, 25_000, 1)],
                gauge: new AstrologianGauge(AstrologianCard.Balance, AstrologianCard.Arrow, AstrologianCard.Spire, AstrologianCard.Lord, AstrologianDraw.Umbral),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new()
                {
                    ["astral-draw"] = 40_000,
                    ["earthly-star"] = 40_000,
                    ["oracle"] = 30_000
                }) with
            {
                Encounter = new EncounterSnapshot(true, 10_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };

            // 1. 坦克 80% 血非紧急场景下，占卜优先于 Play II / Play III。
            var burstDecision = rotation.Resolve(burstFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, burstDecision.Outcome);
            Assert.Equal("divination", burstDecision.Intent.ActionKey.Value);

            // 2. GCD 与 oGCD 同时就绪时，非紧急辅助牌不阻断已就绪 GCD。
            var readyGcdFrame = burstFrame with
            {
                ExecutionWindow = new ExecutionWindow(0, 2_500, 0, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, true, true, true, false, false)
            };
            var gcdDecision = rotation.Resolve(readyGcdFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, gcdDecision.Outcome);
            Assert.Equal("malefic", gcdDecision.Intent.ActionKey.Value);

            // 3. 爆发与进攻牌打完后，Play II 正常在空余织入窗挂给 80% 血坦克。
            var freeWeaveFrame = BuildAstrologianResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [chippedTank],
                enemies: [Hostile(Enemy, 8, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, CombustIIIStatus, 1, 25_000, 1)],
                gauge: new AstrologianGauge(AstrologianCard.None, AstrologianCard.Arrow, AstrologianCard.Spire, AstrologianCard.None, AstrologianDraw.Umbral),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new()
                {
                    ["divination"] = 90_000,
                    ["lightspeed"] = 60_000,
                    ["astral-draw"] = 40_000,
                    ["earthly-star"] = 40_000,
                    ["play-i"] = 30_000,
                    ["minor-arcana"] = 30_000,
                    ["oracle"] = 30_000
                }) with
            {
                Encounter = new EncounterSnapshot(true, 20_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null)
            };
            var supportDecision = rotation.Resolve(freeWeaveFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, supportDecision.Outcome);
            Assert.Equal("play-ii", supportDecision.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(chippedTank.ObjectId), supportDecision.Intent.Target);
            return true;
        });
    }

    [Theory]
    [InlineData(EarthlyDominanceStatus, false)]
    [InlineData(GiantDominanceStatus, true)]
    public void TimelineFightEndSkipsDotAndOnlyDetonatesMatureStar(uint phase, bool detonate)
    {
        var world = World();
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, phase, world.Player.ObjectId, 9_000, 1)]);
        var timeline = new TimelineSchedule(
            2_000,
            [],
            [],
            [],
            [new TimelineBurstWindow(10_000, 25_000, TimelineBurstMode.Allowed)]);
        world.SetSchedule(new FightSchedule(timeline));

        var run = Run(world, 2_000, timeline: new StaticCombatTimeline(timeline));

        Assert.DoesNotContain(run, a => a.ActualId == CombustIIIId);
        Assert.Equal(detonate, run.Any(a => a.ActualId == StellarDetonationId));
    }

    [Fact]
    public void CollectiveUnconsciousResumesDamageWhileTheChannelStatusIsStillPresent()
    {
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
        var self = Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        Assert.True(world.TryUseAction(CollectiveUnconsciousId, Framework.MemApi.NativeActionKind.Action, self).Succeeded,
            world.LastFailureReason);
        world.Advance(400);
        Assert.True(world.TryGetStatus(AstrologianJobFacts.CollectiveUnconsciousStatus, (uint)world.Player.ObjectId, out _));

        var run = Run(world, 3_000, heal: false);
        Assert.Contains(run, a => a.ActualId is CombustIIIId or FallMaleficId);
        Assert.DoesNotContain(run, a => a.ActualId == CollectiveUnconsciousId);
    }

    [Theory]
    [InlineData(848u, 1UL, 12_000L, false)]
    [InlineData(848u, 1UL, null, false)]
    [InlineData(849u, 1UL, 0L, false)]
    [InlineData(956u, 1UL, 15_000L, false)]
    [InlineData(848u, 0xE0000000UL, 0L, false)]
    [InlineData(849u, FirstAlly, 10_000L, true)]
    [InlineData(956u, FirstAlly, 15_000L, true)]
    [InlineData(848u, 1UL, -1L, true)]
    public void CollectiveUnconsciousWaitsOnlyForOurOwnEffect(uint status, ulong source, long? remainingMs, bool wait)
    {
        InRotation(World(), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:astrologian-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var countdownKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Always).Key;
            var ally = Ally(FirstAlly, 2, 20, 4, JobId.Paladin, JobRole.Tank);

            var baseFrame = WithStarTarget(default(CombatFrame) with
            {
                Header = new(5_000, 1, 1),
                Player = new PlayerSnapshot(1, JobId.Astrologian, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000, false, false, null, null, false, true, Enemy)
                {
                    HitboxRadiusYalms = 0.5f
                },
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 10_000 },
                Party = new[] { ally },
                ActionStates = rotation.ActionCatalog.Entries.Select(e => default(ActionStateSnapshot) with
                {
                    ActionKey = e.Key,
                    Availability = Availability.Available,
                    CanonicalId = e.CanonicalId,
                    ResolvedId = e.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = true,
                    IsOffCooldown = true,
                    IsResourceSufficient = true
                }).ToArray(),
                ExecutionWindow = new ExecutionWindow(0, 2_500, 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            });

            var normalGcd = rotation.Resolve(baseFrame, gcdKey, combat.Snapshot.Epoch);
            var normalOgcd = rotation.Resolve(baseFrame, ogcdKey, combat.Snapshot.Epoch);
            Assert.NotEqual(ResolverOutcome.StopLane, normalGcd.Outcome);
            Assert.Equal(ResolverOutcome.Execute, normalOgcd.Outcome);

            var pending = new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, AstrologianActions.CollectiveUnconscious.Key,
                CollectiveUnconsciousId, 1, 1, null, 4_800, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var afterUse = baseFrame with
            {
                ExecutionHistory = new(new[] { pending }),
                Statuses = new[] { new StatusSnapshot(1, status, source, remainingMs, 1) { IsPermanent = remainingMs == 0L } }
            };
            Assert.Equal(wait ? ResolverOutcome.StopLane : normalGcd.Outcome, rotation.Resolve(afterUse, gcdKey, combat.Snapshot.Epoch).Outcome);
            var nextOgcd = rotation.Resolve(afterUse, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(wait ? ResolverOutcome.StopLane : ResolverOutcome.Execute, nextOgcd.Outcome);
            if (!wait)
                Assert.Equal(normalOgcd.Intent.ActionKey, nextOgcd.Intent.ActionKey);

            var countdown = afterUse with
            {
                Encounter = default(EncounterSnapshot) with { InCombat = false, CountdownRemainingMs = 4_000 }
            };
            Assert.Equal(wait, rotation.Resolve(countdown, countdownKey, combat.Snapshot.Epoch).Outcome == ResolverOutcome.StopLane);
            return true;
        }, linked: true);
    }

    [Theory]
    [InlineData(ExecutionHistoryState.Submitted, 1_199, true)]
    [InlineData(ExecutionHistoryState.Submitted, 1_201, false)]
    [InlineData(ExecutionHistoryState.Confirmed, 100, false)]
    [InlineData(ExecutionHistoryState.Rejected, 100, false)]
    [InlineData(ExecutionHistoryState.TimedOut, 100, false)]
    [InlineData(ExecutionHistoryState.Cancelled, 100, false)]
    public void CollectiveUnconsciousReleasesOnConfirmationOrExpirationWithoutStatus(
        ExecutionHistoryState state, int elapsedMs, bool wait)
    {
        InRotation(World(), mitigate: true, heal: true, (_, combat, rotation) =>
        {
            var pending = new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, AstrologianActions.CollectiveUnconscious.Key,
                CollectiveUnconsciousId, 1, 1, null, 1_000, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var latest = pending with
            {
                Sequence = 2, State = state, OccurredAtMs = 1_000 + elapsedMs,
                Evidence = state switch
                {
                    ExecutionHistoryState.Confirmed => ExecutionEvidenceKind.ActionEffect,
                    ExecutionHistoryState.TimedOut => ExecutionEvidenceKind.HostTimeout,
                    _ => ExecutionEvidenceKind.HostCancellation,
                }
            };
            var frame = BuildAstrologianResolveFrame(rotation.ActionCatalog, false, [], [Hostile(Enemy, 8, dummy: true).Snapshot],
                [], new AstrologianGauge(AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianDraw.Astral),
                canSubmitGcd: true, canSubmitOgcd: false) with
            {
                Header = new(1_000 + elapsedMs, 1, 1),
                ExecutionHistory = new(state == ExecutionHistoryState.Submitted ? new[] { pending } : new[] { pending, latest })
            };
            var gcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:astrologian-gcd").Key;
            Assert.Equal(wait ? ResolverOutcome.StopLane : ResolverOutcome.Execute, rotation.Resolve(frame, gcd, combat.Snapshot.Epoch).Outcome);
            return true;
        });
    }

    [Fact]
    public void WalkingDeadPrioritizesRescueWhileLivingDeadDefersSingleHeals()
    {
        InRotation(World(), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:astrologian-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;

            var drk = Ally(FirstAlly, 2, 60, 4, JobId.DarkKnight, JobRole.Tank);
            var hurtDps = Ally(FirstAlly + 1, 3, 25, 5, JobId.Dragoon, JobRole.MeleeDps);
            var enemy = default(EntitySnapshot) with
            {
                ObjectId = Enemy,
                Category = CombatEntityCategory.Hostile,
                IsHostile = true,
                IsDead = false,
                IsTargetable = true,
                PositionYalms = new Vector3(8, 0, 0)
            };

            var baseFrame = default(CombatFrame) with
            {
                Header = new(5_000, 1, 1),
                Player = new PlayerSnapshot(1, JobId.Astrologian, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000, false, false, null, null, false, true, Enemy)
                {
                    HitboxRadiusYalms = 0.5f
                },
                CurrentTarget = new(Enemy),
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 15_000 },
                Entities = new[] { enemy, PartyEntity(drk).Snapshot, PartyEntity(hurtDps).Snapshot },
                ActionStates = rotation.ActionCatalog.Entries.Select(e => default(ActionStateSnapshot) with
                {
                    ActionKey = e.Key,
                    Availability = Availability.Available,
                    CanonicalId = e.CanonicalId,
                    ResolvedId = e.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = true,
                    IsOffCooldown = true,
                    IsResourceSufficient = true
                }).ToArray(),
                ExecutionWindow = new ExecutionWindow(0, 2_500, 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };

            // 死而不僵（811）激活时优先抢救暗骑（即使其他队友血量更低）。
            var walkingDeadFrame = baseFrame with
            {
                Party = new[] { drk, hurtDps },
                Statuses = new[] { new StatusSnapshot(drk.ObjectId, 811u, drk.ObjectId, 6_000, 1) }
            };
            var edDecision = rotation.Resolve(walkingDeadFrame, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, edDecision.Outcome);
            Assert.Equal("essential-dignity", edDecision.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(drk.ObjectId), edDecision.Intent.Target);

            var withoutEd = walkingDeadFrame with
            {
                ActionStates = walkingDeadFrame.ActionStates.ToArray()
                    .Select(s => s.CanonicalId == EssentialDignityId ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 20_000 } : s)
                    .ToArray()
            };
            var intersectionDecision = rotation.Resolve(withoutEd, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, intersectionDecision.Outcome);
            Assert.Equal("celestial-intersection", intersectionDecision.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(drk.ObjectId), intersectionDecision.Intent.Target);

            var withoutOgcdHeals = withoutEd with
            {
                ActionStates = withoutEd.ActionStates.ToArray()
                    .Select(s => s.CanonicalId == CelestialIntersectionId ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 20_000 } : s)
                    .ToArray(),
                ExecutionWindow = withoutEd.ExecutionWindow with { CanSubmitOgcd = false }
            };
            var gcdHeal = rotation.Resolve(withoutOgcdHeals, gcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, gcdHeal.Outcome);
            Assert.Equal("benefic-ii", gcdHeal.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(drk.ObjectId), gcdHeal.Intent.Target);

            // 行尸走肉（810）待触发期间暂缓高价值单奶，避免触发前浪费。
            var lowDrk = Ally(FirstAlly, 2, 15, 4, JobId.DarkKnight, JobRole.Tank);
            var livingDeadFrame = baseFrame with
            {
                Party = new[] { lowDrk },
                Entities = new[] { enemy, PartyEntity(lowDrk).Snapshot },
                Statuses = new[] { new StatusSnapshot(lowDrk.ObjectId, 810u, lowDrk.ObjectId, 8_000, 1) }
            };
            var ogcdLivingDead = rotation.Resolve(livingDeadFrame, ogcdKey, combat.Snapshot.Epoch);
            Assert.NotEqual("essential-dignity", ogcdLivingDead.Intent.ActionKey.Value);
            Assert.NotEqual("celestial-intersection", ogcdLivingDead.Intent.ActionKey.Value);

            var gcdLivingDead = rotation.Resolve(livingDeadFrame with
            {
                ExecutionWindow = livingDeadFrame.ExecutionWindow with { CanSubmitOgcd = false }
            }, gcdKey, combat.Snapshot.Epoch);
            Assert.NotEqual("benefic-ii", gcdLivingDead.Intent.ActionKey.Value);
            Assert.NotEqual("benefic", gcdLivingDead.Intent.ActionKey.Value);
            Assert.NotEqual("aspected-benefic", gcdLivingDead.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void DungeonTrashEarthlyStarRequiresMotionSettledWhileBossBypasses()
    {
        var trashWorld = World();
        trashWorld.SetEncounter(trashWorld.Encounter with
        {
            InCombat = true,
            CombatElapsedMs = 30_000,
            IsDungeon = true,
            IsHighEndDuty = false,
            InBossBattle = false
        });
        trashWorld.SetEntities([Self(), Hostile(Enemy, 5, dummy: false) with
        {
            Snapshot = Hostile(Enemy, 5, dummy: false).Snapshot with { IsBoss = false }
        }]);
        trashWorld.SetPlayer(trashWorld.Player with { IsMoving = true });
        trashWorld.SetStatuses([new StatusSnapshot(Enemy, CombustIIIStatus, trashWorld.Player.ObjectId, 25_000, 1)]);

        InRotation(trashWorld, mitigate: false, heal: true, (host, combat, _) =>
        {
            combat.IsAoeEnabled = true;
            combat.IsBurstEnabled = false;
            combat.IsEnabled = true;

            for (var ms = 0; ms < 4_500; ms += 100)
            {
                trashWorld.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }
            Assert.DoesNotContain(combat.Snapshot.Attempts, a => a.ActualId == EarthlyStarId);

            // 停稳不足 1s 时仍不放置地星，站稳满 1.5s 后才放置。
            trashWorld.SetPlayer(trashWorld.Player with { IsMoving = false });
            for (var ms = 0; ms < 800; ms += 100)
            {
                trashWorld.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }
            Assert.DoesNotContain(combat.Snapshot.Attempts, a => a.ActualId == EarthlyStarId);

            for (var ms = 0; ms < 2_500; ms += 100)
            {
                trashWorld.Advance(100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }
            Assert.Contains(combat.Snapshot.Attempts, a => a.ActualId == EarthlyStarId && a.State == ActionAttemptState.Confirmed);
            return true;
        });

        var bossWorld = World();
        bossWorld.SetEncounter(bossWorld.Encounter with { InCombat = true, CombatElapsedMs = 30_000, IsDungeon = true, InBossBattle = true });
        bossWorld.SetEntities([Self(), Hostile(Enemy, 5, dummy: false) with
        {
            Snapshot = Hostile(Enemy, 5, dummy: false).Snapshot with { IsBoss = true }
        }]);
        bossWorld.SetPlayer(bossWorld.Player with { IsMoving = true });
        bossWorld.SetStatuses([new StatusSnapshot(Enemy, CombustIIIStatus, bossWorld.Player.ObjectId, 25_000, 1)]);
        var bossRun = Run(bossWorld, 6_000, burstEnabled: false);
        Assert.Contains(bossRun, a => a.ActualId == EarthlyStarId);
    }

    [Fact]
    public void DungeonSaveBurstHoldsBurstAndDotOnDyingPackAndDualPresetsSwitchBehavior()
    {
        InRotation(World(), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var loaded = Assert.IsType<LoadedRotation>(App.Resolve<RotationManager>().Snapshot.CurrentRotation);
            var controlsPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Controls);
            var hotkeysPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Hotkeys);
            Assert.DoesNotContain("dungeon-save-burst", controlsPane.ItemKeys);
            Assert.Equal(5, hotkeysPane.ItemKeys.Count);
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.high_end");
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.dungeon");

            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:astrologian-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;

            var dyingTrash1 = default(EntitySnapshot) with
            {
                ObjectId = Enemy,
                Category = CombatEntityCategory.Hostile,
                IsHostile = true,
                InCombat = true,
                IsDead = false,
                IsTargetable = true,
                IsBoss = false,
                IsDummy = false,
                CurrentHp = 20_000,
                MaxHp = 100_000,
                PositionYalms = new Vector3(8, 0, 0)
            };
            var dyingTrash2 = dyingTrash1 with { ObjectId = Enemy + 1, PositionYalms = new Vector3(9, 0, 0) };

            var frame = default(CombatFrame) with
            {
                Header = new(10_000, 1, 1),
                Player = new PlayerSnapshot(1, JobId.Astrologian, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000, false, false, null, null, false, true, Enemy)
                {
                    IsMoving = false,
                    HitboxRadiusYalms = 0.5f
                },
                CurrentTarget = new(Enemy),
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 30_000, IsDungeon = true, InBossBattle = false },
                Entities = new[] { dyingTrash1, dyingTrash2 },
                ActionStates = rotation.ActionCatalog.Entries.Select(e => default(ActionStateSnapshot) with
                {
                    ActionKey = e.Key,
                    Availability = Availability.Available,
                    CanonicalId = e.CanonicalId,
                    ResolvedId = e.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = true,
                    IsOffCooldown = true,
                    IsResourceSufficient = true
                }).ToArray(),
                ExecutionWindow = new ExecutionWindow(0, 2_500, 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };

            // 未挂载设置字典时 P-10 安全回退默认 true，残血小怪波次保留占卜/光速/地星与低余量焚灼。
            rotation.SettingsValues = null;
            var ogcdDying = rotation.Resolve(frame, ogcdKey, combat.Snapshot.Epoch);
            Assert.NotEqual("divination", ogcdDying.Intent.ActionKey.Value);
            Assert.NotEqual("lightspeed", ogcdDying.Intent.ActionKey.Value);
            Assert.NotEqual("earthly-star", ogcdDying.Intent.ActionKey.Value);

            var gcdDying = rotation.Resolve(frame, gcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, gcdDying.Outcome);
            Assert.Equal("malefic", gcdDying.Intent.ActionKey.Value);

            // Boss 战即使血量 <= 25% 仍放行占卜。
            var bossFrame = frame with
            {
                Encounter = frame.Encounter with { InBossBattle = true },
                Entities = new[] { dyingTrash1 with { IsBoss = true } }
            };
            var bossOgcd = rotation.Resolve(bossFrame, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, bossOgcd.Outcome);
            Assert.Equal("divination", bossOgcd.Intent.ActionKey.Value);

            // 验证宿主 DungeonSaveBurstDisabled 开关控制残血波次留爆发（不再由 ACR 预设/控件维护）。
            var releasedFrame = frame with { DungeonSaveBurstDisabled = true };
            Assert.Equal("divination", rotation.Resolve(releasedFrame, ogcdKey, combat.Snapshot.Epoch).Intent.ActionKey.Value);

            var heldFrame = frame with { DungeonSaveBurstDisabled = false };
            Assert.NotEqual("divination", rotation.Resolve(heldFrame, ogcdKey, combat.Snapshot.Epoch).Intent.ActionKey.Value);

            Assert.True(loaded.Ui.ApplyPreset("preset.dungeon"));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;
            Assert.False(loaded.Ui.ContractSettings["divination_star"].Bool);
            return true;
        });
    }

    [Fact]
    public void BuiltPackageDirectoryContainsOnlySelfContainedArtifactsAndNoForbiddenHostFiles()
    {
        var packageDir = PackageDirectory();
        var files = Directory.EnumerateFiles(packageDir, "*", SearchOption.AllDirectories)
            .Select(Path.GetFileName)
            .Where(name => name is not null)
            .Select(name => name!)
            .ToArray();

        Assert.Contains("AstrologianAI.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("AEAssist4.ACR.Common.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("timeline-api.json", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("AEAssist4.CombatRoutine.Contracts.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("AEAssist4.Jobs.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("AEAssist4.ImGuiEx.dll", files, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(files, f => f.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase));
    }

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

    [Fact]
    public void SimulationModelReflectsTraitsStatusesLucidDreamingSubActionsAndMindPotion()
    {
        var pack = JobCatalog.For(JobId.Astrologian)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.MindPotionItemId, potion.ActionId);
        Assert.Contains(SimulatedPotions.MedicatedModifier, pack.World.DamageModifiers);

        var lv60 = pack.World.ActionsForLevel(60);
        Assert.Equal(90_000f, lv60.Single(s => s.ActionId == LightspeedId).RecastMs);

        var lv100 = pack.World.ActionsForLevel(100);
        Assert.Equal(60_000f, lv100.Single(s => s.ActionId == LightspeedId).RecastMs);
        Assert.Equal(AEAssist4.Jobs.Astrologian.AstrologianJobFacts.HealRange, lv100.Single(s => s.ActionId == EarthlyStarId).RangeYalms);
        Assert.False(lv100.Single(s => s.ActionId == MacrocosmosId).UsesSpellSpeed);
        Assert.True(lv100.Single(s => s.ActionId == AEAssist4.Jobs.Astrologian.AstrologianActions.AscendId).UsesSpellSpeed);

        var ally = Ally(FirstAlly, 2, 100, 4, JobId.Paladin, JobRole.Tank);
        var world = World(100, ally);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        world.SetPlayer(world.Player with { CurrentMp = 2_000 });

        var self = Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var allyTarget = Framework.MemApi.ResolvedActionTarget.ForObjectId(ally.ObjectId);

        // Natural 3s MP regen ticks +200 MP/3s in combat; Lucid Dreaming adds status (MpPerTick=550) without instant jump.
        world.Advance(3_000);
        Assert.Equal(2_200u, world.Player.CurrentMp);
        Assert.True(world.TryUseAction(AEAssist4.Jobs.Astrologian.AstrologianActions.LucidDreamingId,
            Framework.MemApi.NativeActionKind.Action, self).Succeeded, world.LastFailureReason);
        Assert.Equal(2_200u, world.Player.CurrentMp);
        world.Advance(3_500);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Astrologian.AstrologianJobFacts.LucidDreamingStatus,
            (uint)world.Player.ObjectId, out var lucidMs));
        Assert.InRange(lucidMs, 17_000, 18_500);
        Assert.True(world.Player.CurrentMp >= 2_750u);

        // Synastry applies both 845 (self) and 846 (target); Umbral Draw + The Spear apply 3889 to target.
        Assert.True(world.TryUseAction(AEAssist4.Jobs.Astrologian.AstrologianActions.Synastry.CanonicalId,
            Framework.MemApi.NativeActionKind.Action, allyTarget).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Astrologian.AstrologianJobFacts.SynastryStatus, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Astrologian.AstrologianJobFacts.SynastryTargetStatus, (uint)ally.ObjectId, out var synastryMs));
        Assert.InRange(synastryMs, 19_000, 20_000);

        Assert.True(world.TryUseAction(AEAssist4.Jobs.Astrologian.AstrologianActions.UmbralDrawId,
            Framework.MemApi.NativeActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryUseAction(AEAssist4.Jobs.Astrologian.AstrologianActions.TheSpearId,
            Framework.MemApi.NativeActionKind.Action, allyTarget).Succeeded, world.LastFailureReason);
        world.Advance(400);
        Assert.True(world.TryGetStatus(SpearStatus, (uint)ally.ObjectId, out var spearMs));
        Assert.InRange(spearMs, 14_000, 15_000);

        // Horoscope -> Horoscope Detonate consumes Horoscope status; Collective Unconscious applies 848.
        world.Advance(700);
        Assert.True(world.TryUseAction(AEAssist4.Jobs.Astrologian.AstrologianActions.Horoscope.CanonicalId,
            Framework.MemApi.NativeActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(700);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Astrologian.AstrologianJobFacts.HoroscopeStatus, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryUseAction(AEAssist4.Jobs.Astrologian.AstrologianActions.HoroscopeDetonateId,
            Framework.MemApi.NativeActionKind.Action, self).Succeeded, world.LastFailureReason);
        Assert.False(world.TryGetStatus(AEAssist4.Jobs.Astrologian.AstrologianJobFacts.HoroscopeStatus, (uint)world.Player.ObjectId, out _));

        world.Advance(700);
        Assert.True(world.TryUseAction(CollectiveUnconsciousId, Framework.MemApi.NativeActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(400);
        Assert.True(world.TryGetStatus(AEAssist4.Jobs.Astrologian.AstrologianJobFacts.CollectiveUnconsciousStatus,
            (uint)world.Player.ObjectId, out var collectiveMs));
        Assert.InRange(collectiveMs, 17_000, 18_000);

        world.Advance(700);
        Assert.True(world.TryUseAction(potion.ActionId, Framework.MemApi.NativeActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(400);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medicatedMs));
        Assert.InRange(medicatedMs, 29_000, 30_000);
    }

    [Fact]
    public void OptInPotionFiresInTwoMinuteDivinationWindowAndRespectsWeaveRoom()
    {
        var pack = JobCatalog.For(JobId.Astrologian)!;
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
                Player = new PlayerSnapshot(1, JobId.Astrologian, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000,
                    false, false, null, null, false, true, Enemy) { HitboxRadiusYalms = 0.5f },
                CurrentTarget = new(Enemy),
                Entities = new[] { Self().Snapshot, Hostile(Enemy, 3, dummy: true).Snapshot },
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

            // 2/6 分钟重爆发窗占卜就绪时先发占卜避免被 800ms 爆发药动画锁推迟，随后再喝药覆盖神谕与后续爆发。
            var reburstWindow = openWindow with
            {
                Header = new(365_700, 1, 1),
                Encounter = openWindow.Encounter with { CombatElapsedMs = 365_700 },
                ExecutionWindow = new ExecutionWindow(0, 2_500, 1_900, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };
            var reburstResult = rotation.Resolve(reburstWindow, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, reburstResult.Outcome);
            Assert.Equal("divination", reburstResult.Intent.ActionKey.Value);

            var postDivinationWindow = reburstWindow with
            {
                Header = new(366_300, 1, 1),
                Encounter = reburstWindow.Encounter with { CombatElapsedMs = 366_300 },
                Statuses = new[] { new StatusSnapshot(1, AstrologianJobFacts.DivinationStatus, 1, 19_400, 1) },
                ExecutionWindow = new ExecutionWindow(0, 2_500, 1_300, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };
            var postDivinationResult = rotation.Resolve(postDivinationWindow, ogcdKey, combat.Snapshot.Epoch);
            Assert.Equal(ResolverOutcome.Execute, postDivinationResult.Outcome);
            Assert.Equal("potion", postDivinationResult.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void PullLaneDrawsAstralPrePullCastsMaleficThreeTargetMultiDotsAndPlayIPrecedesOracle()
    {
        var ally = Ally(FirstAlly, 2, 100, 4, JobId.Monk, JobRole.MeleeDps);
        InRotation(World(100, ally), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var pullKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Pull).Key;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:astrologian-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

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
            ActionStateSnapshot[] WithCooldowns(params (ActionCatalogKey Key, long CdMs, bool Ready)[] overrides)
            {
                var copy = states.ToArray();
                for (var i = 0; i < copy.Length; i++)
                {
                    foreach (var ov in overrides)
                    {
                        if (copy[i].ActionKey == ov.Key)
                            copy[i] = copy[i] with { CooldownRemainingMs = ov.CdMs, IsOffCooldown = ov.Ready, IsUsable = ov.Ready };
                    }
                }
                return copy;
            }

            // 1. 脱战空手 Pull 通道自动星极抽卡预备起手双卡。
            var outOfCombatEmpty = default(CombatFrame) with
            {
                Header = new(1_000, 1, 1),
                Encounter = new EncounterSnapshot(false, null, null, 1, 1, DutyState.InProgress, 0, false, true, false, null),
                Player = new PlayerSnapshot(1, JobId.Astrologian, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000,
                    false, false, null, null, false, false, Enemy) { HitboxRadiusYalms = 0.5f },
                CurrentTarget = new(Enemy),
                Entities = new[] { Self().Snapshot, Hostile(Enemy, 10, dummy: true).Snapshot },
                Party = new[] { ally },
                JobGauge = new JobGaugePayload(JobGaugeKind.Astrologian, 1, null)
                {
                    Astrologian = new(AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianDraw.Astral)
                },
                ActionStates = WithCooldowns((AstrologianActions.PlayI.Key, 0, false), (AstrologianActions.MinorArcana.Key, 0, false)),
                ExecutionWindow = new ExecutionWindow(0, 2_500, 0, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, true, false, true, false, false)
            };
            var pullResult = rotation.Resolve(outOfCombatEmpty, pullKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, pullResult.Outcome);
            Assert.Equal(AstrologianActions.AstralDraw.Key, pullResult.Intent.ActionKey);

            // 2. 倒计时 <= 1.5s 预读落陷凶星。
            var prePullStates = states.ToArray();
            for (var i = 0; i < prePullStates.Length; i++)
            {
                if (prePullStates[i].ActionKey == AstrologianActions.Filler.Key)
                    prePullStates[i] = prePullStates[i] with { CastTimeMs = 1_500 };
            }
            var prePullFrame = outOfCombatEmpty with
            {
                Entities = new[] { Self().Snapshot, Hostile(Enemy, 10, dummy: true).Snapshot with { InCombat = false } },
                ActionStates = prePullStates,
                ExecutionWindow = new ExecutionWindow(0, 2_500, 0, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, true, false, false, false, false)
                {
                    PrePullOpenMs = 1_400
                }
            };
            var prePullResult = rotation.Resolve(prePullFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, prePullResult.Outcome);
            Assert.Equal(AstrologianActions.Filler.Key, prePullResult.Intent.ActionKey);
            Assert.True(prePullResult.Intent.PrePull);

            // 3. 3 目标首领下即使中重力可用，仍对未挂焚灼的副目标补焚灼（700p > 420p）。
            var boss1 = Hostile(Enemy, 3, dummy: true).Snapshot;
            var boss2 = Hostile(Enemy + 1, 4, dummy: true).Snapshot;
            var boss3 = Hostile(Enemy + 2, 5, dummy: true).Snapshot;
            var threeTargetFrame = outOfCombatEmpty with
            {
                Encounter = new EncounterSnapshot(true, 10_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null),
                Player = outOfCombatEmpty.Player with { InCombat = true },
                Entities = new[] { Self().Snapshot, boss1, boss2, boss3 },
                EnemyList = new EnemyListSnapshot(Availability.Available, new[] { new EnemyListEntry(Enemy, 100), new EnemyListEntry(Enemy + 1, 100), new EnemyListEntry(Enemy + 2, 100) }),
                Statuses = new[] { new StatusSnapshot(Enemy, CombustIIIStatus, 1, 25_000, 1) },
                ActionStates = states
            };
            var multiDotResult = rotation.Resolve(threeTargetFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, multiDotResult.Outcome);
            Assert.Equal(AstrologianActions.Dot.Key, multiDotResult.Intent.ActionKey);
            Assert.NotEqual(Enemy, multiDotResult.Intent.Target.Value);

            // 4. 占卜激活后进攻发卡（Play I）优先于神谕（Oracle）落位。
            var inDivinationOgcd = threeTargetFrame with
            {
                Entities = new[] { Self().Snapshot, boss1 },
                EnemyList = new EnemyListSnapshot(Availability.Available, new[] { new EnemyListEntry(Enemy, 100) }),
                JobGauge = new JobGaugePayload(JobGaugeKind.Astrologian, 1, null)
                {
                    Astrologian = new(AstrologianCard.Balance, AstrologianCard.Arrow, AstrologianCard.Spire, AstrologianCard.Lord, AstrologianDraw.Umbral)
                },
                Statuses = new[]
                {
                    new StatusSnapshot(Enemy, CombustIIIStatus, 1, 25_000, 1),
                    new StatusSnapshot(1, AstrologianJobFacts.DivinationStatus, 1, 18_000, 1),
                    new StatusSnapshot(1, AstrologianJobFacts.LightspeedStatus, 1, 12_000, 1),
                    new StatusSnapshot(1, DiviningStatus, 1, 28_000, 1)
                },
                ActionStates = WithCooldowns((AstrologianActions.Divination.Key, 118_000, false)),
                ExecutionWindow = new ExecutionWindow(0, 2_500, 1_500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, false, true, false, false, false)
            };
            var playFirstResult = rotation.Resolve(inDivinationOgcd, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, playFirstResult.Outcome);
            Assert.Equal(AstrologianActions.PlayI.Key, playFirstResult.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void LightspeedPerTargetHealsCollectiveChannelAndMitigationOverlapGuardsWork()
    {
        var ally1 = Ally(FirstAlly, 2, 20, 4);
        var ally2 = Ally(FirstAlly + 1, 3, 25, 5);
        InRotation(World(100, ally1, ally2), mitigate: true, heal: true, (host, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:astrologian-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            // 1. 光速多充能防抖（1500ms）：已提交光速但状态尚未落地时，不连放第 2 层光速。
            var pendingLightspeed = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, AstrologianActions.Lightspeed.Key, AstrologianActions.Lightspeed.CanonicalId,
                1, 1, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var lightspeedDebounceFrame = BuildAstrologianResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [Ally(FirstAlly, 2, 100, 4)],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new AstrologianGauge(AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianDraw.Astral),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new() { ["divination"] = 100_000, ["astral-draw"] = 40_000, ["oracle"] = 40_000, ["earthly-star"] = 40_000 }) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingLightspeed })
            };
            var noSecondLightspeed = rotation.Resolve(lightspeedDebounceFrame, ogcdKey, epoch);
            Assert.NotEqual(AstrologianActions.Lightspeed.Key, noSecondLightspeed.Intent.ActionKey);

            // 2. 先天禀赋 & 天星交错按目标区分防抖：同一目标 1500ms 内不重放，不同受伤目标仍可单保。
            var pendingDignityAlly1 = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, AstrologianActions.EssentialDignity.Key, AstrologianActions.EssentialDignity.CanonicalId,
                1, ally1.ObjectId, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var sameTargetDignityFrame = BuildAstrologianResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [ally1, ally2],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new AstrologianGauge(AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianDraw.Astral),
                canSubmitGcd: false,
                canSubmitOgcd: true) with
            {
                Header = new(501, 1, 1),
                ExecutionHistory = new(new[] { pendingDignityAlly1 })
            };
            var dignityFallbackToIntersection = rotation.Resolve(sameTargetDignityFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, dignityFallbackToIntersection.Outcome);
            Assert.Equal(AstrologianActions.CelestialIntersection.Key, dignityFallbackToIntersection.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(ally1.ObjectId), dignityFallbackToIntersection.Intent.Target);

            // 若 ally2 血量最低（15%），针对 ally1 的防抖不阻塞给 ally2 放先天禀赋。
            var lowerAlly2 = Ally(FirstAlly + 1, 3, 15, 5);
            var otherTargetFrame = sameTargetDignityFrame with
            {
                Header = new(502, 1, 1),
                Party = new[] { ally1, lowerAlly2 }
            };
            var dignityOnAlly2 = rotation.Resolve(otherTargetFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, dignityOnAlly2.Outcome);
            Assert.Equal(AstrologianActions.EssentialDignity.Key, dignityOnAlly2.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(lowerAlly2.ObjectId), dignityOnAlly2.Intent.Target);

            // 天星交错按目标防抖：ally1 已交错在途时切换为不重复给 ally1。
            var pendingIntersectionAlly1 = new ExecutionHistoryEntry(
                2, new AttemptId(1, 2), null, AstrologianActions.CelestialIntersection.Key, AstrologianActions.CelestialIntersection.CanonicalId,
                1, ally1.ObjectId, null, 400, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var bothOnAlly1 = sameTargetDignityFrame with
            {
                Header = new(503, 1, 1),
                ExecutionHistory = new(new[] { pendingDignityAlly1, pendingIntersectionAlly1 })
            };
            var noRepeatIntersection = rotation.Resolve(bothOnAlly1, ogcdKey, epoch);
            Assert.NotEqual(AstrologianActions.CelestialIntersection.Key, noRepeatIntersection.Intent.ActionKey);

            // 3. 命运之轮刚提交、战果与自身效果均未到达时，短暂保护 GCD、oGCD 与减伤。
            var pendingCu = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, AstrologianActions.CollectiveUnconscious.Key, AstrologianActions.CollectiveUnconscious.CanonicalId,
                1, 1, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var cuStartingFrame = BuildAstrologianResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [Ally(FirstAlly, 2, 100, 4)],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new AstrologianGauge(AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianDraw.Astral),
                canSubmitGcd: true,
                canSubmitOgcd: true) with
            {
                Header = new(504, 1, 1),
                ExecutionHistory = new(new[] { pendingCu })
            };
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(cuStartingFrame, gcdKey, epoch).Outcome);
            Assert.Equal(ResolverOutcome.StopLane, rotation.Resolve(cuStartingFrame, ogcdKey, epoch).Outcome);
            Assert.Null(rotation.ResolveMitigation(cuStartingFrame, new MitigationRequest(0, 0, 3_500), epoch));

            // 4. 太阳神之印在途（1500ms）阻止在 oGCD/Mitigation 叠交命运之轮。
            var pendingSunSign = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, AstrologianActions.SunSign.Key, AstrologianActions.SunSign.CanonicalId,
                1, 1, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var hurtGroup = new[]
            {
                Ally(FirstAlly, 2, 60, 4),
                Ally(FirstAlly + 1, 3, 60, 5),
                Ally(FirstAlly + 2, 4, 60, 6)
            };
            var sunSignPendingFrame = BuildAstrologianResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: hurtGroup,
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [],
                gauge: new AstrologianGauge(AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianDraw.Astral),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new() { ["celestial-opposition"] = 60_000, ["horoscope"] = 60_000, ["earthly-star"] = 60_000 }) with
            {
                Header = new(505, 1, 1),
                ExecutionHistory = new(new[] { pendingSunSign })
            };
            var ogcdOverlapGuard = rotation.Resolve(sunSignPendingFrame, ogcdKey, epoch);
            Assert.NotEqual(AstrologianActions.CollectiveUnconscious.Key, ogcdOverlapGuard.Intent.ActionKey);
            Assert.Null(rotation.ResolveMitigation(sunSignPendingFrame, new MitigationRequest(0, 0, 3_500), epoch));
            return true;
        });
    }

    [Fact]
    public void DivinationAndLightspeedInFlightP12GuardsHoldDependentActions()
    {
        var tank = Ally(FirstAlly, 2, 100, 4);
        InRotation(World(100, tank), mitigate: true, heal: true, (host, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var gcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:astrologian-gcd").Key;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            // 1. 占卜刚提交进入 120s CD 且 DivinationStatus 尚未落地：暂缓王冠之领主和地星引爆。
            var pendingDivination = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, AstrologianActions.Divination.Key, AstrologianActions.Divination.CanonicalId,
                1, 1, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var divinationPendingFrame = BuildAstrologianResolveFrame(
                rotation.ActionCatalog,
                isMoving: false,
                allies: [tank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(1, GiantDominanceStatus, 1, 5_000, 1)],
                gauge: new AstrologianGauge(AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianCard.Lord, AstrologianDraw.Umbral),
                canSubmitGcd: false,
                canSubmitOgcd: true,
                cooldownsMs: new() { ["divination"] = 120_000, ["lightspeed"] = 90_000, ["oracle"] = 90_000, ["play-i"] = 30_000, ["astral-draw"] = 55_000 }) with
            {
                Header = new(500, 1, 1),
                ExecutionHistory = new(new[] { pendingDivination })
            };
            var holdBeforeDivinationLands = rotation.Resolve(divinationPendingFrame, ogcdKey, epoch);
            Assert.NotEqual(AstrologianActions.MinorArcana.Key, holdBeforeDivinationLands.Intent.ActionKey);
            Assert.NotEqual(AstrologianActions.StellarDetonation.Key, holdBeforeDivinationLands.Intent.ActionKey);

            var divinationLandedFrame = divinationPendingFrame with
            {
                Header = new(501, 1, 1),
                Statuses = new[]
                {
                    new StatusSnapshot(1, GiantDominanceStatus, 1, 5_000, 1),
                    new StatusSnapshot(1, AstrologianJobFacts.DivinationStatus, 1, 19_500, 1)
                }
            };
            var releaseAfterDivinationLands = rotation.Resolve(divinationLandedFrame, ogcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, releaseAfterDivinationLands.Outcome);
            Assert.Equal(AstrologianActions.MinorArcana.Key, releaseAfterDivinationLands.Intent.ActionKey);

            // 2. 光速已提交但 LightspeedStatus 尚未落地且处于移动中：暂缓提前刷新 DoT 与瞬发吉星降级。
            var pendingLightspeed = new ExecutionHistoryEntry(
                1, new AttemptId(1, 1), null, AstrologianActions.Lightspeed.Key, AstrologianActions.Lightspeed.CanonicalId,
                1, 1, null, 300, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
            var movingLightspeedPending = BuildAstrologianResolveFrame(
                rotation.ActionCatalog,
                isMoving: true,
                allies: [tank],
                enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                statuses: [new StatusSnapshot(Enemy, CombustIIIStatus, 1, 5_000, 1)],
                gauge: new AstrologianGauge(AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianDraw.Astral),
                canSubmitGcd: true,
                canSubmitOgcd: false) with
            {
                Header = new(502, 1, 1),
                ExecutionHistory = new(new[] { pendingLightspeed })
            };
            var holdEarlyCombust = rotation.Resolve(movingLightspeedPending, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.NoDecision, holdEarlyCombust.Outcome);

            var hurtTank = Ally(FirstAlly, 2, 30, 4);
            var movingEmergencyLightspeedPending = movingLightspeedPending with
            {
                Header = new(503, 1, 1),
                Party = new[] { hurtTank },
                Entities = new[] { Self().Snapshot, Hostile(Enemy, 10, dummy: true).Snapshot, PartyEntity(hurtTank).Snapshot }
            };
            var holdCastDowngrade = rotation.Resolve(movingEmergencyLightspeedPending, gcdKey, epoch);
            Assert.NotEqual(AstrologianActions.AspectedBenefic.Key, holdCastDowngrade.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void OffensiveCardSelectsBetterGearedAllyAdjustsInherentHpStripsTempBuffsAndAvoidsWeakness()
    {
        var baseAlly = Ally(FirstAlly, 2, 100, 4, JobId.Samurai, JobRole.MeleeDps);
        InRotation(World(100, baseAlly), mitigate: false, heal: false, (_, combat, rotation) =>
        {
            var ui = Assert.IsAssignableFrom<IRotationUiSession>(App.Resolve<IRotationUiService>().Current);
            ui.PublishFrame();
            rotation.SettingsValues = ui.ContractSettings;
            var ogcdKey = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;

            var balanceGauge = new AstrologianGauge(
                AstrologianCard.Balance, AstrologianCard.Arrow, AstrologianCard.Spire, AstrologianCard.None, AstrologianDraw.Umbral);
            var spearGauge = new AstrologianGauge(
                AstrologianCard.Spear, AstrologianCard.Bole, AstrologianCard.Ewer, AstrologianCard.None, AstrologianDraw.Astral);
            var activeDivination = new StatusSnapshot(1, AstrologianJobFacts.DivinationStatus, 1, 18_000, 1);
            var dotStatus = new StatusSnapshot(Enemy, CombustIIIStatus, 1, 25_000, 1);
            var cooldowns = new Dictionary<string, long>
            {
                [AstrologianActions.Divination.Key.Value] = 115_000,
                [AstrologianActions.Lightspeed.Key.Value] = 60_000,
                [AstrologianActions.MinorArcana.Key.Value] = 60_000,
                [AstrologianActions.AstralDraw.Key.Value] = 50_000
            };

            CombatFrame CardFrame(long ts, AstrologianGauge gauge, PartyMemberSnapshot[] allies, params StatusSnapshot[] extraStatuses)
            {
                var statuses = new StatusSnapshot[2 + extraStatuses.Length];
                statuses[0] = activeDivination;
                statuses[1] = dotStatus;
                Array.Copy(extraStatuses, 0, statuses, 2, extraStatuses.Length);

                var frame = BuildAstrologianResolveFrame(
                    rotation.ActionCatalog,
                    isMoving: false,
                    allies: allies,
                    enemies: [Hostile(Enemy, 10, dummy: true).Snapshot],
                    statuses: statuses,
                    gauge: gauge,
                    canSubmitGcd: false,
                    canSubmitOgcd: true,
                    cooldownsMs: cooldowns);

                var states = frame.ActionStates.ToArray();
                for (var i = 0; i < states.Length; i++)
                {
                    if (states[i].ActionKey == AstrologianActions.PlayI.Key)
                    {
                        states[i] = states[i] with
                        {
                            ResolvedId = gauge.Card1 == AstrologianCard.Spear
                                ? AstrologianActions.TheSpearId
                                : AstrologianActions.TheBalanceId
                        };
                    }
                }

                return frame with
                {
                    Header = new(ts, 1, 1),
                    ActionStates = states
                };
            }

            static PartyMemberSnapshot GearedAlly(ulong id, byte slot, uint maxHp, float x, JobId? job, JobRole? role) =>
                new(slot, id, job, 100, maxHp, maxHp, 10_000, 10_000, false)
                {
                    IsTargetable = true,
                    HitboxRadiusYalms = 0.5f,
                    PositionYalms = new Vector3(x, 0, 0),
                    Role = role
                };

            ulong ResolveCardTarget(CombatFrame frame)
            {
                var result = rotation.Resolve(frame, ogcdKey, epoch);
                Assert.Equal(ResolverOutcome.Execute, result.Outcome);
                Assert.Equal(AstrologianActions.PlayI.Key, result.Intent.ActionKey);
                return result.Intent.Target.Value;
            }

            // 1. 近战位置装等识别：槽位 2 低装等武士 vs 槽位 3 高装等龙骑 → 发给龙骑。
            var lowSam = GearedAlly(20, 2, 132_000, 4, JobId.Samurai, JobRole.MeleeDps);
            var highDrg = GearedAlly(21, 3, 152_000, 5, JobId.Dragoon, JobRole.MeleeDps);
            Assert.Equal(highDrg.ObjectId, ResolveCardTarget(CardFrame(600, balanceGauge, [lowSam, highDrg])));

            // 2. 近战职业固有血量偏移校正：同装等 100 级龙骑(+780 HP 固有偏移) vs 武士 → 发给武士；龙骑装等更高则发给龙骑。
            var sameGearDrg = GearedAlly(22, 2, 150_780, 4, JobId.Dragoon, JobRole.MeleeDps);
            var sameGearSam = GearedAlly(23, 3, 150_000, 5, JobId.Samurai, JobRole.MeleeDps);
            Assert.Equal(sameGearSam.ObjectId, ResolveCardTarget(CardFrame(601, balanceGauge, [sameGearDrg, sameGearSam])));

            var betterGearDrg = GearedAlly(22, 2, 156_000, 4, JobId.Dragoon, JobRole.MeleeDps);
            Assert.Equal(betterGearDrg.ObjectId, ResolveCardTarget(CardFrame(602, balanceGauge, [betterGearDrg, sameGearSam])));

            // 3. 远程位置跨法系/远敏合并满收益池：低装等黑魔 vs 高装等舞者 → 战争神之枪发给舞者；同装等毕业时发给黑魔。
            var lowBlm = GearedAlly(24, 2, 132_000, 4, JobId.BlackMage, JobRole.MagicDps);
            var highDnc = GearedAlly(25, 3, 152_000, 5, JobId.Dancer, JobRole.RangedDps);
            Assert.Equal(highDnc.ObjectId, ResolveCardTarget(CardFrame(603, spearGauge, [lowBlm, highDnc])));

            var bisRoeDnc = GearedAlly(26, 2, 148_080, 4, JobId.Dancer, JobRole.RangedDps);
            var bisLalaBlm = GearedAlly(27, 3, 148_000, 5, JobId.BlackMage, JobRole.MagicDps);
            Assert.Equal(bisLalaBlm.ObjectId, ResolveCardTarget(CardFrame(604, spearGauge, [bisRoeDnc, bisLalaBlm])));

            // 4. 临时最大血量增益剥离：低装等近战挂生命回生法(2710, x1.10) 显示 145_200 → 还原为 132_000，低于 142_000 队友。
            var protractionLow = GearedAlly(28, 2, 145_200, 4, JobId.Samurai, JobRole.MeleeDps);
            var normalHigher = GearedAlly(29, 3, 142_000, 5, JobId.Ninja, JobRole.MeleeDps);
            Assert.Equal(normalHigher.ObjectId, ResolveCardTarget(CardFrame(
                605, balanceGauge, [protractionLow, normalHigher],
                new StatusSnapshot(protractionLow.ObjectId, 2710, 1, 10_000, 1))));

            // 5. 衰弱(43)同组避让、濒死(44)降一档让健康坦克/近战接管。
            var weakHighMelee = GearedAlly(30, 2, 160_000, 4, JobId.Viper, JobRole.MeleeDps);
            var healthyLowMelee = GearedAlly(31, 3, 138_000, 5, JobId.Dragoon, JobRole.MeleeDps);
            Assert.Equal(healthyLowMelee.ObjectId, ResolveCardTarget(CardFrame(
                606, balanceGauge, [weakHighMelee, healthyLowMelee],
                new StatusSnapshot(weakHighMelee.ObjectId, 43, 0, 60_000, 1))));

            var brinkMelee = GearedAlly(32, 2, 160_000, 4, JobId.Viper, JobRole.MeleeDps);
            var healthyTank = GearedAlly(33, 3, 210_000, 5, JobId.Paladin, JobRole.Tank);
            Assert.Equal(healthyTank.ObjectId, ResolveCardTarget(CardFrame(
                607, balanceGauge, [brinkMelee, healthyTank],
                new StatusSnapshot(brinkMelee.ObjectId, 44, 0, 60_000, 1))));

            var brinkRanged = GearedAlly(34, 2, 155_000, 4, JobId.BlackMage, JobRole.MagicDps);
            Assert.Equal(healthyLowMelee.ObjectId, ResolveCardTarget(CardFrame(
                608, spearGauge, [brinkRanged, healthyLowMelee],
                new StatusSnapshot(brinkRanged.ObjectId, 44, 0, 60_000, 1))));

            // 6. 同卡防覆盖 & Role == null 时按 JobId 推断近战身份。
            var buffedBestMelee = GearedAlly(35, 2, 160_000, 4, JobId.Samurai, JobRole.MeleeDps);
            var unbuffedNullRoleVpr = GearedAlly(36, 3, 145_000, 5, JobId.Viper, null);
            var tankOnly = GearedAlly(37, 4, 210_000, 6, JobId.Warrior, JobRole.Tank);
            Assert.Equal(unbuffedNullRoleVpr.ObjectId, ResolveCardTarget(CardFrame(
                609, balanceGauge, [buffedBestMelee, unbuffedNullRoleVpr, tankOnly],
                new StatusSnapshot(buffedBestMelee.ObjectId, BalanceStatus, 1, 12_000, 1))));

            return true;
        });
    }

    private static CombatFrame BuildAstrologianResolveFrame(
        ActionCatalog catalog,
        bool isMoving,
        PartyMemberSnapshot[] allies,
        EntitySnapshot[] enemies,
        StatusSnapshot[] statuses,
        AstrologianGauge gauge,
        bool canSubmitGcd,
        bool canSubmitOgcd,
        Dictionary<string, long>? cooldownsMs = null)
    {
        var states = new ActionStateSnapshot[catalog.Entries.Count];
        for (var i = 0; i < catalog.Entries.Count; i++)
        {
            var entry = catalog.Entries[i];
            var cdMs = cooldownsMs is not null && cooldownsMs.TryGetValue(entry.Key.Value, out var value) ? value : 0L;
            var spec = AstrologianActionTable.Resolve(entry, 100);
            byte charges = entry.Key.Value switch
            {
                "essential-dignity" => 3,
                "lightspeed" or "celestial-intersection" => 2,
                _ => 1
            };
            var resolvedId = entry.Key.Value == "minor-arcana" && gauge.CrownCard == AstrologianCard.Lord
                ? AstrologianActions.LordOfCrownsId
                : spec?.ActionId ?? entry.CanonicalId;
            states[i] = default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key,
                Availability = Availability.Available,
                CanonicalId = entry.CanonicalId,
                ResolvedId = resolvedId,
                CastTimeMs = spec?.CastMs ?? 0,
                IsUnlocked = true,
                IsUsable = cdMs == 0,
                IsOffCooldown = cdMs == 0,
                CooldownRemainingMs = cdMs,
                IsResourceSufficient = true,
                CurrentCharges = cdMs == 0 ? charges : (byte)0,
                MaximumCharges = charges,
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
            Player = new PlayerSnapshot(1, JobId.Astrologian, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000,
                isMoving, false, null, null, false, true, Enemy)
            {
                Role = JobRole.Healer,
                HitboxRadiusYalms = 0.5f
            },
            CurrentTarget = new(Enemy),
            Party = allies,
            Entities = entities,
            Statuses = statuses,
            JobGauge = new(JobGaugeKind.Astrologian, 1, null) { Astrologian = gauge },
            ActionStates = states,
            Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 0, false, true, false, null),
            ExecutionWindow = new ExecutionWindow(0, 2_500, canSubmitGcd ? 0 : 500, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, canSubmitGcd, canSubmitOgcd, canSubmitOgcd, false, false),
            AutoMitigationEnabled = true
        };
    }

    private static SimulatedCombatWorld World(byte level = 100, params PartyMemberSnapshot[] allies)
    {
        var pack = JobCatalog.For(JobId.Astrologian)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Astrologian, Level = 100, Role = JobRole.Healer });
        world.SetEncounter(world.Encounter with { IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        world.DeclareDamageModifiers([.. pack.World.DamageModifiers]);
        world.SetGauge(pack.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        world.SetParty(allies);
        world.SetEntities([Self(), Hostile(Enemy, 3, dummy: true), .. allies.Select(PartyEntity)]);
        return world;
    }

    private static ActionAttempt[] Run(SimulatedCombatWorld world, int duration, bool mitigate = false, bool heal = true,
        int? lucidThreshold = null, bool burstEnabled = true, bool aoeEnabled = true, ICombatTimeline? timeline = null, bool linked = false) =>
        InRotation(world, mitigate, heal, (host, combat, _) =>
        {
            App.Resolve<Configuration>().CombatRoutine.LucidDreamingMpThresholdPercent = lucidThreshold;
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
        }, timeline, linked);

    private static T InRotation<T>(SimulatedCombatWorld world, bool mitigate, bool heal,
        Func<MockDalamudHost, ICombatRoutineService, IRotationCallbackHost, T> run, ICombatTimeline? timeline = null, bool linked = false)
    {
        var pack = JobCatalog.For(JobId.Astrologian)!;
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
            if (!heal)
                Assert.True(ui.SetControl("heal", SettingValue.FromBool(false)));
            if (linked)
                Assert.True(ui.SetSetting("divination_star", SettingValue.FromBool(true)));
            ui.PublishFrame();
            host.MockFramework.TriggerFrame();
            return run(host, combat, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation).Rotation);
        }
        finally
        {
            core.Dispose();
        }
    }

    [Fact]
    public void EarthlyStarWallBossPrefersPartyCoveringSolidPosition()
    {
        var bossPos = new Vector3(100f, 0f, 78f);
        var boss = default(EntitySnapshot) with
        {
            ObjectId = Enemy,
            Category = CombatEntityCategory.Hostile,
            IsHostile = true,
            IsBoss = true,
            IsDead = false,
            IsTargetable = true,
            PositionYalms = bossPos,
            HitboxRadiusYalms = 20f
        };

        // 1) 正常南侧站位：全队在 z=97..104，若仍放在 boss 中心 (100,0,78) 大部分队友吃不到。
        var normalAllies = new[]
        {
            AllyAt(FirstAlly, 2, 100, new Vector3(99.7f, 0f, 98.0f)),
            AllyAt(FirstAlly + 1, 3, 100, new Vector3(101.2f, 0f, 101.3f)),
            AllyAt(FirstAlly + 2, 4, 100, new Vector3(101.3f, 0f, 103.9f)),
            AllyAt(FirstAlly + 3, 5, 100, new Vector3(97.8f, 0f, 103.3f)),
            AllyAt(FirstAlly + 4, 6, 100, new Vector3(99.9f, 0f, 95.6f)),
            AllyAt(FirstAlly + 5, 7, 100, new Vector3(114.7f, 0f, 90.8f)),
            AllyAt(FirstAlly + 6, 8, 100, new Vector3(83.3f, 0f, 86.0f)),
        };

        // 2) AST 本身站在 (100,0,110)，距 boss 中心 32y > 30y 施法射程，但距 boss 判定圈仅 11.5y。
        var southSelfPos = new Vector3(100f, 0f, 110f);
        // 3) 全队整体北移 (z=88..93)，仍应选能舒适覆盖全队的地面队友坐标而非贴墙 boss 中心。
        var northAllies = new[]
        {
            AllyAt(FirstAlly, 2, 100, new Vector3(96.3f, 0f, 92.8f)),
            AllyAt(FirstAlly + 1, 3, 100, new Vector3(91.8f, 0f, 91.3f)),
            AllyAt(FirstAlly + 2, 4, 100, new Vector3(110.8f, 0f, 88.6f)),
            AllyAt(FirstAlly + 3, 5, 100, new Vector3(103.7f, 0f, 92.5f)),
            AllyAt(FirstAlly + 4, 6, 100, new Vector3(103.9f, 0f, 93.3f)),
            AllyAt(FirstAlly + 5, 7, 100, new Vector3(92.4f, 0f, 93.6f)),
            AllyAt(FirstAlly + 6, 8, 100, new Vector3(110.5f, 0f, 91.5f)),
        };

        InRotation(World(), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var pull = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Always).Key;
            var epoch = combat.Snapshot.Epoch;
            var states = rotation.ActionCatalog.Entries
                .Where(e => e.CanonicalId is EarthlyStarId or DivinationId)
                .Select(e => default(ActionStateSnapshot) with
                {
                    ActionKey = e.Key,
                    Availability = Availability.Available,
                    CanonicalId = e.CanonicalId,
                    ResolvedId = e.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = true,
                    CooldownRemainingMs = 0
                }).ToArray();

            var normalFrame = default(CombatFrame) with
            {
                Header = new(1_000, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    ObjectId = 1, JobId = JobId.Astrologian, Level = 100, IsDead = false,
                    PositionYalms = new Vector3(104.3f, 0f, 97.1f), HitboxRadiusYalms = 0.5f,
                    CurrentHp = 100, MaxHp = 100
                },
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 10_000, IsHighEndDuty = true, InBossBattle = true },
                CurrentTarget = new(Enemy),
                Entities = new[] { boss },
                Party = normalAllies,
                ActionStates = states
            };
            var normalRes = rotation.Resolve(normalFrame, ogcd, epoch);
            Assert.Equal("earthly-star", normalRes.Intent.ActionKey.Value);
            var normalLoc = normalRes.Intent.Target.Location;
            Assert.NotEqual(bossPos, normalLoc);
            Assert.True(Vector3.Distance(normalFrame.Player.PositionYalms!.Value, normalLoc) <= 30f);
            Assert.True(HorizontalDistance(normalLoc, bossPos) <= 20f + 20f);
            Assert.All(normalAllies, a => Assert.True(HorizontalDistance(normalLoc, a.PositionYalms!.Value) - 0.5f <= 20f));
            Assert.True(HorizontalDistance(normalLoc, normalFrame.Player.PositionYalms!.Value) - 0.5f <= 20f);

            // 南侧超 30y（距 boss 中心 32y，距 hitbox 边缘 11.5y）仍能落在中场队友脚下覆盖全队。
            var southFrame = normalFrame with
            {
                Header = new(2_000, 1, 1),
                Player = normalFrame.Player with { PositionYalms = southSelfPos }
            };
            var southRes = rotation.Resolve(southFrame, ogcd, epoch);
            Assert.Equal("earthly-star", southRes.Intent.ActionKey.Value);
            var southLoc = southRes.Intent.Target.Location;
            Assert.NotEqual(bossPos, southLoc);
            Assert.True(Vector3.Distance(southSelfPos, southLoc) <= 30f);
            Assert.True(HorizontalDistance(southLoc, bossPos) <= 20f + 20f);
            Assert.All(normalAllies, a => Assert.True(HorizontalDistance(southLoc, a.PositionYalms!.Value) - 0.5f <= 20f));
            Assert.True(HorizontalDistance(southLoc, southSelfPos) - 0.5f <= 20f);

            // 全队北移时也应优先落在队友实心坐标而非墙体 boss 中心。
            var northFrame = normalFrame with
            {
                Header = new(3_000, 1, 1),
                Player = normalFrame.Player with { PositionYalms = new Vector3(100.2f, 0f, 92.0f) },
                Party = northAllies
            };
            var northRes = rotation.Resolve(northFrame, ogcd, epoch);
            Assert.Equal("earthly-star", northRes.Intent.ActionKey.Value);
            var northLoc = northRes.Intent.Target.Location;
            Assert.NotEqual(bossPos, northLoc);
            Assert.True(HorizontalDistance(northLoc, bossPos) <= 20f + 20f);
            Assert.All(northAllies, a => Assert.True(HorizontalDistance(northLoc, a.PositionYalms!.Value) - 0.5f <= 20f));

            // 倒计时预放（占卜地星）也应复用该逻辑而非丢在 (100,0,78)。
            var countdownFrame = normalFrame with
            {
                Header = new(4_000, 1, 1),
                Encounter = default(EncounterSnapshot) with { InCombat = false, CountdownRemainingMs = 5_500, IsHighEndDuty = true }
            };
            var countdownRes = rotation.Resolve(countdownFrame, pull, epoch);
            Assert.Equal("earthly-star", countdownRes.Intent.ActionKey.Value);
            Assert.True(countdownRes.Intent.PrePull);
            var countdownLoc = countdownRes.Intent.Target.Location;
            Assert.NotEqual(bossPos, countdownLoc);
            Assert.True(HorizontalDistance(countdownLoc, bossPos) <= 20f + 20f);
            Assert.All(normalAllies, a => Assert.True(HorizontalDistance(countdownLoc, a.PositionYalms!.Value) - 0.5f <= 20f));
            return true;
        }, linked: true);
    }

    [Fact]
    public void EarthlyStarSplitArenaStaysOnSolidAllyPositionAcrossGap()
    {
        var bossPos = new Vector3(100f, 0f, 78f);
        var boss = default(EntitySnapshot) with
        {
            ObjectId = Enemy,
            Category = CombatEntityCategory.Hostile,
            IsHostile = true,
            IsBoss = true,
            IsDead = false,
            IsTargetable = true,
            PositionYalms = bossPos,
            HitboxRadiusYalms = 20f
        };
        var selfPos = new Vector3(92.5f, 0f, 98.4f);
        var allies = new[]
        {
            AllyAt(FirstAlly, 2, 100, new Vector3(86.3f, 0f, 95.0f)),
            AllyAt(FirstAlly + 1, 3, 100, new Vector3(93.0f, 0f, 98.0f)),
            AllyAt(FirstAlly + 2, 4, 100, new Vector3(92.8f, 0f, 98.4f)),
            AllyAt(FirstAlly + 3, 5, 100, new Vector3(106.7f, 0f, 98.3f)),
            AllyAt(FirstAlly + 4, 6, 100, new Vector3(113.5f, 0f, 93.5f)),
            AllyAt(FirstAlly + 5, 7, 100, new Vector3(114.1f, 0f, 94.0f)),
            AllyAt(FirstAlly + 6, 8, 100, new Vector3(108.0f, 0f, 96.0f)),
        };

        InRotation(World(), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var frame = default(CombatFrame) with
            {
                Header = new(1_000, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    ObjectId = 1, JobId = JobId.Astrologian, Level = 100, IsDead = false,
                    PositionYalms = selfPos, HitboxRadiusYalms = 0.5f, CurrentHp = 100, MaxHp = 100
                },
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 78_000, IsHighEndDuty = true, InBossBattle = true },
                CurrentTarget = new(Enemy),
                Entities = new[] { boss },
                Party = allies,
                ActionStates = rotation.ActionCatalog.Entries.Where(e => e.CanonicalId == EarthlyStarId)
                    .Select(e => default(ActionStateSnapshot) with
                    {
                        ActionKey = e.Key, Availability = Availability.Available, CanonicalId = e.CanonicalId,
                        ResolvedId = e.CanonicalId, IsUnlocked = true, IsUsable = true
                    }).ToArray()
            };

            var res = rotation.Resolve(frame, ogcd, combat.Snapshot.Epoch);
            Assert.Equal("earthly-star", res.Intent.ActionKey.Value);
            var loc = res.Intent.Target.Location;
            // 必须是真实队友坐标，绝不落入 Memento Mori 中间裂谷 (94 < x < 106)。
            Assert.False(loc.X is > 94f and < 106f, $"Star landed inside center pit at {loc}");
            Assert.Contains(allies.Select(a => a.PositionYalms!.Value).Append(selfPos), p => p == loc);
            Assert.True(HorizontalDistance(loc, bossPos) <= 20f + 20f);
            var covered = allies.Count(a => HorizontalDistance(loc, a.PositionYalms!.Value) - 0.5f <= 19.5f)
                + (HorizontalDistance(loc, selfPos) - 0.5f <= 19.5f ? 1 : 0);
            Assert.Equal(7, covered);
            return true;
        });
    }

    [Fact]
    public void EarthlyStarPrisonIgnoresDistantAlliesOnOtherIslands()
    {
        var handPos = new Vector3(-100f, -410f, 92.5f);
        var hand = default(EntitySnapshot) with
        {
            ObjectId = Enemy,
            Category = CombatEntityCategory.Hostile,
            IsHostile = true,
            IsBoss = true,
            IsDead = false,
            IsTargetable = true,
            PositionYalms = handPos,
            HitboxRadiusYalms = 3.6f
        };
        var selfPos = new Vector3(-99.6f, -410f, 102.9f);
        var distantAllies = new[]
        {
            AllyAt(FirstAlly, 2, 100, new Vector3(100f, -410f, -92.5f)),
            AllyAt(FirstAlly + 1, 3, 100, new Vector3(300f, -410f, -92.5f)),
            AllyAt(FirstAlly + 2, 4, 100, new Vector3(300f, -410f, 102.2f)),
            AllyAt(FirstAlly + 3, 5, 100, new Vector3(300f, -410f, 306.5f)),
            AllyAt(FirstAlly + 4, 6, 100, new Vector3(100f, -410f, 303.4f)),
            AllyAt(FirstAlly + 5, 7, 100, new Vector3(-100f, -410f, 307.5f)),
            AllyAt(FirstAlly + 6, 8, 100, new Vector3(-100f, -410f, -95.2f)),
        };

        InRotation(World(), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var frame = default(CombatFrame) with
            {
                Header = new(1_000, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    ObjectId = 1, JobId = JobId.Astrologian, Level = 100, IsDead = false,
                    PositionYalms = selfPos, HitboxRadiusYalms = 0.5f, CurrentHp = 100, MaxHp = 100
                },
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 265_000, IsHighEndDuty = true, InBossBattle = true },
                CurrentTarget = new(Enemy),
                Entities = new[] { hand },
                Party = distantAllies,
                ActionStates = rotation.ActionCatalog.Entries.Where(e => e.CanonicalId == EarthlyStarId)
                    .Select(e => default(ActionStateSnapshot) with
                    {
                        ActionKey = e.Key, Availability = Availability.Available, CanonicalId = e.CanonicalId,
                        ResolvedId = e.CanonicalId, IsUnlocked = true, IsUsable = true
                    }).ToArray()
            };

            var res = rotation.Resolve(frame, ogcd, combat.Snapshot.Epoch);
            Assert.Equal("earthly-star", res.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForLocation(handPos), res.Intent.Target);
            return true;
        });
    }

    [Fact]
    public void EarthlyStarNormalBossKeepsTargetAndMultiAddHitsBothAndParty()
    {
        var normalBossPos = new Vector3(100f, 0f, 100f);
        var normalBoss = default(EntitySnapshot) with
        {
            ObjectId = Enemy,
            Category = CombatEntityCategory.Hostile,
            IsHostile = true,
            IsBoss = true,
            IsDead = false,
            IsTargetable = true,
            PositionYalms = normalBossPos,
            HitboxRadiusYalms = 2f
        };
        var tightAllies = new[]
        {
            AllyAt(FirstAlly, 2, 100, new Vector3(100f, 0f, 106f)),
            AllyAt(FirstAlly + 1, 3, 100, new Vector3(108f, 0f, 100f)),
            AllyAt(FirstAlly + 2, 4, 100, new Vector3(92f, 0f, 100f)),
            AllyAt(FirstAlly + 3, 5, 100, new Vector3(100f, 0f, 111f)),
        };

        var add1Pos = new Vector3(89f, 0f, 108f);
        var add2Pos = new Vector3(114f, 0f, 106f);
        var add1 = default(EntitySnapshot) with
        {
            ObjectId = Enemy,
            Category = CombatEntityCategory.Hostile,
            IsHostile = true,
            IsDead = false,
            IsTargetable = true,
            PositionYalms = add1Pos,
            HitboxRadiusYalms = 3.3f
        };
        var add2 = add1 with { ObjectId = Enemy + 1, PositionYalms = add2Pos };
        var centralAllies = new[]
        {
            AllyAt(FirstAlly, 2, 100, new Vector3(100.3f, 0f, 100.1f)),
            AllyAt(FirstAlly + 1, 3, 100, new Vector3(101.2f, 0f, 101.7f)),
            AllyAt(FirstAlly + 2, 4, 100, new Vector3(101.5f, 0f, 99.3f)),
            AllyAt(FirstAlly + 3, 5, 100, new Vector3(103.4f, 0f, 96.8f)),
            AllyAt(FirstAlly + 4, 6, 100, new Vector3(97.9f, 0f, 101.3f)),
            AllyAt(FirstAlly + 5, 7, 100, new Vector3(99.0f, 0f, 101.3f)),
            AllyAt(FirstAlly + 6, 8, 100, new Vector3(89.5f, 0f, 103.4f)),
        };

        InRotation(World(), mitigate: false, heal: true, (_, combat, rotation) =>
        {
            var ogcd = rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Ogcd).Key;
            var epoch = combat.Snapshot.Epoch;
            var states = rotation.ActionCatalog.Entries.Where(e => e.CanonicalId == EarthlyStarId)
                .Select(e => default(ActionStateSnapshot) with
                {
                    ActionKey = e.Key, Availability = Availability.Available, CanonicalId = e.CanonicalId,
                    ResolvedId = e.CanonicalId, IsUnlocked = true, IsUsable = true
                }).ToArray();

            var normalFrame = default(CombatFrame) with
            {
                Header = new(1_000, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    ObjectId = 1, JobId = JobId.Astrologian, Level = 100, IsDead = false,
                    PositionYalms = new Vector3(100f, 0f, 109f), HitboxRadiusYalms = 0.5f, CurrentHp = 100, MaxHp = 100
                },
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 30_000, IsHighEndDuty = true, InBossBattle = true },
                CurrentTarget = new(Enemy),
                Entities = new[] { normalBoss },
                Party = tightAllies,
                ActionStates = states
            };
            var normalRes = rotation.Resolve(normalFrame, ogcd, epoch);
            Assert.Equal("earthly-star", normalRes.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForLocation(normalBossPos), normalRes.Intent.Target);

            var multiAddFrame = normalFrame with
            {
                Header = new(2_000, 1, 1),
                Player = normalFrame.Player with { PositionYalms = new Vector3(100.3f, 0f, 98.6f) },
                Entities = new[] { add1, add2 },
                Party = centralAllies
            };
            var multiAddRes = rotation.Resolve(multiAddFrame, ogcd, epoch);
            Assert.Equal("earthly-star", multiAddRes.Intent.ActionKey.Value);
            var loc = multiAddRes.Intent.Target.Location;
            Assert.NotEqual(add1Pos, loc);
            Assert.True(HorizontalDistance(loc, add1Pos) - 3.3f <= 20f);
            Assert.True(HorizontalDistance(loc, add2Pos) - 3.3f <= 20f);
            Assert.All(centralAllies, a => Assert.True(HorizontalDistance(loc, a.PositionYalms!.Value) - 0.5f <= 20f));
            Assert.True(HorizontalDistance(loc, multiAddFrame.Player.PositionYalms!.Value) - 0.5f <= 20f);
            return true;
        });
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b) =>
        MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    private static PartyMemberSnapshot AllyAt(ulong id, byte slot, uint hp, Vector3 position,
        JobId job = JobId.Paladin, JobRole role = JobRole.Tank) =>
        new(slot, id, job, 100, hp, 100, 10_000, 10_000, hp == 0)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = position, Role = role };

    private static PartyMemberSnapshot Ally(ulong id, byte slot, uint hp, float x,
        JobId job = JobId.Paladin, JobRole role = JobRole.Tank) =>
        new(slot, id, job, 100, hp, 100, 10_000, 10_000, hp == 0)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(x, 0, 0), Role = role };

    private static SimEntity Self() => Entity(SimulatedPlayer.Default.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100);

    private static SimEntity Hostile(ulong id, float x, bool dummy = false) =>
        Entity(id, CombatEntityCategory.Hostile, new Vector3(x, 0, 0), 100_000, dummy);

    private static SimEntity PartyEntity(PartyMemberSnapshot member) =>
        Entity(member.ObjectId, CombatEntityCategory.PartyMember, member.PositionYalms!.Value, member.CurrentHp!.Value);

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp, bool dummy = false) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, hp == 0, true, hp, Math.Max(100, hp),
            10_000, 10_000, null, IsDummy: dummy), $"Actor {id}");

    private sealed class ProbeSink : Jobs.IJobProbeSink
    {
        public List<string> Rows { get; } = [];
        public void Append(string channel, string line) => Rows.Add(line);
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        private static readonly HashSet<int> DetonateKeys = [VirtualKeys.VK_5];
        public bool Detonate { get; set; }
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, Detonate ? DetonateKeys : NoKeys, Detonate, false, Detonate);
    }

    private sealed class StaticCombatTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }
}
