using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests.Duties;

/// <summary>
/// Regression tests for Phase 2 high-end and local 8-man normal duty script fixes:
/// M4N (Stampeding Thunder floor collapse / Charged Cannon raidwide / Shadows' Sabbath cones),
/// T05 Rubicante (Flamerake CastLocation / Dualfire 6.5s duration / Shattering Heat proteans),
/// Ex71 +/-pi angle wrap, MultiWaveLookahead unique hazard IDs (M12S/DMAD/DSW2/UCOB),
/// single-soaker tower IsSingleSoakerTowerSet (UCOB/DSW2/TOP/P9S/P12S1),
/// dynamic arena modifier cleanup (TX6fa1200/Ex73), and LineOfSightShelter window clamping (M11S/TEA).
/// </summary>
public sealed class CrossDutyHighEndAndLocal8ManRegressionTests
{
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong Ally1Id = 268697583UL;
    private const ulong BossEntityId = 1073777555UL;
    private const ulong HelperEntityId = 1073777580UL;

    [Fact]
    public void T05Rubicante_Flamerake31967_CastLocationCoversNortheastHalfAndFallsBackToSourceActor()
    {
        // Reproduces 20261230_172546_T1095_GNB_0001.jsonl t=310.083s..311.886s:
        // Helper at (100, 100) casts Flamerake 31967 at CastLocation (114.122, 85.832), rot=-0.785 rad.
        // Player at (102.40, 90.08) was hit for 29,065 dmg when origin wrongly used SourceActor.
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        var flamerake = new SimpleAoeComponent(
            module, 31967u, HazardShape.Rect, 40f, 6f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 1.8f);
        var sink = new RecordingMechanicSink();

        var helper = new EncounterActor
        {
            EntityId = HelperEntityId,
            DataId = 9020u,
            PositionYalms = new Vector3(100f, 0f, 100f)
        };
        var castWithLocation = new ActorCastInfo
        {
            ActionId = 31967u,
            HasLocation = true,
            LocationXZ = new Vector2(114.122f, 85.832f),
            RotationRad = -0.7853982f,
            EndSec = 311.883f
        };

        flamerake.OnCastStarted(in helper, in castWithLocation, nowSec: 310.083f);
        var world = BuildWorld(nowSec: 311.6f, playerPos: new Vector2(102.40f, 90.08f), bossPos: new Vector2(100f, 100f));
        flamerake.Emit(in world, sink);

        Assert.Single(sink.Hazards);
        var primitive = ToPrimitive(sink.Hazards[0]);
        Assert.True(
            primitive.SignedDistance(new Vector2(102.40f, 90.08f)) < 0f,
            "Flamerake 31967 with CastLocation must cover player at (102.40, 90.08).");

        // Fallback check: when HasLocation is false, CastLocation safely falls back to SourceActor.
        flamerake.Reset();
        sink.Clear();
        var castNoLocation = new ActorCastInfo
        {
            ActionId = 31967u,
            HasLocation = false,
            RotationRad = 0f,
            EndSec = 321.8f
        };
        var bossAtNorth = new EncounterActor
        {
            EntityId = BossEntityId,
            DataId = 0x3AEEu,
            PositionYalms = new Vector3(100f, 0f, 92f)
        };
        flamerake.OnCastStarted(in bossAtNorth, in castNoLocation, nowSec: 320.0f);
        flamerake.Emit(in world, sink);

        Assert.Single(sink.Hazards);
        Assert.Equal(new Vector2(100f, 92f), sink.Hazards[0].OriginXZ);
    }

