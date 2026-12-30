using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>分散点名与小范围死刑提前平滑远离回归测试（零堆分配与炮台模式联动）。</summary>
public sealed class SpreadAndTankbusterTimingTests
{
    private const ulong SelfId = 100UL;
    private const ulong TankId = 200UL;

    private static EncounterWorldView BuildWorld(
        EncounterModule module,
        float nowSec,
        EncounterActor self,
        EncounterActor[] party,
        EncounterActor[]? extraActors = null)
    {
        var actors = extraActors is { Length: > 0 }
            ? [.. party, .. extraActors]
            : party;
        return new EncounterWorldView
        {
            NowSec = nowSec,
            Player = self,
            PlayerSlot = 0,
            Party = party,
            Actors = actors,
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
    }

    [Fact]
    public void SpreadFromIconComponentEmitsAllAllyCirclesAsDeterministicStaticWithSnapshotLeadTime()
    {
        var module = new TestEncounterModule(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f, MathF.PI / 4f));
        var spread = new SpreadFromIconComponent(module, iconId: 376u, radiusYalms: 5.5f, durationSec: 5.3f, clearActionId: 37752u);
        var sink = new RecordingMechanicSink();

        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(101.19f, 0f, 110.64f), Role = JobRole.MagicDps };
        EncounterActor[] party =
        [
            self,
            new() { EntityId = 201UL, PositionYalms = new Vector3(101.00f, 0f, 110.98f), Role = JobRole.Tank },
            new() { EntityId = 202UL, PositionYalms = new Vector3(105.97f, 0f, 109.97f), Role = JobRole.Healer },
            new() { EntityId = 203UL, PositionYalms = new Vector3(107.99f, 0f, 107.99f), Role = JobRole.Healer },
            new() { EntityId = 204UL, PositionYalms = new Vector3(109.00f, 0f, 106.98f), Role = JobRole.MeleeDps },
            new() { EntityId = 205UL, PositionYalms = new Vector3(110.52f, 0f, 99.99f), Role = JobRole.MeleeDps },
            new() { EntityId = 206UL, PositionYalms = new Vector3(110.98f, 0f, 101.98f), Role = JobRole.RangedDps },
            new() { EntityId = 207UL, PositionYalms = new Vector3(101.98f, 0f, 88.00f), Role = JobRole.Tank }
        ];

        for (var i = 0; i < party.Length; i++)
            spread.OnEventIcon(in party[i], 376u, party[i].EntityId, nowSec: 10.0f);

        var world = BuildWorld(module, nowSec: 10.05f, self, party);
        spread.Update(in world);
        spread.Emit(in world, sink);

        Assert.Equal(7, sink.Hazards.Count);
        foreach (var h in sink.Hazards)
        {
            Assert.Equal(HazardCertainty.DeterministicStatic, h.Certainty);
            Assert.Equal(37752u, h.ActionId);
            Assert.InRange(h.StartSec, 14.94f, 14.96f);
            Assert.InRange(h.EndSec, 15.29f, 15.31f);
            Assert.True(h.StartSec > world.NowSec, "Spread hazard StartSec must be in the future snapshot window.");
        }

        // Verify CasterTurret solver sees all 7 ally spread circles immediately at t=10.05s:
        // 1) Mid-cast: finishes active cast without interrupting; target avoids all 7 circles.
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(module.CurrentBounds.ToArenaBounds());
        var primitives = new HazardPrimitive[sink.Hazards.Count];
        for (var i = 0; i < sink.Hazards.Count; i++)
            primitives[i] = sink.Hazards[i].ToPrimitive();

