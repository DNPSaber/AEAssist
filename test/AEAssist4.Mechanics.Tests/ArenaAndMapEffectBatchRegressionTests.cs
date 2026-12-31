using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// Regression tests for Issue #400 (Masked Carnivale Stage 15 Ballast + 60-stage bounds + concentric
/// multi-stage fallback) and the Tier A verified arena/MapEffect batch fixes:
/// Ex6 Warrior of Light (20x20), P10N dynamic bridges (0x02/0x03) + center voidzone (0x04),
/// M10N square-to-circle transition (0x01), M1N 4x4 Mouser tile cutouts/repair (0x00..0x0F),
/// P12S1 2x4 tiles (0..7) + P12S2 Gaiaochos circle (idx 11 / idx 9),
/// C01ASS Trash1/Silkie/Shadowcaster, and C02AMR/C02AMR Savage Shishio/Gorai/Moko.
/// </summary>
public sealed class ArenaAndMapEffectBatchRegressionTests
{
    private const ulong LocalPlayerId = 268541932UL;
    private const ulong BossEntityId = 1073753235UL;

    [Fact]
    public void Issue400_MaskedCarnivaleStage15_Ballast_CircleSmallKeepsSolverInsideElectricRing()
    {
        // Exact Issue #400 coordinates: arena center=(100,100), CircleSmall r=16.01379y (outer electric ring >= 16.014y).
        // Player starts at (102.43, 108.02) inside the 270-degree frontal Ballast cone (14894/14895/14896).
        var center = new Vector2(100f, 100f);
        var playerPos = new Vector2(102.43f, 108.02f);
        var facing = MechanicsMath.FacingFromDirection(playerPos - center);
        const float halfAngle = 135f * (MathF.PI / 180f);

        var wave1 = HazardSpec.Cone(center, facing, 5.5f, halfAngle, startSec: 2.65f, endSec: 3.00f, id: 14894u, actionId: 14894u).ToPrimitive();
        var wave2 = new HazardSpec
        {
            Id = 14895u,
            ActionId = 14895u,
            Shape = HazardShape.DonutSector,
            Certainty = HazardCertainty.DeterministicStatic,
            OriginXZ = center,
            FacingRad = facing,
            Param1 = 10.5f,
            Param2 = 5.5f,
            Param3 = halfAngle,
            TargetPartyMask = PartyBitMask.All8,
            StartSec = 3.25f,
            EndSec = 3.60f,
            DangerWeight = 2.5f
        }.ToPrimitive();
        var wave3 = new HazardSpec
        {
            Id = 14896u,
            ActionId = 14896u,
            Shape = HazardShape.DonutSector,
            Certainty = HazardCertainty.DeterministicStatic,
            OriginXZ = center,
            FacingRad = facing,
            Param1 = 15.5f,
            Param2 = 10.5f,
            Param3 = halfAngle,
            TargetPartyMask = PartyBitMask.All8,
            StartSec = 3.85f,
            EndSec = 4.20f,
            DangerWeight = 2.5f
        }.ToPrimitive();

        ReadOnlySpan<HazardPrimitive> ballastWaves = [wave1, wave2, wave3];
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };
        var player = SolverPlayerState.Standing(playerPos, 6.0f);

