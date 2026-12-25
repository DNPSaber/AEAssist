using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>Phase 1 四项零分配机制契约（禁止目标、多阶段完结、强制交互/特殊技、任意禁止朝向弧）行为测试。</summary>
public sealed class Phase1ContractsTests
{
    private sealed class CompletableBossModule : EncounterModule
    {
        public bool CompleteNow { get; set; }
        public int ResetCount { get; private set; }

        public CompletableBossModule(ArenaBoundsSpec bounds) : base(bounds) { }

        public override bool IsEncounterComplete(in EncounterWorldView world) => CompleteNow;

        public override void ResetRun()
        {
            ResetCount++;
            base.ResetRun();
        }
    }

    private sealed class TwoStageMultiBossScript : MultiBossEncounterScript
    {
        public CompletableBossModule StageA { get; }
        public CompletableBossModule StageB { get; }

        public override string DutyKey => "test_phase1_multiboss";
        public override uint TerritoryId => 9999u;

        public TwoStageMultiBossScript()
        {
            StageA = new CompletableBossModule(ArenaBoundsSpec.Circle(new Vector2(-20f, 0f), 10f));
            StageB = new CompletableBossModule(ArenaBoundsSpec.Circle(new Vector2(20f, 0f), 10f));
            RegisterBoss(StageA, 1001u);
            RegisterBoss(StageB, 1002u);
        }
    }

    [Fact]
    public void InvincibleStatusComponent_EmitsForbiddenOnlyForMatchingNonZeroTargets()
    {
        var module = new TestEncounterModule();
        var comp = new InvincibleStatusComponent(module, statusId: 325u, reasonCode: "invincible_status");
        var sink = new RecordingMechanicSink();

        Span<EncounterStatus> statuses =
        [
            new EncounterStatus { StatusId = 325u, TargetEntityId = 0x101UL },
            new EncounterStatus { StatusId = 999u, TargetEntityId = 0x102UL },
            new EncounterStatus { StatusId = 325u, TargetEntityId = 0UL },
            new EncounterStatus { StatusId = 325u, TargetEntityId = 0x103UL },
        ];
        var world = new EncounterWorldView
        {
            NowSec = 5f,
            RunState = module.RunState,
            Statuses = statuses,
        };

        comp.Emit(in world, sink);

        Assert.Equal(2, sink.PriorityTargets.Count);
        Assert.Equal(0x101UL, sink.PriorityTargets[0].EntityId);
        Assert.Equal(PriorityTargetKind.Forbidden, sink.PriorityTargets[0].Kind);
        Assert.Equal(100, sink.PriorityTargets[0].Priority);
        Assert.Equal("invincible_status", sink.PriorityTargets[0].ReasonCode);

        Assert.Equal(0x103UL, sink.PriorityTargets[1].EntityId);
        Assert.Equal(PriorityTargetKind.Forbidden, sink.PriorityTargets[1].Kind);
    }

    [Fact]
    public void MultiBossEncounterScript_DeactivatesCompletedStage_IgnoresBounds_AndReactivatesOnRespawn()
    {
        var script = new TwoStageMultiBossScript();
        var playerInStageA = new EncounterActor
        {
            EntityId = 1UL,
            PositionYalms = new Vector3(-20f, 0f, 0f),
        };

        // 玩家进入 StageA 场地边界激活 StageA。
        var worldInA = new EncounterWorldView { NowSec = 1f, Player = playerInStageA };
        script.Update(in worldInA);
        Assert.Equal(0, script.ActiveBossIndex);
        Assert.Same(script.StageA, script.ActiveBossModule);

        // 标记 StageA 完结后 Update 应置位完成掩码、重置并失活。
        var resetsBefore = script.StageA.ResetCount;
        script.StageA.CompleteNow = true;
        script.Update(in worldInA);
        Assert.Equal(-1, script.ActiveBossIndex);
        Assert.Null(script.ActiveBossModule);
        Assert.Equal(resetsBefore + 1, script.StageA.ResetCount);

        // 仍停留在 StageA 边界内，不可因边界重入而重新激活已完成阶段。
        script.StageA.CompleteNow = false;
        script.Update(in worldInA);
        Assert.Equal(-1, script.ActiveBossIndex);
        Assert.Null(script.ActiveBossModule);

        // Boss 实体重新存活（团灭重开 / 重复 CE）时应清除完成位并重新激活。
        Span<EncounterActor> respawnedBoss =
        [
            new EncounterActor
            {
                EntityId = 200UL,
                DataId = 1001u,
                IsHostile = true,
                IsDead = false,
                PositionYalms = new Vector3(-20f, 0f, 0f),
            },
        ];
        var worldRespawn = new EncounterWorldView
        {
            NowSec = 10f,
            Player = playerInStageA,
            Actors = respawnedBoss,
        };
        script.Update(in worldRespawn);
        Assert.Equal(0, script.ActiveBossIndex);
        Assert.Same(script.StageA, script.ActiveBossModule);

        // ResetRun 应清空完成位，使边界再次可触发。
        script.StageA.CompleteNow = true;
        script.Update(in worldInA);
        Assert.Equal(-1, script.ActiveBossIndex);

        script.ResetRun();
        script.StageA.CompleteNow = false;
        script.Update(in worldInA);
        Assert.Equal(0, script.ActiveBossIndex);
    }

