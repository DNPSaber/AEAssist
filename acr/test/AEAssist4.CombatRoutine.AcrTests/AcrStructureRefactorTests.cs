using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Dragoon;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Jobs.Paladin;
using AEAssist4.Jobs.Pictomancer;
using AEAssist4.Jobs.Warrior;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证公共重构原语与跨职业共享契约的行为正确性。</summary>
public sealed class AcrStructureRefactorTests
{
    private const ulong PlayerId = 1;
    private const ulong PrimaryEnemyId = 10;

    private sealed class RecordingNamedSink : INamedValueSink
    {
        private readonly Dictionary<string, SettingValue> _values = new(StringComparer.Ordinal);

        public void SetFact(string name, SettingValue value) => _values[name] = value;

        public bool TryGet(string name, out SettingValue value) => _values.TryGetValue(name, out value);
    }

    private sealed class CountingCombatFrame(CombatFrame inner) : ICombatFrame
    {
        public int EntitiesReads { get; private set; }
        public int StatusesReads { get; private set; }

        public CombatFrameHeader Header => inner.Header;
        public PlayerSnapshot Player => inner.Player;
        public CurrentTargetSnapshot CurrentTarget => inner.CurrentTarget;
        public ReadOnlyMemory<PartyMemberSnapshot> Party => inner.Party;

        public ReadOnlyMemory<EntitySnapshot> Entities
        {
            get
            {
                EntitiesReads++;
                return inner.Entities;
            }
        }

        public ReadOnlyMemory<StatusSnapshot> Statuses
        {
            get
            {
                StatusesReads++;
                return inner.Statuses;
            }
        }

        public JobGaugePayload? JobGauge => inner.JobGauge;
        public ReadOnlyMemory<ActionStateSnapshot> ActionStates => inner.ActionStates;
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
        public bool HoldCasts => inner.HoldCasts;
        public bool? IsActionTargetReachable(ActionCatalogKey actionKey, ulong targetObjectId) => true;
    }

    [Fact]
    public void CallbackContextTrySetFactHandlesMissingAndAttachedSink()
    {
        var detached = new ResolverContext(1, default);
        Assert.False(detached.TrySetFact("flag", SettingValue.FromBool(true)));
        Assert.False(((ICallbackContext)detached).TrySetFact("flag", SettingValue.FromBool(true)));
        Assert.Throws<InvalidOperationException>(() => detached.SetFact("flag", SettingValue.FromBool(true)));

        var sink = new RecordingNamedSink();
        var attached = new ResolverContext(1, default, named: sink);
        Assert.True(attached.TrySetFact("flag", SettingValue.FromBool(true)));
        Assert.True(sink.TryGet("flag", out var stored));
        Assert.True(stored.Bool);
    }

    [Fact]
    public void FrameSliceMemoAndFrameMemoCacheWithinFrameAndInvalidateOnIdentityOrKeyChange()
    {
        var entitiesA = new[] { HostileEntity(PrimaryEnemyId, new(0, 0, 4)) with { IsBoss = false, IsDummy = false } };
        var entitiesB = new[] { HostileEntity(PrimaryEnemyId, new(0, 0, 4)) with { IsBoss = false, IsDummy = false } };
        ReadOnlyMemory<EntitySnapshot> sliceA = entitiesA;
        ReadOnlyMemory<EntitySnapshot> sliceB = entitiesB;
        var header = new CombatFrameHeader(1_000, 10, 1);

        var memo = new FrameSliceMemo<EntitySnapshot, int>();
        Assert.False(memo.TryGet(in header, sliceA, 7, 9, out _));
        Assert.Equal(42, memo.Store(in header, sliceA, 42, 7, 9));

        Assert.True(memo.TryGet(in header, sliceA, 7, 9, out var hit));
        Assert.Equal(42, hit);

        Assert.False(memo.TryGet(header with { SampledAtMs = 1_010 }, sliceA, 7, 9, out _));
        Assert.False(memo.TryGet(header with { RuntimeSessionId = 11 }, sliceA, 7, 9, out _));
        Assert.False(memo.TryGet(header with { SamplerGeneration = 2 }, sliceA, 7, 9, out _));
        Assert.False(memo.TryGet(in header, sliceB, 7, 9, out _));
        Assert.False(memo.TryGet(in header, sliceA, 8, 9, out _));
        Assert.False(memo.TryGet(in header, sliceA, 7, 10, out _));

        memo.Reset();
        Assert.False(memo.TryGet(in header, sliceA, 7, 9, out _));

        var statuses = new[] { new StatusSnapshot(PlayerId, 141, 20, 14_000, 1) };
        var baseFrame = BaseFrame() with
        {
            Header = header,
            Encounter = BaseEncounter() with { IsDungeon = true, InBossBattle = false },
            Entities = sliceA,
            Statuses = statuses,
            Party = new[] { new PartyMemberSnapshot(2, 20, JobId.Dragoon, 100, 100, 100, 10_000, 10_000, false) },
        };
        var counter = new CountingCombatFrame(baseFrame);

        var packMemo = new FrameSliceMemo<EntitySnapshot, DungeonPackMetrics>();
        var pack1 = FrameMemo.GetDungeonPack(ref packMemo, counter, in entitiesA[0]);
        var afterMiss = counter.EntitiesReads;
        var pack2 = FrameMemo.GetDungeonPack(ref packMemo, counter, in entitiesA[0]);
        Assert.Equal(pack1, pack2);
        Assert.Equal(afterMiss + 1, counter.EntitiesReads);

        var damagedTarget = entitiesA[0] with { CurrentHp = 500_000 };
        _ = FrameMemo.GetDungeonPack(ref packMemo, counter, in damagedTarget);
        Assert.Equal(afterMiss + 1 + afterMiss, counter.EntitiesReads);

        var raidMemo = new FrameSliceMemo<StatusSnapshot, long>();
        Assert.Equal(14_000, FrameMemo.GetRaidBuffRemainingMs(ref raidMemo, counter, null));
        var afterRaidMiss = counter.StatusesReads;
        Assert.Equal(14_000, FrameMemo.GetRaidBuffRemainingMs(ref raidMemo, counter, null));
        Assert.Equal(afterRaidMiss + 1, counter.StatusesReads);

        var nextFrame = new CountingCombatFrame(baseFrame with { Header = header with { SampledAtMs = 1_100 } });
        Assert.Equal(14_000, FrameMemo.GetRaidBuffRemainingMs(ref raidMemo, nextFrame, null));
        Assert.Equal(afterRaidMiss, nextFrame.StatusesReads);
    }

