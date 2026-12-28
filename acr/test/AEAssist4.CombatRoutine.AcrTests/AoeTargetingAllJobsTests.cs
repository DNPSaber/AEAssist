using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Astrologian;
using AEAssist4.Jobs.Bard;
using AEAssist4.Jobs.Beastmaster;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Jobs.DarkKnight;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Pictomancer;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Scholar;
using AEAssist4.Jobs.Viper;
using AEAssist4.Jobs.Warrior;
using AEAssist4.Jobs.WhiteMage;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>覆盖全仓 23 个生产 ACR 的智能最优 AoE 目标回调契约与核心选优/安全红线回归测试。</summary>
public sealed class AoeTargetingAllJobsTests
{
    private const ulong PlayerId = 1;
    private const ulong PrimaryId = 10;
    private const ulong ClusterA = 20;
    private const ulong ClusterB = 21;
    private const ulong ClusterC = 22;

    private static readonly string[] AllAcrFolders =
    [
        "AstrologianAI",
        "BardAI",
        "BeastmasterAI",
        "BlackMageAI",
        "BlueMageAI",
        "DancerAI",
        "DarkKnightAI",
        "DragoonAI",
        "GunbreakerAI",
        "MachinistAI",
        "MonkAI",
        "NinjaAI",
        "PaladinAI",
        "PictomancerAI",
        "ReaperAI",
        "RedMageAI",
        "SageAI",
        "SamuraiAI",
        "ScholarAI",
        "SummonerAI",
        "ViperAI",
        "WarriorAI",
        "WhiteMageAI",
    ];

