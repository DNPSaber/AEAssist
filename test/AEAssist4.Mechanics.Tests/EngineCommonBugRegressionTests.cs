using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 共享机制引擎与求解器共性缺陷回归测试（覆盖 Phase 1 审计确认的全部纯库修复项）：
/// SYS-1 非圆静态危险内部过期陷阱（含 M4N 79.356s/213.782s 原坐标复现）、
/// P0-3 ECS 退化毒池穿行阻断/超限保留 AddCutout/RequiredPlayerYBelow、
/// P0-4 SplitLeftRight 击退绕毒池候选与 IsSiblingCastHandler 覆盖、
/// P0-6 ForcedMarch 组合域与运动危险 HazardSweep、
/// P0-7 Towers 取消/死亡/销毁清理、咏唱去重与职能限定单人塔集合、
/// P0-8 分摊 ForbiddenStatusId 空队回退、LineStack/WildCharge/Twister 生命周期清理与 BaitAway 断线宽限、
/// P0-9 CombinatorialSlotSolver CommitLocked 不可达塔重绑。
/// </summary>
public sealed class EngineCommonBugRegressionTests
{
    private static EncounterActor MakeActor(
        ulong entityId,
        Vector2 posXZ,
        float posY = 0f,
        uint dataId = 0u,
        bool isPlayer = false,
        bool isHostile = false,
        bool inCombat = true,
        PartyPosition partyPosition = PartyPosition.None) =>
        new()
        {
            EntityId = entityId,
            DataId = dataId,
            PositionYalms = new Vector3(posXZ.X, posY, posXZ.Y),
            IsPlayer = isPlayer,
            IsHostile = isHostile,
            IsDead = false,
            InCombat = inCombat,
            PartyPosition = partyPosition
        };