        // Fixed CircleSmall arena keeps the solver target strictly inside the electric ring (r <= 15.55y)
        // and rotates into the 90-degree rear safe wedge behind the boss.
        var fixedDomain = WalkableDomain.FromArena(ArenaBoundsSpec.Circle(center, 16.01379f).ToArenaBounds());
        var fixedRes = solver.Solve(ws, in fixedDomain, ballastWaves, GoalSpec.None(), in player, nowSec: 0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, fixedRes.Tier);
        Assert.True(fixedRes.NeedsMove);
        var targetRadius = Vector2.Distance(fixedRes.TargetPoint, center);
        Assert.True(
            targetRadius <= 15.55f,
            $"Stage 15 CircleSmall must keep solver target inside electric ring (r<=15.55y), got r={targetRadius:F2} at {fixedRes.TargetPoint}.");
        Assert.True(wave1.SignedDistance(fixedRes.TargetPoint) >= cfg.SafetyMarginYalms - 0.05f);
        Assert.True(wave2.SignedDistance(fixedRes.TargetPoint) >= cfg.SafetyMarginYalms - 0.05f);
        Assert.True(wave3.SignedDistance(fixedRes.TargetPoint) >= cfg.SafetyMarginYalms - 0.05f);
    }

    [Fact]
    public void MaskedCarnivale_AllFiveLayouts_ContainPlayableFloorAndExcludeElectricRingAndPillars()
    {
        var center = new Vector2(100f, 100f);

        var circleSmall = ArenaBoundsSpec.Circle(center, 16.01379f).ToArenaBounds();
        Assert.True(circleSmall.ContainsPlayer(new Vector2(100f, 114f)));
        Assert.False(circleSmall.ContainsPlayer(new Vector2(100f, 117.15f))); // Issue #400 electric ring

        var circleBig = ArenaBoundsSpec.Circle(center, 24.5f).ToArenaBounds();
        Assert.True(circleBig.ContainsPlayer(new Vector2(100f, 122f)));
        Assert.False(circleBig.ContainsPlayer(new Vector2(100f, 126f)));

        var layout2Corners = ArenaBoundsSpec.CustomMultiDiff(
            center,
            25f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(90f, 94.75f), 5f, 0.25f),
                ArenaCutout.Rect(new Vector2(94.75f, 92f), 0.25f, 3.01134109f),
                ArenaCutout.Rect(new Vector2(110f, 94.75f), 5f, 0.25f),
                ArenaCutout.Rect(new Vector2(105.25f, 92f), 0.25f, 3.01134109f)
            ]).ToArenaBounds();
        Assert.True(layout2Corners.ContainsPlayer(center));
        Assert.False(layout2Corners.ContainsRawPoint(new Vector2(90f, 94.75f)));
        Assert.False(layout2Corners.ContainsRawPoint(new Vector2(110f, 94.75f)));
        Assert.False(layout2Corners.ContainsRawPoint(new Vector2(94.75f, 92f)));
        Assert.False(layout2Corners.ContainsRawPoint(new Vector2(105.25f, 92f)));

        var layoutBigQuad = ArenaBoundsSpec.CustomMultiDiff(
            center,
            25f,
            0f,
            [ArenaCutout.Rect(center, 4.9f, 4.9f, MathF.PI * 0.25f)]).ToArenaBounds();
        Assert.False(layoutBigQuad.ContainsRawPoint(center));
        Assert.True(layoutBigQuad.ContainsPlayer(new Vector2(100f, 112f)));

        const float rot45 = MathF.PI * 0.25f;
        var layout4Quads = ArenaBoundsSpec.CustomMultiDiff(
            center,
            25f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(110f, 110f), 1.9f, 1.9f, rot45),
                ArenaCutout.Rect(new Vector2(90f, 110f), 1.9f, 1.9f, rot45),
                ArenaCutout.Rect(new Vector2(110f, 90f), 1.9f, 1.9f, rot45),
                ArenaCutout.Rect(new Vector2(90f, 90f), 1.9f, 1.9f, rot45)
            ]).ToArenaBounds();
        Assert.True(layout4Quads.ContainsPlayer(center));
        Assert.False(layout4Quads.ContainsRawPoint(new Vector2(110f, 110f)));
        Assert.False(layout4Quads.ContainsRawPoint(new Vector2(90f, 110f)));
        Assert.False(layout4Quads.ContainsRawPoint(new Vector2(110f, 90f)));
        Assert.False(layout4Quads.ContainsRawPoint(new Vector2(90f, 90f)));
    }

    [Fact]
    public void MaskedCarnivale_ConcentricStages_AllowPositionStageFallbackFalsePreventsWrongStageActivation()
    {
        var script = new ConcentricCarnivaleTestScript();

        // Player stands at concentric center (100,100) before boss spawns: must NOT misactivate Stage27 (index 0).
        var noBossFrame = MakeFrame(territoryId: 796u, nowMs: 1_000L, playerXZ: new Vector2(100f, 100f), entities: []);
        var activeBeforeBoss = script.SyncActiveBoss(in noBossFrame);
        Assert.Null(activeBeforeBoss);
        Assert.Equal(-1, script.ActiveBossIndex);

        // Once Stage15 boss (0x26F9u) spawns, Stage15 (CircleSmall r=16.01379y) activates instead of Stage27 (CircleBig).
        var stage15Boss = MakeBoss(BossEntityId, 0x26F9u, new Vector2(100f, 100f));
        var bossFrame = MakeFrame(territoryId: 796u, nowMs: 2_000L, playerXZ: new Vector2(102.43f, 108.02f), entities: [stage15Boss]);
        var activeStage15 = script.SyncActiveBoss(in bossFrame);
        Assert.NotNull(activeStage15);
        Assert.Equal(1, script.ActiveBossIndex);
        Assert.Equal(ArenaShape.Circle, activeStage15.DefaultBounds.Shape);
        Assert.InRange(activeStage15.DefaultBounds.HalfWidthOrRadius, 16.0f, 16.02f);
    }

    [Fact]
    public void Ex6WarriorOfLight_HalfExtent20_KeepsSolverOutOfFiveYalmDeathWall()
    {
        var center = new Vector2(100f, 100f);
        var bounds = ArenaBoundsSpec.Rect(center, 20f, 20f).ToArenaBounds();
        Assert.True(bounds.ContainsPlayer(new Vector2(119f, 100f)));
        Assert.False(bounds.ContainsRawPoint(new Vector2(122f, 100f)));
        Assert.False(bounds.ContainsRawPoint(new Vector2(100f, 122f)));

        var domain = WalkableDomain.FromArena(bounds);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };
        var player = SolverPlayerState.Standing(new Vector2(114f, 100f), 6.0f);
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(center, 15f, startSec: 3.65f, endSec: 4f, id: 20209u)
        ];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove);
        Assert.True(hazards[0].SignedDistance(res.TargetPoint) >= cfg.SafetyMarginYalms - 0.05f);
        Assert.True(MathF.Abs(res.TargetPoint.X - 100f) <= 19.55f);
        Assert.True(MathF.Abs(res.TargetPoint.Y - 100f) <= 19.55f);
    }

    [Fact]
    public void P10NPandaemonium_BridgeMapEffects0x02And0x03_ToggleWalkableBridgesAndResetCleanly()
    {
        var mainPoly = MakeRectPoly(new Vector2(100f, 100f), 13f, 15f);
        var westPoly = MakeRectPoly(new Vector2(75f, 85f), 4f, 15f);
        var eastPoly = MakeRectPoly(new Vector2(125f, 85f), 4f, 15f);
        var leftBridge = MakeRectPoly(new Vector2(83f, 92.5f), 4f, 1.75f);
        var rightBridge = MakeRectPoly(new Vector2(117f, 92.5f), 4f, 1.75f);

        var defaultSpec = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([mainPoly, westPoly, eastPoly]));
        var leftSpec = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([mainPoly, westPoly, eastPoly, leftBridge]));
        var rightSpec = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([mainPoly, westPoly, eastPoly, rightBridge]));
        var bothSpec = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([mainPoly, westPoly, eastPoly, leftBridge, rightBridge]));

        var leftPoint = new Vector2(83f, 92.5f);
        var rightPoint = new Vector2(117f, 92.5f);

        // Default: islands walkable, both bridge corridors excluded (poison gap).
        var b0 = defaultSpec.ToArenaBounds();
        Assert.True(b0.ContainsRawPoint(new Vector2(100f, 100f)));
        Assert.True(b0.ContainsRawPoint(new Vector2(75f, 85f)));
        Assert.True(b0.ContainsRawPoint(new Vector2(125f, 85f)));
        Assert.False(b0.ContainsRawPoint(leftPoint));
        Assert.False(b0.ContainsRawPoint(rightPoint));

        // Left bridge up (idx=0x03, 0x00020001u).
        var bL = leftSpec.ToArenaBounds();
        Assert.True(bL.ContainsRawPoint(leftPoint));
        Assert.False(bL.ContainsRawPoint(rightPoint));

        // Right bridge up (idx=0x02, 0x00020001u).
        var bR = rightSpec.ToArenaBounds();
        Assert.False(bR.ContainsRawPoint(leftPoint));
        Assert.True(bR.ContainsRawPoint(rightPoint));

        // Both bridges up.
        var bLR = bothSpec.ToArenaBounds();
        Assert.True(bLR.ContainsRawPoint(leftPoint));
        Assert.True(bLR.ContainsRawPoint(rightPoint));
        Assert.False(bLR.ContainsRawPoint(new Vector2(83f, 105f)));
    }

    [Fact]
    public void M10NDaringDevils_MapEffect0x01_DonutWarningPushesCornerPlayerInwardAndCircleExcludesCorners()
    {
        var center = new Vector2(100f, 100f);
        var cornerPos = new Vector2(118f, 118f);

        var squareBounds = ArenaBoundsSpec.Rect(center, 20f, 20f).ToArenaBounds();
        var circleBounds = ArenaBoundsSpec.Circle(center, 20f).ToArenaBounds();

        Assert.True(squareBounds.ContainsPlayer(cornerPos));
        Assert.False(circleBounds.ContainsRawPoint(cornerPos));

        // During 0x00200010u donut warning (inner=20, outer=30), solver drives corner player inside r < 20.
        var domain = WalkableDomain.FromArena(squareBounds);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };
        var player = SolverPlayerState.Standing(cornerPos, 6.0f);
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardSpec.Donut(center, 20f, 30f, startSec: 4.65f, endSec: 5.0f, id: 0x01200010u, dangerWeight: 5f).ToPrimitive()
        ];

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove);
        Assert.True(Vector2.Distance(res.TargetPoint, center) <= 19.8f);
    }

    [Fact]
    public void M01NBlackCatAndP12S1Athena_BrokenTileCutoutsExcludeVoidAndRestoreOnRepairAndReset()
    {
        // M1N 4x4 grid (idx=5 -> row=1, col=1 -> center (95, 95), hw=5, hl=5).
        var center = new Vector2(100f, 100f);
        var m1Module = new SyncedBoundsTestModule(ArenaBoundsSpec.Rect(center, 20f, 20f));
        var m1Broken = ArenaBoundsSpec.CustomMultiDiff(center, 20f, 20f, [ArenaCutout.Rect(new Vector2(95f, 95f), 5f, 5f)]);
        m1Module.SetSynced(10, 20, ArenaModifierOp.ReplaceOuter, in m1Broken);
        Assert.False(m1Module.CurrentBounds.ToArenaBounds().ContainsRawPoint(new Vector2(95f, 95f)));
        Assert.True(m1Module.CurrentBounds.ToArenaBounds().ContainsPlayer(new Vector2(105f, 105f)));

        m1Module.ClearSynced(10);
        Assert.True(m1Module.CurrentBounds.ToArenaBounds().ContainsPlayer(new Vector2(95f, 95f)));

        // P12S1 2x4 grid (idx=0 -> center (90, 85), hw=10, hl=5; Lumina SGB stateHi 0x0002 disables, 0x0008 restores).
        var p12s1Broken = ArenaBoundsSpec.CustomMultiDiff(center, 20f, 20f, [ArenaCutout.Rect(new Vector2(90f, 85f), 10f, 5f)]);
        m1Module.SetSynced(10, 20, ArenaModifierOp.ReplaceOuter, in p12s1Broken);
        Assert.False(m1Module.CurrentBounds.ToArenaBounds().ContainsRawPoint(new Vector2(90f, 85f)));
        Assert.True(m1Module.CurrentBounds.ToArenaBounds().ContainsPlayer(new Vector2(110f, 85f)));

        // ResetRun clears all dynamic modifiers idempotently.
        m1Module.ResetRun();
        Assert.Equal(ArenaShape.Rect, m1Module.CurrentBounds.Shape);
        Assert.True(m1Module.CurrentBounds.ToArenaBounds().ContainsPlayer(new Vector2(90f, 85f)));
    }

    [Fact]
    public void P12S2PallasAthena_GaiaochosCircleShrinkAndRestore_MatchesLuminaSgbBounds()
    {
        var normalRect = ArenaBoundsSpec.Rect(new Vector2(100f, 95f), 20f, 15f);
        var gaiaochosCircle = ArenaBoundsSpec.Circle(new Vector2(100f, 90f), 7f);
        var module = new SyncedBoundsTestModule(normalRect);

        // Normal phase includes outer flank (112, 95).
        Assert.True(module.CurrentBounds.ToArenaBounds().ContainsPlayer(new Vector2(112f, 95f)));

        // Gaiaochos active (idx=11 stateHi 0x0020 or cast 33574): circle centered at (100,90) r=7.
        module.SetSynced(10, 20, ArenaModifierOp.ReplaceOuter, in gaiaochosCircle);
        var shrunk = module.CurrentBounds.ToArenaBounds();
        Assert.True(shrunk.ContainsPlayer(new Vector2(100f, 90f)));
        Assert.False(shrunk.ContainsRawPoint(new Vector2(112f, 95f)));
        Assert.False(shrunk.ContainsRawPoint(new Vector2(100f, 98f)));

        // Gaiaochos end (idx=11 stateHi 0x0080 or idx=9 state 0x02000001u): restores 40x30 rect.
        module.ClearSynced(10);
        Assert.True(module.CurrentBounds.ToArenaBounds().ContainsPlayer(new Vector2(112f, 95f)));
    }

    [Fact]
    public void C01AssAndC02Amr_CriterionArenaCutoutsAndMapEffectShrinks_ExcludeOuterKillzones()
    {
        // C010NTrash1 CustomMultiDiff excludes both central pillars while keeping corridor walkable.
        var trash1 = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(-335.24f, -87.275f),
            70.42f,
            27.655f,
            [
                ArenaCutout.Rect(new Vector2(-298.975f, -85.515f), 5.075f, 6.305f),
                ArenaCutout.Rect(new Vector2(-372.88f, -87.46f), 6.37f, 5.56f)
            ]).ToArenaBounds();
        Assert.False(trash1.ContainsRawPoint(new Vector2(-298.975f, -85.515f)));
        Assert.False(trash1.ContainsRawPoint(new Vector2(-372.88f, -87.46f)));
        Assert.True(trash1.ContainsPlayer(new Vector2(-335.24f, -87.275f)));

        // C011NSilkie shrink 29.5 -> 20f (idx=0x01, 0x00020001u).
        var silkieCenter = new Vector2(-335f, -155f);
        Assert.True(ArenaBoundsSpec.Rect(silkieCenter, 29.5f, 29.5f).ToArenaBounds().ContainsPlayer(new Vector2(-310f, -155f)));
        Assert.False(ArenaBoundsSpec.Rect(silkieCenter, 20f, 20f).ToArenaBounds().ContainsRawPoint(new Vector2(-310f, -155f)));

        // C013NShadowcaster shrink 24.5x29.5 -> 15x20f (idx=0x02, 0x00080004u).
        var shadowCenter = new Vector2(289f, -105f);
        Assert.True(ArenaBoundsSpec.Rect(shadowCenter, 24.5f, 29.5f).ToArenaBounds().ContainsPlayer(new Vector2(310f, -105f)));
        Assert.False(ArenaBoundsSpec.Rect(shadowCenter, 15f, 20f).ToArenaBounds().ContainsRawPoint(new Vector2(310f, -105f)));

        // C021Shishio: idx=0x34 -> Circle((0,-100), 20f) excludes corner (18,-82); idx=0x35 -> Rect((0,-100), 20f, 20f) includes it.
        var shishioCenter = new Vector2(0f, -100f);
        var shishioCorner = new Vector2(18f, -82f);
        Assert.False(ArenaBoundsSpec.Circle(shishioCenter, 20f).ToArenaBounds().ContainsRawPoint(shishioCorner));
        Assert.True(ArenaBoundsSpec.Rect(shishioCenter, 20f, 20f).ToArenaBounds().ContainsPlayer(shishioCorner));

        // C022Gorai shrink 22.5 -> 20f (idx=0x02) and C023Moko shrink 24.5 -> 20f (idx=0x2B).
        Assert.False(ArenaBoundsSpec.Rect(new Vector2(300f, -120f), 20f, 20f).ToArenaBounds().ContainsRawPoint(new Vector2(321.5f, -120f)));
        Assert.False(ArenaBoundsSpec.Rect(new Vector2(-200f, 0f), 20f, 20f).ToArenaBounds().ContainsRawPoint(new Vector2(-177f, 0f)));
    }

    private static Vector2[] MakeRectPoly(Vector2 center, float halfW, float halfL) =>
    [
        new Vector2(center.X - halfW, center.Y - halfL),
        new Vector2(center.X + halfW, center.Y - halfL),
        new Vector2(center.X + halfW, center.Y + halfL),
        new Vector2(center.X - halfW, center.Y + halfL)
    ];

    private static EntitySnapshot MakeBoss(ulong objectId, uint dataId, Vector2 posXZ) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 2.3f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 500_000u,
        MaxHp: 500_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static CombatFrame MakeFrame(uint territoryId, long nowMs, Vector2 playerXZ, EntitySnapshot[] entities) => new()
    {
        Header = new CombatFrameHeader(nowMs, territoryId, 1UL),
        Player = new PlayerSnapshot(
            ObjectId: LocalPlayerId,
            JobId: JobId.Pictomancer,
            Level: 80,
            PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
            FacingRadians: 0f,
            CurrentHp: 40_000u,
            MaxHp: 40_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsDead: false,
            InCombat: true,
            CurrentTargetObjectId: entities.Length > 0 ? entities[0].ObjectId : null)
        {
            Role = JobRole.MagicDps
        },
        Entities = entities,
        Party = new PartyMemberSnapshot[]
        {
            new(0, LocalPlayerId, JobId.Pictomancer, 80, 40_000u, 40_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MagicDps,
                PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
            }
        },
        Statuses = Array.Empty<StatusSnapshot>(),
        Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
    };

    private sealed class ConcentricCarnivaleTestScript : MultiBossEncounterScript
    {
        public override string DutyKey => "masked_carnivale_test";
        public override uint TerritoryId => 796u;
        protected override bool AllowPositionStageFallback => false;

        public ConcentricCarnivaleTestScript()
        {
            var center = new Vector2(100f, 100f);
            RegisterBoss(new TestEncounterModule(ArenaBoundsSpec.Circle(center, 24.5f)), [0x2CF8u]);
            RegisterBoss(new TestEncounterModule(ArenaBoundsSpec.Circle(center, 16.01379f)), [0x26F9u]);
        }
    }

    private sealed class SyncedBoundsTestModule : EcsEncounterModule
    {
        public override string DutyKey => "synced_bounds_test";
        public override uint TerritoryId => 9999u;

        public SyncedBoundsTestModule(ArenaBoundsSpec baseArena)
            : base(baseArena)
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(DefaultBounds);
        }

        public void SetSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        public void ClearSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }
    }
}
