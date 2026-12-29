using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>声明式阶段编排规划器与软预站位价值场业务行为测试。</summary>
[Collection(AllocationMeasurementCollection.Name)]
public sealed class PhaseChoreographyAndSoftValueTests
{
    private static void AssertVecClose(Vector2 expected, Vector2 actual, float eps = 0.05f)
    {
        Assert.True(
            Vector2.Distance(expected, actual) <= eps,
            $"Expected {expected}, got {actual} (dist={Vector2.Distance(expected, actual):F4}).");
    }

    private static DutyStrategyRuntime BuildSingleCueRuntime(
        StrategyChoreographyCueDto cue,
        string strategyId = "default",
        DutyWaymarksDocument? waymarks = null)
    {
        var profile = new DutyStrategyProfile
        {
            DutyKey = "test_duty",
            StrategyId = strategyId,
            DisplayName = strategyId,
            Choreography = [cue]
        };
        var catalog = new DutyStrategyCatalog([profile]);
        return catalog.CreateRuntime(new DutyStrategySelection { StrategyId = strategyId }, waymarks);
    }

    [Fact]
    public void PhaseChoreographyPlanner_ResolvesAllFiveReferenceFrames()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 25f);
        var domain = WalkableDomain.FromArena(arena);
        var waymarks = new DutyWaymarksDocument
        {
            DutyKey = "test_duty",
            MapId = 1u,
            Presets =
            [
                new DutyWaymarkPreset
                {
                    MapId = 1u,
                    StrategyId = "default",
                    Marks = new Dictionary<string, WaymarkPointDto>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["A"] = new() { X = 0f, Y = 0f, Z = -10f }
                    }
                }
            ]
        };

        // 1. ArenaWorld
        var rtWorld = BuildSingleCueRuntime(new StrategyChoreographyCueDto
        {
            Id = "world_spot",
            ResolveOffsetMs = 10000,
            PreMoveLeadMs = 6000,
            HardCommitLeadMs = 1800,
            Assignments =
            [
                new ChoreographyRoleAssignmentDto
                {
                    Roles = ["D1"],
                    Anchor = new ChoreographyAnchorDto { Frame = "ArenaWorld", X = 3f, Z = -7f, ToleranceYalms = 1.0f }
                }
            ]
        }, waymarks: waymarks);

        var evalWorld = PhaseChoreographyPlanner.Evaluate(rtWorld, new PhaseChoreographyInput
        {
            CombatElapsedMs = 5000,
            LocalPartyPosition = PartyPosition.D1,
            PlayerXZ = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6f
        }, in domain, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(ChoreographyStage.SoftDrift, evalWorld.Stage);
        AssertVecClose(new Vector2(3f, -7f), evalWorld.ResolvedAnchorXZ);

        // 2. ArenaCenter (clockwise 90 deg from TrueNorth (0,-1) => East (+1,0))
        var rtCenter = BuildSingleCueRuntime(new StrategyChoreographyCueDto
        {
            Id = "center_east",
            ResolveOffsetMs = 10000,
            PreMoveLeadMs = 6000,
            HardCommitLeadMs = 1800,
            Assignments =
            [
                new ChoreographyRoleAssignmentDto
                {
                    Roles = ["Melee"],
                    Anchor = new ChoreographyAnchorDto { Frame = "ArenaCenter", RadiusYalms = 8f, ClockwiseDeg = 90f, X = 1f, Z = 2f }
                }
            ]
        }, waymarks: waymarks);

        var evalCenter = PhaseChoreographyPlanner.Evaluate(rtCenter, new PhaseChoreographyInput
        {
            CombatElapsedMs = 5000,
            LocalPartyPosition = PartyPosition.D1,
            ArenaCenterXZ = new Vector2(100f, 100f),
            PlayerXZ = new Vector2(100f, 100f),
            MoveSpeedYalmsPerSec = 6f
        }, WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(100f, 100f), 25f)), ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(ChoreographyStage.SoftDrift, evalCenter.Stage);
        AssertVecClose(new Vector2(109f, 102f), evalCenter.ResolvedAnchorXZ);

        // 3. Waymark (A at (0,-10), offset Z=+2 => (0,-8))
        var rtWaymark = BuildSingleCueRuntime(new StrategyChoreographyCueDto
        {
            Id = "wm_a",
            ResolveOffsetMs = 10000,
            PreMoveLeadMs = 6000,
            HardCommitLeadMs = 1800,
            Assignments =
            [
                new ChoreographyRoleAssignmentDto
                {
                    Roles = ["D1"],
                    Anchor = new ChoreographyAnchorDto { Frame = "Waymark", Waymark = "A", Z = 2f }
                }
            ]
        }, waymarks: waymarks);

        var evalWaymark = PhaseChoreographyPlanner.Evaluate(rtWaymark, new PhaseChoreographyInput
        {
            CombatElapsedMs = 5000,
            LocalPartyPosition = PartyPosition.D1,
            PlayerXZ = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6f
        }, in domain, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(ChoreographyStage.SoftDrift, evalWaymark.Stage);
        AssertVecClose(new Vector2(0f, -8f), evalWaymark.ResolvedAnchorXZ);

        // 4. TargetTrueNorth with HitboxOffsetYalms tracking off-center boss
        var rtTargetNorth = BuildSingleCueRuntime(new StrategyChoreographyCueDto
        {
            Id = "target_tn",
            ResolveOffsetMs = 10000,
            PreMoveLeadMs = 6000,
            HardCommitLeadMs = 1800,
            Assignments =
            [
                new ChoreographyRoleAssignmentDto
                {
                    Roles = ["D1"],
                    Anchor = new ChoreographyAnchorDto { Frame = "TargetTrueNorth", HitboxOffsetYalms = 2.0f, ClockwiseDeg = 180f }
                }
            ]
        });

        var evalTargetNorth = PhaseChoreographyPlanner.Evaluate(rtTargetNorth, new PhaseChoreographyInput
        {
            CombatElapsedMs = 5000,
            LocalPartyPosition = PartyPosition.D1,
            HasTarget = true,
            TargetXZ = new Vector2(4f, -3f),
            TargetHitboxRadiusYalms = 3.0f,
            TargetFacingRad = MathF.PI * 0.5f, // facing East should NOT affect TargetTrueNorth
            PlayerXZ = new Vector2(4f, -3f),
            MoveSpeedYalmsPerSec = 6f
        }, in domain, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(ChoreographyStage.SoftDrift, evalTargetNorth.Stage);
        // TrueNorth South = (0, +1), effRadius = 3.0 + 2.0 = 5.0
        AssertVecClose(new Vector2(4f, 2f), evalTargetNorth.ResolvedAnchorXZ);

        // 5. TargetRelative rotating with boss facing (facing East (+1,0), CW 90 => South (0,+1))
        var rtTargetRel = BuildSingleCueRuntime(new StrategyChoreographyCueDto
        {
            Id = "target_rel",
            ResolveOffsetMs = 10000,
            PreMoveLeadMs = 6000,
            HardCommitLeadMs = 1800,
            Assignments =
            [
                new ChoreographyRoleAssignmentDto
                {
                    Roles = ["D1"],
                    Anchor = new ChoreographyAnchorDto { Frame = "TargetRelative", HitboxOffsetYalms = 1.5f, ClockwiseDeg = 90f }
                }
            ]
        });

        var evalTargetRel = PhaseChoreographyPlanner.Evaluate(rtTargetRel, new PhaseChoreographyInput
        {
            CombatElapsedMs = 5000,
            LocalPartyPosition = PartyPosition.D1,
            HasTarget = true,
            TargetXZ = new Vector2(2f, 1f),
            TargetHitboxRadiusYalms = 3.0f,
            TargetFacingRad = MathF.PI * 0.5f, // facing East (sin=1, cos=0)
            PlayerXZ = new Vector2(2f, 1f),
            MoveSpeedYalmsPerSec = 6f
        }, in domain, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(ChoreographyStage.SoftDrift, evalTargetRel.Stage);
        // refNorth = (1, 0), refEast = (0, 1), CW 90 = (0, 1), effRadius = 4.5 => (2, 5.5)
        AssertVecClose(new Vector2(2f, 5.5f), evalTargetRel.ResolvedAnchorXZ);
    }

    [Fact]
    public void StrategySelection_Game8VsCnPugResolvesDistinctD1SpotsAndWaymarks()
    {
        var waymarks = new DutyWaymarksDocument
        {
            DutyKey = "raid_test",
            MapId = 42u,
            Presets =
            [
                new DutyWaymarkPreset
                {
                    MapId = 42u,
                    StrategyId = "game8",
                    Marks = new Dictionary<string, WaymarkPointDto>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["1"] = new() { X = -8f, Z = 8f }
                    }
                },
                new DutyWaymarkPreset
                {
                    MapId = 42u,
                    StrategyId = "cn-pug",
                    Marks = new Dictionary<string, WaymarkPointDto>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["1"] = new() { X = 8f, Z = 8f }
                    }
                }
            ]
        };

        var game8 = new DutyStrategyProfile
        {
            StrategyId = "game8",
            Choreography =
            [
                new StrategyChoreographyCueDto
                {
                    Id = "p1_spread",
                    PhaseId = "p1",
                    ResolveOffsetMs = 10000,
                    PreMoveLeadMs = 6000,
                    HardCommitLeadMs = 1800,
                    Assignments =
                    [
                        new ChoreographyRoleAssignmentDto
                        {
                            Roles = ["D1"],
                            Anchor = new ChoreographyAnchorDto { Frame = "Waymark", Waymark = "1" }
                        }
                    ]
                }
            ]
        };

        var cnPug = new DutyStrategyProfile
        {
            StrategyId = "cn-pug",
            Choreography =
            [
                new StrategyChoreographyCueDto
                {
                    Id = "p1_spread",
                    PhaseId = "p1",
                    ResolveOffsetMs = 10000,
                    PreMoveLeadMs = 6000,
                    HardCommitLeadMs = 1800,
                    Assignments =
                    [
                        new ChoreographyRoleAssignmentDto
                        {
                            Roles = ["D1"],
                            Anchor = new ChoreographyAnchorDto { Frame = "Waymark", Waymark = "1" }
                        }
                    ]
                }
            ]
        };

        var catalog = new DutyStrategyCatalog([game8, cnPug]);
        var rtGame8 = catalog.CreateRuntime(new DutyStrategySelection { StrategyId = "game8" }, waymarks);
        var rtCnPug = catalog.CreateRuntime(new DutyStrategySelection { StrategyId = "cn-pug" }, waymarks);

        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var input = new PhaseChoreographyInput
        {
            TimelinePhaseId = "p1",
            TimelinePhaseElapsedMs = 5000,
            LocalPartyPosition = PartyPosition.D1,
            PlayerXZ = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6f
        };

        var resGame8 = PhaseChoreographyPlanner.Evaluate(rtGame8, in input, in domain, ReadOnlySpan<HazardPrimitive>.Empty);
        var resCnPug = PhaseChoreographyPlanner.Evaluate(rtCnPug, in input, in domain, ReadOnlySpan<HazardPrimitive>.Empty);

        AssertVecClose(new Vector2(-8f, 8f), resGame8.ResolvedAnchorXZ);
        AssertVecClose(new Vector2(8f, 8f), resCnPug.ResolvedAnchorXZ);
        Assert.NotEqual(resGame8.ResolvedAnchorXZ, resCnPug.ResolvedAnchorXZ);
    }

    [Fact]
    public void SoftDrift_MeleeHugsMaxMeleeRingWithoutDroppingUptime()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // Boss at (0,0) hitbox 3.0 -> melee max range 6.0y. Player North (0,-4.5). Soft anchor 14y SW.
        var swAnchor = Vector2.Normalize(new Vector2(-1f, 1f)) * 14f;
        var combat = CombatValueField.CreateMelee(Vector2.Zero, targetHitboxRadiusYalms: 3.0f)
            .WithSoftDriftZone(4u, swAnchor, radiusYalms: 1.2f, slopeWeight: 3.2f);
        var player = SolverPlayerState.Standing(new Vector2(0f, -4.5f), 6.0f);

        var res = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in combat, in player, nowSec: 0f, in cfg);

        Assert.True(combat.IsWithinAttackRange(res.TargetPoint), $"Melee must stay in attack range, got {res.TargetPoint} (r={res.TargetPoint.Length():F2}).");
        Assert.True(res.TargetPoint.X < -1.0f && res.TargetPoint.Y > 1.0f, $"Expected melee to drift SW along ring, got {res.TargetPoint}.");
        Assert.True(res.TargetPoint.Length() <= 6.02f && res.TargetPoint.Length() >= 5.0f, $"Expected melee near max ring (~5.85y), got r={res.TargetPoint.Length():F2}.");
        Assert.True(Vector2.Distance(res.TargetPoint, swAnchor) > 5.0f, "Melee must NOT leave attack ring to 14y during SoftDrift.");
    }

    [Fact]
    public void SoftDrift_CasterHoldsHardcastAndGlidesOneStepInSlidecastWindow()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;
        var anchor = new Vector2(14f, 0f);

        // Mid-hardcast (not slidecast): must stay put (L0Stay, MovePermittedNow = false, 0 interrupt).
        var hardcastCombat = CombatValueField.CreateCaster(
            Vector2.Zero, targetHitboxRadiusYalms: 2.0f, isCasting: true, remainingCastSec: 1.8f, slidecastReachYalms: 0f)
            .WithSoftDriftZone(4u, anchor, radiusYalms: 1.2f, slopeWeight: 3.2f);
        var hardcastPlayer = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 1.8f,
            SlidecastWindowActive = false
        };

        var resHold = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in hardcastCombat, in hardcastPlayer, nowSec: 0f, in cfg);
        Assert.Equal(SolveTier.L0Stay, resHold.Tier);
        Assert.False(resHold.MovePermittedNow);
        Assert.False(resHold.MustInterruptCast);

        // Slidecast window: glides 1 slidecast-capped step toward anchor.
        solver.ResetHysteresis();
        var slideCombat = CombatValueField.CreateCaster(
            Vector2.Zero, targetHitboxRadiusYalms: 2.0f, isCasting: true, remainingCastSec: 0.35f, slidecastReachYalms: 2.0f)
            .WithSoftDriftZone(4u, anchor, radiusYalms: 1.2f, slopeWeight: 3.2f);
        var slidePlayer = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            IsCasting = true,
            RemainingCastSec = 0.35f,
            SlidecastWindowActive = true
        };

        var resSlide = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in slideCombat, in slidePlayer, nowSec: 0f, in cfg);
        Assert.True(resSlide.TargetPoint.X > 1.0f && resSlide.TargetPoint.X <= 2.05f,
            $"Expected 1 slidecast step toward +X anchor, got {resSlide.TargetPoint}.");
        Assert.False(resSlide.MustInterruptCast);
    }

    [Fact]
    public void SoftDrift_BlackMageStaysInsideLeyLinesUntilHardCommit()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;
        var anchor = new Vector2(14f, 0f);

        var zones = SpatialValueZoneSet.Empty;
        var anchorZone = SpatialValueZone.CreateCircle(
            1u, Vector2.Zero, radiusYalms: 2.85f, leaveCliffPenalty: 50.0f,
            ZonePriorityLayer.SelfAnchor,
            ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.IntersectActiveHazards,
            boundarySampleCount: 12);
        zones.TryAdd(in anchorZone);
        var combat = CombatValueField.CreateCaster(
            Vector2.Zero, targetHitboxRadiusYalms: 2.0f, isCasting: false, remainingCastSec: 0f, slidecastReachYalms: 0f,
            valueZones: zones)
            .WithSoftDriftZone(4u, anchor, radiusYalms: 1.2f, slopeWeight: 3.2f);
        var player = new SolverPlayerState
        {
            Position = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            ValueZones = zones
        };

        var res = solver.Solve(ws, in domain, ReadOnlySpan<HazardPrimitive>.Empty, HardConstraintBuffer.Empty, in combat, in player, nowSec: 0f, in cfg);
        Assert.True(res.TargetPoint.Length() <= 2.85f + 0.05f,
            $"BLM must remain inside Ley Lines during SoftDrift, got {res.TargetPoint} (r={res.TargetPoint.Length():F2}).");
    }

    [Fact]
    public void PhaseChoreographyPlanner_YieldsToDynamicSlotHandoffActionAndCoveringHazard()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var rt = BuildSingleCueRuntime(new StrategyChoreographyCueDto
        {
            Id = "handoff_cue",
            ResolveOffsetMs = 10000,
            PreMoveLeadMs = 6000,
            HardCommitLeadMs = 1800,
            YieldOnDynamicSlot = true,
            HandoffActionIds = [777u],
            Assignments =
            [
                new ChoreographyRoleAssignmentDto
                {
                    Roles = ["D1"],
                    Anchor = new ChoreographyAnchorDto { Frame = "ArenaWorld", X = 5f, Z = 0f }
                }
            ]
        });

        var baseInput = new PhaseChoreographyInput
        {
            CombatElapsedMs = 5000,
            LocalPartyPosition = PartyPosition.D1,
            PlayerXZ = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6f,
            SafetyMarginYalms = 0.25f
        };

        // 1. Dynamic slot active
        var dynRes = PhaseChoreographyPlanner.Evaluate(rt, baseInput with { HasDynamicSlotOrGoal = true }, in domain, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(ChoreographyStage.YieldedToRuntimeSensor, dynRes.Stage);

        // 2. Handoff action ID present
        ReadOnlySpan<HazardPrimitive> handoffHazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-15f, -15f), 2f, startSec: 0f, endSec: 5f, id: 777u)
        ];
        var actionRes = PhaseChoreographyPlanner.Evaluate(rt, in baseInput, in domain, handoffHazards);
        Assert.Equal(ChoreographyStage.YieldedToRuntimeSensor, actionRes.Stage);

        // 3. Active hazard covering anchor
        ReadOnlySpan<HazardPrimitive> coveringHazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(5f, 0f), 3f, startSec: 0f, endSec: 5f, id: 999u)
        ];
        var hazardRes = PhaseChoreographyPlanner.Evaluate(rt, in baseInput, in domain, coveringHazards);
        Assert.Equal(ChoreographyStage.YieldedToRuntimeSensor, hazardRes.Stage);

        // 4. Handoff action ID matched via activeActionIds even when HazardPrimitive.Id carries an instance offset (ActionId + i)
        ReadOnlySpan<HazardPrimitive> offsetIdHazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-15f, -15f), 2f, startSec: 0f, endSec: 5f, id: 777u + 3u)
        ];
        ReadOnlySpan<uint> activeActionIds = [777u];
        var metaActionRes = PhaseChoreographyPlanner.Evaluate(rt, in baseInput, in domain, offsetIdHazards, activeActionIds);
        Assert.Equal(ChoreographyStage.YieldedToRuntimeSensor, metaActionRes.Stage);

        // 5. Active/imminent Stillness (NoMovement/Pyretic) immediately yields even inside HardCommit window
        var stillnessHardCommit = baseInput with
        {
            CombatElapsedMs = 9000,
            IsStillnessActiveOrImminent = true
        };
        var stillnessRes = PhaseChoreographyPlanner.Evaluate(rt, in stillnessHardCommit, in domain, ReadOnlySpan<HazardPrimitive>.Empty);
        Assert.Equal(ChoreographyStage.YieldedToRuntimeSensor, stillnessRes.Stage);
    }

    [Fact]
    public void DutyDataCatalog_ValidateAllAssetsCatchesInvalidWaymarkAndReversedLeads()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"aeassist_choreo_val_{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(tempDir, "global", "duties"));
        Directory.CreateDirectory(Path.Combine(tempDir, "duties", "bad_duty"));
        try
        {
            File.WriteAllText(Path.Combine(tempDir, "global", "duties", "manifest.json"), """
                {
                  "schemaVersion": 1,
                  "dutiesFile": "global/duties/metadata.json",
                  "entries": [
                    {
                      "dutyKey": "bad_duty",
                      "territoryId": 9999,
                      "strategiesFile": "duties/bad_duty/strategies.json",
                      "waymarksFile": "duties/bad_duty/waymarks.json"
                    }
                  ]
                }
                """);
            File.WriteAllText(Path.Combine(tempDir, "global", "duties", "metadata.json"), """
                { "schemaVersion": 1, "duties": [ { "dutyKey": "bad_duty", "territoryId": 9999, "name": "BadDuty" } ] }
                """);
            File.WriteAllText(Path.Combine(tempDir, "duties", "bad_duty", "waymarks.json"), """
                {
                  "schemaVersion": 1,
                  "dutyKey": "bad_duty",
                  "mapId": 1,
                  "presets": [ { "mapId": 1, "strategyId": "s1", "marks": { "A": { "x": 0, "y": 0, "z": -5 } } } ]
                }
                """);
            File.WriteAllText(Path.Combine(tempDir, "duties", "bad_duty", "strategies.json"), """
                {
                  "schemaVersion": 1,
                  "dutyKey": "bad_duty",
                  "strategies": [
                    {
                      "dutyKey": "bad_duty",
                      "strategyId": "s1",
                      "choreography": [
                        {
                          "id": "bad_cue",
                          "resolveOffsetMs": 10000,
                          "preMoveLeadMs": 2000,
                          "hardCommitLeadMs": 5000,
                          "assignments": [
                            { "roles": ["D1"], "anchor": { "frame": "Waymark", "waymark": "Z" } }
                          ]
                        }
                      ]
                    }
                  ]
                }
                """);

            var catalog = new DutyDataCatalog();
            Assert.True(catalog.LoadFromDirectory(tempDir).IsSuccess);
            var report = catalog.ValidateAllAssets();
            Assert.False(report.IsSuccess);
            Assert.Contains(report.Errors, e => e.Contains("hardCommitLeadMs", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(report.Errors, e => e.Contains("missing waymark 'Z'", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void PhaseChoreographyPlanner_SteadyStateEvaluateAllocatesZeroBytes()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 25f));
        var rt = BuildSingleCueRuntime(new StrategyChoreographyCueDto
        {
            Id = "alloc_cue",
            PhaseId = "p1",
            ResolveOffsetMs = 10000,
            PreMoveLeadMs = 6000,
            HardCommitLeadMs = 1800,
            Assignments =
            [
                new ChoreographyRoleAssignmentDto
                {
                    Roles = ["D1"],
                    Anchor = new ChoreographyAnchorDto { Frame = "TargetTrueNorth", HitboxOffsetYalms = 2f, ClockwiseDeg = 135f }
                }
            ]
        });

        var input = new PhaseChoreographyInput
        {
            NowSec = 1f,
            TimelinePhaseId = "p1",
            TimelinePhaseElapsedMs = 5000,
            LocalPartyPosition = PartyPosition.D1,
            HasTarget = true,
            TargetXZ = Vector2.Zero,
            TargetHitboxRadiusYalms = 3f,
            PlayerXZ = new Vector2(0f, -4f),
            MoveSpeedYalmsPerSec = 6f,
            SafetyMarginYalms = 0.25f
        };

        // Warmup
        for (var i = 0; i < 64; i++)
            _ = PhaseChoreographyPlanner.Evaluate(rt, in input, in domain, ReadOnlySpan<HazardPrimitive>.Empty);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var softCount = 0;
        for (var i = 0; i < 1000; i++)
        {
            var res = PhaseChoreographyPlanner.Evaluate(rt, in input, in domain, ReadOnlySpan<HazardPrimitive>.Empty);
            if (res.Stage == ChoreographyStage.SoftDrift)
                softCount++;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(1000, softCount);
        Assert.Equal(0L, allocated);
    }
}
