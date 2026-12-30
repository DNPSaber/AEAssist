using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 4人迷宫与24人大型任务跨副本机制回归测试：
/// 覆盖断线零目标ID兜底、断线后保护窗、三桶归属与无遮挡LoS防护、多房间动态场地层级与Reset清理、
/// 超64危险上限持续毒池权重防驱逐，以及多塔/多分摊单次结算不误清其余活跃条目。
/// </summary>
public sealed class CrossDutyDungeonRegressionTests
{
    private static EncounterWorldView BuildWorld(
        EncounterModule module,
        float nowSec,
        in EncounterActor self,
        EncounterActor[] party,
        EncounterActor[] actors,
        in EncounterActor primaryBoss,
        bool hasPrimaryBoss = true,
        ArenaBoundsSpec? arenaOverride = null) =>
        new()
        {
            NowSec = nowSec,
            Player = self,
            PlayerSlot = self.PartySlot,
            PrimaryBoss = primaryBoss,
            HasPrimaryBoss = hasPrimaryBoss,
            Party = party,
            Actors = actors,
            Arena = arenaOverride ?? module.CurrentBounds,
            RunState = module.RunState
        };

    [Fact]
    public void Pattern1_UntetheredWithZeroTargetEntityId_ClearsActiveTetherLink()
    {
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(Vector2.Zero, 25f));
        var chains = new Chains(module, tetherId: 6u, breakDistanceYalms: 18f);
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 0f), Role = JobRole.MagicDps, PartySlot = 0 };
        var partner = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(5f, 0f, 0f), Role = JobRole.Healer, PartySlot = 1 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(0f, 0f, -8f), IsHostile = true, PartySlot = -1 };

        chains.OnTethered(in self, new ActorTetherEvent { TetherId = 6u, TargetEntityId = partner.EntityId }, nowSec: 10.0f);
        var w1 = BuildWorld(module, 10.5f, in self, [self, partner], [self, partner, boss], in boss);
        chains.Update(in w1);
        var s1 = new RecordingMechanicSink();
        chains.Emit(in w1, s1);
        Assert.Single(s1.CoupledBands);

        // Runtime TetherBroken packet with BOTH TetherId == 0u and TargetEntityId == 0UL (only source.EntityId populated).
        chains.OnUntethered(in self, new ActorTetherEvent { TetherId = 0u, TargetEntityId = 0UL }, nowSec: 11.0f);
        var w2 = BuildWorld(module, 11.1f, in self, [self, partner], [self, partner, boss], in boss);
        chains.Update(in w2);
        var s2 = new RecordingMechanicSink();
        chains.Emit(in w2, s2);
        Assert.Empty(s2.CoupledBands);
    }

    [Fact]
    public void Pattern2_PostUntetherGraceWindow_PreventsPrematureWalkInBeforeImpact()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // Player stepped just outside a 4y-half-width charge lane pointing east; goal pulls back toward (6, 2.5).
        // With a 0.5s post-untether grace window intact (nowSec = 10.2, graceEnd = 10.7), the solver must hold
        // NextWaypoint outside the charge lane (SIPP wait until expiration) instead of stepping back in early.
        var playerOutside = SolverPlayerState.Standing(new Vector2(6f, 4.6f), 6.0f);
        var returnInsideLane = GoalSpec.CreatePointAnchor(new Vector2(6f, 2.5f), deadbandYalms: 0.5f, anchorWeight: 4f);

        var graceCharge = HazardPrimitive.CreateRect(Vector2.Zero, MathF.PI * 0.5f, 25f, 4f, backLengthYalms: 0f, startSec: 10.2f, endSec: 10.7f, id: 7929u);
        ReadOnlySpan<HazardPrimitive> withGrace = [graceCharge];
        var resWithGrace = solver.Solve(ws, in domain, withGrace, in returnInsideLane, in playerOutside, nowSec: 10.2f, in cfg);
        Assert.True(
            graceCharge.SignedDistance(resWithGrace.NextWaypoint) >= 0f - 1e-3f,
            $"Grace-window charge must hold NextWaypoint outside lane before impact, got next={resWithGrace.NextWaypoint} sd={graceCharge.SignedDistance(resWithGrace.NextWaypoint):F2}");

        // Without grace window (premature deletion on OnUntethered), solver steps directly back into the lane before impact.
        var resWithoutGrace = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, in returnInsideLane, in playerOutside, nowSec: 10.2f, in cfg);
        Assert.True(
            graceCharge.SignedDistance(resWithoutGrace.NextWaypoint) < 0f,
            $"Deleting hazard prematurely lets solver step back into lane at {resWithoutGrace.NextWaypoint}.");
    }

    [Fact]
    public void Pattern3_CombatHintsComponent_OwnsImminentCatastropheWithoutZeroBlockerLos()
    {
        var module = new TestEncounterModule(ArenaBoundsSpec.Rect(new Vector2(10f, 0f), 25f, 25f));
        var hintComp = new CombatHintsComponent(module, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 1074u, StatusId = 0u, Severity = 4, HintCode = "imminent_catastrophe" }
        ]);
        var sink = new RecordingMechanicSink();
        hintComp.RegisterOwnedIds(sink);
        Assert.Contains(1074u, sink.OwnedActionIds);

        var boss = new EncounterActor { EntityId = 900UL, DataId = 0x254u, PositionYalms = new Vector3(10f, 0f, 0f), IsHostile = true, PartySlot = -1 };
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(10f, 0f, 8f), Role = JobRole.MagicDps, PartySlot = 0 };
        hintComp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 1074u, EndSec = 17.0f }, nowSec: 10.0f);

        var world = BuildWorld(module, 11.0f, in self, [self], [self, boss], in boss);
        hintComp.Emit(in world, sink);

        Assert.Empty(sink.LineOfSightShelters);
        var hint = Assert.Single(sink.CombatHints);
        Assert.Equal(CombatHintKind.Raidwide, hint.Kind);
        Assert.Equal(1074u, hint.ActionOrStatusId);
    }

    [Fact]
    public void Pattern4_DynamicArenaModifiers_PreserveRoomSelectionOnCutoutClearAndRestoreBaseOnReset()
    {
        var defaultRoom = new Vector2(183f, 177f);
        var westRoom = new Vector2(-213f, 101f);
        var module = new TestEncounterModule(ArenaBoundsSpec.Rect(defaultRoom, 24.5f, 24.5f));

        // Select west room (ModId 10), then apply shrink (ModId 20) and cutouts (ModId 30).
        module.SetArenaModifier(10, 10, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(westRoom, 24.5f, 24.5f));
        module.SetArenaModifier(20, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(westRoom, 20f, 20f));
        Span<ArenaCutout> cutouts = [ArenaCutout.Rect(westRoom + new Vector2(-10f, -10f), 10f, 10f)];
        module.SetArenaModifier(30, 30, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.CustomMultiDiff(westRoom, 19.5f, 19.5f, cutouts));
        Assert.Equal(westRoom, module.CurrentBounds.CenterXZ);

        // Clearing cutouts & shrink mid-fight MUST preserve ModId 10 room selection (no ~400y teleport to defaultRoom).
        module.ClearArenaModifier(30);
        module.ClearArenaModifier(20);
        Assert.Equal(westRoom, module.CurrentBounds.CenterXZ);
        Assert.Equal(24.5f, module.CurrentBounds.HalfWidthOrRadius, precision: 2);

        // Clearing ModId 10 on Reset() restores base arena cleanly without injecting stale ReplaceOuter modifiers.
        module.ClearArenaModifier(10);
        Assert.Equal(defaultRoom, module.CurrentBounds.CenterXZ);
        Assert.Equal(24.5f, module.CurrentBounds.HalfWidthOrRadius, precision: 2);
    }

    [Fact]
    public void Pattern5_ZeroBlockerLineOfSightShelter_IsUnavoidableWhileBlockerSolvesToShadow()
    {
        var center = new Vector2(10f, 0f);
        var arena = ArenaBounds.CreateRect(center, 25f, 25f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;
        var player = SolverPlayerState.Standing(center + new Vector2(0f, 10f), 6.0f);

        // Un-guarded 0-blocker 100y radial LoS shelter turns the entire arena unavoidable.
        var zeroBlockerSpec = new LineOfSightShelterSpec
        {
            Id = 1074u,
            ActionId = 1074u,
            Mode = LineOfSightMode.Radial,
            OriginXZ = center,
            MaxRangeYalms = 100f,
            StartSec = 16.5f,
            EndSec = 17.0f,
            SafeInsideHitbox = false,
            BlockersImpassable = true,
            DangerWeight = 6f,
            TargetPartyMask = PartyBitMask.All8,
            BlockerCount = 0
        };
        var zeroBlockerLos = HazardPrimitive.CreateLineOfSight(in zeroBlockerSpec);
        ReadOnlySpan<HazardPrimitive> unblocked = [zeroBlockerLos];
        var badRes = solver.Solve(ws, in domain, unblocked, GoalSpec.None(), in player, nowSec: 11.0f, in cfg);
        Assert.Equal(SolveTier.Unavoidable, badRes.Tier);

        // With an intact boulder blocker present (e.g. Gladiator Shattering Steel / Whirling Gaol), solver finds the shadow.
        var boulders = default(LineOfSightBlockerBuffer16);
        boulders[0] = new LineOfSightBlocker(center + new Vector2(0f, 8f), 2.5f);
        var blockedSpec = new LineOfSightShelterSpec
        {
            Id = 30283u,
            ActionId = 30283u,
            Mode = LineOfSightMode.Radial,
            OriginXZ = center,
            MaxRangeYalms = 60f,
            StartSec = 16.5f,
            EndSec = 17.0f,
            SafeInsideHitbox = false,
            BlockersImpassable = true,
            DangerWeight = 6f,
            TargetPartyMask = PartyBitMask.All8,
            Blockers = boulders,
            BlockerCount = 1
        };
        var blockedLos = HazardPrimitive.CreateLineOfSight(in blockedSpec);
        ReadOnlySpan<HazardPrimitive> withBoulder = [blockedLos];
        var goodRes = solver.Solve(ws, in domain, withBoulder, GoalSpec.None(), in player, nowSec: 11.0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, goodRes.Tier);
        Assert.True(
            blockedLos.SignedDistance(goodRes.TargetPoint) >= cfg.SafetyMarginYalms - 0.05f,
            $"Expected target inside boulder LoS shadow, got {goodRes.TargetPoint} sd={blockedLos.SignedDistance(goodRes.TargetPoint):F2}");
    }

    [Fact]
    public void Pattern7_PersistentVoidzoneWeight5_Survives64HazardEvictionUnlikeLowWeight()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 22f);
        var domain = WalkableDomain.FromArena(arena);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;
        var player = SolverPlayerState.Standing(new Vector2(0f, 0f), 6.0f);

        // 64 imminent hazards around the perimeter with DangerWeight = 2.5f (saturating SolverWorkspace.MaxHazards = 64).
        var hazardsLow = new HazardPrimitive[SolverWorkspace.MaxHazards + 1];
        var hazardsHigh = new HazardPrimitive[SolverWorkspace.MaxHazards + 1];
        for (var i = 0; i < SolverWorkspace.MaxHazards; i++)
        {
            var angle = (MathF.PI * 2f * i) / SolverWorkspace.MaxHazards;
            var pos = new Vector2(MathF.Cos(angle) * 18f, MathF.Sin(angle) * 18f);
            var h = HazardPrimitive.CreateCircle(pos, 1.5f, startSec: 11.0f, endSec: 13.0f, id: (uint)(1000 + i), dangerWeight: 2.5f);
            hazardsLow[i] = h;
            hazardsHigh[i] = h;
        }

        // 65th hazard: persistent voidzone directly under the player (radius 4y, imminent startSec = 11.0 <= nowSec + 2.0).
        var lowWeightVoidzone = HazardPrimitive.CreateCircle(Vector2.Zero, 4f, startSec: 11.0f, endSec: 12.5f, id: 9001u, dangerWeight: 1.5f);
        var highWeightVoidzone = HazardPrimitive.CreateCircle(Vector2.Zero, 4f, startSec: 11.0f, endSec: 12.5f, id: 9002u, dangerWeight: 5.0f);
        hazardsLow[SolverWorkspace.MaxHazards] = lowWeightVoidzone;
        hazardsHigh[SolverWorkspace.MaxHazards] = highWeightVoidzone;

        // Low-weight (1.5f) voidzone gets evicted under >64 load -> solver fails to move out of the voidzone.
        var resLow = solver.Solve(ws, in domain, hazardsLow, GoalSpec.None(), in player, nowSec: 10.0f, in cfg);
        Assert.Equal(SolveTier.L0Stay, resLow.Tier);
        Assert.True(lowWeightVoidzone.SignedDistance(resLow.TargetPoint) < 0f);

        // High-weight (5.0f) voidzone survives eviction -> solver moves player cleanly outside radius 4y.
        var resHigh = solver.Solve(ws, in domain, hazardsHigh, GoalSpec.None(), in player, nowSec: 10.0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, resHigh.Tier);
        Assert.True(resHigh.NeedsMove);
        Assert.True(
            highWeightVoidzone.SignedDistance(resHigh.TargetPoint) >= cfg.SafetyMarginYalms - 0.05f,
            $"Weight-5 persistent voidzone must survive eviction and move player out, got {resHigh.TargetPoint} sd={highWeightVoidzone.SignedDistance(resHigh.TargetPoint):F2}");
    }

    [Fact]
    public void Pattern8_MultiTowerSingleResolve_KeepsRemainingTowerAssigned()
    {
        var solver = new CombinatorialSlotSolver();
        var towerWest = new Vector2(-10f, 0f);
        var towerEast = new Vector2(10f, 0f);

        // Party of 2 standing near west and east towers.
        SlotMemberState[] party =
        [
            new() { EntityId = 100UL, PartySlotIndex = 0, PositionXZ = new Vector2(2f, 0f), IsAlive = true, IsSelf = true, Role = JobRole.MagicDps },
            new() { EntityId = 101UL, PartySlotIndex = 1, PositionXZ = new Vector2(-9f, 0f), IsAlive = true, IsSelf = false, Role = JobRole.Tank }
        ];

        // Frame 1: both towers active.
        var slots2 = default(SlotCandidateBuffer8);
        slots2[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = towerWest, CoreRadiusYalms = 3f, MinSoakers = 1, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        slots2[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = towerEast, CoreRadiusYalms = 3f, MinSoakers = 1, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        var rule2 = new SlotAssignmentSpec
        {
            RuleId = 3524u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 2,
            Slots = slots2,
            ResolveAtSec = 27.8f,
            AllowedPartyMask = PartyBitMask.All8
        };
        var r1 = solver.Solve(in rule2, DutyStrategyRuntime.Default, party, nowSec: 10.0f);
        Assert.True(r1.SelfSlotIndex >= 0);

        // Frame 2: only west tower resolves; east tower remains active -> local player must still receive east tower goal.
        var slots1 = default(SlotCandidateBuffer8);
        slots1[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = towerEast, CoreRadiusYalms = 3f, MinSoakers = 1, AllowedPositions = PartyPositionMask.All, IsVitalSlot = true };
        var rule1 = new SlotAssignmentSpec
        {
            RuleId = 3524u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 1,
            Slots = slots1,
            ResolveAtSec = 27.8f,
            AllowedPartyMask = PartyBitMask.All8
        };
        var r2 = solver.Solve(in rule1, DutyStrategyRuntime.Default, party, nowSec: 15.0f);
        Assert.Equal(0, r2.SelfSlotIndex);
        Assert.Equal(towerEast, r2.SelfAnchorXZ);
    }

    [Fact]
    public void Wave2_CastLocationOrigin_AnchorsOffsetHelperCastsAtCastLocationAndFallsBackWhenMissing()
    {
        var module = new TestEncounterModule(ArenaBoundsSpec.Rect(new Vector2(-35f, -271f), 19.5f, 19.5f));
        // Reproduces c010trash 30630u (CT=12 TA=true) / d05aitiascope 25680u (CT=12 TA=true) / CT=10..14 offset helpers.
        var comp = new SimpleAoeComponent(
            module,
            actionId: 30630u,
            shape: HazardShape.Rect,
            param1: 40f,
            param2: 2.5f,
            param3: 0f,
            originSource: AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 5f);

        var bossPos = new Vector2(-35f, -271f);
        var offsetCastLoc = new Vector2(-54f, -261f);
        var caster = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(bossPos.X, 0f, bossPos.Y), IsHostile = true, PartySlot = -1 };
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(-35f, 0f, -265f), Role = JobRole.MagicDps, PartySlot = 0 };

        // 1. When CastLocation is present and offset from caster.PosXZ, hazard MUST anchor at CastLocation.
        comp.OnCastStarted(in caster, new ActorCastInfo
        {
            ActionId = 30630u,
            HasLocation = true,
            LocationXZ = offsetCastLoc,
            RotationRad = MathF.PI * 0.5f,
            EndSec = 15.0f
        }, nowSec: 10.0f);
        var sink1 = new RecordingMechanicSink();
        comp.Emit(BuildWorld(module, 10.5f, in self, [self], [self, caster], in caster), sink1);
        var h1 = Assert.Single(sink1.Hazards);
        Assert.Equal(offsetCastLoc, h1.OriginXZ);

        // 2. When HasLocation is false (legacy/synthetic event), CastLocation safely falls back to caster.PosXZ.
        comp.Reset();
        comp.OnCastStarted(in caster, new ActorCastInfo
        {
            ActionId = 30630u,
            HasLocation = false,
            RotationRad = MathF.PI * 0.5f,
            EndSec = 25.0f
        }, nowSec: 20.0f);
        var sink2 = new RecordingMechanicSink();
        comp.Emit(BuildWorld(module, 20.5f, in self, [self], [self, caster], in caster), sink2);
        var h2 = Assert.Single(sink2.Hazards);
        Assert.Equal(bossPos, h2.OriginXZ);
    }

    [Fact]
    public void Wave2_ChargeRectSourceActor_StillAnchorsAtCasterAndTargetsCastLocation()
    {
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(Vector2.Zero, 25f));
        // Preserved CT=8 charge rect must keep SourceActor origin at casterPos and extend toward CastLocation.
        var charge = new SimpleAoeComponent(
            module,
            actionId: 7932u,
            shape: HazardShape.Rect,
            param1: 20f,
            param2: 4f,
            param3: 0f,
            originSource: AoeOriginSource.SourceActor,
            isChargeRect: true,
            defaultDurationSec: 4.5f);

        var startPos = new Vector2(-10f, 0f);
        var endPos = new Vector2(10f, 0f);
        var caster = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(startPos.X, 0f, startPos.Y), IsHostile = true, PartySlot = -1 };
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 8f), Role = JobRole.MagicDps, PartySlot = 0 };

        charge.OnCastStarted(in caster, new ActorCastInfo
        {
            ActionId = 7932u,
            HasLocation = true,
            LocationXZ = endPos,
            RotationRad = MathF.PI * 0.5f,
            EndSec = 14.5f
        }, nowSec: 10.0f);
        var sink = new RecordingMechanicSink();
        charge.Emit(BuildWorld(module, 10.5f, in self, [self], [self, caster], in caster), sink);
        var h = Assert.Single(sink.Hazards);
        Assert.Equal(startPos, h.OriginXZ);
        Assert.Equal(20f, h.Param1, precision: 2);
    }
}
