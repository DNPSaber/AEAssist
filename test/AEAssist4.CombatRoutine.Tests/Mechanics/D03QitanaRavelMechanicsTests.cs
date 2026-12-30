using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d03qitana_ravel</c> (The Qitana Ravel, Territory 823, CFC 651):
/// verifies D030 Ronkan Dreamer courtyard switching, Boss 1 Lozatl's Fury (15503/15504) CastLocation origin
/// (Issue #377), Boss 3 Eros Hound out of Heaven dual tether 57/1 + Viper Poison 15518 cast telegraph +
/// Inhale 17168 / Heaving Breath 15520 &amp; 16923 poison-path avoidance (Issue #378), and clean teardown.
/// </summary>
public sealed class D03QitanaRavelMechanicsTests
{
    private const uint TerritoryQitana = 823u;
    private const uint OidLozatl = 0x27AFu;
    private const uint OidBatsquatch = 0x27B0u;
    private const uint OidEros = 0x27B1u;
    private const uint OidRonkanDreamer = 0x2A40u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong BossEntityId = 0x4000_0100UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d03qitana_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d03qitana_ravel", "scripts", "D03qitanaRavelEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d03qitana_ravel script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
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
            // Ignore transient temp cleanup failures.
        }
    }

    private static EntitySnapshot MakeBoss(
        ulong entityId,
        uint dataId,
        Vector2 posXZ,
        float facingRad = 0f,
        float hitboxRadius = 3f) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 250_000u,
        MaxHp: 250_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: SelfPlayerId)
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
        EntitySnapshot[] entities,
        CombatEvent[] events,
        out EncounterModule active)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryQitana, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 75,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 45_000u,
                MaxHp: 45_000u,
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
                Role = JobRole.Tank
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 75, 45_000u, 45_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        active = Assert.IsAssignableFrom<EncounterModule>(script.SyncActiveBoss(in frame));
        var world = tracker.ProcessFrame(in frame, activeModule: active);
        sink.BeginFrame(world.NowSec);
        active.Update(in world);
        active.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void RonkanDreamer_SnapsBetweenNorthAndSouthCourtyards_AndUsesLuminaDurations()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            // North courtyard (planmap.lgb LVD_Gimmick_01 #7927166): statues (+/-17, 627/642) + flow pull_1 (0, 645.78).
            var northTracker = new EncounterWorldTracker();
            var northSink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;
            var northBoss = new Vector2(-0.161f, 645.779f);
            var northEntities = new[] { MakeBoss(BossEntityId, OidRonkanDreamer, northBoss) };

            Step(script, northTracker, northSink, 10_000L, ref frameIdx, northBoss + new Vector2(2f, 0f), northEntities, [], out var active);
            Assert.Equal(ArenaShape.Rect, active.CurrentBounds.Shape);
            Assert.Equal(0.01f, active.CurrentBounds.CenterXZ.X, precision: 2);
            Assert.Equal(638.98f, active.CurrentBounds.CenterXZ.Y, precision: 2);
            var northArena = active.CurrentBounds.ToArenaBounds();
            Assert.True(northArena.ContainsRawPoint(new Vector2(-17f, 627f)));
            Assert.True(northArena.ContainsRawPoint(new Vector2(17f, 642f)));
            Assert.True(northArena.ContainsRawPoint(northBoss));

            // 15923u High-heat laser: 3.0s duration, anchored at SourceActor (ignores wrong CastLocation).
            var laserEv = new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15923u, 11_000L, 0, seq++, TargetObjectId: BossEntityId)
            {
                EffectPositionYalms = new Vector3(100f, 0f, 500f)
            };
            var tLaser = Step(script, northTracker, northSink, 11_000L, ref frameIdx, northBoss + new Vector2(5f, 0f), northEntities, [laserEv], out _);
            Assert.Equal(1, northSink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, northSink.Hazards[0].Kind);
            Assert.Equal(northBoss.X, northSink.Hazards[0].Origin.X, precision: 2);
            Assert.Equal(northBoss.Y, northSink.Hazards[0].Origin.Y, precision: 2);
            Assert.Equal(3.0f, northSink.Hazards[0].EndSec - tLaser, precision: 2);

            // South courtyard (planmap.lgb LVD_Gimmick_01 #7927168): statues (+/-17, 421/436) + flow pull_4 (0, 442.07).
            script.ResetRun();
            var southTracker = new EncounterWorldTracker();
            var southSink = new EncounterMechanicSink();
            var southFrameIdx = 1UL;
            var southBoss = new Vector2(-0.057f, 442.07f);
            var southEntities = new[] { MakeBoss(BossEntityId, OidRonkanDreamer, southBoss) };

            Step(script, southTracker, southSink, 20_000L, ref southFrameIdx, southBoss + new Vector2(2f, 0f), southEntities, [], out active);
            Assert.Equal(ArenaShape.Rect, active.CurrentBounds.Shape);
            Assert.Equal(0.01f, active.CurrentBounds.CenterXZ.X, precision: 2);
            Assert.Equal(432.78f, active.CurrentBounds.CenterXZ.Y, precision: 2);
            var southArena = active.CurrentBounds.ToArenaBounds();
            Assert.True(southArena.ContainsRawPoint(new Vector2(-17f, 436f)));
            Assert.True(southArena.ContainsRawPoint(new Vector2(17f, 421f)));
            Assert.True(southArena.ContainsRawPoint(southBoss));
            // Must remain disjoint from Boss 1 Lozatl arena (Z=315, r=19.45 -> max Z=334.45).
            Assert.False(southArena.ContainsRawPoint(new Vector2(0f, 334.45f)));

            // 17387u Ronkan Abyss: 3.0s duration at CastLocation.
            var abyssLoc = new Vector2(4f, 430f);
            var abyssEv = new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 17387u, 21_000L, 0, seq++, TargetObjectId: BossEntityId)
            {
                EffectPositionYalms = new Vector3(abyssLoc.X, 0f, abyssLoc.Y)
            };
            var tAbyss = Step(script, southTracker, southSink, 21_000L, ref southFrameIdx, southBoss, southEntities, [abyssEv], out _);
            Assert.Equal(1, southSink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, southSink.Hazards[0].Kind);
            Assert.Equal(abyssLoc.X, southSink.Hazards[0].Origin.X, precision: 2);
            Assert.Equal(abyssLoc.Y, southSink.Hazards[0].Origin.Y, precision: 2);
            Assert.Equal(3.0f, southSink.Hazards[0].EndSec - tAbyss, precision: 2);

            script.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Bosses1To3_PreserveExistingBounds_AndUseExactLuminaDurations()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var seq = 1UL;

            // Boss 1 Lozatl: 15498u 3.0s circle + 15503u 4.0s CastLocation rect (Issue #377).
            var t1 = new EncounterWorldTracker();
            var s1 = new EncounterMechanicSink();
            var f1 = 1UL;
            var b1Pos = new Vector2(0f, 315f);
            var b1CastLoc = new Vector2(29.984f, 304.982f);
            var b1Ents = new[] { MakeBoss(BossEntityId, OidLozatl, b1Pos) };
            var now1 = Step(script, t1, s1, 10_000L, ref f1, b1Pos, b1Ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15498u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(5f, 0f, 315f)
                },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15503u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(b1CastLoc.X, 5.478f, b1CastLoc.Y)
                }
            ], out var act1);
            Assert.Equal(ArenaShape.CustomDiff, act1.CurrentBounds.Shape);
            Assert.Equal(2, s1.Hazards.Length);
            for (var i = 0; i < s1.Hazards.Length; i++)
            {
                if (s1.HazardMeta[i].ActionId == 15498u)
                    Assert.Equal(3.0f, s1.Hazards[i].EndSec - now1, precision: 2);
                else if (s1.HazardMeta[i].ActionId == 15503u)
                {
                    Assert.Equal(4.0f, s1.Hazards[i].EndSec - now1, precision: 2);
                    Assert.Equal(b1CastLoc.X, s1.Hazards[i].Origin.X, precision: 2);
                    Assert.Equal(b1CastLoc.Y, s1.Hazards[i].Origin.Y, precision: 2);
                }
            }

            // Boss 2 Batsquatch: 15509u 2.0s falling boulder circle.
            var t2 = new EncounterWorldTracker();
            var s2 = new EncounterMechanicSink();
            var f2 = 1UL;
            var b2Pos = new Vector2(62f, -35f);
            var b2Ents = new[] { MakeBoss(BossEntityId, OidBatsquatch, b2Pos) };
            var now2 = Step(script, t2, s2, 20_000L, ref f2, b2Pos, b2Ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15509u, 20_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(64f, 0f, -33f)
                }
            ], out var act2);
            Assert.Equal(ArenaShape.CustomDiff, act2.CurrentBounds.Shape);
            Assert.Equal(1, s2.Hazards.Length);
            Assert.Equal(2.0f, s2.Hazards[0].EndSec - now2, precision: 2);

            // Boss 3 Eros: 15522u 5.5s SourceActor cone (fixes legacy 4.0s truncation).
            var t3 = new EncounterWorldTracker();
            var s3 = new EncounterMechanicSink();
            var f3 = 1UL;
            var b3Pos = new Vector2(17f, -538f);
            var b3Ents = new[] { MakeBoss(BossEntityId, OidEros, b3Pos) };
            var now3 = Step(script, t3, s3, 30_000L, ref f3, b3Pos, b3Ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15522u, 30_000L, 0, seq++, TargetObjectId: BossEntityId)
            ], out var act3);
            Assert.Equal(ArenaShape.Rect, act3.CurrentBounds.Shape);
            Assert.Equal(1, s3.Hazards.Length);
            Assert.Equal(HazardKind.Cone, s3.Hazards[0].Kind);
            Assert.Equal(5.5f, s3.Hazards[0].EndSec - now3, precision: 2);
            Assert.Equal(15522u, s3.HazardMeta[0].ActionId);

            // CastFinished clears Boss 3 hazard cleanly.
            Step(script, t3, s3, 35_500L, ref f3, b3Pos, b3Ents,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 15522u, 35_500L, 0, seq++, TargetObjectId: BossEntityId)
            ], out _);
            Assert.Equal(0, s3.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    private static EntitySnapshot MakeEventObj(ulong entityId, uint dataId, Vector2 posXZ, byte eventState = 0) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Friendly,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 0.5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: false,
        IsHostile: false,
        IsDead: false,
        InCombat: false,
        CurrentHp: 0u,
        MaxHp: 0u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.EventObj,
        EventState = eventState
    };

    private static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var lenSq = ab.LengthSquared();
        if (lenSq < 1e-8f)
            return Vector2.Distance(p, a);
        var t = Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
        return Vector2.Distance(p, a + (ab * t));
    }

    [Fact]
    public void Issue377_LozatlFury_UsesCastLocation_AndSolvesIntoSafeQuadrant()
    {
        // Reproduces Issue #377 (20261230_120543_T823_SMN_0039.jsonl, t=77.54s and t=132.78s):
        // Lozatl's Fury (15503/15504) casts from an offset CastLocation (e.g., (29.984, 304.982) rot=-PI/2)
        // covering the north half (Z in [295, 315]), while Ronkan Light (15725) covers the west half (X < 0).
        // Old SourceActor bug placed 15503 on the west half, leaving player at (0.369, 314.48) inside the real cleave.
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;

            var bossPos = new Vector2(-0.015f, 314.992f);
            var playerPos = new Vector2(0.369f, 314.480f);
            var castLocNorth = new Vector2(29.984f, 304.982f);
            const ulong WestStatueId = 0x4000_0201UL;

            var bossCasting = MakeBoss(BossEntityId, OidLozatl, bossPos, facingRad: -MathF.PI * 0.5f) with
            {
                IsCasting = true,
                CastActionId = 15503u,
                CastRemainingMs = 3700L,
                CastLocation = new Vector3(castLocNorth.X, 5.478f, castLocNorth.Y),
                CastRotation = -MathF.PI * 0.5f
            };
            var westStatue = MakeEventObj(WestStatueId, 0x1EAAC0u, new Vector2(-17f, 315f));
            var entities = new[] { bossCasting, westStatue };

            var nowSec = Step(script, tracker, sink, 77_540L, ref frameIdx, playerPos, entities,
            [
                new CombatEvent(CombatEventKind.EventObjectAnimation, WestStatueId, 0x00040008u, 74_000L, 0, seq++),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15503u, 77_540L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(castLocNorth.X, 5.478f, castLocNorth.Y)
                }
            ], out var active);

            Assert.Equal(2, sink.Hazards.Length);
            var found15503 = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 15503u)
                    continue;
                found15503 = true;
                Assert.Equal(castLocNorth.X, sink.Hazards[i].Origin.X, precision: 2);
                Assert.Equal(castLocNorth.Y, sink.Hazards[i].Origin.Y, precision: 2);
                Assert.True(sink.Hazards[i].SignedDistance(playerPos) < 0f,
                    $"Expected player at {playerPos} to be INSIDE 15503 north half-room cleave, got sdf={sink.Hazards[i].SignedDistance(playerPos):F3}.");
            }
            Assert.True(found15503, "Expected active 15503 hazard.");

            var arena = active.CurrentBounds.ToArenaBounds();
            var domain = WalkableDomain.FromArena(arena);
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };
            var res = solver.Solve(ws, in domain, sink.Hazards, GoalSpec.None(), SolverPlayerState.Standing(playerPos, 6.0f), nowSec, in cfg);

            Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
            Assert.True(res.NeedsMove);
            Assert.True(res.TargetPoint.X >= 0.20f && res.TargetPoint.Y >= 315.20f,
                $"Expected solver to move into SE safe quadrant (X>0, Z>315), got {res.TargetPoint}.");

            // Also verify diagonal cast #3 (t=132.78s, castLoc=(14.115, 286.702), rot=-0.785) hits player at (0.337, 313.875)
            // and 15504u uses CastLocation as well.
            Step(script, tracker, sink, 81_500L, ref frameIdx, playerPos, [MakeBoss(BossEntityId, OidLozatl, bossPos)],
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 15503u, 81_500L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 15725u, 82_000L, 0, seq++)
            ], out _);
            Assert.Equal(0, sink.Hazards.Length);

            var castLocDiag = new Vector2(14.115f, 286.702f);
            var bossDiag = MakeBoss(BossEntityId, OidLozatl, bossPos, facingRad: -0.785f) with
            {
                IsCasting = true,
                CastActionId = 15504u,
                CastRemainingMs = 3700L,
                CastLocation = new Vector3(castLocDiag.X, 5.478f, castLocDiag.Y),
                CastRotation = -0.785f
            };
            Step(script, tracker, sink, 132_780L, ref frameIdx, new Vector2(0.337f, 313.875f), [bossDiag],
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15504u, 132_780L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(castLocDiag.X, 5.478f, castLocDiag.Y)
                }
            ], out _);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(15504u, sink.HazardMeta[0].ActionId);
            Assert.Equal(castLocDiag.X, sink.Hazards[0].Origin.X, precision: 2);
            Assert.Equal(castLocDiag.Y, sink.Hazards[0].Origin.Y, precision: 2);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(0.337f, 313.875f)) < 0f);

            script.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Issue378_ErosHoundOutOfHeaven_StretchesBadTether57_AndReleasesOnGoodTether1()
    {
        // Reproduces Issue #378 part 1 (20261230_122548_T823_SMN_0052.jsonl, t=20.28s):
        // Boss Eros (17.17, -543.97) tethers player (17.32, -534.21, dist=9.76y) with bad tether 57u.
        // Script must own tethers 1u/57u and action 17080u, force StayOutside >= 20y, and release when server switches to good tether 1u.
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;

            var bossPos = new Vector2(17.17f, -543.97f);
            var playerPos = new Vector2(17.32f, -534.21f);
            var bossEnts = new[] { MakeBoss(BossEntityId, OidEros, bossPos, hitboxRadius: 7.02f) };

            var nowSec = Step(script, tracker, sink, 20_280L, ref frameIdx, playerPos, bossEnts,
            [
                new CombatEvent(CombatEventKind.Tether, BossEntityId, 57u, 20_280L, 0, seq++, TargetObjectId: SelfPlayerId)
            ], out var active);

            Assert.True(sink.EngineOwnedTetherIds.Contains(1u), "Expected good tether 1u owned.");
            Assert.True(sink.EngineOwnedTetherIds.Contains(57u), "Expected bad tether 57u owned.");
            Assert.True(sink.EngineOwnedActionIds.Contains(17080u), "Expected bad charge 17080u owned.");
            Assert.True(sink.HasGoal, "Bad tether 57u must emit mandatory StayOutside goal.");
            Assert.Equal(GoalKind.StayOutside, sink.Goal.Kind);
            Assert.True(sink.Goal.MinRangeYalms >= 19.5f, $"Expected stretch distance >= 19.5y, got {sink.Goal.MinRangeYalms:F2}.");

            var arena = active.CurrentBounds.ToArenaBounds();
            var domain = WalkableDomain.FromArena(arena);
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };
            var res = solver.Solve(ws, in domain, sink.Hazards, sink.Goal, SolverPlayerState.Standing(playerPos, 6.0f), nowSec, in cfg);

            // PairDistanceBand starts at nowSec so movement takes over immediately to stretch the tether.
            Assert.True(res.NeedsMove, "Solver must move player away from boss to stretch tether 57.");
            Assert.True(res.TargetMinHazardSdf >= 0f,
                $"Expected stretch target outside CoupledBand hazard (sdf>=0), got sdf={res.TargetMinHazardSdf:F2} at {res.TargetPoint}.");
            Assert.True(arena.SignedDistanceInside(res.TargetPoint, applyPlayerInset: true) >= -0.05f,
                $"Expected stretch target inside Eros arena, got {res.TargetPoint}.");
            Assert.True(Vector2.Distance(res.TargetPoint, bossPos) >= 19.5f,
                $"Expected stretch target >= 19.5y from boss, got {Vector2.Distance(res.TargetPoint, bossPos):F2}y at {res.TargetPoint}.");

            // Once stretched, server switches tether from 57u -> 1u (good): script must stop pushing player.
            Step(script, tracker, sink, 22_000L, ref frameIdx, res.TargetPoint, bossEnts,
            [
                new CombatEvent(CombatEventKind.Tether, BossEntityId, 1u, 22_000L, 0, seq++, TargetObjectId: SelfPlayerId)
            ], out _);
            Assert.False(sink.HasGoal, "Good tether 1u must release StayOutside goal.");

            // TetherBroken (ActionId=0, TargetObjectId=null) clears tether cleanly.
            Step(script, tracker, sink, 25_450L, ref frameIdx, res.TargetPoint, bossEnts,
            [
                new CombatEvent(CombatEventKind.TetherBroken, BossEntityId, 0u, 25_450L, 0, seq++)
            ], out _);
            Assert.False(sink.HasGoal);

            script.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Issue378_ErosPoisonPools_InhaleAndHeavingBreath_AvoidsSlidingThroughVoidzones()
    {
        // Reproduces Issue #378 part 2 (20261230_122548_T823_SMN_0052.jsonl, t=43s..62s and t=123s..138s):
        // 1) 15518u cast must emit 6y circle hazards during its 5.7s telegraph (not wait until OnEventCast);
        // 2) 16923u visual knockback omen must be owned so AutoHazardSensor does not emit an arena-wide lethal rect;
        // 3) 17168u Inhale (radial draw-in to (16.98, -557.37)) must dodge behind-pool shadow sectors;
        // 4) 15520u Heaving Breath (35y south knockback, stopAtWall=true) must pick clean slide corridors in Pattern 1 and Pattern 2.
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;

            var bossNorth = new Vector2(16.98f, -557.37f);
            Vector2[] pattern1Pools =
            [
                new(2.00f, -518.03f),
                new(31.75f, -518.03f),
                new(2.00f, -558.01f),
                new(31.75f, -558.01f),
                new(16.98f, -538.02f)
            ];

            // 1. 15518u 5.7s cast telegraph must emit all 5 circles before resolution.
            var bossMid = MakeBoss(BossEntityId, OidEros, new Vector2(17.20f, -541.74f), hitboxRadius: 7.02f);
            var helperEnts = new EntitySnapshot[6];
            helperEnts[0] = bossMid;
            var castEvents = new CombatEvent[5];
            for (var i = 0; i < 5; i++)
            {
                var hid = 0x4000_0500UL + (ulong)i;
                helperEnts[i + 1] = MakeBoss(hid, 9020u, new Vector2(17.22f, -541.73f), hitboxRadius: 0.5f);
                castEvents[i] = new CombatEvent(CombatEventKind.CastStarted, hid, 15518u, 43_530L, 0, seq++)
                {
                    EffectPositionYalms = new Vector3(pattern1Pools[i].X, -77f, pattern1Pools[i].Y)
                };
            }
            Step(script, tracker, sink, 43_530L, ref frameIdx, new Vector2(17.24f, -531.65f), helperEnts, castEvents, out var active);
            Assert.True(sink.EngineOwnedActionIds.Contains(16923u), "Visual knockback omen 16923u must be owned.");
            Assert.True(sink.EngineOwnedActionIds.Contains(17168u), "Inhale 17168u must be owned.");
            Assert.True(sink.EngineOwnedActionIds.Contains(15520u), "Heaving Breath 15520u must be owned.");
            Assert.Equal(5, sink.Hazards.Length);

            // Finish 15518 casts and spawn live 2004780u poison pool EventObjs.
            var finishEvents = new CombatEvent[5];
            for (var i = 0; i < 5; i++)
                finishEvents[i] = new CombatEvent(CombatEventKind.CastFinished, 0x4000_0500UL + (ulong)i, 15518u, 49_470L, 0, seq++);

            var p1Ents = new EntitySnapshot[6];
            p1Ents[0] = MakeBoss(BossEntityId, OidEros, bossNorth, facingRad: 0f, hitboxRadius: 7.02f) with
            {
                IsCasting = true,
                CastActionId = 17168u,
                CastRemainingMs = 3700L,
                CastLocation = new Vector3(bossNorth.X, -77f, bossNorth.Y),
                CastRotation = 0f
            };
            for (var i = 0; i < 5; i++)
                p1Ents[i + 1] = MakeEventObj(0x4000_0600UL + (ulong)i, 2004780u, pattern1Pools[i]);

            // 2. Pattern 1 Inhale (17168u): player at (17.24, -531.65) is directly behind center pool (16.98, -538.02).
            var inhaleStartPos = new Vector2(17.24f, -531.65f);
            var inhaleEvs = new CombatEvent[6];
            Array.Copy(finishEvents, inhaleEvs, 5);
            inhaleEvs[5] = new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 17168u, 52_800L, 0, seq++, TargetObjectId: BossEntityId)
            {
                EffectPositionYalms = new Vector3(bossNorth.X, -77f, bossNorth.Y)
            };
            var tInhale = Step(script, tracker, sink, 52_800L, ref frameIdx, inhaleStartPos, p1Ents, inhaleEvs, out _);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.True(sink.Knockbacks[0].StopAtWall);
            Assert.Equal(-50f, sink.Knockbacks[0].DistanceYalms);

            var arena = active.CurrentBounds.ToArenaBounds();
            var domain = WalkableDomain.FromArena(arena);
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };
            var inhaleRes = solver.Solve(ws, in domain, sink.Hazards, GoalSpec.None(), SolverPlayerState.Standing(inhaleStartPos, 6.0f), tInhale, in cfg);

            Assert.NotEqual(SolveTier.Unavoidable, inhaleRes.Tier);
            Assert.True(inhaleRes.NeedsMove, "Player directly behind center poison pool must move before Inhale.");
            for (var i = 0; i < pattern1Pools.Length; i++)
            {
                var minClear = DistancePointToSegment(pattern1Pools[i], inhaleRes.TargetPoint, bossNorth);
                Assert.True(minClear >= 5.95f,
                    $"Inhale pull segment {inhaleRes.TargetPoint}->{bossNorth} intersected pool #{i} at {pattern1Pools[i]} (dist={minClear:F2}y).");
            }

            // 3. Pattern 1 Heaving Breath (15520u): player sucked to bossNorth (16.98, -557.0), knocked 35y south (+Z).
            p1Ents[0] = MakeBoss(BossEntityId, OidEros, bossNorth, facingRad: 0f, hitboxRadius: 7.02f) with
            {
                IsCasting = true,
                CastActionId = 15520u,
                CastRemainingMs = 3200L,
                CastLocation = new Vector3(bossNorth.X, -77f, bossNorth.Y),
                CastRotation = 0f
            };
            var breathStartPos = new Vector2(16.98f, -557.0f);
            var tBreath1 = Step(script, tracker, sink, 58_910L, ref frameIdx, breathStartPos, p1Ents,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 17168u, 56_770L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15520u, 58_910L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(bossNorth.X, -77f, bossNorth.Y)
                }
            ], out _);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.True(sink.Knockbacks[0].StopAtWall);
            Assert.Equal(35f, sink.Knockbacks[0].DistanceYalms);

            var breath1Res = solver.Solve(ws, in domain, sink.Hazards, GoalSpec.None(), SolverPlayerState.Standing(breathStartPos, 6.0f), tBreath1, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, breath1Res.Tier);
            Assert.True(breath1Res.NeedsMove, "Player at center X=17 must shift to a clean north-south lane before Heaving Breath.");
            var breath1Land = new Vector2(breath1Res.TargetPoint.X, MathF.Min(-518.5f, breath1Res.TargetPoint.Y + 35f));
            for (var i = 0; i < pattern1Pools.Length; i++)
            {
                var minClear = DistancePointToSegment(pattern1Pools[i], breath1Res.TargetPoint, breath1Land);
                Assert.True(minClear >= 5.95f,
                    $"Pattern 1 Breath slide {breath1Res.TargetPoint}->{breath1Land} intersected pool #{i} at {pattern1Pools[i]} (dist={minClear:F2}y).");
            }

            // 4. Pattern 2 Heaving Breath (exact #378 F1 t=133.02s: 5 center cluster pools + East baited pool at (31.8, -550)).
            // Only the West edge lane (X in [3.0, 5.0]) has a clean 35y south slide!
            script.ResetRun();
            var tracker2 = new EncounterWorldTracker();
            var sink2 = new EncounterMechanicSink();
            var frameIdx2 = 1UL;
            Vector2[] pattern2Pools =
            [
                new(14.0f, -533.0f),
                new(20.0f, -543.0f),
                new(23.0f, -533.0f),
                new(31.8f, -550.0f),
                new(11.0f, -543.0f),
                new(17.0f, -538.0f)
            ];
            var p2Ents = new EntitySnapshot[7];
            p2Ents[0] = MakeBoss(BossEntityId, OidEros, bossNorth, facingRad: 0f, hitboxRadius: 7.02f) with
            {
                IsCasting = true,
                CastActionId = 15520u,
                CastRemainingMs = 3200L,
                CastLocation = new Vector3(bossNorth.X, -77f, bossNorth.Y),
                CastRotation = 0f
            };
            for (var i = 0; i < pattern2Pools.Length; i++)
                p2Ents[i + 1] = MakeEventObj(0x4000_0700UL + (ulong)i, 2004780u, pattern2Pools[i]);

            var tBreath2 = Step(script, tracker2, sink2, 133_020L, ref frameIdx2, breathStartPos, p2Ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15520u, 133_020L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(bossNorth.X, -77f, bossNorth.Y)
                }
            ], out _);

            var breath2Res = solver.Solve(ws, in domain, sink2.Hazards, GoalSpec.None(), SolverPlayerState.Standing(breathStartPos, 6.0f), tBreath2, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, breath2Res.Tier);
            Assert.True(breath2Res.TargetPoint.X <= 5.05f,
                $"Expected Pattern 2 Breath to choose West clean lane (X<=5.0) avoiding East baited pool (31.8,-550), got {breath2Res.TargetPoint}.");
            var breath2Land = new Vector2(breath2Res.TargetPoint.X, MathF.Min(-518.5f, breath2Res.TargetPoint.Y + 35f));
            for (var i = 0; i < pattern2Pools.Length; i++)
            {
                var minClear = DistancePointToSegment(pattern2Pools[i], breath2Res.TargetPoint, breath2Land);
                Assert.True(minClear >= 5.95f,
                    $"Pattern 2 Breath slide {breath2Res.TargetPoint}->{breath2Land} intersected pool #{i} at {pattern2Pools[i]} (dist={minClear:F2}y).");
            }

            // CastFinished clears Heaving Breath knockback + knockback-dependent hazards cleanly.
            Step(script, tracker2, sink2, 136_500L, ref frameIdx2, breath2Res.TargetPoint,
                [MakeBoss(BossEntityId, OidEros, bossNorth, hitboxRadius: 7.02f)],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 15520u, 136_500L, 0, seq++, TargetObjectId: BossEntityId)],
                out _);
            Assert.Equal(0, sink2.Knockbacks.Length);
            Assert.Equal(0, sink2.Hazards.Length);

            script.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