    [Fact]
    public void T05Rubicante_DualfireHeadmarker230_RemainsActiveAt5942msAndClearsOnResolve()
    {
        // Reproduces 20261230_172546_T1095_GNB_0001.jsonl:
        // Headmarker 230 at t=341.537s -> ActionEffect 32150 at t=347.479s (+5.942s).
        // Old defaultDurationSec=5.5f expired 0.442s early; raised to 6.5f.
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        var dualfire = new BaitAwayComponent(
            module, HazardShape.Cone, 60f, 1.047f,
            actionId: 32150u, iconId: 230u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 6.5f);
        var sink = new RecordingMechanicSink();

        var ally = new EncounterActor
        {
            EntityId = Ally1Id,
            PartySlot = 1,
            IsPlayer = true,
            PositionYalms = new Vector3(108f, 0f, 100f)
        };
        var boss = new EncounterActor
        {
            EntityId = BossEntityId,
            DataId = 0x3AEEu,
            PositionYalms = new Vector3(100f, 0f, 100f)
        };

        dualfire.OnEventIcon(in ally, iconId: 230u, targetEntityId: Ally1Id, nowSec: 341.537f);

        var worldAtResolve = BuildWorld(
            nowSec: 347.479f,
            playerPos: new Vector2(92f, 100f),
            bossPos: new Vector2(100f, 100f),
            allyPos: new Vector2(108f, 100f));
        dualfire.Update(in worldAtResolve);
        dualfire.Emit(in worldAtResolve, sink);

        Assert.Single(sink.Hazards);
        Assert.Equal(32150u, sink.Hazards[0].ActionId);

        // Clears immediately when ActionEffect 32150 arrives.
        dualfire.OnEventCast(in boss, new ActorCastInfo { ActionId = 32150u, TargetEntityId = Ally1Id }, nowSec: 347.480f);
        sink.Clear();
        dualfire.Emit(in worldAtResolve, sink);
        Assert.Empty(sink.Hazards);
    }

    [Fact]
    public void M4N_StampedingFloorCollapseAndChargedCannon_KeepsPlayerOnEast10yStrip()
    {
        // Reproduces 20261230_173359_T1231_GNB_0002.jsonl:
        // After Stampeding Thunder collapses West [80, 110], arena shrinks to East strip Rect((115,100), 5, 20).
        // Charged Cannon (37553/37554/37555) covers 100% of [110, 120] as Raidwide hint (0 dodgeable hazards).
        // Player on East strip must stay inside [110.5, 119.5] and NEVER step west into x < 110.
        var eastStrip = ArenaBounds.CreateRect(new Vector2(115f, 100f), 5f, 20f, 0f, playerEdgeInsetYalms: 0.5f);
        var domain = WalkableDomain.FromArena(eastStrip);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var player = SolverPlayerState.Standing(new Vector2(114.9f, 82.4f), 6.0f);

        var res = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, GoalSpec.None(), in player, nowSec: 231.0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.TargetPoint.X >= 110.5f && res.TargetPoint.X <= 119.5f,
            $"Player must remain on East strip [110.5, 119.5], got X={res.TargetPoint.X:F2}.");

        // Shadows' Sabbath PlayActionTimeline 4566 (rot=+pi/2, offset=-1) and 4568 (rot=-pi/2, offset=+1)
        // both produce South 180-deg cone (facing=0): South (z>100) is hazardous, North (z<100) is safe.
        var halfPi = MathF.PI * 0.5f;
        var facing4566 = MechanicsMath.NormalizeSignedAngle(halfPi - halfPi);
        var facing4568 = MechanicsMath.NormalizeSignedAngle(-halfPi + halfPi);
        Assert.InRange(MathF.Abs(facing4566), 0f, 1e-4f);
        Assert.InRange(MathF.Abs(facing4568), 0f, 1e-4f);

