using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #335 引擎共性 P0 修复回归测试：
/// G（<see cref="SyncRealtimeGuard.Evaluate"/> 纯辅助模式静默偏离/晚提交回退并保留真实危险告警）、
/// E（<see cref="EncounterWorldTracker"/> Cat 34 头标源实体与权威目标契约）、
/// D（<see cref="Voidzone"/>/<see cref="VoidzoneComponent"/> 默认权重提升与 <see cref="HybridAvoidanceSolver"/> >64 淘汰顺序）、
/// C（<see cref="TetherComponent"/>/<see cref="Chains"/> 可选断线宽限窗与默认即时清除）。
/// </summary>
public sealed class Issue335EngineCommonalitiesTests
{
    private static readonly ArenaBounds StandardArena = ArenaBounds.CreateCircle(Vector2.Zero, 25f);

    private sealed class TestModule : EncounterModule
    {
        public TestModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 30f)) { }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var builder = new EncounterStateMachineBuilder();
            builder.Phase("P1", b => b.Timeout(1u, 999f, "p1_idle"));
            return builder.Build();
        }
    }

    private sealed class IconRecorder(EncounterModule module) : EncounterComponent(module)
    {
        public List<(ulong ActorId, int ActorPartySlot, uint IconId, ulong TargetEntityId)> Events { get; } = [];

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec) =>
            Events.Add((actor.EntityId, actor.PartySlot, iconId, targetEntityId));
    }

    private sealed class IconRecordingModule : EncounterModule
    {
        public IconRecorder Recorder { get; }

        public IconRecordingModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 30f))
        {
            Recorder = new IconRecorder(this);
            ActivatePersistentComponent(Recorder);
        }
    }

    private sealed class RecordingSink : IMechanicSink
    {
        public List<HazardSpec> Hazards { get; } = [];
        public List<GoalHintSpec> Goals { get; } = [];
        public List<CoupledBandSpec> CoupledBands { get; } = [];
        public List<CombatHintSpec> CombatHints { get; } = [];

        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitGoal(in GoalHintSpec goal) => Goals.Add(goal);
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) { }
        public void SubmitCoupledBand(in CoupledBandSpec band) => CoupledBands.Add(band);
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
        public void SubmitKinematicsOverride(in KinematicsSpec kinematics) { }
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SubmitCombatHint(in CombatHintSpec hint) => CombatHints.Add(hint);
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
        public void RegisterOwnedActionId(uint actionId) { }
        public void RegisterOwnedHeadmarkerId(uint headmarkerId) { }
        public void RegisterOwnedTetherId(uint tetherId) { }
    }

    private static EncounterWorldView BuildWorld(
        EncounterModule module,
        float nowSec,
        in EncounterActor self,
        EncounterActor[] party,
        EncounterActor[] actors,
        in EncounterActor primaryBoss) =>
        new()
        {
            NowSec = nowSec,
            Player = self,
            PlayerSlot = self.PartySlot,
            PrimaryBoss = primaryBoss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = actors,
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

    private static CommittedTrajectoryPlan MakeMovingPlan(long sampledAtMs, float commitAtSec)
    {
        var p = new CommittedTrajectoryPlan
        {
            IsValid = true,
            Epoch = 1UL,
            Generation = 1L,
            InputSampledAtMs = sampledAtMs,
            SolvedAtSec = commitAtSec,
            CommitAtSec = commitAtSec,
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            TargetPointXZ = new Vector2(8f, 0f),
            NextWaypointXZ = new Vector2(8f, 0f),
            SegmentCount = 1
        };
        p.Segments[0] = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = new Vector2(8f, 0f),
            ArriveAtSec = commitAtSec + 1.5f,
            DepartAtSec = commitAtSec + 1.5f,
            MoveMode = TrajectoryMoveMode.Run
        };
        return p;
    }

    // =========================================================================
    // Pattern G: AssistOnlyMode suppresses manual deviation / late-commit alarms
    // =========================================================================

    [Fact]
    public void SyncRealtimeGuard_AssistOnlyModeSuppressesTrackingDeviationAndLateCommitFallbackWhenSafe()
    {
        var budget = new LatencyBudgetModel(60f, hasRttSample: true);
        var domain = WalkableDomain.FromArena(StandardArena);

        // 1. 追踪偏差：正常接管模式仍报 TrackingDeviationFallback；纯辅助模式静默并请求重规划。
        var guardTakeover = new SyncRealtimeGuard();
        var baseInput = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 1_010L,
            NowSec = 1.01f,
            SelfPositionXZ = new Vector2(0.05f, 0f),
            MoveSpeedYalmsPerSec = 6.0f,
            LatencyBudget = budget,
            WalkableDomain = domain,
            Goal = GoalSpec.None(),
            SkipReflexSolve = true
        };
        Assert.Equal(
            RealtimeGuardReason.TrackingCommittedPlan,
            guardTakeover.Evaluate(in baseInput, default, default, MakeMovingPlan(1_000L, 1.0f)).Reason);
        var devInput = baseInput with { SampledAtMs = 1_050L, NowSec = 1.2f, SelfPositionXZ = new Vector2(0f, 3.0f) };
        var dTakeover = guardTakeover.Evaluate(in devInput, default, default);
        Assert.Equal(RealtimeGuardReason.TrackingDeviationFallback, dTakeover.Reason);
        Assert.True(dTakeover.GuardFallbackActive);

        var guardAssist = new SyncRealtimeGuard();
        var assistAbsorb = baseInput with { AssistOnlyMode = true };
        Assert.Equal(
            RealtimeGuardReason.TrackingCommittedPlan,
            guardAssist.Evaluate(in assistAbsorb, default, default, MakeMovingPlan(1_000L, 1.0f)).Reason);
        var assistDev = devInput with { AssistOnlyMode = true };
        var dAssistDev = guardAssist.Evaluate(in assistDev, default, default);
        Assert.Equal(RealtimeGuardReason.IdleSafe, dAssistDev.Reason);
        Assert.False(dAssistDev.GuardFallbackActive);
        Assert.True(dAssistDev.RequestReplan);
        Assert.False(guardAssist.TryGetActivePlan(out _));

        // 2. 晚提交拼接失配：安全站位下纯辅助模式不报 LateCommitMismatch，但请求重规划。
        var guardLate = new SyncRealtimeGuard();
        var lateInput = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 1_025L,
            NowSec = 1.025f,
            SelfPositionXZ = new Vector2(0f, 2.5f),
            MoveSpeedYalmsPerSec = 6.0f,
            LatencyBudget = budget,
            WalkableDomain = domain,
            Goal = GoalSpec.None(),
            SkipReflexSolve = true,
            AssistOnlyMode = true
        };
        var dLate = guardLate.Evaluate(in lateInput, default, default, MakeMovingPlan(1_000L, 1.012f));
        Assert.Equal(RealtimeGuardReason.IdleSafe, dLate.Reason);
        Assert.False(dLate.GuardFallbackActive);
        Assert.True(dLate.RequestReplan);
    }

    [Fact]
    public void SyncRealtimeGuard_AssistOnlyModePreservesImminentHazardReflexAlert()
    {
        var budget = new LatencyBudgetModel(60f, hasRttSample: true);
        var domain = WalkableDomain.FromArena(StandardArena);
        var hazard = HazardPrimitive.CreateCircle(new Vector2(0f, 3.0f), 4.0f, startSec: 1.0f, endSec: 3.0f, id: 99u, dangerWeight: 5f);

        var guard = new SyncRealtimeGuard();
        var absorbInput = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 1_010L,
            NowSec = 1.01f,
            SelfPositionXZ = new Vector2(0.05f, 0f),
            MoveSpeedYalmsPerSec = 6.0f,
            LatencyBudget = budget,
            WalkableDomain = domain,
            Goal = GoalSpec.None(),
            SkipReflexSolve = true,
            AssistOnlyMode = true
        };
        guard.Evaluate(in absorbInput, default, default, MakeMovingPlan(1_000L, 1.0f));

        // 玩家偏离轨迹且确实站在活跃危险圈内：仍必须保留 ImminentHazardReflexFallback 告警。
        var unsafeDevInput = absorbInput with { SampledAtMs = 1_050L, NowSec = 1.2f, SelfPositionXZ = new Vector2(0f, 3.0f) };
        var dUnsafe = guard.Evaluate(in unsafeDevInput, [hazard], default);
        Assert.Equal(RealtimeGuardReason.ImminentHazardReflexFallback, dUnsafe.Reason);
        Assert.True(dUnsafe.GuardFallbackActive);
    }

    // =========================================================================
    // Pattern E: Headmarker preserves packet source actor & resolves targetId
    // =========================================================================

    [Fact]
    public void EncounterWorldTracker_HeadmarkerPreservesSourceActorAndFallsBackOnZeroTargetId()
    {
        const ulong bossId = 90_000UL;
        const ulong selfId = 10_000UL;
        const ulong allyId = 10_001UL;

        var party = new[]
        {
            new PartyMemberSnapshot(1, selfId, JobId.Bard, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.RangedDps,
                PositionYalms = Vector3.Zero
            },
            new PartyMemberSnapshot(2, allyId, JobId.Paladin, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(5f, 0f, 0f)
            }
        };
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000L, 1243u, 1UL),
            Player = new PlayerSnapshot(selfId, JobId.Bard, 100, Vector3.Zero, 0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false)
            {
                Role = JobRole.RangedDps
            },
            Party = party,
            Entities = new EntitySnapshot[]
            {
                new EntitySnapshot(bossId, 1001u, CombatEntityCategory.Hostile, new Vector3(0f, 0f, -10f), 4f, 0f,
                    false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
                {
                    IsBoss = true
                }
            },
            Events = new CombatEventBatch(
                980L,
                1_000L,
                new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    // 1. Boss 发出的 Cat 34 (p2 = allyId)：保留 actor = boss，targetEntityId = allyId。
                    new CombatEvent(CombatEventKind.Headmarker, bossId, 559u, 1_000L, 1, 1UL, TargetObjectId: allyId),
                    // 2. TargetObjectId 为显式 0UL：必须回退到 ev.ActorObjectId (selfId)，不能传出 0UL。
                    new CombatEvent(CombatEventKind.Headmarker, selfId, 560u, 1_000L, 1, 2UL, TargetObjectId: 0UL),
                    // 3. ActorObjectId 为 0UL：actor 与 targetEntityId 均解析为 TargetObjectId (allyId)。
                    new CombatEvent(CombatEventKind.Headmarker, 0UL, 561u, 1_000L, 1, 3UL, TargetObjectId: allyId)
                })
        };

        var module = new IconRecordingModule();
        var tracker = new EncounterWorldTracker();
        tracker.ProcessFrame(in frame, module, primaryBossDataId: 1001u);

        Assert.Equal(3, module.Recorder.Events.Count);
        Assert.Equal((bossId, -1, 559u, allyId), module.Recorder.Events[0]);
        Assert.Equal((selfId, 0, 560u, selfId), module.Recorder.Events[1]);
        Assert.Equal((allyId, 1, 561u, allyId), module.Recorder.Events[2]);
    }

    // =========================================================================
    // Pattern D: Voidzone high default weight + imminent eviction priority
    // =========================================================================

    [Fact]
    public void VoidzoneDefaultsToHighDangerWeight()
    {
        var module = new TestModule();
        var voidzone = new Voidzone(module, radiusYalms: 4f, dropActionId: 777u);
        var wrapped = new VoidzoneComponent(module, radiusYalms: 4f, dropActionId: 778u);
        Assert.True(voidzone.DangerWeight >= 4.5f, $"Expected Voidzone default DangerWeight >= 4.5f, got {voidzone.DangerWeight}");

        var self = new EncounterActor { EntityId = 100UL, PositionYalms = Vector3.Zero, PartySlot = 0 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(0f, 0f, -10f), IsHostile = true, PartySlot = -1 };
        wrapped.OnEventCast(in boss, new ActorCastInfo { ActionId = 778u, HasLocation = true, LocationXZ = new Vector2(5f, 5f) }, 10.0f);

        var sink = new RecordingSink();
        wrapped.Emit(BuildWorld(module, 10.1f, self, [self], [self, boss], boss), sink);
        var hz = Assert.Single(sink.Hazards);
        Assert.True(hz.DangerWeight >= 4.5f, $"Expected VoidzoneComponent default DangerWeight >= 4.5f, got {hz.DangerWeight}");
    }

    [Fact]
    public void HybridAvoidanceSolver_EvictionKeepsActiveLowWeightVoidzoneOverFarFutureHigherWeightHazards()
    {
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(StandardArena);
        var hazards = new HazardPrimitive[SolverWorkspace.MaxHazards + 1];

        // 64 个远期（nowSec + 8s）、权重更高（4.0f）的合成圆放在远离玩家的角落。
        for (var i = 0; i < SolverWorkspace.MaxHazards; i++)
        {
            var angle = i * (MechanicsMath.TwoPi / SolverWorkspace.MaxHazards);
            var farPos = new Vector2(MathF.Cos(angle) * 20f, MathF.Sin(angle) * 20f);
            hazards[i] = HazardPrimitive.CreateCircle(farPos, 1.5f, startSec: 18.0f, endSec: 22.0f, id: (uint)(1000 + i), dangerWeight: 4.0f);
        }

        // 第 65 个危险是玩家脚下已激活的持续毒池（权重仅 1.5f，但 StartSec <= nowSec）：不得被淘汰！
        hazards[SolverWorkspace.MaxHazards] = HazardPrimitive.CreateCircle(
            Vector2.Zero, 3.0f, startSec: 9.0f, endSec: 30.0f, id: 42u, dangerWeight: 1.5f);

        var player = SolverPlayerState.Standing(Vector2.Zero);
        var cfg = SolverConfig.Default;
        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 10.0f, in cfg);

        Assert.True(res.NeedsMove);
        Assert.True(res.TargetPoint.Length() >= 2.9f, $"Expected solver to move out of active voidzone, got target {res.TargetPoint}");
    }

    // =========================================================================
    // Pattern C: Opt-in untether grace window on TetherComponent & Chains
    // =========================================================================

    [Fact]
    public void TetherComponent_DefaultClearsImmediatelyAndOptInGraceLingersAoeWithoutExtendingPastDuration()
    {
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 10f), Role = JobRole.RangedDps, PartySlot = 0 };
        var ally = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(10f, 0f, 0f), Role = JobRole.Healer, PartySlot = 1 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = Vector3.Zero, IsHostile = true, PartySlot = -1 };

        // 1. 默认 untetherGraceSec=0f：断线立即清除（兼容既有契约）。
        var modDefault = new TestModule();
        var tetherImmediate = new TetherComponent(
            modDefault,
            tetherId: 163u,
            TetherMechanicKind.StretchTether,
            distanceYalms: 15f,
            durationSec: 5f,
            actionId: 41005u,
            aoeShape: HazardShape.Rect,
            aoeParam1: 40f,
            aoeParam2: 2f);
        tetherImmediate.OnTethered(in boss, new ActorTetherEvent { TetherId = 163u, TargetEntityId = ally.EntityId }, nowSec: 10.0f);
        Assert.Equal(1, tetherImmediate.TetherCount);
        tetherImmediate.OnUntethered(in boss, new ActorTetherEvent { TetherId = 163u, TargetEntityId = ally.EntityId }, nowSec: 14.0f);
        Assert.Equal(0, tetherImmediate.TetherCount);

        // 2. 开启 untetherGraceSec=0.5f：断线后 0.2s 仍立即发射活跃射线危险，重复断线不无限续期，超时后清除。
        var modGrace = new TestModule();
        var tetherGrace = new TetherComponent(
            modGrace,
            tetherId: 163u,
            TetherMechanicKind.StretchTether,
            distanceYalms: 15f,
            durationSec: 5f,
            actionId: 41005u,
            aoeShape: HazardShape.Rect,
            aoeParam1: 40f,
            aoeParam2: 2f,
            untetherGraceSec: 0.5f);
        tetherGrace.OnTethered(in boss, new ActorTetherEvent { TetherId = 163u, TargetEntityId = ally.EntityId }, nowSec: 10.0f);
        tetherGrace.OnUntethered(in boss, new ActorTetherEvent { TetherId = 163u, TargetEntityId = ally.EntityId }, nowSec: 14.0f);
        Assert.Equal(1, tetherGrace.TetherCount);

        // 第二次断线不应将 EndSec 延后超过 14.5f。
        tetherGrace.OnUntethered(in boss, new ActorTetherEvent { TetherId = 163u, TargetEntityId = ally.EntityId }, nowSec: 14.3f);

        var sinkActive = new RecordingSink();
        tetherGrace.Emit(BuildWorld(modGrace, 14.2f, self, [self, ally], [self, ally, boss], boss), sinkActive);
        var ray = Assert.Single(sinkActive.Hazards);
        Assert.Equal(HazardShape.Rect, ray.Shape);
        Assert.Equal(14.2f, ray.StartSec, precision: 3);
        Assert.Equal(14.5f, ray.EndSec, precision: 3);

        var wExpired = BuildWorld(modGrace, 14.6f, self, [self, ally], [self, ally, boss], boss);
        tetherGrace.Update(in wExpired);
        Assert.Equal(0, tetherGrace.TetherCount);
    }

    [Fact]
    public void Chains_OptInUntetherGraceLingersUntilGraceEndAndCapsAtOriginalDuration()
    {
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = Vector3.Zero, PartySlot = 0 };
        var partner = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(4f, 0f, 0f), PartySlot = 1 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(0f, 0f, -10f), IsHostile = true, PartySlot = -1 };
        var module = new TestModule();

        var chains = new Chains(module, tetherId: 9u, breakDistanceYalms: 15f, durationSec: 5f, untetherGraceSec: 0.5f);
        chains.OnTethered(in self, new ActorTetherEvent { TetherId = 9u, TargetEntityId = partner.EntityId }, nowSec: 10.0f);
        // 在接近原始到期（15.0f）时断线，EndSec 应被钳制在 15.0f 而不是 15.3f。
        chains.OnUntethered(in self, new ActorTetherEvent { TetherId = 9u, TargetEntityId = partner.EntityId }, nowSec: 14.8f);

        var sinkActive = new RecordingSink();
        chains.Emit(BuildWorld(module, 14.9f, self, [self, partner], [self, partner, boss], boss), sinkActive);
        var band = Assert.Single(sinkActive.CoupledBands);
        Assert.Equal(15.0f, band.EndSec, precision: 3);

        var wExpired = BuildWorld(module, 15.05f, self, [self, partner], [self, partner, boss], boss);
        chains.Update(in wExpired);
        var sinkExpired = new RecordingSink();
        chains.Emit(in wExpired, sinkExpired);
        Assert.Empty(sinkExpired.CoupledBands);
    }
}