    private static (Assembly Assembly, FrozenRotation Rotation) LoadRotation(string folder)
    {
        var assemblyPath = Path.Combine(
            RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder, folder + ".dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        return (assembly, package.CreateRotation(info.RotationId).Freeze());
    }

    [Fact]
    public void All23ProductionAcrsRegisterAoeTargetingCallback()
    {
        Assert.Equal(23, AllAcrFolders.Length);
        foreach (var folder in AllAcrFolders)
        {
            var (_, rotation) = LoadRotation(folder);
            Assert.True(rotation.AoeTargeting is not null, $"{folder} must register .AoeTargeting(...)");
        }
    }

    [Fact]
    public void BlackMagePrefersUndottedClusterForHighThunderII()
    {
        var primary = Enemy(PrimaryId, new(0, 0, 10));
        var primaryNeighbor = Enemy(11, new(0, 0, 12));
        var clusterA = Enemy(ClusterA, new(15, 0, 10));
        var clusterB = Enemy(ClusterB, new(15, 0, 12));
        var enemies = new[] { primary, primaryNeighbor, clusterA, clusterB };
        var frame = BuildFrame(
            JobId.BlackMage,
            level: 100,
            playerPos: Vector3.Zero,
            currentTargetId: PrimaryId,
            enemies: enemies,
            actions:
            [
                Ready(BlackMageActions.HighThunderII, BlackMageActions.HighThunderII.CanonicalId),
                Ready(BlackMageActions.HighFireII, BlackMageActions.HighFireII.CanonicalId),
            ],
            statuses:
            [
                SelfStatus(BlackMageJobFacts.ThunderheadStatus, 20_000),
                EnemyStatus(PrimaryId, BlackMageJobFacts.HighThunderIIStatus, 22_000),
                EnemyStatus(11, BlackMageJobFacts.HighThunderIIStatus, 22_000),
            ],
            gauge: new JobGaugePayload(JobGaugeKind.BlackMage, 1, null)
            {
                BlackMage = new BlackMageGauge(0, 0, 3, 0, 0, 15_000, false, false, true, true)
            });

        var (_, rotation) = LoadRotation("BlackMageAI");
        var decision = rotation.AoeTargeting!(frame, new ResolverContext(1, default), Targets(enemies, PrimaryId));
        Assert.True(decision.IsValid);
        Assert.Equal(BlackMageActions.HighThunderII.Key, decision.ActionKey);
        Assert.True(decision.ObjectId is ClusterA or ClusterB);
    }

    [Fact]
    public void WarriorRendDoesNotRecommendTargetBeyond5YalmCombatReach()
    {
        var near = Enemy(PrimaryId, new(0, 0, 3));
        var farA = Enemy(ClusterA, new(0, 0, 12));
        var farB = Enemy(ClusterB, new(0, 0, 13));
        var farC = Enemy(ClusterC, new(0, 0, 14));
        var enemies = new[] { near, farA, farB, farC };
        var frame = BuildFrame(
            JobId.Warrior,
            level: 100,
            playerPos: Vector3.Zero,
            currentTargetId: PrimaryId,
            enemies: enemies,
            actions:
            [
                RollingGcd(WarriorActions.Rend, WarriorActions.Rend.CanonicalId, 500),
                RollingGcd(WarriorActions.Overpower, WarriorActions.Overpower.CanonicalId, 500),
            ],
            statuses: [SelfStatus(WarriorJobFacts.RendReadyStatus, 20_000)],
            gcdRemainingMs: 500,
            canSubmitGcd: false);

        var (_, rotation) = LoadRotation("WarriorAI");
        var decision = rotation.AoeTargeting!(frame, new ResolverContext(1, default), Targets(enemies, PrimaryId));
        Assert.False(decision.IsValid);
    }

    [Fact]
    public void DarkKnightSelectsLineClusterAndSwitchesToFloodOfDarkness()
    {
        var solo = Enemy(PrimaryId, new(3, 0, 0));
        var lineA = Enemy(ClusterA, new(0, 0, 4));
        var lineB = Enemy(ClusterB, new(0, 0, 6));
        var lineC = Enemy(ClusterC, new(0, 0, 8));
        var enemies = new[] { solo, lineA, lineB, lineC };
        var frame = BuildFrame(
            JobId.DarkKnight,
            level: 100,
            playerPos: Vector3.Zero,
            currentTargetId: PrimaryId,
            enemies: enemies,
            playerMp: 6_000,
            actions:
            [
                Ready(DarkKnightActions.EdgeOfDarkness, DarkKnightActions.EdgeOfShadowId),
                Ready(DarkKnightActions.FloodOfDarkness, DarkKnightActions.FloodOfShadowId),
            ],
            gauge: new JobGaugePayload(JobGaugeKind.DarkKnight, 1, null)
            {
                DarkKnight = new DarkKnightGauge(0, false, 0, 0, default)
            },
            gcdRemainingMs: 1_500,
            canSubmitGcd: false,
            canSubmitOgcd: true);

        var (_, rotation) = LoadRotation("DarkKnightAI");
        var decision = rotation.AoeTargeting!(frame, new ResolverContext(1, default), Targets(enemies, PrimaryId));
        Assert.True(decision.IsValid);
        Assert.Equal(DarkKnightActions.FloodOfDarkness.Key, decision.ActionKey);
        Assert.Equal(3, decision.HitCount);
        Assert.True(decision.ObjectId is ClusterA or ClusterB or ClusterC);
    }

    [Fact]
    public void HealerAdviceNeverOverridesEmergencyHealing()
    {
        var primary = Enemy(PrimaryId, new(0, 0, 10));
        var clusterA = Enemy(ClusterA, new(15, 0, 10));
        var clusterB = Enemy(ClusterB, new(15, 0, 12));
        var enemies = new[] { primary, clusterA, clusterB };
        var injuredTank = new PartyMemberSnapshot(2, 2, JobId.Warrior, 100, 15_000, 100_000, 10_000, 10_000, false)
        {
            PositionYalms = new(0, 0, 5),
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
            Role = JobRole.Tank
        };
        var selfMember = new PartyMemberSnapshot(1, PlayerId, JobId.WhiteMage, 100, 80_000, 80_000, 10_000, 10_000, false)
        {
            PositionYalms = Vector3.Zero,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
            Role = JobRole.Healer
        };
        var frame = BuildFrame(
            JobId.WhiteMage,
            level: 100,
            playerPos: Vector3.Zero,
            currentTargetId: PrimaryId,
            enemies: enemies,
            party: [selfMember, injuredTank],
            actions:
            [
                Ready(WhiteMageActions.Misery, WhiteMageActions.Misery.CanonicalId),
                Ready(WhiteMageActions.CureII, WhiteMageActions.CureII.CanonicalId, ActionTargetCompatibility.Friendly),
            ],
            gauge: new JobGaugePayload(JobGaugeKind.WhiteMage, 1, null)
            {
                WhiteMage = new WhiteMageGauge(0, 3, 0)
            },
            advice: new AoeTargetingDecision(ClusterA, WhiteMageActions.Misery.Key, 2480, 2));

        var (_, rotation) = LoadRotation("WhiteMageAI");
        var gcdReg = rotation.Resolvers.Single(r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd");
        var result = rotation.ResolverHandlers[gcdReg.Key](frame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.NotEqual(WhiteMageActions.Misery.Key, result.Intent.ActionKey);
    }

    [Fact]
    public void NinjaDoesNotRetargetDuringActiveMudraWeaveWindow()
    {
        var primary = Enemy(PrimaryId, new(0, 0, 3));
        var clusterA = Enemy(ClusterA, new(10, 0, 10));
        var clusterB = Enemy(ClusterB, new(10, 0, 12));
        var enemies = new[] { primary, clusterA, clusterB };
        var frame = BuildFrame(
            JobId.Ninja,
            level: 100,
            playerPos: Vector3.Zero,
            currentTargetId: PrimaryId,
            enemies: enemies,
            actions:
            [
                Ready(NinjaActions.HellfrogMedium, NinjaActions.HellfrogMedium.CanonicalId),
                Ready(NinjaActions.Ninjutsu, NinjaActions.RaitonId, ActionTargetCompatibility.Any),
            ],
            statuses: [SelfStatus(NinjaJobFacts.MudraStatus, 5_000)],
            gcdRemainingMs: 1_500,
            canSubmitGcd: false,
            canSubmitOgcd: true);

        var (_, rotation) = LoadRotation("NinjaAI");
        var decision = rotation.AoeTargeting!(frame, new ResolverContext(1, default), Targets(enemies, PrimaryId));
        Assert.False(decision.IsValid);
    }

    [Fact]
    public void SamuraiDoesNotRetargetWhileChannelingMeditate()
    {
        var primary = Enemy(PrimaryId, new(0, 0, 3));
        var clusterA = Enemy(ClusterA, new(0, 0, 5));
        var clusterB = Enemy(ClusterB, new(0, 0, 6));
        var enemies = new[] { primary, clusterA, clusterB };
        var frame = BuildFrame(
            JobId.Samurai,
            level: 100,
            playerPos: Vector3.Zero,
            currentTargetId: PrimaryId,
            enemies: enemies,
            actions: [Ready(SamuraiActions.Guren, SamuraiActions.Guren.CanonicalId)],
            statuses: [SelfStatus(ChannelGuard.SamuraiMeditateStatus, 10_000)],
            gauge: new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
            {
                Samurai = new SamuraiGauge(50, 0, SamuraiSen.None, SamuraiKaeshi.None)
            },
            gcdRemainingMs: 1_500,
            canSubmitGcd: false,
            canSubmitOgcd: true);

        var (_, rotation) = LoadRotation("SamuraiAI");
        var decision = rotation.AoeTargeting!(frame, new ResolverContext(1, default), Targets(enemies, PrimaryId));
        Assert.False(decision.IsValid);
    }

    [Fact]
    public void ViperEnforcesDistinctRangesAcrossUncoiledAndLegacyAndGeneration()
    {
        var candidate = Enemy(ClusterA, new(0, 0, 12));
        var frame = BuildFrame(
            JobId.Viper,
            level: 100,
            playerPos: Vector3.Zero,
            currentTargetId: ClusterA,
            enemies: [candidate],
            actions:
            [
                Ready(ViperActions.UncoiledFury, ViperActions.UncoiledFury.CanonicalId),
                Ready(ViperActions.FirstLegacy, ViperActions.FirstLegacy.CanonicalId),
                Ready(ViperActions.FirstGeneration, ViperActions.FirstGeneration.CanonicalId),
            ]);

        var (assembly, _) = LoadRotation("ViperAI");
        var targetingType = assembly.GetType("AEAssist.ACR.ViperAI.ViperTargeting", throwOnError: true)!;
        var canAim = targetingType.GetMethod("CanAim", BindingFlags.Static | BindingFlags.NonPublic)!;

        Assert.True((bool)canAim.Invoke(null, [frame, candidate, ViperActions.UncoiledFury.Key])!);
        Assert.False((bool)canAim.Invoke(null, [frame, candidate, ViperActions.FirstLegacy.Key])!);
        Assert.False((bool)canAim.Invoke(null, [frame, candidate, ViperActions.FirstGeneration.Key])!);
    }

    [Fact]
    public void ScholarTargetsBanefulImpactionPureDotClusterDuringRollingWeave()
    {
        var solo = Enemy(PrimaryId, new(0, 0, 10));
        var clusterA = Enemy(ClusterA, new(15, 0, 10));
        var clusterB = Enemy(ClusterB, new(15, 0, 12));
        var clusterC = Enemy(ClusterC, new(15, 0, 14));
        var enemies = new[] { solo, clusterA, clusterB, clusterC };
        var frame = BuildFrame(
            JobId.Scholar,
            level: 100,
            playerPos: Vector3.Zero,
            currentTargetId: PrimaryId,
            enemies: enemies,
            actions: [Ready(ScholarActions.BanefulImpaction, ScholarActions.BanefulImpaction.CanonicalId)],
            statuses: [SelfStatus(ScholarJobFacts.ImpactImminentStatus, 25_000)],
            gcdRemainingMs: 1_500,
            canSubmitGcd: false,
            canSubmitOgcd: true);

        var (_, rotation) = LoadRotation("ScholarAI");
        var decision = rotation.AoeTargeting!(frame, new ResolverContext(1, default), Targets(enemies, PrimaryId));
        Assert.True(decision.IsValid);
        Assert.Equal(ScholarActions.BanefulImpaction.Key, decision.ActionKey);
        Assert.Equal(3, decision.HitCount);
        Assert.True(decision.ObjectId is ClusterA or ClusterB or ClusterC);
    }

    [Fact]
    public void BardSelectsBestRainOfDeathClusterDuringWeave()
    {
        var solo = Enemy(PrimaryId, new(-12, 0, 10));
        var clusterA = Enemy(ClusterA, new(12, 0, 10));
        var clusterB = Enemy(ClusterB, new(12, 0, 12));
        var clusterC = Enemy(ClusterC, new(12, 0, 14));
        var enemies = new[] { solo, clusterA, clusterB, clusterC };
        var rodKey = new ActionCatalogKey("rain-of-death");
        var frame = BuildFrame(
            JobId.Bard,
            level: 100,
            playerPos: Vector3.Zero,
            currentTargetId: PrimaryId,
            enemies: enemies,
            actions: [ReadyKey(rodKey, BardActionIds.RainOfDeath, ActionTargetCompatibility.Hostile, 25f)],
            gcdRemainingMs: 1_500,
            canSubmitGcd: false,
            canSubmitOgcd: true);

        var (_, rotation) = LoadRotation("BardAI");
        var decision = rotation.AoeTargeting!(frame, new ResolverContext(1, default), Targets(enemies, PrimaryId));
        Assert.True(decision.IsValid);
        Assert.Equal(rodKey, decision.ActionKey);
        Assert.Equal(3, decision.HitCount);
        Assert.True(decision.ObjectId is ClusterA or ClusterB or ClusterC);
    }

    [Fact]
    public void AstrologianGravitySelectsClusterDuringRollingGcd()
    {
        var solo = Enemy(PrimaryId, new(-15, 0, 10));
        var clusterA = Enemy(ClusterA, new(15, 0, 10));
        var clusterB = Enemy(ClusterB, new(15, 0, 12));
        var clusterC = Enemy(ClusterC, new(15, 0, 14));
        var enemies = new[] { solo, clusterA, clusterB, clusterC };
        var frame = BuildFrame(
            JobId.Astrologian,
            level: 100,
            playerPos: Vector3.Zero,
            currentTargetId: PrimaryId,
            enemies: enemies,
            actions: [RollingGcd(AstrologianActions.Gravity, AstrologianActions.GravityIIId, 500)],
            gcdRemainingMs: 500,
            canSubmitGcd: false);

        var (_, rotation) = LoadRotation("AstrologianAI");
        var decision = rotation.AoeTargeting!(frame, new ResolverContext(1, default), Targets(enemies, PrimaryId));
        Assert.True(decision.IsValid);
        Assert.Equal(AstrologianActions.Gravity.Key, decision.ActionKey);
        Assert.Equal(3, decision.HitCount);
    }

    [Theory]
    [InlineData(3_000, false)]
    [InlineData(18_000, true)]
    public void MachinistAoePreviewAndExecutionAgreeOnDowntimeBeforeBioblaster(int downtimeMs, bool useBioblaster)
    {
        var enemies = new[] { Enemy(PrimaryId, new(0, 0, 6)), Enemy(ClusterA, new(1, 0, 6)), Enemy(ClusterB, new(-1, 0, 6)) };
        var frame = BuildFrame(JobId.Machinist, 100, Vector3.Zero, PrimaryId, enemies,
            actions: [Ready(MachinistActions.Bioblaster, MachinistJobFacts.Bioblaster), Ready(MachinistActions.Spread, MachinistJobFacts.Scattergun)],
            gauge: new JobGaugePayload(JobGaugeKind.Machinist, 1, null) { Machinist = new MachinistGauge() }) with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = downtimeMs }
        };
        var (_, rotation) = LoadRotation("MachinistAI");
        var context = new ResolverContext(1, default);
        var expected = useBioblaster ? MachinistActions.Bioblaster.Key : MachinistActions.Spread.Key;

        var decision = rotation.AoeTargeting!(frame, context, Targets(enemies, PrimaryId));
        var gcd = Assert.Single(rotation.Resolvers, r => r.Lane == ResolverLane.Gcd);
        var executed = rotation.ResolverHandlers[gcd.Key](frame, context);
        Assert.Equal(ResolverOutcome.Execute, executed.Outcome);
        Assert.Equal(expected, executed.Intent.ActionKey);
        Assert.True(decision.IsValid);
        Assert.Equal(expected, decision.ActionKey);
    }

    [Theory]
    [InlineData(MachinistJobFacts.Checkmate, 0)]
    [InlineData(MachinistJobFacts.Checkmate, 6_000)]
    [InlineData(MachinistJobFacts.Checkmate, 500)]
    [InlineData(MachinistJobFacts.DoubleCheck, 0)]
    [InlineData(MachinistJobFacts.DoubleCheck, 6_000)]
    [InlineData(MachinistJobFacts.DoubleCheck, 500)]
    public void MachinistFiresChargedShotAtSelectedClusterRegardlessOfWildfire(uint actionId, int wildfireMs)
    {
        var action = actionId == MachinistJobFacts.Checkmate ? MachinistActions.Ricochet : MachinistActions.Gauss;
        var solo = Enemy(PrimaryId, new(-15, 0, 10));
        var clusterA = Enemy(ClusterA, new(15, 0, 10));
        var clusterB = Enemy(ClusterB, new(15, 0, 12));
        var clusterC = Enemy(ClusterC, new(15, 0, 14));
        var enemies = new[] { solo, clusterA, clusterB, clusterC };
        var frame = BuildFrame(
            JobId.Machinist,
            level: 100,
            playerPos: Vector3.Zero,
            currentTargetId: PrimaryId,
            enemies: enemies,
            actions: [Ready(action, actionId)],
            statuses: wildfireMs > 0 ? [EnemyStatus(PrimaryId, MachinistJobFacts.WildfireStatus, wildfireMs)] : [],
            gauge: new JobGaugePayload(JobGaugeKind.Machinist, 1, null)
            {
                Machinist = new MachinistGauge(0, 0, false, false, 0, 0, 0)
            },
            gcdRemainingMs: 1_500,
            canSubmitGcd: false,
            canSubmitOgcd: true);

        var (_, rotation) = LoadRotation("MachinistAI");
        var context = new ResolverContext(1, default);
        var decision = rotation.AoeTargeting!(frame, context, Targets(enemies, PrimaryId));
        Assert.True(decision.IsValid);
        Assert.Equal(action.Key, decision.ActionKey);
        Assert.Equal(3, decision.HitCount);
        Assert.True(decision.ObjectId is ClusterA or ClusterB or ClusterC);

        // 野火挂在落单的当前目标上。执行能力技时仍应采用三目标建议。
        var ogcd = Assert.Single(rotation.Resolvers, r => r.Lane == ResolverLane.Ogcd);
        var result = rotation.ResolverHandlers[ogcd.Key](frame with { AoeTargeting = decision }, context);
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.Equal(action.Key, result.Intent.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(decision.ObjectId), result.Intent.Target);
    }

    [Theory]
    [InlineData(44930u)]
    [InlineData(44931u)]
    [InlineData(44932u)]
    [InlineData(44933u)]
    public void BeastmasterAxePreviewAndExecutionAgreeOnRangeAndShape(uint upgraded)
    {
        var axe = Assert.Single(BeastmasterActions.Catalog.Entries, action => action.AoeReplacementId == upgraded);
        var line = upgraded == BeastmasterActions.GaleAxe.AoeReplacementId;
        var enemies = new[]
        {
            Enemy(PrimaryId, new(-10, 0, -20)),
            Enemy(ClusterA, line ? new(0, 0, 9) : new(0, 0, 22)),
            Enemy(ClusterB, line ? new(0, 0, 1) : new(6, 0, 22))
        };
        var frame = BuildFrame(JobId.Beastmaster, 50, Vector3.Zero, PrimaryId, enemies,
            actions: [Ready(axe, upgraded)],
            gauge: new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null) { Beastmaster = new BeastmasterGauge { TpGauge = 250 } });
        var (_, rotation) = LoadRotation("BeastmasterAI");
        var context = new ResolverContext(1, default);
        var decision = rotation.AoeTargeting!(frame, context, Targets(enemies, PrimaryId));
        Assert.True(decision.IsValid);
        Assert.Equal(axe.Key, decision.ActionKey);
        Assert.Equal(2, decision.HitCount);
        Assert.Equal(2_400d, decision.EstimatedPotency);

        var gcd = Assert.Single(rotation.Resolvers, r => r.Lane == ResolverLane.Gcd);
        var result = rotation.ResolverHandlers[gcd.Key](frame with { AoeTargeting = decision }, context);
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.Equal(ActionTarget.ForObjectId(decision.ObjectId), result.Intent.Target);
    }

