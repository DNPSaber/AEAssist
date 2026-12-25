using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 移动分摊入区拉深/驻留迟滞、直线分摊走廊几何与炮台模式无死线/早期死刑分散行为测试。
/// </summary>
public sealed class StackCorridorAndTurretCastStabilityTests
{
    private static readonly ArenaBounds StandardArena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 15f, 15f);

    [Fact]
    public void StackDisk_EntersDeepInsideCoreAndHoldsWithoutRimChasing()
    {
        var domain = WalkableDomain.FromArena(StandardArena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.CasterTurret;

        var allyPos = new Vector2(106f, 100f);
        var stackGoal = GoalSpec.CreateStackDisk(allyPos, stayRadiusYalms: 3.0f, soakWeight: 8.0f, targetEntityId: 42UL) with
        {
            DeadlineSec = 15.0f
        };
        var hard = HardConstraintBuffer.FromGoal(in stackGoal, HardConstraintPriority.Critical, id: 1u);
        var combat = CombatValueField.CreateRanged(new Vector2(100f, 100f), maxRangeYalms: 25f);

        // 1. 玩家在分摊圈外（距队友 8y）：入区拉深至内核心半径以内，避免停在 0.9R (2.7y) 边缘。
        var outsidePlayer = SolverPlayerState.Standing(new Vector2(98f, 100f), 6.0f);
        var enterRes = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in hard, in combat, in outsidePlayer, nowSec: 10.0f, in cfg);

        Assert.True(enterRes.PlanNeedsMove);
        Assert.True(stackGoal.IsSatisfiedAt(enterRes.TargetPoint));
        var distToCenter = Vector2.Distance(enterRes.TargetPoint, allyPos);
        Assert.True(distToCenter <= stackGoal.EntryRadiusYalms + 0.15f,
            $"Expected stack entry target inside EntryRadius ({stackGoal.EntryRadiusYalms:F2}y), got {distToCenter:F2}y at {enterRes.TargetPoint}.");

        // 2. 玩家已进入分摊圈内（距圆心 1.2y）后队友小幅移动 0.9y（此时仍距圆心 2.1y <= stayRadius 3.0y）：原地 L0Stay 绝不追跑断条。
        var shiftedAlly = new Vector2(106.9f, 100f);
        var shiftedGoal = GoalSpec.CreateStackDisk(shiftedAlly, stayRadiusYalms: 3.0f, soakWeight: 8.0f, targetEntityId: 42UL) with
        {
            DeadlineSec = 14.0f
        };
        var shiftedHard = HardConstraintBuffer.FromGoal(in shiftedGoal, HardConstraintPriority.Critical, id: 1u);
        var castingInside = new SolverPlayerState
        {
            Position = new Vector2(104.8f, 100f),
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.4f,
            CurrentCastTotalSec = 2.0f,
            EffectiveGcdSec = 2.4f
        };
        var stayRes = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in shiftedHard, in combat, in castingInside, nowSec: 11.0f, in cfg);

        Assert.Equal(SolveTier.L0Stay, stayRes.Tier);
        Assert.False(stayRes.PlanNeedsMove);
        Assert.False(stayRes.NeedsMove);
        Assert.False(stayRes.MustInterruptCast);
    }

    [Fact]
    public void LineStackCorridor_AcceptsPointsAlongBeamWithoutChasingAndProjectsOrthogonally()
    {
        var domain = WalkableDomain.FromArena(StandardArena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.CasterTurret;

        // 复现 T1200 586.122s 场景：Boss(100,100) 向被点名队友(100,112) 释放 8y 宽直线分摊，玩家在 (101.14, 109.59) 正在读星灵耀。
        var corridorGoal = GoalSpec.CreateLineStackCorridor(
            originXZ: new Vector2(100f, 100f),
            targetXZ: new Vector2(100f, 112f),
            halfWidthYalms: 3.5f,
            lengthYalms: 25f,
            minAlongYalms: 2.0f,
            soakWeight: 8.0f,
            targetEntityId: 1073749626UL) with
        {
            DeadlineSec = 586.4f
        };
        var hard = HardConstraintBuffer.FromGoal(in corridorGoal, HardConstraintPriority.Critical, id: 1u);
        var combat = CombatValueField.CreateRanged(new Vector2(100f, 100f), maxRangeYalms: 25f);

        // 1. 玩家沿射线位于队友前方 2.4y、横向距中轴 1.14y（仍在 3.5y 半宽内）：严格原地 L0Stay，严禁断条！
        var castingInBeam = new SolverPlayerState
        {
            Position = new Vector2(101.14f, 109.59f),
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 0.75f,
            CurrentCastTotalSec = 2.0f,
            EffectiveGcdSec = 2.4f
        };
        var stayRes = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in hard, in combat, in castingInBeam, nowSec: 586.12f, in cfg);

        Assert.True(corridorGoal.IsSatisfiedAt(castingInBeam.Position));
        Assert.Equal(SolveTier.L0Stay, stayRes.Tier);
        Assert.False(stayRes.PlanNeedsMove);
        Assert.False(stayRes.MustInterruptCast);

        // 2. 玩家位于走廊外侧 (106.5, 108.0)：垂直投影进中轴核心带（|X-100| <= EntryRadius），无需沿轴跑向 (100,112) 队友脚下。
        var outsidePlayer = SolverPlayerState.Standing(new Vector2(106.5f, 108.0f), 6.0f);
        var enterRes = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in hard, in combat, in outsidePlayer, nowSec: 582.0f, in cfg);

        Assert.True(enterRes.PlanNeedsMove);
        Assert.True(corridorGoal.IsSatisfiedAt(enterRes.TargetPoint));
        Assert.True(MathF.Abs(enterRes.TargetPoint.X - 100f) <= corridorGoal.EntryRadiusYalms + 0.15f,
            $"Expected lateral pull inside EntryRadius ({corridorGoal.EntryRadiusYalms:F2}y), got X={enterRes.TargetPoint.X:F2}.");
        Assert.InRange(enterRes.TargetPoint.Y, 106.0f, 110.5f);
    }

    [Fact]
    public void LineStackComponent_EmitsLineStackGoalHintWithBeamGeometry()
    {
        var module = new DummyLineStackModule();
        var comp = module.FindComponent<LineStackComponent>()!;
        var sink = new RecordingMechanicSink();
        var boss = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(100f, 0f, 100f), IsTargetable = true };
        var ally = new EncounterActor { EntityId = 2UL, PositionYalms = new Vector3(100f, 0f, 110f), Category = CombatEntityCategory.PartyMember, IsTargetable = true };
        var player = new EncounterActor { EntityId = 3UL, PositionYalms = new Vector3(105f, 0f, 105f), Category = CombatEntityCategory.PartyMember, IsTargetable = true };

        comp.OnEventIcon(in ally, iconId: 999u, targetEntityId: ally.EntityId, nowSec: 10.0f);
        var world = new EncounterWorldView
        {
            NowSec = 10.5f,
            Player = player,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [ally, player],
            Actors = [boss, ally, player]
        };
        comp.Emit(in world, sink);

        var goal = Assert.Single(sink.Goals);
        Assert.Equal(GoalHintKind.LineStack, goal.Kind);
        Assert.Equal(boss.PosXZ, goal.OriginXZ);
        Assert.Equal(ally.PosXZ, goal.TargetXZ);
        Assert.Equal(3.5f, goal.RadiusYalms);
        Assert.Equal(40f, goal.LengthYalms);
        Assert.Equal(ally.EntityId, goal.TargetEntityId);
        Assert.True(goal.IsMandatory);
    }

    [Fact]
    public void TurretMode_InfiniteDeadlineSoftMove_NeverReportsZeroTimeUntilMandatoryMove()
    {
        var domain = WalkableDomain.FromArena(StandardArena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.CasterTurret;

        // 玩家在黑魔纹圆盘 (102, 110.8, r=2.85) 外 3.5y 且 6s 视野内无危险（复现 509.25s 回魔纹无死线场景）。
        var zones = SpatialValueZoneSet.Empty;
        var selfAnchor = SpatialValueZone.CreateCircle(
            JobZoneTags.SelfCastSpeedAura,
            new Vector2(102f, 110.8f),
            2.85f,
            40f,
            ZonePriorityLayer.SelfAnchor,
            ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.SuppressExtraClearance,
            edgeSoftWeightScale: 0.25f,
            boundarySampleCount: 12);
        zones.TryAdd(in selfAnchor);
        var combat = CombatValueField.CreateRanged(new Vector2(100f, 100f), maxRangeYalms: 25f) with
        {
            ValueZones = zones
        };
        var player = new SolverPlayerState
        {
            Position = new Vector2(100.2f, 104.5f),
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = false,
            EffectiveGcdSec = 2.4f,
            ValueZones = zones
        };

        var res = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in combat, in player, nowSec: 509.3f, in cfg);

        Assert.True(res.PlanNeedsMove);
        Assert.False(res.MustInterruptCast);
        Assert.False(res.WantSprint);
        Assert.True(float.IsPositiveInfinity(res.TimeUntilMandatoryMoveSec),
            $"Expected +Infinity TimeUntilMandatoryMoveSec on no-deadline Ley Lines return, got {res.TimeUntilMandatoryMoveSec}.");
    }

    [Fact]
    public void TurretMode_EarlyTankbusterAndSpread_FinishesActiveCastAndStepsOutOnSlidecastOrIdle()
    {
        var domain = WalkableDomain.FromArena(StandardArena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.CasterTurret;

        // 5.0s 确定性小范围死刑/分散（StartSec = now + 4.65s, EndSec = now + 5.0s, r = 5y）覆盖玩家。
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(100f, 96f), 5.0f, startSec: 14.65f, endSec: 15.0f, HazardCertainty.DeterministicStatic, id: 218u)
        ];
        var combat = CombatValueField.CreateRanged(new Vector2(100f, 100f), maxRangeYalms: 25f);

        // 1. 非读条状态：首帧即允许顺畅离开（提前 ~4.5s 远离，绝不死等到最后一秒）。
        var idlePlayer = SolverPlayerState.Standing(new Vector2(100f, 99.3f), 6.0f);
        var idleRes = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in combat, in idlePlayer, nowSec: 10.0f, in cfg);
        Assert.True(idleRes.PlanNeedsMove);
        Assert.True(idleRes.MovePermittedNow);
        Assert.True(idleRes.NeedsMove);
        Assert.False(idleRes.MustInterruptCast);

        // 2. 正在读条中（未进滑步窗）：不打断当前读条。
        var castingPlayer = new SolverPlayerState
        {
            Position = new Vector2(100f, 99.3f),
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.4f,
            CurrentCastTotalSec = 1.92f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.4f
        };
        var castRes = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in combat, in castingPlayer, nowSec: 10.0f, in cfg);
        Assert.True(castRes.PlanNeedsMove);
        Assert.False(castRes.MovePermittedNow);
        Assert.False(castRes.MustInterruptCast);

        // 3. 进入滑步末窗：立刻开始顺滑步出危险区（仍提前 ~3.5s）。
        var slidePlayer = castingPlayer with { RemainingCastSec = 0.40f, SlidecastWindowActive = true };
        var slideRes = solver.Solve(ws, in domain, hazards, HardConstraintBuffer.Empty, in combat, in slidePlayer, nowSec: 11.0f, in cfg);
        Assert.True(slideRes.PlanNeedsMove);
        Assert.True(slideRes.MovePermittedNow);
        Assert.True(slideRes.NeedsMove);
        Assert.False(slideRes.MustInterruptCast);
    }

    [Fact]
    public void StackWalkIn_CompletesPullInPastOuterRimOnReplanAndHonorsStayHysteresisOnceParked()
    {
        var domain = WalkableDomain.FromArena(StandardArena);
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.CasterTurret;
        var combat = CombatValueField.CreateRanged(new Vector2(100f, 100f), maxRangeYalms: 25f);

        // --- A. 圆形分摊（stay = 3.0y, entry = 1.2y）：跨过 2.95y 重解时不得在 98% 外边缘提前停步 ---
        var diskSolver = new HybridAvoidanceSolver();
        var stackCenter = new Vector2(100f, 100f);
        var diskGoal = GoalSpec.CreateStackDisk(stackCenter, stayRadiusYalms: 3.0f, entryRadiusYalms: 1.2f);
        var diskHc = HardConstraintBuffer.Empty;
        diskHc.TryAddGoal(in diskGoal, HardConstraintPriority.High, id: 10u);

        // 第 1 步：玩家从 6.0y 外出发，求解器拉入内核心区（<= 1.2y）。
        var p0 = SolverPlayerState.Standing(new Vector2(106.0f, 100f), 6.0f);
        var r0 = diskSolver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in diskHc, in combat, in p0, nowSec: 10.0f, in cfg);
        Assert.True(r0.PlanNeedsMove);
        Assert.True(Vector2.Distance(r0.TargetPoint, stackCenter) <= 1.35f,
            $"Step 0 should pull into EntryRadius, got dist={Vector2.Distance(r0.TargetPoint, stackCenter):F2}y");

        // 第 2 步：玩家走到 d = 2.95y（刚跨过 3.02y 驻留外边界），未读条时重解必须继续拉深至 EntryRadius。
        var p1 = SolverPlayerState.Standing(new Vector2(102.95f, 100f), 6.0f);
        var r1 = diskSolver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in diskHc, in combat, in p1, nowSec: 10.5f, in cfg);
        Assert.True(r1.PlanNeedsMove, "Walking player crossing d=2.95y must continue pulling into EntryRadius rather than aborting at outer rim.");
        Assert.True(r1.MovePermittedNow);
        Assert.True(Vector2.Distance(r1.TargetPoint, stackCenter) <= 1.35f,
            $"Step 1 replan at d=2.95y should stay aimed inside EntryRadius, got dist={Vector2.Distance(r1.TargetPoint, stackCenter):F2}y");

        // 第 2b 步：若玩家在 d = 2.95y 已开始读条（非滑步窗），则立即站桩 L0Stay，绝不打断读条。
        var p1Casting = p1 with { IsCasting = true, RemainingCastSec = 1.4f, CurrentCastTotalSec = 1.92f, SlidecastWindowActive = false };
        var r1Cast = diskSolver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in diskHc, in combat, in p1Casting, nowSec: 10.55f, in cfg);
        Assert.Equal(SolveTier.L0Stay, r1Cast.Tier);
        Assert.False(r1Cast.PlanNeedsMove);
        Assert.False(r1Cast.MustInterruptCast);

        // 第 3 步：玩家走入内核心 d = 1.0y 后站稳 L0Stay，清空走入承诺；随后分摊队友小幅漂移使玩家处于 d = 2.5y（<= 3.02y）时仍保持 L0Stay。
        var pParked = SolverPlayerState.Standing(new Vector2(101.0f, 100f), 6.0f);
        var rParked = diskSolver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in diskHc, in combat, in pParked, nowSec: 10.9f, in cfg);
        Assert.Equal(SolveTier.L0Stay, rParked.Tier);
        Assert.False(rParked.PlanNeedsMove);

        var driftedDisk = GoalSpec.CreateStackDisk(new Vector2(98.5f, 100f), stayRadiusYalms: 3.0f, entryRadiusYalms: 1.2f);
        var driftedHc = HardConstraintBuffer.Empty;
        driftedHc.TryAddGoal(in driftedDisk, HardConstraintPriority.High, id: 10u);
        var rDrifted = diskSolver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in driftedHc, in combat, in pParked, nowSec: 11.2f, in cfg);
        Assert.Equal(SolveTier.L0Stay, rDrifted.Tier);
        Assert.False(rDrifted.PlanNeedsMove);

        // --- B. 直线分摊走廊（halfW = 3.5y, entryW = 1.4y）：跨过 lateral = 3.45y 重解同样继续拉向中轴 ---
        var corrSolver = new HybridAvoidanceSolver();
        var corrGoal = GoalSpec.CreateLineStackCorridor(
            originXZ: new Vector2(100f, 100f),
            targetXZ: new Vector2(100f, 108f),
            halfWidthYalms: 3.5f,
            lengthYalms: 25f,
            minAlongYalms: 2.0f,
            entryHalfWidthYalms: 1.4f);
        var corrHc = HardConstraintBuffer.Empty;
        corrHc.TryAddGoal(in corrGoal, HardConstraintPriority.High, id: 11u);

        var c0 = SolverPlayerState.Standing(new Vector2(105.5f, 108f), 6.0f);
        var cr0 = corrSolver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in corrHc, in combat, in c0, nowSec: 20.0f, in cfg);
        Assert.True(cr0.PlanNeedsMove);
        Assert.True(MathF.Abs(cr0.TargetPoint.X - 100f) <= 1.55f);

        var c1 = SolverPlayerState.Standing(new Vector2(103.45f, 108f), 6.0f);
        var cr1 = corrSolver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in corrHc, in combat, in c1, nowSec: 20.4f, in cfg);
        Assert.True(cr1.PlanNeedsMove, "Walking player crossing corridor lateral=3.45y must finish pulling into entry half-width.");
        Assert.True(MathF.Abs(cr1.TargetPoint.X - 100f) <= 1.55f,
            $"Corridor replan at lateral=3.45y should aim inside entry half-width, got |lat|={MathF.Abs(cr1.TargetPoint.X - 100f):F2}y");
    }

    [Fact]
    public void TacticalInputSlot_PreemptionEdgeHash_SensitiveToSoakCorridorFacingAndLength()
    {
        var slot = new TacticalInputSlot();
        slot.Clear();
        slot.Goal = GoalSpec.CreateSoakCorridor(
            originXZ: new Vector2(100f, 100f),
            facingRadians: 0f,
            minAlongYalms: 2.0f,
            maxAlongYalms: 25.0f,
            halfWidthYalms: 3.5f);
        var hBase = slot.ComputePreemptionEdgeHash();

        slot.Goal = GoalSpec.CreateSoakCorridor(
            originXZ: new Vector2(100f, 100f),
            facingRadians: 0.6f,
            minAlongYalms: 2.0f,
            maxAlongYalms: 25.0f,
            halfWidthYalms: 3.5f);
        var hRotated = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(hBase, hRotated);

        slot.Goal = GoalSpec.CreateSoakCorridor(
            originXZ: new Vector2(100f, 100f),
            facingRadians: 0f,
            minAlongYalms: 2.0f,
            maxAlongYalms: 35.0f,
            halfWidthYalms: 3.5f);
        var hLonger = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(hBase, hLonger);

        // HardConstraints 路径同样敏感。
        slot.Clear();
        var hc1 = HardConstraintBuffer.Empty;
        hc1.TryAddGoal(GoalSpec.CreateSoakCorridor(new Vector2(100f, 100f), 0f, 2f, 25f, 3.5f), HardConstraintPriority.High, 1u);
        slot.HardConstraints = hc1;
        var hcHash1 = slot.ComputePreemptionEdgeHash();

        var hc2 = HardConstraintBuffer.Empty;
        hc2.TryAddGoal(GoalSpec.CreateSoakCorridor(new Vector2(100f, 100f), 0.7f, 2f, 25f, 3.5f), HardConstraintPriority.High, 1u);
        slot.HardConstraints = hc2;
        var hcHash2 = slot.ComputePreemptionEdgeHash();
        Assert.NotEqual(hcHash1, hcHash2);
    }

    private sealed class DummyLineStackModule : EncounterModule
    {
        public DummyLineStackModule() : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f))
        {
            ActivatePersistentComponent(new LineStackComponent(this, iconId: 999u, resolveActionId: 1000u, lengthYalms: 40f, halfWidthYalms: 3.5f, durationSec: 5.5f));
        }

        protected override void OnInitializeComponents() { }
    }
}
