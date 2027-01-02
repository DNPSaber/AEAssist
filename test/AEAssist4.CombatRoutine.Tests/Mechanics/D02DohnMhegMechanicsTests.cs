using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for Dohn Mheg (d02dohn_mheg, Territory 821, CFC 649):
/// exercises all 3 bosses (Aenc Thon, Griaule, Aenc Thon Lord of the Lingering Gaze) via
/// SyncActiveBoss, verifies all 4 explicit CN Lumina SimpleAoeComponent durations and origins
/// (8852=4.0s CL, 8893=3.0s CL, 13550=4.0s CL, 13551=4.0s SA), ownership across all custom
/// components, and clean ResetRun teardown.
/// </summary>
public sealed class D02DohnMhegMechanicsTests
{
    private const uint TerritoryId = 821u;
    private const uint OidBoss1 = 0x3F2u;
    private const uint OidBoss2 = 0x98Eu;
    private const uint OidBoss3 = 0xF14u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Boss1EntityId = 0x4000_0100UL;
    private const ulong Boss2EntityId = 0x4000_0200UL;
    private const ulong Boss3EntityId = 0x4000_0300UL;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");
    }

    private static EncounterScriptLoadResult LoadScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d02dohn_mheg_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d02dohn_mheg", "scripts", "D02dohnMhegEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d02dohn_mheg script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static void TryDeleteTempDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Ignore transient cleanup failures.
        }
    }

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static int FindHazardByAction(EncounterMechanicSink sink, uint actionId)
    {
        for (var i = 0; i < sink.Hazards.Length; i++)
        {
            if (sink.Hazards[i].ActionId == actionId)
                return i;
        }
        return -1;
    }

    private static PlayerSnapshot MakePlayer(Vector2 posXZ, ulong targetId) => new(
        ObjectId: SelfPlayerId,
        JobId: JobId.Bard,
        Level: 73,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 35_000u,
        MaxHp: 35_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: false,
        InCombat: true,
        CurrentTargetObjectId: targetId)
    {
        Role = JobRole.RangedDps
    };

    private static EntitySnapshot MakeBoss(ulong objectId, uint dataId, Vector3 pos) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: pos,
        HitboxRadiusYalms: 3.5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 800_000u,
        MaxHp: 800_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        ulong targetId,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = MakePlayer(playerXZ, targetId),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Bard, 73, 35_000u, 35_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.RangedDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var active = script.SyncActiveBoss(in frame);
        var world = tracker.ProcessFrame(in frame, activeModule: active);
        sink.BeginFrame(world.NowSec);
        if (active is not null)
        {
            active.Update(in world);
            active.Emit(in world, sink);
        }
        return world.NowSec;
    }

    [Fact]
    public void AllThreeBosses_ExplicitDurationsOriginsOwnershipAndReset()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Boss 1: Aenc Thon (8852=4.0s CL, 8893=3.0s CL; 8800/8840/7822/8857 owned; HM 62 owned).
            var b1Pos = new Vector3(0f, 0f, 30f);
            var b1Loc = new Vector3(8f, 0f, 36f);
            EntitySnapshot[] b1Entities = [MakeBoss(Boss1EntityId, OidBoss1, b1Pos)];
            var t1 = Step(script, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 35f), Boss1EntityId, b1Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, 8852u, 10_000L, (ushort)1, 1UL) { EffectPositionYalms = b1Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, 8893u, 10_000L, (ushort)2, 2UL) { EffectPositionYalms = b1Loc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 8800u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 8840u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 7822u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 8857u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 62u));
            var i8852 = FindHazardByAction(sink, 8852u);
            var i8893 = FindHazardByAction(sink, 8893u);
            Assert.True(i8852 >= 0 && i8893 >= 0);
            Assert.Equal(new Vector2(b1Loc.X, b1Loc.Z), sink.Hazards[i8852].Origin);
            Assert.InRange(sink.Hazards[i8852].EndSec - t1, 3.8f, 4.2f);
            Assert.Equal(new Vector2(b1Loc.X, b1Loc.Z), sink.Hazards[i8893].Origin);
            Assert.InRange(sink.Hazards[i8893].EndSec - t1, 2.8f, 3.2f);
            script.ActiveBossModule?.ResetRun();

            // Griaule: Feeding Time uses action 8899 and tether 84.
            var b2Pos = new Vector3(7.156f, 0f, -339.132f);
            EntitySnapshot[] b2Entities = [MakeBoss(Boss2EntityId, OidBoss2, b2Pos)];
            Step(script, tracker, sink, 30_000L, ref frameIdx, new Vector2(7f, -330f), Boss2EntityId, b2Entities, Array.Empty<CombatEvent>());
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 8906u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 8915u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 8899u));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 84u));
            Assert.False(ContainsId(sink.EngineOwnedTetherIds, 8899u));
            script.ActiveBossModule?.ResetRun();

            // Boss 3: Aenc Thon Lord of the Lingering Gaze (13550=4.0s CL, 13551=4.0s SA).
            var b3Pos = new Vector3(-128.5f, 0f, -244f);
            var b3Loc = new Vector3(-120f, 0f, -236f);
            EntitySnapshot[] b3Entities = [MakeBoss(Boss3EntityId, OidBoss3, b3Pos)];
            var t3 = Step(script, tracker, sink, 60_000L, ref frameIdx, new Vector2(-128.5f, -238f), Boss3EntityId, b3Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 13550u, 60_000L, (ushort)1, 3UL) { EffectPositionYalms = b3Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 13551u, 60_000L, (ushort)2, 4UL) { EffectPositionYalms = b3Loc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13547u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13548u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13552u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13952u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13953u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13732u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13708u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 15723u));
            var i13550 = FindHazardByAction(sink, 13550u);
            var i13551 = FindHazardByAction(sink, 13551u);
            Assert.True(i13550 >= 0 && i13551 >= 0);
            Assert.Equal(new Vector2(b3Loc.X, b3Loc.Z), sink.Hazards[i13550].Origin);
            Assert.InRange(sink.Hazards[i13550].EndSec - t3, 3.8f, 4.2f);
            Assert.Equal(new Vector2(b3Pos.X, b3Pos.Z), sink.Hazards[i13551].Origin);
            Assert.InRange(sink.Hazards[i13551].EndSec - t3, 3.8f, 4.2f);

            script.ActiveBossModule?.ResetRun();
            Step(script, tracker, sink, 60_100L, ref frameIdx, new Vector2(-128.5f, -238f), Boss3EntityId, b3Entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_FunambulistsFantasia_TightropeGuidesAlongBridgeWithoutCrossingChasmAndRestoresArena()
    {
        const ulong lyreEntityId = 0x4000_0400UL;
        const uint lyreDataId = 0xF63u;

        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var frameIdx = 1UL;

            var b3Pos = new Vector3(-128.5f, -144.537f, -244f);
            var lyrePos = new Vector3(-128.5f, -144.537f, -258f);
            var southSpawn = new Vector2(-128.5f, -228f);
            var lyreXZ = new Vector2(lyrePos.X, lyrePos.Z);
            Vector2[] expectedWaypoints =
            [
                new(-142.84f, -233.22f),
                new(-140.86f, -246.25f),
                new(-129.96f, -242.36f),
                new(-114.28f, -244.36f),
                new(-125.78f, -249.36f),
                new(-123.99f, -254.75f),
            ];

            EntitySnapshot[] entitiesWithLyre =
            [
                MakeBoss(Boss3EntityId, OidBoss3, b3Pos),
                new(
                    ObjectId: lyreEntityId,
                    DataId: lyreDataId,
                    Category: CombatEntityCategory.Hostile,
                    PositionYalms: lyrePos,
                    HitboxRadiusYalms: 1.5f,
                    FacingRadians: 0f,
                    IsMoving: false,
                    IsCasting: false,
                    CastActionId: null,
                    CastRemainingMs: null,
                    IsTargetable: true,
                    IsHostile: true,
                    IsDead: false,
                    InCombat: true,
                    CurrentHp: 100_000u,
                    MaxHp: 100_000u,
                    CurrentMp: 0u,
                    MaxMp: 0u,
                    CurrentTargetObjectId: null)
                {
                    ObjectKind = EntityObjectKind.BattleNpc
                }
            ];

            long nowMs = 60_000L;
            var nowSec = Step(script, tracker, sink, nowMs, ref frameIdx, southSpawn, Boss3EntityId, entitiesWithLyre,
            [
                new CombatEvent(CombatEventKind.CastFinished, Boss3EntityId, 13498u, nowMs, (ushort)1, 1UL)
            ]);

            var tightropeArena = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.ComplexPolygon, tightropeArena.Kind);
            Assert.True(tightropeArena.ContainsPlayer(southSpawn), "South spawn must remain walkable.");
            Assert.True(tightropeArena.ContainsPlayer(lyreXZ), "Liar's Lyre north platform must remain walkable.");
            Assert.False(tightropeArena.ContainsPlayer(new Vector2(-128.5f, -244f)), "Chasm center must NOT be walkable.");
            for (var w = 0; w < expectedWaypoints.Length; w++)
                Assert.True(tightropeArena.ContainsPlayer(expectedWaypoints[w]), $"Waypoint {w} {expectedWaypoints[w]} must be walkable.");

            // WalkableDomain must reject a straight-line segment across the chasm.
            var domain = WalkableDomain.FromArena(tightropeArena);
            Assert.False(WorldHintsAndEdgeLogSystem.IsSegmentSafeForTeleport(
                in domain,
                ReadOnlySpan<HazardPrimitive>.Empty,
                ReadOnlySpan<HazardPrimitive>.Empty,
                southSpawn,
                lyreXZ,
                nowSec,
                nowSec + 5f,
                margin: 0.05f,
                isBlink: false));

            // Simulate a casting Summoner crossing the entire bridge following HybridAvoidanceSolver.
            var playerPos = southSpawn;
            var solverCfg = SolverConfig.Default with { TurretModeEnabled = true };
            var reachedLyre = false;
            var sawFocusLyre = false;

            for (var step = 0; step < 650; step++)
            {
                nowMs += 30L;
                nowSec = Step(script, tracker, sink, nowMs, ref frameIdx, playerPos, lyreEntityId, entitiesWithLyre, Array.Empty<CombatEvent>());
                domain = WalkableDomain.FromArena(sink.ArenaBounds);

                var state = new SolverPlayerState
                {
                    Position = playerPos,
                    MoveSpeedYalmsPerSec = 6.0f,
                    EffectiveGcdSec = 2.5f,
                    IsCasting = true,
                    RemainingCastSec = 1.5f,
                    SlidecastWindowActive = false
                };

                var result = solver.Solve(
                    ws,
                    in domain,
                    ReadOnlySpan<HazardPrimitive>.Empty,
                    sink.Goal,
                    in state,
                    nowSec,
                    in solverCfg);

                Assert.True(sink.ArenaBounds.ContainsPlayer(playerPos), $"Step {step}: player stepped into chasm at {playerPos}.");

                if (sink.PriorityTargets.Length > 0 && sink.PriorityTargets[0].ReasonCode == "focus_liars_lyre")
                    sawFocusLyre = true;

                if (Vector2.DistanceSquared(playerPos, lyreXZ) <= 12f)
                {
                    reachedLyre = true;
                    break;
                }

                Assert.True(result.PlanNeedsMove && result.MovePermittedNow,
                    $"Step {step}: casting player stalled at {playerPos}, goal={sink.Goal.TargetPosition}, tier={result.Tier}, regime={result.Regime}.");

                var delta = result.NextWaypoint - playerPos;
                var dist = delta.Length();
                Assert.True(dist > 0.001f, $"Step {step}: solver returned zero-length step at {playerPos}.");
                var stepLen = MathF.Min(dist, 0.15f);
                playerPos += (delta / dist) * stepLen;
            }

            Assert.True(reachedLyre, $"Failed to reach Liar's Lyre; final pos={playerPos}.");
            Assert.True(sawFocusLyre, "Expected focus_liars_lyre priority target near Liar's Lyre.");

            // Knocked back / fallen to south platform from mid-bridge must reset target back to WP[0].
            nowMs += 100L;
            Step(script, tracker, sink, nowMs, ref frameIdx, expectedWaypoints[2], lyreEntityId, entitiesWithLyre, Array.Empty<CombatEvent>());
            Assert.Equal(expectedWaypoints[3], sink.Goal.TargetPosition);
            nowMs += 100L;
            Step(script, tracker, sink, nowMs, ref frameIdx, southSpawn, lyreEntityId, entitiesWithLyre, Array.Empty<CombatEvent>());
            Assert.Equal(expectedWaypoints[0], sink.Goal.TargetPosition);

            // Killing Liar's Lyre interrupts Finale (no CastFinished 15723) and must restore DefaultArena.
            EntitySnapshot[] entitiesLyreDead =
            [
                MakeBoss(Boss3EntityId, OidBoss3, b3Pos),
                entitiesWithLyre[1] with { IsDead = true, CurrentHp = 0u }
            ];
            nowMs += 100L;
            Step(script, tracker, sink, nowMs, ref frameIdx, lyreXZ, Boss3EntityId, entitiesLyreDead, Array.Empty<CombatEvent>());
            Assert.Equal(ArenaBoundsKind.Composite, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsPlayer(new Vector2(-128.5f, -244f)), "DefaultArena must restore chasm center as walkable.");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TightMandatoryPointAnchor_KeepsSolverMovingAndPassesTightToleranceToArbiter()
    {
        var anchor = new Vector2(10f, 20f);
        var playerPos = new Vector2(10.20f, 20f); // 0.20y away: inside default 0.25y deadband, outside 0.10y anchor deadband.
        var goal = GoalSpec.CreatePointAnchor(anchor, deadbandYalms: 0.10f, anchorWeight: 12f, requiresExactOccupancy: true) with
        {
            DeadlineSec = 10.25f
        };
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(anchor, 20f));
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var state = new SolverPlayerState
        {
            Position = playerPos,
            MoveSpeedYalmsPerSec = 6.0f,
            EffectiveGcdSec = 2.5f
        };

        var result = solver.Solve(
            ws,
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            in goal,
            in state,
            nowSec: 10f,
            SolverConfig.Default);

        Assert.True(result.PlanNeedsMove, "Solver must continue moving toward tight 0.10y PointAnchor when 0.20y away.");
        Assert.True(result.NeedsMove);

        var perception = new PerceptionFrameSnapshot
        {
            NowSec = 10f,
            PlayerPos3D = new Vector3(playerPos.X, 0f, playerPos.Y),
            PlayerXZ = playerPos,
            IsFrameExecutable = true
        };
        var hc = HardConstraintBuffer.Empty;
        var objective = new CombatObjectiveFrameOutput
        {
            SolverGoal = goal,
            GoalIsMandatory = true,
            EffectiveArrivalToleranceYalms = CombatObjectiveBuilder.ComputeEffectiveArrivalToleranceYalms(true, in goal, in hc),
            PlayerState = state
        };
        var solveOut = new TacticalSolveFrameOutput { Result = result };
        var latencyBudget = default(LatencyBudgetModel);
        var gate = default(GuardGateOutput);
        var actuationOut = default(MechanicsActuationOutput);

        var req = WalkAndFacingArbiterSystem.BuildMicroRequest(
            in perception,
            in objective,
            in solveOut,
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<ForbiddenFacingArc>.Empty,
            in latencyBudget,
            in gate,
            in actuationOut,
            controlMove: true,
            takeoverActive: true,
            hasActiveHazardOrBranch: false,
            hasActiveBranchMask: false,
            mobilityRequestedPreFacing: false,
            holdPositionForPreFacing: false,
            effectiveLockedFacingRad: null,
            safetyMarginYalms: 0.35f);

        Assert.True(req.IsActive);
        Assert.NotNull(req.ArrivalToleranceYalms);
        Assert.True(req.ArrivalToleranceYalms!.Value <= 0.15f,
            $"Expected tight ArrivalToleranceYalms <= 0.15f, got {req.ArrivalToleranceYalms.Value}.");
    }
}