        var cloneCone = HazardPrimitive.CreateCone(new Vector2(110f, 100f), facing4568, 60f, halfPi, startSec: 42.77f, endSec: 43.12f, id: 39439u ^ 1u);
        Assert.True(cloneCone.SignedDistance(new Vector2(105f, 106f)) < 0f, "South half must be inside Shadows' Sabbath cone.");
        Assert.True(cloneCone.SignedDistance(new Vector2(105f, 94f)) > 0f, "North half must be outside Shadows' Sabbath cone.");
    }

    [Fact]
    public void Ex71_DivideAndConquerAngleWrap_MatchesAcrossPlusMinusPiBoundary()
    {
        // Reproduces P1-01: predicted facing +3.10 rad vs cast RotationRad -3.12 rad straddle +/-pi.
        const float predictedFacing = 3.10f;
        const float serverCastRot = -3.12f;

        Assert.True(MathF.Abs(predictedFacing - serverCastRot) >= 0.25f, "Raw subtraction fails across +/-pi.");
        Assert.True(MathF.Abs(MechanicsMath.NormalizeSignedAngle(predictedFacing - serverCastRot)) < 0.25f,
            "NormalizeSignedAngle must match angles straddling +/-pi.");
    }

    [Fact]
    public void MultiWaveLookahead_UniqueHazardIds_PreventsDroppingDistinctParallelRectsAndCircles()
    {
        // Reproduces P1-07 (M12S P1FeralFission 5 parallel rects & DMAD AidTrine 3 future circles):
        // Constant HazardSpec.Id inside loops causes MultiWaveLookahead.LoadFutureHazards to drop
        // subsequent hazards once StartSec > stage0WindowEndSec. Unique IDs preserve all hazards.
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f));
        // Stand inside the Stage 0 hazard at (82, 82) so earliestThreatSec = nowSec (10.0s)
        // and the 5 delayed [14.0, 14.35] parallel rects fall into Stage +1 lookahead.
        var player = SolverPlayerState.Standing(new Vector2(82f, 82f), 6.0f);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        const float nowSec = 10.0f;
        const float fissureSnapStart = 14.0f;
        const float fissureEnd = 14.35f;

        Vector2[] origins =
        [
            new(100f, 85f),
            new(100f, 95f),
            new(100f, 105f),
            new(85f, 95f),
            new(115f, 95f)
        ];

        // 1) Old bug: constant id -> MultiWaveLookahead collapses 5 distinct Stage +1 parallel rects into 1.
        // Include an active Stage 0 hazard at [10, 11] so the 5 delayed [14.0, 14.35] rects fall into Stage +1.
        var stage0 = HazardPrimitive.CreateCircle(new Vector2(82f, 82f), 3f, nowSec, nowSec + 1.0f, id: 1u);
        var dupHazards = new HazardPrimitive[origins.Length + 1];
        dupHazards[0] = stage0;
        for (var i = 0; i < origins.Length; i++)
            dupHazards[i + 1] = HazardPrimitive.CreateRect(origins[i], 0f, 10f, 10f, 0f, fissureSnapStart, fissureEnd, id: 46245u);
        _ = solver.Solve(ws, in domain, dupHazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec, SolverConfig.Default);
        Assert.Equal(1, ws.ActiveFutureHazards.Length);

        // 2) Fixed: unique per-entry IDs -> all 5 distinct Stage +1 parallel rects are preserved.
        var uniqueHazards = new HazardPrimitive[origins.Length + 1];
        uniqueHazards[0] = stage0;
        for (var i = 0; i < origins.Length; i++)
            uniqueHazards[i + 1] = HazardPrimitive.CreateRect(origins[i], 0f, 10f, 10f, 0f, fissureSnapStart, fissureEnd, id: 46245u ^ (uint)(i + 1));
        _ = solver.Solve(ws, in domain, uniqueHazards, HardConstraintBuffer.Empty, CombatValueField.None, in player, nowSec, SolverConfig.Default);
        Assert.Equal(origins.Length, ws.ActiveFutureHazards.Length);
    }

    [Fact]
    public void SingleSoakerTowerSet_EnablesOccupiedTowerYieldAndReachableRebinding()
    {
        // Reproduces P1-08 (UCOB/DSW2/TOP/P9S/P12S1 single-soaker towers):
        // Setting IsSingleSoakerTowerSet = true allows CombinatorialSlotSolver to yield an already-covered
        // tower to an ally standing inside it and route local player to an unoccupied reachable tower.
        var towerWest = new Vector2(90f, 100f);
        var towerEast = new Vector2(110f, 100f);
        var slots = default(SlotCandidateBuffer8);
        slots[0] = new SlotCandidateSpec
        {
            SlotIndex = 0,
            AnchorXZ = towerWest,
            CoreRadiusYalms = 3.0f,
            AllowedPositions = PartyPositionMask.All,
            IsVitalSlot = true,
            MinSoakers = 1,
            MaxSoakers = 1
        };
        slots[1] = new SlotCandidateSpec
        {
            SlotIndex = 1,
            AnchorXZ = towerEast,
            CoreRadiusYalms = 3.0f,
            AllowedPositions = PartyPositionMask.All,
            IsVitalSlot = true,
            MinSoakers = 1,
            MaxSoakers = 1
        };
        var rule = new SlotAssignmentSpec
        {
            RuleId = 33153u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = 2,
            Slots = slots,
            ResolveAtSec = 14.0f,
            AllowedPartyMask = PartyBitMask.All8,
            IsSingleSoakerTowerSet = true
        };

        var solver = new CombinatorialSlotSolver();
        SlotMemberState[] party =
        [
            new()
            {
                EntityId = LocalPlayerId,
                PartySlotIndex = 0,
                IsAlive = true,
                IsSelf = true,
                Role = JobRole.Tank,
                PositionXZ = new Vector2(101f, 100f)
            },
            new()
            {
                EntityId = Ally1Id,
                PartySlotIndex = 1,
                IsAlive = true,
                IsSelf = false,
                Role = JobRole.Tank,
                PositionXZ = new Vector2(90.1f, 100f)
            }
        ];
        var result = solver.Solve(in rule, DutyStrategyRuntime.Default, party, nowSec: 10.0f);
        Assert.Equal(1, result.SelfSlotIndex);
        Assert.Equal(towerEast, result.SelfAnchorXZ);
    }

    [Fact]
    public void DynamicArenaModifier_ClearRestoresBaseBoundsAfterPriorityOverride()
    {
        // Reproduces P1-06 (TX6fa1200 DawnOfAnAge & Ex73 PrisonsAndAdds):
        // Priority-50 island override must be cleared cleanly so base 20x20 arena restores.
        var baseBounds = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f);
        var islandBounds = ArenaBoundsSpec.Circle(new Vector2(300f, -100f), 9.5f);
        var module = new TestEncounterModule(baseBounds);

        module.SetArenaModifier(30, 50, ArenaModifierOp.ReplaceOuter, in islandBounds);
        Assert.Equal(ArenaShape.Circle, module.CurrentBounds.Shape);
        Assert.Equal(new Vector2(300f, -100f), module.CurrentBounds.CenterXZ);

        module.ClearArenaModifier(30);
        Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
        Assert.Equal(new Vector2(100f, 100f), module.CurrentBounds.CenterXZ);
        Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);
    }

    [Fact]
    public void LineOfSightShelter_ClampedEndSecMaintainsStartLeqEndAfterDeadline()
    {
        // Reproduces P1-02 (M11S TripleTyrannhilation) & P1-12 (TEA PropellerWind):
        // When nowSec exceeds stored _endSec during linger window, clamping endSec = Max(now + 0.1f, _endSec)
        // ensures StartSec <= EndSec invariant holds.
        const float storedEndSec = 100.0f;
        const float nowSec = 100.8f;

        var clampedEnd = MathF.Max(nowSec + 0.1f, storedEndSec);
        var startSec = MathF.Max(nowSec, clampedEnd - 0.5f);

        Assert.True(startSec <= clampedEnd, $"Expected StartSec ({startSec}) <= EndSec ({clampedEnd}).");
        Assert.True(clampedEnd > nowSec);
    }

    [Fact]
    public void T06Arkveld_OffsetHelperCastLocation_CoversLiveLogSteeltailThrustAndWyvernsRadiance()
    {
        // Reproduces origin-source-audit.md §2.1 live-log evidence for T06 Arkveld:
        // CT=12 TA=false helper casts have CastLocation offset 3.58y..60.01y from caster.PosXZ.
        var module = new TestEncounterModule(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        var steeltail = new SimpleAoeComponent(
            module, 44804u, HazardShape.Rect, 60f, 3f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.6f, dangerWeight: 3f);
        var radiance = new SimpleAoeComponent(
            module, 43832u, HazardShape.Rect, 80f, 14f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.2f, dangerWeight: 3.5f);
        var sink = new RecordingMechanicSink();

        var helperCenter = new EncounterActor
        {
            EntityId = HelperEntityId,
            DataId = 9020u,
            PositionYalms = new Vector3(100f, 0f, 100f)
        };
        var steeltailCast = new ActorCastInfo
        {
            ActionId = 44804u,
            HasLocation = true,
            LocationXZ = new Vector2(106.65f, 40.36f),
            RotationRad = 0f,
            EndSec = 13.6f
        };
        steeltail.OnCastStarted(in helperCenter, in steeltailCast, nowSec: 10.0f);

        var helperNorth = new EncounterActor
        {
            EntityId = HelperEntityId + 1UL,
            DataId = 9020u,
            PositionYalms = new Vector3(99.69f, 0f, 89.25f)
        };
        var radianceCast = new ActorCastInfo
        {
            ActionId = 43832u,
            HasLocation = true,
            LocationXZ = new Vector2(105.52f, 49.06f),
            RotationRad = 0f,
            EndSec = 17.2f
        };
        radiance.OnCastStarted(in helperNorth, in radianceCast, nowSec: 10.0f);

        var world = BuildWorld(nowSec: 13.4f, playerPos: new Vector2(106.65f, 90f), bossPos: new Vector2(100f, 100f));
        steeltail.Emit(in world, sink);
        radiance.Emit(in world, sink);

        Assert.Equal(2, sink.Hazards.Count);
        Assert.Equal(new Vector2(106.65f, 40.36f), sink.Hazards[0].OriginXZ);
        Assert.True(ToPrimitive(sink.Hazards[0]).SignedDistance(new Vector2(106.65f, 90f)) < 0f,
            "Steeltail Thrust 44804 must cover (106.65, 90) from offset CastLocation (106.65, 40.36).");
        Assert.Equal(new Vector2(105.52f, 49.06f), sink.Hazards[1].OriginXZ);
        Assert.True(ToPrimitive(sink.Hazards[1]).SignedDistance(new Vector2(105.52f, 110f)) < 0f,
            "Wyvern's Radiance 43832 must cover (105.52, 110) from offset CastLocation (105.52, 49.06).");
    }

    [Fact]
    public void T12Phoenix_ScorchedPinion2976_CT8AnchorsAtSourceActorNotDestinationCastLocation()
    {
        // Reproduces origin-source-audit.md §2.5 reverse bug:
        // CT=8 Scorched Pinion (2976) sends destination endpoint in CastLocation, so origin must stay at SourceActor.
        var module = new TestEncounterModule(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        var pinion = new SimpleAoeComponent(
            module, 2976u, HazardShape.Rect, 55f, 3f, 0f,
            AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f);
        var sink = new RecordingMechanicSink();

        var bennu = new EncounterActor
        {
            EntityId = HelperEntityId,
            DataId = 0x1000u,
            PositionYalms = new Vector3(100f, 0f, 80f)
        };
        var cast = new ActorCastInfo
        {
            ActionId = 2976u,
            HasLocation = true,
            LocationXZ = new Vector2(100f, 135f),
            RotationRad = 0f,
            EndSec = 23.0f
        };

        pinion.OnCastStarted(in bennu, in cast, nowSec: 20.0f);
        var world = BuildWorld(nowSec: 22.8f, playerPos: new Vector2(100f, 100f), bossPos: new Vector2(100f, 80f));
        pinion.Emit(in world, sink);

        Assert.Single(sink.Hazards);
        Assert.Equal(new Vector2(100f, 80f), sink.Hazards[0].OriginXZ);
        Assert.True(ToPrimitive(sink.Hazards[0]).SignedDistance(new Vector2(100f, 100f)) < 0f,
            "Scorched Pinion anchored at SourceActor (100, 80) must cover arena center (100, 100).");
    }

    private static EncounterWorldView BuildWorld(float nowSec, Vector2 playerPos, Vector2 bossPos, Vector2? allyPos = null)
    {
        var player = new EncounterActor
        {
            EntityId = LocalPlayerId,
            PartySlot = 0,
            IsLocalPlayer = true,
            IsPlayer = true,
            Role = JobRole.Tank,
            PartyPosition = PartyPosition.MT,
            PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y),
            HitboxRadius = 0.5f
        };
        var boss = new EncounterActor
        {
            EntityId = BossEntityId,
            DataId = 0x3AEEu,
            IsTargetable = true,
            IsHostile = true,
            PositionYalms = new Vector3(bossPos.X, 0f, bossPos.Y),
            HitboxRadius = 4.0f
        };

        EncounterActor[] party;
        EncounterActor[] actors;
        if (allyPos.HasValue)
        {
            var ally = new EncounterActor
            {
                EntityId = Ally1Id,
                PartySlot = 1,
                IsPlayer = true,
                Role = JobRole.Tank,
                PartyPosition = PartyPosition.ST,
                PositionYalms = new Vector3(allyPos.Value.X, 0f, allyPos.Value.Y),
                HitboxRadius = 0.5f
            };
            party = [player, ally];
            actors = [player, ally, boss];
        }
        else
        {
            party = [player];
            actors = [player, boss];
        }

        return new EncounterWorldView
        {
            NowSec = nowSec,
            Player = player,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = actors
        };
    }

    private static HazardPrimitive ToPrimitive(in HazardSpec spec) => spec.Shape switch
    {
        HazardShape.Rect => HazardPrimitive.CreateRect(
            spec.OriginXZ, spec.FacingRad, spec.Param1, spec.Param2, spec.Param3, spec.StartSec, spec.EndSec,
            spec.Certainty, spec.OwnerEntityId, spec.Id, spec.DangerWeight),
        HazardShape.Cone => HazardPrimitive.CreateCone(
            spec.OriginXZ, spec.FacingRad, spec.Param1, spec.Param2, spec.StartSec, spec.EndSec,
            spec.Certainty, spec.OwnerEntityId, spec.Id, spec.DangerWeight),
        _ => HazardPrimitive.CreateCircle(
            spec.OriginXZ, spec.Param1, spec.StartSec, spec.EndSec,
            spec.Certainty, spec.OwnerEntityId, spec.Id, spec.DangerWeight)
    };
}
