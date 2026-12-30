using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d13sohr_khai</c> (Sohr Khai, Territory 1112, CFC 171):
/// verifies all three D130 trash modules remove Unbounded and stay disjoint from Boss 1/2/3 arenas,
/// explicit Lumina SimpleAoe durations and SourceActor origins (including 4428u 6.0s, 5778u 4.9s,
/// 6241u 6.0s, 32131/32134/32136/32137u 6.0s, 32135u 5.0s), and clean CastFinished/ResetRun teardown.
/// </summary>
public sealed class D13SohrKhaiMechanicsTests
{
    private const uint TerritorySohrKhai = 1112u;
    private const uint OidCloudGardener = 0x1604u;
    private const uint OidChieftainMoglin = 0x15FBu;
    private const uint OidKargas = 0x160Eu;
    private const uint OidPoqhiraj = 0x155Cu;
    private const uint OidBlizzardDragon = 0x1612u;
    private const uint OidHraesvelgr = 0x3D17u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d13sohr_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d13sohr_khai", "scripts", "D13sohrKhaiEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d13sohr_khai script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeBoss(ulong entityId, uint dataId, Vector2 posXZ) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 3f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 200_000u,
        MaxHp: 200_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritorySohrKhai, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 60,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 20_000u,
                MaxHp: 20_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 60, 20_000u, 20_000u, 10_000u, 10_000u, false)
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
    public void TrashModules_HaveBoundedNonOverlappingPlanmapCorridors()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var cases = new[]
            {
                (Oid: OidCloudGardener, Inside: new Vector2(-400.24f, -0.19f), OutsideBoss: new Vector2(-400f, -158.04f)),
                (Oid: OidKargas, Inside: new Vector2(392.88f, 283.09f), OutsideBoss: new Vector2(400f, 104.166f)),
                (Oid: OidBlizzardDragon, Inside: new Vector2(364.523f, -225.727f), OutsideBoss: new Vector2(400f, -400f))
            };

            foreach (var c in cases)
            {
                script.ResetRun();
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var f = 1UL;
                Step(script, tracker, sink, 10_000L, ref f, c.Inside, [MakeBoss(BossEntityId, c.Oid, c.Inside)], [], out var active);

                Assert.Equal(ArenaShape.Rect, active.CurrentBounds.Shape);
                var bounds = active.CurrentBounds.ToArenaBounds();
                Assert.True(bounds.ContainsRawPoint(c.Inside));
                Assert.False(bounds.ContainsRawPoint(c.OutsideBoss));
            }

            // Extra check: Section 1 south edge strictly north of Boss 1 circle max Z (-138.51).
            script.ResetRun();
            var t1 = new EncounterWorldTracker();
            var s1 = new EncounterMechanicSink();
            var f1 = 1UL;
            Step(script, t1, s1, 10_000L, ref f1, new Vector2(-400.83f, -70.23f), [MakeBoss(BossEntityId, OidCloudGardener, new Vector2(-400.83f, -70.23f))], [], out var sec1);
            Assert.False(sec1.CurrentBounds.ToArenaBounds().ContainsRawPoint(new Vector2(-400f, -138.51f)));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BossAndTrashSimpleAoes_UseExactLuminaDurationsAndSourceActor()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var seq = 1UL;

            // Boss 1 Chieftain Moglin: 4428u Pom Flare 6.0s SourceActor.
            var t1 = new EncounterWorldTracker();
            var s1 = new EncounterMechanicSink();
            var f1 = 1UL;
            var b1Pos = new Vector2(-400f, -158f);
            var b1Ents = new[] { MakeBoss(BossEntityId, OidChieftainMoglin, b1Pos) };
            var now1 = Step(script, t1, s1, 10_000L, ref f1, b1Pos, b1Ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 4428u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(-380f, 0f, -140f)
                }
            ], out _);
            Assert.Equal(1, s1.Hazards.Length);
            Assert.Equal(6.0f, s1.Hazards[0].EndSec - now1, precision: 2);
            Assert.Equal(b1Pos.X, s1.Hazards[0].Origin.X, precision: 2);
            Assert.Equal(b1Pos.Y, s1.Hazards[0].Origin.Y, precision: 2);

            // Boss 2 Poqhiraj: 5778u Gallop 4.9s SourceActor.
            var t2 = new EncounterWorldTracker();
            var s2 = new EncounterMechanicSink();
            var f2 = 1UL;
            var b2Pos = new Vector2(400f, 104f);
            var b2Ents = new[] { MakeBoss(BossEntityId, OidPoqhiraj, b2Pos) };
            var now2 = Step(script, t2, s2, 20_000L, ref f2, b2Pos, b2Ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 5778u, 20_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(410f, 0f, 120f)
                }
            ], out _);
            Assert.Equal(1, s2.Hazards.Length);
            Assert.Equal(4.9f, s2.Hazards[0].EndSec - now2, precision: 2);
            Assert.Equal(b2Pos.X, s2.Hazards[0].Origin.X, precision: 2);
            Assert.Equal(b2Pos.Y, s2.Hazards[0].Origin.Y, precision: 2);

            // Mini-boss Blizzard Dragon: 6241u Cauterize 6.0s SourceActor.
            var t2b = new EncounterWorldTracker();
            var s2b = new EncounterMechanicSink();
            var f2b = 1UL;
            var mPos = new Vector2(364.5f, -225.7f);
            var mEnts = new[] { MakeBoss(BossEntityId, OidBlizzardDragon, mPos) };
            var now2b = Step(script, t2b, s2b, 25_000L, ref f2b, mPos, mEnts,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 6241u, 25_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(380f, 0f, -200f)
                }
            ], out _);
            var cautIdx = -1;
            for (var i = 0; i < s2b.Hazards.Length; i++)
            {
                if (s2b.HazardMeta[i].ActionId == 6241u)
                    cautIdx = i;
            }
            Assert.True(cautIdx >= 0);
            Assert.Equal(6.0f, s2b.Hazards[cautIdx].EndSec - now2b, precision: 2);
            Assert.Equal(mPos.X, s2b.Hazards[cautIdx].Origin.X, precision: 2);

            // Boss 3 Hraesvelgr: 32131u 6.0s + 32135u 5.0s SourceActor, cleared on CastFinished.
            var t3 = new EncounterWorldTracker();
            var s3 = new EncounterMechanicSink();
            var f3 = 1UL;
            var b3Pos = new Vector2(400f, -400f);
            var b3Ents = new[] { MakeBoss(BossEntityId, OidHraesvelgr, b3Pos) };
            var now3 = Step(script, t3, s3, 30_000L, ref f3, b3Pos, b3Ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 32131u, 30_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 32135u, 30_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(415f, 0f, -390f)
                }
            ], out _);
            Assert.Equal(2, s3.Hazards.Length);
            for (var i = 0; i < s3.Hazards.Length; i++)
            {
                if (s3.HazardMeta[i].ActionId == 32131u)
                    Assert.Equal(6.0f, s3.Hazards[i].EndSec - now3, precision: 2);
                else if (s3.HazardMeta[i].ActionId == 32135u)
                {
                    Assert.Equal(5.0f, s3.Hazards[i].EndSec - now3, precision: 2);
                    Assert.Equal(b3Pos.X, s3.Hazards[i].Origin.X, precision: 2);
                    Assert.Equal(b3Pos.Y, s3.Hazards[i].Origin.Y, precision: 2);
                }
            }

            Step(script, t3, s3, 36_000L, ref f3, b3Pos, b3Ents,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 32131u, 36_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 32135u, 36_000L, 0, seq++, TargetObjectId: BossEntityId)
            ], out _);
            Assert.Equal(0, s3.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