        var castingPlayer = new SolverPlayerState
        {
            Position = new Vector2(101.19f, 110.64f),
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.5f,
            CurrentCastTotalSec = 2.0f,
            SlidecastWindowActive = false,
            EffectiveGcdSec = 2.4f
        };
        var cfg = SolverConfig.CasterTurret;
        var midCast = solver.Solve(ws, in domain, primitives, GoalSpec.None(), in castingPlayer, nowSec: 10.05f, in cfg);
        Assert.True(midCast.PlanNeedsMove);
        Assert.False(midCast.MustInterruptCast);
        for (var i = 0; i < primitives.Length; i++)
            Assert.True(primitives[i].SignedDistance(midCast.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f);

        // 2) On slidecast / between casts: moves immediately (~4.9s before snapshot), avoiding all 7 circles.
        var idlePlayer = castingPlayer with { IsCasting = false, RemainingCastSec = 0f, SlidecastWindowActive = false };
        var earlyMove = solver.Solve(ws, in domain, primitives, GoalSpec.None(), in idlePlayer, nowSec: 10.05f, in cfg);
        Assert.True(earlyMove.NeedsMove);
        Assert.True(earlyMove.MovePermittedNow);
        Assert.NotEqual(SolveTier.Unavoidable, earlyMove.Tier);
        for (var i = 0; i < primitives.Length; i++)
            Assert.True(primitives[i].SignedDistance(earlyMove.TargetPoint) >= cfg.SafetyMarginYalms - 0.01f);

        // ClearActionId clears all active spreads immediately.
        var resolveCast = new ActorCastInfo { ActionId = 37752u };
        spread.OnEventCast(in party[1], in resolveCast, nowSec: 15.13f);
        sink.Clear();
        var afterClear = BuildWorld(module, nowSec: 15.14f, self, party);
        spread.Emit(in afterClear, sink);
        Assert.Empty(sink.Hazards);
    }