    [Theory]
    [InlineData(44930u, 250, false, null, false, false)]
    [InlineData(44931u, 250, true, null, true, false)]
    [InlineData(44930u, 250, true, 0.5f, false, false)]
    [InlineData(44932u, 250, false, 0.5f, true, true)]
    [InlineData(44933u, 249, true, null, false, false)]
    public void BeastmasterUpgradedAxesRequireFullTpAndGuardOnlyDashes(
        uint upgraded, byte tp, bool dashSafe, float? maxDashRange, bool noMovement, bool expected)
    {
        var axe = Assert.Single(BeastmasterActions.Catalog.Entries, action => action.AoeReplacementId == upgraded);
        var frame = BuildFrame(JobId.Beastmaster, 50, Vector3.Zero, PrimaryId, [Enemy(PrimaryId, new(0, 0, 2.5f))],
            actions: [Ready(axe, upgraded)],
            gauge: new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null) { Beastmaster = new BeastmasterGauge { TpGauge = tp } }) with
        {
            DamageDashMaxRangeYalms = maxDashRange,
            WorldHints = new WorldHints
            {
                IsAvailable = true,
                IsDashSafe = dashSafe,
                ImminentSpecialMode = noMovement ? WorldSpecialMode.NoMovement : default
            }
        };
        var (_, rotation) = LoadRotation("BeastmasterAI");
        var gcd = Assert.Single(rotation.Resolvers, r => r.Lane == ResolverLane.Gcd);
        var result = rotation.ResolverHandlers[gcd.Key](frame, new ResolverContext(1, default));
        Assert.Equal(expected, result.Outcome == ResolverOutcome.Execute);
    }

    [Fact]
    public void BeastmasterSelectsBestShieldBashClusterDuringWeave()
    {
        var solo = Enemy(PrimaryId, new(-15, 0, 10));
        var clusterA = Enemy(ClusterA, new(10, 0, 10));
        var clusterB = Enemy(ClusterB, new(10, 0, 12));
        var clusterC = Enemy(ClusterC, new(10, 0, 14));
        var enemies = new[] { solo, clusterA, clusterB, clusterC };
        var frame = BuildFrame(
            JobId.Beastmaster,
            level: 50,
            playerPos: Vector3.Zero,
            currentTargetId: PrimaryId,
            enemies: enemies,
            actions: [Ready(BeastmasterActions.ShieldBash, BeastmasterActions.ShieldBash.CanonicalId)],
            gauge: new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
            {
                Beastmaster = new BeastmasterGauge(0, 0, 0, 0, 0, BeastmasterAffinity.None, 0, 0, 0)
            },
            gcdRemainingMs: 1_500,
            canSubmitGcd: false,
            canSubmitOgcd: true);

        var (_, rotation) = LoadRotation("BeastmasterAI");
        var decision = rotation.AoeTargeting!(frame, new ResolverContext(1, default), Targets(enemies, PrimaryId));
        Assert.True(decision.IsValid);
        Assert.Equal(BeastmasterActions.ShieldBash.Key, decision.ActionKey);
        Assert.Equal(3, decision.HitCount);
    }

    [Fact]
    public void PictomancerSelectsMooglePortraitLineCluster()
    {
        var solo = Enemy(PrimaryId, new(10, 0, 0));
        var lineA = Enemy(ClusterA, new(0, 0, 6));
        var lineB = Enemy(ClusterB, new(0, 0, 14));
        var enemies = new[] { solo, lineA, lineB };
        var frame = BuildFrame(
            JobId.Pictomancer,
            level: 90,
            playerPos: Vector3.Zero,
            currentTargetId: PrimaryId,
            enemies: enemies,
            actions: [Ready(PictomancerActions.Moogle, PictomancerActions.Moogle.CanonicalId)],
            gauge: new JobGaugePayload(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new PictomancerGauge(0, 0, PictomancerCanvasFlags.None, PictomancerCreatureFlags.MooglePortrait)
            },
            gcdRemainingMs: 1_500,
            canSubmitGcd: false,
            canSubmitOgcd: true);

        var (_, rotation) = LoadRotation("PictomancerAI");
        var decision = rotation.AoeTargeting!(frame, new ResolverContext(1, default), Targets(enemies, PrimaryId));
        Assert.True(decision.IsValid);
        Assert.Equal(PictomancerActions.Moogle.Key, decision.ActionKey);
        Assert.Equal(2, decision.HitCount);
    }

    private static EntitySnapshot Enemy(ulong id, Vector3 pos) =>
        new(
            ObjectId: id,
            DataId: 1000 + (uint)id,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: pos,
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100_000,
            MaxHp: 100_000,
            CurrentMp: 0,
            MaxMp: 0,
            CurrentTargetObjectId: PlayerId);

    private static ActionStateSnapshot Ready(
        ActionCatalogEntry entry,
        uint resolvedId,
        ActionTargetCompatibility? compatibility = null) =>
        ReadyKey(entry.Key, resolvedId, compatibility ?? entry.TargetCompatibility, 25f, entry.CanonicalId);

    private static ActionStateSnapshot ReadyKey(
        ActionCatalogKey key,
        uint resolvedId,
        ActionTargetCompatibility compatibility,
        float rangeYalms,
        uint? canonicalId = null) =>
        new(
            ActionKey: key,
            Availability: Availability.Available,
            CanonicalId: canonicalId ?? resolvedId,
            ResolvedId: resolvedId,
            IsUnlocked: true,
            IsUsable: true,
            CooldownDurationMs: 2_500,
            CooldownRemainingMs: 0,
            CurrentCharges: 1,
            MaximumCharges: 1,
            NextChargeRemainingMs: 0,
            CastTimeMs: 0,
            AnimationLockMs: 600,
            RecastGroup: null,
            RangeYalms: rangeYalms,
            TargetCompatibility: compatibility,
            IsOffCooldown: true,
            IsResourceSufficient: true);

    private static ActionStateSnapshot RollingGcd(ActionCatalogEntry entry, uint resolvedId, long remainingMs) =>
        new(
            ActionKey: entry.Key,
            Availability: Availability.Available,
            CanonicalId: entry.CanonicalId,
            ResolvedId: resolvedId,
            IsUnlocked: true,
            IsUsable: false,
            CooldownDurationMs: 2_500,
            CooldownRemainingMs: remainingMs,
            CurrentCharges: null,
            MaximumCharges: null,
            NextChargeRemainingMs: null,
            CastTimeMs: 0,
            AnimationLockMs: 600,
            RecastGroup: null,
            RangeYalms: 25f,
            TargetCompatibility: entry.TargetCompatibility,
            IsOffCooldown: false,
            IsResourceSufficient: true);

    private static StatusSnapshot SelfStatus(uint statusId, long remainingMs, byte stacks = 1) =>
        new(PlayerId, statusId, PlayerId, remainingMs, stacks);

    private static StatusSnapshot EnemyStatus(ulong targetId, uint statusId, long remainingMs) =>
        new(targetId, statusId, PlayerId, remainingMs, 1);

    private static AoeTargetingContext Targets(EntitySnapshot[] enemies, ulong currentTargetId)
    {
        var candidates = enemies.Select(e => new AoeTargetCandidate(e, 10)).ToArray();
        return new AoeTargetingContext(candidates, enemies, ReadOnlyMemory<EntitySnapshot>.Empty, currentTargetId);
    }

    private static CombatFrame BuildFrame(
        JobId jobId,
        byte level,
        Vector3 playerPos,
        ulong currentTargetId,
        EntitySnapshot[] enemies,
        ActionStateSnapshot[] actions,
        StatusSnapshot[]? statuses = null,
        PartyMemberSnapshot[]? party = null,
        JobGaugePayload? gauge = null,
        uint playerMp = 10_000,
        long gcdRemainingMs = 0,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = false,
        AoeTargetingDecision advice = default) =>
        new(
            Header: new CombatFrameHeader(10_000, 100, 1, 1),
            Player: new PlayerSnapshot(
                ObjectId: PlayerId,
                JobId: jobId,
                Level: level,
                PositionYalms: playerPos,
                FacingRadians: 0f,
                CurrentHp: 80_000,
                MaxHp: 80_000,
                CurrentMp: playerMp,
                MaxMp: 10_000,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsDead: false,
                InCombat: true,
                CurrentTargetObjectId: currentTargetId)
            {
                HitboxRadiusYalms = 0.5f
            },
            CurrentTarget: new CurrentTargetSnapshot(currentTargetId),
            Party: party ?? [new PartyMemberSnapshot(1, PlayerId, jobId, level, 80_000, 80_000, playerMp, 10_000, false) { PositionYalms = playerPos, IsTargetable = true }],
            Entities: enemies,
            Statuses: statuses ?? [],
            JobGauge: gauge,
            ActionStates: actions,
            Encounter: new EncounterSnapshot(
                InCombat: true,
                CombatElapsedMs: 10_000,
                CountdownRemainingMs: null,
                TerritoryId: 100,
                ContentId: 1,
                DutyState: DutyState.InProgress,
                WeatherId: null,
                IsPvp: false,
                IsHighEndDuty: false,
                IsLevelSynced: false,
                SyncedLevel: null),
            ExecutionWindow: new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_500,
                GcdRemainingMs: gcdRemainingMs,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 50,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: canSubmitOgcd ? 2 : 0,
                AllowedWeaves: canSubmitOgcd ? 2 : 0,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: canSubmitOgcd ? 2 : 0,
                CanSubmitGcd: canSubmitGcd,
                OgcdQueueOpen: canSubmitOgcd,
                CanSubmitOgcd: canSubmitOgcd,
                SecondHalfOpen: false,
                ClosedForCycle: false),
            Events: default,
            ExecutionHistory: default,
            PriorityRequestHistory: default,
            TargetMemory: default,
            ActionIndex: default,
            StatusIndex: default)
        {
            EnemyList = new EnemyListSnapshot(
                Availability.Available,
                enemies.Select(e => new EnemyListEntry(e.ObjectId, 100)).ToArray()),
            BlockedTargets = ReadOnlyMemory<BlockedTarget>.Empty,
            AoeTargeting = advice
        };
}
