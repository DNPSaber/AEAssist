using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 2D 战术雷达 AoE 残留根因回归测试：覆盖脱战纪元对齐、CastCancelled 清理、
/// 内置组件超时/死亡回收、AutoHazardSensor 脱战与断线/死亡过滤及快照清空。
/// </summary>
public sealed class RadarAoeResidualRegressionTests
{
    private const ulong PlayerId = 1001UL;
    private const ulong BossId = 9001UL;
    private const ulong AllyId = 2001UL;
    private const uint CastActionId = 41001u;
    private const uint ClearActionId = 41002u;
    private const uint TetherActionId = 87u;

    private sealed class SimpleHazardModule : EncounterModule
    {
        private readonly uint _actionId;
        private readonly uint _clearOnEventCastActionId;
        private readonly float _delayAfterCastSec;

        public SimpleHazardModule(uint actionId, uint clearOnEventCastActionId = 0u, float delayAfterCastSec = 0f)
            : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
        {
            _actionId = actionId;
            _clearOnEventCastActionId = clearOnEventCastActionId;
            _delayAfterCastSec = delayAfterCastSec;
            OnInitializeComponents();
        }

        public SimpleAoeComponent Simple { get; private set; } = null!;
        public Cleave CleaveComp { get; private set; } = null!;
        public ConcentricAoeComponent ConcentricComp { get; private set; } = null!;
        public RotatingAoeComponent RotatingComp { get; private set; } = null!;