    [Fact]
    public void SpreadFromCastComponentEmitsAllAllyCirclesAsDeterministicStaticWithSnapshotLeadTime()
    {
        var module = new TestEncounterModule();
        var spread = new SpreadFromCastComponent(module, actionId: 36438u, radiusYalms: 5f, suppressHeadmarkerId: 376u);
        var sink = new RecordingMechanicSink();
        spread.RegisterOwnedIds(sink);
        Assert.Contains(36438u, sink.OwnedActionIds);
        Assert.Contains(376u, sink.OwnedHeadmarkerIds);

        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(0f, 0f, 0f), Role = JobRole.MagicDps };
        var ally = new EncounterActor { EntityId = 201UL, PositionYalms = new Vector3(1f, 0f, 0f), Role = JobRole.Healer };
        var caster = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(0f, 0f, -10f) };

        var castOnAlly = new ActorCastInfo { ActionId = 36438u, TargetEntityId = ally.EntityId, EndSec = 15.0f };
        spread.OnCastStarted(in caster, in castOnAlly, nowSec: 10.0f);

        var world = BuildWorld(module, nowSec: 10.1f, self, [self, ally], [caster]);
        spread.Emit(in world, sink);

        var h = Assert.Single(sink.Hazards);
        Assert.Equal(HazardCertainty.DeterministicStatic, h.Certainty);
        Assert.InRange(h.StartSec, 14.64f, 14.66f);
        Assert.InRange(h.EndSec, 14.99f, 15.01f);
        Assert.Equal(ally.EntityId, h.OwnerEntityId);
    }

    [Fact]
    public void BaitAwayTankBusterAndSharedTankbusterEmitDeterministicStaticForEarlySmoothEvasion()
    {
        var module = new TestEncounterModule();
        var tbBait = new BaitAwayComponent(
            module, HazardShape.Circle, param1: 5f, actionId: 25905u, iconId: 218u, isTankBuster: true, defaultDurationSec: 5.0f);
        var nonTbBait = new BaitAwayComponent(
            module, HazardShape.Circle, param1: 5f, actionId: 25999u, tetherId: 88u, isTankBuster: false, defaultDurationSec: 5.0f);
        var sharedTb = new SharedTankbusterComponent(module, radiusYalms: 5f, actionId: 30001u, defaultDurationSec: 5.0f);

        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(0f, 0f, 2f), Role = JobRole.MagicDps };
        var tank = new EncounterActor { EntityId = TankId, PositionYalms = new Vector3(0f, 0f, 0f), Role = JobRole.Tank };
        var dpsAlly = new EncounterActor { EntityId = 202UL, PositionYalms = new Vector3(8f, 0f, 0f), Role = JobRole.RangedDps };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(0f, 0f, -4f) };

        tbBait.OnCastStarted(in boss, new ActorCastInfo { ActionId = 25905u, TargetEntityId = TankId, EndSec = 15.0f }, nowSec: 10.0f);
        nonTbBait.OnTethered(in boss, new ActorTetherEvent { TargetEntityId = dpsAlly.EntityId, TetherId = 88u }, nowSec: 10.0f);
        sharedTb.OnCastStarted(in boss, new ActorCastInfo { ActionId = 30001u, TargetEntityId = TankId, EndSec = 15.0f }, nowSec: 10.0f);

        var world = BuildWorld(module, nowSec: 10.1f, self, [self, tank, dpsAlly], [boss]);

        var sinkTb = new RecordingMechanicSink();
        tbBait.Emit(in world, sinkTb);
        var hTb = Assert.Single(sinkTb.Hazards);
        Assert.Equal(HazardCertainty.DeterministicStatic, hTb.Certainty);
        Assert.InRange(hTb.StartSec, 14.64f, 14.66f);

        var sinkNonTb = new RecordingMechanicSink();
        nonTbBait.Emit(in world, sinkNonTb);
        var hNonTb = Assert.Single(sinkNonTb.Hazards);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, hNonTb.Certainty);
        Assert.InRange(hNonTb.StartSec, 14.64f, 14.66f);

        var sinkShared = new RecordingMechanicSink();
        sharedTb.Emit(in world, sinkShared);
        var hShared = Assert.Single(sinkShared.Hazards);
        Assert.Equal(HazardCertainty.DeterministicStatic, hShared.Certainty);
        Assert.InRange(hShared.StartSec, 14.64f, 14.66f);

        // CasterTurret BLM starts moving away immediately when idle/slidecasting (not waiting until t=13.9s).
        var solver = new HybridAvoidanceSolver();
        var domain = WalkableDomain.FromArena(module.CurrentBounds.ToArenaBounds());
        ReadOnlySpan<HazardPrimitive> tbHazards = [hTb.ToPrimitive()];
        var idleBlm = SolverPlayerState.Standing(new Vector2(0f, 2f), 6.0f);
        var res = solver.Solve(new SolverWorkspace(), in domain, tbHazards, GoalSpec.None(), in idleBlm, nowSec: 10.1f, SolverConfig.CasterTurret);
        Assert.True(res.NeedsMove);
        Assert.True(res.MovePermittedNow);
        Assert.False(res.MustInterruptCast);
        Assert.True(Vector2.Distance(res.TargetPoint, Vector2.Zero) >= 5.24f);
    }

    [Fact]
    public void CooperativeHazardResolverPromotesTankOwnedDynamicHazardsImmediatelyAndExposesSiblingsOnFallback()
    {
        var resolver = new CooperativeHazardResolver();
        var kinematics = new AllyKinematicsTracker();

        AllySnapshot[] allies =
        [
            new() { EntityId = TankId, Position = new Vector2(0f, 0f), Role = JobRole.Tank },
            new() { EntityId = 301UL, Position = new Vector2(10f, 0f), Role = JobRole.RangedDps },
            new() { EntityId = 302UL, Position = new Vector2(20f, 0f), Role = JobRole.Healer }
        ];
        kinematics.Update(allies, Vector2.Zero, nowSec: 9.8f);
        kinematics.Update(allies, Vector2.Zero, nowSec: 10.0f);

        // Case 1: Tank-owned generic AllyOwnedDynamic TB headmarker at t=10.0s (4.65s lead) promotes immediately!
        ReadOnlySpan<HazardPrimitive> tankOnly =
        [
            HazardPrimitive.CreateCircle(new Vector2(0f, 0f), 5f, startSec: 14.65f, endSec: 15.0f, HazardCertainty.AllyOwnedDynamic, ownerEntityId: TankId, id: 218u)
        ];
        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];
        var coveredOut = resolver.Resolve(tankOnly, kinematics, SrdResolverOptions.Default, new Vector2(0f, 2.5f), 6f, nowSec: 10.0f, 0.25f, resolved, visuals);
        Assert.Equal(1, coveredOut.ResolvedHazardCount);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[0].Certainty);
        Assert.True(coveredOut.AnyFallbackEvade);

        // Even when player is outside the tank's circle, it remains visible as a spatial obstacle (not actively evading).
        var outsideOut = resolver.Resolve(tankOnly, kinematics, SrdResolverOptions.Default, new Vector2(0f, 8.0f), 6f, nowSec: 10.0f, 0.25f, resolved, visuals);
        Assert.Equal(1, outsideOut.ResolvedHazardCount);
        Assert.False(outsideOut.AnyFallbackEvade);

        // Case 2: Non-tank AllyOwnedDynamic spread: when Ally 301 hits FallbackEvade, non-covering Ally 302 is also exposed.
        resolver.Reset();
        ReadOnlySpan<HazardPrimitive> twoNonTankSpreads =
        [
            HazardPrimitive.CreateCircle(new Vector2(10f, 0f), 5f, startSec: 14.65f, endSec: 15.0f, HazardCertainty.AllyOwnedDynamic, ownerEntityId: 301UL, id: 1001u),
            HazardPrimitive.CreateCircle(new Vector2(20f, 0f), 5f, startSec: 14.65f, endSec: 15.0f, HazardCertainty.AllyOwnedDynamic, ownerEntityId: 302UL, id: 1002u)
        ];
        // At t=13.9s (0.75s before snapshot), player at (10, 1) has exitDist=4.25 -> tEscape=1.16s -> tSrd=13.49 -> FallbackEvade!
        var siblingOut = resolver.Resolve(twoNonTankSpreads, kinematics, SrdResolverOptions.Default, new Vector2(10f, 1f), 6f, nowSec: 13.9f, 0.25f, resolved, visuals);
        Assert.True(siblingOut.AnyFallbackEvade);
        Assert.Equal(2, siblingOut.ResolvedHazardCount);
        Assert.Contains(resolved[..siblingOut.ResolvedHazardCount].ToArray(), h => h.OwnerEntityId == 301UL && h.Certainty == HazardCertainty.DeterministicStatic);
        Assert.Contains(resolved[..siblingOut.ResolvedHazardCount].ToArray(), h => h.OwnerEntityId == 302UL && h.Certainty == HazardCertainty.DeterministicStatic);
    }

    [Fact]
    public void CooperativeHazardResolverUsesSrdForTankDirectionalConeWhilePreservingStationaryFallback()
    {
        var resolver = new CooperativeHazardResolver();
        var kinematics = new AllyKinematicsTracker();
        var bossOrigin = new Vector2(100f, 78f);
        var playerEast = new Vector2(106.65f, 96.33f);
        const float halfAngleRad = 50f * (MathF.PI / 180f);

        // 复现 T1295 青之冲击：MT 初态在东侧 (107, 92)，正以 6y/s 向西 (86, 86) 引导 100° 大三角（7.2s 后判定）。
        AllySnapshot[] t0 = [new() { EntityId = TankId, Position = new Vector2(107.0f, 92.0f), Role = JobRole.Tank }];
        AllySnapshot[] t1 = [new() { EntityId = TankId, Position = new Vector2(105.8f, 91.6f), Role = JobRole.Tank }];
        kinematics.Update(t0, bossOrigin, nowSec: 67.8f);
        kinematics.Update(t1, bossOrigin, nowSec: 68.0f);

        var facingAtT1 = MechanicsMath.FacingBetween(bossOrigin, t1[0].Position);
        ReadOnlySpan<HazardPrimitive> movingTankCone =
        [
            HazardPrimitive.CreateCone(
                bossOrigin, facingAtT1, radiusYalms: 100f, halfAngleRadians: halfAngleRad,
                startSec: 74.6f, endSec: 74.95f,
                certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: TankId, id: 44547u)
        ];

        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];
        var movingOut = resolver.Resolve(movingTankCone, kinematics, SrdResolverOptions.Default, playerEast, 6f, nowSec: 68.0f, 0.25f, resolved, visuals);

        // MT 正在向西拉走大三角且距 SRD 截止宽裕充足：绝不立即升级为确定性静态障碍逼东侧玩家往左跑！
        Assert.Equal(0, movingOut.ResolvedHazardCount);
        Assert.False(movingOut.AnyFallbackEvade);
        Assert.Equal(CooperativeHazardState.TrustOwner, visuals[0].State);

        // 若 MT 站定东侧不移动且时间推进至 SRD 撤离死线内：SRD 必须可靠升级为 FallbackEvade 放行逃生（绝不 fail-open）。
        resolver.Reset();
        var staticKin = new AllyKinematicsTracker();
        staticKin.Update(t0, bossOrigin, nowSec: 71.8f);
        staticKin.Update(t0, bossOrigin, nowSec: 72.0f);
        var staticFacing = MechanicsMath.FacingBetween(bossOrigin, t0[0].Position);
        ReadOnlySpan<HazardPrimitive> stationaryTankCone =
        [
            HazardPrimitive.CreateCone(
                bossOrigin, staticFacing, radiusYalms: 100f, halfAngleRadians: halfAngleRad,
                startSec: 74.6f, endSec: 74.95f,
                certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: TankId, id: 44547u)
        ];
        var fallbackOut = resolver.Resolve(stationaryTankCone, staticKin, SrdResolverOptions.Default, playerEast, 6f, nowSec: 72.0f, 0.25f, resolved, visuals);
        Assert.Equal(1, fallbackOut.ResolvedHazardCount);
        Assert.True(fallbackOut.AnyFallbackEvade);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[0].Certainty);
    }

    [Fact]
    public void CooperativeHazardResolverPromotesTankDirectionalConeWithinLeadWindowEvenWhenPlayerIsOutside()
    {
        // 复现 T1296 ex73 0183 t=471..475.4s：Boss (100,78)，OT 站 NE (117.5,86.0)，非坦克玩家站扇形外侧 (105.8,110.1)。
        var resolver = new CooperativeHazardResolver();
        var kinematics = new AllyKinematicsTracker();
        var bossOrigin = new Vector2(100f, 78f);
        var otPos = new Vector2(117.5f, 86.0f);
        var playerOutside = new Vector2(105.8f, 110.1f);
        const float halfAngleRad = 50f * (MathF.PI / 180f);

        AllySnapshot[] otSnap = [new() { EntityId = TankId, Position = otPos, Role = JobRole.Tank }];
        kinematics.Update(otSnap, bossOrigin, nowSec: 470.8f);
        kinematics.Update(otSnap, bossOrigin, nowSec: 471.0f);

        var facing = MechanicsMath.FacingBetween(bossOrigin, otPos);
        ReadOnlySpan<HazardPrimitive> otCone =
        [
            HazardPrimitive.CreateCone(
                bossOrigin, facing, radiusYalms: 100f, halfAngleRadians: halfAngleRad,
                startSec: 473.6f, endSec: 475.4f,
                certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: TankId, id: 44593u)
        ];

        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];

        // 远期前置窗外（remainingSec=2.6s > 2.45s）：非坦克仍在扇形外侧，不提前升格。
        var earlyOutside = resolver.Resolve(otCone, kinematics, SrdResolverOptions.Default, playerOutside, 6f, nowSec: 471.0f, 0.25f, resolved, visuals);
        Assert.Equal(0, earlyOutside.ResolvedHazardCount);
        Assert.False(earlyOutside.AnyFallbackEvade);

        // 进入前置窗后（remainingSec=2.3s <= 2.45s）：即便玩家处于扇形外侧也必须升级为确定性障碍，防止走位误踩致死扇形。
        var activeOutside = resolver.Resolve(otCone, kinematics, SrdResolverOptions.Default, playerOutside, 6f, nowSec: 471.3f, 0.25f, resolved, visuals);
        Assert.Equal(1, activeOutside.ResolvedHazardCount);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[0].Certainty);
        Assert.False(activeOutside.AnyFallbackEvade);
    }

    [Fact]
    public void CombatHintsComponentRegistersOptionalHeadmarkerId()
    {
        var module = new TestEncounterModule();
        var hints = new CombatHintsComponent(module, [
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 37715u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" }
        ]);
        var sink = new RecordingMechanicSink();
        hints.RegisterOwnedIds(sink);

        Assert.Contains(37715u, sink.OwnedActionIds);
        Assert.Contains(218u, sink.OwnedHeadmarkerIds);
    }

    [Fact]
    public void CombatHintsComponent_RegistersMitigationActionIdWithoutRegisteringStatusId()
    {
        var module = new TestEncounterModule();
        var hints = new CombatHintsComponent(module, [
            new CombatHintRule { Kind = CombatHintKind.Mitigation, ActionId = 25143u, StatusId = 0u, Severity = 2, HintCode = "lost_hope" },
            new CombatHintRule { Kind = CombatHintKind.Mitigation, ActionId = 0u, StatusId = 349u, Severity = 3, HintCode = "steel_scales" }
        ]);
        var sink = new RecordingMechanicSink();
        hints.RegisterOwnedIds(sink);

        Assert.Contains(25143u, sink.OwnedActionIds);
        Assert.DoesNotContain(349u, sink.OwnedActionIds);

        // 状态触发的 Mitigation 提示不得被同数值 ActionId 的 CastFinished 误清，且可由 StatusLose 正常清除。
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true, IsCasting = true, CastActionId = 25143u, CastRemainingSec = 6.5f };
        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(100f, 0f, 108f), Role = JobRole.MagicDps, PartySlot = 0 };
        hints.OnCastStarted(in boss, new ActorCastInfo { ActionId = 25143u, EndSec = 10.0f }, nowSec: 10.0f);
        hints.OnStatusGain(in boss, new ActorStatusEvent { StatusId = 349u, SourceEntityId = boss.EntityId, RemainingSec = 15.0f }, nowSec: 10.0f);

        var world = new EncounterWorldView
        {
            NowSec = 10.1f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self],
            Actors = [self, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        hints.Update(in world);

        var emit1 = new RecordingMechanicSink();
        hints.Emit(in world, emit1);
        var actionHint = Assert.Single(emit1.CombatHints, h => h.Kind == CombatHintKind.Mitigation && h.ActionOrStatusId == 25143u);
        Assert.InRange(actionHint.TriggerAtSec, 16.5f, 16.7f);
        Assert.Single(emit1.CombatHints, h => h.Kind == CombatHintKind.Mitigation && h.ActionOrStatusId == 349u);

        // 同数值 349u 的 CastFinished 不应误清状态触发的 349u 提示。
        hints.OnCastFinished(in boss, new ActorCastInfo { ActionId = 349u }, nowSec: 10.5f);
        var emit2 = new RecordingMechanicSink();
        hints.Emit(in world, emit2);
        Assert.Single(emit2.CombatHints, h => h.Kind == CombatHintKind.Mitigation && h.ActionOrStatusId == 349u);

        hints.OnStatusLose(in boss, new ActorStatusEvent { StatusId = 349u }, nowSec: 11.0f);
        var emit3 = new RecordingMechanicSink();
        hints.Emit(in world, emit3);
        Assert.DoesNotContain(emit3.CombatHints, h => h.ActionOrStatusId == 349u);
    }

    [Fact]
    public void BaitAwayComponent_WithoutIconSourceDataId_AimsDualTankConesFromPrimaryBossAndClearsOnActionEffect()
    {
        var module = new TestEncounterModule();
        var bait = new BaitAwayComponent(
            module, HazardShape.Cone, param1: 60f, param2: 22.5f * (MathF.PI / 180f),
            actionId: 42695u, iconId: 471u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.7f);

        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(100f, 0f, 108f), Role = JobRole.MagicDps, PartySlot = 0 };
        var mt = new EncounterActor { EntityId = TankId, PositionYalms = new Vector3(100f, 0f, 90f), Role = JobRole.Tank, PartySlot = 1 };
        var st = new EncounterActor { EntityId = 201UL, PositionYalms = new Vector3(110f, 0f, 100f), Role = JobRole.Tank, PartySlot = 2 };
        var boss = new EncounterActor { EntityId = 900UL, DataId = 0x47B6u, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };

        // FFXIV Headmarker 协议下 ActorObjectId == TargetObjectId == 被点名坦克自身。
        bait.OnEventIcon(in mt, iconId: 471u, targetEntityId: mt.EntityId, nowSec: 10.0f);
        bait.OnEventIcon(in st, iconId: 471u, targetEntityId: st.EntityId, nowSec: 10.0f);

        var world = new EncounterWorldView
        {
            NowSec = 10.1f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, mt, st],
            Actors = [self, mt, st, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        bait.Update(in world);
        var sink = new RecordingMechanicSink();
        bait.Emit(in world, sink);

        Assert.Equal(2, sink.Hazards.Count);
        var mtCone = Assert.Single(sink.Hazards, h => h.OwnerEntityId == mt.EntityId);
        var stCone = Assert.Single(sink.Hazards, h => h.OwnerEntityId == st.EntityId);
        Assert.Equal(new Vector2(100f, 100f), mtCone.OriginXZ);
        Assert.Equal(new Vector2(100f, 100f), stCone.OriginXZ);
        Assert.Equal(MathF.PI, MathF.Abs(mtCone.FacingRad), precision: 3);
        Assert.Equal(MathF.PI * 0.5f, stCone.FacingRad, precision: 3);

        // 结算 ActionEffect(Boss, 42695) 后应立即清空全部已绑定引导。
        bait.OnEventCast(in boss, new ActorCastInfo { ActionId = 42695u, TargetEntityId = mt.EntityId }, nowSec: 15.7f);
        var sinkAfter = new RecordingMechanicSink();
        bait.Emit(in world, sinkAfter);
        Assert.Empty(sinkAfter.Hazards);
    }

    [Fact]
    public void BaitAwayComponent_WithoutIconSourceDataId_ClearsOnAnonymousHelperActionEffectAndMergesHelperCast()
    {
        var module = new TestEncounterModule();
        var bait = new BaitAwayComponent(
            module, HazardShape.Circle, param1: 5f, param2: 0f,
            actionId: 45661u, iconId: 343u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.6f);

        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(100f, 0f, 108f), Role = JobRole.MagicDps, PartySlot = 0 };
        var mt = new EncounterActor { EntityId = TankId, PositionYalms = new Vector3(105f, 0f, 95f), Role = JobRole.Tank, PartySlot = 1 };
        var st = new EncounterActor { EntityId = 201UL, PositionYalms = new Vector3(95f, 0f, 95f), Role = JobRole.Tank, PartySlot = 2 };
        var boss = new EncounterActor { EntityId = 900UL, DataId = 0x4A30u, PositionYalms = new Vector3(100f, 0f, 85f), IsHostile = true };
        var helper = new EncounterActor { EntityId = 999UL, DataId = 0u, PositionYalms = new Vector3(100f, 0f, 85f), IsHostile = false };

        // MT 在 t=10.0 获得头标，ST 错峰在 t=13.0 获得头标。
        bait.OnEventIcon(in mt, iconId: 343u, targetEntityId: mt.EntityId, nowSec: 10.0f);
        bait.OnEventIcon(in st, iconId: 343u, targetEntityId: st.EntityId, nowSec: 13.0f);

        var world = new EncounterWorldView
        {
            NowSec = 13.1f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, mt, st],
            Actors = [self, mt, st, boss, helper],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        // Update 不应将 IconSourceDataId == 0 的条目绑死到 PrimaryBoss.EntityId。
        bait.Update(in world);
        var sinkBefore = new RecordingMechanicSink();
        bait.Emit(in world, sinkBefore);
        Assert.Equal(2, sinkBefore.Hazards.Count);
        Assert.All(sinkBefore.CombatHints, h => Assert.Equal(boss.EntityId, h.SourceEntityId));

        // 匿名 Helper 结算 MT 的 45661u ActionEffect 时应精确清除 MT 条目并保留错峰的 ST 条目。
        bait.OnEventCast(in helper, new ActorCastInfo { ActionId = 45661u, TargetEntityId = mt.EntityId }, nowSec: 15.6f);
        var sinkMid = new RecordingMechanicSink();
        bait.Emit(in world, sinkMid);
        var remaining = Assert.Single(sinkMid.Hazards);
        Assert.Equal(st.EntityId, remaining.OwnerEntityId);

        // 匿名 Helper 对 ST 发起 CastStarted 时应合并而非重复生成条目。
        bait.OnCastStarted(in helper, new ActorCastInfo { ActionId = 45661u, TargetEntityId = st.EntityId, EndSec = 18.2f }, nowSec: 17.7f);
        var sinkMerged = new RecordingMechanicSink();
        bait.Emit(in world, sinkMerged);
        var merged = Assert.Single(sinkMerged.Hazards);
        Assert.Equal(18.2f, merged.EndSec, precision: 2);
    }

    [Fact]
    public void BaitAwayComponent_ReversesTankToBossTetherAndDeduplicatesSameTarget()
    {
        var module = new TestEncounterModule();
        var bait = new BaitAwayComponent(
            module, HazardShape.Rect, param1: 50f, param2: 4f,
            actionId: 51001u, tetherId: 84u, isTankBuster: false, defaultDurationSec: 5.0f);

        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(100f, 0f, 110f), Role = JobRole.MagicDps, PartySlot = 0 };
        var tank = new EncounterActor { EntityId = TankId, PositionYalms = new Vector3(100f, 0f, 90f), Role = JobRole.Tank, PartySlot = 1 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };

        // 模拟连线先以 stub（PartySlot=-1）从 Tank 指向 Boss，随后再同目标重复触发。
        var stubTank = new EncounterActor { EntityId = TankId };
        bait.OnTethered(in stubTank, new ActorTetherEvent { TargetEntityId = boss.EntityId, TetherId = 84u }, nowSec: 10.0f);
        bait.OnTethered(in tank, new ActorTetherEvent { TargetEntityId = boss.EntityId, TetherId = 84u }, nowSec: 10.1f);

        var world = new EncounterWorldView
        {
            NowSec = 10.2f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, tank],
            Actors = [self, tank, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        bait.Update(in world);
        var sink = new RecordingMechanicSink();
        bait.Emit(in world, sink);

        var rect = Assert.Single(sink.Hazards);
        Assert.Equal(new Vector2(100f, 100f), rect.OriginXZ);
        Assert.Equal(tank.EntityId, rect.OwnerEntityId);
        Assert.Equal(MathF.PI, MathF.Abs(rect.FacingRad), precision: 3);
    }

    [Fact]
    public void WildChargeComponent_UsesPrimaryBossOriginWhenHeadmarkerActorEqualsTarget()
    {
        var module = new TestEncounterModule();
        var charge = new WildChargeComponent(module, actionId: 52001u, halfWidthYalms: 4f, lengthYalms: 50f, iconId: 101u);

        var self = new EncounterActor { EntityId = SelfId, PositionYalms = new Vector3(100f, 0f, 100f), Role = JobRole.Tank, PartySlot = 0 };
        var target = new EncounterActor { EntityId = 202UL, PositionYalms = new Vector3(100f, 0f, 120f), Role = JobRole.Healer, PartySlot = 1 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };

        charge.OnEventIcon(in target, iconId: 101u, targetEntityId: target.EntityId, nowSec: 10.0f);

        var world = new EncounterWorldView
        {
            NowSec = 10.1f,
            Player = self,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [self, target],
            Actors = [self, target, boss],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        var sink = new RecordingMechanicSink();
        charge.Emit(in world, sink);

        var goal = Assert.Single(sink.Goals);
        // 坦克应站在 Boss (100,100) 与目标 (100,120) 之间 40% 位置 (100,108)，绝不是目标脚下 (100,122.5)。
        Assert.Equal(100f, goal.TargetXZ.X, precision: 3);
        Assert.Equal(108f, goal.TargetXZ.Y, precision: 3);
    }
}