    [Theory]
    [InlineData(102.003f, 84.909f)]
    [InlineData(100.182f, 84.920f)]
    public void OccupiedStaticRect_M4NStampedingThunder_ExitsEastNeverWalksDeeperIntoExpiringRect(float px, float pz)
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f));
        var bossPos = new Vector2(99.992f, 79.973f);
        var combatValue = CombatValueField.CreateMelee(bossPos, targetHitboxRadiusYalms: 4.9f, targetFacingRad: 0f);
        var config = SolverConfig.Default with
        {
            SafetyMarginYalms = 0.25f,
            ExtraSafetyClearanceYalms = 0f,
            SnapshotCushionSec = 0.45f
        };

        const float nowSec = 79.356f;
        const float speed = 6.0f;
        // 35335 奔雷炮 Rect：origin=(94.987, 79.973), rot=0 (+Z), len=40, halfW=15 => x in [79.987, 109.987], z in [79.973, 119.973]
        var rectHazard = HazardPrimitive.CreateRect(
            origin: new Vector2(94.987f, 79.973f),
            facingRadians: 0f,
            lengthYalms: 40f,
            halfWidthYalms: 15f,
            backLengthYalms: 0f,
            startSec: nowSec,
            endSec: nowSec + 1.40f);
        var player = SolverPlayerState.Standing(new Vector2(px, pz), speed);

        var result = solver.Solve(
            workspace,
            in domain,
            [rectHazard],
            HardConstraintBuffer.Empty,
            in combatValue,
            in player,
            nowSec,
            in config);

        Assert.True(result.PlanNeedsMove);
        Assert.True(
            result.TargetPoint.X > 109.987f,
            $"Player at ({px:F3}, {pz:F3}) must exit East past x=109.987, but solver targeted ({result.TargetPoint.X:F3}, {result.TargetPoint.Y:F3}) tier={result.Tier}.");
        Assert.True(
            rectHazard.SignedDistance(result.TargetPoint) >= 0f,
            $"Target ({result.TargetPoint.X:F3}, {result.TargetPoint.Y:F3}) must lie outside the active Rect hazard.");
    }

    [Fact]
    public void OccupiedStaticConeAndDonut_DoNotPickExpiredInteriorTarget()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f));
        var combatValue = CombatValueField.CreateMelee(new Vector2(100f, 82f), targetHitboxRadiusYalms: 4.5f, targetFacingRad: 0f);
        var config = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 0f };
        const float nowSec = 50f;

        // 1. 宽扇形：玩家在扇形内且剩余时间短，绝不能走向更深处的 Boss 近战环内部点。
        var cone = HazardPrimitive.CreateCone(
            origin: new Vector2(100f, 80f),
            facingRadians: 0f,
            radiusYalms: 30f,
            halfAngleRadians: MathF.PI * 0.45f,
            startSec: nowSec,
            endSec: nowSec + 1.0f);
        var playerInCone = SolverPlayerState.Standing(new Vector2(104f, 90f), 6.0f);
        var coneRes = solver.Solve(workspace, in domain, [cone], HardConstraintBuffer.Empty, in combatValue, in playerInCone, nowSec, in config);
        Assert.True(coneRes.PlanNeedsMove);
        Assert.True(cone.SignedDistance(coneRes.TargetPoint) >= 0f, $"Cone target {coneRes.TargetPoint} stayed inside expiring cone.");

        // 2. 月环：玩家处于外环危险区内且剩余时间短，目标必须走出月环。
        var donut = HazardPrimitive.CreateDonut(
            origin: new Vector2(100f, 100f),
            innerRadiusYalms: 6f,
            outerRadiusYalms: 20f,
            startSec: nowSec,
            endSec: nowSec + 0.9f);
        var playerInDonut = SolverPlayerState.Standing(new Vector2(108f, 95f), 6.0f);
        var donutRes = solver.Solve(workspace, in domain, [donut], HardConstraintBuffer.Empty, in combatValue, in playerInDonut, nowSec, in config);
        Assert.True(donutRes.PlanNeedsMove);
        Assert.True(donut.SignedDistance(donutRes.TargetPoint) >= 0f, $"Donut target {donutRes.TargetPoint} stayed inside expiring donut.");
    }

    [Fact]
    public void OccupiedStaticRect_WithUrgentTimedSoakHardGoal_PreservesGoalReachability()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f));
        var combatValue = CombatValueField.None;
        var config = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 0f };
        const float nowSec = 100f;

        // 玩家位于 Rect 正中心 (100, 100)，距边缘 12y，0.2s 无法逃出；同时存在 1.2s 后结算的紧迫硬分摊目标 (96, 100)（4y，0.67s 到达）。
        // 因存在紧迫未满足硬目标，occupiedStaticHazards 豁免生效，求解器仍能正常进入 Rect 结束后可安全到达的分摊点。
        var rect = HazardPrimitive.CreateRect(
            origin: new Vector2(100f, 80f),
            facingRadians: 0f,
            lengthYalms: 40f,
            halfWidthYalms: 12f,
            backLengthYalms: 0f,
            startSec: nowSec,
            endSec: nowSec + 0.2f);

        var hardConstraints = HardConstraintBuffer.Empty;
        var soakGoal = GoalSpec.CreateSoakDisk(new Vector2(96f, 100f), effectiveRadiusYalms: 3f) with { DeadlineSec = nowSec + 1.2f };
        hardConstraints.TryAdd(HardConstraintEntry.FromGoal(in soakGoal, HardConstraintPriority.Critical));

        var player = SolverPlayerState.Standing(new Vector2(100f, 100f), 6.0f);
        var res = solver.Solve(workspace, in domain, [rect], in hardConstraints, in combatValue, in player, nowSec, in config);

        Assert.True(res.PlanNeedsMove);
        Assert.True(
            Vector2.Distance(res.TargetPoint, new Vector2(96f, 100f)) <= 3.0f,
            $"Timed soak hard goal should remain reachable after rect expires; got {res.TargetPoint}.");
    }

    [Fact]
    public void EcsArenaComposition_TileOverflowPreservesAddCutout_RespectsRequiredPlayerYBelow_AndSetsBlocksKnockbackTransit()
    {
        var module = new TestOverflowEcsModule();
        var sink = new RecordingMechanicSink();

        // 玩家 Y = 0f（不满足 requiredPlayerYBelow = -5f）：低层洞不生效；高空常驻洞生效；17 块碎砖触发降级毒池。
        var worldHighY = new EncounterWorldView
        {
            NowSec = 10f,
            Player = MakeActor(1UL, new Vector2(100f, 100f), posY: 0f, isPlayer: true),
            PlayerSlot = 0
        };
        module.Update(in worldHighY);
        module.Emit(in worldHighY, sink);

        Assert.True(module.MechWorld.DegradedVoidzoneMask != 0u);
        Assert.Equal(ArenaShape.CustomDiff, module.MechWorld.EffectiveArenaBounds.Shape);
        // 仅保留常驻 AddCutout（(108, 100)），跳过 requiredPlayerYBelow=-5 的洞（(92, 100)）。
        Assert.Equal(1, module.MechWorld.EffectiveArenaBounds.CutoutCount);
        Assert.Equal(new Vector2(108f, 100f), module.MechWorld.EffectiveArenaBounds.Cutouts[0].CenterXZ);

        // 全部降级毒池 HazardSpec 必须携带 BlocksKnockbackTransit = true。
        Assert.NotEmpty(sink.Hazards);
        Assert.All(sink.Hazards, h => Assert.True(h.BlocksKnockbackTransit));

        // 玩家降至 Y = -10f（满足 requiredPlayerYBelow = -5f）：两个 AddCutout 均生效。
        sink.Clear();
        var worldLowY = new EncounterWorldView
        {
            NowSec = 10.5f,
            Player = MakeActor(1UL, new Vector2(100f, 100f), posY: -10f, isPlayer: true),
            PlayerSlot = 0
        };
        module.Update(in worldLowY);
        module.Emit(in worldLowY, sink);

        Assert.Equal(2, module.MechWorld.EffectiveArenaBounds.CutoutCount);
    }

    [Fact]
    public void SplitLeftRightKnockback_GeneratesLateralTransitBypassAroundVoidzone()
    {
        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var config = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ExtraSafetyClearanceYalms = 0f };
        const float nowSec = 20f;
        const float impactSec = nowSec + 2.5f;

        // SplitLeftRight 分界线 x=100（facing=0 => +Z，右侧向 +X 推 12y，左侧向 -X 推 12y）。
        var kbPreImage = KnockbackPreImage.CreateSplitLeftRight(
            lineOrigin: new Vector2(100f, 100f),
            referenceFacingRad: 0f,
            distanceYalms: 12f,
            impactSec: impactSec,
            canBePreventedByAntiKnockback: false);
        var kbHazard = kbPreImage.ToHazardPrimitive(in arena, id: 9001u);

        // 持久毒池挡在玩家 (102, 100) 向右 (+X) 击退至 (114, 100) 的正中滑行路径 (108, 100) 上（半径 3y，BlocksKnockbackTransit=true）。
        var transitVoidzone = HazardPrimitive.CreateCircle(
            origin: new Vector2(108f, 100f),
            radiusYalms: 3f,
            startSec: nowSec - 1f,
            endSec: nowSec + 10f,
            id: 9002u) with { BlocksKnockbackTransit = true };

        var player = SolverPlayerState.Standing(new Vector2(102f, 100f), 6.0f);
        var goal = GoalSpec.None();
        var res = solver.Solve(workspace, in domain, [kbHazard, transitVoidzone], in goal, in player, nowSec, in config);

        Assert.True(res.PlanNeedsMove);
        var landing = KnockbackPreImage.ComputeLandingPointFromPrimitive(in kbHazard, res.TargetPoint);
        Assert.True(arena.ContainsPlayer(landing), $"Landing {landing} from {res.TargetPoint} must stay inside arena.");
        var transitSdf = KnockbackPreImage.EvaluateTransitMinSdf(in transitVoidzone, res.TargetPoint, landing, impactSec);
        Assert.True(
            transitSdf >= 0f,
            $"SplitLeftRight slide [{res.TargetPoint} -> {landing}] must bypass transit voidzone; got transitSdf={transitSdf:F3}.");
    }

    [Fact]
    public void EncounterModule_IsSiblingCastHandler_CoversAllCastDrivenSiblingComponents()
    {
        const uint aidConcentric = 1001u;
        const uint aidRotatingStart = 1002u;
        const uint aidRotatingStep = 1003u;
        const uint aidStrict = 1004u;
        const uint aidStackTogether = 1005u;
        const uint aidCleave = 1006u;
        const uint aidProtean = 1007u;
        const uint aidKb = 1008u;
        const uint aidKbWrapper = 1009u;
        const uint aidTowers = 1010u;
        const uint aidTowerWrapper = 1011u;

        var module = new TestEncounterModule();
        module.ActivatePersistentComponent(new ConcentricAoeComponent(module, [aidConcentric], [0f], [6f]));
        module.ActivatePersistentComponent(new RotatingAoeComponent(module, aidRotatingStart, aidRotatingStep, HazardShape.Cone, 20f, 0.5f, MathF.PI * 0.25f, 1.5f));
        module.ActivatePersistentComponent(new StrictStackSpreadComponent(module, triggerActionId: aidStrict));
        module.ActivatePersistentComponent(new StackTogetherComponent(module, iconId: 90u, resolveActionId: aidStackTogether));
        module.ActivatePersistentComponent(new Cleave(module, aidCleave, HazardShape.Cone, 15f, 0.5f));
        module.ActivatePersistentComponent(new Protean(module, aidProtean, 20f, 0.3f));
        module.ActivatePersistentComponent(new Knockback(module, aidKb, 15f));
        module.ActivatePersistentComponent(new KnockbackComponent(module, aidKbWrapper, 15f));
        module.ActivatePersistentComponent(new Towers(module, aidTowers));
        module.ActivatePersistentComponent(new TowerComponent(module, aidTowerWrapper));

        var boss = MakeActor(900UL, new Vector2(100f, 100f), isHostile: true);
        var self = MakeActor(1UL, new Vector2(100f, 105f), isPlayer: true);
        var world = new EncounterWorldView { NowSec = 10.5f, Player = self, Actors = new[] { boss, self } };
        uint[] allAids =
        [
            aidConcentric, aidRotatingStart, aidRotatingStep, aidStrict, aidStackTogether,
            aidCleave, aidProtean, aidKb, aidKbWrapper, aidTowers, aidTowerWrapper
        ];
        foreach (var aid in allAids)
        {
            var probe = new Voidzone(module, radiusYalms: 5f, dropActionId: aid);
            probe.OnCastStarted(in boss, new ActorCastInfo { ActionId = aid, EndSec = 15f, HasLocation = true, LocationXZ = boss.PosXZ }, 10f);
            var sink = new RecordingMechanicSink();
            probe.Emit(in world, sink);
            Assert.True(sink.Hazards.Count == 0, $"Voidzone should suppress duplicate cast telegraph when sibling handles ActionId {aid}.");
        }

        // 无兄弟组件处理的 ActionId 仍应由 Voidzone 正常发射读条预警圈。
        var unownedProbe = new Voidzone(module, radiusYalms: 5f, dropActionId: 9999u);
        unownedProbe.OnCastStarted(in boss, new ActorCastInfo { ActionId = 9999u, EndSec = 15f, HasLocation = true, LocationXZ = boss.PosXZ }, 10f);
        var unownedSink = new RecordingMechanicSink();
        unownedProbe.Emit(in world, unownedSink);
        Assert.Single(unownedSink.Hazards);
    }

    [Fact]
    public void ForcedMarch_SolveOptimalFacingRad_HonorsLearnedDeathwallAndMovingHazardSweep()
    {
        // 1. Arena 为 Unbounded，但 LearnedDeathwall 限定在 [90, 110]x[90, 110]；玩家在东边缘 (108, 100) 面朝东 (+X, pi/2)。
        var learned = ArenaBounds.CreateRect(new Vector2(100f, 100f), 10f, 10f);
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: null, learnedDeathwall: learned);
        var facing = ForcedMarch.SolveOptimalFacingRad(
            pos: new Vector2(108f, 100f),
            currentFacing: MathF.PI * 0.5f,
            in domain,
            directionOffsetRad: 0f,
            marchDistanceYalms: 8f,
            activeHazards: ReadOnlySpan<HazardPrimitive>.Empty,
            evalSec: 10f,
            safetyMarginYalms: 0.5f,
            stopAtWall: false);
        var landing = new Vector2(108f, 100f) + (MechanicsMath.DirectionFromFacing(facing) * 8f);
        Assert.True(learned.ContainsPlayer(landing), $"Solved landing {landing} must stay inside LearnedDeathwall.");

        // 2. 移动危险在行进窗口早段 (t=10.5s) 横扫正北落点 (100, 108)，到窗口末段 (t=12.0s) 已移走。
        //    旧代码仅在 spanEnd 采样会漏检；使用 HazardSweep 后必须避开正北 (facing=0)。
        var boundedDomain = WalkableDomain.FromArena(ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f));
        var movingHazard = HazardPrimitive.CreateCircle(
            origin: new Vector2(100f, 108f),
            radiusYalms: 4f,
            startSec: 10.0f,
            endSec: 12.0f,
            linearVelocity: new Vector2(20f, 0f),
            motionRefSec: 10.5f);
        var marchFacing = ForcedMarch.SolveOptimalFacingRad(
            pos: new Vector2(100f, 100f),
            currentFacing: 0f,
            in boundedDomain,
            directionOffsetRad: 0f,
            marchDistanceYalms: 8f,
            activeHazards: [movingHazard],
            evalSec: 10.0f,
            safetyMarginYalms: 0.5f,
            stopAtWall: false);
        var marchLanding = new Vector2(100f, 100f) + (MechanicsMath.DirectionFromFacing(marchFacing) * 8f);
        var midWindowSdf = movingHazard.SignedDistanceAt(marchLanding, 10.5f);
        Assert.True(
            midWindowSdf >= 0.5f,
            $"ForcedMarch landing {marchLanding} must avoid moving hazard sweeping across window at t=10.5s; got midWindowSdf={midWindowSdf:F3}.");
    }

    [Fact]
    public void TowerComponent_DedupsCast_ClearsOnCancelDeathDestroy_AndEnablesSingleSoakerForRoleRestrictedTowers()
    {
        var module = new TestEncounterModule();
        var comp = new TowerComponent(
            module,
            actionId: 5001u,
            defaultRadiusYalms: 3f,
            defaultMinSoakers: 1,
            defaultMaxSoakers: 1,
            allowedPositions: PartyPositionMask.Dps);

        var c1 = MakeActor(101UL, new Vector2(95f, 100f), isHostile: true);
        var c2 = MakeActor(102UL, new Vector2(105f, 100f), isHostile: true);
        var cast1 = new ActorCastInfo { ActionId = 5001u, EndSec = 20f, HasLocation = true, LocationXZ = c1.PosXZ };
        var cast2 = new ActorCastInfo { ActionId = 5001u, EndSec = 20f, HasLocation = true, LocationXZ = c2.PosXZ };

        // 重发同施法者咏唱必须去重，不重复追加。
        comp.OnCastStarted(in c1, in cast1, 14f);
        comp.OnCastStarted(in c1, in cast1, 14.5f);
        comp.OnCastStarted(in c2, in cast2, 14.5f);
        Assert.Equal(2, comp.TowerCount);

        var world = new EncounterWorldView
        {
            NowSec = 15f,
            Player = MakeActor(1UL, new Vector2(100f, 100f), isPlayer: true, partyPosition: PartyPosition.D1),
            PlayerSlot = 0
        };
        var sink = new RecordingMechanicSink();
        comp.Emit(in world, sink);
        Assert.Single(sink.SlotAssignments);
        Assert.True(sink.SlotAssignments[0].IsSingleSoakerTowerSet);

        // 咏唱取消与实体死亡/销毁必须立即清理对应塔。
        comp.OnCastCancelled(in c1, in cast1, 15.1f);
        Assert.Equal(1, comp.TowerCount);
        comp.OnActorDeath(in c2, 15.2f);
        Assert.Equal(0, comp.TowerCount);

        comp.OnCastStarted(in c2, in cast2, 15.3f);
        Assert.Equal(1, comp.TowerCount);
        comp.OnActorDestroyed(in c2, 15.4f);
        Assert.Equal(0, comp.TowerCount);
    }

    [Fact]
    public void StackComponents_ForbiddenStatusId_ProtectsPlayerWhenPartyEmpty_AndDisablesSinglePartyStack()
    {
        const uint vulnStatusId = 2941u;
        var module = new TestEncounterModule();
        var castStack = new StackWithCastComponent(module, actionId: 6001u, radiusYalms: 6f, forbiddenStatusId: vulnStatusId);
        var iconStack = new StackWithIconComponent(module, iconId: 161u, resolveActionId: 6003u, radiusYalms: 6f, forbiddenStatusId: vulnStatusId);
        var lineStack = new LineStackComponent(module, iconId: 0u, resolveActionId: 6002u, castActionId: 6002u, forbiddenStatusId: vulnStatusId);

        var boss = MakeActor(900UL, new Vector2(100f, 90f), isHostile: true);
        var carrier = MakeActor(2UL, new Vector2(100f, 105f));
        var self = MakeActor(1UL, new Vector2(100f, 100f), isPlayer: true);

        castStack.OnCastStarted(in boss, new ActorCastInfo { ActionId = 6001u, TargetEntityId = carrier.EntityId, EndSec = 16f }, 10f);
        iconStack.OnEventIcon(in boss, 161u, carrier.EntityId, 10f);
        lineStack.OnCastStarted(in boss, new ActorCastInfo { ActionId = 6002u, TargetEntityId = carrier.EntityId, EndSec = 16f }, 10f);

        // 空 world.Party + selfSlot = -1，本机通过 world.Statuses 持有 ForbiddenStatusId。
        EncounterActor[] actors = [boss, carrier, self];
        EncounterStatus[] statuses = [new EncounterStatus { TargetEntityId = self.EntityId, StatusId = vulnStatusId, RemainingSec = 10f }];
        var world = new EncounterWorldView
        {
            NowSec = 11f,
            Player = self,
            PlayerSlot = -1,
            Actors = actors,
            Party = ReadOnlySpan<EncounterActor>.Empty,
            Statuses = statuses
        };

        var sink1 = new RecordingMechanicSink();
        castStack.Emit(in world, sink1);
        Assert.Empty(sink1.Goals);
        Assert.Single(sink1.Hazards);

        var sink2 = new RecordingMechanicSink();
        iconStack.Emit(in world, sink2);
        Assert.Empty(sink2.Goals);
        Assert.Single(sink2.Hazards);

        var sink3 = new RecordingMechanicSink();
        lineStack.Emit(in world, sink3);
        Assert.Empty(sink3.Goals);
        Assert.Single(sink3.Hazards);

        // 当本机无禁分摊状态但组件配置了 ForbiddenStatusId 时，StackWithCastComponent 不应标记 IsPartyStack = true。
        var worldClean = new EncounterWorldView
        {
            NowSec = 11f,
            Player = self,
            PlayerSlot = 0,
            Actors = actors,
            Party = new[] { self, carrier }
        };
        var sinkClean = new RecordingMechanicSink();
        castStack.Emit(in worldClean, sinkClean);
        Assert.Single(sinkClean.Goals);
        Assert.False(sinkClean.Goals[0].IsPartyStack);
    }

    [Fact]
    public void LineStackWildChargeTwisterAndBaitAway_LifecycleCleanupAndUntetherGrace()
    {
        var module = new TestEncounterModule();
        var boss = MakeActor(800UL, new Vector2(100f, 90f), isHostile: true);
        var target = MakeActor(2UL, new Vector2(100f, 105f));

        // 1. LineStackComponent：OnActorDeath(source) 与 OnCastCancelled 清理。
        var lineStack = new LineStackComponent(module, iconId: 0u, resolveActionId: 7001u, castActionId: 7001u);
        lineStack.OnCastStarted(in boss, new ActorCastInfo { ActionId = 7001u, TargetEntityId = target.EntityId, EndSec = 20f }, 10f);
        Assert.Equal(1, lineStack.ActiveCount);
        lineStack.OnActorDeath(in boss, 11f);
        Assert.Equal(0, lineStack.ActiveCount);

        lineStack.OnCastStarted(in boss, new ActorCastInfo { ActionId = 7001u, TargetEntityId = target.EntityId, EndSec = 20f }, 12f);
        lineStack.OnCastCancelled(in boss, new ActorCastInfo { ActionId = 7001u }, 12.5f);
        Assert.Equal(0, lineStack.ActiveCount);

        // 2. WildChargeComponent：OnCastCancelled / OnActorDeath / OnActorDestroyed。
        var wildCharge = new WildChargeComponent(module, actionId: 7002u, halfWidthYalms: 3f);
        wildCharge.OnCastStarted(in boss, new ActorCastInfo { ActionId = 7002u, TargetEntityId = target.EntityId, EndSec = 20f }, 10f);
        Assert.Equal(1, wildCharge.ActiveChargeCount);
        wildCharge.OnCastCancelled(in boss, new ActorCastInfo { ActionId = 7002u }, 11f);
        Assert.Equal(0, wildCharge.ActiveChargeCount);

        wildCharge.OnCastStarted(in boss, new ActorCastInfo { ActionId = 7002u, TargetEntityId = target.EntityId, EndSec = 20f }, 12f);
        wildCharge.OnActorDeath(in boss, 13f);
        Assert.Equal(0, wildCharge.ActiveChargeCount);

        wildCharge.OnCastStarted(in boss, new ActorCastInfo { ActionId = 7002u, TargetEntityId = target.EntityId, EndSec = 20f }, 14f);
        wildCharge.OnActorDestroyed(in target, 15f);
        Assert.Equal(0, wildCharge.ActiveChargeCount);

        // 3. TwisterComponent：OnCastCancelled 清除 pending，OnActorDeath 移除持久旋风实体。
        var twister = new TwisterComponent(module, castActionId: 7003u, twisterActorDataId: 9901u, spawnDelaySec: 0.5f);
        twister.OnCastFinished(in boss, new ActorCastInfo { ActionId = 7003u }, 10f);
        twister.OnCastCancelled(in boss, new ActorCastInfo { ActionId = 7003u }, 10.1f);
        var self = MakeActor(1UL, Vector2.Zero, isPlayer: true);
        var twWorld = new EncounterWorldView
        {
            NowSec = 11f,
            Player = self,
            Party = new[] { self }
        };
        twister.Update(in twWorld);
        Assert.Equal(0, twister.ActiveTwisterCount);

        var twActor = MakeActor(555UL, new Vector2(101f, 101f), dataId: 9901u);
        twister.OnActorCreated(in twActor, 12f);
        Assert.Equal(1, twister.ActiveTwisterCount);
        twister.OnActorDeath(in twActor, 12.2f);
        Assert.Equal(0, twister.ActiveTwisterCount);

        // 4. BaitAwayComponent：untetherGraceSec 在断线后宽限保留，超时或 OnEventCast 后清理。
        var bait = new BaitAwayComponent(
            module,
            HazardShape.Rect,
            param1: 40f,
            param2: 4f,
            actionId: 7004u,
            tetherId: 57u,
            defaultDurationSec: 8f,
            untetherGraceSec: 0.5f);
        bait.OnTethered(in boss, new ActorTetherEvent { TetherId = 57u, TargetEntityId = target.EntityId }, 10f);
        EncounterActor[] baitActors = [boss, target, self];
        var baitSink = new RecordingMechanicSink();
        var baitWorldStart = new EncounterWorldView { NowSec = 10.1f, Player = self, Actors = baitActors, Party = new[] { self, target } };
        bait.Emit(in baitWorldStart, baitSink);
        Assert.Single(baitSink.Hazards);

        bait.OnUntethered(in boss, new ActorTetherEvent { TetherId = 0u, TargetEntityId = 0UL }, 12f);
        // 宽限内（12.3s <= 12.5s + 0.15s）仍继续发射引导危险。
        baitSink.Clear();
        var baitWorldMid = new EncounterWorldView { NowSec = 12.3f, Player = self, Actors = baitActors, Party = new[] { self, target } };
        bait.Update(in baitWorldMid);
        bait.Emit(in baitWorldMid, baitSink);
        Assert.Single(baitSink.Hazards);

        // 超过宽限窗后清理。
        baitSink.Clear();
        var baitWorldAfter = new EncounterWorldView { NowSec = 12.75f, Player = self, Actors = baitActors, Party = new[] { self, target } };
        bait.Update(in baitWorldAfter);
        bait.Emit(in baitWorldAfter, baitSink);
        Assert.Empty(baitSink.Hazards);
    }

    [Fact]
    public void CombinatorialSlotSolver_CommitLocked_RebindsWhenCommittedTowerUnreachableAndEmptyTowerReachable()
    {
        var solver = new CombinatorialSlotSolver();
        var strategy = DutyStrategyRuntime.Default;

        var slots = default(SlotCandidateBuffer16);
        slots[0] = new SlotCandidateSpec
        {
            SlotIndex = 0,
            AnchorXZ = new Vector2(85f, 100f),
            CoreRadiusYalms = 2.0f,
            PreferredPosition = PartyPosition.D1,
            AllowedPositions = PartyPositionMask.Dps,
            IsVitalSlot = true,
            MinSoakers = 1,
            MaxSoakers = 1
        };
        slots[1] = new SlotCandidateSpec
        {
            SlotIndex = 1,
            AnchorXZ = new Vector2(104f, 100f),
            CoreRadiusYalms = 2.0f,
            PreferredPosition = PartyPosition.D2,
            AllowedPositions = PartyPositionMask.Dps,
            IsVitalSlot = true,
            MinSoakers = 1,
            MaxSoakers = 1
        };

        var rule = new SlotAssignmentSpec
        {
            RuleId = 8101u,
            StageIndex = 0,
            SlotCount = 2,
            Slots = slots,
            AllowedPartyMask = PartyBitMask.All8,
            ResolveAtSec = 20.0f,
            IsSingleSoakerTowerSet = true
        };

        // 帧 1（t=16.0s，remaining=4.0s）：玩家初始靠近塔 0（86, 100），提交锁定塔 0。
        SlotMemberState[] initialMembers =
        [
            new SlotMemberState
            {
                EntityId = 1UL, PartySlotIndex = 0, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps,
                PositionXZ = new Vector2(86f, 100f), IsSelf = true, IsAlive = true
            },
            new SlotMemberState
            {
                EntityId = 2UL, PartySlotIndex = 1, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps,
                PositionXZ = new Vector2(115f, 115f), IsSelf = false, IsAlive = true
            }
        ];
        var r1 = solver.Solve(in rule, strategy, initialMembers, nowSec: 16.0f);
        Assert.Equal(0, r1.SelfSlotIndex);

        // 帧 2（t=18.8s，remaining=1.2s <= CommitLockSec=1.5s）：
        // 玩家被击退/躲圈逼到 (101, 100)，距原塔 0 边界 ~14.5y（需 2.4s > 1.2s 物理不可达），距空塔 1 边界 ~1.5y（0.25s 可达）。
        SlotMemberState[] lateMembers =
        [
            initialMembers[0] with { PositionXZ = new Vector2(101f, 100f) },
            initialMembers[1]
        ];
        var r2 = solver.Solve(in rule, strategy, lateMembers, nowSec: 18.8f);
        Assert.Equal(1, r2.SelfSlotIndex);
        Assert.True(r2.DidRebindSelf);
        Assert.Equal(SlotRebindReason.TowerOccupancyChanged, r2.RebindReason);
    }

    [Fact]
    public void SimpleAoeComponent_DefaultsToCastLocation_ResolvesTargetActor_AndForcesCasterOriginOnChargeRect()
    {
        var module = new TestEncounterModule();
        var boss = MakeActor(900UL, new Vector2(100f, 100f), isHostile: true);
        var target = MakeActor(2UL, new Vector2(114f, 88f));
        var self = MakeActor(1UL, new Vector2(100f, 105f), isPlayer: true);

        // E1: 默认 originSource = CastLocation，有 CastLocation 时取偏移点，无 CastLocation 时回退施法者坐标。
        var defaultAoe = new SimpleAoeComponent(module, 4101u, HazardShape.Rect, 40f, 6f);
        Assert.Equal(AoeOriginSource.CastLocation, defaultAoe.OriginSource);
        defaultAoe.OnCastStarted(
            in boss,
            new ActorCastInfo { ActionId = 4101u, EndSec = 15f, HasLocation = true, LocationXZ = new Vector2(114f, 86f), RotationRad = -0.785f },
            10f);
        var sink1 = new RecordingMechanicSink();
        var w1 = new EncounterWorldView { NowSec = 10.5f, Player = self, Actors = new[] { boss, target, self } };
        defaultAoe.Emit(in w1, sink1);
        Assert.Single(sink1.Hazards);
        Assert.Equal(new Vector2(114f, 86f), sink1.Hazards[0].OriginXZ);

        var fallbackAoe = new SimpleAoeComponent(module, 4102u, HazardShape.Circle, 8f);
        fallbackAoe.OnCastStarted(in boss, new ActorCastInfo { ActionId = 4102u, EndSec = 15f, HasLocation = false }, 10f);
        var sinkFallback = new RecordingMechanicSink();
        fallbackAoe.Emit(in w1, sinkFallback);
        Assert.Single(sinkFallback.Hazards);
        Assert.Equal(boss.PosXZ, sinkFallback.Hazards[0].OriginXZ);

        // E2: TargetActor 在 OnCastStarted 首帧优先取 castLoc（不误放 Boss 脚下），且即使 followSourceActor=false 也在首次 Update 解析目标坐标。
        var targetAoeStatic = new SimpleAoeComponent(module, 4103u, HazardShape.Circle, 6f, originSource: AoeOriginSource.TargetActor, followSourceActor: false);
        targetAoeStatic.OnCastStarted(
            in boss,
            new ActorCastInfo { ActionId = 4103u, EndSec = 15f, TargetEntityId = target.EntityId, HasLocation = true, LocationXZ = new Vector2(112f, 88f) },
            10f);
        var sinkTgt0 = new RecordingMechanicSink();
        targetAoeStatic.Emit(in w1, sinkTgt0);
        Assert.Single(sinkTgt0.Hazards);
        Assert.Equal(new Vector2(112f, 88f), sinkTgt0.Hazards[0].OriginXZ);

        // 首次 Update 解析到目标实时坐标 (114, 88)，之后目标移动不再跟随（因 followSourceActor=false）。
        targetAoeStatic.Update(in w1);
        var movedTarget = MakeActor(2UL, new Vector2(118f, 92f));
        var w2 = new EncounterWorldView { NowSec = 11f, Player = self, Actors = new[] { boss, movedTarget, self } };
        targetAoeStatic.Update(in w2);
        var sinkTgt1 = new RecordingMechanicSink();
        targetAoeStatic.Emit(in w2, sinkTgt1);
        Assert.Single(sinkTgt1.Hazards);
        Assert.Equal(new Vector2(114f, 88f), sinkTgt1.Hazards[0].OriginXZ);

        // E2b: followSourceActor=true 时持续追踪目标坐标。
        var targetAoeFollow = new SimpleAoeComponent(module, 4104u, HazardShape.Circle, 6f, originSource: AoeOriginSource.TargetActor, followSourceActor: true);
        targetAoeFollow.OnCastStarted(
            in boss,
            new ActorCastInfo { ActionId = 4104u, EndSec = 15f, TargetEntityId = target.EntityId, HasLocation = false },
            10f);
        targetAoeFollow.Update(in w2);
        var sinkTgtFollow = new RecordingMechanicSink();
        targetAoeFollow.Emit(in w2, sinkTgtFollow);
        Assert.Single(sinkTgtFollow.Hazards);
        Assert.Equal(new Vector2(118f, 92f), sinkTgtFollow.Hazards[0].OriginXZ);

        // E3: IsChargeRect=true 即使使用默认 originSource=CastLocation 也必须锚定施法者起点，指向 CastLocation 终点。
        var chargeAoe = new SimpleAoeComponent(module, 4105u, HazardShape.Rect, 0f, 3f, isChargeRect: true);
        chargeAoe.OnCastStarted(
            in boss,
            new ActorCastInfo { ActionId = 4105u, EndSec = 15f, HasLocation = true, LocationXZ = new Vector2(100f, 120f) },
            10f);
        var sinkCharge = new RecordingMechanicSink();
        chargeAoe.Emit(in w1, sinkCharge);
        Assert.Single(sinkCharge.Hazards);
        Assert.Equal(boss.PosXZ, sinkCharge.Hazards[0].OriginXZ);
        Assert.Equal(20f, sinkCharge.Hazards[0].Param1, precision: 2);
    }

    private sealed class TestOverflowEcsModule : EcsEncounterModule
    {
        public TestOverflowEcsModule() : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f)) { }

        public override string DutyKey => "test_overflow_ecs";
        public override uint TerritoryId => 9999u;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            var cells = new TileGridCell[18];
            for (var i = 0; i < cells.Length; i++)
                cells[i] = new TileGridCell((byte)(i + 1), 82f + (i * 2f), 110f, 1f, 1f);
            b.TileGrid(new TileGridDef { GridId = 1, Cells = cells });
            b.Transformer(new TestOverflowRuleTransformer());
        }
    }

    private sealed class TestOverflowRuleTransformer : IDutyRuleTransformer
    {
        public void Transform(ReadOnlySpan<MechEvent> events, MechWorld world, DutyEcsBlueprint blueprint)
        {
            world.TileGrids[0].BrokenMask = (1u << 17) - 1u; // 17 broken cells > MaxCutouts (16)
            AddCutoutModifier(world, modifierId: 10, ArenaCutout.Circle(new Vector2(108f, 100f), 2f), requiredPlayerYBelow: float.NaN);
            AddCutoutModifier(world, modifierId: 11, ArenaCutout.Circle(new Vector2(92f, 100f), 2f), requiredPlayerYBelow: -5f);
        }

        private static void AddCutoutModifier(MechWorld world, ushort modifierId, ArenaCutout cutout, float requiredPlayerYBelow)
        {
            var idx = world.ArenaModifiers.FindByModifierId(modifierId);
            if (idx < 0)
            {
                var h = world.Spawn(LifecycleScope.Frame);
                if (h.IsNull)
                    return;
                idx = world.ArenaModifiers.TryAddOrGet(h.Index, world);
                if (idx < 0)
                    return;
                world.SetMaskBit(h.Index, MechCompMask.ArenaModifier);
            }
            world.ArenaModifiers.ModifierId[idx] = modifierId;
            world.ArenaModifiers.Priority[idx] = 1;
            world.ArenaModifiers.Op[idx] = ArenaModifierOp.AddCutout;
            world.ArenaModifiers.Cutout[idx] = cutout;
            world.ArenaModifiers.RequiredPlayerYBelow[idx] = requiredPlayerYBelow;
        }
    }
}
