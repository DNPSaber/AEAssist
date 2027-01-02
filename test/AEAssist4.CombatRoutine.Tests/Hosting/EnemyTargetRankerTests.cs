using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Simulation;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 直接用发布帧的候选事实验证通用排序、准入和副本优先级。
[Collection(RuntimePerfCollection.Name)]
public sealed class EnemyTargetRankerTests
{
    private static readonly IMemApiTarget Targets =
        DispatchProxyStub.Create<IMemApiTarget>((method, _) => DispatchProxyStub.Default(method.ReturnType));

    [Fact]
    public void AoeProviderReceivesOnlyTheHighestDutyCandidatesAndCannotReintroduceExcludedTargets()
    {
        var mechanic = Enemy(17, 9) with { Category = CombatEntityCategory.Friendly, IsHostile = false, BattleNpcNameId = 100 };
        var frame = Frame([Enemy(11, 1), Enemy(12, 5), Enemy(13, 7), Enemy(14, 6), Enemy(15, 40), Enemy(16, 8), mechanic],
            11, 12, 13, 14, 15, 17);
        frame = frame with { Encounter = frame.Encounter with { ContentId = 1, DutyState = DutyState.InProgress } };
        var provider = new AoeProvider(13);
        var ranker = new EnemyTargetRanker([new Rule(70, 12, 10), new Rule(70, 13, 10), new Rule(70, 14, null), new Rule(70, 16, 20)],
            (id, _) => id == mechanic.ObjectId);
        Assert.Equal(12UL, ranker.Pick(new TargetRankRequest(in frame, new(), false) { AoeProvider = provider, Epoch = 42 }, out var advice, out _)?.ObjectId);
        Assert.Equal(13UL, advice.ObjectId);
        Assert.Equal(new ulong[] { 12, 13 }, provider.CandidateIds);
        Assert.Equal(new ulong[] { 11, 12, 13, 15, 16, 17 }, provider.EnemyIds); // 超出主目标距离或未进敌对列表的实体仍可被溅射命中。
        Assert.Equal(new ulong[] { 14 }, provider.ExcludedIds);
        Assert.Equal(42, provider.Epoch);
        provider.Target = 14;
        Assert.Equal(12UL, ranker.Pick(new TargetRankRequest(in frame, new(), false) { AoeProvider = provider }, out advice, out _)?.ObjectId);
        Assert.False(advice.IsValid);
        provider.Target = 11;
        Assert.Equal(12UL, ranker.Pick(new TargetRankRequest(in frame, new(), false) { AoeProvider = provider }, out advice, out _)?.ObjectId);
        Assert.False(advice.IsValid);
        provider.Target = 16;
        Assert.Equal(12UL, ranker.Pick(new TargetRankRequest(in frame, new(), false) { AoeProvider = provider }, out advice, out _)?.ObjectId);
        Assert.False(advice.IsValid);
        provider.Target = 999;
        Assert.Equal(12UL, ranker.Pick(new TargetRankRequest(in frame, new(), false) { AoeProvider = provider }, out advice, out _)?.ObjectId);
        Assert.False(advice.IsValid);
    }

