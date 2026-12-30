using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d03qitana_ravel</c> (The Qitana Ravel, Territory 823, CFC 651):
/// verifies D030 Ronkan Dreamer removes Unbounded and dynamically snaps between verified north/south
/// LVD_Gimmick_01 courtyards without overlapping Boss 1 Lozatl, explicit Lumina SimpleAoe durations/origins
/// (Boss 3 15522/15526/15527 5.5s, Boss 2 15509/15510/15511 2.0s, Boss 1 15498 3.0s, D030 15923 3.0s SourceActor / 17387 3.0s),
/// preserved Boss 1/2/3 components, and clean ResetRun/CastFinished teardown.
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

            // Boss 1 Lozatl: 15498u 3.0s circle + 15503u 4.0s SourceActor rect.
            var t1 = new EncounterWorldTracker();
            var s1 = new EncounterMechanicSink();
            var f1 = 1UL;
            var b1Pos = new Vector2(0f, 315f);
            var b1Ents = new[] { MakeBoss(BossEntityId, OidLozatl, b1Pos) };
            var now1 = Step(script, t1, s1, 10_000L, ref f1, b1Pos, b1Ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15498u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(5f, 0f, 315f)
                },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15503u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(12f, 0f, 330f)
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
                    Assert.Equal(b1Pos.X, s1.Hazards[i].Origin.X, precision: 2);
                    Assert.Equal(b1Pos.Y, s1.Hazards[i].Origin.Y, precision: 2);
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
}
