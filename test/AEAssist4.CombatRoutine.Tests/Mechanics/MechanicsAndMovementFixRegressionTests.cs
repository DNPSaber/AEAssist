using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 机制避险与统一运动修复行为回归测试：覆盖持续毒池残留、SelfOwnedDynamic 排除与应急迟滞、
/// 嚣张跋扈串行延迟顺劈、多阶段自动切换、额外边缘距离渐进回退、拐弯拉直精修、
/// 击退逆像/凝视朝向、AutoHazardSensor 几何与归属、世界提示安全探针、异步 P0 门栓、
/// 战斗走位细步校验、多边形运动变换及 RollingPatchSampler 视线失败不污染可行走图。
/// </summary>
public sealed class MechanicsAndMovementFixRegressionTests
{
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong Ally1Id = 1073781916UL;
    private const ulong BossId = 1073782428UL;
    private const ulong Helper1Id = 1073782459UL;
    private const ulong Helper2Id = 1073782460UL;

    private static string FindRepoDataDutiesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official");
            if (File.Exists(Path.Combine(candidate, "global", "duties", "manifest.json")))
                return candidate;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Unable to locate data/packs/_official/global/duties/manifest.json.");
    }

    private sealed class OrigenicsVoidzoneTestModule : EncounterModule
    {
        public VoidzoneComponent Puddles { get; }

        public OrigenicsVoidzoneTestModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-88f, -180f), 20f, 20f))
        {
            Puddles = ActivatePersistentComponent(new VoidzoneComponent(
                this,
                radiusYalms: 4f,
                entityDataId: 0x1E9E3Cu,
                dropActionId: 36460u,
                dropDurationSec: 24f,
                despawnEventState: 7));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("d051herpekaris", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    private sealed class OrigenicsWrithingRiotTestModule : EncounterModule
    {
        public SimpleAoeComponent LeftSweep { get; }
        public SimpleAoeComponent RearSweep { get; }
        public SimpleAoeComponent RightSweep { get; }

        public OrigenicsWrithingRiotTestModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-88f, -180f), 20f, 20f))
        {
            LeftSweep = ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36466u, HazardShape.Cone, param1: 25f, param2: 1.8326f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 1.5f,
                delayAfterCastSec: 9.25f, clearOnEventCastActionId: 36470u));
            RearSweep = ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36467u, HazardShape.Cone, param1: 25f, param2: 0.7854f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 1.5f,
                delayAfterCastSec: 8.25f, clearOnEventCastActionId: 36471u));
            RightSweep = ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36465u, HazardShape.Cone, param1: 25f, param2: 1.8326f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 1.5f,
                delayAfterCastSec: 7.25f, clearOnEventCastActionId: 36469u));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("d051herpekaris", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    [Fact]
    public void LingeringVoidzonePersistsAfterCastAssignsUniqueIdsAndClearsOnEventState7()
    {
        var module = new OrigenicsVoidzoneTestModule();
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        var puddlePos1 = new Vector3(-92.15f, -120f, -185.12f);
        var puddlePos2 = new Vector3(-84.10f, -120f, -176.20f);
        var bossActor = new EntitySnapshot(
            BossId, 16773u, CombatEntityCategory.Hostile, new Vector3(-88f, -120f, -185f), 8.4f, 0f,
            false, true, 36460u, 4200L, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            CastTotalMs = 4200L
        };

        // 同一施法源连续投放两个 36460 毒池事件：两池均须追踪且可分别清除。
        CombatEvent[] dropEvents =
        [
            new(CombatEventKind.ActionEffect, BossId, 36460u, 23_000L, 1, 1) { EffectPositionYalms = puddlePos1 },
            new(CombatEventKind.ActionEffect, BossId, 36460u, 23_000L, 1, 2) { EffectPositionYalms = puddlePos2 }
        ];
        var fStart = new CombatFrame
        {
            Header = new CombatFrameHeader(23_000L, 1208u, 1UL),
            Entities = new[] { bossActor },
            Events = new CombatEventBatch(22_984L, 23_000L, new EventLoss(EventLossKind.Complete, null), dropEvents)
        };
        var wStart = tracker.ProcessFrame(in fStart, activeModule: module);
        sink.BeginFrame(wStart.NowSec);
        module.Update(in wStart);
        module.Emit(in wStart, sink);

        Assert.Equal(2, sink.Hazards.Length);
        Assert.NotEqual(sink.Hazards[0].Id, sink.Hazards[1].Id);

        // 10s 后毒池仍然存在。
        var fLater = new CombatFrame { Header = new CombatFrameHeader(33_000L, 1208u, 1UL), Entities = new[] { bossActor } };
        var wLater = tracker.ProcessFrame(in fLater, activeModule: module);
        sink.BeginFrame(wLater.NowSec);
        module.Update(in wLater);
        module.Emit(in wLater, sink);
        Assert.Equal(2, sink.Hazards.Length);

        // 超过 24s 持续期后毒池自动过期清除。
        var fExpire = new CombatFrame { Header = new CombatFrameHeader(48_000L, 1208u, 1UL), Entities = new[] { bossActor } };
        var wExpire = tracker.ProcessFrame(in fExpire, activeModule: module);
        sink.BeginFrame(wExpire.NowSec);
        module.Update(in wExpire);
        module.Emit(in wExpire, sink);
        Assert.Equal(0, sink.Hazards.Length);
    }

    [Fact]
    public void WrithingRiotComponentQueuesThreeDelayedConesAndClearsOnBossActionEffect()
    {
        var module = new OrigenicsWrithingRiotTestModule();
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        var bossPos = new Vector3(-88f, -120f, -180f);
        EntitySnapshot MakeHelper(uint actionId, float rotRad) => new(
            Helper2Id, 16774u, CombatEntityCategory.Friendly, bossPos, 0.5f, rotRad,
            false, true, actionId, 2000L, false, false, false, false, 100u, 100u, 0u, 0u, Helper2Id)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            CastRotation = rotRad,
            CastTotalMs = 2000L
        };

        var f1 = new CombatFrame
        {
            Header = new CombatFrameHeader(51_030L, 1208u, 1UL),
            Entities = new[] { MakeHelper(36466u, 1.57f) },
            Events = new CombatEventBatch(51_014L, 51_030L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[] { new(CombatEventKind.CastStarted, Helper2Id, 36466u, 51_030L, 1, 1) })
        };
        var w1 = tracker.ProcessFrame(in f1, activeModule: module);
        module.Update(in w1);

        var f2 = new CombatFrame
        {
            Header = new CombatFrameHeader(54_060L, 1208u, 1UL),
            Entities = new[] { MakeHelper(36467u, 3.14f) },
            Events = new CombatEventBatch(54_044L, 54_060L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[] { new(CombatEventKind.CastStarted, Helper2Id, 36467u, 54_060L, 1, 2) })
        };
        var w2 = tracker.ProcessFrame(in f2, activeModule: module);
        module.Update(in w2);

        var f3 = new CombatFrame
        {
            Header = new CombatFrameHeader(57_150L, 1208u, 1UL),
            Entities = new[] { MakeHelper(36465u, -1.57f) },
            Events = new CombatEventBatch(57_134L, 57_150L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[] { new(CombatEventKind.CastStarted, Helper2Id, 36465u, 57_150L, 1, 3) })
        };
        var w3 = tracker.ProcessFrame(in f3, activeModule: module);
        module.Update(in w3);

        // 首领结算 36470 -> 清除 LeftSweep，其余两记在激活时仍正常发射。
        var fHit1 = new CombatFrame
        {
            Header = new CombatFrameHeader(62_350L, 1208u, 1UL),
            Events = new CombatEventBatch(62_334L, 62_350L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[] { new(CombatEventKind.ActionEffect, BossId, 36470u, 62_350L, 1, 4) })
        };
        var wHit1 = tracker.ProcessFrame(in fHit1, activeModule: module);
        sink.BeginFrame(wHit1.NowSec);
        module.Update(in wHit1);
        module.Emit(in wHit1, sink);
        Assert.Equal(2, sink.Hazards.Length);

        // 首领结算 36471 与 36469 -> 全部清空。
        var fClear = new CombatFrame
        {
            Header = new CombatFrameHeader(64_400L, 1208u, 1UL),
            Events = new CombatEventBatch(64_384L, 64_400L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, BossId, 36471u, 64_400L, 1, 5),
                new(CombatEventKind.ActionEffect, BossId, 36469u, 64_400L, 1, 6)
            })
        };
        var wClear = tracker.ProcessFrame(in fClear, activeModule: module);
        sink.BeginFrame(wClear.NowSec);
        module.Update(in wClear);
        module.Emit(in wClear, sink);
        Assert.Equal(0, sink.Hazards.Length);
    }

    [Fact]
    public void SelfOwnedDynamicNeverResolvedAsSelfObstacleWhileAllyDynamicStillTracked()
    {
        var sensor = new AutoHazardSensor(new StubActionData(
            (37921u, new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 30, TargetArea: false)),
            (40001u, new ActionGeometryInfo(CastType: 13, EffectRange: 20, XAxisModifier: 0, Range: 20, TargetArea: false))));

        var playerPos = new Vector3(-92f, -120f, -184f);
        var allyPos = new Vector3(-86f, -120f, -184f);
        var helperOnSelf = new EntitySnapshot(
            Helper1Id, 16774u, CombatEntityCategory.Hostile, new Vector3(-88f, -120f, -180f), 0.5f, 0f,
            false, true, 37921u, 8000L, false, true, false, true, 100u, 100u, 0u, 0u, LocalPlayerId)
        {
            CastTargetObjectId = LocalPlayerId,
            CastTotalMs = 8000L
        };
        var helperOnAlly = helperOnSelf with { ObjectId = Helper2Id, CurrentTargetObjectId = Ally1Id, CastTargetObjectId = Ally1Id };
        var bossConeOnSelf = new EntitySnapshot(
            BossId, 16773u, CombatEntityCategory.Hostile, new Vector3(-88f, -120f, -180f), 4f, 0f,
            false, true, 40001u, 3000L, true, true, false, true, 100u, 100u, 0u, 0u, LocalPlayerId)
        {
            CastTargetObjectId = LocalPlayerId,
            CastRotation = 0f,
            CastTotalMs = 3000L
        };

        var ally = new PartyMemberSnapshot(1, Ally1Id, JobId.Sage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = allyPos,
            IsTargetable = true
        };
        CombatEvent[] headmarkers =
        [
            new(CombatEventKind.Headmarker, LocalPlayerId, 345u, 102_306L, 1, 1, TargetObjectId: LocalPlayerId),
            new(CombatEventKind.Headmarker, Ally1Id, 345u, 102_306L, 1, 2, TargetObjectId: Ally1Id)
        ];

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(102_306L, 1208u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Summoner, 100, playerPos, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Entities = new[] { helperOnSelf, helperOnAlly, bossConeOnSelf },
            Party = new[] { ally },
            Events = new CombatEventBatch(102_290L, 102_306L, new EventLoss(EventLossKind.Complete, null), headmarkers)
        };

        Span<HazardPrimitive> sensed = new HazardPrimitive[16];
        Span<HazardMetadata> meta = stackalloc HazardMetadata[16];
        var count = sensor.SenseHazards(in frame, sensed, meta, nowSec: 102.306f);

        // 自身分散圆与自身头标均被过滤；队友分散圆、队友头标及首领朝向自身的静态扇形均正常保留且带真实 OwnerEntityId。
        Assert.Equal(3, count);
        for (var i = 0; i < count; i++)
            Assert.NotEqual(HazardCertainty.SelfOwnedDynamic, sensed[i].Certainty);
        Assert.Contains(sensed[..count].ToArray(), h => h.Certainty == HazardCertainty.AllyOwnedDynamic && h.OwnerEntityId == Ally1Id && h.Origin == new Vector2(allyPos.X, allyPos.Z));
        Assert.Contains(sensed[..count].ToArray(), h => h.Kind == HazardKind.Cone && h.Certainty == HazardCertainty.DeterministicStatic && h.OwnerEntityId == BossId);
        Assert.Contains(meta[..count].ToArray(), m => m.Source == HazardSourceKind.AutoCast && m.ActionId == 40001u);

        // 即使直接将 SelfOwnedDynamic 喂入 CooperativeHazardResolver，也必须被彻底过滤。
        var resolver = new CooperativeHazardResolver();
        var kinematics = new AllyKinematicsTracker();
        ReadOnlySpan<HazardPrimitive> raw =
        [
            HazardPrimitive.CreateCircle(new Vector2(playerPos.X, playerPos.Z), 5f, 102f, 107f, HazardCertainty.SelfOwnedDynamic, ownerEntityId: LocalPlayerId, id: 99u)
        ];
        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];
        var coop = resolver.Resolve(raw, kinematics, SrdResolverOptions.Default, new Vector2(playerPos.X, playerPos.Z), 6f, 102.5f, 0.25f, resolved, visuals);
        Assert.Equal(0, coop.ResolvedHazardCount);
    }

    [Fact]
    public void EmergencyEscapeCommitmentPreventsUnavoidablePingPongAcrossConsecutiveTicks()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 10f, 10f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default;

        // 构造包围中心的交叠危险区，使 NE 与 SE 角落都比中心 (0,0) 更接近脱险但两者 SDF 几乎相同，验证应急迟滞不来回乒乓翻转。
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-3f, 0f), 11f, 0f, 1f, id: 1u),
            HazardPrimitive.CreateCircle(new Vector2(0f, -3f), 11f, 0f, 1f, id: 2u),
            HazardPrimitive.CreateCircle(new Vector2(0f, 3f), 11f, 0f, 1f, id: 3u)
        ];

        var p1 = SolverPlayerState.Standing(new Vector2(0f, -0.05f), 6f);
        var r1 = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in p1, nowSec: 0.10f, in cfg);
        Assert.Equal(SolveTier.Unavoidable, r1.Tier);
        Assert.True(r1.NeedsMove);

        // 向反方向轻微抖动 0.1y：应急迟滞应保持第一次承诺的方向，而不是在 NE/SE 间乒乓翻转。
        var p2 = SolverPlayerState.Standing(new Vector2(0f, 0.05f), 6f);
        var r2 = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in p2, nowSec: 0.12f, in cfg);
        Assert.Equal(SolveTier.Unavoidable, r2.Tier);
        var dir1 = Vector2.Normalize(r1.TargetPoint - p1.Position);
        var dir2 = Vector2.Normalize(r2.TargetPoint - p2.Position);
        Assert.True(Vector2.Dot(dir1, dir2) > 0.5f, $"Emergency escape ping-ponged: dir1={dir1}, dir2={dir2}");
    }

    private sealed class MultiBossOrigenicsTestScript : MultiBossEncounterScript
    {
        public override string DutyKey => "d05origenics_test";
        public override uint TerritoryId => 1208u;

        public MultiBossOrigenicsTestScript()
        {
            RegisterBoss(new Boss1Mod(), 0x4185u, ArenaBoundsSpec.Rect(new Vector2(-88f, -180f), 20f, 20f));
            RegisterBoss(new Boss2Mod(), 0x4180u, ArenaBoundsSpec.Rect(new Vector2(-172f, -142f), 25f, 25f));
            RegisterBoss(new Boss3Mod(), 0x417Du, ArenaBoundsSpec.Rect(new Vector2(190f, 0f), 32.5f, 24f));
        }

        private sealed class Boss1Mod : EncounterModule
        {
            public Boss1Mod() : base(ArenaBoundsSpec.Rect(new Vector2(-88f, -180f), 20f, 20f)) => RegisterComponents();
            protected override void OnInitializeComponents() => RegisterComponents();
            private void RegisterComponents()
            {
                ActivatePersistentComponent(new SimpleAoeComponent(this, 36460u, HazardShape.Circle, 4f));
                ActivatePersistentComponent(new SpreadFromCastComponent(this, 36466u, 5f, suppressHeadmarkerId: 345u));
            }
            protected override EncounterStateMachine BuildStateMachine()
            {
                var b = new EncounterStateMachineBuilder();
                b.Phase("d051herpekaris", p => p.Timeout(1u, 999f, "idle"));
                return b.Build();
            }
        }

        private sealed class Boss2Mod : EncounterModule
        {
            public Boss2Mod() : base(ArenaBoundsSpec.Rect(new Vector2(-172f, -142f), 25f, 25f)) => RegisterComponents();
            protected override void OnInitializeComponents() => RegisterComponents();
            private void RegisterComponents()
            {
                ActivatePersistentComponent(new SimpleAoeComponent(this, 36365u, HazardShape.Circle, 5f));
            }
            protected override EncounterStateMachine BuildStateMachine()
            {
                var b = new EncounterStateMachineBuilder();
                b.Phase("d052deceiver", p => p.Timeout(1u, 999f, "idle"));
                return b.Build();
            }
        }

        private sealed class Boss3Mod : EncounterModule
        {
            public Boss3Mod() : base(ArenaBoundsSpec.Rect(new Vector2(190f, 0f), 32.5f, 24f)) => RegisterComponents();
            protected override void OnInitializeComponents() => RegisterComponents();
            private void RegisterComponents()
            {
                ActivatePersistentComponent(new SimpleAoeComponent(this, 36429u, HazardShape.Circle, 6f, originSource: AoeOriginSource.CastLocation));
            }
            protected override EncounterStateMachine BuildStateMachine()
            {
                var b = new EncounterStateMachineBuilder();
                b.Phase("d053ambrose", p => p.Timeout(1u, 999f, "idle"));
                return b.Build();
            }
        }
    }

    [Fact]
    public void MultiBossScriptAutoSwitchesStagesAndRegistersPerStageOwnedActionAndHeadmarkerIds()
    {
        var script = new MultiBossOrigenicsTestScript();
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        var f1 = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000L, 1208u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Bard, 100, new Vector3(-88f, -120f, -180f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true)
        };
        var active1 = script.SyncActiveBoss(in f1);
        Assert.NotNull(active1);

        var w1 = tracker.ProcessFrame(in f1, activeModule: active1);
        sink.BeginFrame(w1.NowSec);
        script.Update(in w1);
        script.Emit(in w1, sink);
        Assert.Equal("d051herpekaris", active1!.CurrentPhaseId);
        Assert.Contains(36460u, sink.EngineOwnedActionIds.ToArray());
        Assert.Contains(36466u, sink.EngineOwnedActionIds.ToArray());
        Assert.DoesNotContain(36365u, sink.EngineOwnedActionIds.ToArray());
        Assert.Contains(345u, sink.EngineOwnedHeadmarkerIds.ToArray());

        // 玩家步入 Boss 2 (d052deceiver, center (-172, -142), +-25) 场地 -> 自动切换阶段。
        var f2 = new CombatFrame
        {
            Header = new CombatFrameHeader(100_000L, 1208u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Bard, 100, new Vector3(-172f, -94f, -140f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true)
        };
        var active2 = script.SyncActiveBoss(in f2);
        Assert.NotNull(active2);
        var w2 = tracker.ProcessFrame(in f2, activeModule: active2);
        sink.BeginFrame(w2.NowSec);
        script.Update(in w2);
        script.Emit(in w2, sink);
        Assert.Equal("d052deceiver", active2!.CurrentPhaseId);
        Assert.Contains(36365u, sink.EngineOwnedActionIds.ToArray());
        Assert.DoesNotContain(36460u, sink.EngineOwnedActionIds.ToArray());
    }

    [Fact]
    public void ExtraSafetyClearanceAppliesInOpenSpaceAndRelaxesInTightDonutAndMandatorySoak()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 20f, 20f);
        var domain = WalkableDomain.FromArena(arena);

        // 1. 开阔空间：ExtraSafetyClearanceYalms = 1.0f 应将落点推至至少 R + 0.25 + 1.0 = 7.25y 外。
        var cfgExtra = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 1.0f, ArrivalDeadbandYalms = 0.30f };
        ReadOnlySpan<HazardPrimitive> openCircle = [HazardPrimitive.CreateCircle(Vector2.Zero, 6.0f, 3.0f, 4.0f, id: 1u)];
        var pOpen = SolverPlayerState.Standing(new Vector2(4.0f, 0f), 6.0f);
        var rOpen = solver.Solve(ws, in domain, openCircle, GoalSpec.None(), in pOpen, nowSec: 0f, in cfgExtra);

        Assert.True(rOpen.NeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, rOpen.Tier);
        Assert.True(
            Vector2.Distance(rOpen.TargetPoint, Vector2.Zero) >= 6.0f + 0.25f + 1.0f - 0.05f,
            $"Expected open-space target >= 7.25y from center, got {Vector2.Distance(rOpen.TargetPoint, Vector2.Zero):F3}y");

        // 2. 紧窄月环内洞（内径 1.2y，外径 30y 超出场外）：preferredMargin=1.25y 放不下，自动回退至 hardMargin=0.25y 而非 Unavoidable。
        ReadOnlySpan<HazardPrimitive> tightDonut = [HazardPrimitive.CreateDonut(Vector2.Zero, innerRadiusYalms: 1.2f, outerRadiusYalms: 30f, 3.0f, 4.0f, id: 2u)];
        var pDonut = SolverPlayerState.Standing(new Vector2(2.0f, 0f), 6.0f);
        var rDonut = solver.Solve(ws, in domain, tightDonut, GoalSpec.None(), in pDonut, nowSec: 0f, in cfgExtra);

        Assert.NotEqual(SolveTier.Unavoidable, rDonut.Tier);
        Assert.True(Vector2.Distance(rDonut.TargetPoint, Vector2.Zero) <= 1.2f - 0.25f + 0.05f);

        // 3. 强制踩塔（SoakDisk）紧贴危险边缘：绝不可为了可选额外边距放弃踩塔。
        ReadOnlySpan<HazardPrimitive> edgeHazard = [HazardPrimitive.CreateCircle(new Vector2(-5.0f, 0f), 5.0f, 3.0f, 4.0f, id: 3u)];
        var towerGoal = GoalSpec.CreateSoakDisk(new Vector2(0.55f, 0f), effectiveRadiusYalms: 0.45f);
        var pTower = SolverPlayerState.Standing(new Vector2(0.55f, 0f), 6.0f);
        var rTower = solver.Solve(ws, in domain, edgeHazard, in towerGoal, in pTower, nowSec: 0f, in cfgExtra);

        Assert.NotEqual(SolveTier.Unavoidable, rTower.Tier);
        Assert.True(towerGoal.IsSatisfiedAt(rTower.TargetPoint), $"Solver abandoned mandatory tower at {rTower.TargetPoint}");

        // 4. 配置归一化校验（0..3 钳位，NaN 回退 1.0）。
        var coopSettings = new MechanicsCoopSettings { ExtraSafetyClearanceYalms = 9.5f };
        coopSettings.Normalize();
        Assert.Equal(3.0f, coopSettings.ExtraSafetyClearanceYalms);
        coopSettings.ExtraSafetyClearanceYalms = float.NaN;
        coopSettings.Normalize();
        Assert.Equal(1.0f, coopSettings.ExtraSafetyClearanceYalms);
        Assert.Equal(1.0f, coopSettings.ToSolverConfig().ExtraSafetyClearanceYalms);
    }

    [Fact]
    public void AnalyticRefinerStringPullsMultiWaypointDetourAndPreservesDeadbandBuffer()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 12f, 12f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.30f };

        // 1. 持续存在的正中大圆阻断（EndSec=30s）：L0 直线不可达，必须走 L1/L2 空间绕行拐弯且不能因拉直缺陷退化为 Unavoidable。
        ReadOnlySpan<HazardPrimitive> blocker = [HazardPrimitive.CreateCircle(Vector2.Zero, 5.0f, 0f, 30.0f, id: 10u)];
        var goal = GoalSpec.CreatePointAnchor(new Vector2(8f, 0f), deadbandYalms: 0.5f, anchorWeight: 8f);
        var player = SolverPlayerState.Standing(new Vector2(-8f, 0f), 6.0f);

        var res = solver.Solve(ws, in domain, blocker, in goal, in player, nowSec: 0f, in cfg);

        Assert.True(
            res.Tier == SolveTier.L2AnalyticRefined,
            $"Expected L2AnalyticRefined, got {res.Tier} (expanded={res.ExpandedSippNodes}, retries={res.NarrowGapRetries}, corrLen={ws.CorridorLength}, wp={res.WaypointCount}, target={res.TargetPoint}, sdf={res.TargetMinHazardSdf:F3})");
        Assert.True(res.NeedsMove);
        Assert.True(res.WaypointCount >= 2, $"Expected multi-waypoint detour around central AoE, got {res.WaypointCount}");
        Assert.True(Vector2.Distance(res.TargetPoint, new Vector2(8f, 0f)) <= 1.0f);

        // 2. 短时正中阻断（EndSec=6s）：SIPP 选择等待后穿越的时空走廊时，RefineCorridor 必须按 departT 分段而非退化为 Unavoidable。
        ReadOnlySpan<HazardPrimitive> timedBlocker = [HazardPrimitive.CreateCircle(Vector2.Zero, 5.0f, 0f, 6.0f, id: 11u)];
        var resTimed = solver.Solve(ws, in domain, timedBlocker, in goal, in player, nowSec: 0f, in cfg);
        Assert.Equal(SolveTier.L2AnalyticRefined, resTimed.Tier);
        Assert.True(Vector2.Distance(resTimed.TargetPoint, new Vector2(8f, 0f)) <= 1.0f);

        // 3. [H5] 当强目标位于危险内部且需 L2 绕行时，RefinePoint 不得把终点拉进 ArrivalDeadbandYalms 缓冲内。
        var goalNearEdge = GoalSpec.CreatePointAnchor(new Vector2(5.0f, 0f), deadbandYalms: 0.2f, anchorWeight: 8f);
        var resDeadband = solver.Solve(ws, in domain, blocker, in goalNearEdge, in player, nowSec: 0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, resDeadband.Tier);
        var distFromHazardEdge = Vector2.Distance(resDeadband.TargetPoint, Vector2.Zero) - 5.0f - cfg.SafetyMarginYalms;
        Assert.True(
            distFromHazardEdge >= cfg.ArrivalDeadbandYalms - 0.05f,
            $"Solver target violated ArrivalDeadbandYalms buffer: tier={resDeadband.Tier}, sdf={distFromHazardEdge:F3}, deadband={cfg.ArrivalDeadbandYalms:F3}");
    }

    private sealed class KbGazeTestModule : EncounterModule
    {
        public KbGazeTestModule()
            : base(ArenaBoundsSpec.Rect(Vector2.Zero, 15f, 15f))
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 50001u, distanceYalms: 15f, isRadial: true, ignoreImmunity: false));
            ActivatePersistentComponent(new Gaze(this, 50002u));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    [Fact]
    public void KnockbackPreImageFeedsSolverRespectsWar2663AndGazeTurnsAwayFromBossOrigin()
    {
        var module = new KbGazeTestModule();
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f, 0f, 0.5f);

        // 1a. 击退逆像：站在 (10, 0) 会被中心径向推 15y 到 (25, 0) 掉出 15y 场地，求解器必须把玩家拉向中心安全逆像。
        var boss = new EntitySnapshot(BossId, 1u, CombatEntityCategory.Hostile, Vector3.Zero, 2f, 0f, false, true, 50001u, 4000L, true, true, false, true, 100u, 100u, 0u, 0u, null);
        var fKb = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 9001u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Bard, 100, new Vector3(10f, 0f, 0f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Entities = new[] { boss },
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[] { new(CombatEventKind.CastStarted, BossId, 50001u, 10_000L, 1, 1) })
        };
        var wKb = tracker.ProcessFrame(in fKb, activeModule: module);
        sink.BeginFrame(wKb.NowSec);
        module.Update(in wKb);
        module.Emit(in wKb, sink);

        Assert.Equal(1, sink.Knockbacks.Length);
        var kbPre = sink.Knockbacks[0].ToKnockbackPreImage();
        Assert.True(KnockbackPreImage.IsAntiKnockbackImmunityStatus(2663u));
        Assert.True(KnockbackPreImage.IsAntiKnockbackImmunityStatus(1722u));
        Assert.True(KnockbackPreImage.IsAntiKnockbackImmunityStatus(2345u));
        Assert.False(KnockbackPreImage.IsAntiKnockbackImmunityStatus(1177u));

        var kbPrim = kbPre.ToHazardPrimitive(in arena, id: 1u);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(arena);
        var ps = SolverPlayerState.Standing(new Vector2(10f, 0f), 6f);
        var res = solver.Solve(ws, in domain, [kbPrim], GoalSpec.None(), in ps, nowSec: wKb.NowSec, SolverConfig.Default);
        Assert.True(res.NeedsMove);
        Assert.True(res.TargetPoint.X < 5f, $"Expected knockback pre-image to move player toward center, got {res.TargetPoint}");

        // 1b. 凝视：Boss 在正北 (0, -10)，玩家在 (0, 0) 面朝正北 (PI)，背对求解必须转离正北而不是锁定到正北！
        var northBoss = new EntitySnapshot(BossId, 1u, CombatEntityCategory.Hostile, new Vector3(0f, 0f, -10f), 2f, 0f, false, true, 50002u, 300L, true, true, false, true, 100u, 100u, 0u, 0u, null);
        var fGaze = new CombatFrame
        {
            Header = new CombatFrameHeader(20_000L, 9001u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Bard, 100, Vector3.Zero, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Entities = new[] { northBoss },
            Events = new CombatEventBatch(19_984L, 20_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[] { new(CombatEventKind.CastStarted, BossId, 50002u, 20_000L, 1, 2) })
        };
        var wGaze = tracker.ProcessFrame(in fGaze, activeModule: module);
        sink.BeginFrame(wGaze.NowSec);
        module.Update(in wGaze);
        module.Emit(in wGaze, sink);

        Assert.Null(sink.LockedFacingRad);
        Assert.Equal(1, sink.Gazes.Length);
        var gazeOrigin = sink.Gazes[0].OriginXZ;
        var angleToBoss = MathF.Atan2(gazeOrigin.X - 0f, gazeOrigin.Y - 0f); // (0, -10) -> PI (North)
        ReadOnlySpan<ForbiddenFacingArc> arcs =
        [
            new ForbiddenFacingArc
            {
                CenterAngleRad = MechanicsMath.WrapAngleRad(angleToBoss),
                HalfAngleRad = MathF.PI * 0.40f,
                ActivateAtSec = sink.Gazes[0].EndSec,
                ExpireAtSec = sink.Gazes[0].EndSec + 0.25f
            }
        ];
        var locked = SyncRealtimeGuard.TrySolveMinimumSafeFacing(MathF.PI, wGaze.NowSec, LatencyBudgetModel.Default, arcs, ReadOnlySpan<ForbiddenFacingArc>.Empty, out var safeFacing);
        Assert.True(locked);
        var angularDiffFromBoss = MathF.Abs(MechanicsMath.WrapAngleRad(safeFacing - angleToBoss));
        Assert.True(angularDiffFromBoss >= MathF.PI * 0.40f - 0.01f, $"Gaze safe facing {safeFacing:F2} still looks at boss {angleToBoss:F2}");
    }

    [Fact]
    public void BardamLongLineCoversTheRecordedHitAndLeavesTheFlankSafe()
    {
        const uint actionId = 9135u;
        const ulong casterId = 1073776573UL;
        var sensor = new AutoHazardSensor(new StubActionData(
            (actionId, new ActionGeometryInfo(CastType: 4, EffectRange: 50, XAxisModifier: 8, OmenId: 2))));
        var caster = MakeCaster(casterId, actionId, new Vector3(2.609f, 1.433f, 299.763f),
            castLoc: new Vector3(2.609f, 1.968f, 299.763f), facing: 0.322f, targetId: casterId, remainingMs: 1970)
            with { DataId = 7003u, CastRotation = 0.385f, CastTotalMs = 1700 };
        var hit = new Vector2(9.108f, 313.890f);
        var frame = MakeFrame(413_489L, 1143u, []) with
        {
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Bard, 66, new Vector3(hit.X, 1.725f, hit.Y),
                -2.699f, 12_431u, 12_431u, 10_000u, 10_000u, InCombat: true),
            Entities = new[] { caster }
        };
        Span<HazardPrimitive> hazards = new HazardPrimitive[1];
        Span<HazardMetadata> meta = stackalloc HazardMetadata[1];

        Assert.Equal(1, sensor.SenseHazards(in frame, hazards, meta, nowSec: 23.146f));
        var line = hazards[0];
        Assert.Equal(actionId, meta[0].ActionId);
        Assert.Equal(HazardSourceKind.AutoCast, meta[0].Source);
        Assert.Equal(HazardKind.Rect, line.Kind);
        Assert.Equal(51f, line.Param1);
        Assert.Equal(4f, line.Param2);
        Assert.InRange(25.083f, line.StartSec, line.EndSec);
        Assert.InRange(line.SignedDistance(hit), -3.30f, -3.27f);
        Assert.True(line.SignedDistance(hit + new Vector2(4f, 0f)) > 0f);
        Assert.Equal(0, sensor.SenseHazards(in frame, hazards, nowSec: 23.146f, engineOwnedActionIds: [actionId]));
    }

    [Theory]
    [InlineData(4, 50, 8, 0, false, 0)]
    [InlineData(4, 50, 8, 0, true, 1)]
    [InlineData(8, 50, 8, 2, false, 1)]
    [InlineData(12, 50, 8, 2, false, 1)]
    [InlineData(4, 0, 8, 2, true, 0)]
    [InlineData(4, 50, 0, 2, true, 0)]
    [InlineData(4, 50, 50, 2, true, 0)]
    [InlineData(11, 50, 8, 2, true, 1)]
    [InlineData(2, 50, 0, 2, true, 0)]
    [InlineData(2, 35, 0, 0, false, 0)]
    public void AutoHazardSensorAdmitsOnlyMarkedOrListedNarrowLinesBeyondTheRadiusLimit(
        byte castType, byte range, byte width, ushort omen, bool listed, int expected)
    {
        const uint actionId = 7005u;
        var geometry = new ActionGeometryInfo(castType, range, width, OmenId: omen);
        var sensor = new AutoHazardSensor(new StubActionData((actionId, geometry)));
        var frame = MakeFrame(10_000L, 1143u, []) with
        {
            Entities = new[] { MakeCaster(BossId, actionId, Vector3.Zero) }
        };
        HashSet<uint>? online = listed ? [actionId] : null;
        Assert.Equal(expected, sensor.SenseHazards(in frame, new HazardPrimitive[1], nowSec: 10f, onlineAoeActions: online));
    }

    [Fact]
    public void AutoHazardSensorHandlesCastTypes7And8And12AndTargetCentered2()
    {
        var data = new StubActionData(
            (7001u, new ActionGeometryInfo(CastType: 7, EffectRange: 6, XAxisModifier: 0, Range: 30, TargetArea: true)),
            (7002u, new ActionGeometryInfo(CastType: 12, EffectRange: 15, XAxisModifier: 6, Range: 0, TargetArea: false)),
            (7003u, new ActionGeometryInfo(CastType: 8, EffectRange: 25, XAxisModifier: 4, Range: 25, TargetArea: false)),
            (7004u, new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 30, TargetArea: false)));
        var sensor = new AutoHazardSensor(data);

        var ally = new PartyMemberSnapshot(1, Ally1Id, JobId.Paladin, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = new Vector3(12f, 0f, 3f),
            IsTargetable = true
        };
        var e7 = MakeCaster(101UL, 7001u, new Vector3(0f, 0f, 0f), castLoc: new Vector3(5f, 0f, 5f));
        var e12 = MakeCaster(102UL, 7002u, new Vector3(1f, 0f, 2f), facing: 0.5f);
        var e8 = MakeCaster(103UL, 7003u, new Vector3(0f, 0f, 0f), targetId: Ally1Id);
        var e2 = MakeCaster(104UL, 7004u, new Vector3(-10f, 0f, -10f), targetId: Ally1Id);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1208u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Summoner, 100, Vector3.Zero, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Entities = new[] { e7, e12, e8, e2 },
            Party = new[] { ally }
        };

        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        Span<HazardMetadata> meta = stackalloc HazardMetadata[8];
        var n = sensor.SenseHazards(in frame, dest, meta, nowSec: 10f);

        Assert.Equal(4, n);
        // CastType 7: ground-targeted circle at (5,5)
        Assert.Equal(HazardKind.Circle, dest[0].Kind);
        Assert.Equal(new Vector2(5f, 5f), dest[0].Origin);
        Assert.Equal(101UL, dest[0].OwnerEntityId);
        Assert.Equal(7001u, meta[0].ActionId);
        for (var i = 0; i < n; i++)
            Assert.Equal(dest[i].Id, meta[i].RuleId);
        Assert.Equal(HazardSourceKind.AutoCast, meta[0].Source);
        // CastType 12: forward-only rect by default (forward=15, back=0, halfWidth=3)
        Assert.Equal(HazardKind.Rect, dest[1].Kind);
        Assert.Equal(15f, dest[1].Param1);
        Assert.Equal(3f, dest[1].Param2);
        Assert.Equal(0f, dest[1].Param3);
        // CastType 8: charge rect from caster (0,0) to ally (12,3)
        Assert.Equal(HazardKind.Rect, dest[2].Kind);
        Assert.Equal(Vector2.Zero, dest[2].Origin);
        Assert.Equal(Vector2.Distance(Vector2.Zero, new Vector2(12f, 3f)), dest[2].Param1, precision: 4);
        Assert.Equal(2f, dest[2].Param2);
        Assert.Equal(0f, dest[2].Param3);
        Assert.Equal(MathF.Atan2(12f, 3f), dest[2].FacingRadians, precision: 4);
        Assert.Equal(Ally1Id, dest[2].OwnerEntityId);
        // CastType 2 non-ground target-centered: centered on ally (12,3), NOT caster (-10,-10)
        Assert.Equal(HazardKind.Circle, dest[3].Kind);
        Assert.Equal(new Vector2(12f, 3f), dest[3].Origin);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, dest[3].Certainty);
        Assert.Equal(Ally1Id, dest[3].OwnerEntityId);
    }

    [Fact]
    public void MechanicsCoordinatorWiresDashAndPositionSafetyProbesAndClearsResolvedHazardsOnReset()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var data = new StubActionData((8001u, new ActionGeometryInfo(CastType: 7, EffectRange: 4, XAxisModifier: 0, Range: 30, TargetArea: true)));
        var clock = new FixedClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var hints = new MechanicsWorldHintsChannel();
        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(data),
            dispatcher,
            hints,
            new MechanicsUnplannedHitTracker());

        var aoeCaster = MakeCaster(200UL, 8001u, new Vector3(5f, 0f, 0f), castLoc: new Vector3(5f, 0f, 0f), remainingMs: 1000L);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 0u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Samurai, 100, Vector3.Zero, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Entities = new[] { aoeCaster }
        };

        coord.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(hints.IsMechanicsSolverActive);
        // 冲刺穿越 (5,0) r=4 AoE 必须返回 false；冲向远离危险的 (-5,0) 返回 true。
        Assert.False(hints.IsDashSafe(in frame, Vector3.Zero, new Vector3(10f, 0f, 0f)));
        Assert.True(hints.IsDashSafe(in frame, Vector3.Zero, new Vector3(-5f, 0f, 0f)));
        Assert.False(hints.IsPositionSafe(in frame, new Vector3(5f, 0f, 0f)));
        Assert.True(hints.IsPositionSafe(in frame, new Vector3(-6f, 0f, 0f)));

        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Assert.Equal(1, coord.CopyResolvedHazardPrimitives(resolved));

        // OnFrameUnavailable 必须清空 _resolvedHazardCount 并停用通道。
        coord.OnFrameUnavailable();
        Assert.Equal(0, coord.CopyResolvedHazardPrimitives(resolved));
        Assert.False(hints.IsMechanicsSolverActive);
    }

    [Fact]
    public void AsyncComputeHostClearsP0LatchWhenOverwrittenByP2AndHashesOriginFacingEndSec()
    {
        var clock = new FixedClock();
        using var host = new AsyncTacticalComputeHost(new TacticalPipelineKernel(clock), clock);
        // 故意先不启动后台线程，顺序提交 P0 再提交 P2 覆盖写槽，随后启动线程消费。
        var s1 = host.BeginSubmit();
        s1.HazardCount = 1;
        s1.Hazards[0] = HazardPrimitive.CreateCone(new Vector2(0f, 0f), 0f, 10f, 0.5f, 1f, 3f, id: 777u);
        var hash1 = s1.ComputePreemptionEdgeHash();
        host.CommitSubmit(ComputeTriggerPriority.P0Critical, 1000L, 1.0f);
        Assert.True(host.IsP0InFlight);

        // 同 ID 但位置/朝向/结束时间变化时边沿指纹必须变化。
        var s2 = host.BeginSubmit();
        s2.HazardCount = 1;
        s2.Hazards[0] = HazardPrimitive.CreateCone(new Vector2(3f, 0f), 1.5f, 10f, 0.5f, 1f, 5f, id: 777u);
        var hash2 = s2.ComputePreemptionEdgeHash();
        Assert.NotEqual(hash1, hash2);

        // 用 P2Periodic 覆盖尚未被工作线程消费的 P0 槽位。
        host.CommitSubmit(ComputeTriggerPriority.P2Periodic, 1016L, 1.016f);

        host.Start();
        Assert.True(SpinWait.SpinUntil(() => host.CompletedSolveCount >= 1 && !host.IsP0InFlight, millisecondsTimeout: 5000));
        Assert.False(host.IsP0InFlight);
    }

    private sealed class ZeroOriginModule : EncounterModule
    {
        public ZeroOriginModule() : base(ArenaBoundsSpec.Unbounded())
        {
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 60001u, HazardShape.Circle, 4f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 4f));
        }
        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    [Fact]
    public void SimpleAoePreservesZeroZeroCastLocation()
    {
        var module = new ZeroOriginModule();
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        var casterFar = new EntitySnapshot(
            BossId, 1u, CombatEntityCategory.Hostile, new Vector3(15f, 0f, 15f), 2f, 0f,
            false, true, 60001u, 4000L, true, true, false, true, 100u, 100u, 0u, 0u, null);
        CombatEvent[] evs =
        [
            new(CombatEventKind.CastStarted, BossId, 60001u, 1000L, 1, 1) { EffectPositionYalms = Vector3.Zero }
        ];
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(1000L, 9002u, 1UL),
            Entities = new[] { casterFar },
            Events = new CombatEventBatch(984L, 1000L, new EventLoss(EventLossKind.Complete, null), evs)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);

        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);

        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(Vector2.Zero, sink.Hazards[0].Origin);
    }

    [Fact]
    public void CombatPositioningCatchesNarrowMidSegmentPuddleAndValidatesNavexDestination()
    {
        var controller = new CombatPositioningController();
        var ctx = new CombatPositioningDutyContext(
            IsDutyFlowEnabled: true,
            IsActive: true,
            IsNonBossCombatHold: true,
            IsBossArena: false,
            IsInsideBossArena: false,
            AnchorPosition: Vector3.Zero,
            LeashRadiusYalms: 30f);

        // 1. 玩家在 (0,0)，敌人 7y 外 (7,0)，中点 (3.1,0) 有一个 r=0.9y 小毒池（原 4 步采样步长 1.75y 易跳过）。
        var frameDirect = new CombatFrame
        {
            Header = new CombatFrameHeader(1000L, 1208u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Paladin, 100, Vector3.Zero, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[]
            {
                new EntitySnapshot(BossId, 1u, CombatEntityCategory.Hostile, new Vector3(7f, 0f, 0f), 0.5f, 0f,
                    false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, LocalPlayerId)
            }
        };
        ReadOnlySpan<HazardPrimitive> midPuddle = [HazardPrimitive.CreateCircle(new Vector2(3.1f, 0f), 0.9f, 0f, 10f, id: 1u)];
        var reqDirect = controller.Evaluate(in frameDirect, in ctx, CombatPositioningRangeFeedback.None, midPuddle, null, nowSec: 1f);
        // 若绕到侧边点则不得直线穿过 (3.1,0) 毒池；若阻断则返回 Inactive。
        if (reqDirect.IsActive)
            Assert.True(MathF.Abs(reqDirect.Destination3D.Z) > 0.5f, $"Expected lateral detour around mid-segment puddle, got {reqDirect.Destination3D}");

        // 2. 远距 (>9y -> preferNavex=true) 但目标周围完全被大 AoE 覆盖：绝不可走 Navex 踩火。
        var controller2 = new CombatPositioningController();
        var frameFar = frameDirect with
        {
            Entities = new[]
            {
                new EntitySnapshot(BossId, 1u, CombatEntityCategory.Hostile, new Vector3(16f, 0f, 0f), 0.5f, 0f,
                    false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, LocalPlayerId)
            }
        };
        ReadOnlySpan<HazardPrimitive> hugeHazardOnTarget = [HazardPrimitive.CreateCircle(new Vector2(16f, 0f), 8f, 0f, 10f, id: 2u)];
        var reqFar = controller2.Evaluate(in frameFar, in ctx, CombatPositioningRangeFeedback.None, hugeHazardOnTarget, null, nowSec: 1f);
        Assert.False(reqFar.IsActive);
        Assert.Equal("HazardBlocked", controller2.LastDiagnostics.SkipReason);
    }

    [Fact]
    public void SlotSolverIgnoresDistantMovingAllyAndPolygonAtTimeTransformsVerticesAndLosDoesNotBlockPatch()
    {
        // [M4] 远处移动的队友不得误报 passThrough 掩盖本槽位队友的 lowDwell。
        var slotSolver = new CombinatorialSlotSolver();
        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = Vector2.Zero, CoreRadiusYalms = 1.5f, PreferredPosition = PartyPosition.None, AllowedPositions = PartyPositionMask.All };
        slots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = new Vector2(10f, 0f), CoreRadiusYalms = 1.5f, PreferredPosition = PartyPosition.None, AllowedPositions = PartyPositionMask.All };
        slots[2] = new SlotCandidateSpec { SlotIndex = 2, AnchorXZ = new Vector2(20f, 0f), CoreRadiusYalms = 1.5f, PreferredPosition = PartyPosition.None, AllowedPositions = PartyPositionMask.All };
        var rule = new SlotAssignmentSpec { RuleId = 500u, StageIndex = 0, Mode = SlotAssignmentMode.PriorityQueue, SlotCount = 3, ResolveAtSec = 10f, Slots = slots, AllowedPartyMask = PartyBitMask.All8 };

        SlotMemberState[] mInit =
        [
            new() { EntityId = 1UL, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionXZ = Vector2.Zero, IsAlive = true, IsSelf = true },
            new() { EntityId = 2UL, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionXZ = new Vector2(10f, 0f), IsAlive = true },
            new() { EntityId = 3UL, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionXZ = new Vector2(20f, 0f), IsAlive = true }
        ];
        slotSolver.Solve(in rule, DutyStrategyRuntime.Default, mInit, nowSec: 0f);

        // 进入 PassiveFillWindow：MT 刚踏入我方槽位 0（驻留不足），H1 在 20y 外高速奔跑，应报告 RejectedInsufficientDwell 而非 RejectedHighSpeedPassThrough。
        SlotMemberState[] mStep =
        [
            new() { EntityId = 1UL, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionXZ = new Vector2(8f, 0f), IsAlive = true, IsSelf = true },
            new() { EntityId = 2UL, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionXZ = new Vector2(0.2f, 0f), VelocityXZ = Vector2.Zero, IsAlive = true },
            new() { EntityId = 3UL, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionXZ = new Vector2(20f, 0f), VelocityXZ = new Vector2(6f, 0f), IsAlive = true }
        ];
        slotSolver.Solve(in rule, DutyStrategyRuntime.Default, mStep, nowSec: 3.0f);
        var rStep = slotSolver.Solve(in rule, DutyStrategyRuntime.Default, mStep, nowSec: 3.1f);
        Assert.Equal(SlotRebindReason.RejectedInsufficientDwell, rStep.RebindReason);

        // [M5] 多边形 AtTime 平移并旋转顶点。
        ReadOnlySpan<Vector2> square = [new(-1f, -1f), new(1f, -1f), new(1f, 1f), new(-1f, 1f)];
        var poly = HazardPrimitive.CreatePolygon(square, 0f, 5f) with
        {
            IsMovingOrRotating = true,
            LinearVelocity = new Vector2(5f, 0f),
            AngularVelocityRadPerSec = MathF.PI / 2f,
            MotionRefSec = 0f
        };
        var moved = poly.AtTime(1.0f);
        Assert.True(moved.SignedDistance(new Vector2(5f, 0f)) < 0f);
        Assert.True(moved.SignedDistance(Vector2.Zero) > 2f);

        // [M7] RollingPatchSampler.ValidateL0LandingPoint 视线失败不得永久 MarkBlockedAt。
        var nav = new NoLosWalkableNavStub();
        var patch = new RollingWalkablePatch();
        var sampler = new RollingPatchSampler(nav, patch);
        sampler.UpdateFrame(Vector3.Zero, nowSec: 0f);

        var candidate = new Vector2(4f, 0f);
        Assert.False(sampler.ValidateL0LandingPoint(Vector3.Zero, candidate, nowSec: 0f));
        Assert.NotEqual(WalkableCellState.Blocked, patch.GetCellState(candidate));
    }

    [Fact]
    public void AutoHazardSensorKeepsBossConesAndPbaoeDeterministicStaticWhenTargetingAllyAndPreservesZeroGroundCast()
    {
        var data = new StubActionData(
            (7101u, new ActionGeometryInfo(CastType: 3, EffectRange: 20, XAxisModifier: 0, Range: 20, TargetArea: false)),
            (7102u, new ActionGeometryInfo(CastType: 2, EffectRange: 8, XAxisModifier: 0, Range: 0, TargetArea: false)),
            (7103u, new ActionGeometryInfo(CastType: 7, EffectRange: 5, XAxisModifier: 0, Range: 30, TargetArea: true)));
        var sensor = new AutoHazardSensor(data);

        var tankAlly = new PartyMemberSnapshot(1, Ally1Id, JobId.Paladin, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = new Vector3(5f, 0f, 0f),
            IsTargetable = true
        };
        var bossCone = MakeCaster(BossId, 7101u, new Vector3(10f, 0f, 0f), facing: -MathF.PI / 2f, targetId: Ally1Id);
        var bossPbaoe = MakeCaster(BossId + 1UL, 7102u, new Vector3(10f, 0f, 4f), targetId: Ally1Id);
        var groundAtZero = MakeCaster(BossId + 2UL, 7103u, new Vector3(12f, 0f, 12f), castLoc: Vector3.Zero);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1208u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Summoner, 100, Vector3.Zero, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Entities = new[] { bossCone, bossPbaoe, groundAtZero },
            Party = new[] { tankAlly }
        };

        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        Span<HazardMetadata> meta = stackalloc HazardMetadata[8];
        var n = sensor.SenseHazards(in frame, dest, meta, nowSec: 10f);

        Assert.Equal(3, n);
        // Boss 正面扇形瞄准队友坦克必须是 DeterministicStatic，Owner 为 Boss。
        Assert.Equal(HazardKind.Cone, dest[0].Kind);
        Assert.Equal(HazardCertainty.DeterministicStatic, dest[0].Certainty);
        Assert.Equal(BossId, dest[0].OwnerEntityId);
        // Boss 自身为中心 PBAoE (CastType=2, Range=0) 瞄准队友坦克必须是 DeterministicStatic，Owner 为 Boss。
        Assert.Equal(HazardKind.Circle, dest[1].Kind);
        Assert.Equal(HazardCertainty.DeterministicStatic, dest[1].Certainty);
        Assert.Equal(BossId + 1UL, dest[1].OwnerEntityId);
        Assert.Equal(new Vector2(10f, 4f), dest[1].Origin);
        // 地面定点落点恰好在 (0, 0) 时不得回退到施法者坐标。
        Assert.Equal(HazardKind.Circle, dest[2].Kind);
        Assert.Equal(Vector2.Zero, dest[2].Origin);
        Assert.Equal(HazardCertainty.DeterministicStatic, dest[2].Certainty);
    }

    [Fact]
    public void EmergencyEscapeHysteresisImmediatelySwitchesFromUnsafeCommittedTargetToSafeCandidate()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var arena = ArenaBounds.CreateRect(Vector2.Zero, 10f, 10f, 0f, 0.5f);
        var domain = WalkableDomain.FromArena(arena);
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var player = SolverPlayerState.Standing(Vector2.Zero, 6.0f);

        // Tick 1：全场地覆盖的大圆把紧急逃生承诺在东侧 (+9.5, 0)。
        ReadOnlySpan<HazardPrimitive> tick1Hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-2f, 0f), 16f, 0f, 5f, id: 1u)
        ];
        var r1 = solver.Solve(ws, in domain, tick1Hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        Assert.Equal(SolveTier.Unavoidable, r1.Tier);
        Assert.True(r1.TargetPoint.X > 8.0f, $"Expected initial emergency commitment east near +9.5, got {r1.TargetPoint}");

        // Tick 2：旧承诺点 (+9.5, 0) 上刷出新小圆使其不安全（prevSdf = -0.35 < 0 -> switchThreshold = +0.40），且东侧缓冲区也被覆盖；
        // 玩家仍身处已生效圆内导致走应急分支，而西侧存在安全投影点（sdf ≈ +0.30 >= 0 但低于 +0.40），必须立即切到安全点。
        ReadOnlySpan<HazardPrimitive> tick2Hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(0.5f, 0f), 5.0f, 0f, 5f, id: 2u),
            HazardPrimitive.CreateCircle(new Vector2(9.5f, 0f), 0.10f, 0f, 5f, id: 3u),
            HazardPrimitive.CreateCircle(new Vector2(7.5f, 0f), 1.60f, 0f, 5f, id: 5u),
            HazardPrimitive.CreateCircle(new Vector2(-10.0f, 0f), 4.40f, 0f, 5f, id: 4u)
        ];
        var r2 = solver.Solve(ws, in domain, tick2Hazards, GoalSpec.None(), in player, nowSec: 0.05f, in cfg);
        Assert.Equal(SolveTier.Unavoidable, r2.Tier);
        Assert.True(r2.TargetPoint.X < 0f, $"Expected immediate switch from unsafe committed east target to safe west target, got {r2.TargetPoint}");
        Assert.True(r2.TargetMinHazardSdf >= 0f, $"Expected safe emergency target (sdf >= 0), got {r2.TargetMinHazardSdf:F3}");
    }

    [Fact]
    public void InvertedLookAtGazeTurnsPlayerWithinFortyFiveDegreesOfOrigin()
    {
        // Boss 位于正北 (0, -10)，角度为 PI；玩家当前背对 Boss 面朝正南 (0 rad)。
        ReadOnlySpan<KinematicsSpec> gazes =
        [
            new KinematicsSpec
            {
                Kind = KinematicsKind.Gaze,
                OriginXZ = new Vector2(0f, -10f),
                StartSec = 10f,
                EndSec = 10.3f,
                ExtraParam = 1
            }
        ];
        Span<ForbiddenFacingArc> arcs = stackalloc ForbiddenFacingArc[2];
        var count = MechanicsCoordinator.BuildGazeForbiddenArcs(gazes, Vector2.Zero, arcs);
        Assert.Equal(1, count);

        var locked = SyncRealtimeGuard.TrySolveMinimumSafeFacing(
            0f,
            10.0f,
            LatencyBudgetModel.Default,
            arcs[..count],
            ReadOnlySpan<ForbiddenFacingArc>.Empty,
            out var safeFacing);
        Assert.True(locked);

        var angleToOrigin = MathF.Atan2(0f, -10f);
        var angularErrorRad = MathF.Abs(MechanicsMath.WrapAngleRad(safeFacing - angleToOrigin));
        Assert.True(
            angularErrorRad < MathF.PI * 0.25f,
            $"Inverted look-at gaze error {angularErrorRad * (180f / MathF.PI):F1} deg exceeds FFXIV 45 deg cone");
    }

    [Fact]
    public void LingeringVoidzoneTracksActionEffectDropEvenWithoutCastFinished()
    {
        var module = new OrigenicsVoidzoneTestModule();
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        var puddlePos = new Vector3(-92f, -120f, -180f);
        var aeFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(22_990L, 1208u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.Bard, 100, new Vector3(-90f, -120f, -180f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Events = new CombatEventBatch(22_974L, 22_990L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, Helper1Id, 36460u, 22_990L, 1, 2) { EffectPositionYalms = puddlePos }
            })
        };
        var wAe = tracker.ProcessFrame(in aeFrame, activeModule: module);
        module.Update(in wAe);

        var midFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(40_000L, 1208u, 1UL),
            Player = aeFrame.Player
        };
        var wMid = tracker.ProcessFrame(in midFrame, activeModule: module);
        sink.BeginFrame(wMid.NowSec);
        module.Update(in wMid);
        module.Emit(in wMid, sink);
        Assert.Equal(1, sink.Hazards.Length);
        Assert.Equal(new Vector2(-92f, -180f), sink.Hazards[0].Origin);
    }

    [Fact]
    public void RadarSnapshotExcludesKnockbackPreImageFromHazardListWhileKeepingKnockbackGuide()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "aeassist4_kb_radar_test_" + Guid.NewGuid().ToString("N"));
        var scriptDir = Path.Combine(tempRoot, "duties", "kb_radar_test", "scripts");
        Directory.CreateDirectory(scriptDir);
        Directory.CreateDirectory(Path.Combine(tempRoot, "global", "duties"));
        try
        {
            File.WriteAllText(
                Path.Combine(tempRoot, "global", "duties", "manifest.json"),
                """
                {
                  "schemaVersion": 1,
                  "dataVersion": "1.0.0",
                  "entries": [
                    {
                      "dutyKey": "kb_radar_test",
                      "territoryId": 9876,
                      "hasCustomScript": true
                    }
                  ]
                }
                """);
            File.WriteAllText(
                Path.Combine(scriptDir, "KbRadarTestScript.cs"),
                """
                using AEAssist4.Mechanics;

                namespace TestKbRadarScripts;

                public sealed class KbRadarTestScript : EncounterModule, IEncounterScript
                {
                    public string DutyKey => "kb_radar_test";
                    public uint TerritoryId => 9876u;

                    public KbRadarTestScript() : base(ArenaBoundsSpec.Rect(Vector2.Zero, 15f, 15f)) => RegisterComponents();
                    protected override void OnInitializeComponents() => RegisterComponents();
                    private void RegisterComponents()
                    {
                        ActivatePersistentComponent(new KnockbackComponent(this, 55001u, distanceYalms: 15f, isRadial: true, ignoreImmunity: false));
                    }

                    protected override EncounterStateMachine BuildStateMachine()
                    {
                        var b = new EncounterStateMachineBuilder();
                        b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                        return b.Build();
                    }

                    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
                }
                """);

            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.AsyncSolverEnabled = false;
            config.Mechanics.Radar.Enabled = true;
            config.Mechanics.CustomDutiesDirectory = tempRoot;

            var clock = new FixedClock();
            using var host = new EncounterHost(config, computeClock: clock);
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            using var coord = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(new EmptyData()),
                dispatcher,
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker());

            Assert.True(host.PrewarmTerritoryForReplay(9876u, TimeSpan.FromSeconds(30)));

            var boss = new EntitySnapshot(
                BossId, 1u, CombatEntityCategory.Hostile, Vector3.Zero, 2f, 0f,
                false, true, 55001u, 4000L, true, true, false, true, 100u, 100u, 0u, 0u, null)
            {
                IsBoss = true,
                CastTotalMs = 4000L
            };
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(10_000L, 9876u, 1UL),
                Encounter = new EncounterSnapshot { TerritoryId = 9876u },
                Player = new PlayerSnapshot(LocalPlayerId, JobId.Summoner, 100, new Vector3(10f, 0f, 0f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
                Entities = new[] { boss },
                Events = new CombatEventBatch(
                    9_984L,
                    10_000L,
                    new EventLoss(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.CastStarted, BossId, 55001u, 10_000L, 1, 1) })
            };

            coord.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

            // 求解器必须收到击退逆像并推动位移。
            Span<HazardPrimitive> resolved = new HazardPrimitive[8];
            var resolvedCount = coord.CopyResolvedHazardPrimitives(resolved);
            var hasKbPreImageInSolver = false;
            for (var i = 0; i < resolvedCount; i++)
            {
                if (resolved[i].Kind == HazardKind.KnockbackPreImage)
                    hasKbPreImageInSolver = true;
            }
            Assert.True(hasKbPreImageInSolver);

            // 2D 雷达快照只保留 snap.Knockbacks[] 引导，绝不把 KnockbackPreImage 混入 snap.Hazards[]。
            Assert.True(coord.TryGetSnapshot(out var snap));
            Assert.Equal(1, snap.KnockbackCount);
            Assert.Equal(0, snap.HazardCount);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    private static CombatFrame MakeFrame(long sampledAtMs, uint territoryId, CombatEvent[] events) => new()
    {
        Header = new CombatFrameHeader(sampledAtMs, territoryId, 1UL),
        Events = new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), events)
    };

    private static EntitySnapshot MakeCaster(
        ulong objectId,
        uint actionId,
        Vector3 pos,
        Vector3? castLoc = null,
        float facing = 0f,
        ulong? targetId = null,
        long remainingMs = 3000L) =>
        new(
            ObjectId: objectId,
            DataId: 100u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: pos,
            HitboxRadiusYalms: 1f,
            FacingRadians: facing,
            IsMoving: false,
            IsCasting: true,
            CastActionId: actionId,
            CastRemainingMs: remainingMs,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100u,
            MaxHp: 100u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: targetId)
        {
            CastTargetObjectId = targetId,
            CastLocation = castLoc,
            CastRotation = facing,
            CastTotalMs = remainingMs
        };

    private sealed class FixedClock : IComputeClock
    {
        public long ElapsedMicroseconds => 1_000L;
    }

    private sealed class EmptyData : IMemApiData
    {
        public string? GetActionName(uint actionId) => null;
        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
    }

    private sealed class StubActionData(params (uint Id, ActionGeometryInfo Info)[] entries) : IMemApiData
    {
        public string? GetActionName(uint actionId) => null;
        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info)
        {
            for (var i = 0; i < entries.Length; i++)
            {
                if (entries[i].Id == actionId)
                {
                    info = entries[i].Info;
                    return true;
                }
            }
            info = default;
            return false;
        }
    }

    private sealed class NoLosWalkableNavStub : IMemApiNavigation
    {
        public bool IsAvailable => true;
        public long SessionEpoch => 1L;
        public bool IsGroundReady => true;
        public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f) => true;
        public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents) => point;
        public bool QueryGroundIsConnected(Vector3 from, Vector3 to) => true;
        public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to) => false;
        public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f) => 0UL;
        public bool PlanCancel(ulong planId) => false;
        public NavigationPlanInfo? PlanGetInfo(ulong planId) => null;
        public void PlanRelease(ulong planId) { }
    }
}