    private sealed class OverlappingBoundsMultiBossScript : MultiBossEncounterScript
    {
        public CompletableBossModule Stage0 { get; } = new(ArenaBoundsSpec.Circle(Vector2.Zero, 20f));
        public CompletableBossModule Stage1 { get; } = new(ArenaBoundsSpec.Rect(new Vector2(4f, 0f), 27.4f, 19.4f));

        public override string DutyKey => "synth_overlap";
        public override uint TerritoryId => 9998u;

        public OverlappingBoundsMultiBossScript()
        {
            RegisterBoss(Stage0, 0x110u);
            RegisterBoss(Stage1, 0x112u);
        }
    }

    [Fact]
    public void MultiBossEncounterScript_ActiveStageIsNotHijackedByOverlappingBoundsFallback()
    {
        var script = new OverlappingBoundsMultiBossScript();
        var boss0 = new EncounterActor
        {
            EntityId = 100UL,
            DataId = 0x110u,
            IsHostile = true,
            IsDead = false,
            PositionYalms = Vector3.Zero,
        };
        Span<EncounterActor> actorsWithBoss = [boss0];
        var worldWithBoss = new EncounterWorldView
        {
            NowSec = 1f,
            Player = new EncounterActor { EntityId = 1UL, PositionYalms = Vector3.Zero },
            Actors = actorsWithBoss,
        };

        script.SyncActiveBoss(in worldWithBoss);
        Assert.Equal(0, script.ActiveBossIndex);
        Assert.Same(script.Stage0, script.ActiveBossModule);

        // 玩家在 Boss 0 暂时离场时站到重叠的 Stage1 边界内（20.6, 0），不得通过边界回退劫持当前激活阶段。
        var worldBossAway = new EncounterWorldView
        {
            NowSec = 2f,
            Player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(20.6f, 0f, 0f) },
        };
        script.SyncActiveBoss(in worldBossAway);
        Assert.Equal(0, script.ActiveBossIndex);
        Assert.Same(script.Stage0, script.ActiveBossModule);

