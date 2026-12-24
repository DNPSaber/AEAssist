using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 跨副本机制引擎与数据修复回归测试：覆盖 EventObj/移动实体 Voidzone 实时追踪与去重、
/// ActorCreated 优先目标扫描、MaxEngineOwnedActionIds 扩容、径向吸引安全逆像、
/// DonutStack 月环分摊、T1208 二/三号首领机制与缩圈、以及全量 131 份数据不变量。
/// </summary>
public sealed class MechanicsAuditFixRegressionTests
{
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong AllyId = 1073781916UL;
    private const ulong BossId = 1073782428UL;

    private static string FindRepoDataDutiesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "duties");
            if (File.Exists(Path.Combine(candidate, "manifest.json")))
                return candidate;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Unable to locate data/duties/manifest.json.");
    }

    private static DutyDataCatalog LoadRealCatalog()
    {
        var catalog = new DutyDataCatalog();
        var report = catalog.LoadFromDirectory(FindRepoDataDutiesDirectory());
        Assert.True(report.IsSuccess, string.Join(Environment.NewLine, report.Errors));
        return catalog;
    }

    private static DutyMechanicsDocument LoadMechanicsByTerritory(uint territoryId)
    {
        var catalog = LoadRealCatalog();
        Assert.True(catalog.TryGetByTerritoryId(territoryId, out var bundle));
        Assert.NotNull(bundle.Mechanics);
        return bundle.Mechanics!;
    }

    private static CombatFrame MakeFrame(long sampledAtMs, uint territoryId, EntitySnapshot[] entities, params CombatEvent[] events) => new()
    {
        Header = new CombatFrameHeader { SampledAtMs = sampledAtMs, TerritoryId = territoryId, RuntimeSessionId = 1UL },
        Encounter = new EncounterSnapshot { TerritoryId = territoryId },
        Player = new PlayerSnapshot(
            LocalPlayerId, JobId.Bard, 100, new Vector3(0f, 0f, 0f), 0f, 100_000u, 100_000u, 10_000u, 10_000u,
            IsDead: false, InCombat: true, IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            CurrentTargetObjectId: BossId)
        {
            HitboxRadiusYalms = 0.5f
        },
        Entities = entities,
        Events = events.Length > 0
            ? new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), events)
            : default
    };

    [Fact]
    public void EventObjVoidzoneSpawnsDeduplicatesWithCastAndDespawnsOnEventState7WithZeroAllocation()
    {
        var doc = LoadMechanicsByTerritory(1208u);
        var engine = new DeclarativeEncounterEngine(doc);
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        var puddlePos1 = new Vector3(-92f, -120f, -185f);
        var puddlePos2 = new Vector3(-84f, -120f, -176f);
        var bossSnap = new EntitySnapshot(
            BossId, 0x4185u, CombatEntityCategory.Hostile, new Vector3(-88f, -120f, -180f), 8.4f, 0f,
            false, true, 36460u, 4200L, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            CastTotalMs = 4200L
        };

        // 1. 读条阶段：仅由 CastStarted 预告 1 个落点。
        var fCast = MakeFrame(
            10_000L, 1208u, [bossSnap],
            new CombatEvent(CombatEventKind.CastStarted, BossId, 36460u, 10_000L, 1, 1) { EffectPositionYalms = puddlePos1 });
        var wCast = tracker.ProcessFrame(in fCast, activeModule: null);
        sink.BeginFrame(wCast.NowSec);
        engine.ProcessFrame(in fCast, in wCast);
        engine.Emit(in wCast, sink);
        Assert.Equal(1, sink.Hazards.Length);

        // 2. 读条结束转为残留态，且两个 EventObj（0x1E9E3C，含共用 0xE0000000 哨兵 ID）落地：
        //    重合位置去重不重复占用槽位，两处毒池分配唯一 ID。
        var eobj1 = new EntitySnapshot(
            0xE0000000UL, 0x1E9E3Cu, CombatEntityCategory.Friendly, puddlePos1, 0.5f, 0f,
            false, false, null, null, false, false, false, false, 0u, 0u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.EventObj,
            EventState = 0
        };
        var eobj2 = new EntitySnapshot(
            0xE0000000UL, 0x1E9E3Cu, CombatEntityCategory.Friendly, puddlePos2, 0.5f, 0f,
            false, false, null, null, false, false, false, false, 0u, 0u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.EventObj,
            EventState = 0
        };

        var fLive = MakeFrame(
            14_200L, 1208u, [bossSnap, eobj1, eobj2],
            new CombatEvent(CombatEventKind.CastFinished, BossId, 36460u, 14_200L, 1, 2));
        var wLive = tracker.ProcessFrame(in fLive, activeModule: null);
        sink.BeginFrame(wLive.NowSec);
        engine.ProcessFrame(in fLive, in wLive);
        engine.Emit(in wLive, sink);

        Assert.Equal(2, sink.Hazards.Length);
        Assert.NotEqual(sink.Hazards[0].Id, sink.Hazards[1].Id);
        Assert.Equal(2f, sink.Hazards[0].Param1);

        // 3. 稳态零堆分配校验。
        var fSteady = MakeFrame(15_000L, 1208u, [bossSnap, eobj1, eobj2]);
        var wSteady = tracker.ProcessFrame(in fSteady, activeModule: null);
        sink.BeginFrame(wSteady.NowSec);
        engine.ProcessFrame(in fSteady, in wSteady);
        engine.Emit(in wSteady, sink);

        var beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 60; i++)
        {
            sink.BeginFrame(wSteady.NowSec);
            engine.ProcessFrame(in fSteady, in wSteady);
            engine.Emit(in wSteady, sink);
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - beforeBytes);

        // 4. EventState 切换为 7 后，对应 EventObj 与重合残留效果立即消失。
        var eobj1Despawn = eobj1 with { EventState = 7 };
        var fDespawn = MakeFrame(20_000L, 1208u, [bossSnap, eobj1Despawn, eobj2]);
        var wDespawn = tracker.ProcessFrame(in fDespawn, activeModule: null);
        sink.BeginFrame(wDespawn.NowSec);
        engine.ProcessFrame(in fDespawn, in wDespawn);
        engine.Emit(in wDespawn, sink);

        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(new Vector2(puddlePos2.X, puddlePos2.Z), sink.Hazards[0].Origin);
    }

    [Fact]
    public void SharedVoidzoneObjectDataIdDeduplicatesAcrossRulesAndClearsOnDespawn()
    {
        var doc = LoadMechanicsByTerritory(245u); // t05twintania: 1243 & 670 both track LiquidHell 0x1E88FE
        var engine = new DeclarativeEncounterEngine(doc);
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        var puddlePos = new Vector3(10f, 0f, -5f);
        var eobj = new EntitySnapshot(
            0xE0000000UL, 0x1E88FEu, CombatEntityCategory.Friendly, puddlePos, 0.5f, 0f,
            false, false, null, null, false, false, false, false, 0u, 0u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.EventObj,
            EventState = 0
        };

        // 同一 EventObj 命中两条共享 voidzoneObjectDataId=0x1E88FE 的规则，且叠加同位置 EventCast 670：仅发射 1 条去重危险。
        var f1 = MakeFrame(
            5_000L, 245u, [eobj],
            new CombatEvent(CombatEventKind.ActionEffect, BossId, 670u, 5_000L, 1, 1) { EffectPositionYalms = puddlePos });
        var w1 = tracker.ProcessFrame(in f1, activeModule: null);
        sink.BeginFrame(w1.NowSec);
        engine.ProcessFrame(in f1, in w1);
        engine.Emit(in w1, sink);

        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(6f, sink.Hazards[0].Param1);

        // EventState 切换为 7 后，活体 EventObj 与同位置 EventCast 残留一并清理。
        var eobjGone = eobj with { EventState = 7 };
        var f2 = MakeFrame(6_000L, 245u, [eobjGone]);
        var w2 = tracker.ProcessFrame(in f2, activeModule: null);
        sink.BeginFrame(w2.NowSec);
        engine.ProcessFrame(in f2, in w2);
        engine.Emit(in w2, sink);

        Assert.Equal(0, sink.Hazards.Length);
    }

    [Fact]
    public void EncounterWorldTrackerSkipsSentinelEventObjDiffTrackingWithoutDroppingActors()
    {
        var tracker = new EncounterWorldTracker();
        var module = new SentinelSpyEncounterModule();
        var eobjActive = new EntitySnapshot(
            0xE0000000UL, 0x1E9E3Cu, CombatEntityCategory.Friendly, new Vector3(-92f, 0f, -185f), 0.5f, 0f,
            false, false, null, null, false, false, false, false, 0u, 0u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.EventObj,
            EventState = 0
        };
        var eobjDespawned = eobjActive with { PositionYalms = new Vector3(-84f, 0f, -176f), EventState = 7 };

        var f1 = MakeFrame(1_000L, 1208u, [eobjActive, eobjDespawned]);
        var w1 = tracker.ProcessFrame(in f1, module);
        var f2 = MakeFrame(1_016L, 1208u, [eobjActive, eobjDespawned]);
        var w2 = tracker.ProcessFrame(in f2, module);

        Assert.Equal(2, w1.Actors.Length);
        Assert.Equal(2, w2.Actors.Length);
        Assert.Equal(0, tracker.TrackedCount);
        Assert.Equal(0, module.Spy.EventStateChangeCount);
    }

    private sealed class SentinelSpyEncounterModule : EncounterModule
    {
        public EventStateSpyComponent Spy { get; }

        public SentinelSpyEncounterModule()
            : base(ArenaBoundsSpec.Circle(Vector2.Zero, 30f))
        {
            Spy = ActivatePersistentComponent(new EventStateSpyComponent(this));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var builder = new EncounterStateMachineBuilder();
            builder.Phase("P1", b => b.Timeout(1u, 999f, "idle"));
            return builder.Build();
        }
    }

    private sealed class EventStateSpyComponent(EncounterModule module) : EncounterComponent(module)
    {
        public int EventStateChangeCount { get; private set; }

        public override void OnActorEventStateChanged(in EncounterActor actor, byte oldState, byte newState, float nowSec) =>
            EventStateChangeCount++;
    }

    [Fact]
    public void MovingActorVoidzoneTracksLivePositionAndClearsWhenActorDiesOrDespawns()
    {
        var doc = LoadMechanicsByTerritory(1193u); // d02worqor_zormor (d023gurfurlur BitingWind 0x4160)
        var engine = new DeclarativeEncounterEngine(doc);
        engine.TransitionToStage("d023gurfurlur", 0f);
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        var wind1 = new EntitySnapshot(
            0x4000_0100UL, 0x4160u, CombatEntityCategory.Hostile, new Vector3(-48f, 0f, -190f), 1f, 0f,
            false, false, null, null, false, true, false, true, 100u, 100u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            EventState = 0
        };

        var f1 = MakeFrame(1_000L, 1193u, [wind1]);
        var w1 = tracker.ProcessFrame(in f1, activeModule: null);
        sink.BeginFrame(w1.NowSec);
        engine.ProcessFrame(in f1, in w1);
        engine.Emit(in w1, sink);

        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(new Vector2(-48f, -190f), sink.Hazards[0].Origin);
        Assert.Equal(5f, sink.Hazards[0].Param1);
        var initialId = sink.Hazards[0].Id;

        // 旋风移动后位置实时跟随且 NumericId 稳定。
        var windMoved = wind1 with { PositionYalms = new Vector3(-42f, 0f, -186f) };
        var f2 = MakeFrame(1_500L, 1193u, [windMoved]);
        var w2 = tracker.ProcessFrame(in f2, activeModule: null);
        sink.BeginFrame(w2.NowSec);
        engine.ProcessFrame(in f2, in w2);
        engine.Emit(in w2, sink);

        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(new Vector2(-42f, -186f), sink.Hazards[0].Origin);
        Assert.Equal(initialId, sink.Hazards[0].Id);

        // 旋风死亡或 EventState==7 时立即清除。
        var windGone = windMoved with { EventState = 7 };
        var f3 = MakeFrame(2_000L, 1193u, [windGone]);
        var w3 = tracker.ProcessFrame(in f3, activeModule: null);
        sink.BeginFrame(w3.NowSec);
        engine.ProcessFrame(in f3, in w3);
        engine.Emit(in w3, sink);
        Assert.Equal(0, sink.Hazards.Length);
    }

    [Fact]
    public void ActorCreatedPriorityTargetEmitsForAliveHostileAddAndIgnoresDeadOrUntargetable()
    {
        var doc = LoadMechanicsByTerritory(1036u); // d01sastasha has 6 ActorCreated PriorityTarget rules
        var firstPrioStage = doc.Stages.First(s => s.Rules.Any(r => r.Trigger.Kind == MechanicTriggerKind.ActorCreated && r.Action == MechanicActionKind.PriorityTarget));
        var prioRule = firstPrioStage.Rules.First(r => r.Trigger.Kind == MechanicTriggerKind.ActorCreated && r.Action == MechanicActionKind.PriorityTarget);

        var engine = new DeclarativeEncounterEngine(doc);
        engine.TransitionToStage(firstPrioStage.StageId, 0f);
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        var aliveAdd = new EntitySnapshot(
            0x4000_0500UL, prioRule.Trigger.Id, CombatEntityCategory.Hostile, new Vector3(10f, 0f, 10f), 1f, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            10_000u, 10_000u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc
        };

        var fAlive = MakeFrame(1_000L, 1036u, [aliveAdd]);
        var wAlive = tracker.ProcessFrame(in fAlive, activeModule: null);
        sink.BeginFrame(wAlive.NowSec);
        engine.ProcessFrame(in fAlive, in wAlive);
        engine.Emit(in wAlive, sink);

        Assert.True(sink.PriorityTarget.HasValue);
        Assert.Equal(aliveAdd.ObjectId, sink.PriorityTarget!.Value.EntityId);
        Assert.Equal(prioRule.Trigger.Id, sink.PriorityTarget.Value.DataId);
        Assert.Equal(PriorityTargetKind.FocusAdd, sink.PriorityTarget.Value.Kind);

        // 零堆分配稳态校验。
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 60; i++)
        {
            sink.BeginFrame(wAlive.NowSec);
            engine.ProcessFrame(in fAlive, in wAlive);
            engine.Emit(in wAlive, sink);
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);

        // 死亡或不可选中时不应发射优先转火目标。
        var deadAdd = aliveAdd with { IsDead = true, CurrentHp = 0u };
        var untargetableAdd = aliveAdd with { ObjectId = 0x4000_0501UL, IsTargetable = false };
        var fInactive = MakeFrame(2_000L, 1036u, [deadAdd, untargetableAdd]);
        var wInactive = tracker.ProcessFrame(in fInactive, activeModule: null);
        sink.BeginFrame(wInactive.NowSec);
        engine.ProcessFrame(in fInactive, in wInactive);
        engine.Emit(in wInactive, sink);

        Assert.False(sink.PriorityTarget.HasValue);
    }

    [Fact]
    public void MaxEngineOwnedActionIdsHandlesFruAndDsw2StagesWithoutTruncation()
    {
        Assert.True(EncounterMechanicSink.MaxEngineOwnedActionIds >= 96);

        var fruDoc = LoadMechanicsByTerritory(1238u);
        var fruEngine = new DeclarativeEncounterEngine(fruDoc);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(0f);

        Span<uint> owned = stackalloc uint[EncounterMechanicSink.MaxEngineOwnedActionIds];
        var count = fruEngine.CopyOwnedActionIds(owned);
        Assert.True(count >= 55, $"Expected FRU P1 owned ActionIds >= 55 without truncation, got {count}.");

        for (var i = 0; i < count; i++)
            sink.RegisterEngineOwnedActionId(owned[i]);
        Assert.Equal(count, sink.EngineOwnedActionIds.Length);
    }

    [Fact]
    public void RadialDrawInKnockbackClampsLandingAtOriginAndNeverOverflowsPreImage()
    {
        var origin = new Vector2(100f, 100f);
        var arena = ArenaBounds.CreateCircle(origin, 20f);
        var drawIn = KnockbackPreImage.CreateRadial(origin, -50f, impactSec: 5f);

        // 拉近距离 50y 远大于当前距源点 12y，落点必须钳制在源点而非穿出另一侧。
        var launch = new Vector2(112f, 100f);
        var landing = drawIn.ComputeLandingPoint(launch);
        Assert.Equal(origin, landing);

        // 逆像安全距离必须为正（落在场地中心安全），投影后仍在场地内。
        var sdf = drawIn.SignedDistanceToSafePreImage(launch, in arena);
        Assert.True(sdf > 15f, $"Expected positive safe SDF inside arena for draw-in, got {sdf}.");
        var projected = drawIn.ProjectToSafeLaunchPoint(launch, in arena);
        Assert.True(arena.ContainsWalkable(projected, 0f));

        // HazardPrimitive 路径同样不产生 broken exitDist - (-50) 行为。
        var prim = drawIn.ToHazardPrimitive(in arena);
        Assert.True(prim.SignedDistance(launch) > 15f);

        // 真实副本 d03qitana_ravel (T823) d033eros Inhale (17168) 必须通过 isPull=true 发射负距离吸引。
        var qitana = LoadMechanicsByTerritory(823u);
        var engine = new DeclarativeEncounterEngine(qitana);
        engine.TransitionToStage("d033eros", 0f);
        var sink = new EncounterMechanicSink();
        var f = MakeFrame(
            5_000L, 823u,
            [new EntitySnapshot(BossId, 0x27B1u, CombatEntityCategory.Hostile, new Vector3(17f, 0f, -538f), 7f, 0f,
                false, true, 17168u, 4000L, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)],
            new CombatEvent(CombatEventKind.CastStarted, BossId, 17168u, 5_000L, 1, 1));
        var tracker = new EncounterWorldTracker();
        var w = tracker.ProcessFrame(in f, activeModule: null);
        sink.BeginFrame(w.NowSec);
        engine.ProcessFrame(in f, in w);
        engine.Emit(in w, sink);

        Assert.Equal(1, sink.Knockbacks.Length);
        Assert.True(sink.Knockbacks[0].IsRadial);
        Assert.Equal(-50f, sink.Knockbacks[0].DistanceYalms);
    }

    [Fact]
    public void DonutStackEmitsOuterDonutHazardAndInnerSafeStackGoalWithVerifiedDuration()
    {
        var doc = LoadMechanicsByTerritory(1193u); // d02worqor_zormor d022kahderyor IconID 511 DonutStack(5..10, 6s)
        var engine = new DeclarativeEncounterEngine(doc);
        engine.TransitionToStage("d022kahderyor", 0f);
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        var ally = new EntitySnapshot(
            AllyId, 0u, CombatEntityCategory.PartyMember, new Vector3(15f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, false, false, true, 100_000u, 100_000u, 10_000u, 10_000u, null);
        var f0 = MakeFrame(
            1_000L, 1193u, [ally],
            new CombatEvent(CombatEventKind.Headmarker, AllyId, 511u, 1_000L, 1, 1, TargetObjectId: AllyId));
        var w0 = tracker.ProcessFrame(in f0, activeModule: null);
        sink.BeginFrame(w0.NowSec);
        engine.ProcessFrame(in f0, in w0);
        engine.Emit(in w0, sink);

        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
        Assert.Equal(10f, sink.Hazards[0].Param1);
        Assert.Equal(5f, sink.Hazards[0].Param2);
        Assert.True(sink.HasGoal);
        Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
        Assert.True(sink.Goal.MaxRangeYalms < 5f, "DonutStack goal must pull inside inner safe radius.");

        // t + 5.0s（超过原 4s 默认值）仍然有效（durationSec = 6s）。
        var f5 = MakeFrame(6_000L, 1193u, [ally]);
        var w5 = tracker.ProcessFrame(in f5, activeModule: null);
        sink.BeginFrame(w5.NowSec);
        engine.ProcessFrame(in f5, in w5);
        engine.Emit(in w5, sink);
        Assert.Equal(1, sink.Hazards.Length);
        Assert.True(sink.HasGoal);
    }

    [Fact]
    public void T1208Boss2AndBoss3SuppressFakeCastsShrinkArenasAndUseVerifiedOriginsAndDirections()
    {
        var doc = LoadMechanicsByTerritory(1208u);
        var engine = new DeclarativeEncounterEngine(doc);
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        // Boss 2: d052deceiver
        engine.TransitionToStage("d052deceiver", 0f);
        Assert.Equal(25f, engine.CurrentArena.HalfWidthOrRadius);

        Span<uint> ownedIds = stackalloc uint[EncounterMechanicSink.MaxEngineOwnedActionIds];
        var ownedCount = engine.CopyOwnedActionIds(ownedIds);
        Assert.Contains(36373u, ownedIds[..ownedCount].ToArray());
        Assert.Contains(36426u, ownedIds[..ownedCount].ToArray());
        Assert.Contains(38807u, ownedIds[..ownedCount].ToArray());

        Span<uint> ownedHms = stackalloc uint[EncounterMechanicSink.MaxEngineOwnedActionIds];
        var hmCount = engine.CopyOwnedHeadmarkerIds(ownedHms);
        Assert.Contains(345u, ownedHms[..hmCount].ToArray());

        // MapEffect(0x00020001 = 131073, index = 0x12 = 18) 缩圈至 20x20。
        var fShrink2 = MakeFrame(
            5_000L, 1208u, [],
            new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 5_000L, 1, 1, AuxiliaryValue: 0x12u));
        var wShrink2 = tracker.ProcessFrame(in fShrink2, activeModule: null);
        engine.ProcessFrame(in fShrink2, in wShrink2);
        Assert.Equal(20f, engine.CurrentArena.HalfWidthOrRadius);
        Assert.Equal(20f, engine.CurrentArena.HalfLength);

        // 团灭复位（preserveStage=true）必须恢复初始 25x25 场地。
        engine.ResetRun(preserveStage: true);
        Assert.Equal(25f, engine.CurrentArena.HalfWidthOrRadius);

        // Boss 3: d053ambrose
        engine.TransitionToStage("d053ambrose", 10f);
        Assert.Equal(32.5f, engine.CurrentArena.HalfWidthOrRadius);
        Assert.Equal(24f, engine.CurrentArena.HalfLength);

        // 36433 (ExtrasensoryExpulsionNorthSouth) 由 suppressActionIds 抑制，36434 (WestEast) 为 Rect(15, 10) 危险。
        var ownedCount3 = engine.CopyOwnedActionIds(ownedIds);
        Assert.Contains(36433u, ownedIds[..ownedCount3].ToArray());

        // Electrolance (36429) 必须使用 CastLocation 而非 Boss 坐标，且 OverwhelmingCharge1 (39233) 为 180° 扇形。
        var boss3 = new EntitySnapshot(
            BossId, 0x417Du, CombatEntityCategory.Hostile, new Vector3(190f, 0f, -15f), 5f, 0f,
            false, true, 36429u, 6000L, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            CastLocation = new Vector3(190f, 0f, 12f),
            CastTotalMs = 6000L
        };
        var fBoss3 = MakeFrame(
            12_000L, 1208u, [boss3],
            new CombatEvent(CombatEventKind.CastStarted, BossId, 36429u, 12_000L, 1, 2) { EffectPositionYalms = new Vector3(190f, 0f, 12f) },
            new CombatEvent(CombatEventKind.CastStarted, BossId, 39233u, 12_000L, 1, 3),
            new CombatEvent(CombatEventKind.CastStarted, BossId, 36434u, 12_000L, 1, 4) { EffectPositionYalms = new Vector3(190f, 0f, 0f) },
            new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 12_000L, 1, 5, AuxiliaryValue: 0x28u));
        var wBoss3 = tracker.ProcessFrame(in fBoss3, activeModule: null);
        sink.BeginFrame(wBoss3.NowSec);
        engine.ProcessFrame(in fBoss3, in wBoss3);
        engine.Emit(in wBoss3, sink);

        Assert.Equal(15f, engine.CurrentArena.HalfWidthOrRadius);
        Assert.Equal(19.5f, engine.CurrentArena.HalfLength);
        Assert.Equal(3, sink.Hazards.Length);
        Assert.Equal(0, sink.Knockbacks.Length);
        Assert.Equal(new Vector2(190f, 12f), sink.Hazards[0].Origin);
        Assert.Equal(HazardKind.Cone, sink.Hazards[1].Kind);
        Assert.InRange(sink.Hazards[1].Param2, 1.56f, 1.58f);
        Assert.Equal(HazardKind.Rect, sink.Hazards[2].Kind);
        Assert.Equal(15f, sink.Hazards[2].Param1);
        Assert.Equal(10f, sink.Hazards[2].Param2);
    }

    [Fact]
    public void StackRuleHeadmarkerSuppressionPreventsAutoHazardSensorSelfSabotage()
    {
        var doc = LoadMechanicsByTerritory(823u); // d03qitana_ravel d033eros stack 15525 -> suppressHeadmarkerId=62
        var engine = new DeclarativeEncounterEngine(doc);
        engine.TransitionToStage("d033eros", 0f);

        Span<uint> ownedActionIds = stackalloc uint[EncounterMechanicSink.MaxEngineOwnedActionIds];
        var actionCount = engine.CopyOwnedActionIds(ownedActionIds);
        Span<uint> ownedHmIds = stackalloc uint[EncounterMechanicSink.MaxEngineOwnedActionIds];
        var hmCount = engine.CopyOwnedHeadmarkerIds(ownedHmIds);
        Assert.Contains(62u, ownedHmIds[..hmCount].ToArray());

        var ally = new EntitySnapshot(
            AllyId, 0u, CombatEntityCategory.PartyMember, new Vector3(5f, 0f, 5f), 0.5f, 0f,
            false, false, null, null, true, false, false, true, 100_000u, 100_000u, 10_000u, 10_000u, null);
        var frame = MakeFrame(
            5_000L, 823u, [ally],
            new CombatEvent(CombatEventKind.Headmarker, AllyId, 62u, 5_000L, 1, 1, TargetObjectId: AllyId));

        var sensor = new AutoHazardSensor(new MockMemApiData());
        Span<HazardPrimitive> sensed = stackalloc HazardPrimitive[16];
        var sensedCount = sensor.SenseHazards(
            in frame, sensed, Span<HazardMetadata>.Empty, nowSec: 5f,
            suppressGenericEventHazards: false,
            engineOwnedActionIds: ownedActionIds[..actionCount],
            engineOwnedHeadmarkerIds: ownedHmIds[..hmCount]);

        Assert.Equal(0, sensedCount);
    }

    [Fact]
    public void All131MechanicsDocumentsSatisfyPostAuditDataIntegrityInvariants()
    {
        var catalog = LoadRealCatalog();
        var checkedFiles = 0;

        foreach (var entry in catalog.Manifest!.Entries)
        {
            if (!catalog.TryGetByDutyKey(entry.DutyKey, out var bundle) || bundle.Mechanics is null)
                continue;
            checkedFiles++;
            var doc = bundle.Mechanics;

            AssertValidArena(doc.DefaultArena, $"{entry.DutyKey}:defaultArena");
            var seenRuleIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var stage in doc.Stages)
            {
                AssertValidArena(stage.Arena, $"{entry.DutyKey}:{stage.StageId}");
                if (entry.DutyKey == "dsw2")
                    Assert.NotNull(stage.Arena);

                foreach (var r in stage.Rules)
                {
                    Assert.True(seenRuleIds.Add(r.RuleId), $"Duplicate ruleId '{r.RuleId}' in {entry.DutyKey}.");
                    Assert.NotEqual("v24shishio_voidzone_33780", r.RuleId);
                    if (r.Action == MechanicActionKind.Knockback)
                        Assert.True(r.Param1 > 0f, $"Knockback '{r.RuleId}' in {entry.DutyKey} has non-positive param1={r.Param1}.");
                    if (r.Shape == MechanicShapeKind.Donut)
                        Assert.True(r.Param2 > 0f && r.Param2 < r.Param1, $"Invalid donut '{r.RuleId}' in {entry.DutyKey}.");
                    if (r.Trigger.Kind == MechanicTriggerKind.EventCast && r.DelayAfterTriggerSec <= 0f)
                    {
                        Assert.True(
                            r.VoidzoneObjectDataId != 0u || r.VoidzoneActorDataId != 0u || r.PersistAfterCastSec > 0f,
                            $"Non-voidzone one-shot rule '{r.RuleId}' in {entry.DutyKey} must not trigger post-impact EventCast.");
                    }
                }
            }
        }

        Assert.Equal(131, checkedFiles);
    }

    private static void AssertValidArena(ArenaBoundsDto? arena, string label)
    {
        if (arena is null)
            return;
        if (arena.Shape == ArenaShape.ConvexPolygon)
        {
            Assert.NotNull(arena.Vertices);
            Assert.InRange(arena.Vertices!.Count, 3, 8);
            var spec = arena.ToSpec();
            Assert.Equal(ArenaShape.ConvexPolygon, spec.Shape);
        }
    }
}