    [Fact]
    public void PartyBurstWindowCoversWarriorTailSamuraiPhaseAndNullBossMonkExclusionAndViperLead()
    {
        var boss = HostileEntity(PrimaryEnemyId, new(0, 0, 5)) with { IsBoss = true, IsDummy = false };
        var partyWithBuffer = new[]
        {
            new PartyMemberSnapshot(2, 20, JobId.Bard, 100, 100, 100, 10_000, 10_000, false),
        };

        // 战士 OnTimeBurstTailLimitMs = 36_000 尾部截断。
        var warriorOptions = new PartyBurstOptions(
            ExpectedBuffStartMs: 9_000,
            CarryHorizonMs: 24_000,
            TimelineSettledStartMs: 5_000,
            MinSettledWindowMs: 15_000,
            OnTimeBurstTailLimitMs: 36_000);
        var schedule = new TimelineSchedule(
            180_000,
            [],
            [],
            [],
            [
                new TimelineBurstWindow(0, 30_000, TimelineBurstMode.Allowed),
                new TimelineBurstWindow(120_000, 145_000, TimelineBurstMode.Allowed),
            ]);
        var timeline = new AcrTimelineView();
        timeline.SetSchedule(schedule);

        var warBeforeCutoff = BaseFrame() with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 10_000 },
            Party = partyWithBuffer,
        };
        var warActive = PartyBurstWindow.Read(warBeforeCutoff, boss, timeline, 10_000, inOwnBurst: true, in warriorOptions);
        Assert.Equal(15_000, warActive.RemainingMs);
        Assert.Null(warActive.ExpectedInMs);

        var warTailCutoff = warBeforeCutoff with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 26_000 },
        };
        var warAfterCutoff = PartyBurstWindow.Read(warTailCutoff, boss, timeline, 26_000, inOwnBurst: true, in warriorOptions);
        Assert.Equal(0, warAfterCutoff.RemainingMs);
        Assert.Null(warAfterCutoff.ExpectedInMs);

        // 武士 AfterFirstMinuteExpectedStartMs = 5_000 与 AllowNullBossInHighEndDuty。
        var samuraiOptions = new PartyBurstOptions(
            ExpectedBuffStartMs: 9_000,
            AfterFirstMinuteExpectedStartMs: 5_000,
            AllowNullBossInHighEndDuty: true,
            CarryHorizonMs: 15_000);
        var samFirstMinute = BaseFrame() with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 7_000, IsHighEndDuty = true },
            Party = partyWithBuffer,
        };
        var samFirst = PartyBurstWindow.Read(samFirstMinute, boss, null, 7_000, inOwnBurst: true, in samuraiOptions);
        Assert.Equal(0, samFirst.RemainingMs);
        Assert.Equal(2_000, samFirst.ExpectedInMs);

        var samTwoMinute = samFirstMinute with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 127_000, IsHighEndDuty = true },
        };
        var nullBoss = boss with { IsBoss = null };
        var samSecond = PartyBurstWindow.Read(samTwoMinute, nullBoss, null, 127_000, inOwnBurst: true, in samuraiOptions);
        Assert.Equal(18_000, samSecond.RemainingMs);
        Assert.Null(samSecond.ExpectedInMs);

        var disallowNullBoss = samuraiOptions with { AllowNullBossInHighEndDuty = false };
        Assert.Equal(default, PartyBurstWindow.Read(samTwoMinute, nullBoss, null, 127_000, inOwnBurst: true, in disallowNullBoss));

        // 武僧 ExcludePlayerSource = true 忽略自身施放的团辅状态。
        var monkOptions = new PartyBurstOptions(
            ExpectedBuffStartMs: 5_000,
            ExcludePlayerSource: true,
            CarryHorizonMs: 15_000);
        var ownBuffFrame = BaseFrame() with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 3_000 },
            Party = partyWithBuffer,
            Statuses = new[] { new StatusSnapshot(PlayerId, 1185, PlayerId, 15_000, 1) },
        };
        var monkWindow = PartyBurstWindow.Read(ownBuffFrame, boss, null, 3_000, inOwnBurst: false, in monkOptions);
        Assert.Equal(0, monkWindow.RemainingMs);
        Assert.Equal(2_000, monkWindow.ExpectedInMs);

        var teammateBuffFrame = ownBuffFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, 786, 20, 12_000, 1) },
        };
        var monkTeammate = PartyBurstWindow.Read(teammateBuffFrame, boss, null, 3_000, inOwnBurst: false, in monkOptions);
        Assert.Equal(12_000, monkTeammate.RemainingMs);

        // 蝰蛇剑士 leadMs 推算与 ExpectedWithin。
        var viperOptions = new PartyBurstOptions(
            ExpectedBuffStartMs: 5_000,
            CarryHorizonMs: 35_000,
            MinSettledWindowMs: 15_000,
            RequireOwnBurstForPhaseFallback: false);
        var viperFrame = BaseFrame() with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 1_000 },
            Party = partyWithBuffer,
        };
        var viperLead = PartyBurstWindow.Read(viperFrame, boss, null, 1_000, inOwnBurst: false, in viperOptions, leadMs: 1_500);
        Assert.Equal(0, viperLead.RemainingMs);
        Assert.Equal(2_500, viperLead.ExpectedInMs);
        Assert.True(viperLead.ExpectedWithin(2_500));
        Assert.False(viperLead.ExpectedWithin(2_499));
    }

    [Fact]
    public void PartyBurstWindowAssumesStandardRaidBuffsOnlyForSoloHighEndAndFallsBackToTimeline()
    {
        var dummy = HostileEntity(PrimaryEnemyId, new(0, 0, 5)) with { IsBoss = false, IsDummy = true };
        var soloParty = new[]
        {
            new PartyMemberSnapshot(1, PlayerId, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false),
        };
        var strictOptions = new PartyBurstOptions(
            ExpectedBuffStartMs: 5_000,
            ReactiveBurstEndMs: 25_000,
            CarryHorizonMs: 15_000,
            RequireOwnBurstForPhaseFallback: true);

        // (a) 单人高难木桩：仅在显式 HighEnd 模式或 7.0 木桩讨伐战（1191）下按标准 120s 周期提供倒计时与爆发窗。
        var soloAutoNonSss = BaseFrame() with
        {
            Player = BasePlayer(JobId.Warrior, 100),
            Encounter = BaseEncounter() with { CombatElapsedMs = 2_000, IsHighEndDuty = true },
            Party = soloParty,
        };
        Assert.Equal(default, PartyBurstWindow.Read(soloAutoNonSss, dummy, null, 2_000, inOwnBurst: false, in strictOptions));

        var soloHighEndPreBurst = soloAutoNonSss with
        {
            Encounter = soloAutoNonSss.Encounter with { DutyMode = CombatDutyMode.HighEnd },
        };
        var preBurst = PartyBurstWindow.Read(soloHighEndPreBurst, dummy, null, 2_000, inOwnBurst: false, in strictOptions);
        Assert.Equal(0, preBurst.RemainingMs);
        Assert.Equal(3_000, preBurst.ExpectedInMs);

        var soloHighEndInBurst = soloHighEndPreBurst with
        {
            Encounter = soloHighEndPreBurst.Encounter with { CombatElapsedMs = 10_000 },
        };
        var inBurst = PartyBurstWindow.Read(soloHighEndInBurst, dummy, null, 10_000, inOwnBurst: false, in strictOptions);
        Assert.Equal(15_000, inBurst.RemainingMs);
        Assert.Null(inBurst.ExpectedInMs);

        var stoneSkySeaPreBurst = soloAutoNonSss with
        {
            Header = soloAutoNonSss.Header with { TerritoryId = 1191 },
        };
        var sssPreBurst = PartyBurstWindow.Read(stoneSkySeaPreBurst, dummy, null, 2_000, inOwnBurst: false, in strictOptions);
        Assert.Equal(0, sssPreBurst.RemainingMs);
        Assert.Equal(3_000, sssPreBurst.ExpectedInMs);

        var stoneSkySeaInBurst = stoneSkySeaPreBurst with
        {
            Encounter = stoneSkySeaPreBurst.Encounter with { CombatElapsedMs = 10_000 },
        };
        var sssInBurst = PartyBurstWindow.Read(stoneSkySeaInBurst, dummy, null, 10_000, inOwnBurst: false, in strictOptions);
        Assert.Equal(15_000, sssInBurst.RemainingMs);
        Assert.Null(sssInBurst.ExpectedInMs);

        // (b) 单人日常木桩无团辅队友时返回 default。
        var soloCasual = soloHighEndInBurst with
        {
            Encounter = soloHighEndInBurst.Encounter with { IsHighEndDuty = false },
        };
        Assert.Equal(default, PartyBurstWindow.Read(soloCasual, dummy, null, 10_000, inOwnBurst: false, in strictOptions));

        // (c) 8 人高难小队若全队无团辅职业仍返回 default。
        var eightManNoBufferParty = new[]
        {
            new PartyMemberSnapshot(1, PlayerId, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false),
            new PartyMemberSnapshot(2, 20, JobId.Paladin, 100, 100, 100, 10_000, 10_000, false),
            new PartyMemberSnapshot(3, 21, JobId.WhiteMage, 100, 100, 100, 10_000, 10_000, false),
            new PartyMemberSnapshot(4, 22, JobId.Sage, 100, 100, 100, 10_000, 10_000, false),
            new PartyMemberSnapshot(5, 23, JobId.Samurai, 100, 100, 100, 10_000, 10_000, false),
            new PartyMemberSnapshot(6, 24, JobId.Viper, 100, 100, 100, 10_000, 10_000, false),
            new PartyMemberSnapshot(7, 25, JobId.Machinist, 100, 100, 100, 10_000, 10_000, false),
            new PartyMemberSnapshot(8, 26, JobId.BlackMage, 100, 100, 100, 10_000, 10_000, false),
        };
        var eightManNoBufferFrame = soloHighEndInBurst with { Party = eightManNoBufferParty };
        Assert.Equal(default, PartyBurstWindow.Read(eightManNoBufferFrame, dummy, null, 10_000, inOwnBurst: true, in strictOptions));

        // (d) 单人无团辅队友但存在时间轴爆发窗时，沿用时间轴爆发窗。
        var schedule = new TimelineSchedule(
            180_000,
            [],
            [],
            [],
            [
                new TimelineBurstWindow(60_000, 80_000, TimelineBurstMode.Allowed),
            ]);
        var timeline = new AcrTimelineView();
        timeline.SetSchedule(schedule);

        var timelineBeforeBurst = soloCasual with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 50_000, IsHighEndDuty = false },
        };
        var timelineExpected = PartyBurstWindow.Read(timelineBeforeBurst, dummy, timeline, 50_000, inOwnBurst: false, in strictOptions);
        Assert.Equal(0, timelineExpected.RemainingMs);
        Assert.Equal(10_000, timelineExpected.ExpectedInMs);

        var timelineInsideBurst = soloCasual with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 65_000, IsHighEndDuty = false },
        };
        var timelineActive = PartyBurstWindow.Read(timelineInsideBurst, dummy, timeline, 65_000, inOwnBurst: false, in strictOptions);
        Assert.Equal(15_000, timelineActive.RemainingMs);
        Assert.Null(timelineActive.ExpectedInMs);
    }

    [Fact]
    public void TankDungeonEnmityHandlesPullProvokeDebounceAndPaladinPassageHold()
    {
        var warSpec = new TankEnmitySpec(
            JobId.Warrior,
            1,
            100,
            "auto-pull",
            WarriorActions.HeavySwing,
            WarriorActions.Tomahawk,
            WarriorJobFacts.TomahawkLevel,
            WarriorActions.Overpower,
            WarriorActions.Tempest,
            WarriorActions.Provoke,
            WarriorJobFacts.MeleeRange,
            WarriorJobFacts.RangedReach,
            WarriorJobFacts.ProvokeRange,
            WarriorJobFacts.CircleRadius,
            static (entry, id) => WarriorActions.Accepts(in entry, id));

        var settings = new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-pull"] = SettingValue.FromBool(true),
        };
        var context = new ResolverContext(1, default, settings);

        var farUntapped = HostileEntity(20, new(0, 0, 12)) with { IsBoss = false, IsDummy = false, InCombat = false };
        var pullFrame = BaseFrame() with
        {
            Header = new(5_000, 1, 1),
            Player = BasePlayer(JobId.Warrior, 100),
            Encounter = BaseEncounter() with { IsDungeon = true, IsDutyStarted = true, InBossBattle = false, IsHighEndDuty = false },
            ExecutionWindow = OpenWindow(),
            Entities = new[] { farUntapped },
            CurrentTarget = new(farUntapped.ObjectId),
            ActionStates = new[]
            {
                ReadyState(WarriorActions.Overpower, WarriorActions.Overpower.CanonicalId),
                ReadyState(WarriorActions.Tomahawk, WarriorActions.Tomahawk.CanonicalId),
                ReadyState(WarriorActions.HeavySwing, WarriorActions.HeavySwing.CanonicalId),
                ReadyState(WarriorActions.Provoke, WarriorActions.Provoke.CanonicalId),
            },
        };
        var pullCounter = new CountingCombatFrame(pullFrame);
        var pullResult = TankDungeonEnmity.Pull(pullCounter, context, in warSpec);
        Assert.Equal(ResolverOutcome.Execute, pullResult.Outcome);
        Assert.Equal(WarriorActions.Tomahawk.Key, pullResult.Intent.ActionKey);

        // 挑衅 650ms 防抖：近期刚交过飞斧或扇形/圆形 AoE 时跳过，超过 650ms 后正常补挑衅。
        var looseTrash = HostileEntity(21, new(0, 0, 4)) with { IsBoss = false, IsDummy = false, InCombat = true };
        var enemyList = new EnemyListSnapshot(Availability.Available, new[] { new EnemyListEntry(looseTrash.ObjectId, 100) { HasTopEnmity = false } });
        var recentThrowFrame = pullFrame with
        {
            Entities = new[] { looseTrash },
            EnemyList = enemyList,
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(1, new(1, 1), null, WarriorActions.Tomahawk.Key, WarriorActions.Tomahawk.CanonicalId,
                    PlayerId, looseTrash.ObjectId, null, 4_500, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.ActionEffect),
            }),
        };
        Assert.Equal(ResolverOutcome.NoDecision,
            TankDungeonEnmity.Ogcd(new CountingCombatFrame(recentThrowFrame), context, in warSpec).Outcome);

        var recentAreaFrame = recentThrowFrame with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(2, new(1, 1), null, WarriorActions.Overpower.Key, WarriorActions.Overpower.CanonicalId,
                    PlayerId, PlayerId, null, 4_500, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.ActionEffect),
            }),
        };
        Assert.Equal(ResolverOutcome.NoDecision,
            TankDungeonEnmity.Ogcd(new CountingCombatFrame(recentAreaFrame), context, in warSpec).Outcome);

        var expiredDebounceFrame = recentThrowFrame with { Header = new(5_200, 1, 1) };
        var provokeResult = TankDungeonEnmity.Ogcd(new CountingCombatFrame(expiredDebounceFrame), context, in warSpec);
        Assert.Equal(ResolverOutcome.Execute, provokeResult.Outcome);
        Assert.Equal(WarriorActions.Provoke.Key, provokeResult.Intent.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(looseTrash.ObjectId), provokeResult.Intent.Target);

        // 骑士武装戍卫引导锁在 Pull/Gcd/Ogcd/IdleOgcd 全 lane 保持 StopLane。
        var pldSpec = new TankEnmitySpec(
            JobId.Paladin,
            1,
            100,
            "auto-pull",
            PaladinActions.FastBlade,
            PaladinActions.ShieldLob,
            PaladinJobFacts.ShieldLobLevel,
            PaladinActions.TotalEclipse,
            PaladinActions.Prominence,
            PaladinActions.Provoke,
            PaladinJobFacts.MeleeRange,
            PaladinJobFacts.RangedReach,
            PaladinJobFacts.ProvokeRange,
            PaladinJobFacts.CircleRadius,
            static (entry, id) => PaladinActions.Accepts(in entry, id),
            ChannelGuardStatusId: PaladinJobFacts.PassageOfArmsStatus);
        var passageFrame = new CountingCombatFrame(expiredDebounceFrame with
        {
            Player = BasePlayer(JobId.Paladin, 100),
            ExecutionWindow = OpenWindow() with { CanSubmitOgcd = false },
            Statuses = new[] { new StatusSnapshot(PlayerId, PaladinJobFacts.PassageOfArmsStatus, PlayerId, 12_000, 1) },
        });
        Assert.Equal(ResolverOutcome.StopLane, TankDungeonEnmity.Pull(passageFrame, context, in pldSpec).Outcome);
        Assert.Equal(ResolverOutcome.StopLane, TankDungeonEnmity.Gcd(passageFrame, context, in pldSpec).Outcome);
        Assert.Equal(ResolverOutcome.StopLane, TankDungeonEnmity.Ogcd(passageFrame, context, in pldSpec).Outcome);
        Assert.Equal(ResolverOutcome.StopLane, TankDungeonEnmity.IdleOgcd(passageFrame, context, in pldSpec).Outcome);
    }

    [Fact]
    public void HealerPartySnapshotFiltersLivingDeadPrioritizesWalkingDeadAndFindsBestCenter()
    {
        var snapshot = new HealerPartySnapshot(30f);

        var livingDeadFrame = BaseFrame() with
        {
            Player = BasePlayer(JobId.WhiteMage, 100) with { Role = JobRole.Healer, CurrentHp = 90_000, MaxHp = 100_000 },
            Party = new[]
            {
                Ally(20, JobId.DarkKnight, JobRole.Tank, 10_000, 100_000, new(2, 0, 0)),
                Ally(21, JobId.Warrior, JobRole.Tank, 40_000, 100_000, new(10, 0, 0)),
                Ally(22, JobId.Dragoon, JobRole.MeleeDps, 30_000, 100_000, new(11, 0, 0)),
                Ally(23, JobId.Bard, JobRole.RangedDps, 50_000, 100_000, new(12, 0, 0)),
            },
            Statuses = new[]
            {
                new StatusSnapshot(20, HealerStatusQuery.DarkKnightLivingDeadStatus, 20, 6_000, 1),
            },
        };
        snapshot.Refresh(livingDeadFrame);

        Assert.Equal(20ul, snapshot.Lowest?.Id);
        Assert.Equal(22ul, snapshot.LowestWithoutLivingDead?.Id);
        Assert.Equal(22ul, snapshot.LowestExcludingOnlyLivingDead?.Id);
        Assert.Equal(21ul, snapshot.LowestTank?.Id);
        Assert.Null(snapshot.WalkingDead);

        // 存在 2 名死而不僵时优先剩余时间更短者；BestCenter 选覆盖最多伤员的中心队员。
        var walkingDeadFrame = livingDeadFrame with
        {
            Header = new(2_000, 1, 1),
            Statuses = new[]
            {
                new StatusSnapshot(20, HealerStatusQuery.DarkKnightWalkingDeadStatus, 20, 5_000, 1),
                new StatusSnapshot(21, HealerStatusQuery.DarkKnightWalkingDeadStatus, 21, 2_000, 1),
            },
        };
        snapshot.Refresh(walkingDeadFrame);

        Assert.Equal(21ul, snapshot.WalkingDead?.Id);
        Assert.Equal(20ul, snapshot.LowestExcludingOnlyLivingDead?.Id);
        Assert.Equal(22ul, snapshot.LowestWithoutLivingDead?.Id);
        Assert.Equal(20ul, snapshot.LowestTank?.Id);

        var center = snapshot.BestCenter(radius: 3f, hp: 60, minimumHits: 3);
        Assert.NotNull(center);
        Assert.InRange(center.Value.Id, 21ul, 23ul);
        Assert.Null(snapshot.BestCenter(radius: 3f, hp: 60, minimumHits: 4));
    }

    [Fact]
    public void AcrDebugMonitorDeduplicatesObserveRespectsPauseAndResets()
    {
        var monitor = new AcrDebugMonitor<int>(traceCapacity: 4);
        var frame1 = BaseFrame() with { Header = new(1_000, 1, 1) };
        var frame2 = BaseFrame() with { Header = new(1_100, 1, 1) };
        var calls = 0;

        monitor.Observe(frame1, _ => ++calls);
        monitor.Observe(frame1, _ => ++calls);
        Assert.Equal(1, calls);
        Assert.Equal(1, monitor.Metrics);

        monitor.Observe(frame2, _ => ++calls);
        Assert.Equal(2, calls);
        Assert.Equal(2, monitor.Metrics);

        var exec = ResolverResult.Execute(IntentBuild.Gcd(MachinistActions.Split.Key).Intent);
        monitor.Record(1_000, ResolverLane.Gcd, "rule-1", in exec);
        monitor.Record(1_050, ResolverLane.Ogcd, "rule-ignore", ResolverResult.NoDecision);
        monitor.TraceCapturePaused = true;
        monitor.Record(1_100, ResolverLane.Gcd, "rule-paused", in exec);
        monitor.TraceCapturePaused = false;

        Assert.Equal(1, monitor.Trace.Count);
        Assert.True(monitor.Trace.TryGetLatest(out var latest));
        Assert.Equal("rule-1", latest.RuleId);

        monitor.Reset();
        Assert.Equal(0, monitor.Metrics);
        Assert.Equal(0, monitor.Trace.Count);

        monitor.Observe(frame2, _ => ++calls);
        Assert.Equal(3, calls);
    }

    [Fact]
    public void MachinistActionsCatalogAndAcceptsMatchJobFacts()
    {
        Assert.Equal(24, MachinistActions.Catalog.Entries.Count);
        Assert.True(MachinistActions.Catalog.TryGetEntry(MachinistActions.Potion.Key, out _));
        Assert.True(MachinistActions.Catalog.TryGetEntry(MachinistActions.Drill.Key, out var drill));
        Assert.Equal(MachinistJobFacts.Drill, drill.CanonicalId);

        Assert.True(MachinistActions.Accepts(MachinistActions.Split, MachinistJobFacts.SplitShot));
        Assert.True(MachinistActions.Accepts(MachinistActions.Split, MachinistJobFacts.HeatedSplitShot));
        Assert.True(MachinistActions.Accepts(MachinistActions.Anchor, MachinistJobFacts.AirAnchor));
        Assert.True(MachinistActions.Accepts(MachinistActions.HeatShot, MachinistJobFacts.BlazingShot));
        Assert.True(MachinistActions.Accepts(MachinistActions.Spread, MachinistJobFacts.Scattergun));
        Assert.True(MachinistActions.Accepts(MachinistActions.Robot, MachinistJobFacts.AutomatonQueen));
        Assert.True(MachinistActions.Accepts(MachinistActions.Gauss, MachinistJobFacts.DoubleCheck));
        Assert.True(MachinistActions.Accepts(MachinistActions.Ricochet, MachinistJobFacts.Checkmate));
        Assert.False(MachinistActions.Accepts(MachinistActions.Split, MachinistJobFacts.HeatedSlugShot));
        Assert.False(MachinistActions.Accepts(MachinistActions.Robot, MachinistJobFacts.Wildfire));
    }

    [Fact]
    public void PictomancerOpenerPaintsCreatureAndWeaponMotifsDuringCountdownWhenAoeDisabled()
    {
        var assemblyPath = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", "PictomancerAI", "PictomancerAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var frozen = package.CreateRotation(info.RotationId).Freeze();

        var opener = Assert.Single(frozen.Plans);
        var settings = new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-paint"] = SettingValue.FromBool(true),
            ["countdown-pull"] = SettingValue.FromBool(true),
        };

        var creatureFrame = BuildPictomancerCountdownFrame(
            frozen.ActionCatalog,
            new PictomancerGauge(0, 0, PictomancerCanvasFlags.None, PictomancerCreatureFlags.None),
            aoeDisabled: true);
        var creatureStep = opener.Callback!(
            creatureFrame,
            new PlanContext(1, default, new ActivationId(1), "paint-creature", PlanPreviousOutcome.None, 0, settings));
        Assert.Equal(PlanStepOutcome.Execute, creatureStep.Outcome);
        Assert.Equal(PictomancerActions.PomMotif.Key, creatureStep.Intent.ActionKey);

        var weaponFrame = BuildPictomancerCountdownFrame(
            frozen.ActionCatalog,
            new PictomancerGauge(0, 0, PictomancerCanvasFlags.Pom, PictomancerCreatureFlags.None),
            aoeDisabled: true);
        var weaponStep = opener.Callback!(
            weaponFrame,
            new PlanContext(1, default, new ActivationId(1), "paint-weapon", PlanPreviousOutcome.Confirmed, 0, settings));
        Assert.Equal(PlanStepOutcome.Execute, weaponStep.Outcome);
        Assert.Equal(PictomancerActions.HammerMotif.Key, weaponStep.Intent.ActionKey);
    }

    [Theory]
    [InlineData("BardAI")]
    [InlineData("MachinistAI")]
    [InlineData("PictomancerAI")]
    [InlineData("WhiteMageAI")]
    [InlineData("WarriorAI")]
    [InlineData("PaladinAI")]
    [InlineData("DarkKnightAI")]
    [InlineData("GunbreakerAI")]
    [InlineData("ScholarAI")]
    [InlineData("AstrologianAI")]
    [InlineData("SageAI")]
    [InlineData("DancerAI")]
    [InlineData("BlackMageAI")]
    [InlineData("SummonerAI")]
    [InlineData("RedMageAI")]
    [InlineData("MonkAI")]
    [InlineData("DragoonAI")]
    [InlineData("NinjaAI")]
    [InlineData("SamuraiAI")]
    [InlineData("ReaperAI")]
    [InlineData("ViperAI")]
    [InlineData("BlueMageAI")]
    [InlineData("BeastmasterAI")]
    public void AllTwentyThreeProductionAcrsConformToContextRulesAndDebugPanelParadigm(string folder)
    {
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        var assemblyPath = Path.Combine(packageDir, folder + ".dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var alc = new CollectibleAcrLoadContext(packageDir);
        FrozenRotation? frozen = null;
        try
        {
            var assembly = alc.LoadEntry(assemblyPath);
            var types = assembly.GetTypes();
            var isBard = string.Equals(folder, "BardAI", StringComparison.Ordinal);

            Assert.Contains(types, t =>
                t.IsByRefLike
                && t.Name.EndsWith("Context", StringComparison.Ordinal)
                && (isBard || !t.IsPublic));
            Assert.Contains(types, t =>
                t.IsClass && t.IsAbstract && t.IsSealed
                && t.Name.EndsWith("GcdRules", StringComparison.Ordinal)
                && (isBard || !t.IsPublic));
            Assert.Contains(types, t =>
                t.IsClass && t.IsAbstract && t.IsSealed
                && t.Name.EndsWith("OgcdRules", StringComparison.Ordinal)
                && (isBard || !t.IsPublic));

            var packageType = types.Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
            var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
            var info = Assert.Single(package.GetRotations());
            frozen = package.CreateRotation(info.RotationId).Freeze();

            Assert.Contains(frozen.StandalonePanels, p => p is PriorityDebugPanelBase);
        }
        finally
        {
            frozen?.ClearDelegates();
            alc.Unload();
        }
    }

    [Theory]
    [InlineData("WarriorAI", JobId.Warrior, JobRole.Tank, "war.")]
    [InlineData("WhiteMageAI", JobId.WhiteMage, JobRole.Healer, "whm.")]
    [InlineData("MonkAI", JobId.Monk, JobRole.MeleeDps, "mnk.")]
    [InlineData("BlackMageAI", JobId.BlackMage, JobRole.MagicDps, "blm.")]
    [InlineData("MachinistAI", JobId.Machinist, JobRole.RangedDps, "mch.")]
    public void RepresentativeConvertedAcrsRecordFineGrainedDottedRuleTraceIds(
        string folder,
        JobId job,
        JobRole role,
        string expectedPrefix)
    {
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        var assemblyPath = Path.Combine(packageDir, folder + ".dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var populateMethod = typeof(PriorityDebugPanelBase).GetMethod(
            "PopulateSnapshot",
            BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null,
            [typeof(IAcrPanelContext), typeof(PriorityDebugSnapshot)],
            modifiers: null);
        Assert.NotNull(populateMethod);

        var alc = new CollectibleAcrLoadContext(packageDir);
        FrozenRotation? frozen = null;
        try
        {
            var assembly = alc.LoadEntry(assemblyPath);
            var packageType = assembly.GetTypes()
                .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
            var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
            var info = Assert.Single(package.GetRotations());
            frozen = package.CreateRotation(info.RotationId).Freeze();

            var settings = BuildDefaultSettings(frozen.Ui);
            var frame = BuildReadyCombatFrame(job, role, frozen.ActionCatalog);

            frozen.Enter?.Invoke(new LifecycleContext(1, default, settings));
            frozen.Update?.Invoke(frame, new LifecycleContext(1, default, settings));

            var resolverCtx = new ResolverContext(1, default, settings);
            var executedGcd = false;
            foreach (var reg in frozen.Resolvers)
            {
                if (reg.Lane is not (ResolverLane.Gcd or ResolverLane.Ogcd))
                    continue;

                var result = frozen.ResolverHandlers[reg.Key](frame, resolverCtx);
                if (reg.Lane == ResolverLane.Gcd && result.Outcome == ResolverOutcome.Execute)
                    executedGcd = true;
            }

            Assert.True(executedGcd, $"Expected at least one GCD execution in 1-frame smoke for {folder}.");

            var panel = Assert.IsAssignableFrom<PriorityDebugPanelBase>(
                Assert.Single(frozen.StandalonePanels, p => p is PriorityDebugPanelBase));
            var snapshot = new PriorityDebugSnapshot(24);
            populateMethod.Invoke(panel, [new EchoPanelContext(), snapshot]);

            Assert.True(snapshot.TraceCount >= 1, $"Expected recorded trace entries for {folder}.");
            Assert.Contains(snapshot.Traces.ToArray(), e =>
                e.Lane == ResolverLane.Gcd
                && e.RuleId.StartsWith(expectedPrefix, StringComparison.Ordinal)
                && e.RuleId.Contains(".gcd.", StringComparison.Ordinal));

            foreach (ref readonly var entry in snapshot.Traces)
            {
                Assert.StartsWith(expectedPrefix, entry.RuleId, StringComparison.Ordinal);
                Assert.True(
                    entry.RuleId.Contains(".gcd.", StringComparison.Ordinal)
                    || entry.RuleId.Contains(".ogcd.", StringComparison.Ordinal),
                    $"Expected fine-grained dotted rule ID in {folder}, got '{entry.RuleId}'.");
            }
        }
        finally
        {
            frozen?.ClearDelegates();
            alc.Unload();
        }
    }

    private static CombatFrame BuildPictomancerCountdownFrame(ActionCatalog catalog, PictomancerGauge gauge, bool aoeDisabled)
    {
        var actions = new ActionStateSnapshot[catalog.Entries.Count];
        for (var i = 0; i < catalog.Entries.Count; i++)
            actions[i] = ReadyState(catalog.Entries[i], catalog.Entries[i].CanonicalId);

        return BaseFrame() with
        {
            Player = BasePlayer(JobId.Pictomancer, 100) with { Role = JobRole.MagicDps, InCombat = false },
            Encounter = BaseEncounter() with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 15_000 },
            JobGauge = new JobGaugePayload(JobGaugeKind.Pictomancer, 1, null) { Pictomancer = gauge },
            ActionStates = actions,
            ExecutionWindow = OpenWindow(),
            AoeDisabled = aoeDisabled,
        };
    }

    private static PartyMemberSnapshot Ally(ulong id, JobId job, JobRole role, uint hp, uint maxHp, Vector3 position) =>
        new(1, id, job, 100, hp, maxHp, 10_000, 10_000, false)
        {
            Role = role,
            PositionYalms = position,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
        };

    private static CombatFrame BaseFrame() => new(
        new CombatFrameHeader(1_000, 1, 1),
        BasePlayer(JobId.Machinist, 100),
        new CurrentTargetSnapshot(null),
        ReadOnlyMemory<PartyMemberSnapshot>.Empty,
        ReadOnlyMemory<EntitySnapshot>.Empty,
        ReadOnlyMemory<StatusSnapshot>.Empty,
        null,
        ReadOnlyMemory<ActionStateSnapshot>.Empty,
        BaseEncounter(),
        default,
        default,
        default,
        default,
        default);

    private static PlayerSnapshot BasePlayer(JobId job, byte level) => new(
        PlayerId, job, level, Vector3.Zero, 0, 100_000, 100_000, 10_000, 10_000,
        IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
        IsDead: false, InCombat: true, CurrentTargetObjectId: null)
    {
        HitboxRadiusYalms = 0.5f,
    };

    private static EncounterSnapshot BaseEncounter() => new(
        InCombat: true,
        CombatElapsedMs: 10_000,
        CountdownRemainingMs: null,
        TerritoryId: 1,
        ContentId: 1,
        DutyState.InProgress,
        WeatherId: 1,
        IsPvp: false,
        IsHighEndDuty: true,
        IsLevelSynced: false,
        SyncedLevel: null);

    private static EntitySnapshot HostileEntity(ulong objectId, Vector3 position) => new(
        objectId, 1, CombatEntityCategory.Hostile, position, 1f, 0,
        null, false, null, null,
        IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
        CurrentHp: 1_000_000, MaxHp: 1_000_000, CurrentMp: 0, MaxMp: 0, CurrentTargetObjectId: PlayerId);

    private static ExecutionWindow OpenWindow() => new(
        GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 0, GcdQueueOpenMs: 500,
        AnimationLockRemainingMs: 0, EstimatedLatencyMs: 0, SafetyMarginMs: 0,
        WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
        ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
        RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true,
        CanSubmitOgcd: true, SecondHalfOpen: false, ClosedForCycle: false);

    private static ActionStateSnapshot ReadyState(ActionCatalogEntry entry, uint resolvedId) => new(
        entry.Key, Availability.Available, entry.CanonicalId, resolvedId, true, true,
        2_500, 0, 1, 1, 0, 0, 600, 0, 25, entry.TargetCompatibility,
        IsOffCooldown: true, IsResourceSufficient: true);

    private static Dictionary<string, SettingValue> BuildDefaultSettings(RotationUi? ui)
    {
        var values = new Dictionary<string, SettingValue>(StringComparer.Ordinal);
        if (ui is null)
            return values;

        foreach (var ctrl in ui.Controls.Concat(ui.Settings))
        {
            if (ctrl.Kind != UiControlKind.Button)
                values[ctrl.Key] = ctrl.DefaultValue;
        }

        return values;
    }

    private static CombatFrame BuildReadyCombatFrame(JobId job, JobRole role, ActionCatalog catalog)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = BasePlayer(job, 100) with
        {
            Role = role,
            CurrentTargetObjectId = PrimaryEnemyId,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(PrimaryEnemyId);
        harness.Encounter = BaseEncounter() with { CombatElapsedMs = 5_000, IsHighEndDuty = true, IsDungeon = false };
        harness.Entities.Clear();
        harness.Entities.Add(HostileEntity(PrimaryEnemyId, new(0, 0, 2)) with { IsBoss = true, IsDummy = false });
        harness.Party.Clear();
        harness.Party.Add(Ally(PlayerId, job, role, 100_000, 100_000, Vector3.Zero));
        harness.Party.Add(Ally(2, JobId.Warrior, JobRole.Tank, 100_000, 100_000, new(2, 0, 0)));
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        if (JobCatalog.For(job) is { } jobDef)
            captured = captured with { JobGauge = jobDef.World.CreateGaugeModel().GetPayload() };

        return captured with { ExecutionWindow = OpenWindow() };
    }

    /// <summary>回显文本键的最小面板上下文（供测试直接驱动调试面板快照生成）。</summary>
    private sealed class EchoPanelContext : IAcrPanelContext
    {
        public bool IsPoppedOut => false;
        public string Resolve(string textId) => textId;
        public string Resolve(string textId, params object?[] args) => string.Format(textId, args);
    }

    /// <summary>可回收的 ACR 程序集加载上下文，确保每个测试包独立加载并在结束时卸载。</summary>
    private sealed class CollectibleAcrLoadContext(string packageDir) : AssemblyLoadContext(isCollectible: true)
    {
        private static readonly Assembly[] SharedAssemblies =
        [
            typeof(IRoutinePackage).Assembly,
            typeof(JobId).Assembly,
            typeof(PriorityDebugPanelBase).Assembly,
        ];

        public Assembly LoadEntry(string assemblyPath)
        {
            using var stream = File.OpenRead(assemblyPath);
            return LoadFromStream(stream);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            foreach (var shared in SharedAssemblies)
            {
                if (string.Equals(shared.GetName().Name, assemblyName.Name, StringComparison.OrdinalIgnoreCase))
                    return shared;
            }

            foreach (var loaded in Default.Assemblies)
            {
                if (string.Equals(loaded.GetName().Name, assemblyName.Name, StringComparison.OrdinalIgnoreCase))
                    return loaded;
            }

            if (assemblyName.Name is { Length: > 0 } name)
            {
                var candidate = Path.Combine(packageDir, name + ".dll");
                if (File.Exists(candidate))
                {
                    using var stream = File.OpenRead(candidate);
                    return LoadFromStream(stream);
                }
            }

            return null;
        }
    }

    private readonly ref struct TestPhaseContext
    {
        public readonly bool AllowTable;
        public readonly bool AllowSubChain;
        public readonly bool FireTable;
        public readonly bool FireSubChain;
        public readonly string? SubChainRuleId;
        public readonly bool FireFinalRule;
        public readonly ActionCatalogKey ActionKey;

        public TestPhaseContext(
            bool allowTable,
            bool allowSubChain,
            bool fireTable,
            bool fireSubChain,
            string? subChainRuleId,
            bool fireFinalRule,
            ActionCatalogKey actionKey)
        {
            AllowTable = allowTable;
            AllowSubChain = allowSubChain;
            FireTable = fireTable;
            FireSubChain = fireSubChain;
            SubChainRuleId = subChainRuleId;
            FireFinalRule = fireFinalRule;
            ActionKey = actionKey;
        }
    }

    private readonly ref struct TestAdviceState(ActionCatalogKey actionKey, string ruleId)
    {
        public readonly ActionCatalogKey ActionKey = actionKey;
        public readonly string RuleId = ruleId;
    }

    [Fact]
    public void PriorityPhaseRoutesTableSubChainAndSingleRuleWithGuardsAndRefStructContext()
    {
        var key = DragoonActions.TrueThrust.Key;
        PriorityRule<TestPhaseContext>[] tableRules =
        [
            new("test.gcd.table-rule", static (in TestPhaseContext ctx) =>
                ctx.FireTable
                    ? IntentBuild.Gcd(ctx.ActionKey, ActionTarget.ForObjectId(PrimaryEnemyId))
                    : ResolverResult.NoDecision),
        ];

        ReadOnlySpan<PriorityPhase<TestPhaseContext>> phases =
        [
            PriorityPhase<TestPhaseContext>.Table(
                static (in TestPhaseContext ctx) => ctx.AllowTable,
                tableRules),
            PriorityPhase<TestPhaseContext>.SubChain(
                static (in TestPhaseContext ctx) => ctx.AllowSubChain,
                static (in TestPhaseContext ctx, out string? ruleId) =>
                {
                    ruleId = ctx.SubChainRuleId;
                    return ctx.FireSubChain
                        ? IntentBuild.Gcd(ctx.ActionKey, ActionTarget.ForObjectId(PrimaryEnemyId))
                        : ResolverResult.NoDecision;
                },
                fallbackRuleId: "test.gcd.subchain-fallback"),
            PriorityPhase<TestPhaseContext>.Rule(
                "test.gcd.final",
                static (in TestPhaseContext ctx) =>
                    ctx.FireFinalRule
                        ? IntentBuild.Gcd(ctx.ActionKey, ActionTarget.ForObjectId(PrimaryEnemyId))
                        : ResolverResult.NoDecision),
        ];

        var tableCtx = new TestPhaseContext(true, true, true, true, "test.gcd.sub", true, key);
        var tableHit = PriorityChain.EvaluatePhases(phases, in tableCtx, out var tableRule);
        Assert.Equal(ResolverOutcome.Execute, tableHit.Outcome);
        Assert.Equal("test.gcd.table-rule", tableRule);

        var guardedTableCtx = new TestPhaseContext(false, true, true, true, "test.gcd.sub-explicit", true, key);
        var subExplicitHit = PriorityChain.EvaluatePhases(phases, in guardedTableCtx, out var subExplicitRule);
        Assert.Equal(ResolverOutcome.Execute, subExplicitHit.Outcome);
        Assert.Equal("test.gcd.sub-explicit", subExplicitRule);

        var subFallbackCtx = new TestPhaseContext(true, true, false, true, null, true, key);
        var subFallbackHit = PriorityChain.EvaluatePhases(phases, in subFallbackCtx, out var subFallbackRule);
        Assert.Equal(ResolverOutcome.Execute, subFallbackHit.Outcome);
        Assert.Equal("test.gcd.subchain-fallback", subFallbackRule);

        // 子链未命中时即使写入了临时 ruleId 也不得泄漏到后续阶段或最终未命中结果。
        var finalCtx = new TestPhaseContext(false, true, false, false, "leaked.id", true, key);
        var finalHit = PriorityChain.EvaluatePhases(phases, in finalCtx, out var finalRule);
        Assert.Equal(ResolverOutcome.Execute, finalHit.Outcome);
        Assert.Equal("test.gcd.final", finalRule);

        var missCtx = new TestPhaseContext(false, false, true, true, "leaked.id", false, key);
        var miss = PriorityChain.EvaluatePhases(phases, in missCtx, out var missRule);
        Assert.Equal(ResolverOutcome.NoDecision, miss.Outcome);
        Assert.Null(missRule);
    }

    [Fact]
    public void GcdForecastMemoIsolatesModesInvalidatesAcrossFramesAndResets()
    {
        var actionsA = new[] { ReadyState(DragoonActions.TrueThrust, DragoonJobFacts.TrueThrustId) };
        var actionsB = new[] { ReadyState(DragoonActions.TrueThrust, DragoonJobFacts.TrueThrustId) };
        var header = new CombatFrameHeader(1_000, 10, 1);
        var frameA = BaseFrame() with { Header = header, ActionStates = actionsA };

        var memo = new GcdForecastMemo();
        var evalCount = 0;
        var state = new TestAdviceState(DragoonActions.TrueThrust.Key, "unused");

        ResolverResult Evaluate(
            ICombatFrame _,
            GcdEvalMode mode,
            ulong extraFlags,
            in TestAdviceState s,
            out string? matchedRuleId)
        {
            evalCount++;
            matchedRuleId = $"mode.{(byte)mode}.flags.{extraFlags}";
            return IntentBuild.Gcd(s.ActionKey, ActionTarget.ForObjectId(PrimaryEnemyId));
        }

        // 同帧 4 种模态全部命中缓存且互不踩踏。
        _ = memo.GetOrEvaluate(frameA, PrimaryEnemyId, GcdEvalMode.Execute, 0UL, in state, Evaluate, out var r0);
        _ = memo.GetOrEvaluate(frameA, PrimaryEnemyId, GcdEvalMode.ForecastConstrained, 0UL, in state, Evaluate, out var r1);
        _ = memo.GetOrEvaluate(frameA, PrimaryEnemyId, GcdEvalMode.ForecastLosslessInstant, 0UL, in state, Evaluate, out var r2);
        _ = memo.GetOrEvaluate(frameA, PrimaryEnemyId, GcdEvalMode.ForecastUnconstrained, 0UL, in state, Evaluate, out var r3);
        Assert.Equal(4, evalCount);
        Assert.Equal("mode.0.flags.0", r0);
        Assert.Equal("mode.1.flags.0", r1);
        Assert.Equal("mode.2.flags.0", r2);
        Assert.Equal("mode.3.flags.0", r3);

        _ = memo.GetOrEvaluate(frameA, PrimaryEnemyId, GcdEvalMode.ForecastLosslessInstant, 0UL, in state, Evaluate, out var r2Hit);
        _ = memo.GetOrEvaluate(frameA, PrimaryEnemyId, GcdEvalMode.ForecastUnconstrained, 0UL, in state, Evaluate, out var r3Hit);
        Assert.Equal(4, evalCount);
        Assert.Equal("mode.2.flags.0", r2Hit);
        Assert.Equal("mode.3.flags.0", r3Hit);

        // 同模态新增不同 targetKey 时，优先淘汰同模态槽位，不踩踏其他模态。
        _ = memo.GetOrEvaluate(frameA, 99UL, GcdEvalMode.ForecastLosslessInstant, 7UL, in state, Evaluate, out var r2Alt);
        Assert.Equal(5, evalCount);
        Assert.Equal("mode.2.flags.7", r2Alt);
        Assert.True(memo.TryGet(frameA, PrimaryEnemyId, GcdEvalMode.ForecastUnconstrained, 0UL, out _, out var r3StillCached));
        Assert.Equal("mode.3.flags.0", r3StillCached);

        // 帧头或 ActionStates 任一变化即失效。
        var frameNextMs = frameA with { Header = header with { SampledAtMs = 1_040 } };
        var frameNextSession = frameA with { Header = header with { RuntimeSessionId = 11 } };
        var frameNextGen = frameA with { Header = header with { SamplerGeneration = 2 } };
        var frameNextActions = frameA with { ActionStates = actionsB };
        Assert.False(memo.TryGet(frameNextMs, PrimaryEnemyId, GcdEvalMode.ForecastUnconstrained, 0UL, out _, out _));
        Assert.False(memo.TryGet(frameNextSession, PrimaryEnemyId, GcdEvalMode.ForecastUnconstrained, 0UL, out _, out _));
        Assert.False(memo.TryGet(frameNextGen, PrimaryEnemyId, GcdEvalMode.ForecastUnconstrained, 0UL, out _, out _));
        Assert.False(memo.TryGet(frameNextActions, PrimaryEnemyId, GcdEvalMode.ForecastUnconstrained, 0UL, out _, out _));

        // Reset 清空全部槽位。
        memo.Reset();
        Assert.False(memo.TryGet(frameA, PrimaryEnemyId, GcdEvalMode.ForecastUnconstrained, 0UL, out _, out _));
        _ = memo.GetOrEvaluate(frameA, PrimaryEnemyId, GcdEvalMode.ForecastUnconstrained, 0UL, in state, Evaluate, out _);
        Assert.Equal(6, evalCount);
    }

    [Fact]
    public void MeleePositionalQueryEnforcesCombatTargetStatusAndActionGcdGuards()
    {
        var actions = new[]
        {
            ReadyState(DragoonActions.FangAndClaw, DragoonJobFacts.FangAndClawId),
            ReadyState(DragoonActions.ChaosThrust, DragoonJobFacts.ChaoticSpringId),
            ReadyState(DragoonActions.TrueThrust, DragoonJobFacts.TrueThrustId),
            ReadyState(DragoonActions.Jump, DragoonJobFacts.JumpId),
        };
        var enemy = HostileEntity(PrimaryEnemyId, new(0, 0, 2)) with { IsOmnidirectional = false };
        var validFrame = BaseFrame() with
        {
            Player = BasePlayer(JobId.Dragoon, 100) with { CurrentTargetObjectId = PrimaryEnemyId },
            CurrentTarget = new CurrentTargetSnapshot(PrimaryEnemyId),
            Entities = new[] { enemy },
            ActionStates = actions,
        };

        var fang = IntentBuild.Gcd(DragoonActions.FangAndClaw.Key, ActionTarget.ForObjectId(PrimaryEnemyId));
        var chaotic = IntentBuild.Gcd(DragoonActions.ChaosThrust.Key, ActionTarget.ForObjectId(PrimaryEnemyId));
        var trueThrust = IntentBuild.Gcd(DragoonActions.TrueThrust.Key, ActionTarget.ForObjectId(PrimaryEnemyId));
        var jump = IntentBuild.Ogcd(DragoonActions.Jump.Key, target: ActionTarget.ForObjectId(PrimaryEnemyId));

        Assert.True(MeleePositionalQuery.CanEvaluate(validFrame, DragoonJobFacts.TrueNorthStatus, out var resolvedTarget));
        Assert.Equal(PrimaryEnemyId, resolvedTarget.ObjectId);
        Assert.Equal(JobActionPositional.Flank, MeleePositionalQuery.FromPredictedGcd(validFrame, DragoonJobFacts.TrueNorthStatus, in fang));
        Assert.Equal(JobActionPositional.Rear, MeleePositionalQuery.FromPredictedGcd(validFrame, DragoonJobFacts.TrueNorthStatus, in chaotic));
        Assert.Equal(JobActionPositional.None, MeleePositionalQuery.FromPredictedGcd(validFrame, DragoonJobFacts.TrueNorthStatus, in trueThrust));
        Assert.Equal(JobActionPositional.None, MeleePositionalQuery.FromPredictedGcd(validFrame, DragoonJobFacts.TrueNorthStatus, in jump));
        var noDecision = ResolverResult.NoDecision;
        Assert.Equal(JobActionPositional.None, MeleePositionalQuery.FromPredictedGcd(validFrame, DragoonJobFacts.TrueNorthStatus, in noDecision));

        // 持有未过期真北状态时不再提示身位；剩余 0ms 视为失效。
        var withTrueNorth = validFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, DragoonJobFacts.TrueNorthStatus, 0, 5_000, 1) },
        };
        Assert.False(MeleePositionalQuery.CanEvaluate(withTrueNorth, DragoonJobFacts.TrueNorthStatus, out _));
        Assert.Equal(JobActionPositional.None, MeleePositionalQuery.FromPredictedGcd(withTrueNorth, DragoonJobFacts.TrueNorthStatus, in fang));

        var withExpiredTrueNorth = validFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, DragoonJobFacts.TrueNorthStatus, 0, 0, 1) },
        };
        Assert.True(MeleePositionalQuery.CanEvaluate(withExpiredTrueNorth, DragoonJobFacts.TrueNorthStatus, out _));

        // 非战斗、PvP、玩家死亡、无目标、目标死亡或全向目标均返回 None。
        var outOfCombat = validFrame with { Encounter = BaseEncounter() with { InCombat = false } };
        var pvpFrame = validFrame with { Encounter = BaseEncounter() with { IsPvp = true } };
        var deadPlayer = validFrame with { Player = validFrame.Player with { IsDead = true } };
        var noTarget = validFrame with { CurrentTarget = new CurrentTargetSnapshot(null), Entities = ReadOnlyMemory<EntitySnapshot>.Empty };
        var deadTarget = validFrame with { Entities = new[] { enemy with { IsDead = true } } };
        var omniTarget = validFrame with { Entities = new[] { enemy with { IsOmnidirectional = true } } };

        Assert.False(MeleePositionalQuery.CanEvaluate(outOfCombat, DragoonJobFacts.TrueNorthStatus, out _));
        Assert.False(MeleePositionalQuery.CanEvaluate(pvpFrame, DragoonJobFacts.TrueNorthStatus, out _));
        Assert.False(MeleePositionalQuery.CanEvaluate(deadPlayer, DragoonJobFacts.TrueNorthStatus, out _));
        Assert.False(MeleePositionalQuery.CanEvaluate(noTarget, DragoonJobFacts.TrueNorthStatus, out _));
        Assert.False(MeleePositionalQuery.CanEvaluate(deadTarget, DragoonJobFacts.TrueNorthStatus, out _));
        Assert.False(MeleePositionalQuery.CanEvaluate(omniTarget, DragoonJobFacts.TrueNorthStatus, out _));
        Assert.Equal(JobActionPositional.None, MeleePositionalQuery.FromPredictedGcd(omniTarget, DragoonJobFacts.TrueNorthStatus, in fang));
    }

    [Fact]
    public void AoeTargetingHelperTryResolveAdviceAndFilterIdleOgcdBehaveAsExpected()
    {
        const ulong secondaryEnemyId = 20;
        var primary = HostileEntity(PrimaryEnemyId, new(0, 0, 2));
        var secondary = HostileEntity(secondaryEnemyId, new(0, 0, 4));
        var actions = new[]
        {
            ReadyState(DragoonActions.DoomSpike, DragoonJobFacts.DoomSpikeId),
            ReadyState(DragoonActions.TrueThrust, DragoonJobFacts.TrueThrustId),
            ReadyState(DragoonActions.LifeSurge, DragoonJobFacts.LifeSurgeId),
        };
        var frame = BaseFrame() with
        {
            Player = BasePlayer(JobId.Dragoon, 100) with { CurrentTargetObjectId = PrimaryEnemyId },
            CurrentTarget = new CurrentTargetSnapshot(PrimaryEnemyId),
            Entities = new[] { primary, secondary },
            EnemyList = new EnemyListSnapshot(
                Availability.Available,
                new[] { new EnemyListEntry(PrimaryEnemyId, 100), new EnemyListEntry(secondaryEnemyId, 90) }),
            ActionStates = actions,
            AoeTargeting = new AoeTargetingDecision(secondaryEnemyId, DragoonActions.DoomSpike.Key, 320, 3),
        };

        var matchState = new TestAdviceState(DragoonActions.DoomSpike.Key, "drg.gcd.doom-spike");
        var evalCalls = 0;
        ResolverResult EvaluateCandidate(
            ICombatFrame _,
            in EntitySnapshot candidate,
            in TestAdviceState state,
            out string? matchedRuleId)
        {
            evalCalls++;
            matchedRuleId = state.RuleId;
            // 故意先指向主目标，验证 TryResolveAdvice 会锁定至建议目标 secondaryEnemyId。
            return IntentBuild.Gcd(state.ActionKey, ActionTarget.ForObjectId(PrimaryEnemyId));
        }

        Assert.True(AoeTargetingHelper.TryResolveAdvice(
            frame,
            DragoonJobFacts.DoomSpikeLineLength,
            in matchState,
            EvaluateCandidate,
            out var resolved,
            out var ruleId));
        Assert.Equal(1, evalCalls);
        Assert.Equal(ResolverOutcome.Execute, resolved.Outcome);
        Assert.Equal(ActionTarget.ForObjectId(secondaryEnemyId), resolved.Intent.Target);
        Assert.Equal("drg.gcd.doom-spike", ruleId);

        // 动作键不一致时拒绝并清空 ruleId。
        var mismatchState = new TestAdviceState(DragoonActions.TrueThrust.Key, "drg.gcd.true-thrust");
        Assert.False(AoeTargetingHelper.TryResolveAdvice(
            frame,
            DragoonJobFacts.DoomSpikeLineLength,
            in mismatchState,
            EvaluateCandidate,
            out var mismatchResult,
            out var mismatchRule));
        Assert.Equal(ResolverOutcome.NoDecision, mismatchResult.Outcome);
        Assert.Null(mismatchRule);

        // AoE 禁用、倒计时或非敌对建议动作直接拦截（不调用评估器）。
        var aoeOff = frame with { AoeDisabled = true };
        var countdown = frame with { Encounter = BaseEncounter() with { CountdownRemainingMs = 3_000 } };
        var selfAdvice = frame with
        {
            AoeTargeting = new AoeTargetingDecision(secondaryEnemyId, DragoonActions.LifeSurge.Key, 100, 2),
        };
        var beforeGuardCalls = evalCalls;
        Assert.False(AoeTargetingHelper.TryResolveAdvice(aoeOff, 10f, in matchState, EvaluateCandidate, out _, out _));
        Assert.False(AoeTargetingHelper.TryResolveAdvice(countdown, 10f, in matchState, EvaluateCandidate, out _, out _));
        Assert.False(AoeTargetingHelper.TryResolveAdvice(selfAdvice, 10f, in matchState, EvaluateCandidate, out _, out _));
        Assert.Equal(beforeGuardCalls, evalCalls);

        // customCanAim 可覆盖默认瞄准判定。
        Assert.False(AoeTargetingHelper.TryResolveAdvice(
            frame,
            10f,
            in matchState,
            EvaluateCandidate,
            out _,
            out _,
            static (_, _, _) => false));
        Assert.True(AoeTargetingHelper.TryResolveAdvice(
            frame,
            0.1f,
            in matchState,
            EvaluateCandidate,
            out var customResolved,
            out var customRule,
            static (_, _, _) => true));
        Assert.Equal(ActionTarget.ForObjectId(secondaryEnemyId), customResolved.Intent.Target);
        Assert.Equal("drg.gcd.doom-spike", customRule);

        // AcrResolverRouter.FilterIdleOgcd 仅保留 AllowIdleOgcd == true 的 Execute。
        var baseOgcd = IntentBuild.Ogcd(DragoonActions.LifeSurge.Key, target: ActionTarget.Self);
        var allowedOgcd = ResolverResult.Execute(baseOgcd.Intent with { AllowIdleOgcd = true });
        var filteredAllowed = AcrResolverRouter.FilterIdleOgcd(in allowedOgcd, "drg.ogcd.idle", out var allowedRule);
        Assert.Equal(ResolverOutcome.Execute, filteredAllowed.Outcome);
        Assert.True(filteredAllowed.Intent.AllowIdleOgcd);
        Assert.Equal("drg.ogcd.idle", allowedRule);

        var filteredBlocked = AcrResolverRouter.FilterIdleOgcd(in baseOgcd, "drg.ogcd.combat", out var blockedRule);
        Assert.Equal(ResolverOutcome.NoDecision, filteredBlocked.Outcome);
        Assert.Null(blockedRule);

        var noDecision = ResolverResult.NoDecision;
        var filteredNone = AcrResolverRouter.FilterIdleOgcd(in noDecision, "leaked.rule", out var noneRule);
        Assert.Equal(ResolverOutcome.NoDecision, filteredNone.Outcome);
        Assert.Null(noneRule);
    }

    [Fact]
    public void BurstAnchorTrackerAndTimelineBurstStartQueriesWorkAcrossPriority123()
    {
        var schedule = new TimelineSchedule(
            lengthMs: 300_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows:
            [
                new TimelineBurstWindow(1_400, 25_400, TimelineBurstMode.Allowed),
                new TimelineBurstWindow(123_500, 149_100, TimelineBurstMode.Allowed)
            ]);
        var timeline = new AcrTimelineView();
        timeline.SetSchedule(schedule);

        Assert.Null(timeline.CurrentAllowedBurstStartMs(0));
        Assert.Null(timeline.LastAllowedBurstStartMs(0));
        Assert.Equal(1_400L, timeline.CurrentAllowedBurstStartMs(10_000));
        Assert.Equal(1_400L, timeline.LastAllowedBurstStartMs(10_000));
        Assert.Null(timeline.CurrentAllowedBurstStartMs(60_000));
        Assert.Equal(1_400L, timeline.LastAllowedBurstStartMs(60_000));
        Assert.Equal(123_500L, timeline.CurrentAllowedBurstStartMs(130_000));
        Assert.Equal(123_500L, timeline.LastAllowedBurstStartMs(130_000));

        // Priority 1: 时间轴爆发窗权威驱动。
        var tracker = new BurstAnchorTracker();
        var f0 = BaseFrame() with { Header = new CombatFrameHeader(0, 1, 1) };
        var p1At0 = tracker.Read(f0, timeline, 0, 0, null, false);
        Assert.Null(p1At0.SinceLastBurstStartMs);
        Assert.Equal(1_400L, p1At0.UntilNextBurstStartMs);
        Assert.False(p1At0.HasObservedBurst);
        Assert.False(p1At0.InActiveBurst);
        Assert.True(p1At0.IsAnchored);

        var p1At10 = tracker.Read(f0, timeline, 10_000, 0, null, false);
        Assert.Equal(8_600L, p1At10.SinceLastBurstStartMs);
        Assert.Equal(0L, p1At10.UntilNextBurstStartMs);
        Assert.Equal(1, p1At10.ObservedBurstCount);
        Assert.True(p1At10.InActiveBurst);
        Assert.True(p1At10.IsAnchored);
        Assert.True(p1At10.IsWithinBurstWindow(20_000));

        var p1At60 = tracker.Read(f0, timeline, 60_000, 0, null, false);
        Assert.Equal(58_600L, p1At60.SinceLastBurstStartMs);
        Assert.Equal(63_500L, p1At60.UntilNextBurstStartMs);
        Assert.False(p1At60.InActiveBurst);
        Assert.True(p1At60.IsAnchored);
        Assert.False(p1At60.IsWithinBurstWindow(25_000, 2_500));

        // Priority 2: 无时间轴时在上升沿重锚并跨不应期校准 35s 停手偏移后的 155s 二分爆发。
        CombatFrame FrameAt(long ms, bool inCombat = true) =>
            BaseFrame() with
            {
                Header = new CombatFrameHeader(ms, 1, 1),
                Encounter = BaseEncounter() with { InCombat = inCombat, CombatElapsedMs = inCombat ? ms : null }
            };

        tracker.Observe(FrameAt(5_000), inBurstAnchorSignal: true);
        tracker.Observe(FrameAt(10_000), inBurstAnchorSignal: true);
        var p2At10 = tracker.Read(FrameAt(10_000), null, 10_000, 0, null, false);
        Assert.Equal(5_000L, p2At10.SinceLastBurstStartMs);
        Assert.Equal(1, p2At10.ObservedBurstCount);
        Assert.True(p2At10.InActiveBurst);
        Assert.True(p2At10.IsAnchored);

        tracker.Observe(FrameAt(25_000), inBurstAnchorSignal: false);
        tracker.Observe(FrameAt(28_000), inBurstAnchorSignal: true); // 30s 不应期内不重锚
        var p2At28 = tracker.Read(FrameAt(28_000), null, 28_000, 0, null, false);
        Assert.Equal(23_000L, p2At28.SinceLastBurstStartMs);
        Assert.Equal(1, p2At28.ObservedBurstCount);
        Assert.False(p2At28.InActiveBurst);
        Assert.True(p2At28.IsAnchored);

        tracker.Observe(FrameAt(65_000), inBurstAnchorSignal: false);
        var p2At155Pre = tracker.Read(FrameAt(155_000), null, 155_000, 0, null, false);
        Assert.Equal(150_000L, p2At155Pre.SinceLastBurstStartMs);
        Assert.Equal(0L, p2At155Pre.UntilNextBurstStartMs);
        Assert.True(p2At155Pre.IsAnchored);
        Assert.True(p2At155Pre.IsWithinBurstWindow(25_000, preStartMs: 2_500));

        tracker.Observe(FrameAt(155_000), inBurstAnchorSignal: true);
        var p2At155Active = tracker.Read(FrameAt(155_000), null, 155_000, 18_000, null, true);
        Assert.Equal(0L, p2At155Active.SinceLastBurstStartMs);
        Assert.Equal(2, p2At155Active.ObservedBurstCount);
        Assert.True(p2At155Active.InActiveBurst);
        Assert.True(p2At155Active.IsAnchored);

        tracker.Observe(FrameAt(160_000, inCombat: false), inBurstAnchorSignal: false);
        var afterReset = tracker.Read(FrameAt(160_000, inCombat: false), null, 0, 0, null, false);
        Assert.False(afterReset.HasObservedBurst);
        Assert.Null(afterReset.SinceLastBurstStartMs);
        Assert.False(afterReset.IsAnchored);

        // Priority 3: 无状态单帧回退。
        var stateless = default(BurstAnchorTracker);
        var p3Raid = stateless.Read(FrameAt(12_000), null, 12_000, 15_000, null, false);
        Assert.Equal(5_000L, p3Raid.SinceLastBurstStartMs);
        Assert.True(p3Raid.InActiveBurst);
        Assert.False(p3Raid.IsAnchored);

        var p3Own = stateless.Read(FrameAt(5_000), null, 5_000, 0, null, ownAnchorActive: true);
        Assert.Equal(0L, p3Own.SinceLastBurstStartMs);
        Assert.True(p3Own.InActiveBurst);
        Assert.False(p3Own.IsAnchored);

        var p3Expected = stateless.Read(FrameAt(3_500), null, 3_500, 0, raidExpectedInMs: 1_500, ownAnchorActive: false);
        Assert.Null(p3Expected.SinceLastBurstStartMs);
        Assert.Equal(1_500L, p3Expected.UntilNextBurstStartMs);
        Assert.False(p3Expected.HasObservedBurst);
        Assert.False(p3Expected.IsAnchored);
        Assert.True(p3Expected.IsNearOrInBurstWindow(20_000, 2_500));

        var p3Cooldown = stateless.Read(FrameAt(60_000), null, 60_000, 0, null, false, ownCycleCooldownRemainingMs: 60_000);
        Assert.Equal(60_000L, p3Cooldown.SinceLastBurstStartMs);
        Assert.Equal(60_000L, p3Cooldown.UntilNextBurstStartMs);
        Assert.False(p3Cooldown.InActiveBurst);
        Assert.False(p3Cooldown.IsAnchored);

        var p3OddMinute = stateless.Read(FrameAt(300_000), null, 300_000, 0, null, false);
        Assert.Equal(60_000L, p3OddMinute.SinceLastBurstStartMs);
        Assert.Equal(60_000L, p3OddMinute.UntilNextBurstStartMs);
        Assert.Equal(1, p3OddMinute.ObservedBurstCount);
        Assert.False(p3OddMinute.InActiveBurst);
        Assert.False(p3OddMinute.IsAnchored);

        var p3Opener = stateless.Read(FrameAt(10_000), null, 10_000, 0, null, false);
        Assert.Null(p3Opener.SinceLastBurstStartMs);
        Assert.Equal(0L, p3Opener.UntilNextBurstStartMs);
        Assert.False(p3Opener.InActiveBurst);
        Assert.False(p3Opener.IsAnchored);

        // IsWithinPostBurstWindow 边界检查。
        var nullClock = new BurstRelativeClock(null, 0, 0, false);
        Assert.False(nullClock.IsWithinPostBurstWindow(0, 20_000));
        var activeClock = new BurstRelativeClock(10_000, 0, 1, true);
        Assert.True(activeClock.IsWithinPostBurstWindow(0, 10_000));
        Assert.True(activeClock.IsWithinPostBurstWindow(10_000, 20_000));
        Assert.False(activeClock.IsWithinPostBurstWindow(10_001, 20_000));
        Assert.False(activeClock.IsWithinPostBurstWindow(0, 9_999));
    }

    [Fact]
    public void TargetQueryAndBurstPotionGuardHandleNullBossInHighEndDutySafely()
    {
        var highEndFrame = BaseFrame() with
        {
            Encounter = BaseEncounter() with { IsHighEndDuty = true, IsDungeon = false, InBossBattle = false },
            ExecutionWindow = OpenWindow(),
            ActionStates = new[] { ReadyState(MachinistActions.Potion, MachinistActions.Potion.CanonicalId) },
        };
        var casualFrame = highEndFrame with
        {
            Encounter = highEndFrame.Encounter with { IsHighEndDuty = false, IsDungeon = false },
        };
        var dungeonTrashFrame = highEndFrame with
        {
            Encounter = highEndFrame.Encounter with { IsHighEndDuty = true, IsDungeon = true, InBossBattle = false },
        };

        var boss = HostileEntity(PrimaryEnemyId, new(0, 0, 5)) with { IsBoss = true, IsDummy = false };
        var dummy = HostileEntity(PrimaryEnemyId, new(0, 0, 5)) with { IsBoss = false, IsDummy = true };
        var nullBoss = HostileEntity(PrimaryEnemyId, new(0, 0, 5)) with { IsBoss = null, IsDummy = false };
        var nonBoss = HostileEntity(PrimaryEnemyId, new(0, 0, 5)) with { IsBoss = false, IsDummy = false };

        Assert.True(TargetQuery.IsBossOrHighEndTarget(casualFrame, in boss));
        Assert.True(TargetQuery.IsBossOrHighEndTarget(casualFrame, in dummy));
        Assert.True(TargetQuery.IsBossOrHighEndTarget(highEndFrame, in nullBoss));
        Assert.True(TargetQuery.IsBossOrHighEndTarget(highEndFrame, (EntitySnapshot?)nullBoss));
        Assert.False(TargetQuery.IsBossOrHighEndTarget(casualFrame, in nullBoss));
        Assert.False(TargetQuery.IsBossOrHighEndTarget(dungeonTrashFrame, in nullBoss));
        Assert.False(TargetQuery.IsBossOrHighEndTarget(highEndFrame, in nonBoss));
        Assert.False(TargetQuery.IsBossOrHighEndTarget(highEndFrame, (EntitySnapshot?)null));

        var bossPlusAddFrame = highEndFrame with
        {
            Entities = new[] { boss, nullBoss },
        };
        Assert.False(TargetQuery.IsBossOrHighEndTarget(bossPlusAddFrame, in nullBoss));
        Assert.True(TargetQuery.IsBossOrHighEndTarget(bossPlusAddFrame, in boss));

        Assert.True(BurstPotionGuard.CanUse(highEndFrame, MachinistActions.Potion.Key, in nullBoss, 120_000, 120_000));
        Assert.True(BurstPotionGuard.CanUse(highEndFrame, MachinistActions.Potion.Key, (EntitySnapshot?)nullBoss, 120_000, 120_000));
        Assert.False(BurstPotionGuard.CanUse(bossPlusAddFrame, MachinistActions.Potion.Key, in nullBoss, 120_000, 120_000));
        Assert.False(BurstPotionGuard.CanUse(casualFrame, MachinistActions.Potion.Key, in nullBoss, 120_000, 120_000));
        Assert.False(BurstPotionGuard.CanUse(dungeonTrashFrame, MachinistActions.Potion.Key, (EntitySnapshot?)nullBoss, 120_000, 120_000));
        Assert.False(BurstPotionGuard.CanUse(highEndFrame, MachinistActions.Potion.Key, (EntitySnapshot?)null, 120_000, 120_000));
    }

    [Fact]
    public void PartyBurstWindowDefaultsDisallowNullBossAndAnchoredClockReAnchorsPhase()
    {
        var defaultOptions = new PartyBurstOptions(
            ExpectedBuffStartMs: 5_000,
            ReactiveBurstEndMs: 25_000,
            CarryHorizonMs: 15_000);
        Assert.False(defaultOptions.AllowNullBossInHighEndDuty);

        var optInNullBossOptions = defaultOptions with { AllowNullBossInHighEndDuty = true };
        var nullBoss = HostileEntity(PrimaryEnemyId, new(0, 0, 5)) with { IsBoss = null, IsDummy = false };
        var soloParty = new[]
        {
            new PartyMemberSnapshot(1, PlayerId, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false),
        };
        var soloHighEndNullBoss = BaseFrame() with
        {
            Player = BasePlayer(JobId.Warrior, 100),
            Encounter = BaseEncounter() with
            {
                CombatElapsedMs = 10_000,
                IsHighEndDuty = true,
                DutyMode = CombatDutyMode.HighEnd,
            },
            Party = soloParty,
        };
        Assert.Equal(default, PartyBurstWindow.Read(soloHighEndNullBoss, nullBoss, null, 10_000, inOwnBurst: false, in defaultOptions));

        var soloWindow = PartyBurstWindow.Read(soloHighEndNullBoss, nullBoss, null, 10_000, inOwnBurst: false, in optInNullBossOptions);
        Assert.Equal(15_000, soloWindow.RemainingMs);
        Assert.Null(soloWindow.ExpectedInMs);

        // 停手漂移后（CombatElapsedMs = 165_000，绝对取模相位为 45_000），传入 IsAnchored == true 的 BurstRelativeClock 可恢复二分钟窗口判定。
        var driftedFrame = BaseFrame() with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 165_000, IsHighEndDuty = true },
            Party = new[]
            {
                new PartyMemberSnapshot(2, 20, JobId.Bard, 100, 100, 100, 10_000, 10_000, false),
            },
        };
        Assert.Equal(default, PartyBurstWindow.Read(driftedFrame, nullBoss, null, 165_000, inOwnBurst: true, in optInNullBossOptions));

        var unanchoredClock = new BurstRelativeClock(
            SinceLastBurstStartMs: 10_000,
            UntilNextBurstStartMs: 0,
            ObservedBurstCount: 1,
            InActiveBurst: false,
            IsAnchored: false);
        Assert.Equal(default, PartyBurstWindow.Read(
            driftedFrame,
            nullBoss,
            null,
            165_000,
            inOwnBurst: true,
            in optInNullBossOptions,
            burstClock: unanchoredClock));

        var reanchoredClock = new BurstRelativeClock(
            SinceLastBurstStartMs: 10_000,
            UntilNextBurstStartMs: 0,
            ObservedBurstCount: 2,
            InActiveBurst: true,
            IsAnchored: true);
        var reanchored = PartyBurstWindow.Read(
            driftedFrame,
            nullBoss,
            null,
            165_000,
            inOwnBurst: true,
            in optInNullBossOptions,
            burstClock: reanchoredClock);
        Assert.Equal(15_000, reanchored.RemainingMs);
        Assert.Null(reanchored.ExpectedInMs);

        // leadMs 叠加于相对爆发时钟相位，且未观测到爆发时回退绝对相位。
        var preBurstClock = new BurstRelativeClock(
            SinceLastBurstStartMs: 1_000,
            UntilNextBurstStartMs: 119_000,
            ObservedBurstCount: 1,
            InActiveBurst: false,
            IsAnchored: true);
        var preBurstWithLead = PartyBurstWindow.Read(
            driftedFrame,
            nullBoss,
            null,
            165_000,
            inOwnBurst: false,
            in optInNullBossOptions,
            leadMs: 1_500,
            burstClock: preBurstClock);
        Assert.Equal(0, preBurstWithLead.RemainingMs);
        Assert.Equal(2_500, preBurstWithLead.ExpectedInMs);

        var unobservedClock = new BurstRelativeClock(null, 3_000, 0, false, IsAnchored: false);
        var earlyFrame = driftedFrame with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 1_000, IsHighEndDuty = true },
        };
        var fallbackPhase = PartyBurstWindow.Read(
            earlyFrame,
            nullBoss,
            null,
            1_000,
            inOwnBurst: false,
            in optInNullBossOptions,
            leadMs: 1_500,
            burstClock: unobservedClock);
        Assert.Equal(0, fallbackPhase.RemainingMs);
        Assert.Equal(2_500, fallbackPhase.ExpectedInMs);
    }
}
