using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 雾之迹（Mistwake）Boss 2 与 Boss 3 实战避险回归测试：
/// 覆盖 300 度宽扇形背面安全区（含黑魔纹保底距离）、分摊头标抑制、Helper 施法原点/朝向、
/// 视觉技能抑制、左右分向击退 + Rush 门控长读条 ElectrogeneticForce 完整序列。
/// </summary>
public sealed class MistwakeBoss2And3RegressionTests
{
    private const uint TerritoryMistwake = 1314u;
    private const uint Boss2DataId = 0x4A77u;
    private const uint Boss3DataId = 0x4A65u;
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong AllyId = 1073777201UL;
    private const ulong BossEntityId = 1073778607UL;

    private static readonly SolverConfig LiveUserLikeConfig = SolverConfig.CasterTurret with
    {
        SafetyMarginYalms = 0.25f,
        ExtraSafetyClearanceYalms = 0.60f,
        SoftMarginYalms = 0.75f,
        ArrivalDeadbandYalms = 0.30f
    };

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

    private static EncounterScriptLoadResult LoadMistwakeScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_mistwake_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d12mistwake", "scripts", "D12MistwakeEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Mistwake script compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient cleanup failures in temp directory.
        }
    }

    private static IMemApiData CreateFakeActionGeometryData(IReadOnlyDictionary<uint, ActionGeometryInfo> geometries) =>
        DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 } && args[0] is uint aid)
            {
                if (geometries.TryGetValue(aid, out var geom))
                {
                    args[1] = geom;
                    return true;
                }
                args[1] = default(ActionGeometryInfo);
                return false;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });

    [Fact]
    public void Wide300DegConeEscapesDeepIntoBackWedgeBeyondArrivalDeadband()
    {
        var center = new Vector2(281f, -285f);
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(center, 19.5f));
        // Mistwake Boss 2 Thunderclap Concerto (45337): 300-deg cone (half-angle 150 deg), facing South (0 rad)
        // Safe wedge is strictly North (-Z) with half-angle 30 deg around (0, -1).
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCone(center, facingRadians: 0f, radiusYalms: 40f, halfAngleRadians: 150f * (MathF.PI / 180f), startSec: 5.0f, endSec: 5.5f)
        ];

        var player = new SolverPlayerState
        {
            Position = new Vector2(281f, -282.5f),
            MoveSpeedYalmsPerSec = 6.0f,
            EffectiveGcdSec = 2.5f
        };

        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var res = solver.Solve(workspace, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in LiveUserLikeConfig);

        Assert.True(res.PlanNeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        var targetSdf = hazards[0].SignedDistance(res.TargetPoint);
        Assert.True(
            targetSdf >= LiveUserLikeConfig.SafetyMarginYalms + LiveUserLikeConfig.ExtraSafetyClearanceYalms - 0.05f,
            $"Expected target well clear of 300-deg cone (>=0.80y SDF), got {res.TargetPoint} (sdf={targetSdf:F3}y).");

        // Even if actuation stops ArrivalDeadbandYalms (0.30y) short of TargetPoint along the travel vector,
        // the stopped position must still be strictly safe (> SafetyMarginYalms).
        var travelDir = Vector2.Normalize(res.TargetPoint - player.Position);
        var earlyStopPos = res.TargetPoint - travelDir * LiveUserLikeConfig.ArrivalDeadbandYalms;
        var earlyStopSdf = hazards[0].SignedDistance(earlyStopPos);
        Assert.True(
            earlyStopSdf > LiveUserLikeConfig.SafetyMarginYalms,
            $"Stopping {LiveUserLikeConfig.ArrivalDeadbandYalms:F2}y short at {earlyStopPos} violates safety margin (sdf={earlyStopSdf:F3}y).");
    }

    [Fact]
    public void Wide300DegConeAbandonsRazorThinLeyLinesEdgeInsteadOfDyingToArrivalDeadband()
    {
        var center = new Vector2(281f, -285f);
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(center, 19.5f));
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCone(center, facingRadians: 0f, radiusYalms: 40f, halfAngleRadians: 150f * (MathF.PI / 180f), startSec: 5.0f, endSec: 5.5f)
        ];

        // Exact Boss 2 t=8107 repro: Ley Lines centered at (281, -282.75), radius 2.85 -> northernmost point is (281, -285.60)
        // where cone SDF = 0.60 * sin(30 deg) = 0.30y (only 0.05y above hard margin 0.25y, fatal under 0.30y deadband).
        var llCenter = new Vector2(281f, -282.75f);
        var llZones = SpatialValueZoneSet.Empty;
        var llZone = SpatialValueZone.CreateCircle(
            1u, llCenter, 2.85f, 50.0f, ZonePriorityLayer.SelfAnchor,
            ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.IntersectActiveHazards | ZoneFlags.SuppressExtraClearance | ZoneFlags.RelaxNonExactGoal,
            edgeSoftWeightScale: 0.15f, safeHorizonSec: 10f, boundarySampleCount: 12);
        llZones.TryAdd(in llZone);
        var player = new SolverPlayerState
        {
            Position = llCenter,
            MoveSpeedYalmsPerSec = 6.0f,
            EffectiveGcdSec = 2.5f,
            ValueZones = llZones
        };

        var solver = new HybridAvoidanceSolver();
        var workspace = new SolverWorkspace();
        var res = solver.Solve(workspace, in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in LiveUserLikeConfig);

        Assert.True(res.PlanNeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.False(res.StayedInStationAnchor, "Solver must abandon razor-thin Ley Lines edge on 300-deg cone.");

        var targetSdf = hazards[0].SignedDistance(res.TargetPoint);
        Assert.True(
            targetSdf >= LiveUserLikeConfig.SafetyMarginYalms + LiveUserLikeConfig.ExtraSafetyClearanceYalms - 0.05f,
            $"Expected comfortable escape outside Ley Lines, got {res.TargetPoint} (sdf={targetSdf:F3}y).");

        var travelDir = Vector2.Normalize(res.TargetPoint - player.Position);
        var earlyStopPos = res.TargetPoint - travelDir * LiveUserLikeConfig.ArrivalDeadbandYalms;
        Assert.True(
            hazards[0].SignedDistance(earlyStopPos) > LiveUserLikeConfig.SafetyMarginYalms,
            $"Early stop at {earlyStopPos} must remain safely outside the 300-deg cone.");
    }

    [Fact]
    public void SmallRadiusExtremeWideConeDoesNotThrowAndEscapesSafely()
    {
        // Regression for minT > outerR in EmitEscapeProjections:
        // outerR = 5y, halfAngle = 170 deg (sin ~= 0.1736, -cos ~= 0.9848), m = 1.5y => m * (-cos) / sin ~= 8.5y > outerR!
        var center = Vector2.Zero;
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(center, 18f));
        var cone = HazardPrimitive.CreateCone(center, facingRadians: 0f, radiusYalms: 5f, halfAngleRadians: 170f * (MathF.PI / 180f), startSec: 4.5f, endSec: 5.0f);

        Span<Vector2> proj = stackalloc Vector2[8];
        var emitted = cone.EmitEscapeProjections(new Vector2(0f, 2f), 1.5f, proj);
        Assert.True(emitted > 0);
        for (var i = 0; i < emitted; i++)
        {
            Assert.True(float.IsFinite(proj[i].X) && float.IsFinite(proj[i].Y));
            Assert.True(
                cone.SignedDistance(proj[i]) >= 1.45f,
                $"Escape projection {proj[i]} must clear small-radius extreme-wide cone (sdf={cone.SignedDistance(proj[i]):F3}y).");
        }

        ReadOnlySpan<HazardPrimitive> hazards = [cone];
        var largeMarginCfg = LiveUserLikeConfig with { SafetyMarginYalms = 0.5f, ExtraSafetyClearanceYalms = 1.0f };
        var player = new SolverPlayerState
        {
            Position = new Vector2(0f, 2f),
            MoveSpeedYalmsPerSec = 6.0f,
            EffectiveGcdSec = 2.5f
        };
        var res = new HybridAvoidanceSolver().Solve(new SolverWorkspace(), in domain, hazards, GoalSpec.None(), in player, nowSec: 0f, in largeMarginCfg);
        Assert.True(res.PlanNeedsMove);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(cone.SignedDistance(res.TargetPoint) >= largeMarginCfg.SafetyMarginYalms);
    }

    [Fact]
    public void Boss2AmdusiasSuppressesStackHeadmarker305TankbusterHeadmarker218AndVisualCasts()
    {
        using var loaded = LoadMistwakeScript(out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var bossPos = new Vector3(281f, 0f, -285f);
            var allyPos = new Vector3(285f, 0f, -285f);

            var bossEntity = MakeNpc(BossEntityId, Boss2DataId, bossPos, isTargetable: true, isHostile: true,
                isCasting: true, castActionId: 45336u, castRemainingMs: 4900L, castTotalMs: 5000L);
            var allyEntity = MakeAlly(AllyId, allyPos);
            var stackHelper = MakeNpc(1073778265UL, 19064u, bossPos, isTargetable: false, isHostile: false,
                isCasting: true, castActionId: 45353u, castRemainingMs: 4900L, castTotalMs: 5000L, castTargetId: AllyId);

            CombatEvent[] events =
            [
                new(CombatEventKind.CastStarted, BossEntityId, 45336u, 10_000L, SourceOrdinal: 3, SourceSequence: 1),
                new(CombatEventKind.CastStarted, 1073778265UL, 45353u, 10_000L, SourceOrdinal: 3, SourceSequence: 2, TargetObjectId: AllyId),
                new(CombatEventKind.Headmarker, AllyId, 305u, 10_000L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: AllyId),
                new(CombatEventKind.Headmarker, AllyId, 218u, 10_000L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: AllyId),
            ];

            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(10_000L, TerritoryMistwake, 1UL),
                Player = MakePlayer(new Vector3(281f, 0f, -280f)),
                Entities = new[] { bossEntity, allyEntity, stackHelper },
                Party = new[] { MakePartyMember(1, LocalPlayerId, new Vector3(281f, 0f, -280f)), MakePartyMember(2, AllyId, allyPos) },
                Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), events)
            };

            multi.SyncActiveBoss(in frame);
            var module = multi.ActiveBossModule;
            Assert.NotNull(module);

            var world = tracker.ProcessFrame(in frame, activeModule: module);
            sink.BeginFrame(world.NowSec);
            module!.Update(in world);
            module.Emit(in world, sink);

            // StackWithCastComponent should emit StackOnAlly goal toward AllyId.
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.Equal(new Vector2(allyPos.X, allyPos.Z), sink.Goal.TargetPosition);

            // AutoHazardSensor must suppress visual cast 45336, stack headmarker 305, and TB headmarker 218.
            var fakeData = CreateFakeActionGeometryData(new Dictionary<uint, ActionGeometryInfo>
            {
                [45336u] = new ActionGeometryInfo(CastType: 3, EffectRange: 40, XAxisModifier: 0, Range: 0, TargetArea: false),
            });
            var sensor = new AutoHazardSensor(fakeData);
            var autoHazards = new HazardPrimitive[16];
            var autoCount = sensor.SenseHazards(
                in frame, autoHazards, Span<HazardMetadata>.Empty, world.NowSec,
                suppressGenericEventHazards: false,
                engineOwnedActionIds: sink.EngineOwnedActionIds,
                engineOwnedHeadmarkerIds: sink.EngineOwnedHeadmarkerIds);

            Assert.Equal(0, autoCount);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss3ThunderboltUsesHelperCastLocationAndRotationAndSuppressesVisualCasts()
    {
        using var loaded = LoadMistwakeScript(out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var arenaCenter = new Vector3(281f, 0f, -620f);
            var playerPos = new Vector3(280.83f, 0f, -617.06f);

            var bossEntity = MakeNpc(BossEntityId, Boss3DataId, arenaCenter, isTargetable: true, isHostile: true);
            // Helper parked at arena center with Facing=0, but real cast is East-West from West edge (235, -617) facing East (+pi/2).
            var boltHelper = MakeNpc(1073778650UL, 19046u, arenaCenter, isTargetable: false, isHostile: false,
                isCasting: true, castActionId: 45297u, castRemainingMs: 5400L, castTotalMs: 5500L,
                castLocation: new Vector3(235f, 0f, -617f), castRotation: MathF.PI / 2f);
            // Visual-only thunderbolt helper (46943) must be suppressed from AutoHazardSensor.
            var visualHelper = MakeNpc(1073778651UL, 19046u, arenaCenter, isTargetable: false, isHostile: false,
                isCasting: true, castActionId: 46943u, castRemainingMs: 5400L, castTotalMs: 5500L,
                castLocation: new Vector3(281f, 0f, -666f), castRotation: 0f);

            // Frame 1: activate Boss 3 module and apply arena shrink MapEffect (index 0x17, state 0x00020001).
            var initFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(10_000L, TerritoryMistwake, 1UL),
                Player = MakePlayer(playerPos),
                Entities = new[] { bossEntity },
                Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 10_000L, SourceOrdinal: 2, SourceSequence: 1, AuxiliaryValue: 0x17u) })
            };
            multi.SyncActiveBoss(in initFrame);
            var module = multi.ActiveBossModule;
            Assert.NotNull(module);
            tracker.ProcessFrame(in initFrame, activeModule: module);

            // Frame 2: Thunderbolt 45297 + visual 46943 start.
            CombatEvent[] castEvents =
            [
                new(CombatEventKind.CastStarted, 1073778650UL, 45297u, 20_000L, SourceOrdinal: 3, SourceSequence: 1),
                new(CombatEventKind.CastStarted, 1073778651UL, 46943u, 20_000L, SourceOrdinal: 3, SourceSequence: 2),
            ];
            var frame2 = new CombatFrame
            {
                Header = new CombatFrameHeader(20_000L, TerritoryMistwake, 2UL),
                Player = MakePlayer(playerPos),
                Entities = new[] { bossEntity, boltHelper, visualHelper },
                Events = new CombatEventBatch(19_984L, 20_000L, new EventLoss(EventLossKind.Complete, null), castEvents)
            };

            var world2 = tracker.ProcessFrame(in frame2, activeModule: module);
            sink.BeginFrame(world2.NowSec);
            module!.Update(in world2);
            module.Emit(in world2, sink);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(new Vector2(235f, -617f), sink.Hazards[0].Origin);
            Assert.InRange(sink.Hazards[0].FacingRadians, (MathF.PI / 2f) - 0.001f, (MathF.PI / 2f) + 0.001f);

            // Visual cast 46943 must be suppressed by AutoHazardSensor.
            var fakeData = CreateFakeActionGeometryData(new Dictionary<uint, ActionGeometryInfo>
            {
                [46943u] = new ActionGeometryInfo(CastType: 4, EffectRange: 44, XAxisModifier: 6, Range: 0, TargetArea: false),
            });
            var sensor = new AutoHazardSensor(fakeData);
            var autoHazards = new HazardPrimitive[16];
            var autoCount = sensor.SenseHazards(
                in frame2, autoHazards, Span<HazardMetadata>.Empty, world2.NowSec,
                engineOwnedActionIds: sink.EngineOwnedActionIds,
                engineOwnedHeadmarkerIds: sink.EngineOwnedHeadmarkerIds);
            Assert.Equal(0, autoCount);

            // Solver must move player strictly out of the East-West 45297 lane (along Z away from -617) inside R20 arena.
            var arena = ArenaBounds.CreateCircle(new Vector2(281f, -620f), 20f);
            var domain = WalkableDomain.FromArena(arena);
            var playerState = new SolverPlayerState
            {
                Position = new Vector2(playerPos.X, playerPos.Z),
                MoveSpeedYalmsPerSec = 6.0f,
                EffectiveGcdSec = 2.5f
            };
            var solver = new HybridAvoidanceSolver();
            var res = solver.Solve(new SolverWorkspace(), in domain, sink.Hazards, GoalSpec.None(), in playerState, world2.NowSec, in LiveUserLikeConfig);

            Assert.True(res.PlanNeedsMove);
            Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
            Assert.True(arena.SignedDistanceInside(res.TargetPoint) >= 0f);
            Assert.True(
                sink.Hazards[0].SignedDistance(res.TargetPoint) >= LiveUserLikeConfig.SafetyMarginYalms + LiveUserLikeConfig.ExtraSafetyClearanceYalms - 0.05f,
                $"Expected safe point outside Thunderbolt 45297 rect, got {res.TargetPoint} (sdf={sink.Hazards[0].SignedDistance(res.TargetPoint):F3}y).");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss3RushSplitKnockbackAndElectrogeneticForceSequenceSolvesBothPhasesSafely()
    {
        using var loaded = LoadMistwakeScript(out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var arenaCenter3 = new Vector3(281f, 0f, -620f);
            var arenaCenter2 = new Vector2(281f, -620f);
            var arena = ArenaBounds.CreateCircle(arenaCenter2, 20f);
            var domain = WalkableDomain.FromArena(arena);
            var solver = new HybridAvoidanceSolver();
            var workspace = new SolverWorkspace();

            var bossEntity = MakeNpc(BossEntityId, Boss3DataId, arenaCenter3, isTargetable: true, isHostile: true);

            // Step 0: activate Boss 3 module and shrink arena to R20 via MapEffect 0x17 = 0x00020001.
            var shrinkFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(10_000L, TerritoryMistwake, 1UL),
                Player = MakePlayer(new Vector3(280.83f, 0f, -617.06f)),
                Entities = new[] { bossEntity },
                Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 10_000L, SourceOrdinal: 2, SourceSequence: 1, AuxiliaryValue: 0x17u) })
            };
            multi.SyncActiveBoss(in shrinkFrame);
            var module = multi.ActiveBossModule;
            Assert.NotNull(module);
            tracker.ProcessFrame(in shrinkFrame, activeModule: module);

            // Step 1 (t=67s): Rush (45302, 6s), ElectrifyingFlight KB (47022, 6s), and ElectrogeneticForce (45304, 9.6s) all start.
            // Helpers sit at arena center (281, -620), while real CastLocations are on the North edge (z=-640) facing South (0 rad).
            const ulong rushHelperId = 1073778660UL;
            const ulong kbHelperId = 1073778661UL;
            const ulong forceHelperId = 1073778662UL;

            var rushHelper = MakeNpc(rushHelperId, 19046u, arenaCenter3, isTargetable: false, isHostile: false,
                isCasting: true, castActionId: 45302u, castRemainingMs: 6000L, castTotalMs: 6000L,
                castLocation: new Vector3(281f, 0f, -640f), castRotation: 0f);
            var kbHelper = MakeNpc(kbHelperId, 19046u, arenaCenter3, isTargetable: false, isHostile: false,
                isCasting: true, castActionId: 47022u, castRemainingMs: 6000L, castTotalMs: 6000L,
                castLocation: new Vector3(281f, 0f, -640f), castRotation: 0f);
            // ElectrogeneticForce covers the West half: Origin=(271, -640), length=40, halfWidth=9 => X in [262, 280].
            var forceHelperPhase1 = MakeNpc(forceHelperId, 19046u, arenaCenter3, isTargetable: false, isHostile: false,
                isCasting: true, castActionId: 45304u, castRemainingMs: 9600L, castTotalMs: 9600L,
                castLocation: new Vector3(271f, 0f, -640f), castRotation: 0f);

            CombatEvent[] startEvents =
            [
                new(CombatEventKind.CastStarted, rushHelperId, 45302u, 67_000L, SourceOrdinal: 3, SourceSequence: 1),
                new(CombatEventKind.CastStarted, kbHelperId, 47022u, 67_000L, SourceOrdinal: 3, SourceSequence: 2),
                new(CombatEventKind.CastStarted, forceHelperId, 45304u, 67_000L, SourceOrdinal: 3, SourceSequence: 3),
            ];
            var phase1PlayerPos = new Vector3(280.83f, 0f, -617.06f);
            var frame1 = new CombatFrame
            {
                Header = new CombatFrameHeader(67_000L, TerritoryMistwake, 2UL),
                Player = MakePlayer(phase1PlayerPos),
                Entities = new[] { bossEntity, rushHelper, kbHelper, forceHelperPhase1 },
                Events = new CombatEventBatch(66_984L, 67_000L, new EventLoss(EventLossKind.Complete, null), startEvents)
            };

            var w1 = tracker.ProcessFrame(in frame1, activeModule: module);
            sink.BeginFrame(w1.NowSec);
            module!.Update(in w1);
            module.Emit(in w1, sink);

            // While Rush (45302) is active, ElectrogeneticForce (45304) must be gated; only Rush + SplitLeftRight KB are emitted.
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(new Vector2(281f, -640f), sink.Hazards[0].Origin);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(KinematicsKind.Knockback, sink.Knockbacks[0].Kind);
            Assert.True(sink.Knockbacks[0].IsSplitLeftRight);
            Assert.Equal(arenaCenter2, sink.Knockbacks[0].OriginXZ);

            // Convert knockback into its KnockbackPreImage primitive (same pipeline as MechanicsCoordinator).
            var kbPreImage = sink.Knockbacks[0].ToKnockbackPreImage();
            var kbPrim = kbPreImage.ToHazardPrimitive(in arena);
            HazardPrimitive[] phase1Hazards = [sink.Hazards[0], kbPrim];

            // Solve Phase 1: must dodge Rush (|x - 281| > 5 + margin) AND land inside R20 arena after 12y SplitLeftRight KB!
            var p1State = new SolverPlayerState
            {
                Position = new Vector2(phase1PlayerPos.X, phase1PlayerPos.Z),
                MoveSpeedYalmsPerSec = 6.0f,
                EffectiveGcdSec = 2.5f
            };
            var res1 = solver.Solve(
                workspace, in domain, phase1Hazards, GoalSpec.None(), in p1State, w1.NowSec, in LiveUserLikeConfig);

            Assert.True(res1.PlanNeedsMove);
            Assert.NotEqual(SolveTier.Unavoidable, res1.Tier);
            Assert.True(
                sink.Hazards[0].SignedDistance(res1.TargetPoint) >= LiveUserLikeConfig.SafetyMarginYalms,
                $"Phase 1 target {res1.TargetPoint} must clear Rush 45302 rect (sdf={sink.Hazards[0].SignedDistance(res1.TargetPoint):F3}y).");
            var kbLanding = KnockbackPreImage.ComputeLandingPointFromPrimitive(in kbPrim, res1.TargetPoint);
            Assert.True(
                arena.SignedDistanceInside(kbLanding) >= 0f,
                $"Phase 1 KB landing {kbLanding} from {res1.TargetPoint} must remain inside R20 arena (dist={Vector2.Distance(kbLanding, arenaCenter2):F2}y).");

            // Step 2 (t=73s): Rush (45302) and ElectrifyingFlight (47022) finish; player was knocked West to (268.83, -620.91).
            // ElectrogeneticForce (45304) still has 3.6s left -> must survive and immediately ungate!
            var forceHelperPhase2 = MakeNpc(forceHelperId, 19046u, arenaCenter3, isTargetable: false, isHostile: false,
                isCasting: true, castActionId: 45304u, castRemainingMs: 3600L, castTotalMs: 9600L,
                castLocation: new Vector3(271f, 0f, -640f), castRotation: 0f);
            CombatEvent[] finishEvents =
            [
                new(CombatEventKind.CastFinished, rushHelperId, 45302u, 73_000L, SourceOrdinal: 3, SourceSequence: 4),
                new(CombatEventKind.CastFinished, kbHelperId, 47022u, 73_000L, SourceOrdinal: 3, SourceSequence: 5),
            ];
            var knockedPlayerPos = new Vector3(268.83f, 0f, -620.91f);
            var frame2 = new CombatFrame
            {
                Header = new CombatFrameHeader(73_000L, TerritoryMistwake, 3UL),
                Player = MakePlayer(knockedPlayerPos),
                Entities = new[] { bossEntity, forceHelperPhase2 },
                Events = new CombatEventBatch(72_984L, 73_000L, new EventLoss(EventLossKind.Complete, null), finishEvents)
            };

            var w2 = tracker.ProcessFrame(in frame2, activeModule: module);
            sink.BeginFrame(w2.NowSec);
            module.Update(in w2);
            module.Emit(in w2, sink);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
            Assert.Equal(new Vector2(271f, -640f), sink.Hazards[0].Origin);

            // Solve Phase 2: player at (268.83, -620.91) is deep inside West half [262, 280] and must escape East (> 280.25) inside R20 arena.
            var p2State = new SolverPlayerState
            {
                Position = new Vector2(knockedPlayerPos.X, knockedPlayerPos.Z),
                MoveSpeedYalmsPerSec = 6.0f,
                EffectiveGcdSec = 2.5f
            };
            var res2 = solver.Solve(
                workspace, in domain, sink.Hazards, GoalSpec.None(), in p2State, w2.NowSec, in LiveUserLikeConfig);

            Assert.True(res2.PlanNeedsMove);
            Assert.NotEqual(SolveTier.Unavoidable, res2.Tier);
            Assert.True(arena.SignedDistanceInside(res2.TargetPoint) >= 0f);
            Assert.True(
                sink.Hazards[0].SignedDistance(res2.TargetPoint) >= LiveUserLikeConfig.SafetyMarginYalms,
                $"Phase 2 target {res2.TargetPoint} must escape ElectrogeneticForce 45304 (sdf={sink.Hazards[0].SignedDistance(res2.TargetPoint):F3}y).");
            Assert.True(res2.TargetPoint.X > 280.25f, $"Expected escape into East safe half (x > 280.25), got {res2.TargetPoint}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void SimpleAoeSurvivesLongCastWhenInitialCastStartedLackedLiveDuration()
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        var module = new LongCastModule();

        // Frame 1 (t=10s): CastStarted event arrives, but actor snapshot has IsCasting=false (so EndSec=0 -> falls back to DefaultDurationSec=4s).
        var helperNotYetCasting = MakeNpc(500UL, 19046u, new Vector3(10f, 0f, 0f), isTargetable: false, isHostile: false,
            isCasting: false, castActionId: 0u, castRemainingMs: 0L, castTotalMs: 0L);
        var frame1 = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, TerritoryMistwake, 1UL),
            Player = MakePlayer(Vector3.Zero),
            Entities = new[] { helperNotYetCasting },
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.CastStarted, 500UL, 99001u, 10_000L, SourceOrdinal: 3, SourceSequence: 1) })
        };
        var w1 = tracker.ProcessFrame(in frame1, activeModule: module);
        sink.BeginFrame(w1.NowSec);
        module.Update(in w1);
        module.Emit(in w1, sink);
        Assert.Equal(1, sink.Hazards.Length);

        // Frame 2 (t=16s, 2 seconds past DefaultDurationSec=4s): actor is STILL casting 99001 with 3.6s remaining.
        // SimpleAoeComponent must extend EndSec from live actor.CastRemainingSec rather than pruning early!
        var helperStillCasting = MakeNpc(500UL, 19046u, new Vector3(10f, 0f, 0f), isTargetable: false, isHostile: false,
            isCasting: true, castActionId: 99001u, castRemainingMs: 3600L, castTotalMs: 9600L);
        var frame2 = new CombatFrame
        {
            Header = new CombatFrameHeader(16_000L, TerritoryMistwake, 2UL),
            Player = MakePlayer(Vector3.Zero),
            Entities = new[] { helperStillCasting },
            Events = new CombatEventBatch(15_984L, 16_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        var w2 = tracker.ProcessFrame(in frame2, activeModule: module);
        sink.BeginFrame(w2.NowSec);
        module.Update(in w2);
        module.Emit(in w2, sink);

        Assert.Equal(1, sink.Hazards.Length);
        Assert.True(sink.Hazards[0].EndSec >= w2.NowSec + 3.5f);
    }

    private sealed class LongCastModule : EncounterModule
    {
        public LongCastModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
        {
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, actionId: 99001u, shape: HazardShape.Circle, param1: 8f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 4.0f));
        }

        protected override void OnInitializeComponents()
        {
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, actionId: 99001u, shape: HazardShape.Circle, param1: 8f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 4.0f));
        }
    }

    private static PlayerSnapshot MakePlayer(Vector3 pos) => new(
        ObjectId: LocalPlayerId,
        JobId: JobId.BlackMage,
        Level: 100,
        PositionYalms: pos,
        FacingRadians: 0f,
        CurrentHp: 100_000u,
        MaxHp: 100_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: false,
        InCombat: true,
        CurrentTargetObjectId: BossEntityId)
    {
        Role = JobRole.MagicDps
    };

    private static PartyMemberSnapshot MakePartyMember(byte slot, ulong id, Vector3 pos) => new(
        Slot: slot,
        ObjectId: id,
        JobId: id == LocalPlayerId ? JobId.BlackMage : JobId.WhiteMage,
        Level: 100,
        CurrentHp: 100_000u,
        MaxHp: 100_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsDead: false)
    {
        Role = id == LocalPlayerId ? JobRole.MagicDps : JobRole.Healer,
        PositionYalms = pos
    };

    private static EntitySnapshot MakeAlly(ulong id, Vector3 pos) => new(
        ObjectId: id,
        DataId: 0u,
        Category: CombatEntityCategory.Friendly,
        PositionYalms: pos,
        HitboxRadiusYalms: 0.5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: false,
        IsDead: false,
        InCombat: true,
        CurrentHp: 100_000u,
        MaxHp: 100_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.Player
    };

    private static EntitySnapshot MakeNpc(
        ulong id,
        uint dataId,
        Vector3 pos,
        bool isTargetable,
        bool isHostile,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        ulong? castTargetId = null,
        Vector3? castLocation = null,
        float? castRotation = null) => new(
        ObjectId: id,
        DataId: dataId,
        Category: isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
        PositionYalms: pos,
        HitboxRadiusYalms: isTargetable ? 4.0f : 0.5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 100_000u,
        MaxHp: 100_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc,
        CastTargetObjectId = castTargetId,
        CastLocation = castLocation,
        CastRotation = castRotation,
        CastTotalMs = isCasting ? castTotalMs : null
    };
}
