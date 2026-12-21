using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using DrkActions = AEAssist4.Jobs.DarkKnight.DarkKnightActions;
using DrkFacts = AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;
using MemActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过宿主加载暗黑骑士包并验证循环、暗血/魔力/暗黑资源、血乱连击、减伤和目标选择。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class DarkKnightCombatRunTests
{
    private const ulong Enemy = 10;
    private const string PackageFolder = "DarkKnightAI";
    private const string RotationKey = "AEAssist.ACR.DarkKnightAI::ai.drk";

    private const uint HardSlashId = 3617;
    private const uint SyphonStrikeId = 3623;
    private const uint SouleaterId = 3632;
    private const uint UnmendId = 3624;
    private const uint UnleashId = 3621;
    private const uint StalwartSoulId = 16468;
    private const uint BloodspillerId = 7392;
    private const uint QuietusId = 7391;
    private const uint ScarletDeliriumId = 36928;
    private const uint ComeuppanceId = 36929;
    private const uint TorcleaverId = 36930;
    private const uint ImpalementId = 36931;
    private const uint DisesteemId = 36932;
    private const uint BloodWeaponId = 3625;
    private const uint DeliriumId = 7390;
    private const uint EdgeOfShadowId = 16470;
    private const uint FloodOfShadowId = 16469;
    private const uint SaltedEarthId = 3639;
    private const uint SaltAndDarknessId = 25755;
    private const uint AbyssalDrainId = 3641;
    private const uint CarveAndSpitId = 3643;
    private const uint LivingShadowId = 16472;
    private const uint ShadowbringerId = 25757;
    private const uint ShadowedVigilId = 36927;
    private const uint TheBlackestNightId = 7393;
    private const uint OblationId = 25754;
    private const uint RampartId = 7531;
    private const uint LivingDeadId = 3638;
    private const uint GritId = 3629;
    private const uint ProvokeId = 7533;
    private const uint ShirkId = 7537;

    private const uint GritStatus = 743;
    private const uint Delirium1972Status = 1972;
    private const uint Delirium3836Status = 3836;
    private const uint ScornStatus = 3837;
    private const uint DarkMindStatus = 746;
    private const uint TheBlackestNightStatus = 1178;
    private const uint RampartStatus = 1191;
    private const uint ReprisalStatus = 1193;
    private const uint OblationStatus = 2682;

    private static string BuiltDarkKnightDir =>
        Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);

    private static void InstallDarkKnightPackageInto(string acrRootDirectory)
    {
        var destination = Path.Combine(acrRootDirectory, PackageFolder);
        Directory.CreateDirectory(destination);
        foreach (var source in Directory.EnumerateFiles(BuiltDarkKnightDir, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(BuiltDarkKnightDir, source);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, true);
        }
    }

    [Fact]
    public void FactsHashMatchesComputeFactsHash()
    {
        var pack = JobCatalog.For(JobId.DarkKnight)!;
        Assert.Equal("darkknight", pack.Id);
        Assert.Equal(AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts.ComputeFactsHash(), pack.FactsHash);

        var model = pack.World.CreateGaugeModel();
        Assert.True(model.TryWriteCustomField(0, 60));
        var payload = model.GetPayload();
        Assert.True(pack.Client.TryReadTimelineField(in payload, "blood", out var blood));
        Assert.Equal(60, blood);
    }

    [Theory]
    [InlineData(5, new[] { HardSlashId, SyphonStrikeId, HardSlashId }, null)]
    [InlineData(35, new[] { HardSlashId, SyphonStrikeId, SouleaterId }, BloodWeaponId)]
    [InlineData(68, new[] { HardSlashId, BloodspillerId, BloodspillerId, BloodspillerId }, DeliriumId)]
    [InlineData(100, new[] { HardSlashId, DisesteemId, ScarletDeliriumId, ComeuppanceId, TorcleaverId }, DeliriumId)]
    public void LevelSyncChoosesAvailableComboAndBurstActions(byte level, uint[] expected, uint? expectedBurst)
    {
        var attempts = Run(World(level), 13_000);
        var weaponSkills = attempts.Where(a => a.ActionKind == ActionKind.Gcd);
        Assert.Equal(expected, weaponSkills.Take(expected.Length).Select(a => a.ActualId));
        var burstActions = attempts.Where(a => a.ActualId is BloodWeaponId or DeliriumId).Select(a => a.ActualId);
        Assert.Equal(expectedBurst is { } burst ? new[] { burst } : Array.Empty<uint>(), burstActions);
    }

    [Theory]
    [InlineData(30, 2.5f, 16466u)]
    [InlineData(39, 8f, 16466u)]
    [InlineData(40, 2.5f, 16467u)]
    [InlineData(100, 8f, FloodOfShadowId)]
    public void DarksideUsesFloodWhenEdgeIsLockedOrOutOfReach(byte level, float distance, uint expected)
    {
        var world = World(level, distance: distance);
        var attempts = Run(world, 4_000);
        Assert.Contains(attempts, a => a.ActualId == expected && a.TargetObjectId == Enemy);
        Assert.True(DarksideMs(world) > 0);
    }

    [Theory]
    [InlineData(39, HardSlashId)]
    [InlineData(40, UnleashId)]
    [InlineData(93, UnleashId)]
    [InlineData(94, HardSlashId)]
    public void TwoTargetComboTracksStalwartSoulAndMeleeMastery(byte level, uint firstGcd)
    {
        var attempts = Run(World(level, enemies: 2), 2_000);
        Assert.Equal(firstGcd, Assert.Single(attempts, a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Theory]
    [InlineData(56, AbyssalDrainId)]
    [InlineData(60, CarveAndSpitId)]
    public void SingleTargetUsesDrainUntilCarveIsLearned(byte level, uint expected)
    {
        var attempts = Run(World(level), 10_000);
        Assert.Equal(expected, Assert.Single(attempts, a => a.ActualId is AbyssalDrainId or CarveAndSpitId).ActualId);
    }

    [Fact]
    public void BurstUsesDeliriumThreeStepDisesteemShadowbringerAndSaltedEarth()
    {
        var world = World();
        var attempts = Run(world, 28_000);

        Assert.Single(attempts, a => a.ActualId == LivingShadowId);
        Assert.Single(attempts, a => a.ActualId == DeliriumId);
        Assert.Single(attempts, a => a.ActualId == SaltedEarthId);
        Assert.Single(attempts, a => a.ActualId == SaltAndDarknessId);
        Assert.Single(attempts, a => a.ActualId == CarveAndSpitId);

        var scarlet = Assert.Single(attempts, a => a.ActualId == ScarletDeliriumId && a.TargetObjectId == Enemy);
        var comeuppance = Assert.Single(attempts, a => a.ActualId == ComeuppanceId && a.TargetObjectId == Enemy);
        var torcleaver = Assert.Single(attempts, a => a.ActualId == TorcleaverId && a.TargetObjectId == Enemy);
        Assert.True(scarlet.SubmittedAtMs < comeuppance.SubmittedAtMs && comeuppance.SubmittedAtMs < torcleaver.SubmittedAtMs);

        var disesteem = Assert.Single(attempts, a => a.ActualId == DisesteemId && a.TargetObjectId == Enemy);
        var livingShadow = Assert.Single(attempts, a => a.ActualId == LivingShadowId);
        Assert.True(disesteem.SubmittedAtMs > livingShadow.SubmittedAtMs);
        Assert.Contains(attempts, a => a.ActualId == EdgeOfShadowId);
    }

    [Theory]
    [InlineData(70, SouleaterId)]
    [InlineData(90, BloodspillerId)]
    public void BloodSpenderWaitsUntilNextComboWouldOverflow(byte blood, uint thirdGcd)
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.DarkKnight, 1, null)
        {
            DarkKnight = new(blood, false, 30_000, 0, DarkKnightDeliriumStep.ScarletDelirium)
        });
        world.PutOnRecast(DeliriumId, 0);
        world.PutOnRecast(LivingShadowId, 0);

        var gcds = Run(world, 6500).Where(a => a.ActionKind == ActionKind.Gcd);
        Assert.Equal(new[] { HardSlashId, SyphonStrikeId, thirdGcd }, gcds.Select(a => a.ActualId));
    }

    [Theory]
    [InlineData(141u, 1ul, 2)]
    [InlineData(3849u, Enemy, 2)]
    [InlineData(3849u, Enemy + 1, 1)]
    [InlineData(0u, 1ul, 1)]
    public void ShadowbringerSpendsAllChargesOnlyDuringAnApplicablePartyBuff(uint buff, ulong buffTarget, int expected)
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.DarkKnight, 1, null)
        {
            DarkKnight = new(0, false, 45_000, 0, DarkKnightDeliriumStep.ScarletDelirium)
        });
        if (buff != 0)
            world.SetStatuses([new(buffTarget, buff, 23, 15_000, 1)]);
        world.PutOnRecast(DeliriumId, 0);
        world.PutOnRecast(LivingShadowId, 0);
        world.PutOnRecast(SaltedEarthId, 0);
        world.PutOnRecast(CarveAndSpitId, 0);

        var attempts = Run(world, 10_000);
        Assert.Equal(expected, attempts.Count(a => a.ActualId == ShadowbringerId));
    }

    [Fact]
    public void SoloDummyBurstHandlesHighEndBurstWindowAndCasualOwnBurst()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var dummy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
            {
                InCombat = true,
                IsDummy = true
            };
            var soloParty = new PartyMemberSnapshot[]
            {
                new(1, 1, JobId.DarkKnight, 100, 100, 100, 10_000, 10_000, false)
            };

            static ActionStateSnapshot[] OnlyActionReady(ActionCatalog cat, uint canonicalId, byte charges = 1, byte maxCharges = 1, long cd = 0) =>
                BuildActionStates(cat, entry => entry.CanonicalId == canonicalId
                    ? (charges, maxCharges, cd, true)
                    : ((byte)1, (byte)1, 30_000L, false));

            // 1. 高难单人木桩（HighEnd 模式与 7.0 木桩讨伐战 1191）：BurstWindowSnapshot 在 2 分钟爆发窗内驱动暗影使者、暗黑锋与血溅倾泻。
            var highEndFrame = BuildFrame(catalog, hp: 100, mp: 6_000, inCombat: true, enemies: [dummy]) with
            {
                CurrentTarget = new(Enemy),
                Party = soloParty,
                Encounter = default(EncounterSnapshot) with
                {
                    InCombat = true,
                    CombatElapsedMs = 12_000,
                    IsHighEndDuty = true,
                    IsDutyStarted = true,
                    DutyState = DutyState.InProgress,
                    DutyMode = CombatDutyMode.HighEnd
                },
                JobGauge = DrkGauge(blood: 50, hasDarkArts: false, darksideMs: 25_000)
            };
            var stoneSkySeaFrame = highEndFrame with
            {
                Header = highEndFrame.Header with { TerritoryId = 1191 },
                Encounter = highEndFrame.Encounter with { DutyMode = CombatDutyMode.Auto }
            };
            foreach (var burstFrame in new[] { highEndFrame, stoneSkySeaFrame })
            {
                Assert.Equal("shadowbringer", rotation.Resolve(burstFrame with { ActionStates = OnlyActionReady(catalog, DrkActions.Shadowbringer.CanonicalId, 1, 2, 45_000) }, ogcdKey, 1).Intent.ActionKey.Value);
                Assert.Equal("edge-of-darkness", rotation.Resolve(burstFrame with { ActionStates = OnlyActionReady(catalog, DrkActions.EdgeOfDarkness.CanonicalId) }, ogcdKey, 1).Intent.ActionKey.Value);
                Assert.Equal("bloodspiller", rotation.Resolve(burstFrame with { ActionStates = OnlyActionReady(catalog, DrkActions.Bloodspiller.CanonicalId) }, gcdKey, 1).Intent.ActionKey.Value);
            }

            // 2. 日常单人木桩：无团辅队友且非高难时，仅在自身爆发（如血乱/影身）内倾泻，爆发外保留。
            var casualNoBurst = highEndFrame with
            {
                Encounter = highEndFrame.Encounter with { IsHighEndDuty = false, CombatElapsedMs = 45_000 }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(casualNoBurst with { ActionStates = OnlyActionReady(catalog, DrkActions.Shadowbringer.CanonicalId, 1, 2, 45_000) }, ogcdKey, 1).Outcome);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(casualNoBurst with { ActionStates = OnlyActionReady(catalog, DrkActions.EdgeOfDarkness.CanonicalId) }, ogcdKey, 1).Outcome);
            Assert.NotEqual("bloodspiller", rotation.Resolve(casualNoBurst with
            {
                ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId is 3617 or 7392 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 30_000L, false))
            }, gcdKey, 1).Intent.ActionKey.Value);

            var casualOwnBurst = casualNoBurst with
            {
                JobGauge = new(JobGaugeKind.DarkKnight, 1, null)
                {
                    DarkKnight = new(50, false, 25_000, 15_000, DarkKnightDeliriumStep.ScarletDelirium)
                }
            };
            Assert.Equal("shadowbringer", rotation.Resolve(casualOwnBurst with { ActionStates = OnlyActionReady(catalog, DrkActions.Shadowbringer.CanonicalId, 1, 2, 45_000) }, ogcdKey, 1).Intent.ActionKey.Value);
            Assert.Equal("edge-of-darkness", rotation.Resolve(casualOwnBurst with { ActionStates = OnlyActionReady(catalog, DrkActions.EdgeOfDarkness.CanonicalId) }, ogcdKey, 1).Intent.ActionKey.Value);
            Assert.Equal("bloodspiller", rotation.Resolve(casualOwnBurst with
            {
                ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId is 3617 or 7392 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 30_000L, false))
            }, gcdKey, 1).Intent.ActionKey.Value);

            // 3. 8 人带团辅队友且未在自身爆发与团辅窗内时保留暗影使者（弗雷处于 75s 冷却）。
            var partyWithBuffer = casualNoBurst with
            {
                Party = new PartyMemberSnapshot[]
                {
                    soloParty[0],
                    new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)
                }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(partyWithBuffer with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == DrkActions.Shadowbringer.CanonicalId
                        ? ((byte)1, (byte)2, 45_000L, true)
                        : entry.CanonicalId == DrkActions.LivingShadow.CanonicalId
                            ? ((byte)0, (byte)1, 75_000L, false)
                            : ((byte)1, (byte)1, 30_000L, false))
            }, ogcdKey, 1).Outcome);
            return true;
        });
    }

    [Fact]
    public void TimelineBurstWindowHoldsShadowbringerAndDumpsChargesInsideShiftedWindow()
    {
        var world = World();
        world.SetParty([new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetGauge(new(JobGaugeKind.DarkKnight, 1, null)
        {
            DarkKnight = new(50, false, 45_000, 0, DarkKnightDeliriumStep.ScarletDelirium)
        });
        world.PutOnRecast(DeliriumId, 0);
        world.PutOnRecast(LivingShadowId, 0);
        world.PutOnRecast(SaltedEarthId, 0);
        world.PutOnRecast(CarveAndSpitId, 0);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 135_000 });

        var schedule = new TimelineSchedule(
            lengthMs: 200_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new(140_000, 160_000, TimelineBurstMode.Allowed)]);

        var attempts = RunWithTimeline(world, schedule, 12_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 135_000 + elapsed }));

        var bloodspiller = Assert.Single(attempts, a => a.ActualId == BloodspillerId);
        Assert.True(bloodspiller.SubmittedAtMs >= 5_000);
        var shadowbringers = attempts.Where(a => a.ActualId == ShadowbringerId).ToArray();
        Assert.Equal(2, shadowbringers.Length);
        Assert.All(shadowbringers, a => Assert.True(a.SubmittedAtMs >= 5_000));
    }

    [Fact]
    public void TimelineFightEndDumpsPooledResources()
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.DarkKnight, 1, null)
        {
            DarkKnight = new(50, false, 30_000, 0, DarkKnightDeliriumStep.ScarletDelirium)
        });
        world.SetParty([new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)]);
        world.PutOnRecast(DeliriumId, 0);
        world.PutOnRecast(LivingShadowId, 0);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 200_000 });

        var schedule = new TimelineSchedule(
            lengthMs: 206_500,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new(240_000, 260_000, TimelineBurstMode.Allowed)]);

        var attempts = RunWithTimeline(world, schedule, 6_500, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 200_000 + elapsed }));

        Assert.Contains(attempts, a => a.ActualId == BloodspillerId);
        Assert.Equal(2, attempts.Count(a => a.ActualId == ShadowbringerId));
        Assert.Contains(attempts, a => a.ActualId == EdgeOfShadowId);
    }

    [Fact]
    public void TimelineDowntimeDumpsExpiringScornWhileHoldingBlood()
    {
        var world = World();
        var player = world.Player.ObjectId;
        world.SetParty([new(2, 23, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetStatuses([new(player, ScornStatus, player, 10_000, 1)]);
        world.SetGauge(new(JobGaugeKind.DarkKnight, 1, null)
        {
            DarkKnight = new(50, false, 30_000, 0, DarkKnightDeliriumStep.ScarletDelirium)
        });
        world.PutOnRecast(DeliriumId, 0);
        world.PutOnRecast(LivingShadowId, 0);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 80_000 });

        var schedule = new TimelineSchedule(
            lengthMs: 200_000,
            segments: [new(84_000, 96_000, TimelineWindowFlags.Untargetable)],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new(120_000, 140_000, TimelineBurstMode.Allowed)]);

        var attempts = RunWithTimeline(world, schedule, 4_000, (scenario, elapsed) =>
            scenario.SetEncounter(scenario.Encounter with { CombatElapsedMs = 80_000 + elapsed }));

        Assert.Equal(DisesteemId, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
        Assert.DoesNotContain(attempts, a => a.ActualId == BloodspillerId);
    }

    [Fact]
    public void DarkArtsTriggersEdgeOfShadowAndRefundsMpInSimulation()
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.DarkKnight, 1, null)
        {
            DarkKnight = new(0, true, 30_000, 0, DarkKnightDeliriumStep.ScarletDelirium)
        });
        world.PutOnRecast(DeliriumId, 0);
        world.PutOnRecast(LivingShadowId, 0);
        world.PutOnRecast(SaltedEarthId, 0);
        world.PutOnRecast(CarveAndSpitId, 0);
        world.PutOnRecast(ShadowbringerId, 0);

        var attempts = Run(world, 3_000);
        Assert.Contains(attempts, a => a.ActualId == EdgeOfShadowId);
        Assert.True(world.TryReadGauge(out var gauge));
        Assert.False(Assert.IsType<DarkKnightGauge>(gauge.DarkKnight).HasDarkArts);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void CountdownPullIsOptInAndHonorsCancellation(bool enabled, bool cancelled)
    {
        var world = World();
        world.SetEncounter(world.Encounter with { CountdownRemainingMs = 4000, InCombat = false, CombatElapsedMs = null });
        var idleEnemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            idleEnemy with { Snapshot = idleEnemy.Snapshot with { InCombat = false } }
        ]);
        var attempts = RunWithFrames(world, 4800, (scenario, elapsed) =>
        {
            if (cancelled && elapsed == 2000)
                scenario.SetEncounter(scenario.Encounter with { CountdownRemainingMs = null });
        }, ("countdown-pull", enabled));

        if (enabled && !cancelled)
        {
            var pull = Assert.Single(attempts, a => a.SubmittedAtMs < 4000);
            Assert.Equal(UnmendId, pull.ActualId);
            Assert.InRange(pull.SubmittedAtMs, 3500, 3999);
        }
        else if (cancelled)
        {
            Assert.DoesNotContain(attempts, a => a.SubmittedAtMs < 4000);
        }
        else
        {
            // 最后 100ms 开怪窗口（PullWindowOpen）允许无预拉抢开，仅验证 100ms 之前保持静默。
            Assert.DoesNotContain(attempts, a => a.SubmittedAtMs < 3_900);
        }
    }

    [Theory]
    [InlineData(100, 12f, UnmendId)]
    [InlineData(100, 4f, UnleashId)]
    [InlineData(12, 4f, UnleashId)]
    [InlineData(5, 2f, HardSlashId)]
    public void AutoPullUsesAnAvailableWeaponSkillAtTheSelectedTrashMob(byte level, float distance, uint expected)
    {
        var world = AutoPullWorld(level, distance);

        Assert.Empty(Run(world, 1000));
        var attempt = Assert.Single(Run(world, 1000, ("auto-pull", true)));

        Assert.Equal(expected, attempt.ActualId);
        Assert.Equal(expected == UnleashId ? world.Player.ObjectId : Enemy, attempt.TargetObjectId);
    }

    [Fact]
    public void AutoPullCoversUnselectedTrashAndRestoresOnlyLostEnmity()
    {
        const ulong healer = 20;
        const ulong second = Enemy + 1;
        const ulong distant = Enemy + 2;
        var world = AutoPullWorld();
        world.SetCurrentTarget(null);
        world.SetParty([new(2, healer, JobId.WhiteMage, 100, 100, 100, 10_000, 10_000, false)]);
        world.SetEncounter(world.Encounter with { InCombat = true });
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Trash(Enemy, 2f, victim: healer),
            Trash(second, 4f, victim: healer),
            Trash(distant, 22f, victim: healer)
        ]);
        world.SetEnemyListEntries([Enmity(Enemy, 10), Enmity(second, 40)]);

        var attempts = RunWithFrames(world, 6200, (scenario, elapsed) =>
        {
            if (elapsed == 600)
                scenario.SetEnemyListEntries([Enmity(Enemy, 100), Enmity(second, 100)]);
            if (elapsed == 1800)
                scenario.SetEnemyListEntries([Enmity(Enemy, 100), Enmity(second, 100), Enmity(distant, 100)]);
            if (elapsed == 4100)
                scenario.SetEnemyListEntries([Enmity(Enemy, 100), Enmity(second, 45), Enmity(distant, 100)]);
        }, ("auto-pull", true));

        Assert.Equal(UnleashId, attempts.First(attempt => attempt.ActionKind == ActionKind.Gcd).ActualId);
        var provoke = Assert.Single(attempts, attempt => attempt.ActualId == ProvokeId);
        Assert.Equal(distant, provoke.TargetObjectId);
        Assert.Contains(attempts, attempt => attempt.ActualId is UnleashId or StalwartSoulId && attempt.SubmittedAtMs >= 4100);
    }

    [Fact]
    public void AreaBurstCountsNearbyHitsAndUsesAreaActions()
    {
        var world = World(enemies: 4);
        world.SetGauge(new(JobGaugeKind.DarkKnight, 1, null)
        {
            DarkKnight = new(50, false, 30_000, 0, DarkKnightDeliriumStep.ScarletDelirium)
        });
        var self = world.Player.ObjectId;
        var attempts = Run(world, 24_000);
        Assert.Contains(attempts, a => a.ActualId == UnleashId && a.TargetObjectId == self);
        Assert.Contains(attempts, a => a.ActualId == StalwartSoulId && a.TargetObjectId == self);
        Assert.Contains(attempts, a => a.ActualId == ImpalementId && a.TargetObjectId == self);
        Assert.Contains(attempts, a => a.ActualId == FloodOfShadowId);
        Assert.Contains(attempts, a => a.ActualId == AbyssalDrainId);
        Assert.DoesNotContain(attempts, a => a.ActualId is CarveAndSpitId or ScarletDeliriumId or BloodspillerId or EdgeOfShadowId);
    }

    [Fact]
    public void DisablingFrameworkAoeKeepsDarkKnightOnSingleTargetInAPack()
    {
        var attempts = RunWithFrames(World(enemies: 4), 24_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });

        Assert.DoesNotContain(attempts, a => a.ActualId is UnleashId or StalwartSoulId or QuietusId or ImpalementId or FloodOfShadowId or AbyssalDrainId);
        Assert.Contains(attempts, a => a.ActualId == DisesteemId && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == SouleaterId && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == ScarletDeliriumId && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == EdgeOfShadowId && a.TargetObjectId == Enemy);
        Assert.Contains(attempts, a => a.ActualId == CarveAndSpitId && a.TargetObjectId == Enemy);
    }

    [Fact]
    public void AoeDisabledStillUsesSaltedEarthAtFiveYalms()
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
            var saltedEarth = DrkActions.SaltedEarth;
            var frame = BuildFrame(catalog, hp: 100, mp: 6_000, inCombat: true, enemies: [enemy]) with
            {
                AoeDisabled = true,
                CurrentTarget = new(Enemy),
                ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId == saltedEarth.CanonicalId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false))
            };

            var result = rotation.Resolve(frame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(saltedEarth.Key, result.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void OutsideMeleeUsesUnmendAndHoldsMeleeActions()
    {
        var world = World(distance: 12);
        var player = world.Player.ObjectId;
        world.SetStatuses([new(player, Delirium3836Status, player, 10_000, 3)]);

        var attempts = Run(world, 5000);
        Assert.Contains(attempts, a => a.ActualId == UnmendId && a.TargetObjectId == Enemy);
        Assert.DoesNotContain(attempts, a => a.ActualId is HardSlashId or ScarletDeliriumId or EdgeOfShadowId);
    }

    [Fact]
    public void HostMitigationControlsDarkKnightDefenseAndGritRemainsIndependent()
    {
        var world = World(hp: 10);
        var defaults = Run(world, 5000);
        Assert.DoesNotContain(defaults, a => a.ActualId is LivingDeadId or GritId or ShadowedVigilId or TheBlackestNightId);

        var stanceOnly = RunWithFrames(World(hp: 10), 5000, (_, _) =>
            App.Resolve<Configuration>().CombatRoutine.AutoTankStance = true);
        Assert.Single(stanceOnly, a => a.ActualId == GritId && a.TargetObjectId == world.Player.ObjectId);
        Assert.DoesNotContain(stanceOnly, a => a.ActualId is LivingDeadId or ShadowedVigilId or TheBlackestNightId);

        var enabled = RunWithFrames(World(hp: 10), 5000, (_, elapsed) =>
        {
            if (elapsed == 100)
            {
                var settings = App.Resolve<Configuration>().CombatRoutine;
                settings.AutoMitigation = true;
                settings.DisableAutoMitigationInHighEndDuty = false;
            }
        }, ("auto-invuln", true));
        Assert.Single(enabled, a => a.ActualId == LivingDeadId && a.TargetObjectId == world.Player.ObjectId);
        Assert.Contains(enabled, a => a.ActualId == TheBlackestNightId);
        Assert.Contains(enabled, a => a.ActualId == OblationId);
        Assert.DoesNotContain(enabled, a => a.ActualId == GritId);

        // 自动减伤开启但无敌开关关闭：仍交至黑之夜/献奉，但不交行尸走肉。
        var withoutAutoInvuln = RunWithFrames(World(hp: 10), 5000, (_, elapsed) =>
        {
            if (elapsed == 100)
            {
                var settings = App.Resolve<Configuration>().CombatRoutine;
                settings.AutoMitigation = true;
                settings.DisableAutoMitigationInHighEndDuty = false;
            }
        }, ("auto-invuln", false));
        Assert.DoesNotContain(withoutAutoInvuln, a => a.ActualId == LivingDeadId);
        Assert.Contains(withoutAutoInvuln, a => a.ActualId == TheBlackestNightId);

        // 无敌开关开启，但血量被机制压到恰好 1：不自动交行尸走肉。
        var oneHpWithAutoInvuln = RunWithFrames(World(hp: 1), 5000, (_, elapsed) =>
        {
            if (elapsed == 100)
            {
                var settings = App.Resolve<Configuration>().CombatRoutine;
                settings.AutoMitigation = true;
                settings.DisableAutoMitigationInHighEndDuty = false;
            }
        }, ("auto-invuln", true));
        Assert.DoesNotContain(oneHpWithAutoInvuln, a => a.ActualId == LivingDeadId);
        Assert.Contains(oneHpWithAutoInvuln, a => a.ActualId == TheBlackestNightId);
    }

    [Theory]
    [InlineData(5, 0L, true)]
    [InlineData(29, 1_000L, true)]
    [InlineData(5, 4_000L, false)]
    [InlineData(32, 0L, false)]
    public void AllyTankBusterProtectsTheMarkedMemberEvenAtFullHp(float distance, long tbnMs, bool expected)
    {
        var ally = PartyAlly(2, 20, 100, distance);
        InRotation(World(), (_, loaded) =>
        {
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.DarkKnight, IsDead = false, ObjectId = 1, Level = 100,
                    PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                Party = new[] { ally },
                Statuses = tbnMs > 0 ? new[] { new StatusSnapshot(ally.ObjectId, TheBlackestNightStatus, 21, tbnMs, 1) } : [],
                ActionStates = new[] { default(ActionStateSnapshot) with
                {
                    ActionKey = new("the-blackest-night"),
                    Availability = Availability.Available, IsUnlocked = true, IsUsable = false, IsOffCooldown = true,
                    ResolvedId = TheBlackestNightId
                } }
            };
            var request = new MitigationRequest(Enemy, 1000, 2_500) { TargetObjectId = ally.ObjectId };
            var action = loaded.Rotation.ResolveTankBusterMitigation(frame, request, 1);
            if (expected)
                Assert.Equal(new MitigationAction(new("the-blackest-night"), ActionTarget.ForObjectId(ally.ObjectId)), action);
            else
                Assert.Null(action);
            return true;
        });
    }

    [Theory]
    [InlineData(3, false, "reprisal")]
    [InlineData(12, false, "dark-missionary")]
    [InlineData(3, true, null)]
    public void PartyMitigationRespectsRangeAndExistingCoverage(float distance, bool covered, string? expected)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 7535 or 16471);
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.DarkKnight, IsDead = false, ObjectId = 1, Level = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                Entities = new[] { Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 100_000).Snapshot },
                Statuses = covered ? new[] { new StatusSnapshot(Enemy, 1193, 11, 5000, 1) } : Array.Empty<StatusSnapshot>(),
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
    [InlineData(true, true, 0u, 0, "the-blackest-night")]
    [InlineData(false, true, 0u, 0, "rampart")]
    [InlineData(false, false, 0u, 0, "shadow-wall")]
    [InlineData(true, true, 1191u, 3_000, null)]
    [InlineData(true, true, 1191u, 500, "the-blackest-night")]
    public void TankBusterDefensePrefersTbnAndRespectsExistingCoverage(
        bool tbnReady, bool rampartReady, uint statusId, long statusRemaining, string? expected)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 7393 or 7531 or 3636);
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with { JobId = JobId.DarkKnight, IsDead = false, ObjectId = 1, Level = 100, HitboxRadiusYalms = 0.5f },
                Statuses = statusId == 0 ? Array.Empty<StatusSnapshot>() : new[] { new StatusSnapshot(1, statusId, 1, statusRemaining, 1) },
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId == 3636 ? ShadowedVigilId : entry.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = entry.CanonicalId switch { 7393 => tbnReady, 7531 => rampartReady, _ => true }
                }).ToArray()
            };

            var action = rotation.ResolveTankBusterMitigation(frame, new MitigationRequest(Enemy, 1000, 2_500), 1);
            Assert.Equal(expected, action?.ActionKey.Value);
            return true;
        });
    }

    [Theory]
    [InlineData(TimelineDamageType.Unknown, "rampart", RampartStatus)]
    [InlineData(TimelineDamageType.Magical, "dark-mind", DarkMindStatus)]
    public void EarlyBossTankBusterOpensPreparationLongCooldownAndStacksTbn(
        TimelineDamageType damageType, string expectedEarlyKey, uint earlyStatusId)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 7393 or 7531 or 3636 or 3634 or 25754);
            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true, IsDummy = false, InCombat = true
            };
            var actionStates = entries.Select(entry => default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                ResolvedId = entry.CanonicalId == 3636 ? ShadowedVigilId : entry.CanonicalId,
                IsUnlocked = true, IsUsable = true, IsOffCooldown = true
            }).ToArray();

            var player = default(PlayerSnapshot) with
            {
                JobId = JobId.DarkKnight, IsDead = false, ObjectId = 1, Level = 100,
                CurrentHp = 100, MaxHp = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
            };
            var request = new MitigationRequest(Enemy, 1000, 4_500) { DamageType = damageType };

            var earlyFrame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Encounter = default(EncounterSnapshot) with { IsHighEndDuty = true },
                Player = player,
                Entities = new[] { boss },
                ActionStates = actionStates
            };
            var earlyAction = rotation.ResolveTankBusterMitigation(earlyFrame, request, 1);
            Assert.NotNull(earlyAction);
            Assert.Equal(expectedEarlyKey, earlyAction!.Value.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, earlyAction.Value.Target);
            Assert.True(earlyAction.Value.IsPreparation);

            var followUpFrame = earlyFrame with
            {
                Header = new(2_500, 1, 1),
                Statuses = new[] { new StatusSnapshot(1, earlyStatusId, 1, 10_000, 1) }
            };
            var followUpAction = rotation.ResolveTankBusterMitigation(followUpFrame, request, 2);
            Assert.NotNull(followUpAction);
            Assert.Equal("the-blackest-night", followUpAction!.Value.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, followUpAction.Value.Target);
            Assert.False(followUpAction.Value.IsPreparation);
            return true;
        });
    }

    [Theory]
    [InlineData(true, true, true, 0u, "rampart")]
    [InlineData(false, true, true, 0u, "shadow-wall")]
    [InlineData(false, false, true, 0u, "oblation")]
    [InlineData(false, false, false, 0u, null)]
    [InlineData(true, true, true, DarkMindStatus, "rampart")]
    public void PhysicalTankBusterPrefersPhysicalMitigationOverDarkMind(
        bool rampartReady, bool shadowWallReady, bool oblationReady, uint statusId, string? expected)
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 7393 or 7531 or 3636 or 3634 or 25754);
            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true, IsDummy = false, InCombat = true
            };
            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.DarkKnight, IsDead = false, ObjectId = 1, Level = 100, CurrentHp = 100, MaxHp = 100, HitboxRadiusYalms = 0.5f
                },
                Entities = new[] { boss },
                Statuses = statusId == 0 ? Array.Empty<StatusSnapshot>() : new[] { new StatusSnapshot(1, statusId, 1, 10_000, 1) },
                ActionStates = entries.Select(entry => default(ActionStateSnapshot) with
                {
                    ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                    ResolvedId = entry.CanonicalId == 3636 ? ShadowedVigilId : entry.CanonicalId,
                    IsUnlocked = true,
                    IsUsable = entry.CanonicalId switch
                    {
                        7393 => false,
                        7531 => rampartReady,
                        3636 => shadowWallReady,
                        25754 => oblationReady,
                        3634 => true,
                        _ => false
                    }
                }).ToArray()
            };

            var request = new MitigationRequest(Enemy, 1000, 2_500) { DamageType = TimelineDamageType.Physical };
            var action = rotation.ResolveTankBusterMitigation(frame, request, 1);
            Assert.Equal(expected, action?.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void HighSeverityRaidwideStacksReprisalPreparationAndDarkMissionary()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 7535 or 16471);
            var actionStates = entries.Select(entry => default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                ResolvedId = entry.CanonicalId, IsUnlocked = true, IsUsable = true
            }).ToArray();

            var frame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.DarkKnight, IsDead = false, ObjectId = 1, Level = 100, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                },
                Entities = new[] { Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3f, 0, 0), 100_000).Snapshot },
                ActionStates = actionStates
            };
            var request = new MitigationRequest(Enemy, 1000, 3_000) { Severity = TimelineEventSeverity.High };

            var first = rotation.ResolveMitigation(frame, request, 1);
            Assert.NotNull(first);
            Assert.Equal("reprisal", first!.Value.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, first.Value.Target);
            Assert.True(first.Value.IsPreparation);

            var secondFrame = frame with { Statuses = new[] { new StatusSnapshot(Enemy, ReprisalStatus, 1, 10_000, 1) } };
            var second = rotation.ResolveMitigation(secondFrame, request, 2);
            Assert.NotNull(second);
            Assert.Equal("dark-missionary", second!.Value.ActionKey.Value);
            Assert.Equal(ActionTarget.Self, second.Value.Target);
            Assert.False(second.Value.IsPreparation);
            return true;
        });
    }

    [Fact]
    public void PersonalDoesNotBurnTbnAtSeventyPercentHpAndStillStacksCriticalMitigation()
    {
        var moderateHp = RunWithFrames(World(hp: 70), 5_000, (_, elapsed) =>
        {
            if (elapsed == 100)
            {
                var settings = App.Resolve<Configuration>().CombatRoutine;
                settings.AutoMitigation = true;
                settings.DisableAutoMitigationInHighEndDuty = false;
            }
        });
        Assert.DoesNotContain(moderateHp,
            a => a.ActualId is TheBlackestNightId or OblationId or LivingDeadId or RampartId or ShadowedVigilId);

        var criticalHp = RunWithFrames(World(hp: 10), 5_000, (_, elapsed) =>
        {
            if (elapsed == 100)
            {
                var settings = App.Resolve<Configuration>().CombatRoutine;
                settings.AutoMitigation = true;
                settings.DisableAutoMitigationInHighEndDuty = false;
            }
        }, ("auto-invuln", true));
        Assert.Single(criticalHp, a => a.ActualId == LivingDeadId);
        Assert.Contains(criticalHp, a => a.ActualId == TheBlackestNightId);
        Assert.Contains(criticalHp, a => a.ActualId == OblationId);
    }

    [Fact]
    public void PersonalHoldsMitigationForEarlyBossCastAtModerateHpButFiresTbnAtCriticalHp()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var entries = rotation.ActionCatalog.Entries.Where(a => a.CanonicalId is 7393 or 7531 or 3636);
            var boss = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot with
            {
                IsBoss = true, IsDummy = false, InCombat = true,
                IsCasting = true, IsCastInterruptible = false, CastActionId = 1000,
                CastRemainingMs = 4_000, CastTargetObjectId = 1, CurrentTargetObjectId = 1
            };
            var actionStates = entries.Select(entry => default(ActionStateSnapshot) with
            {
                ActionKey = entry.Key, Availability = Availability.Available, CanonicalId = entry.CanonicalId,
                ResolvedId = entry.CanonicalId == 3636 ? ShadowedVigilId : entry.CanonicalId,
                IsUnlocked = true, IsUsable = true, IsOffCooldown = true
            }).ToArray();

            var baseFrame = default(CombatFrame) with
            {
                Header = new(500, 1, 1),
                AutoMitigationEnabled = true,
                Encounter = default(EncounterSnapshot) with { InCombat = true },
                Entities = new[] { boss },
                ActionStates = actionStates
            };

            var moderateFrame = baseFrame with
            {
                Player = default(PlayerSnapshot) with
                {
                    JobId = JobId.DarkKnight, IsDead = false, ObjectId = 1, Level = 100,
                    CurrentHp = 45, MaxHp = 100, CurrentMp = 10_000, MaxMp = 10_000, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                }
            };
            var held = rotation.Resolve(moderateFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.NoDecision, held.Outcome);

            var criticalFrame = baseFrame with
            {
                Player = moderateFrame.Player with { CurrentHp = 35 }
            };
            var emergency = rotation.Resolve(criticalFrame, ogcdKey, 2);
            Assert.Equal(ResolverOutcome.Execute, emergency.Outcome);
            Assert.Equal("the-blackest-night", emergency.Intent.ActionKey.Value);
            return true;
        });
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ShirkHotkeyTargetsOnlyAnAvailableCoTankInCombat(bool hasValidTank, bool inCombat)
    {
        const ulong coTank = 30;
        var world = World();
        world.SetEncounter(world.Encounter with { InCombat = inCombat });
        var player = world.Player.ObjectId;
        PartyMemberSnapshot[] party =
        [
            Member(7, 31, JobId.Gunbreaker, JobRole.Tank, 4, targetable: hasValidTank),
            Member(1, player, JobId.DarkKnight, JobRole.Tank, 0),
            Member(2, 20, JobId.Bard, JobRole.RangedDps, 2),
            Member(3, 21, JobId.Paladin, JobRole.Tank, 3, dead: true),
            Member(4, 22, JobId.Warrior, JobRole.Tank, 40),
            Member(5, coTank, JobId.Paladin, JobRole.Tank, 6, targetable: hasValidTank),
        ];
        world.SetParty(party);
        world.SetEntities([
            Entity(player, CombatEntityCategory.PartyMember, Vector3.Zero, 100),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000),
            .. party.Where(m => m.ObjectId != player).Select(m =>
            {
                var entity = Entity(m.ObjectId, CombatEntityCategory.PartyMember, m.PositionYalms!.Value, m.CurrentHp!.Value);
                return entity with { Snapshot = entity.Snapshot with { IsDead = m.IsDead, IsTargetable = m.IsTargetable } };
            }),
        ]);
        var input = new HeadlessHotkeyInput();

        InRotation(world, (host, _) =>
        {
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = true;
            Advance(1500);
            Assert.DoesNotContain(combat.Snapshot.Attempts, a => a.ActualId == ShirkId);

            input.ShirkPressed = true;
            Advance(4000);

            if (hasValidTank && inCombat)
            {
                var attempt = Assert.Single(combat.Snapshot.Attempts, a => a.ActualId == ShirkId);
                Assert.Equal(coTank, attempt.TargetObjectId);
                Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
            }
            else
            {
                Assert.DoesNotContain(combat.Snapshot.Attempts, a => a.ActualId == ShirkId);
            }
            Assert.Equal(Enemy, world.CurrentTargetObjectId);
            return true;

            void Advance(int duration)
            {
                for (var elapsed = 0; elapsed < duration; elapsed += 100)
                {
                    world.Advance(100);
                    host.MockFramework.TriggerFrame();
                    host.MockFramework.TriggerFrame();
                }
            }
        }, input);

        static PartyMemberSnapshot Member(byte slot, ulong id, JobId job, JobRole role, float distance,
            bool dead = false, bool targetable = true) =>
            new(slot, id, job, 100, dead ? 0u : 100u, 100, 10_000, 10_000, dead)
            {
                Role = role, PositionYalms = new Vector3(distance, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = targetable,
            };
    }

    [Fact]
    public void DarkKnightOverlayPanesExposeControlsAlongsideFrameworkTogglesAndHotkeys()
    {
        string[] expectedCommands =
        [
            "ShirkOtherTank",
            "mit.party.reprisal",
            "mit.party.dark_missionary",
            "mit.self.rampart",
            "mit.self.shadow_wall",
            "mit.self.dark_mind",
            "mit.self.oblation",
            "mit.self.blackest_night",
            "mit.self.living_dead",
            "mit.ally.blackest_night",
            "mit.ally.oblation",
            "util.anti_kb",
            "util.interrupt"
        ];

        var result = InRotation(World(), (_, loaded) =>
        {
            var controlsPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Controls);
            var hotkeysPane = Assert.Single(loaded.Ui.Panes, p => p.Kind == OverlayPaneKind.Hotkeys);
            foreach (var cmd in expectedCommands)
            {
                var registered = Assert.Single(loaded.Rotation.NamedCommands, c => c.Name == cmd);
                Assert.NotNull(registered.Spec);
                Assert.False(string.IsNullOrWhiteSpace(registered.Spec!.Summary));
            }

            Assert.Contains(loaded.Ui.Definition.Settings, s => s.Key == "emergency-ally-tbn");
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.high_end");
            Assert.Contains(loaded.Ui.Definition.Presets, p => p.Key == "preset.dungeon");
            Assert.True(loaded.Ui.SetControl("auto-invuln", SettingValue.FromBool(false)));
            loaded.Ui.PublishFrame();
            Assert.False(loaded.Ui.ContractSettings["auto-invuln"].Bool);
            Assert.True(loaded.Ui.ApplyPreset("preset.high_end"));
            loaded.Ui.PublishFrame();
            Assert.False(loaded.Ui.ContractSettings["auto-pull"].Bool);
            Assert.False(loaded.Ui.ContractSettings["emergency-ally-tbn"].Bool);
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
        Assert.Contains("mit.party.dark_missionary", result.Item2);
        Assert.Contains("mit.self.rampart", result.Item2);
        Assert.Contains("util.anti_kb", result.Item2);
        Assert.Contains("mit.self.living_dead", result.Item2);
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

            var frame = BuildFrame(catalog, hp: 100, mp: 6_000, inCombat: true, enemies: [castingEnemy]) with
            {
                CurrentTarget = new(Enemy),
                JobGauge = DrkGauge(darksideMs: 30_000)
            };

            // 自动打断统一归宿主共通技能管理，ACR 自身 oGCD 不再重复发出插言；但 util.interrupt 命令仍可手动打断。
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
    public void DungeonDyingPackHoldsBurstCooldownsWhileBossShootsNormally(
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

            var frame = BuildFrame(catalog, hp: 100, mp: 6_000, inCombat: true, isDungeon: true, inBossBattle: inBossBattle, enemies: [lowEnemy]) with
            {
                CurrentTarget = new(Enemy),
                JobGauge = DrkGauge(darksideMs: 30_000)
            };
            Assert.True(loaded.Ui.SetControl("dungeon-save-burst", SettingValue.FromBool(dungeonSaveBurst)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;

            // 全部爆发技能就绪时：残血小怪应全部保留（返回 NoDecision），Boss/关开关则正常交出弗雷。
            var result = rotation.Resolve(frame, ogcdKey, 1);
            if (expectsBurst)
            {
                Assert.Equal(ResolverOutcome.Execute, result.Outcome);
                Assert.Equal("living-shadow", result.Intent.ActionKey.Value);
            }
            else
            {
                Assert.Equal(ResolverOutcome.NoDecision, result.Outcome);
            }

            // 弗雷已进入冷却后，血乱（blood-weapon）与腐秽大地（salted-earth）同样在残血小怪保留、Boss 放行。
            var deliriumFrame = frame with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == DrkActions.BloodWeapon.CanonicalId || entry.CanonicalId == DrkActions.SaltedEarth.CanonicalId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };
            var deliriumResult = rotation.Resolve(deliriumFrame, ogcdKey, 1);
            if (expectsBurst)
            {
                Assert.Equal(ResolverOutcome.Execute, deliriumResult.Outcome);
                Assert.Equal("blood-weapon", deliriumResult.Intent.ActionKey.Value);
            }
            else
            {
                Assert.Equal(ResolverOutcome.NoDecision, deliriumResult.Outcome);
            }

            var saltedOnlyFrame = frame with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == DrkActions.SaltedEarth.CanonicalId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };
            var saltedResult = rotation.Resolve(saltedOnlyFrame, ogcdKey, 1);
            if (expectsBurst)
            {
                Assert.Equal(ResolverOutcome.Execute, saltedResult.Outcome);
                Assert.Equal("salted-earth", saltedResult.Intent.ActionKey.Value);
            }
            else
            {
                Assert.Equal(ResolverOutcome.NoDecision, saltedResult.Outcome);
            }

            // 暗影使者仅 1 层且非临近溢出时残血小怪保留；2 层满充能时允许泄出防溢出。
            if (!expectsBurst)
            {
                var singleCharge = frame with
                {
                    ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId == DrkActions.Shadowbringer.CanonicalId
                        ? ((byte)1, (byte)2, 20_000L, true)
                        : ((byte)1, (byte)1, 0L, false))
                };
                Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(singleCharge, ogcdKey, 1).Outcome);

                var cappedCharge = frame with
                {
                    ActionStates = BuildActionStates(catalog, entry => entry.CanonicalId == DrkActions.Shadowbringer.CanonicalId
                        ? ((byte)2, (byte)2, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
                };
                var cappedResult = rotation.Resolve(cappedCharge, ogcdKey, 1);
                Assert.Equal(ResolverOutcome.Execute, cappedResult.Outcome);
                Assert.Equal("shadowbringer", cappedResult.Intent.ActionKey.Value);
            }

            return true;
        });
    }

    [Fact]
    public void SaltedEarthWaitsForSettledMotionInDungeonTrashButNotOnBoss()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var healthyTrash = Trash(Enemy, 2.5f, victim: 1).Snapshot with { CurrentHp = 80, MaxHp = 100 };
            var trashBase = BuildFrame(catalog, hp: 100, mp: 6_000, inCombat: true, isDungeon: true, enemies: [healthyTrash]) with
            {
                CurrentTarget = new(Enemy),
                JobGauge = DrkGauge(darksideMs: 30_000),
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == DrkActions.SaltedEarth.CanonicalId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };

            Assert.True(rotation.OnEnter().Succeeded);

            var movingTrash = trashBase with
            {
                Header = new(500, 1, 1),
                Player = trashBase.Player with { IsMoving = true }
            };
            rotation.OnUpdate(movingTrash, 1);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(movingTrash, ogcdKey, 1).Outcome);

            var justStoppedTrash = trashBase with
            {
                Header = new(1_000, 1, 1),
                Player = trashBase.Player with { IsMoving = false }
            };
            rotation.OnUpdate(justStoppedTrash, 2);
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(justStoppedTrash, ogcdKey, 2).Outcome);

            var settledTrash = trashBase with
            {
                Header = new(2_000, 1, 1),
                Player = trashBase.Player with { IsMoving = false }
            };
            rotation.OnUpdate(settledTrash, 3);
            var placed = rotation.Resolve(settledTrash, ogcdKey, 3);
            Assert.Equal(ResolverOutcome.Execute, placed.Outcome);
            Assert.Equal("salted-earth", placed.Intent.ActionKey.Value);

            // Boss 战即使处于移动状态也不受小怪停稳门控限制。
            var bossEnemy = Trash(Enemy, 2.5f, victim: 1, boss: true).Snapshot;
            var movingBoss = trashBase with
            {
                Header = new(2_500, 1, 1),
                Encounter = trashBase.Encounter with { InBossBattle = true },
                Player = trashBase.Player with { IsMoving = true },
                Entities = new[] { trashBase.Entities.Span[0], bossEnemy }
            };
            rotation.OnUpdate(movingBoss, 4);
            var bossPlaced = rotation.Resolve(movingBoss, ogcdKey, 4);
            Assert.Equal(ResolverOutcome.Execute, bossPlaced.Outcome);
            Assert.Equal("salted-earth", bossPlaced.Intent.ActionKey.Value);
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

            var baseFrame = BuildFrame(catalog, hp: 90, mp: 6_000, inCombat: true, isDungeon: true, enemies: pack) with
            {
                AutoMitigationEnabled = true,
                CurrentTarget = new(10),
                JobGauge = DrkGauge(darksideMs: 30_000),
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 3636 or 7531 or 7548 or 25754 or 7535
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

            // 2. 停稳达到 1000ms 后按 ShadowWall → Rampart → ArmsLength → Oblation → Reprisal 互斥轮转。
            var settled = baseFrame with
            {
                Header = new(2_000, 1, 1),
                Player = baseFrame.Player with { IsMoving = false }
            };
            rotation.OnUpdate(settled, 3);

            var first = rotation.Resolve(settled, ogcdKey, 3);
            Assert.Equal(ResolverOutcome.Execute, first.Outcome);
            Assert.Equal("shadow-wall", first.Intent.ActionKey.Value);

            var covered = settled with
            {
                Statuses = new[] { new StatusSnapshot(1, DrkFacts.ShadowedVigilStatus, 1, 10_000, 1) }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(covered, ogcdKey, 3).Outcome);

            var second = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 7531 or 7548 or 25754 or 7535 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("rampart", second.Intent.ActionKey.Value);

            var third = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 7548 or 25754 or 7535 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("arms-length", third.Intent.ActionKey.Value);

            var fourth = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 25754 or 7535 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("oblation", fourth.Intent.ActionKey.Value);

            var fifth = rotation.Resolve(settled with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == 7535 ? ((byte)1, (byte)1, 0L, true) : ((byte)1, (byte)1, 0L, false))
            }, ogcdKey, 3);
            Assert.Equal("reprisal", fifth.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void EmergencyAllyTbnBreaksMpReserveOnlyWhenEnabledAndCritical()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var dyingAlly = PartyAlly(2, 20, 25, 5f);
            var dyingAllyEntity = Entity(20, CombatEntityCategory.PartyMember, new Vector3(5f, 0, 0), 25).Snapshot;

            var baseFrame = BuildFrame(catalog, hp: 100, mp: 3_500, inCombat: true, enemies: [enemy, dyingAllyEntity]) with
            {
                AutoMitigationEnabled = true,
                CurrentTarget = new(Enemy),
                Party = new[] { dyingAlly },
                JobGauge = DrkGauge(darksideMs: 30_000),
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == TheBlackestNightId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)0, (byte)1, 60_000L, false))
            };

            // 默认关闭：MP < 6000 时保留蓝低保，不对队友交至黑之夜。
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(baseFrame, ogcdKey, 1).Outcome);

            // 开启紧急破低保开关后：HP <= 30% 且 MP >= 3000 时优先为队友套至黑之夜。
            Assert.True(loaded.Ui.SetSetting("emergency-ally-tbn", SettingValue.FromBool(true)));
            loaded.Ui.PublishFrame();
            rotation.SettingsValues = loaded.Ui.ContractSettings;

            var rescued = rotation.Resolve(baseFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, rescued.Outcome);
            Assert.Equal("the-blackest-night", rescued.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(20), rescued.Intent.Target);

            // 队友 HP > 30%（40%）时不再打破 6000 MP 低保。
            var moderateAllyFrame = baseFrame with
            {
                Party = new[] { PartyAlly(2, 20, 40, 5f) }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(moderateAllyFrame, ogcdKey, 1).Outcome);

            // MP < 3000 时不可释放。
            var lowMpFrame = baseFrame with
            {
                Player = baseFrame.Player with { CurrentMp = 2_500 }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(lowMpFrame, ogcdKey, 1).Outcome);

            // 队友已被无敌或黑盾覆盖时不重复释放。
            var coveredByTbn = baseFrame with
            {
                Statuses = new[] { new StatusSnapshot(20, TheBlackestNightStatus, 1, 5_000, 1) }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(coveredByTbn, ogcdKey, 1).Outcome);

            var coveredByInvuln = baseFrame with
            {
                Statuses = new[] { new StatusSnapshot(20, DrkFacts.LivingDeadStatus, 20, 5_000, 1) }
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(coveredByInvuln, ogcdKey, 1).Outcome);

            // 自身濒危（HP = 35%）时自保优先于队友救援。
            var criticalSelf = baseFrame with
            {
                Player = baseFrame.Player with { CurrentHp = 35 }
            };
            var selfFirst = rotation.Resolve(criticalSelf, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, selfFirst.Outcome);
            Assert.Equal("the-blackest-night", selfFirst.Intent.ActionKey.Value);
            Assert.Equal(ActionTarget.ForObjectId(1), selfFirst.Intent.Target);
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
                CurrentTarget = new(Enemy),
                JobGauge = DrkGauge(hasDarkArts: true, darksideMs: 30_000)
            };

            var gcdSpy = new ReachabilityFrame(baseFrame, (action, targetId) =>
            {
                if (targetId != Enemy)
                    return null;
                return action.Value == "unmend" ? true : false;
            });

            var gcd = rotation.Resolve(gcdSpy, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
            Assert.Equal("unmend", gcd.Intent.ActionKey.Value);

            // oGCD 窗口中近战暗影锋不可达时应降级为直线暗影波动，而非死磕暗影锋或精雕怒斩。
            var ogcdSpy = new ReachabilityFrame(baseFrame with
            {
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 16467 or 16466 or 3643
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            }, (action, _) => action.Value switch
            {
                "edge-of-darkness" or "carve-and-spit" or "hard-slash" => false,
                "flood-of-darkness" => true,
                _ => null
            });

            var ogcd = rotation.Resolve(ogcdSpy, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, ogcd.Outcome);
            Assert.Equal("flood-of-darkness", ogcd.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void ComboAndDeliriumRespectBloodAndMpMechanics()
    {
        var pack = JobCatalog.For(JobId.DarkKnight)!;
        var world = World();
        Use(world, HardSlashId);
        Use(world, SyphonStrikeId);
        Use(world, SouleaterId);
        Assert.Equal(20, Blood(world));

        Use(world, EdgeOfShadowId);
        Assert.True(DarksideMs(world) > 0);

        Use(world, DeliriumId, self: true);
        Use(world, ScarletDeliriumId);
        Use(world, ComeuppanceId);
        Use(world, TorcleaverId);
        Assert.Equal(50, Blood(world));
        Assert.Equal(DarkKnightDeliriumStep.ScarletDelirium, DeliriumStep(world));
    }

    [Fact]
    public void WorldModelsDarksideDamageAndDotSnapshotStalwartSoulComboMpAndStrengthPotion()
    {
        var pack = JobCatalog.For(JobId.DarkKnight)!;
        var world = World();
        world.SetHitRates(new SimulatedHitRates(0, 1.5, 0, 1.25));
        var player = world.Player.ObjectId;

        // 1. 暗黑（+10%）经 DamageModifiers 结算：直伤原始 Potency 不虚高，且腐秽大地 DoT 快照享 +10%。
        Use(world, EdgeOfShadowId);
        Assert.True(DarksideMs(world) > 0);
        var ratedBeforeHit = world.TotalRatedPotency;
        Use(world, HardSlashId);
        Assert.Equal(300f * 1.10f, world.TotalRatedPotency - ratedBeforeHit, precision: 2);
        Assert.Contains(world.DamageLog, hit => hit.SourceId == HardSlashId && Math.Abs(hit.Potency - 300f) < 0.01f);

        var dotBefore = world.WeightedDotPotency;
        Use(world, SaltedEarthId, self: true);
        world.Advance(1_000);
        Assert.Equal(50f * 1.10f, world.WeightedDotPotency - dotBefore, precision: 2);
        world.Advance(16_000);

        // 2. 只有释放接刚魂连击才恢复 600 MP，裸打刚魂不回蓝。
        world.SetPassiveMpRegen(false);
        world.SetPlayer(world.Player with { CurrentMp = 5_000 });
        Use(world, StalwartSoulId, self: true);
        Assert.Equal(5_000u, world.Player.CurrentMp);
        Use(world, UnleashId, self: true);
        Use(world, StalwartSoulId, self: true);
        Assert.Equal(5_600u, world.Player.CurrentMp);

        // 3. 刚力宝药（49234）施加 30s 强化药（49）并与暗黑乘算 1.10x * 1.10x。
        Use(world, EdgeOfShadowId);
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.StrengthPotionItemId, potion.ActionId);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        Assert.True(world.TryUseAction(potion.ActionId, MemActionKind.Potion,
            ResolvedActionTarget.ForObjectId(player)).Succeeded, world.LastFailureReason);
        world.Advance(1_600);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)player, out var medicatedMs));
        Assert.InRange(medicatedMs, 28_000, 30_000);

        var ratedUnderPotion = world.TotalRatedPotency;
        Use(world, HardSlashId);
        Assert.Equal(300f * 1.10f * 1.10f, world.TotalRatedPotency - ratedUnderPotion, precision: 2);
    }

    [Theory]
    [InlineData(true, true, 120_000, true)]
    [InlineData(true, true, 300_000, false)]
    [InlineData(false, true, 120_000, false)]
    [InlineData(true, false, 120_000, false)]
    public void PotionRequiresAnOptInConfiguredItemAndEvenMinuteBurst(bool enabled, bool configured, long elapsed, bool expected)
    {
        var pack = JobCatalog.For(JobId.DarkKnight)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        var world = World();
        world.SetEncounter(world.Encounter with { CombatElapsedMs = elapsed });
        if (configured)
        {
            world.Declare(potion);
            world.SetPotionItemId(potion.ActionId);
        }

        if (enabled && configured && !expected)
            world.PutOnRecast(LivingShadowId, 60_000);

        var attempts = Run(world, 8_000, ("potion", enabled));
        if (expected)
        {
            var used = Assert.Single(attempts, a => a.ActionKind == ActionKind.Potion);
            Assert.Equal(potion.ActionId, used.ActualId);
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
                JobGauge = DrkGauge(blood: 0, darksideMs: 30_000),
                Statuses = new[] { new StatusSnapshot(1, Delirium3836Status, 1, 15_000, 3) },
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
                    new StatusSnapshot(1, Delirium3836Status, 1, 15_000, 3),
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
    public void FastGcdOpenerHoldsLivingShadowAndDisesteemLeadsDeliriumInRaidBurst()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var bard = new PartyMemberSnapshot(2, 1002, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = JobRole.RangedDps,
                PositionYalms = new Vector3(2, 0, 0),
                IsTargetable = true
            };

            // 1. 快技速（2.25s GCD）开场 1.0s 时，掠影示现与血乱仍应等待 5s 起手团辅窗，不可提前倾泻。
            var fastOpenerFrame = BuildFrame(catalog, hp: 100, mp: 7_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                Party = new[] { bard },
                JobGauge = DrkGauge(blood: 0, hasDarkArts: false, darksideMs: 28_000),
                Encounter = default(EncounterSnapshot) with { InCombat = true, CombatElapsedMs = 1_000, IsDutyStarted = true, IsHighEndDuty = true },
                ExecutionWindow = default(ExecutionWindow) with { GcdDurationMs = 2_250, CanSubmitGcd = false, OgcdQueueOpen = true, CanSubmitOgcd = true },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is LivingShadowId or BloodWeaponId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(fastOpenerFrame, ogcdKey, 1).Outcome);

            // 2. 团辅窗口内血乱层数时间充裕时，高威力蔑视（1000p/2T 1750p）优先于血红乱（620p）。
            var burstGcdFrame = BuildFrame(catalog, hp: 100, mp: 7_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                JobGauge = DrkGauge(blood: 20, hasDarkArts: false, darksideMs: 28_000),
                Statuses = new[]
                {
                    new StatusSnapshot(1, 786, 1002, 15_000, 1),
                    new StatusSnapshot(1, ScornStatus, 1, 25_000, 1),
                    new StatusSnapshot(1, Delirium3836Status, 1, 15_000, 3)
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is DisesteemId or ScarletDeliriumId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };
            var gcdResult = rotation.Resolve(burstGcdFrame, gcdKey, 2);
            Assert.Equal(ResolverOutcome.Execute, gcdResult.Outcome);
            Assert.Equal("disesteem", gcdResult.Intent.ActionKey.Value);
            return true;
        });
    }

    [Fact]
    public void PendingTransitionAndAllySelfDebounceGuardsPreventPrematureFollowUps()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var gcdKey = rotation.ResolverRegistrations.Last(r => r.Lane == ResolverLane.Gcd).Key;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;

            // 1. AllyEmergency 排除自身 ObjectId，并对同一队友施加 TBN/献奉按目标防抖。
            var selfInParty = new PartyMemberSnapshot(1, 1, JobId.DarkKnight, 100, 30, 100, 10_000, 10_000, false)
            {
                Role = JobRole.Tank,
                PositionYalms = Vector3.Zero,
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true
            };
            var lowAlly = PartyAlly(2, 20, 40, 5);
            var secondAlly = PartyAlly(3, 21, 45, 5);
            var allyFrame = BuildFrame(catalog, hp: 80, mp: 10_000, inCombat: true) with
            {
                AutoMitigationEnabled = true,
                Party = new[] { selfInParty },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is TheBlackestNightId or OblationId
                        ? ((byte)1, (byte)2, 0L, true)
                        : ((byte)1, (byte)1, 0L, false))
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(allyFrame, ogcdKey, 1).Outcome);

            var recentTbnOnAlly = default(ExecutionHistoryEntry) with
            {
                Sequence = 1,
                ActorObjectId = 1,
                TargetObjectId = lowAlly.ObjectId,
                ActionKey = DrkActions.TheBlackestNight.Key,
                ActualId = TheBlackestNightId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var oblationOnlyStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId == OblationId
                    ? ((byte)1, (byte)2, 0L, true)
                    : ((byte)1, (byte)1, 15_000L, false));
            var blockedSameAlly = allyFrame with
            {
                Party = new[] { selfInParty, lowAlly },
                ActionStates = oblationOnlyStates,
                ExecutionHistory = new ExecutionHistory(new[] { recentTbnOnAlly })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(blockedSameAlly, ogcdKey, 1).Outcome);

            var allowedOtherAlly = blockedSameAlly with { Party = new[] { selfInParty, lowAlly, secondAlly } };
            var otherAllyResult = rotation.Resolve(allowedOtherAlly, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, otherAllyResult.Outcome);
            Assert.Equal(DrkActions.Oblation.Key, otherAllyResult.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(secondAlly.ObjectId), otherAllyResult.Intent.Target);

            // 2. Personal 中行尸走肉与自身献奉防抖，避免状态落地前重交或双连献奉。
            var recentLivingDead = default(ExecutionHistoryEntry) with
            {
                Sequence = 2,
                ActorObjectId = 1,
                TargetObjectId = 1,
                ActionKey = DrkActions.LivingDead.Key,
                ActualId = LivingDeadId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var criticalSelf = BuildFrame(catalog, hp: 10, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AutoMitigationEnabled = true,
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is LivingDeadId or RampartId or 3636
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false)),
                ExecutionHistory = new ExecutionHistory(new[] { recentLivingDead })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(criticalSelf, ogcdKey, 1).Outcome);

            var recentSelfOblation = default(ExecutionHistoryEntry) with
            {
                Sequence = 3,
                ActorObjectId = 1,
                TargetObjectId = 1,
                ActionKey = DrkActions.Oblation.Key,
                ActualId = OblationId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var midSelf = BuildFrame(catalog, hp: 50, mp: 10_000, inCombat: true) with
            {
                AutoMitigationEnabled = true,
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == OblationId
                        ? ((byte)1, (byte)2, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false)),
                ExecutionHistory = new ExecutionHistory(new[] { recentSelfOblation })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(midSelf, ogcdKey, 1).Outcome);

            // 3. Delirium/BloodWeapon 状态未落地前阻止普通血溅与基础连击，状态落地后立即放行猩红旋风。
            var recentDelirium = default(ExecutionHistoryEntry) with
            {
                Sequence = 4,
                ActorObjectId = 1,
                TargetObjectId = 1,
                ActionKey = DrkActions.BloodWeapon.Key,
                ActualId = DeliriumId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var pendingDeliriumGcd = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                JobGauge = DrkGauge(blood: 60, darksideMs: 30_000),
                ExecutionHistory = new ExecutionHistory(new[] { recentDelirium })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(pendingDeliriumGcd, gcdKey, 1).Outcome);

            var landedDeliriumGcd = pendingDeliriumGcd with
            {
                Statuses = new[] { new StatusSnapshot(1, Delirium3836Status, 1, 15_000, 3) }
            };
            var scarlet = rotation.Resolve(landedDeliriumGcd, gcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, scarlet.Outcome);
            Assert.Equal(DrkActions.ScarletDelirium.Key, scarlet.Intent.ActionKey);

            // 4. 初始暗黑提交后若 DarksideMs 仍为 0，1500ms 宽限内暂缓爆发/输出能力技，暗黑落地后立刻施放掠影示现。
            var recentEdge = default(ExecutionHistoryEntry) with
            {
                Sequence = 5,
                ActorObjectId = 1,
                TargetObjectId = Enemy,
                ActionKey = DrkActions.EdgeOfDarkness.Key,
                ActualId = EdgeOfShadowId,
                OccurredAtMs = 500,
                State = ExecutionHistoryState.Submitted
            };
            var pendingDarksideOgcd = BuildFrame(catalog, hp: 100, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                JobGauge = DrkGauge(blood: 0, darksideMs: 0),
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is 16466 or 16467
                        ? ((byte)1, (byte)1, 1_000L, false)
                        : ((byte)1, (byte)1, 0L, true)),
                ExecutionHistory = new ExecutionHistory(new[] { recentEdge })
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(pendingDarksideOgcd, ogcdKey, 1).Outcome);

            var landedDarksideOgcd = pendingDarksideOgcd with
            {
                JobGauge = DrkGauge(blood: 0, darksideMs: 30_000)
            };
            var livingShadow = rotation.Resolve(landedDarksideOgcd, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, livingShadow.Outcome);
            Assert.Equal(DrkActions.LivingShadow.Key, livingShadow.Intent.ActionKey);
            return true;
        });
    }

    [Fact]
    public void AllyTankBusterMitigationDebouncesPendingOblationOnSameTarget()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var lowAlly = PartyAlly(2, 20, 40, 5f);
            var secondAlly = PartyAlly(3, 21, 45, 5f);
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;

            var oblationOnlyStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId == OblationId
                    ? ((byte)1, (byte)2, 0L, true)
                    : ((byte)1, (byte)1, 15_000L, false));
            var baseFrame = BuildFrame(catalog, hp: 90, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AutoMitigationEnabled = true,
                Party = new[] { lowAlly, secondAlly },
                ActionStates = oblationOnlyStates
            };

            var busterOnLowAlly = new MitigationRequest(Enemy, 1_000, 4_000) { TargetObjectId = lowAlly.ObjectId };
            var first = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(baseFrame, busterOnLowAlly, 1));
            Assert.Equal(DrkActions.Oblation.Key, first.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(lowAlly.ObjectId), first.Target);

            // 献奉处于在途 Submitted 防抖期内时，不得对同一队友连交第二层；但对另一名队友仍可正常施放。
            var pendingOblation = default(ExecutionHistoryEntry) with
            {
                Sequence = 1,
                ActorObjectId = 1,
                TargetObjectId = lowAlly.ObjectId,
                ActionKey = DrkActions.Oblation.Key,
                ActualId = OblationId,
                OccurredAtMs = 800,
                State = ExecutionHistoryState.Submitted
            };
            var pendingFrame = baseFrame with
            {
                ExecutionHistory = new ExecutionHistory(new[] { pendingOblation })
            };
            Assert.Null(rotation.ResolveTankBusterMitigation(pendingFrame, busterOnLowAlly, 1));

            var busterOnSecondAlly = new MitigationRequest(Enemy, 1_000, 4_000) { TargetObjectId = secondAlly.ObjectId };
            var second = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(pendingFrame, busterOnSecondAlly, 1));
            Assert.Equal(DrkActions.Oblation.Key, second.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(secondAlly.ObjectId), second.Target);

            // 若上次献奉已被拒绝，则允许立即对同一队友重试。
            var rejectedOblation = pendingOblation with
            {
                Sequence = 2,
                OccurredAtMs = 900,
                State = ExecutionHistoryState.Rejected
            };
            var retryFrame = baseFrame with
            {
                ExecutionHistory = new ExecutionHistory(new[] { pendingOblation, rejectedOblation })
            };
            var retry = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(retryFrame, busterOnLowAlly, 1));
            Assert.Equal(DrkActions.Oblation.Key, retry.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(lowAlly.ObjectId), retry.Target);
            return true;
        });
    }

    [Fact]
    public void AllyTankBusterMitigationDebouncesPendingTheBlackestNightOnSameTarget()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var lowAlly = PartyAlly(2, 20, 40, 5f);
            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var states = BuildActionStates(catalog, entry =>
                entry.CanonicalId is TheBlackestNightId or OblationId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 15_000L, false));
            var baseFrame = BuildFrame(catalog, hp: 90, mp: 10_000, inCombat: true, enemies: [enemy]) with
            {
                AutoMitigationEnabled = true,
                Party = new[] { lowAlly },
                ActionStates = states
            };
            var request = new MitigationRequest(Enemy, 1_000, 4_000) { TargetObjectId = lowAlly.ObjectId };
            var first = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(baseFrame, request, 1));
            Assert.Equal(DrkActions.TheBlackestNight.Key, first.ActionKey);

            foreach (var state in new[] { ExecutionHistoryState.Submitted, ExecutionHistoryState.Confirmed })
            {
                var pending = default(ExecutionHistoryEntry) with
                {
                    Sequence = 1,
                    ActorObjectId = 1,
                    TargetObjectId = lowAlly.ObjectId,
                    ActionKey = DrkActions.TheBlackestNight.Key,
                    ActualId = TheBlackestNightId,
                    OccurredAtMs = 1_000,
                    State = state
                };
                var pendingFrame = baseFrame with
                {
                    ExecutionHistory = new ExecutionHistory(new[] { pending })
                };
                // 至黑之夜在途时不能回退到献奉，避免同一目标被叠加两层减伤。
                Assert.Null(rotation.ResolveTankBusterMitigation(pendingFrame, request, 1));
            }

            var rejected = default(ExecutionHistoryEntry) with
            {
                Sequence = 2,
                ActorObjectId = 1,
                TargetObjectId = lowAlly.ObjectId,
                ActionKey = DrkActions.TheBlackestNight.Key,
                ActualId = TheBlackestNightId,
                OccurredAtMs = 1_000,
                State = ExecutionHistoryState.Rejected
            };
            var retryFrame = baseFrame with
            {
                ExecutionHistory = new ExecutionHistory(new[] { rejected })
            };
            var retry = Assert.IsType<MitigationAction>(rotation.ResolveTankBusterMitigation(retryFrame, request, 1));
            Assert.Equal(DrkActions.TheBlackestNight.Key, retry.ActionKey);
            return true;
        });
    }

    [Fact]
    public void PotionWeavesAheadOfLivingShadowAndOnBurstOpeningInEvenMinuteWindow()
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
            var bard = new PartyMemberSnapshot(2, 20, JobId.Bard, 100, 100, 100, 10_000, 10_000, false)
            {
                Role = JobRole.RangedDps,
                PositionYalms = new Vector3(5f, 0, 0),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true
            };

            var openerFrame = BuildFrame(catalog, hp: 100, mp: 6_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                Party = new[] { bard },
                Encounter = default(EncounterSnapshot) with
                {
                    InCombat = true,
                    CombatElapsedMs = 1_500,
                    IsDutyStarted = true,
                    IsHighEndDuty = true
                },
                ExecutionWindow = default(ExecutionWindow) with
                {
                    GcdDurationMs = 2_500,
                    GcdRemainingMs = 1_600,
                    OgcdQueueOpen = true,
                    CanSubmitOgcd = true
                },
                JobGauge = DrkGauge(blood: 0, darksideMs: 30_000),
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.Kind == ActionKind.Potion || entry.CanonicalId is LivingShadowId or BloodWeaponId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };

            var result = rotation.Resolve(openerFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(ActionKind.Potion, result.Intent.Kind);
            return true;
        });
    }

    [Fact]
    public void BurstWeaveOrderPrioritizesSaltedEarthAndCarveBeforeSecondShadowbringerAndAvoidsEightyBloodDeliriumDrift()
    {
        InRotation(World(), (_, loaded) =>
        {
            var rotation = loaded.Rotation;
            var catalog = rotation.ActionCatalog;
            var ogcdKey = rotation.ResolverRegistrations.First(r => r.Lane == ResolverLane.Ogcd).Key;

            var enemy = Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000).Snapshot;
            var raidBuff = new[] { new StatusSnapshot(1, 141, 20, 15_000, 1) };
            var baseFrame = BuildFrame(catalog, hp: 100, mp: 6_000, inCombat: true, enemies: [enemy]) with
            {
                CurrentTarget = new(Enemy),
                Statuses = raidBuff,
                Encounter = default(EncounterSnapshot) with
                {
                    InCombat = true,
                    CombatElapsedMs = 126_000,
                    IsDutyStarted = true,
                    IsHighEndDuty = true
                }
            };

            // 1. 80 暗血时血乱直接就绪施放避免 60s CD 漂移；90 暗血时仍保留给血溅防大幅溢出。
            var deliriumOnlyStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId == BloodWeaponId
                    ? ((byte)1, (byte)1, 0L, true)
                    : ((byte)1, (byte)1, 30_000L, false));

            var eightyBlood = baseFrame with
            {
                JobGauge = DrkGauge(blood: 80, darksideMs: 30_000),
                ActionStates = deliriumOnlyStates
            };
            var deliriumAt80 = rotation.Resolve(eightyBlood, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, deliriumAt80.Outcome);
            Assert.Equal(DrkActions.BloodWeapon.Key, deliriumAt80.Intent.ActionKey);

            var ninetyBlood = baseFrame with
            {
                JobGauge = DrkGauge(blood: 90, darksideMs: 30_000),
                ActionStates = deliriumOnlyStates
            };
            Assert.Equal(ResolverOutcome.NoDecision, rotation.Resolve(ninetyBlood, ogcdKey, 1).Outcome);

            // 2. 暗影使者仅 1 层时，优先织入腐秽大地与精雕怒斩，再消耗第 2 层暗影使者与腐秽黑暗。
            var burstStates = BuildActionStates(catalog, entry =>
                entry.CanonicalId == ShadowbringerId
                    ? ((byte)1, (byte)2, 30_000L, true)
                    : entry.CanonicalId is SaltedEarthId or CarveAndSpitId or SaltAndDarknessId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false));

            var saltedFirst = rotation.Resolve(baseFrame with
            {
                JobGauge = DrkGauge(blood: 0, darksideMs: 30_000),
                ActionStates = burstStates
            }, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, saltedFirst.Outcome);
            Assert.Equal(DrkActions.SaltedEarth.Key, saltedFirst.Intent.ActionKey);

            var afterSalted = baseFrame with
            {
                JobGauge = DrkGauge(blood: 0, darksideMs: 30_000),
                Statuses = new[]
                {
                    new StatusSnapshot(1, 141, 20, 15_000, 1),
                    new StatusSnapshot(1, DrkFacts.SaltedEarthStatus, 1, 12_000, 1)
                },
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId == ShadowbringerId
                        ? ((byte)1, (byte)2, 30_000L, true)
                        : entry.CanonicalId is CarveAndSpitId or SaltAndDarknessId
                            ? ((byte)1, (byte)1, 0L, true)
                            : ((byte)1, (byte)1, 30_000L, false))
            };
            var carveBeforeSecondSb = rotation.Resolve(afterSalted, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, carveBeforeSecondSb.Outcome);
            Assert.Equal(DrkActions.CarveAndSpit.Key, carveBeforeSecondSb.Intent.ActionKey);

            // 3. 吸血深渊按目标周围 5 码计数：目标处聚怪 3 只且自身 5 码外时仍选中吸血深渊。
            var farCenter = new Vector3(8f, 0, 0);
            EntitySnapshot[] targetCluster =
            [
                Entity(Enemy, CombatEntityCategory.Hostile, farCenter, 100_000).Snapshot,
                Entity(Enemy + 1, CombatEntityCategory.Hostile, farCenter + new Vector3(1f, 0, 0), 100_000).Snapshot,
                Entity(Enemy + 2, CombatEntityCategory.Hostile, farCenter + new Vector3(0, 0, 1f), 100_000).Snapshot
            ];
            var clusterFrame = BuildFrame(catalog, hp: 100, mp: 6_000, inCombat: true, enemies: targetCluster) with
            {
                CurrentTarget = new(Enemy),
                Statuses = raidBuff,
                JobGauge = DrkGauge(blood: 0, darksideMs: 30_000),
                ActionStates = BuildActionStates(catalog, entry =>
                    entry.CanonicalId is AbyssalDrainId or CarveAndSpitId
                        ? ((byte)1, (byte)1, 0L, true)
                        : ((byte)1, (byte)1, 30_000L, false))
            };
            var drain = rotation.Resolve(clusterFrame, ogcdKey, 1);
            Assert.Equal(ResolverOutcome.Execute, drain.Outcome);
            Assert.Equal(DrkActions.AbyssalDrain.Key, drain.Intent.ActionKey);
            return true;
        });
    }

    private static byte Blood(SimulatedCombatWorld world)
    {
        Assert.True(world.TryReadGauge(out var gauge));
        return Assert.IsType<DarkKnightGauge>(gauge.DarkKnight).Blood;
    }

    private static long DarksideMs(SimulatedCombatWorld world)
    {
        Assert.True(world.TryReadGauge(out var gauge));
        return Assert.IsType<DarkKnightGauge>(gauge.DarkKnight).DarksideRemainingMs;
    }

    private static DarkKnightDeliriumStep DeliriumStep(SimulatedCombatWorld world)
    {
        Assert.True(world.TryReadGauge(out var gauge));
        return Assert.IsType<DarkKnightGauge>(gauge.DarkKnight).DeliriumStep;
    }

    private static void Use(SimulatedCombatWorld world, uint actionId, bool self = false)
    {
        var target = ResolvedActionTarget.ForObjectId(self ? world.Player.ObjectId : Enemy);
        Assert.True(world.TryUseAction(actionId, MemActionKind.Action, target).Succeeded, world.LastFailureReason);
        world.Advance(2500);
    }

    private static PartyMemberSnapshot PartyAlly(byte slot, ulong id, uint hp, float distance) =>
        new(slot, id, JobId.WhiteMage, 100, hp, 100, 10_000, 10_000, hp == 0)
        {
            Role = JobRole.Healer, PositionYalms = new Vector3(distance, 0, 0), HitboxRadiusYalms = 0.5f, IsTargetable = true
        };

    private static SimulatedCombatWorld World(byte level = 100, int enemies = 1, float distance = 2.5f, uint hp = 100)
    {
        var pack = JobCatalog.For(JobId.DarkKnight)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.DarkKnight, Level = 100, Role = JobRole.Tank, CurrentHp = hp });
        world.SetEncounter(world.Encounter with { IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        world.DeclareDamageModifiers(pack.World.DamageModifiers.ToArray());
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        var hostiles = Enumerable.Range(0, enemies).Select(index =>
            Entity(Enemy + (ulong)index, CombatEntityCategory.Hostile, new Vector3(distance, 0, index - 1), 100_000));
        world.SetEntities([Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, hp), .. hostiles]);
        return world;
    }

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, false, true, hp, Math.Max(100, hp),
            10_000, 10_000, null, IsDummy: id == Enemy), $"Actor {id}");

    private static SimulatedCombatWorld AutoPullWorld(byte level = 100, float distance = 12f)
    {
        var world = World(level);
        world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, IsDutyStarted = true, IsDungeon = true });
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            IdlePullTarget(distance)
        ]);
        world.SetEnemyList([]);
        world.SetStatuses([new(world.Player.ObjectId, GritStatus, world.Player.ObjectId, 30_000, 1)]);
        return world;
    }

    private static SimEntity IdlePullTarget(float distance) => Trash(Enemy, distance);

    private static SimEntity Trash(ulong id, float distance, ulong? victim = null, bool boss = false)
    {
        var enemy = Entity(id, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 100_000);
        return enemy with
        {
            Snapshot = enemy.Snapshot with { IsBoss = boss, IsDummy = false, InCombat = victim.HasValue, CurrentTargetObjectId = victim }
        };
    }

    private static ActionAttempt[] Run(SimulatedCombatWorld world, int duration, params (string Key, bool Enabled)[] toggles) =>
        RunWithFrames(world, duration, null, toggles);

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
        }, timeline: timeline);

    private static T InRotation<T>(SimulatedCombatWorld world, Func<MockDalamudHost, LoadedRotation, T> run,
        ICombatHotkeyInput? hotkeyInput = null, TimelineSchedule? timeline = null)
    {
        using var directory = new TemporaryDirectory();
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(hotkeyInput ?? new HeadlessHotkeyInput());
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
            InstallDarkKnightPackageInto(manager.AcrRootDirectory);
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

    private static JobGaugePayload DrkGauge(byte blood = 0, bool hasDarkArts = false, long darksideMs = 0) =>
        new(JobGaugeKind.DarkKnight, 1, null)
        {
            DarkKnight = new(blood, hasDarkArts, darksideMs, 0, DarkKnightDeliriumStep.ScarletDelirium)
        };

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
            1, JobId.DarkKnight, 100, Vector3.Zero, 0f, hp, 100, mp, 10_000,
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
                16466 => FloodOfShadowId,
                16467 => EdgeOfShadowId,
                3625 => DeliriumId,
                3636 => ShadowedVigilId,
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
    }

    private static EnemyListEntry Enmity(ulong id, int enmity) => new(id, enmity) { HasTopEnmity = enmity == 100 };

    /// <summary>测试用静态时间轴替身。</summary>
    private sealed class StaticTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }

    /// <summary>离线环境仅接收测试给出的按键。</summary>
    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        private static readonly HashSet<int> ShirkKeys = [VirtualKeys.VK_T];

        public bool ShirkPressed { get; set; }

        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, ShirkPressed ? ShirkKeys : NoKeys,
                Control: ShirkPressed, Shift: false, Alt: ShirkPressed);
    }
}