        protected override void OnInitializeComponents()
        {
            Simple = ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                _actionId,
                HazardShape.Circle,
                param1: 6f,
                defaultDurationSec: 4f,
                delayAfterCastSec: _delayAfterCastSec,
                clearOnEventCastActionId: _clearOnEventCastActionId));
            CleaveComp = ActivatePersistentComponent(new Cleave(
                this,
                _actionId + 10u,
                HazardShape.Cone,
                param1: 12f,
                param2: 0.7f));
            ConcentricComp = ActivatePersistentComponent(new ConcentricAoeComponent(
                this,
                [_actionId + 20u, _actionId + 21u],
                [0f, 5f],
                [6f, 12f],
                intervalSec: 1.5f));
            RotatingComp = ActivatePersistentComponent(new RotatingAoeComponent(
                this,
                _actionId + 30u,
                _actionId + 31u,
                HazardShape.Rect,
                param1: 15f,
                param2: 3f,
                incrementRad: 0.5f,
                timeBetweenActivationsSec: 1.0f,
                maxRotations: 4));
        }
    }

    private sealed class EcsCastBoundModule : EcsEncounterModule
    {
        public EcsCastBoundModule()
            : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
        {
        }

        public override string DutyKey => "test_ecs_cancel";
        public override uint TerritoryId => 9998u;

        protected override void BuildBlueprint(DutyEcsBuilder builder)
        {
            builder.SimpleAoe(CastActionId, HazardShape.Circle, param1: 5f, defaultDurationSec: 5f);
        }
    }

    private sealed class TestMultiBossScript : MultiBossEncounterScript
    {
        public TestMultiBossScript()
        {
            Stage1 = new SimpleHazardModule(CastActionId);
            Stage2 = new SimpleHazardModule(CastActionId + 100u);
            RegisterBoss(Stage1, bossDataId: 111u, ArenaBoundsSpec.Circle(Vector2.Zero, 20f));
            RegisterBoss(Stage2, bossDataId: 222u, ArenaBoundsSpec.Circle(new Vector2(100f, 0f), 20f));
        }

        public SimpleHazardModule Stage1 { get; }
        public SimpleHazardModule Stage2 { get; }
        public override string DutyKey => "test_multi_boss";
        public override uint TerritoryId => 9997u;
    }

    [Fact]
    public void ResetActiveStageStateClearsStaleHazardsWithoutDroppingStageIndex()
    {
        var script = new TestMultiBossScript();
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        var boss = MakeBoss(BossId, dataId: 222u, pos: new Vector3(100f, 0f, 0f));
        var castStart = new CombatEvent(CombatEventKind.CastStarted, BossId, CastActionId + 100u, 180_000L, 1, 1UL);
        var frame1 = MakeFrame(180_000L, Vector3.Zero, inCombat: true, entities: [boss], events: [castStart]);
        script.SyncActiveBoss(in frame1);
        Assert.Equal(1, script.ActiveBossIndex);

        var world1 = tracker.ProcessFrame(in frame1, script.ActiveBossModule);
        script.Stage2.Update(in world1);
        sink.BeginFrame(world1.NowSec);
        script.Stage2.Emit(in world1, sink);
        Assert.Equal(1, sink.Hazards.Length);

        // 脱战重置：保留 ActiveBossIndex == 1，但清空活跃阶段残留 AoE。
        tracker.Reset();
        script.ResetActiveStageState();
        Assert.Equal(1, script.ActiveBossIndex);
        Assert.Equal(0, script.Stage2.Simple.ActiveCount);

        var frame2 = MakeFrame(200_000L, Vector3.Zero, inCombat: false, entities: [boss]);
        var world2 = tracker.ProcessFrame(in frame2, script.ActiveBossModule);
        sink.BeginFrame(200f);
        sink.SetEncounterTimeOffset(200f - world2.NowSec);
        script.Stage2.Emit(in world2, sink);
        Assert.Equal(0, sink.Hazards.Length);
    }

    [Fact]
    public void EncounterHostResetRunPreserveStageClearsSingleBossScriptHazards()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.Radar.Enabled = true;
        config.Mechanics.CustomDutiesDirectory = FindDutiesDirectory();
        var scriptCache = Path.Combine(Path.GetTempPath(), "ae4-residual-host-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var host = new EncounterHost(config, computeClock: new ZeroClock(), scriptCacheDirectoryOverride: scriptCache);
            const uint origenicsTerritoryId = 1208u;
            const ulong helperId = 1073762146UL;
            const uint herpekarisPoisonActionId = 38518u;
            var pos = new Vector3(-87.75f, -120f, -181.13f);

            host.PrewarmTerritoryForReplay(origenicsTerritoryId, TimeSpan.FromSeconds(30));
            var sink = new EncounterMechanicSink();

            var castEvent = new CombatEvent(CombatEventKind.CastStarted, helperId, herpekarisPoisonActionId, 180_000L, 1, 1UL);
            var helper = new EntitySnapshot(
                ObjectId: helperId,
                DataId: 16774u,
                Category: CombatEntityCategory.Friendly,
                PositionYalms: pos,
                HitboxRadiusYalms: 0.5f,
                FacingRadians: 0f,
                IsMoving: false,
                IsCasting: true,
                CastActionId: herpekarisPoisonActionId,
                CastRemainingMs: 5_000L,
                IsTargetable: false,
                IsHostile: false,
                IsDead: false,
                InCombat: false,
                CurrentHp: 100u,
                MaxHp: 100u,
                CurrentMp: 0u,
                MaxMp: 0u,
                CurrentTargetObjectId: null)
            {
                ObjectKind = EntityObjectKind.BattleNpc,
                CastLocation = pos,
                CastTotalMs = 5_000L
            };

            var frame1 = MakeFrame(180_000L, pos, inCombat: true, entities: [MakeBoss(9002UL, 16773u, pos), helper], events: [castEvent], territoryId: origenicsTerritoryId);
            sink.BeginFrame(180f);
            host.EvaluateFrame(in frame1, 180f, 1L, sink);
            Assert.True(sink.Hazards.Length >= 1);

            // 非团灭脱战调用 ResetRun(preserveStage: true) 后，旧纪元残留必须立刻清空。
            host.ResetRun(preserveStage: true);
            var frame2 = MakeFrame(190_000L, pos, inCombat: false, entities: [], territoryId: origenicsTerritoryId);
            sink.BeginFrame(190f);
            host.EvaluateFrame(in frame2, 190f, 1L, sink);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            try
            {
                if (Directory.Exists(scriptCache))
                    Directory.Delete(scriptCache, recursive: true);
            }
            catch
            {
                // 忽略临时脚本缓存目录清理时的延迟释放。
            }
        }
    }

    [Fact]
    public void CastCancelledClearsStandardComponentsAndEcsBoundToCastHazards()
    {
        var tracker = new EncounterWorldTracker();
        var module = new SimpleHazardModule(CastActionId);
        var sink = new EncounterMechanicSink();

        var boss = MakeBoss(BossId, dataId: 111u, pos: Vector3.Zero);
        var frame1 = MakeFrame(
            10_000L,
            Vector3.Zero,
            inCombat: true,
            entities: [boss],
            events:
            [
                new CombatEvent(CombatEventKind.CastStarted, BossId, CastActionId, 10_000L, 1, 1UL),
                new CombatEvent(CombatEventKind.CastStarted, BossId, CastActionId + 10u, 10_000L, 1, 2UL),
                new CombatEvent(CombatEventKind.CastStarted, BossId, CastActionId + 20u, 10_000L, 1, 3UL),
                new CombatEvent(CombatEventKind.CastStarted, BossId, CastActionId + 30u, 10_000L, 1, 4UL)
            ]);
        var w1 = tracker.ProcessFrame(in frame1, module);
        sink.BeginFrame(w1.NowSec);
        module.Update(in w1);
        module.Emit(in w1, sink);
        Assert.Equal(4, sink.Hazards.Length);

        var frame2 = MakeFrame(
            10_500L,
            Vector3.Zero,
            inCombat: true,
            entities: [boss],
            events:
            [
                new CombatEvent(CombatEventKind.CastCancelled, BossId, CastActionId, 10_500L, 1, 5UL),
                new CombatEvent(CombatEventKind.CastCancelled, BossId, CastActionId + 10u, 10_500L, 1, 6UL),
                new CombatEvent(CombatEventKind.CastCancelled, BossId, CastActionId + 20u, 10_500L, 1, 7UL),
                new CombatEvent(CombatEventKind.CastCancelled, BossId, CastActionId + 30u, 10_500L, 1, 8UL)
            ]);
        var w2 = tracker.ProcessFrame(in frame2, module);
        sink.BeginFrame(w2.NowSec);
        module.Update(in w2);
        module.Emit(in w2, sink);
        Assert.Equal(0, sink.Hazards.Length);

        // 验证 ECS BoundToCast 危险在 CastCancelled -> MechEventKind.CastInterrupted 后被立即回收。
        var ecsTracker = new EncounterWorldTracker();
        var ecs = new EcsCastBoundModule();
        ecs.ResetRun();
        var ew1 = ecsTracker.ProcessFrame(
            MakeFrame(10_000L, Vector3.Zero, inCombat: true, entities: [boss], events: [new CombatEvent(CombatEventKind.CastStarted, BossId, CastActionId, 10_000L, 1, 1UL)]),
            ecs);
        ecs.Update(in ew1);
        Assert.Equal(1, ecs.MechWorld.Hazards.Count);

        var ew2 = ecsTracker.ProcessFrame(
            MakeFrame(10_500L, Vector3.Zero, inCombat: true, entities: [boss], events: [new CombatEvent(CombatEventKind.CastCancelled, BossId, CastActionId, 10_500L, 1, 2UL)]),
            ecs);
        ecs.Update(in ew2);
        Assert.Equal(0, ecs.MechWorld.Hazards.Count);
    }

    [Fact]
    public void BuiltInComponentsExpireOnTimeoutAndMissedEventCast()
    {
        var tracker = new EncounterWorldTracker();
        var module = new SimpleHazardModule(CastActionId, clearOnEventCastActionId: ClearActionId, delayAfterCastSec: 1.0f);
        var sink = new EncounterMechanicSink();
        var boss = MakeBoss(BossId, dataId: 111u, pos: Vector3.Zero);

        var f1 = MakeFrame(
            10_000L,
            Vector3.Zero,
            inCombat: true,
            entities: [boss],
            events:
            [
                new CombatEvent(CombatEventKind.CastStarted, BossId, CastActionId, 10_000L, 1, 1UL),
                new CombatEvent(CombatEventKind.CastStarted, BossId, CastActionId + 10u, 10_000L, 1, 2UL),
                new CombatEvent(CombatEventKind.CastStarted, BossId, CastActionId + 20u, 10_000L, 1, 3UL),
                new CombatEvent(CombatEventKind.CastStarted, BossId, CastActionId + 30u, 10_000L, 1, 4UL)
            ]);
        var w1 = tracker.ProcessFrame(in f1, module);
        module.Update(in w1);
        sink.BeginFrame(w1.NowSec);
        module.Emit(in w1, sink);
        Assert.Equal(4, sink.Hazards.Length);

        // 推进 15 秒（远超各组件超时与 delayed queue stale timeout 6s），即使漏收 ActionEffect 也必须全部清退。
        var f2 = MakeFrame(25_000L, Vector3.Zero, inCombat: true, entities: [boss]);
        var w2 = tracker.ProcessFrame(in f2, module);
        module.Update(in w2);
        sink.BeginFrame(w2.NowSec);
        module.Emit(in w2, sink);
        Assert.Equal(0, sink.Hazards.Length);
    }

    [Fact]
    public void AutoHazardSensorPrunesDeadEntitiesTargetTetherBreakAndOutOfCombatEvents()
    {
        var data = new MockMemApiData();
        data.SetActionGeometry(CastActionId, new ActionGeometryInfo(CastType: 7, EffectRange: 5, XAxisModifier: 0, TargetArea: true));
        var sensor = new AutoHazardSensor(data);
        Span<HazardPrimitive> dest = new HazardPrimitive[8];

        var aliveBoss = MakeBoss(BossId, 100u, new Vector3(0f, 0f, -10f));
        var deadBoss = aliveBoss with { IsDead = true, CurrentHp = 0u };
        var aliveAlly = MakeAlly(AllyId, new Vector3(6f, 0f, 0f), isDead: false);
        var deadAlly = MakeAlly(AllyId, new Vector3(6f, 0f, 0f), isDead: true);

        // 1. 战斗中摄入连线，随后由目标端（AllyId）发出的 TetherBroken 必须清除连线。
        var f1 = MakeFrame(
            10_000L,
            Vector3.Zero,
            inCombat: true,
            entities: [aliveBoss, aliveAlly],
            party: [MakeParty(1, PlayerId, Vector3.Zero), MakeParty(2, AllyId, new Vector3(6f, 0f, 0f))],
            events: [new CombatEvent(CombatEventKind.Tether, BossId, TetherActionId, 10_000L, 1, 1UL, TargetObjectId: AllyId)]);
        Assert.Equal(1, sensor.SenseHazards(in f1, dest, nowSec: 10f));

        var f2 = MakeFrame(
            10_200L,
            Vector3.Zero,
            inCombat: true,
            entities: [aliveBoss, aliveAlly],
            party: [MakeParty(1, PlayerId, Vector3.Zero), MakeParty(2, AllyId, new Vector3(6f, 0f, 0f))],
            events: [new CombatEvent(CombatEventKind.TetherBroken, AllyId, TetherActionId, 10_200L, 1, 2UL)]);
        Assert.Equal(0, sensor.SenseHazards(in f2, dest, nowSec: 10.2f));

        // 2. 队友阵亡时立刻回收其头顶标点，不再继续渲染残圈。
        var f3 = MakeFrame(
            11_000L,
            Vector3.Zero,
            inCombat: true,
            entities: [aliveBoss, aliveAlly],
            party: [MakeParty(1, PlayerId, Vector3.Zero), MakeParty(2, AllyId, new Vector3(6f, 0f, 0f))],
            events: [new CombatEvent(CombatEventKind.Headmarker, BossId, 999u, 11_000L, 1, 3UL, TargetObjectId: AllyId)]);
        Assert.Equal(1, sensor.SenseHazards(in f3, dest, nowSec: 11f));

        var f4 = MakeFrame(
            11_100L,
            Vector3.Zero,
            inCombat: true,
            entities: [aliveBoss, deadAlly],
            party: [MakeParty(1, PlayerId, Vector3.Zero), MakeParty(2, AllyId, new Vector3(6f, 0f, 0f), isDead: true)]);
        Assert.Equal(0, sensor.SenseHazards(in f4, dest, nowSec: 11.1f));

        // 3. 施法者末帧死亡时不得晋升为 trailing cast。
        var castingBoss = aliveBoss with
        {
            IsCasting = true,
            CastActionId = CastActionId,
            CastRemainingMs = 200L,
            CastLocation = new Vector3(2f, 0f, 2f)
        };
        var f5 = MakeFrame(12_000L, Vector3.Zero, inCombat: true, entities: [castingBoss]);
        Assert.Equal(1, sensor.SenseHazards(in f5, dest, nowSec: 12f));

        var f6 = MakeFrame(12_050L, Vector3.Zero, inCombat: true, entities: [deadBoss]);
        Assert.Equal(0, sensor.SenseHazards(in f6, dest, nowSec: 12.05f));

        // 4. 明确脱战时（Player.InCombat == false）通用 MapEffect 不得新建 AoE 禁区。
        var f7 = MakeFrame(
            13_000L,
            Vector3.Zero,
            inCombat: false,
            entities: [],
            events:
            [
                new CombatEvent(CombatEventKind.MapEffect, BossId, 0x00020001u, 13_000L, 1, 4UL, AuxiliaryValue: 1u)
                {
                    EffectPositionYalms = new Vector3(1f, 0f, 1f)
                }
            ]);
        Assert.Equal(0, sensor.SenseHazards(in f7, dest, nowSec: 13f));
    }

    [Fact]
    public void StandaloneRadarTracksWaymarkMovesAndRemovalBeforeCombat()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = false;
        config.Mechanics.Radar.Enabled = true;
        config.Mechanics.AsyncSolverEnabled = false;
        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var coordinator = new MechanicsCoordinator(
            config, host, new AutoHazardSensor(new MockMemApiData()), new MechanicsSolveDispatcher(config, clock),
            new MechanicsWorldHintsChannel(), new MechanicsUnplannedHitTracker());

        var first = MakeFrame(10_000L, Vector3.Zero, inCombat: false, entities: []) with
        {
            FieldWaymarks = default(FieldWaymarkSnapshot).With(FieldWaymarkSlot.A, new Vector3(0f, 0f, -10f))
        };
        coordinator.OnCombatFrame(in first, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coordinator.TryGetSnapshot(out var snapshot));
        Assert.True(snapshot.FieldWaymarks.TryGet(FieldWaymarkSlot.A, out var original));
        Assert.Equal(new Vector3(0f, 0f, -10f), original);

        var destination = new Vector3(4f, 0f, -7f);
        var moved = first with
        {
            Header = first.Header with { SampledAtMs = 10_100L },
            FieldWaymarks = first.FieldWaymarks.With(FieldWaymarkSlot.A, destination)
        };
        coordinator.OnCombatFrame(in moved, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coordinator.TryGetSnapshot(out snapshot));
        Assert.True(snapshot.FieldWaymarks.TryGet(FieldWaymarkSlot.A, out var updated));
        Assert.Equal(destination, updated);

        var cleared = first with { Header = first.Header with { SampledAtMs = 10_200L }, FieldWaymarks = default };
        coordinator.OnCombatFrame(in cleared, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coordinator.TryGetSnapshot(out snapshot));
        Assert.Equal(0, snapshot.FieldWaymarks.Count);
    }

    [Fact]
    public void CoordinatorClearsRadarSnapshotOnUnavailableAndDeathAndMarksCombatState()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.Radar.Enabled = true;
        config.Mechanics.AsyncSolverEnabled = false;
        var data = new MockMemApiData();
        data.SetActionGeometry(CastActionId, new ActionGeometryInfo(CastType: 7, EffectRange: 5, XAxisModifier: 0, TargetArea: true));
        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(data),
            new MechanicsSolveDispatcher(config, clock),
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker());

        var boss = MakeBoss(BossId, 100u, Vector3.Zero) with
        {
            IsCasting = true,
            CastActionId = CastActionId,
            CastRemainingMs = 3_000L,
            CastLocation = new Vector3(2f, 0f, 2f)
        };
        var liveFrame = MakeFrame(10_000L, new Vector3(0f, 0f, 4f), inCombat: true, entities: [boss]);
        coordinator.OnCombatFrame(in liveFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coordinator.IsRadarVisible);
        Assert.True(coordinator.TryGetSnapshot(out var snap));
        Assert.True(snap.InCombat);
        Assert.Equal(1, snap.HazardCount);

        // 不可执行帧（玩家死亡）立即清空雷达快照，避免残留冻结的红圈。
        var deadFrame = liveFrame with
        {
            Header = liveFrame.Header with { SampledAtMs = 10_100L },
            Player = liveFrame.Player with { IsDead = true }
        };
        coordinator.OnCombatFrame(in deadFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.False(coordinator.IsRadarVisible);
        Assert.False(coordinator.TryGetSnapshot(out _));

        // 恢复后重新生成快照，OnFrameUnavailable 也必须清空快照。
        var resumeFrame = liveFrame with { Header = liveFrame.Header with { SampledAtMs = 10_200L } };
        coordinator.OnCombatFrame(in resumeFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.True(coordinator.TryGetSnapshot(out _));
        coordinator.OnFrameUnavailable();
        Assert.False(coordinator.IsRadarVisible);
        Assert.False(coordinator.TryGetSnapshot(out _));
    }

    private static CombatFrame MakeFrame(
        long sampledAtMs,
        Vector3 playerPos,
        bool inCombat,
        EntitySnapshot[] entities,
        PartyMemberSnapshot[]? party = null,
        CombatEvent[]? events = null,
        uint territoryId = 9999u) => new()
    {
        Header = new CombatFrameHeader(sampledAtMs, territoryId, 1UL),
        Encounter = new EncounterSnapshot { TerritoryId = territoryId, InCombat = inCombat },
        Player = new PlayerSnapshot(PlayerId, JobId.BlackMage, 100, playerPos, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: inCombat)
        {
            Role = JobRole.MagicDps
        },
        Entities = entities,
        Party = party ?? [],
        Events = events is { Length: > 0 }
            ? new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), events)
            : default
    };

    private static EntitySnapshot MakeBoss(ulong id, uint dataId, Vector3 pos) => new(
        ObjectId: id,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: pos,
        HitboxRadiusYalms: 3f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        IsBoss = true,
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static EntitySnapshot MakeAlly(ulong id, Vector3 pos, bool isDead) => new(
        ObjectId: id,
        DataId: 0u,
        Category: CombatEntityCategory.PartyMember,
        PositionYalms: pos,
        HitboxRadiusYalms: 0.5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: false,
        IsDead: isDead,
        InCombat: true,
        CurrentHp: isDead ? 0u : 100_000u,
        MaxHp: 100_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.Player
    };

    private static PartyMemberSnapshot MakeParty(byte slot, ulong id, Vector3 pos, bool isDead = false) =>
        new(slot, id, JobId.WhiteMage, 100, isDead ? 0u : 100_000u, 100_000u, 10_000u, 10_000u, isDead)
        {
            PositionYalms = pos,
            IsTargetable = true,
            Role = JobRole.Healer
        };

    private static string FindDutiesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
            dir = dir.Parent;
        return Path.Combine(Assert.IsType<DirectoryInfo>(dir).FullName, "data", "packs", "_official");
    }

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }
}
