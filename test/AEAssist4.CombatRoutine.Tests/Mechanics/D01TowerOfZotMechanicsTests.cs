using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d01tower_of_zot</c> (The Tower of Zot, Territory 952, CFC 783):
/// verifies all 3 boss arenas via SyncActiveBoss, three-bucket ownership, explicit CN Lumina
/// SimpleAoeComponent durations and origins for all 17 updated calls (14 SourceActor, 3 CastLocation),
/// and ResetRun cleanup.
/// </summary>
public sealed class D01TowerOfZotMechanicsTests
{
    private const uint TerritoryZot = 952u;
    private const uint OidBoss1 = 0x33EEu;
    private const uint OidBoss2 = 0x33EFu;
    private const uint OidBoss3 = 0x33F1u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d01zot_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d01tower_of_zot", "scripts", "D01towerOfZotEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d01tower_of_zot script compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient temp cleanup failures.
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

    private static EntitySnapshot MakeNpc(ulong entityId, uint dataId, Vector2 posXZ) => new(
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
        CurrentHp: 500_000u,
        MaxHp: 500_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: SelfPlayerId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float StepBoss(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        out EncounterModule activeModule)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryZot, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 81,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 50_000u,
                MaxHp: 50_000u,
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
                Role = JobRole.Tank
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 81, 50_000u, 50_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.WhiteMage, 81, 35_000u, 35_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(playerXZ.X + 4f, 0f, playerXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var module = script.SyncActiveBoss(in frame);
        Assert.NotNull(module);
        activeModule = module!;
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void AllThreeBosses_BoundedArenas_AndOwnershipBuckets_AreComplete()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);
            ulong frameIdx = 1UL;

            // Boss 1: Minduruva
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(68f, -120f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss1, new Vector2(68f, -124f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(68f, -124f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(100f, -124f)));
                uint[] b1Actions = [25244u, 25245u, 25246u, 25247u, 25238u, 25240u, 25237u, 25239u, 25248u];
                for (var i = 0; i < b1Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b1Actions[i]), $"Missing B1 action {b1Actions[i]}");
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 198u));
            }

            // Boss 2: Sanduruva
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(-258f, -22f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss2, new Vector2(-258f, -26f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-258f, -26f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-220f, -26f)));
                uint[] b2Actions = [25252u, 25256u, 25251u, 25257u, 25255u, 25253u];
                for (var i = 0; i < b2Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b2Actions[i]), $"Missing B2 action {b2Actions[i]}");
            }

            // Boss 3: Magus Sisters
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 3_000L, ref frameIdx,
                    new Vector2(-27.5f, -46f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss3, new Vector2(-27.5f, -49.5f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-27.5f, -49.5f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(10f, -49.5f)));
                uint[] b3Actions = [25281u, 25279u, 25268u, 25267u, 25266u, 25272u, 25271u, 25270u, 25269u, 25265u, 25264u, 25263u, 25275u, 25278u, 25286u, 25259u, 25273u, 25290u, 25280u];
                for (var i = 0; i < b3Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b3Actions[i]), $"Missing B3 action {b3Actions[i]}");
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AllSeventeenSimpleAoes_VerifyLuminaDurationsAndOrigins_AndResetRun()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            ulong frameIdx = 1UL;
            ushort seq = 1;
            var decoyCastLoc = new Vector2(0f, 0f);

            // Boss 1: 4 SourceActor (all 4.0f)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(68f, -124f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss1, pos) };
                var t0 = StepBoss(script, tracker, sink, 10_000L, ref frameIdx, pos, entities,
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25238u, 10_000L, seq++, 1UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25240u, 10_000L, seq++, 2UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25237u, 10_000L, seq++, 3UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25239u, 10_000L, seq++, 4UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }
                    ], out var mod);
                Assert.Equal(4, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var expectedOrigin = sink.HazardMeta[i].ActionId == 25237u ? decoyCastLoc : pos;
                    Assert.Equal(expectedOrigin, sink.Hazards[i].Origin);
                    Assert.Equal(4.0f, sink.Hazards[i].EndSec - t0, 2);
                }
                mod.ResetRun();
            }

            // Boss 2: 25256u (2.0f SA), 25251u (4.0f SA)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(-258f, -26f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss2, pos) };
                var t0 = StepBoss(script, tracker, sink, 20_000L, ref frameIdx, pos, entities,
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25256u, 20_000L, seq++, 5UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25251u, 20_000L, seq++, 6UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }
                    ], out var mod);
                Assert.Equal(2, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var aid = sink.HazardMeta[i].ActionId;
                    Assert.Equal(aid == 25256u ? decoyCastLoc : pos, sink.Hazards[i].Origin);
                    var expected = aid == 25256u ? 2.0f : 4.0f;
                    Assert.Equal(expected, sink.Hazards[i].EndSec - t0, 2);
                }
                mod.ResetRun();
            }

            // Boss 3: 11 SimpleAoeComponent (3 CastLocation, 8 SourceActor) + ResetRun cleanup
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(-27.5f, -49.5f);
                var castLoc = new Vector2(-20f, -44f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss3, pos) };
                var t0 = StepBoss(script, tracker, sink, 30_000L, ref frameIdx, pos, entities,
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25268u, 30_000L, seq++, 7UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25267u, 30_000L, seq++, 8UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25266u, 30_000L, seq++, 9UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25271u, 30_000L, seq++, 10UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25270u, 30_000L, seq++, 11UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25269u, 30_000L, seq++, 12UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25264u, 30_000L, seq++, 13UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25263u, 30_000L, seq++, 14UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25275u, 30_000L, seq++, 15UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25278u, 30_000L, seq++, 16UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25286u, 30_000L, seq++, 17UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }
                    ], out var mod);
                Assert.Equal(11, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var aid = sink.HazardMeta[i].ActionId;
                    var expectedOrigin = aid is 25268u or 25270u or 25269u
                        ? castLoc
                        : (aid is 25267u or 25271u or 25264u or 25263u or 25275u ? decoyCastLoc : pos);
                    var expectedDur = aid switch
                    {
                        25268u => 5.0f,
                        25275u => 2.0f,
                        25263u or 25278u or 25286u => 4.0f,
                        _ => 3.0f
                    };
                    Assert.Equal(expectedOrigin, sink.Hazards[i].Origin);
                    Assert.Equal(expectedDur, sink.Hazards[i].EndSec - t0, 2);
                }

                mod.ResetRun();
                StepBoss(script, tracker, sink, 31_000L, ref frameIdx, pos, entities, Array.Empty<CombatEvent>(), out _);
                Assert.True(sink.Hazards.Length == 0, $"Expected 0 hazards after ResetRun, got {sink.Hazards.Length}");
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