    [Fact]
    public void VengeanceChangeInvalidatesCachedAoeAdviceDuringTheEvaluationInterval()
    {
        var frame = Frame([Enemy(11, 1) with { DataId = 18670 }, Enemy(12, 5) with { DataId = 18671 },
            Enemy(13, 7) with { DataId = 18672 }], 11, 12, 13);
        frame = frame with
        {
            Header = frame.Header with { TerritoryId = 1311 },
            Encounter = frame.Encounter with { ContentId = 1063, DutyState = DutyState.InProgress, IsPvp = false },
            CurrentTarget = new(13),
            Statuses = new StatusSnapshot[] { new(frame.Player.ObjectId, 4560, null, 180_000, null) }
        };
        var configuration = new Configuration { TargetSelector = new() { Enabled = true, KeepCurrentTarget = true } };
        var selector = new TargetSelectorService(configuration, Targets, [BuiltInDutyTargetRuleCatalog.CreatePilgrimsTraverse()]);
        var provider = new AoeProvider(11);

        Assert.False(selector.TrySelectTarget(frame, provider, 1, out _, out var advice));
        Assert.Equal(11UL, advice.ObjectId);
        Assert.Equal(new ulong[] { 12 }, provider.ExcludedIds);

        frame = frame with
        {
            Header = frame.Header with { SampledAtMs = frame.Header.SampledAtMs + 1 },
            Statuses = new StatusSnapshot[] { new(frame.Player.ObjectId, 4559, null, 180_000, null) }
        };
        provider.Target = 12;

        Assert.False(selector.TrySelectTarget(frame, provider, 1, out _, out advice));
        Assert.Equal(12UL, advice.ObjectId);
        Assert.Equal(new ulong[] { 11 }, provider.ExcludedIds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExcludedOrInvincibleEnemiesAreSkippedForHardAndAoeTargeting(bool invincible)
    {
        var frame = Frame([Enemy(11, 1) with { IsInvincible = invincible }, Enemy(12, 5), Enemy(13, 7)], 11, 12, 13);
        frame = frame with { Encounter = frame.Encounter with { DutyState = DutyState.InProgress } };
        var provider = new AoeProvider(11);
        var ranker = new EnemyTargetRanker([]);

        Assert.Equal(12UL, ranker.Pick(new TargetRankRequest(in frame, new(), false)
        {
            AoeProvider = provider,
            ExcludedTargets = invincible ? null : new HashSet<ulong> { 11 }
        }, out var advice, out _)?.ObjectId);
        Assert.False(advice.IsValid);
        Assert.Equal(new ulong[] { 12, 13 }, provider.CandidateIds);
        Assert.Equal(new ulong[] { 12, 13 }, provider.EnemyIds);
        Assert.Equal(new ulong[] { 11 }, provider.ExcludedIds);
    }

    [Fact]
    public void OnlineStatusRefreshAndRemovalReevaluateCachedAoeAdviceWithinTheThrottleWindow()
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(70, 1);
        world.SetEntities([new(Enemy(11, 1), "Near"), new(Enemy(12, 5), "Mid"), new(Enemy(13, 7), "Far")]);
        world.SetEnemyList([11, 12, 13]);
        world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress, IsPvp = false });
        world.SetCurrentTarget(13);
        var status = new StatusSnapshot(11, 325, null, 0, null) { IsPermanent = true };
        world.SetStatuses([status]);
        IReadOnlySet<uint>? statusIds = null;
        var publisher = new CombatFramePublisher(world, new TargetMemory()) { InvincibleStatus = () => statusIds };
        var configuration = new Configuration { TargetSelector = new() { Enabled = true, KeepCurrentTarget = true } };
        var selector = new TargetSelectorService(configuration, Targets, []);
        var provider = new AoeProvider(11);

        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.False(selector.TrySelectTarget(frame, provider, 1, out _, out var advice));
            Assert.Equal(11UL, advice.ObjectId);
        }));

        statusIds = new HashSet<uint> { 325 };
        world.Advance(1);
        world.SetStatuses([status]);
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.False(selector.TrySelectTarget(frame, provider, 1, out _, out var advice));
            Assert.False(advice.IsValid);
            Assert.Equal(new ulong[] { 11 }, provider.ExcludedIds);
        }));

        world.Advance(1);
        world.SetStatuses([]);
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.False(selector.TrySelectTarget(frame, provider, 1, out _, out var advice));
            Assert.Equal(11UL, advice.ObjectId);
            Assert.Empty(provider.ExcludedIds);
        }));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void IgnoreMarkersAndOneHpReevaluateCachedAoeAdvice(bool excludeMainTarget, bool lockAtOneHp)
    {
        EntitySnapshot[] enemies = [Enemy(11, 1), Enemy(12, 5), Enemy(13, 7)];
        var frame = Frame(enemies, 11, 12, 13);
        frame = frame with
        {
            Encounter = frame.Encounter with { DutyState = DutyState.InProgress, IsPvp = false },
            CurrentTarget = new(13)
        };
        var configuration = new Configuration
        {
            TargetSelector = new() { Enabled = true, KeepCurrentTarget = true, ExcludeIgnoreMarkedTargets = true }
        };
        var selector = new TargetSelectorService(configuration, Targets, []);
        var provider = new AoeProvider(11);
        Assert.False(selector.TrySelectTarget(frame, provider, 1, out _, out var advice));
        Assert.Equal(11UL, advice.ObjectId);

        var excludedIndex = excludeMainTarget ? 0 : 1;
        var enemy = enemies[excludedIndex];
        enemies[excludedIndex] = lockAtOneHp ? enemy with { CurrentHp = 1 } : enemy with { HasIgnoreMarker = true };
        frame = frame with { Header = frame.Header with { SampledAtMs = frame.Header.SampledAtMs + 1 } };

        Assert.False(selector.TrySelectTarget(frame, provider, 1, out _, out advice));
        Assert.Equal(new[] { enemy.ObjectId }, provider.ExcludedIds);
        Assert.Equal(!excludeMainTarget, advice.IsValid);

        enemies[excludedIndex] = enemy;
        frame = frame with { Header = frame.Header with { SampledAtMs = frame.Header.SampledAtMs + 1 } };
        Assert.False(selector.TrySelectTarget(frame, provider, 1, out _, out advice));
        Assert.Empty(provider.ExcludedIds);
        Assert.Equal(11UL, advice.ObjectId);
    }

    [Fact]
    public void OutOfCombatFrameWithoutHostileEntitiesSkipsExclusionScanningAndClearsStaleExclusions()
    {
        var invincibleQueries = 0;
        var configuration = new Configuration
        {
            TargetSelector = new() { Enabled = true, KeepCurrentTarget = true }
        };
        var selector = new TargetSelectorService(configuration, Targets, []);
        var friendly = Enemy(11, 2) with { Category = CombatEntityCategory.Friendly, IsHostile = false, InCombat = false };
        var world = new SimulatedCombatWorld();
        world.SetEntities([new(friendly, "Friendly")]);
        world.SetCurrentTarget(null);
        world.SetEnemyList([]);
        world.SetEncounter(world.Encounter with { InCombat = false, DutyState = DutyState.None, IsPvp = false });
        world.SetStatuses([new(11, 325, null, 0, null)]);
        var publisher = new CombatFramePublisher(world, new TargetMemory())
        {
            InvincibleStatus = () =>
            {
                invincibleQueries++;
                return new HashSet<uint> { 325 };
            }
        };
        var provider = new AoeProvider(11);

        Assert.True(publisher.TryPublish(frame => Assert.False(selector.TrySelectTarget(frame, provider, 1, out _, out _))));
        Assert.Equal(0, invincibleQueries);
    }

    [Theory]
    [InlineData(false, DutyState.InProgress)]
    [InlineData(true, DutyState.None)]
    public void AoeProviderDoesNotRunOutsideAnActiveDutyBattle(bool combat, DutyState duty)
    {
        var frame = Frame([Enemy(11, 1), Enemy(12, 5)], 11, 12);
        frame = frame with { Encounter = frame.Encounter with { InCombat = combat, DutyState = duty } };
        var provider = new AoeProvider(12);
        Assert.Equal(11UL, new EnemyTargetRanker([]).Pick(new TargetRankRequest(in frame, new(), false) { AoeProvider = provider }, out var advice, out _)?.ObjectId);
        Assert.False(advice.IsValid);
        Assert.Equal(0, provider.Calls);
    }

    [Theory]
    [InlineData(false, false, 11UL)]
    [InlineData(false, true, null)]
    [InlineData(true, false, null)]
    public void HardTargetRankingAndPreservationApplyIndependentlyOfAoeAdvice(
        bool keepCurrent, bool preserveCurrent, ulong? expectedHardTarget)
    {
        var frame = Frame([Enemy(11, 1), Enemy(12, 5)], 11, 12);
        frame = frame with { CurrentTarget = new(12), Encounter = frame.Encounter with { DutyState = DutyState.InProgress } };
        var provider = new AoeProvider(12);
        var ranker = new EnemyTargetRanker([]);
        var settings = new TargetSelectorSettings { KeepCurrentTarget = keepCurrent };
        Assert.Equal(expectedHardTarget, ranker.Pick(new TargetRankRequest(in frame, settings, preserveCurrent) { AoeProvider = provider }, out var advice, out _)?.ObjectId);
        Assert.Equal(12UL, advice.ObjectId);
        Assert.Equal(1, provider.Calls);
        provider.Target = 0;
        Assert.Equal(expectedHardTarget, ranker.Pick(new TargetRankRequest(in frame, settings, preserveCurrent) { AoeProvider = provider }, out advice, out _)?.ObjectId);
        Assert.False(advice.IsValid);
    }

    [Fact]
    public void AoeCapacityOverflowFallsBackWithoutScoringATruncatedWorld()
    {
        var enemies = Enumerable.Range(11, 257).Select(id => Enemy((ulong)id, 5)).ToArray();
        var frame = Frame(enemies, enemies.Select(e => e.ObjectId).ToArray());
        frame = frame with { Encounter = frame.Encounter with { DutyState = DutyState.InProgress } };
        var provider = new AoeProvider(12);
        Assert.Equal(11UL, new EnemyTargetRanker([]).Pick(new TargetRankRequest(in frame, new(), false) { AoeProvider = provider }, out var advice, out _)?.ObjectId);
        Assert.False(advice.IsValid);
        Assert.Equal(0, provider.Calls);
    }

    [Theory]
    [InlineData(TargetSelectorPriority.Nearest, 11UL)]
    [InlineData(TargetSelectorPriority.HighestMaxHp, 12UL)]
    [InlineData(TargetSelectorPriority.LowestMaxHp, 13UL)]
    [InlineData(TargetSelectorPriority.HighestCurrentHp, 14UL)]
    [InlineData(TargetSelectorPriority.LowestCurrentHp, 15UL)]
    public void SelectsByConfiguredPriority(TargetSelectorPriority priority, ulong expected)
    {
        var frame = Frame(
            [Enemy(11, 10, 35, 60) with { HitboxRadiusYalms = 6 }, Enemy(12, 8, 55, 400),
                Enemy(13, 12, 25, 30), Enemy(14, 14, 80, 100), Enemy(15, 16, 6, 70)],
            15, 13, 12, 14, 11);
        frame = frame with { Encounter = frame.Encounter with { DutyState = DutyState.InProgress } };
        var picked = new EnemyTargetRanker([]).Pick(frame, new() { Priority = priority }, preserveCurrent: false);
        Assert.Equal(expected, picked?.ObjectId);
    }

    [Fact]
    public void FieldTreasureHuntAreaDoesNotSelectUnlistedAmbientEnemiesViaUnflaggedProbeOrFallback()
    {
        var ambientPassive = Enemy(21, 5) with { BattleNpcNameId = 13128, InCombat = false, IsTreasureHuntEnemy = false };
        var ambientEngagedByOthers = Enemy(22, 6) with { InCombat = true, CurrentTargetObjectId = 999, IsTreasureHuntEnemy = false };
        var treasureEnemy = Enemy(23, 8) with { InCombat = false, IsTreasureHuntEnemy = true };
        var baseFrame = Frame([ambientPassive, ambientEngagedByOthers]) with
        {
            Header = new CombatFrameHeader(1_000, 1192, 1),
            Encounter = default(EncounterSnapshot) with
            {
                ContentId = 0,
                DutyState = DutyState.InProgress,
                IsDutyStarted = true,
                InCombat = true
            },
            EnemyList = new(Availability.Available, default)
        };
        var ranker = new EnemyTargetRanker([], (id, _) => id == 21);
        var settings = new TargetSelectorSettings();

        // 进战且仇恨列表为空（挖宝收尾窗口）：不经无敌对标志探针或他人交战怪误选野外普通怪。
        Assert.Null(ranker.Pick(baseFrame, settings, false));

        // 进战且仇恨列表不可用：不回退选中野外普通怪。
        Assert.Null(ranker.Pick(baseFrame with { EnemyList = new(Availability.Unavailable, default) }, settings, false));

        // 脱战且仇恨列表为空：仍不选野外普通怪，但带宝箱标记的挖宝怪可正常入选。
        var outOfCombat = baseFrame with { Encounter = baseFrame.Encounter with { InCombat = false } };
        Assert.Null(ranker.Pick(outOfCombat, settings, false));
        Assert.Equal(23UL, ranker.Pick(outOfCombat with { Entities = new EntitySnapshot[] { ambientPassive, ambientEngagedByOthers, treasureEnemy } }, settings, false)?.ObjectId);

        // 同一帧切换为带 ContentId 的正式副本后，无敌对标志可攻击 NPC 通道照常生效。
        var formalDuty = baseFrame with { Encounter = baseFrame.Encounter with { ContentId = 1 } };
        Assert.Equal(21UL, ranker.Pick(formalDuty, settings, false)?.ObjectId);
    }

    [Fact]
    public void Issue482_DungeonAndAllianceRaidGuardUnpulledPacksWhileAdmittingFriendlyNpcAttackers()
    {
        var friendlyNpc = new EntitySnapshot
        {
            ObjectId = 20UL,
            DataId = 8764u,
            Category = CombatEntityCategory.Friendly,
            ObjectKind = EntityObjectKind.BattleNpc,
            IsPlayerCharacter = false,
            IsHostile = false,
            IsTargetable = false,
            IsDead = false,
            CurrentHp = 100_000,
            MaxHp = 100_000,
            PositionYalms = new System.Numerics.Vector3(0, 0, 5f),
            HitboxRadiusYalms = 0.6f
        };
        var alliancePlayer = new EntitySnapshot
        {
            ObjectId = 901UL,
            Category = CombatEntityCategory.Friendly,
            IsPlayerCharacter = true,
            IsAllianceMember = true,
            IsHostile = false,
            IsTargetable = true,
            IsDead = false,
            CurrentHp = 100_000,
            MaxHp = 100_000,
            PositionYalms = new System.Numerics.Vector3(0, 0, 8f),
            HitboxRadiusYalms = 0.5f
        };
        var unpulled = Enemy(31, 4, maxHp: 500_000, hp: 500_000) with { InCombat = false, CurrentTargetObjectId = null };
        var attackingAlliance = Enemy(32, 6, maxHp: 200_000, hp: 200_000) with { InCombat = true, CurrentTargetObjectId = 901UL };
        var attackingFriendlyNpc = Enemy(33, 8, maxHp: 100_000, hp: 100_000) with { InCombat = true, CurrentTargetObjectId = 20UL };
        var listedEnemy = Enemy(34, 15, maxHp: 50_000, hp: 50_000) with { InCombat = true };
        var ranker = new EnemyTargetRanker([]);
        var settings = new TargetSelectorSettings { Priority = TargetSelectorPriority.HighestMaxHp };

        // 1. 4 人迷宫（IsDungeon=true）：不误选未进战未入表小怪，但允许攻击友方战斗 NPC 的未入表小怪。
        var dungeonNoNpcAttacker = Frame([friendlyNpc, unpulled, listedEnemy], 34) with
        {
            Encounter = default(EncounterSnapshot) with { ContentId = 10, DutyState = DutyState.InProgress, IsDutyStarted = true, InCombat = true, IsDungeon = true, InBossBattle = true }
        };
        Assert.Equal(34UL, ranker.Pick(dungeonNoNpcAttacker, settings, false)?.ObjectId);

        var dungeonWithNpcAttacker = dungeonNoNpcAttacker with
        {
            Entities = new EntitySnapshot[] { friendlyNpc, unpulled, attackingFriendlyNpc, listedEnemy }
        };
        Assert.Equal(33UL, ranker.Pick(dungeonWithNpcAttacker, settings, false)?.ObjectId);

        // 2. 24 人团本（存在其他联盟玩家）：不误选未进战或攻击他盟玩家的小怪，但放行攻击友方战斗 NPC 的小怪。
        var allianceOnly = Frame([alliancePlayer, unpulled, attackingAlliance, listedEnemy], 34) with
        {
            Encounter = default(EncounterSnapshot) with { ContentId = 20, DutyState = DutyState.InProgress, IsDutyStarted = true, InCombat = true, IsDungeon = false, InBossBattle = true }
        };
        Assert.Equal(34UL, ranker.Pick(allianceOnly, settings, false)?.ObjectId);

        var allianceWithNpcAttacker = allianceOnly with
        {
            Entities = new EntitySnapshot[] { alliancePlayer, friendlyNpc, unpulled, attackingAlliance, attackingFriendlyNpc, listedEnemy }
        };
        Assert.Equal(33UL, ranker.Pick(allianceWithNpcAttacker, settings, false)?.ObjectId);

        // 3. 8 人讨伐/团本首领场地（非迷宫无他盟玩家）：存在已入表存活怪时，即使 HighestMaxHp 也不跨群拉未进战高血量怪。
        var raidWithListed = Frame([unpulled, listedEnemy], 34) with
        {
            Encounter = default(EncounterSnapshot) with { ContentId = 30, DutyState = DutyState.InProgress, IsDutyStarted = true, InCombat = true, IsDungeon = false, InBossBattle = true }
        };
        Assert.Equal(34UL, ranker.Pick(raidWithListed, settings, false)?.ObjectId);

        // 无已入表存活怪时，立即选中未入表未进战增援。
        var raidNoListed = raidWithListed with
        {
            Entities = new EntitySnapshot[] { unpulled, listedEnemy with { IsDead = true, CurrentHp = 0 } },
            EnemyList = new(Availability.Available, default)
        };
        Assert.Equal(31UL, ranker.Pick(raidNoListed, settings, false)?.ObjectId);
    }

    [Fact]
    public void UsesEnmityMembershipAndDistinguishesEmptyFromUnavailable()
    {
        var frame = Frame(
            [Enemy(11, 5, 100, 100), Enemy(12, 2, 100, 100),
                Enemy(13, 1, 100, 100) with { InCombat = false },
                Enemy(14, 1, 100, 100) with { IsTargetable = false },
                Enemy(15, 1, 100, 100) with { IsDead = true },
                Enemy(16, 1, 100, 100) with { Category = CombatEntityCategory.Friendly },
                Enemy(17, 1, 100, 100), Enemy(18, 60, 100, 100), Enemy(19, 1, 100, 100) with { PositionYalms = null }],
            11, 14, 15, 16, 17, 18, 19)
            with { BlockedTargets = new BlockedTarget[] { new(17, 1_100) } };
        frame = frame with { Encounter = frame.Encounter with { ContentId = 1, DutyState = DutyState.InProgress } };
        var ranker = new EnemyTargetRanker([]);
        Assert.Equal(11UL, ranker.Pick(frame, new(), false)?.ObjectId);
        Assert.Equal(12UL, ranker.Pick(frame with { EnemyList = new(Availability.Unavailable, default) }, new(), false)?.ObjectId);
        Assert.Null(ranker.Pick(frame with { EnemyList = new(Availability.Available, default) }, new(), false));
        Assert.Null(ranker.Pick(frame with { CurrentTarget = new(16) }, new(), false));

        // 战斗外敌对列表为空时直接从实体快照选附近的敌人。
        var outsideCombat = frame with
        {
            Encounter = frame.Encounter with { InCombat = false },
            EnemyList = new(Availability.Available, default)
        };
        Assert.Equal(13UL, ranker.Pick(outsideCombat, new(), false)?.ObjectId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrdinaryFieldRequiresEnemyListMembershipRegardlessOfPlayerCombat(bool inCombat)
    {
        var frame = Frame([
            Enemy(11, 2) with { CurrentTargetObjectId = 99 },
            Enemy(12, 8) with { CurrentTargetObjectId = 1 },
            Enemy(13, 9, hp: 900) with { CurrentTargetObjectId = 1 },
            Enemy(14, 1) with { CurrentTargetObjectId = 1, IsTreasureHuntEnemy = true }
        ], 11, 12, 13);
        frame = frame with { Encounter = frame.Encounter with { InCombat = inCombat } };
        var ranker = new EnemyTargetRanker([]);
        var settings = new TargetSelectorSettings { Priority = TargetSelectorPriority.HighestCurrentHp };
        Assert.Equal(12UL, ranker.Pick(frame, settings, false)?.ObjectId);

        var unavailable = frame with { EnemyList = new(Availability.Unavailable, default) };
        Assert.Null(ranker.Pick(unavailable, settings, false));
        Assert.Null(ranker.Pick(frame with { EnemyList = new(Availability.Available, default) }, settings, false));
    }

    [Theory]
    [InlineData(DutyState.None)]
    [InlineData(DutyState.InProgress)]
    public void SelectsAtThirtyYalmsBetweenHitboxesAndExcludesEnemiesBeyondIt(DutyState duty)
    {
        var frame = Frame([
            Enemy(11, 32) with { HitboxRadiusYalms = 2 },
            Enemy(12, 30.25f, hp: 200) with { CurrentTargetObjectId = 1 }
        ], 11, 12);
        frame = frame with { Encounter = frame.Encounter with { DutyState = duty } };
        var settings = new TargetSelectorSettings { Priority = TargetSelectorPriority.HighestCurrentHp };

        Assert.Equal(11UL, new EnemyTargetRanker([]).Pick(frame, settings, false)?.ObjectId);
    }

    [Fact]
    public void SmartFatePrefersEngagedEnemiesThenFinishesTheWeakest()
    {
        var frame = Frame([
            Enemy(11, 2, hp: 2) with { FateId = 400 },
            Enemy(12, 4, hp: 40) with { FateId = 400 },
            Enemy(13, 8, hp: 20) with { FateId = 400 }
        ], 12, 13);
        frame = frame with { Encounter = frame.Encounter with { ActiveFateId = 400 } };
        var ranker = new EnemyTargetRanker([]);
        var settings = new TargetSelectorSettings();
        Assert.Equal(13UL, ranker.Pick(frame, settings, false)?.ObjectId);
        Assert.Equal(11UL, ranker.Pick(frame with { EnemyList = new(Availability.Available, default) }, settings, false)?.ObjectId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeepDungeonUsesEnemyCombatStatusRegardlessOfPlayerCombatOrEnmity(bool inCombat)
    {
        var frame = Frame([Enemy(11, 1) with { InCombat = false }, Enemy(12, 6), Enemy(13, 9)], 11, 13);
        frame = frame with { Encounter = frame.Encounter with { InCombat = inCombat, InDeepDungeon = true, DutyState = DutyState.InProgress } };
        var ranker = new EnemyTargetRanker([]);
        var settings = new TargetSelectorSettings();
        Assert.Equal(12UL, ranker.Pick(frame, settings, false)?.ObjectId);
        Assert.Equal(12UL, ranker.Pick(frame with { EnemyList = new(Availability.Available, default) }, settings, false)?.ObjectId);
        Assert.Equal(12UL, ranker.Pick(frame with { EnemyList = new(Availability.Unavailable, default) }, settings, false)?.ObjectId);
        Assert.Null(ranker.Pick(frame with { Entities = frame.Entities[..1] }, settings, false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeepDungeonFallsBackToNearestIdleEnemyOnlyWithoutAnEligibleEngagedEnemy(bool inCombat)
    {
        var frame = Frame([
            Enemy(11, 2) with { InCombat = false, AttackMarkerNumber = 1 },
            Enemy(12, 1) with { InCombat = false },
            Enemy(13, 12),
        ]);
        frame = frame with { Encounter = frame.Encounter with { InDeepDungeon = true, InCombat = inCombat } };
        var settings = new TargetSelectorSettings { AllowUnengagedInDeepDungeon = true, PrioritizeAttackMarkers = true };
        var ranker = new EnemyTargetRanker([]);
        Assert.Equal(13UL, ranker.Pick(frame, settings, false)?.ObjectId);
        var idle = frame with { Entities = frame.Entities[..2] };
        Assert.Equal(12UL, ranker.Pick(idle, settings, false)?.ObjectId);
        Assert.Null(ranker.Pick(idle with { CurrentTarget = new(12) }, settings, false));
        // 两只未进战怪距离接近时保持当前目标。一旦有已进战的怪，立即优先选它。
        Assert.Null(ranker.Pick(idle with { CurrentTarget = new(11) }, settings, false));
        Assert.Equal(13UL, ranker.Pick(frame with { CurrentTarget = new(11) }, settings, false)?.ObjectId);
        Assert.Null(ranker.Pick(idle with { CurrentTarget = new(11) }, settings, true));
        Assert.Null(ranker.Pick(idle with { Encounter = default }, settings, false));
    }

    [Fact]
    public void DeepDungeonFallbackStillChecksRangeHealthDutyExclusionsAndCombatState()
    {
        var frame = Frame([
            Enemy(11, 1) with { InCombat = null },
            Enemy(12, 2, hp: 1) with { InCombat = false },
            Enemy(13, 3) with { InCombat = false, IsTargetable = false },
            Enemy(14, 4) with { InCombat = false },
            Enemy(15, 5) with { InCombat = false },
            Enemy(16, 6) with { InCombat = false },
            Enemy(17, 31) with { InCombat = false },
            Enemy(18, 32),
            Enemy(19, 30) with { InCombat = false },
        ]);
        frame = frame with { Encounter = frame.Encounter with { InDeepDungeon = true } };
        var ranker = new EnemyTargetRanker([new Rule(70, 14, null)]);
        var settings = new TargetSelectorSettings { AllowUnengagedInDeepDungeon = true };
        Assert.Equal(19UL, ranker.Pick(new TargetRankRequest(in frame, settings, false)
        {
            ExcludedTargets = new HashSet<ulong> { 15 },
            BlockedTargets = new HashSet<ulong> { 16 }
        }, out _, out _)?.ObjectId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeepDungeonAoeCountsOtherPlayersEnemiesAndKeepsAdmittedPrimaryTargets(bool allowUnengaged)
    {
        var frame = Frame([Enemy(11, 1) with { InCombat = false }, Enemy(12, 4), Enemy(13, 6), Enemy(14, 8)], 11, 13, 14);
        frame = frame with { Encounter = frame.Encounter with { InDeepDungeon = true, DutyState = DutyState.InProgress } };
        var ranker = new EnemyTargetRanker([]);
        var provider = new AoeProvider(13);

        var settings = new TargetSelectorSettings { AllowUnengagedInDeepDungeon = allowUnengaged };
        Assert.Equal(12UL, ranker.Pick(new TargetRankRequest(in frame, settings, false) { AoeProvider = provider }, out var advice, out _)?.ObjectId);
        Assert.Equal(13UL, advice.ObjectId);
        Assert.Equal(new ulong[] { 13, 14 }, provider.CandidateIds);
        Assert.Equal(new ulong[] { 12, 13, 14 }, provider.EnemyIds);
        Assert.Equal(new ulong[] { 11 }, provider.ExcludedIds);
    }

    [Fact]
    public void OrdinaryDutyUsesFixedPriorityAfterMechanicsEvenWithAnEliteMarkNearby()
    {
        var frame = Frame([
            Enemy(11, 1, hp: 60) with { IsHuntMark = true, CurrentTargetObjectId = 1 },
            Enemy(12, 5, hp: 5),
            Enemy(13, 7, hp: 90)
        ], 11, 12, 13);
        frame = frame with { Encounter = frame.Encounter with { DutyState = DutyState.InProgress } };
        var settings = new TargetSelectorSettings
        {
            Priority = TargetSelectorPriority.HighestCurrentHp
        };

        Assert.Equal(13UL, new EnemyTargetRanker([]).Pick(frame, settings, false)?.ObjectId);
        Assert.Equal(12UL, new EnemyTargetRanker([new Rule(70, 12, 10)]).Pick(frame, settings, false)?.ObjectId);
    }

    [Fact]
    public void TiesRetainCurrentEnemyAndHaveStableFallback()
    {
        var frame = Frame([Enemy(12, 5, 50, 100), Enemy(11, 4, 50, 100), Enemy(9, 1, 1, 10) with { CurrentHp = null }], 12, 11, 9);
        frame = frame with { Encounter = frame.Encounter with { DutyState = DutyState.InProgress } };
        var ranker = new EnemyTargetRanker([]);
        var settings = new TargetSelectorSettings { Priority = TargetSelectorPriority.LowestCurrentHp };
        Assert.Equal(11UL, ranker.Pick(frame, settings, false)?.ObjectId);
        Assert.Null(ranker.Pick(frame with { CurrentTarget = new(12) }, settings, false));
    }

    [Fact]
    public void DutyRulesCanRaisePriorityAndVetoOnlyInTheirTerritory()
    {
        var frame = Frame([Enemy(11, 3, 30, 100), Enemy(12, 7, 70, 100), Enemy(13, 9, 90, 100), Enemy(14, 1, 100, 100)], 11, 12, 13);
        var territory = frame.Header.TerritoryId;
        var ranker = new EnemyTargetRanker(
            [new Rule(territory, 12, 1), new Rule(territory, 13, 4), new Rule(territory, 13, null), new Rule(territory, 14, 8)]);
        Assert.Equal(12UL, ranker.Pick(frame, new(), false)?.ObjectId);
        Assert.Equal(11UL, ranker.Pick(frame with { Header = frame.Header with { TerritoryId = territory + 1 } }, new(), false)?.ObjectId);
    }

    [Fact]
    public void RankingAFullEnemyListAllocatesNothingAfterWarmup()
    {
        var entities = new EntitySnapshot[256];
        var listed = new ulong[32];
        for (var i = 0; i < listed.Length; i++)
        {
            listed[i] = (ulong)i + 11;
            entities[i] = Enemy(listed[i], 10, (uint)i + 1, 100);
        }
        var frame = Frame(entities, listed);
        frame = frame with { Encounter = frame.Encounter with { DutyState = DutyState.InProgress } };
        var settings = new TargetSelectorSettings { Priority = TargetSelectorPriority.HighestCurrentHp };
        var ranker = new EnemyTargetRanker([]);
        for (var i = 0; i < 512; i++)
            _ = ranker.Pick(frame, settings, false);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1_024; i++)
            _ = ranker.Pick(frame, settings, false);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(listed[^1], ranker.Pick(frame, settings, false)?.ObjectId);
    }

    [Fact]
    public void DutyRulesCannotReintroduceAnExcludedDummyAndUnknownDummyStateIsNotInvented()
    {
        var frame = Frame([
            Enemy(11, 1) with { IsDummy = true },
            Enemy(12, 2) with { IsDummy = null },
            Enemy(13, 3) with { IsDummy = false }
        ], 11, 12, 13);
        var ranker = new EnemyTargetRanker([new Rule(frame.Header.TerritoryId, 11, 10)]);
        var settings = new TargetSelectorSettings { ExcludeTrainingDummies = true };

        Assert.Equal(12UL, ranker.Pick(frame, settings, false)?.ObjectId);
        Assert.Null(ranker.Pick(frame with { Entities = frame.Entities[..1] }, settings, false));
        settings.ExcludeTrainingDummies = false;
        Assert.Equal(11UL, ranker.Pick(frame, settings, false)?.ObjectId);
    }

    [Fact]
    public void TimelineFocusTargetRespectsSpawnDespawnAndTargetableIntervals()
    {
        // 敌人 11 更近（普通目标），敌人 12 更远（仅在声明的存活期与可选中区间内享有 Focus 提权）。
        var baseFrame = Frame([Enemy(11, 2) with { DataId = 17827 }, Enemy(12, 10) with { DataId = 17829 }], 11, 12);
        var ranker = new EnemyTargetRanker([]);
        var settings = new TargetSelectorSettings { Priority = TargetSelectorPriority.Nearest };

        TimelineTarget[] timedTargets =
        [
            new(
                "ice_veil",
                17829,
                TimelineTargetRole.Focus,
                spawnMs: 20_000,
                despawnMs: 80_000,
                targetable: [new TimelineInterval(20_000, 40_000), new TimelineInterval(60_000, 80_000)])
        ];

        CombatFrame AtCombatMs(long? combatMs) => baseFrame with
        {
            Encounter = baseFrame.Encounter with { InCombat = true, CombatElapsedMs = combatMs }
        };

        // 1) 未到出现时刻（超出 2s 漂移容差）：不提权，选更近的 11。
        var f1 = AtCombatMs(10_000);
        Assert.Equal(11UL, ranker.Pick(new TargetRankRequest(in f1, settings, false) { TimelineTargets = timedTargets }, out _, out _)?.ObjectId);

        // 2) 落入第一个可选中区间 [20s, 40s]（含 ±2s 漂移容差）：提权，选 12。
        var f2 = AtCombatMs(18_500);
        Assert.Equal(12UL, ranker.Pick(new TargetRankRequest(in f2, settings, false) { TimelineTargets = timedTargets }, out _, out _)?.ObjectId);
        var f3 = AtCombatMs(30_000);
        Assert.Equal(12UL, ranker.Pick(new TargetRankRequest(in f3, settings, false) { TimelineTargets = timedTargets }, out _, out _)?.ObjectId);

        // 3) 两个可选中区间之间的空档（40s+2s < 50s < 60s-2s）：不提权，选更近的 11。
        var f4 = AtCombatMs(50_000);
        Assert.Equal(11UL, ranker.Pick(new TargetRankRequest(in f4, settings, false) { TimelineTargets = timedTargets }, out _, out _)?.ObjectId);

        // 4) 第二个可选中区间 [60s, 80s]：再次提权，选 12。
        var f5 = AtCombatMs(70_000);
        Assert.Equal(12UL, ranker.Pick(new TargetRankRequest(in f5, settings, false) { TimelineTargets = timedTargets }, out _, out _)?.ObjectId);

        // 5) 超过退场时刻 + 容差（> 82s）：不提权，选 11。
        var f6 = AtCombatMs(90_000);
        Assert.Equal(11UL, ranker.Pick(new TargetRankRequest(in f6, settings, false) { TimelineTargets = timedTargets }, out _, out _)?.ObjectId);

        // 6) 缺失 CombatElapsedMs 时，带时间边界的条目不提权；无边界条目保持原有常驻提权。
        var f7 = AtCombatMs(null);
        Assert.Equal(11UL, ranker.Pick(new TargetRankRequest(in f7, settings, false) { TimelineTargets = timedTargets }, out _, out _)?.ObjectId);
        TimelineTarget[] unboundedTargets = [new("boss", 17829, TimelineTargetRole.Focus, 0, null, [])];
        Assert.Equal(12UL, ranker.Pick(new TargetRankRequest(in f7, settings, false) { TimelineTargets = unboundedTargets }, out _, out _)?.ObjectId);
    }

    [Fact]
    public void TimelineFocusTargetLifetimeCheckIsZeroAllocOnHotPath()
    {
        var frame = Frame([Enemy(11, 2) with { DataId = 17827 }, Enemy(12, 10) with { DataId = 17829 }], 11, 12);
        frame = frame with { Encounter = frame.Encounter with { InCombat = true, CombatElapsedMs = 30_000 } };
        TimelineTarget[] targets =
        [
            new("ice_veil", 17829, TimelineTargetRole.Focus, 20_000, 80_000, [new TimelineInterval(20_000, 40_000), new TimelineInterval(60_000, 80_000)])
        ];
        var settings = new TargetSelectorSettings { Priority = TargetSelectorPriority.Nearest };
        var ranker = new EnemyTargetRanker([]);

        for (var i = 0; i < 256; i++)
            _ = ranker.Pick(new TargetRankRequest(in frame, settings, false) { TimelineTargets = targets }, out _, out _);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1_024; i++)
            _ = ranker.Pick(new TargetRankRequest(in frame, settings, false) { TimelineTargets = targets }, out _, out _);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(12UL, ranker.Pick(new TargetRankRequest(in frame, settings, false) { TimelineTargets = targets }, out _, out _)?.ObjectId);
    }

    [Fact]
    public void NearestPriorityAppliesDistanceHysteresisAndSwitchesOnMarginOrRange()
    {
        var ranker = new EnemyTargetRanker([]);
        var settings = new TargetSelectorSettings { Priority = TargetSelectorPriority.Nearest };

        // 两个移动中的目标距离仅差 0.01y 或 1.4y（< 1.5y 滞回阈值）：保持当前目标，避免高频来回切换。
        var tight = Frame([Enemy(11, 4.99f), Enemy(12, 5.00f)], 11, 12) with
        {
            CurrentTarget = new(12),
            Encounter = default(EncounterSnapshot) with { InCombat = true, DutyState = DutyState.InProgress }
        };
        Assert.Null(ranker.Pick(tight, settings, preserveCurrent: false));

        var belowMargin = tight with { Entities = new[] { Enemy(11, 3.6f), Enemy(12, 5.0f) } };
        Assert.Null(ranker.Pick(belowMargin, settings, preserveCurrent: false));

        // 差值达到 1.5y：允许切换到更近的目标。
        var atMargin = tight with { Entities = new[] { Enemy(11, 3.5f), Enemy(12, 5.0f) } };
        Assert.Equal(11UL, ranker.Pick(atMargin, settings, preserveCurrent: false)?.ObjectId);

        // 当前目标超出职业有效射程（法系 25y）而新候选在射程内：即使差值小于 1.5y 也立即切换。
        var outOfRangeToInRange = tight with
        {
            Player = tight.Player with { Role = JobRole.MagicDps },
            Entities = new[] { Enemy(11, 24.8f), Enemy(12, 26.0f) }
        };
        Assert.Equal(11UL, ranker.Pick(outOfRangeToInRange, settings, preserveCurrent: false)?.ObjectId);

        // 两者都超出射程（如 25.9y vs 26.0y）：仍受滞回保护，不来回抖动。
        var bothOutOfRange = outOfRangeToInRange with
        {
            Entities = new[] { Enemy(11, 25.9f), Enemy(12, 26.0f) }
        };
        Assert.Null(ranker.Pick(bothOutOfRange, settings, preserveCurrent: false));
    }

    [Fact]
    public void FixedDutyAdmitsPartyCombatTargetWhileLocalPlayerIsOutOfCombatAndIncludesInAoeCandidates()
    {
        var npcTank = new PartyMemberSnapshot(2, 31, JobId.Warrior, 100, 10_000, 10_000, 10_000, 10_000, false)
        {
            Role = JobRole.Tank,
            IsNpcBuddy = true
        };
        var unpulledNear = Enemy(11, 4) with { InCombat = false, CurrentTargetObjectId = null };
        var npcMobA = Enemy(12, 12) with { InCombat = true, CurrentTargetObjectId = 31 };
        var npcMobB = Enemy(13, 14) with { InCombat = true, CurrentTargetObjectId = 31 };
        var npcMobC = Enemy(14, 15) with { InCombat = true, CurrentTargetObjectId = 31 };
        var ranker = new EnemyTargetRanker([]);
        var settings = new TargetSelectorSettings { Priority = TargetSelectorPriority.Nearest };

        // 本地玩家尚未进战（InCombat = false）但 NPC 队友已接敌：优先选中交战中的敌人而非更近的未开怪目标。
        var oocFrame = Frame([unpulledNear, npcMobA, npcMobB, npcMobC]) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 1, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0, InCombat = false },
            Party = new[] { npcTank },
            Encounter = default(EncounterSnapshot) with { InCombat = false, DutyState = DutyState.InProgress, IsDutyStarted = true, IsPvp = false },
            EnemyList = new(Availability.Available, ReadOnlyMemory<EnemyListEntry>.Empty)
        };
        Assert.Equal(12UL, ranker.Pick(oocFrame, settings, preserveCurrent: false)?.ObjectId);

        // 玩家进战但尚未给整波怪建立仇恨（EnemyList 仍空）：与小队交战中的未入表敌人纳入 AoE 候选，使 AoE 评估生效。
        var combatFrame = oocFrame with
        {
            Player = oocFrame.Player with { InCombat = true },
            CurrentTarget = new(12),
            Encounter = oocFrame.Encounter with { InCombat = true }
        };
        var provider = new AoeProvider(13);
        _ = ranker.Pick(new TargetRankRequest(in combatFrame, settings, false) { AoeProvider = provider, Epoch = 7 }, out var advice, out _);
        Assert.Equal(1, provider.Calls);
        Assert.Equal(new ulong[] { 12, 13, 14 }, provider.CandidateIds);
        Assert.True(advice.IsValid);
        Assert.Equal(13UL, advice.ObjectId);
    }

    [Fact]
    public void ProgrammaticSwitchGraceWindowIgnoresClientReflectionLagAndExternalSuspendPausesSwitching()
    {
        ulong? liveTarget = 11;
        var setCalls = 0;
        var stubTargets = DispatchProxyStub.Create<IMemApiTarget>((method, args) =>
        {
            if (method.Name == nameof(IMemApiTarget.TrySetHostileTarget))
            {
                setCalls++;
                return true;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });
        var configuration = new Configuration
        {
            TargetSelector = new() { Enabled = true, Priority = TargetSelectorPriority.Nearest }
        };
        var selector = new TargetSelectorService(configuration, stubTargets, []);

        CombatFrame BuildFrame(long nowMs, ulong? currentTarget, params EntitySnapshot[] entities) =>
            Frame(entities, entities.Select(static e => e.ObjectId).ToArray()) with
            {
                Header = new CombatFrameHeader(nowMs, 70, 1),
                CurrentTarget = new(currentTarget),
                Encounter = default(EncounterSnapshot) with { InCombat = true, DutyState = DutyState.InProgress, IsDutyStarted = true, IsPvp = false }
            };

        // t=1000：从 11（10y）切到 12（3y），记录程序化切目标宽限窗 [1000, 1100]。
        Assert.True(selector.TrySelectTarget(BuildFrame(1_000, liveTarget, Enemy(11, 10), Enemy(12, 3)), out var selected));
        Assert.Equal(12UL, selected);
        Assert.Equal(1, setCalls);

        // t=1008（客户端尚未回写，仍报旧目标 11）：不应误判为玩家手动切目标，也不应绕过 150ms 节流再次切目标。
        Assert.False(selector.TrySelectTarget(BuildFrame(1_008, 11, Enemy(11, 10), Enemy(12, 3), Enemy(13, 1)), out _));
        Assert.Equal(1, setCalls);

        // t=1016（客户端已回写为 12）：宽限窗正常结束，节流窗仍保持至 t=1150。
        Assert.False(selector.TrySelectTarget(BuildFrame(1_016, 12, Enemy(11, 10), Enemy(12, 3), Enemy(13, 1)), out _));
        Assert.Equal(1, setCalls);

        // 外部流程暂停自动选敌：不改动用户设置 Enabled，但阻止自动切目标；恢复后立刻允许切换。
        selector.SetExternalSuspendAutoTarget(true);
        Assert.True(configuration.TargetSelector.Enabled);
        Assert.True(selector.IsExternalAutoTargetSuspended);
        Assert.False(selector.TrySelectTarget(BuildFrame(1_200, 12, Enemy(11, 10), Enemy(12, 3), Enemy(13, 1)), out _));
        Assert.Equal(1, setCalls);

        selector.SetExternalSuspendAutoTarget(false);
        Assert.False(selector.IsExternalAutoTargetSuspended);
        Assert.True(selector.TrySelectTarget(BuildFrame(1_216, 12, Enemy(11, 10), Enemy(12, 3), Enemy(13, 1)), out var resumed));
        Assert.Equal(13UL, resumed);
        Assert.Equal(2, setCalls);
    }

    [Theory]
    [InlineData("dead")]
    [InlineData("oneHp")]
    [InlineData("untargetable")]
    [InlineData("invincible")]
    [InlineData("ignore")]
    [InlineData("blocked")]
    [InlineData("outOfRange")]
    [InlineData("dutyVeto")]
    public void TimelineRequestRechecksCurrentTargetBeforeExpiry(string reason)
    {
        var selector = CreateTimelineSelector();
        var enemy = Enemy(12, 15) with { DataId = 18671 };
        var aoe = reason is "outOfRange" or "dutyVeto" ? new AoeProvider(13) : null;
        Assert.False(selector.TrySelectTarget(TimelineFrame(1000, 11, enemy), out _));
        selector.SetTimelineRequestedTarget(12, expiresAtMs: 1500);
        Assert.True(selector.TrySelectTarget(TimelineFrame(1010, 11, enemy), out var picked));
        Assert.Equal(12UL, picked);
        Assert.False(selector.TrySelectTarget(TimelineFrame(1020, 12, enemy), aoe, 1, out _, out var advice));
        if (aoe is not null)
            Assert.Equal(13UL, advice.ObjectId);

        var changed = reason switch
        {
            "dead" => enemy with { IsDead = true },
            "oneHp" => enemy with { CurrentHp = 1 },
            "untargetable" => enemy with { IsTargetable = false },
            "invincible" => enemy with { IsInvincible = true },
            "ignore" => enemy with { HasIgnoreMarker = true },
            "outOfRange" => enemy with { PositionYalms = new Vector3(31, 0, 0) },
            _ => enemy
        };
        var frame = TimelineFrame(1030, 12, changed, reason == "dutyVeto" ? 4560u : 4559u);
        if (reason == "blocked")
            frame = frame with { BlockedTargets = new BlockedTarget[] { new(12, 1040) } };
        Assert.True(selector.TrySelectTarget(frame, aoe, 1, out picked, out advice));
        Assert.Equal(11UL, picked);
        if (aoe is not null)
            Assert.Equal(13UL, advice.ObjectId);

        Assert.True(selector.TrySelectTarget(TimelineFrame(1040, 11, enemy), out picked));
        Assert.Equal(12UL, picked);
        Assert.True(selector.TrySelectTarget(TimelineFrame(1500, 12, enemy), out picked));
        Assert.Equal(11UL, picked);
    }

    [Fact]
    public void TimelineRequestRespectsDutyVetoAndCanSelectAnEligibleMechanicDuringSuspension()
    {
        var selector = CreateTimelineSelector();
        var enemy = Enemy(12, 15) with { DataId = 18671 };
        Assert.False(selector.TrySelectTarget(TimelineFrame(1000, 11, enemy), out _));
        selector.SetTimelineAutoTargetSuspended(true, phaseBound: true);
        selector.SetTimelineRequestedTarget(12, expiresAtMs: 1500);
        Assert.False(selector.TrySelectTarget(TimelineFrame(1010, 11, enemy, 4560), out _));

        var mechanic = Enemy(14, 9) with { Category = CombatEntityCategory.Friendly, IsHostile = false };
        selector.SetTimelineRequestedTarget(14, expiresAtMs: 1500);
        Assert.True(selector.TrySelectTarget(TimelineFrame(1020, 11, mechanic), out var picked));
        Assert.Equal(14UL, picked);
        Assert.False(selector.TrySelectTarget(TimelineFrame(1030, 14, mechanic with { IsInvincible = true }), out _));
    }

    [Theory]
    [InlineData(11UL)]
    [InlineData(13UL)]
    public void MesoTerminalReplacementTakesPriorityOverAnActiveTimelineRequest(ulong requested)
    {
        var selector = CreateTimelineSelector(keepCurrent: true);
        var boss = Enemy(11, 10) with { DataId = 18579 };
        var add = Enemy(12, 20) with { DataId = 18642, InCombat = false };
        var frame = Frame([boss, add, Enemy(13, 7)], 11, 13) with
        {
            Header = new CombatFrameHeader(1000, 1292, 1),
            Encounter = default(EncounterSnapshot) with { ContentId = 1028, InCombat = true, DutyState = DutyState.InProgress, IsPvp = false },
            CurrentTarget = new(11),
            Statuses = new StatusSnapshot[] { new(1, 4545, null, 180_000, null) }
        };
        var initial = frame with { Header = new CombatFrameHeader(800, 1292, 1), Entities = new[] { boss, Enemy(13, 7) } };
        Assert.False(selector.TrySelectTarget(initial, out _));
        selector.SetTimelineRequestedTarget(requested, expiresAtMs: 1500);
        Assert.True(selector.TrySelectTarget(frame, out var picked));
        Assert.Equal(12UL, picked);
    }

    [Fact]
    public void ExplicitDutyRulePriorityOutranksStatusMatchedAndTimelineFocusBoosts()
    {
        var targetA = Enemy(11, 5) with { DataId = 1101 };
        var targetB = Enemy(12, 10) with { DataId = 1102 };
        var targetC = Enemy(13, 12) with { DataId = 1102 };
        var frame = Frame([targetA, targetB, targetC], 11, 12, 13) with
        {
            Encounter = default(EncounterSnapshot) with { InCombat = true, DutyState = DutyState.InProgress, CombatElapsedMs = 30_000 },
            CurrentTarget = new(11)
        };
        var settings = new TargetSelectorSettings { Priority = TargetSelectorPriority.Nearest };
        var preferred = new HashSet<ulong> { 11 };
        TimelineTarget[] focusA = [new("focus_a", 1101, TimelineTargetRole.Focus, 0, null, [])];

        // 显式副本规则给予 targetB/targetC +1（targetA 为 0）：即使 targetA 同时有 StatusMatched(+200) 和 Focus(+100)，
        // 仍选更近的 targetB (12) 且 AoE 候选仅含 [12, 13]。
        var dutyRanker = new EnemyTargetRanker([new Rule(70, 1102, 1)]);
        var aoe = new AoeProvider(13);
        var picked = dutyRanker.Pick(new TargetRankRequest(in frame, settings, false)
        {
            AoeProvider = aoe,
            Epoch = 1,
            TimelineTargets = focusA,
            PreferredTargets = preferred
        }, out _, out _);
        Assert.Equal(12UL, picked?.ObjectId);
        Assert.Equal(new ulong[] { 12, 13 }, aoe.CandidateIds);

        // 无显式副本规则优先差异（均返回 0）：StatusMatched 仍严格高于 TimelineFocus。
        var neutralRanker = new EnemyTargetRanker([new Rule(70, 1102, 0)]);
        TimelineTarget[] focusB = [new("focus_b", 1102, TimelineTargetRole.Focus, 0, null, [])];
        var preferredPair = new HashSet<ulong> { 11, 14 };
        var targetD = Enemy(14, 14) with { DataId = 1103 };
        var neutralFrame = Frame([targetA, targetB, targetD], 11, 12, 14) with
        {
            Encounter = default(EncounterSnapshot) with { InCombat = true, DutyState = DutyState.InProgress, CombatElapsedMs = 30_000 },
            CurrentTarget = new(11)
        };
        var pickedNeutral = neutralRanker.Pick(new TargetRankRequest(in neutralFrame, settings, false)
        {
            AoeProvider = aoe,
            Epoch = 2,
            TimelineTargets = focusB,
            PreferredTargets = preferredPair
        }, out _, out _);
        Assert.Null(pickedNeutral); // 当前已选中 targetA (11)，因 +200 > +100 保留 11
        Assert.Equal(new ulong[] { 11, 14 }, aoe.CandidateIds);
    }

    private static TargetSelectorService CreateTimelineSelector(bool keepCurrent = false)
    {
        var targets = DispatchProxyStub.Create<IMemApiTarget>((method, _) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) => true,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var configuration = new Configuration
        {
            TargetSelector = new() { Enabled = true, KeepCurrentTarget = keepCurrent, Priority = TargetSelectorPriority.Nearest, ExcludeIgnoreMarkedTargets = true }
        };
        return new TargetSelectorService(configuration, targets,
            [BuiltInDutyTargetRuleCatalog.CreatePilgrimsTraverse(), BuiltInDutyTargetRuleCatalog.CreateMesoTerminal()]);
    }

    private static CombatFrame TimelineFrame(long now, ulong current, EntitySnapshot requested, uint status = 4559) =>
        Frame([Enemy(11, 1), requested, Enemy(13, 7)], 11, requested.ObjectId, 13) with
        {
            Header = new CombatFrameHeader(now, 1311, 1),
            Encounter = default(EncounterSnapshot) with { ContentId = 1063, InCombat = true, DutyState = DutyState.InProgress, IsPvp = false },
            CurrentTarget = new(current),
            Statuses = new StatusSnapshot[] { new(1, status, null, 180_000, null) }
        };

    private static CombatFrame Frame(EntitySnapshot[] entities, params ulong[] listed) => new()
    {
        Header = new CombatFrameHeader(1_000, 70, 1),
        Player = default(PlayerSnapshot) with { ObjectId = 1, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0 },
        Entities = entities,
        Encounter = default(EncounterSnapshot) with { InCombat = true },
        EnemyList = new(Availability.Available, listed.Select(id => new EnemyListEntry(id, 0)).ToArray())
    };

    internal static EntitySnapshot Enemy(ulong id, float distance, uint hp = 100, uint maxHp = 100) => new()
    {
        ObjectId = id,
        DataId = (uint)id,
        Category = CombatEntityCategory.Hostile,
        PositionYalms = new Vector3(distance, 0, 0),
        HitboxRadiusYalms = 0,
        IsHostile = true,
        IsDead = false,
        IsTargetable = true,
        InCombat = true,
        CurrentHp = hp,
        MaxHp = maxHp
    };

    // 测试规则按敌人种类给出相对优先级。
    private sealed record Rule(uint TerritoryId, uint DataId, int? Result) : IDutyTargetRule
    {
        public IReadOnlyCollection<uint> TerritoryIds { get; } = [TerritoryId];

        public int? GetPriority(in CombatFrame frame, in EntitySnapshot candidate) => candidate.DataId == DataId ? Result : 0;
    }

    // 记录回调边界上的借用数据，单元测试只保存值的副本。
    private sealed class AoeProvider(ulong target) : IAoeTargetingProvider
    {
        public ulong Target { get; set; } = target;
        public int Calls { get; private set; }
        public long Epoch { get; private set; }
        public ulong[] CandidateIds { get; private set; } = [];
        public ulong[] EnemyIds { get; private set; } = [];
        public ulong[] ExcludedIds { get; private set; } = [];
        public AoeTargetingDecision SelectAoeTarget(in CombatFrame frame, AoeTargetingContext targets, long epoch)
        {
            Calls++;
            Epoch = epoch;
            CandidateIds = targets.Candidates.ToArray().Select(e => e.Entity.ObjectId).ToArray();
            EnemyIds = targets.Enemies.ToArray().Select(e => e.ObjectId).ToArray();
            ExcludedIds = targets.ExcludedEnemies.ToArray().Select(e => e.ObjectId).ToArray();
            return new(Target, new("test.aoe"), 300, 3);
        }
    }
}
