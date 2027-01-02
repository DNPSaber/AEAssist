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

    private sealed class LiveBurstTimeline(TimelineSchedule? schedule, TimelineBurstState burstState) : ICombatTimeline
    {
        public TimelineSchedule? Current => schedule;
        public TimelineBurstState BurstState => burstState;
    }

    [Fact]
    public void BurstWindowSnapshotHandlesLiveTimelineSettleDelayNullBossMonkExclusionAndLeadOptions()
    {
        var boss = HostileEntity(PrimaryEnemyId, new(0, 0, 5)) with { IsBoss = true, IsDummy = false };
        var partyWithBuffer = new[]
        {
            new PartyMemberSnapshot(2, 20, JobId.Bard, 100, 100, 100, 10_000, 10_000, false),
        };

        // 1. 实时阶段推送 BurstState（含 TimelineSettleDelayMs + MinSettledWindowMs，无硬性尾部取模截断）。
        var settleOptions = new BurstWindowOptions(
            CarryHorizonMs: 24_000,
            TimelineSettleDelayMs: 3_500,
            MinSettledWindowMs: 15_000);
        var liveTimeline = new AcrTimelineView();
        liveTimeline.Refresh(new LiveBurstTimeline(
            schedule: null,
            new TimelineBurstState(
                HasBurstWindows: true,
                Policy: TimelineBurstPolicy.Allowed,
                WindowRemainingMs: 24_000,
                NextWindowInMs: 0,
                WindowElapsedMs: 1_500)));

        var mchFrameBeforeSettle = BaseFrame() with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 130_000 },
            Party = partyWithBuffer,
        };
        var beforeSettle = BurstWindowSnapshot.Read(
            mchFrameBeforeSettle,
            boss,
            liveTimeline,
            130_000,
            default,
            inOwnBurst: false,
            ownMajorCdRemainingMs: 0,
            in settleOptions);
        Assert.Equal(BurstSource.Timeline, beforeSettle.Source);
        Assert.False(beforeSettle.InActiveBurst);
        Assert.Equal(0, beforeSettle.RemainingMs);
        Assert.Equal(2_000, beforeSettle.ExpectedInMs);
        Assert.Equal(2_000, beforeSettle.UntilNextBurstMs);

        liveTimeline.Refresh(new LiveBurstTimeline(
            schedule: null,
            new TimelineBurstState(
                HasBurstWindows: true,
                Policy: TimelineBurstPolicy.Allowed,
                WindowRemainingMs: 21_500,
                NextWindowInMs: 0,
                WindowElapsedMs: 4_000)));
        var afterSettle = BurstWindowSnapshot.Read(
            mchFrameBeforeSettle,
            boss,
            liveTimeline,
            132_500,
            default,
            inOwnBurst: true,
            ownMajorCdRemainingMs: 120_000,
            in settleOptions);
        Assert.True(afterSettle.InActiveBurst);
        Assert.Equal(21_500, afterSettle.RemainingMs);
        Assert.Null(afterSettle.ExpectedInMs);
        Assert.Equal(4_000, afterSettle.SinceBurstStartMs);

        // 时间轴显式 Hold（Forbidden）时无视野队队友误开的团辅 Buff。
        liveTimeline.Refresh(new LiveBurstTimeline(
            schedule: null,
            new TimelineBurstState(
                HasBurstWindows: true,
                Policy: TimelineBurstPolicy.Forbidden,
                WindowRemainingMs: 0,
                NextWindowInMs: 32_000,
                WindowElapsedMs: null)));
        var forbiddenFrame = mchFrameBeforeSettle with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, 786, 20, 15_000, 1) },
        };
        var forbiddenSnap = BurstWindowSnapshot.Read(
            forbiddenFrame,
            boss,
            liveTimeline,
            165_000,
            default,
            inOwnBurst: false,
            ownMajorCdRemainingMs: 0,
            in settleOptions);
        Assert.True(forbiddenSnap.IsTimelineForbidden);
        Assert.False(forbiddenSnap.InActiveBurst);
        Assert.Equal(0, forbiddenSnap.RemainingMs);
        Assert.Equal(32_000, forbiddenSnap.UntilNextBurstMs);

        // 2. AllowNullBossInHighEndDuty 边界。
        var samuraiOptions = new BurstWindowOptions(
            OpenerDelayMs: 9_000,
            AllowNullBossInHighEndDuty: true,
            CarryHorizonMs: 15_000);
        var samFirstMinute = BaseFrame() with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 7_000, IsHighEndDuty = true },
            Party = partyWithBuffer,
        };
        var samFirst = BurstWindowSnapshot.Read(samFirstMinute, boss, null, 7_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in samuraiOptions);
        Assert.Equal(0, samFirst.RemainingMs);
        Assert.Equal(2_000, samFirst.ExpectedInMs);

        var cadenceAfterOpener = new SelfBurstCadenceSnapshot(HasOwnBurst: true, LastOwnBurstSampledAtMs: 129_000, OwnBurstCount: 2);
        var samTwoMinute = samFirstMinute with
        {
            Header = new CombatFrameHeader(129_000, 1, 1),
            Encounter = BaseEncounter() with { CombatElapsedMs = 129_000, IsHighEndDuty = true },
        };
        var nullBoss = boss with { IsBoss = null };
        var samSecond = BurstWindowSnapshot.Read(samTwoMinute, nullBoss, null, 129_000, in cadenceAfterOpener, inOwnBurst: true, ownMajorCdRemainingMs: 120_000, in samuraiOptions);
        Assert.Equal(20_000, samSecond.RemainingMs);
        Assert.Null(samSecond.ExpectedInMs);

        var disallowNullBoss = samuraiOptions with { AllowNullBossInHighEndDuty = false };
        var disallowedNullBoss = BurstWindowSnapshot.Read(samFirstMinute, nullBoss, null, 7_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 40_000, in disallowNullBoss);
        Assert.False(disallowedNullBoss.InActiveBurst);
        Assert.Equal(0, disallowedNullBoss.RemainingMs);
        Assert.Null(disallowedNullBoss.ExpectedInMs);

        // 3. ExcludePlayerSource = true 忽略自身施放的团辅状态，仅认队友团辅。
        var monkOptions = new BurstWindowOptions(
            OpenerDelayMs: 5_000,
            ExcludePlayerSource: true,
            CarryHorizonMs: 15_000);
        var ownBuffFrame = BaseFrame() with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 3_000 },
            Party = partyWithBuffer,
            Statuses = new[] { new StatusSnapshot(PlayerId, 1185, PlayerId, 15_000, 1) },
        };
        var monkWindow = BurstWindowSnapshot.Read(ownBuffFrame, boss, null, 3_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in monkOptions);
        Assert.Equal(0, monkWindow.RemainingMs);
        Assert.Equal(2_000, monkWindow.ExpectedInMs);

        var teammateBuffFrame = ownBuffFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, 786, 20, 12_000, 1) },
        };
        var monkTeammate = BurstWindowSnapshot.Read(teammateBuffFrame, boss, null, 3_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in monkOptions);
        Assert.Equal(12_000, monkTeammate.RemainingMs);
        Assert.True(monkTeammate.InActiveBurst);

        // 4. OwnBurstLeadDelayMs（自身预铺延迟）与 leadMs 推算。
        var mchLeadOptions = new BurstWindowOptions(
            OpenerDelayMs: 0,
            SelfBurstDurationMs: 20_000,
            CarryHorizonMs: 15_000,
            OwnBurstLeadDelayMs: 4_300);
        var mchCadence = new SelfBurstCadenceSnapshot(HasOwnBurst: true, LastOwnBurstSampledAtMs: 1_000, OwnBurstCount: 1);
        var mchPreLeadFrame = BaseFrame() with
        {
            Header = new CombatFrameHeader(2_800, 1, 1),
            Encounter = BaseEncounter() with { CombatElapsedMs = 2_800 },
            Party = partyWithBuffer,
        };
        var mchPreLead = BurstWindowSnapshot.Read(mchPreLeadFrame, boss, null, 2_800, in mchCadence, inOwnBurst: false, ownMajorCdRemainingMs: 118_200, in mchLeadOptions);
        Assert.False(mchPreLead.InActiveBurst);
        Assert.Equal(2_500, mchPreLead.ExpectedInMs);
        Assert.True(mchPreLead.ExpectedWithin(2_500));
        Assert.False(mchPreLead.ExpectedWithin(2_499));

        var mchInOwnFrame = mchPreLeadFrame with
        {
            Header = new CombatFrameHeader(6_000, 1, 1),
            Encounter = BaseEncounter() with { CombatElapsedMs = 6_000 },
        };
        var mchInOwn = BurstWindowSnapshot.Read(mchInOwnFrame, boss, null, 6_000, in mchCadence, inOwnBurst: true, ownMajorCdRemainingMs: 115_000, in mchLeadOptions);
        Assert.True(mchInOwn.InActiveBurst);
        Assert.Equal(19_300, mchInOwn.RemainingMs);
        Assert.Equal(700, mchInOwn.SinceBurstStartMs);
    }

    [Fact]
    public void BurstWindowSnapshotAssumesStandardRaidBuffsOnlyForSoloHighEndAndFallsBackToTimeline()
    {
        var dummy = HostileEntity(PrimaryEnemyId, new(0, 0, 5)) with { IsBoss = false, IsDummy = true };
        var soloParty = new[]
        {
            new PartyMemberSnapshot(1, PlayerId, JobId.Warrior, 100, 100, 100, 10_000, 10_000, false),
        };
        var strictOptions = new BurstWindowOptions(
            OpenerDelayMs: 5_000,
            SelfBurstDurationMs: 20_000,
            CarryHorizonMs: 15_000,
            RequireOwnBurstForSoloDummy: false);
        var requireOwnOptions = strictOptions with { RequireOwnBurstForSoloDummy = true };

        // (a) 单人高难木桩：仅在显式 HighEnd 模式或 7.0 木桩讨伐战（1191）且未开启 RequireOwnBurstForSoloDummy 时提供虚拟 120s 团辅。
        var soloAutoNonSss = BaseFrame() with
        {
            Player = BasePlayer(JobId.Warrior, 100),
            Encounter = BaseEncounter() with { CombatElapsedMs = 2_000, IsHighEndDuty = true },
            Party = soloParty,
        };
        var nonSss = BurstWindowSnapshot.Read(soloAutoNonSss, dummy, null, 2_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 40_000, in strictOptions);
        Assert.False(nonSss.InActiveBurst);
        Assert.Null(nonSss.ExpectedInMs);
        Assert.Equal(40_000, nonSss.UntilNextBurstMs);

        var soloHighEndPreBurst = soloAutoNonSss with
        {
            Encounter = soloAutoNonSss.Encounter with { DutyMode = CombatDutyMode.HighEnd },
        };
        var preBurst = BurstWindowSnapshot.Read(soloHighEndPreBurst, dummy, null, 2_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in strictOptions);
        Assert.Equal(0, preBurst.RemainingMs);
        Assert.Equal(3_000, preBurst.ExpectedInMs);

        // RequireOwnBurstForSoloDummy = true 时不模拟虚拟队友团辅，回退至自身循环（战吼就绪立即可开或等待起手）。
        var ownOnlyPre = BurstWindowSnapshot.Read(soloHighEndPreBurst, dummy, null, 2_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in requireOwnOptions);
        Assert.False(ownOnlyPre.InActiveBurst);
        Assert.Equal(3_000, ownOnlyPre.ExpectedInMs);

        var soloHighEndInBurst = soloHighEndPreBurst with
        {
            Encounter = soloHighEndPreBurst.Encounter with { CombatElapsedMs = 10_000 },
        };
        var inBurst = BurstWindowSnapshot.Read(soloHighEndInBurst, dummy, null, 10_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in strictOptions);
        Assert.Equal(15_000, inBurst.RemainingMs);
        Assert.Null(inBurst.ExpectedInMs);

        var stoneSkySeaPreBurst = soloAutoNonSss with
        {
            Header = soloAutoNonSss.Header with { TerritoryId = 1191 },
        };
        var sssPreBurst = BurstWindowSnapshot.Read(stoneSkySeaPreBurst, dummy, null, 2_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in strictOptions);
        Assert.Equal(0, sssPreBurst.RemainingMs);
        Assert.Equal(3_000, sssPreBurst.ExpectedInMs);

        var stoneSkySeaInBurst = stoneSkySeaPreBurst with
        {
            Encounter = stoneSkySeaPreBurst.Encounter with { CombatElapsedMs = 10_000 },
        };
        var sssInBurst = BurstWindowSnapshot.Read(stoneSkySeaInBurst, dummy, null, 10_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in strictOptions);
        Assert.Equal(15_000, sssInBurst.RemainingMs);
        Assert.Null(sssInBurst.ExpectedInMs);

        // (b) 单人日常木桩无团辅队友时：自身爆发已就绪可随时开，无虚拟团辅倒计时。
        var soloCasual = soloHighEndInBurst with
        {
            Encounter = soloHighEndInBurst.Encounter with { IsHighEndDuty = false },
        };
        var casual = BurstWindowSnapshot.Read(soloCasual, dummy, null, 10_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in strictOptions);
        Assert.False(casual.InActiveBurst);
        Assert.Equal(0, casual.RemainingMs);
        Assert.Equal(0, casual.UntilNextBurstMs);

        // (c) 8 人高难小队若全队无团辅职业且自身未开爆发、主爆发 CD 尚远，不会凭空假设 120s 团辅正在生效。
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
        var eightManOffBurst = BurstWindowSnapshot.Read(eightManNoBufferFrame, dummy, null, 10_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 45_000, in strictOptions);
        Assert.False(eightManOffBurst.InActiveBurst);
        Assert.Equal(45_000, eightManOffBurst.UntilNextBurstMs);
        Assert.Null(eightManOffBurst.ExpectedInMs);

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
        var timelineExpected = BurstWindowSnapshot.Read(timelineBeforeBurst, dummy, timeline, 50_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in strictOptions);
        Assert.Equal(0, timelineExpected.RemainingMs);
        Assert.Equal(10_000, timelineExpected.ExpectedInMs);

        var timelineInsideBurst = soloCasual with
        {
            Encounter = BaseEncounter() with { CombatElapsedMs = 65_000, IsHighEndDuty = false },
        };
        var timelineActive = BurstWindowSnapshot.Read(timelineInsideBurst, dummy, timeline, 65_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in strictOptions);
        Assert.Equal(15_000, timelineActive.RemainingMs);
        Assert.Null(timelineActive.ExpectedInMs);
    }

    private static (TankEnmitySpec Spec, ResolverContext Context, CombatFrame Frame) WarriorPullScenario()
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
        return (warSpec, context, pullFrame);
    }

    [Fact]
    public void TankDungeonEnmitySkipsInvincibleAttackTargetsButStillProvokes()
    {
        var (spec, context, frame) = WarriorPullScenario();
        var far = frame.Entities.Span[0];
        var near = HostileEntity(21, new(0, 0, 2)) with { IsBoss = false, IsDummy = false, IsInvincible = true };
        var invinciblePack = frame with
        {
            Entities = new[] { near, far with { IsInvincible = true } },
            EnemyList = new(Availability.Available, new[] { new EnemyListEntry(near.ObjectId, 50) { HasTopEnmity = false } }),
        };

        Assert.Equal(ResolverOutcome.NoDecision, TankDungeonEnmity.Gcd(new CountingCombatFrame(invinciblePack), context, in spec).Outcome);
        var meleeOnly = invinciblePack with { ActionStates = new[] { ReadyState(WarriorActions.HeavySwing, WarriorActions.HeavySwing.CanonicalId) } };
        Assert.Equal(ResolverOutcome.NoDecision, TankDungeonEnmity.Gcd(new CountingCombatFrame(meleeOnly), context, in spec).Outcome);

        var provoke = TankDungeonEnmity.Pull(new CountingCombatFrame(invinciblePack), context, in spec);
        Assert.Equal(ResolverOutcome.Execute, provoke.Outcome);
        Assert.Equal(WarriorActions.Provoke.Key, provoke.Intent.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(near.ObjectId), provoke.Intent.Target);
        Assert.True(provoke.Intent.AllowInvincibleTarget);

        var mixed = invinciblePack with { Entities = new[] { near, far } };
        var attack = TankDungeonEnmity.Pull(new CountingCombatFrame(mixed), context, in spec);
        Assert.Equal(ResolverOutcome.Execute, attack.Outcome);
        Assert.Equal(WarriorActions.Tomahawk.Key, attack.Intent.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(far.ObjectId), attack.Intent.Target);
        Assert.False(attack.Intent.AllowInvincibleTarget);

        var owned = mixed with
        {
            CurrentTarget = new(null),
            Entities = new[] { near, far with { InCombat = true } },
            EnemyList = new(Availability.Available, new[]
            {
                new EnemyListEntry(near.ObjectId, 100) { HasTopEnmity = true },
                new EnemyListEntry(far.ObjectId, 100) { HasTopEnmity = true },
            }),
        };
        Assert.Equal(far.ObjectId, TankDungeonEnmity.OwnedTarget(new CountingCombatFrame(owned), context, in spec)?.ObjectId);
    }

    [Fact]
    public void TankDungeonEnmityHandlesPullProvokeDebounceAndPaladinPassageHold()
    {
        var (warSpec, context, pullFrame) = WarriorPullScenario();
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
    public void HealerPartySnapshotRechecksRangeWhenPlayerHitboxChanges()
    {
        var snapshot = new HealerPartySnapshot(30f);
        var frame = BaseFrame() with
        {
            Player = BasePlayer(JobId.WhiteMage, 100),
            Party = new[] { Ally(20, JobId.DarkKnight, JobRole.Tank, 10_000, 100_000, new(31, 0, 0)) },
        };

        snapshot.Refresh(frame);
        Assert.Equal(20ul, snapshot.LowestTank?.Id);
        // 同一采样时刻，玩家半径缺失时距离从 30 变为 30.5。
        snapshot.Refresh(frame with { Player = frame.Player with { HitboxRadiusYalms = null } });
        Assert.Null(snapshot.LowestTank);
        snapshot.Refresh(frame);
        Assert.Equal(20ul, snapshot.LowestTank?.Id);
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

        var edgeAlly = new HealerAlly(30, 50, JobRole.Tank, new Vector3(5.2f, 0, 0), 0.5f);
        Assert.True(HealerPartySnapshot.Covered(edgeAlly, Vector3.Zero, PlayerId, 5f, 100));
        Assert.False(HealerPartySnapshot.Covered(edgeAlly with { HitboxRadius = 0f }, Vector3.Zero, PlayerId, 5f, 100));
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
        Assert.Equal(25, MachinistActions.Catalog.Entries.Count);
        Assert.True(MachinistActions.Catalog.TryGetEntry(new("queen-overdrive"), out var overdrive));
        Assert.Equal(MachinistJobFacts.RookOverdrive, overdrive.CanonicalId);
        Assert.True(MachinistActions.Accepts(overdrive, MachinistJobFacts.QueenOverdrive));
        Assert.False(MachinistActions.Accepts(MachinistActions.Robot, MachinistJobFacts.QueenOverdrive));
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
        harness.ConfigureActions(catalog.Entries.Select(ActionSamplerEntry.FromCatalogEntry).ToArray());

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
        var allowedOgcd = ResolverResult.Execute(baseOgcd.Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
        var filteredAllowed = AcrResolverRouter.FilterIdleOgcd(in allowedOgcd, "drg.ogcd.idle", out var allowedRule);
        Assert.Equal(ResolverOutcome.Execute, filteredAllowed.Outcome);
        Assert.True(filteredAllowed.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
        Assert.Equal("drg.ogcd.idle", allowedRule);

        var filteredBlocked = AcrResolverRouter.FilterIdleOgcd(in baseOgcd, "drg.ogcd.combat", out var blockedRule);
        Assert.Equal(ResolverOutcome.NoDecision, filteredBlocked.Outcome);
        Assert.Null(blockedRule);

        var noDecision = ResolverResult.NoDecision;
        var filteredNone = AcrResolverRouter.FilterIdleOgcd(in noDecision, "leaked.rule", out var noneRule);
        Assert.Equal(ResolverOutcome.NoDecision, filteredNone.Outcome);
        Assert.Null(noneRule);

        // TargetCompatibility == Any：仅放行 ObjectId 目标，拦截 Self。
        var anyKey = new ActionCatalogKey("any-test");
        var anyFrame = frame with
        {
            ActionStates = new[]
            {
                new ActionStateSnapshot(
                    anyKey,
                    Availability.Available,
                    CanonicalId: 12345,
                    ResolvedId: 12345,
                    IsUnlocked: true,
                    IsUsable: true,
                    CooldownDurationMs: 2_500,
                    CooldownRemainingMs: 0,
                    CurrentCharges: null,
                    MaximumCharges: null,
                    NextChargeRemainingMs: null,
                    CastTimeMs: 0,
                    AnimationLockMs: 600,
                    RecastGroup: null,
                    RangeYalms: 10f,
                    TargetCompatibility: ActionTargetCompatibility.Any,
                    IsOffCooldown: true,
                    IsResourceSufficient: true)
            },
            AoeTargeting = new AoeTargetingDecision(secondaryEnemyId, anyKey, 400, 2),
        };
        var anyState = new TestAdviceState(anyKey, "test.any");
        Assert.True(AoeTargetingHelper.TryResolveAdvice(
            anyFrame,
            10f,
            in anyState,
            static (ICombatFrame _, in EntitySnapshot _, in TestAdviceState s, out string? id) =>
            {
                id = s.RuleId;
                return IntentBuild.Gcd(s.ActionKey, ActionTarget.ForObjectId(PrimaryEnemyId));
            },
            out var anyResolved,
            out var anyRule));
        Assert.Equal(ActionTarget.ForObjectId(secondaryEnemyId), anyResolved.Intent.Target);
        Assert.Equal("test.any", anyRule);
        Assert.False(AoeTargetingHelper.TryResolveAdvice(
            anyFrame,
            10f,
            in anyState,
            static (ICombatFrame _, in EntitySnapshot _, in TestAdviceState s, out string? id) =>
            {
                id = s.RuleId;
                return IntentBuild.Gcd(s.ActionKey, ActionTarget.Self);
            },
            out _,
            out _));

        // TargetCompatibility == Ground：要求 Location 并保留原地面坐标。
        var groundKey = new ActionCatalogKey("ground-test");
        var expectedPos = new System.Numerics.Vector3(3f, 0f, 5f);
        var groundFrame = frame with
        {
            ActionStates = new[]
            {
                new ActionStateSnapshot(
                    groundKey,
                    Availability.Available,
                    CanonicalId: 23456,
                    ResolvedId: 23456,
                    IsUnlocked: true,
                    IsUsable: true,
                    CooldownDurationMs: 30_000,
                    CooldownRemainingMs: 0,
                    CurrentCharges: null,
                    MaximumCharges: null,
                    NextChargeRemainingMs: null,
                    CastTimeMs: 0,
                    AnimationLockMs: 600,
                    RecastGroup: null,
                    RangeYalms: 25f,
                    TargetCompatibility: ActionTargetCompatibility.Ground,
                    IsOffCooldown: true,
                    IsResourceSufficient: true)
            },
            AoeTargeting = new AoeTargetingDecision(secondaryEnemyId, groundKey, 300, 2),
        };
        var groundState = new TestAdviceState(groundKey, "test.ground");
        Assert.True(AoeTargetingHelper.TryResolveAdvice(
            groundFrame,
            10f,
            in groundState,
            (ICombatFrame _, in EntitySnapshot _, in TestAdviceState s, out string? id) =>
            {
                id = s.RuleId;
                return IntentBuild.Ogcd(s.ActionKey, target: ActionTarget.ForLocation(expectedPos));
            },
            out var groundResolved,
            out var groundRule));
        Assert.Equal(ActionTargetKind.Location, groundResolved.Intent.Target.Kind);
        Assert.Equal(expectedPos, groundResolved.Intent.Target.Location);
        Assert.Equal("test.ground", groundRule);

        // TryFindAreaAction 支持纯 DoT 动作（Potency == 0 且带目标侧 AoE DoT），ScoreCircleSpec 计入 DoT 增量收益。
        var pureDotSpec = SimulatedActionSpec.Ogcd(37012, recastMs: 120_000, rangeYalms: 25f) with
        {
            Potency = 0,
            AoeRadiusYalms = 5f,
            AoeAppliesTargetStatuses = true,
            AppliedStatuses = [new SimulatedAppliedStatus(3883, 15_000, Potency: 140)]
        };
        Assert.True(AoeTargetingHelper.TryFindAreaAction([pureDotSpec], 37012, out var matchedDot, requireHostileOrigin: true));
        var dotContext = new AoeTargetingContext(
            new[] { new AoeTargetCandidate(primary, 10), new AoeTargetCandidate(secondary, 10) },
            new[] { primary, secondary },
            ReadOnlyMemory<EntitySnapshot>.Empty,
            PrimaryEnemyId);
        var dotScored = AoeTargetingHelper.ScoreCircleSpec(
            frame, in dotContext, dotContext.Candidates.Span[0], primary.PositionYalms!.Value, new ActionCatalogKey("baneful"), in matchedDot);
        Assert.True(dotScored.IsValid);
        Assert.Equal(1400d, dotScored.EstimatedPotency, 1);

        // GcdForecastFrame 在 GCD 滚动期内将已解锁且冷却 <= GcdRemainingMs 的 GCD 推进至就绪。
        var rollingFrame = frame with
        {
            DamageDashMaxRangeYalms = 8f,
            ExecutionWindow = frame.ExecutionWindow with { CanSubmitGcd = false, GcdRemainingMs = 600 },
            FieldWaymarks = default(FieldWaymarkSnapshot).With(FieldWaymarkSlot.A, Vector3.UnitZ),
            TargetSigns = default(TargetSignSnapshot).With(TargetSignSlot.Attack1, PrimaryEnemyId),
            NextPartyRaidBuffInMs = 1_200L,
            AnyPartyInterruptReady = true,
            ActionStates = new[]
            {
                new ActionStateSnapshot(
                    DragoonActions.DoomSpike.Key,
                    Availability.Available,
                    CanonicalId: DragoonJobFacts.DoomSpikeId,
                    ResolvedId: DragoonJobFacts.DoomSpikeId,
                    IsUnlocked: true,
                    IsUsable: false,
                    CooldownDurationMs: 2_500,
                    CooldownRemainingMs: 600,
                    CurrentCharges: null,
                    MaximumCharges: null,
                    NextChargeRemainingMs: null,
                    CastTimeMs: 0,
                    AnimationLockMs: 600,
                    RecastGroup: null,
                    RangeYalms: 10f,
                    TargetCompatibility: ActionTargetCompatibility.Hostile,
                    IsOffCooldown: false,
                    IsResourceSufficient: true)
            }
        };
        var forecast = new GcdForecastFrame();
        var prepared = forecast.Prepare(rollingFrame, DragoonActions.Catalog);
        try
        {
            Assert.Equal(8f, prepared.DamageDashMaxRangeYalms);
            Assert.True(prepared.ExecutionWindow.CanSubmitGcd);
            Assert.Equal(0L, prepared.ExecutionWindow.GcdRemainingMs);
            Assert.True(prepared.FieldWaymarks.TryGet(FieldWaymarkSlot.A, out var position));
            Assert.Equal(Vector3.UnitZ, position);
            Assert.True(prepared.TargetSigns.TryGetTarget(TargetSignSlot.Attack1, out var target));
            Assert.Equal(PrimaryEnemyId, target);
            Assert.Equal(1_200L, prepared.NextPartyRaidBuffInMs);
            Assert.True(prepared.AnyPartyInterruptReady);
            var stateAfter = FrameQuery.Action(prepared, DragoonActions.DoomSpike.Key);
            Assert.True(stateAfter?.IsUsable);
            Assert.True(stateAfter?.IsOffCooldown);
            Assert.Equal(0L, stateAfter?.CooldownRemainingMs);
        }
        finally
        {
            forecast.Clear();
        }
    }

    [Fact]
    public void SelfBurstCadenceTrackerAndTimelineBurstStartQueriesWorkAcrossTimelineAndSelfCadence()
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

        // 1. 时间轴爆发窗权威驱动。
        var boss = HostileEntity(PrimaryEnemyId, new(0, 0, 5)) with { IsBoss = true, IsDummy = false };
        var options = new BurstWindowOptions(OpenerDelayMs: 5_000, SelfBurstDurationMs: 20_000, CarryHorizonMs: 15_000);
        var f0 = BaseFrame() with { Header = new CombatFrameHeader(0, 1, 1) };
        var p1At0 = BurstWindowSnapshot.Read(f0, boss, timeline, 0, default, false, null, in options);
        Assert.Equal(BurstSource.Timeline, p1At0.Source);
        Assert.Null(p1At0.SinceBurstStartMs);
        Assert.Equal(1_400L, p1At0.UntilNextBurstMs);
        Assert.False(p1At0.InActiveBurst);

        var p1At10 = BurstWindowSnapshot.Read(f0, boss, timeline, 10_000, default, false, null, in options);
        Assert.Equal(8_600L, p1At10.SinceBurstStartMs);
        Assert.Equal(0L, p1At10.UntilNextBurstMs);
        Assert.Equal(15_400L, p1At10.RemainingMs);
        Assert.True(p1At10.InActiveBurst);
        Assert.True(p1At10.IsWithinBurstWindow(20_000));

        var p1At60 = BurstWindowSnapshot.Read(f0, boss, timeline, 60_000, default, false, null, in options);
        Assert.Null(p1At60.SinceBurstStartMs);
        Assert.Equal(63_500L, p1At60.UntilNextBurstMs);
        Assert.False(p1At60.InActiveBurst);
        Assert.False(p1At60.IsWithinBurstWindow(25_000, 2_500));

        // 2. SelfBurstCadenceTracker 只追踪自身核心爆发上升沿（带 30s 不应期）与 60s 偶数/奇数窗交替。
        CombatFrame FrameAt(long ms, bool inCombat = true) =>
            BaseFrame() with
            {
                Header = new CombatFrameHeader(ms, 1, 1),
                Encounter = BaseEncounter() with { InCombat = inCombat, CombatElapsedMs = inCombat ? ms : null },
                Party = new[] { new PartyMemberSnapshot(2, 20, JobId.Bard, 100, 100, 100, 10_000, 10_000, false) },
            };

        var tracker = new SelfBurstCadenceTracker();
        tracker.ObserveOwnBurst(FrameAt(5_000), ownBurstActive: true);
        tracker.ObserveOwnBurst(FrameAt(10_000), ownBurstActive: true);
        var cadence1 = tracker.Snapshot;
        Assert.True(cadence1.HasOwnBurst);
        Assert.Equal(1, cadence1.OwnBurstCount);
        Assert.True(cadence1.IsCurrentBurstMajorFor60sJob);
        Assert.False(cadence1.IsNextBurstMajorFor60sJob);
        Assert.Equal(5_000L, cadence1.SinceLastOwnBurstMs(FrameAt(10_000)));
        Assert.Equal(80_000L, cadence1.UntilNextMajorBurstMsFor60sJob(own60sCdRemainingMs: 20_000, inOwn60sBurstNow: false));

        // 30s 不应期内再次出现自身爆发信号不会重复递增 OwnBurstCount。
        tracker.ObserveOwnBurst(FrameAt(25_000), ownBurstActive: false);
        tracker.ObserveOwnBurst(FrameAt(28_000), ownBurstActive: true);
        Assert.Equal(1, tracker.Snapshot.OwnBurstCount);

        // 35s 停手错峰后在 155s（无时间轴）再次开爆发，零 % 120_000 误判：主 CD 就绪即 Ready。
        tracker.ObserveOwnBurst(FrameAt(65_000), ownBurstActive: false);
        var p2At155Pre = BurstWindowSnapshot.Read(FrameAt(155_000), boss, null, 155_000, tracker.Snapshot, inOwnBurst: false, ownMajorCdRemainingMs: 0, in options);
        Assert.Equal(BurstSource.SelfCadence, p2At155Pre.Source);
        Assert.Equal(0L, p2At155Pre.UntilNextBurstMs);
        Assert.Equal(0L, p2At155Pre.ExpectedInMs);

        // 60s 职业第 2 次小爆发（OwnBurstCount=2）：Even=false（下次是大爆发），UntilNextMajorBurstMs = own60sCd。
        tracker.ObserveOwnBurst(FrameAt(65_000), ownBurstActive: true);
        var cadence2 = tracker.Snapshot;
        Assert.Equal(2, cadence2.OwnBurstCount);
        Assert.False(cadence2.IsCurrentBurstMajorFor60sJob);
        Assert.True(cadence2.IsNextBurstMajorFor60sJob);
        Assert.Equal(35_000L, cadence2.UntilNextMajorBurstMsFor60sJob(own60sCdRemainingMs: 35_000, inOwn60sBurstNow: false));

        tracker.ObserveOwnBurst(FrameAt(160_000, inCombat: false), ownBurstActive: false);
        Assert.False(tracker.Snapshot.HasOwnBurst);
        Assert.Null(tracker.Snapshot.SinceLastOwnBurstMs(FrameAt(160_000, inCombat: false)));

        // 3. IsWithinPostBurstWindow 边界检查。
        var nullSnap = new BurstWindowSnapshot(BurstSource.SelfCadence, TimelineBurstPolicy.Unspecified, 0, long.MaxValue, 0, null, 0, null, null, 0, false, 0);
        Assert.False(nullSnap.IsWithinPostBurstWindow(0, 20_000));
        var activeSnap = nullSnap with { SinceBurstStartMs = 10_000, InActiveBurst = true, OwnBurstCount = 1 };
        Assert.True(activeSnap.IsWithinPostBurstWindow(0, 10_000));
        Assert.True(activeSnap.IsWithinPostBurstWindow(10_000, 20_000));
        Assert.False(activeSnap.IsWithinPostBurstWindow(10_001, 20_000));
        Assert.False(activeSnap.IsWithinPostBurstWindow(0, 9_999));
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
    public void BurstWindowOptionsDisallowNullBossByDefaultAndZeroModuloAfterDowntime()
    {
        var defaultOptions = new BurstWindowOptions(
            OpenerDelayMs: 5_000,
            SelfBurstDurationMs: 20_000,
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
        Assert.Equal(
            default(BurstWindowSnapshot) with { NextTimelineBurstInMs = long.MaxValue },
            BurstWindowSnapshot.Read(soloHighEndNullBoss, nullBoss, null, 10_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in defaultOptions));

        var soloWindow = BurstWindowSnapshot.Read(soloHighEndNullBoss, nullBoss, null, 10_000, default, inOwnBurst: false, ownMajorCdRemainingMs: 0, in optInNullBossOptions);
        Assert.Equal(15_000, soloWindow.RemainingMs);
        Assert.Null(soloWindow.ExpectedInMs);

        // 停手漂移后（CombatElapsedMs = 155_000/165_000），无时间轴时彻底放弃取模，以自身核心爆发 CD/状态重锚。
        var driftedFrame = BaseFrame() with
        {
            Header = new CombatFrameHeader(165_000, 1, 1),
            Encounter = BaseEncounter() with { CombatElapsedMs = 165_000, IsHighEndDuty = true },
            Party = new[]
            {
                new PartyMemberSnapshot(2, 20, JobId.Bard, 100, 100, 100, 10_000, 10_000, false),
            },
        };
        var cadenceDrifted = new SelfBurstCadenceSnapshot(HasOwnBurst: true, LastOwnBurstSampledAtMs: 155_000, OwnBurstCount: 2);
        var reanchored = BurstWindowSnapshot.Read(
            driftedFrame,
            nullBoss,
            null,
            165_000,
            in cadenceDrifted,
            inOwnBurst: true,
            ownMajorCdRemainingMs: 110_000,
            in optInNullBossOptions);
        Assert.True(reanchored.InActiveBurst);
        Assert.Equal(10_000, reanchored.RemainingMs);
        Assert.Equal(10_000, reanchored.SinceBurstStartMs);
        Assert.Null(reanchored.ExpectedInMs);

        // 未观测到自身爆发但自身主 CD 距下次还有 4_000ms，叠加上 leadMs = 1_500ms 推算出 2_500ms 预期倒计时。
        var preBurstWithLead = BurstWindowSnapshot.Read(
            driftedFrame,
            nullBoss,
            null,
            165_000,
            default,
            inOwnBurst: false,
            ownMajorCdRemainingMs: 4_000,
            in optInNullBossOptions,
            leadMs: 1_500);
        Assert.False(preBurstWithLead.InActiveBurst);
        Assert.Equal(0, preBurstWithLead.RemainingMs);
        Assert.Equal(2_500, preBurstWithLead.ExpectedInMs);

        // 野队队友在 60s 乱开团辅也不会污染后续非爆发期的 SelfCadence 状态。
        var chaoticFrame = driftedFrame with
        {
            Header = new CombatFrameHeader(62_000, 1, 1),
            Encounter = BaseEncounter() with { CombatElapsedMs = 62_000, IsHighEndDuty = false },
            Statuses = new[] { new StatusSnapshot(PlayerId, 786, 20, 12_000, 1) },
        };
        var tracker = new SelfBurstCadenceTracker();
        tracker.ObserveOwnBurst(chaoticFrame, ownBurstActive: false);
        Assert.False(tracker.Snapshot.HasOwnBurst);
        Assert.Equal(0, tracker.Snapshot.OwnBurstCount);

        var chaoticActive = BurstWindowSnapshot.Read(
            chaoticFrame,
            nullBoss,
            null,
            62_000,
            tracker.Snapshot,
            inOwnBurst: false,
            ownMajorCdRemainingMs: 40_000,
            in optInNullBossOptions);
        Assert.True(chaoticActive.InActiveBurst);
        Assert.Equal(12_000, chaoticActive.ActiveRaidBuffRemainingMs);

        var afterChaotic = chaoticFrame with { Statuses = Array.Empty<StatusSnapshot>() };
        var afterChaoticSnap = BurstWindowSnapshot.Read(
            afterChaotic,
            nullBoss,
            null,
            78_000,
            tracker.Snapshot,
            inOwnBurst: false,
            ownMajorCdRemainingMs: 40_000,
            in optInNullBossOptions);
        Assert.False(afterChaoticSnap.InActiveBurst);
        Assert.Equal(40_000, afterChaoticSnap.UntilNextBurstMs);
    }
}