        // CombatFrame 重载同样不得被重叠边界劫持。
        var frameBossAway = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = 1UL, PositionYalms = new Vector3(20.6f, 0f, 0f), InCombat = true },
        };
        script.SyncActiveBoss(in frameBossAway);
        Assert.Equal(0, script.ActiveBossIndex);
        Assert.Same(script.Stage0, script.ActiveBossModule);

        // 出现 Stage1 的真实存活 Boss DataId 时应正常切换至 Stage1。
        var frameBoss1 = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = 1UL, PositionYalms = new Vector3(20.6f, 0f, 0f), InCombat = true },
            Entities = new EntitySnapshot[]
            {
                new()
                {
                    ObjectId = 200UL,
                    DataId = 0x112u,
                    Category = CombatEntityCategory.Hostile,
                    IsHostile = true,
                    IsDead = false,
                    IsTargetable = true,
                    PositionYalms = new Vector3(4f, 0f, 0f),
                },
            },
        };
        script.SyncActiveBoss(in frameBoss1);
        Assert.Equal(1, script.ActiveBossIndex);
        Assert.Same(script.Stage1, script.ActiveBossModule);
    }

    [Fact]
    public void TacticalPipelineKernel_PlansForceExecuteInteractActorWithoutUnavoidable()
    {
        var input = CreateBaseInput(Vector2.Zero, nowSec: 1.0f);
        input.Affordances[0] = new AffordanceSpec
        {
            Id = 42u,
            TriggerKind = AffordanceTriggerKind.InteractActor,
            StateOp = AffordanceStateOp.None,
            LaunchMode = AffordanceLaunchMode.None,
            FromIslandId = HazardStateCondition.AnyIsland,
            ToIslandId = HazardStateCondition.AnyIsland,
            TriggerXZ = new Vector2(5f, 0f),
            TriggerRadiusYalms = 2.0f,
            TargetEntityId = 0x555UL,
            ActionLockoutSec = 0.2f,
            ValidFromSec = 0f,
            ValidUntilSec = 30f,
            ForceExecute = true,
        };
        input.AffordanceCount = 1;

        var kernel = new TacticalPipelineKernel(new StubComputeClock());
        var output = new CommittedTrajectoryPlan();
        var cancel = default(SolveCancellationToken);
        kernel.Solve(input, output, ref cancel);

        Assert.True(output.IsValid);
        Assert.True(output.HasActiveTransitionAction);
        Assert.Equal(TrajectoryMoveMode.Interact, output.ActiveTransitionSegment.MoveMode);
        Assert.Equal(42u, output.ActiveTransitionSegment.ActionMeta.AffordanceId);

        // 验证未出现循环多跳（同一次 ForceExecute 只规划 1 次）。
        var interactCount = 0;
        for (var i = 0; i < output.SegmentCount; i++)
        {
            if (output.Segments[i].MoveMode == TrajectoryMoveMode.Interact)
                interactCount++;
        }
        Assert.Equal(1, interactCount);
    }

    [Fact]
    public void TacticalPipelineKernel_PlansGroundTargetedForceExecuteDutyAction_PreservesLandingWithoutTeleporting()
    {
        var playerPos = new Vector2(2f, -3f);
        var groundTarget = new Vector2(9f, 4f);
        var input = CreateBaseInput(playerPos, nowSec: 1.0f);
        input.TraversalState = new TraversalStateSnapshot
        {
            DutyAction0 = new DutyActionSlotState
            {
                ActionId = 9001u,
                IsActive = true,
                CurrentCharges = 1,
                MaxCharges = 1,
                IsTargetArea = true,
                RangeYalms = 25f,
            },
        };
        input.Affordances[0] = new AffordanceSpec
        {
            Id = 77u,
            TriggerKind = AffordanceTriggerKind.DutyAction,
            StateOp = AffordanceStateOp.None,
            LaunchMode = AffordanceLaunchMode.None,
            FromIslandId = HazardStateCondition.AnyIsland,
            ToIslandId = HazardStateCondition.AnyIsland,
            DutyActionSlot = 0,
            DutyActionId = 9001u,
            LandingXZ = groundTarget,
            ActionLockoutSec = 0.25f,
            ValidFromSec = 0f,
            ValidUntilSec = 30f,
            ForceExecute = true,
        };
        input.AffordanceCount = 1;

        var kernel = new TacticalPipelineKernel(new StubComputeClock());
        var output = new CommittedTrajectoryPlan();
        var cancel = default(SolveCancellationToken);
        kernel.Solve(input, output, ref cancel);

        Assert.True(output.IsValid);
        Assert.True(output.HasActiveTransitionAction);
        Assert.Equal(TrajectoryMoveMode.DutyAction, output.ActiveTransitionSegment.MoveMode);
        Assert.Equal(groundTarget, output.ActiveTransitionSegment.EndXZ);
        Assert.Equal(playerPos, output.ActiveTransitionSegment.StartXZ);
        // 非跨岛地面技能不得把玩家自身位置瞬间瞬移到落点。
        Assert.Equal(playerPos, output.TargetPointXZ);

        var dutyActionCount = 0;
        for (var i = 0; i < output.SegmentCount; i++)
        {
            if (output.Segments[i].MoveMode == TrajectoryMoveMode.DutyAction)
                dutyActionCount++;
        }
        Assert.Equal(1, dutyActionCount);
    }

    [Fact]
    public void TacticalPipelineKernel_IgnoresExpiredForceExecuteAffordance_AndFingerprintReflectsFlag()
    {
        var input = CreateBaseInput(Vector2.Zero, nowSec: 10.0f);
        input.Affordances[0] = new AffordanceSpec
        {
            Id = 88u,
            TriggerKind = AffordanceTriggerKind.InteractActor,
            StateOp = AffordanceStateOp.None,
            LaunchMode = AffordanceLaunchMode.None,
            FromIslandId = HazardStateCondition.AnyIsland,
            ToIslandId = HazardStateCondition.AnyIsland,
            TriggerXZ = new Vector2(4f, 0f),
            TriggerRadiusYalms = 2f,
            ValidFromSec = 1f,
            ValidUntilSec = 5f,
            ForceExecute = true,
        };
        input.AffordanceCount = 1;

        var hashForced = input.ComputePreemptionEdgeHash();
        input.Affordances[0] = input.Affordances[0] with { ForceExecute = false };
        var hashNotForced = input.ComputePreemptionEdgeHash();
        Assert.NotEqual(hashForced, hashNotForced);

        input.Affordances[0] = input.Affordances[0] with { ForceExecute = true };
        var kernel = new TacticalPipelineKernel(new StubComputeClock());
        var output = new CommittedTrajectoryPlan();
        var cancel = default(SolveCancellationToken);
        kernel.Solve(input, output, ref cancel);

        Assert.True(output.IsValid);
        Assert.False(output.HasActiveTransitionAction);
    }

    private static TacticalInputSlot CreateBaseInput(Vector2 selfPos, float nowSec)
    {
        var input = new TacticalInputSlot();
        input.Clear();
        input.Epoch = 1UL;
        input.NowSec = nowSec;
        input.SolveOriginTimeSec = nowSec;
        input.HasExplicitSolveOrigin = true;
        input.SelfPositionXZ = selfPos;
        input.ExtrapolatedSelfXZ = selfPos;
        input.MoveSpeedYalmsPerSec = 6.0f;
        input.ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f) };
        input.SolverConfig = SolverConfig.Default;
        input.LatencyBudget = LatencyBudgetModel.Default;
        input.Goal = GoalSpec.None();
        return input;
    }
}
