using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d05origenics</c> (Origenics, Territory 1208, CFC 825):
/// verifies all 4 stage arenas via SyncActiveBoss, three-bucket ownership, explicit Lumina
/// SimpleAoeComponent durations and SourceActor/CastLocation origins for all 11 migrated calls,
/// and ResetRun cleanup.
/// </summary>
public sealed class D05OrigenicsMechanicsTests
{
    private const uint TerritoryOrigenics = 1208u;

    private const uint OidAerostat = 0x41E2u;
    private const uint OidBoss1 = 0x4185u;
    private const uint OidBoss2 = 0x4170u;
    private const uint OidBoss3 = 0x417Du;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d05origenics_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d05origenics", "scripts", "D05OrigenicsEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d05origenics script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryOrigenics, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 99,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 120_000u,
                MaxHp: 120_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 99, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.WhiteMage, 99, 90_000u, 90_000u, 10_000u, 10_000u, false)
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
    public void AllStages_BoundedArenas_AndOwnershipBuckets_AreComplete()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(4, script.BossStageCount);
            ulong frameIdx = 1UL;

            // Aerostat
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(-116f, -80f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidAerostat, new Vector2(-116f, -80f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(ContainsId(sink.EngineOwnedActionIds, 38328u));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, 35428u));
            }

            // Boss 1: Herpekaris
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(-88f, -176f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss1, new Vector2(-88f, -180f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-88f, -180f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-50f, -180f)));
                uint[] b1Actions = [36519u, 36518u, 36473u, 36474u, 37921u, 36460u, 38518u, 38519u, 36463u, 36465u, 36466u, 36467u, 36469u, 36470u, 36471u];
                for (var i = 0; i < b1Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b1Actions[i]), $"Missing B1 action {b1Actions[i]}");
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 345u));
            }

            // Boss 2: Deceiver
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 3_000L, ref frameIdx,
                    new Vector2(-172f, -138f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss2, new Vector2(-172f, -142f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-172f, -142f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-130f, -142f)));
                uint[] b2Actions = [36370u, 36372u, 36365u, 36366u, 36371u, 36367u, 38320u, 36373u, 36426u, 38807u, 39736u];
                for (var i = 0; i < b2Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b2Actions[i]), $"Missing B2 action {b2Actions[i]}");
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 345u));
            }

            // Boss 3: Ambrose
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 4_000L, ref frameIdx,
                    new Vector2(190f, 4f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss3, new Vector2(190f, 0f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(190f, 0f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(240f, 0f)));
                uint[] b3Actions = [36428u, 36429u, 39233u, 39072u, 36431u, 36436u, 36437u, 36433u, 36434u, 36438u, 38953u, 38954u];
                for (var i = 0; i < b3Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b3Actions[i]), $"Missing B3 action {b3Actions[i]}");
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 376u));
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MigratedSimpleAoes_VerifyLuminaDurationsAndOrigins_AcrossAerostatDeceiverAndAmbrose()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            ulong frameIdx = 1UL;
            ushort seq = 1;
            var decoyCastLoc = new Vector2(0f, 0f);

            // Aerostat: 38328u (4.0f SA), 35428u (3.0f CL)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(-116f, -80f);
                var castLoc = new Vector2(-110f, -76f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidAerostat, pos) };
                var t0 = StepBoss(script, tracker, sink, 10_000L, ref frameIdx, pos, entities,
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 38328u, 10_000L, seq++, 1UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 35428u, 10_000L, seq++, 2UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) }
                    ], out var mod);
                Assert.Equal(2, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var aid = sink.HazardMeta[i].ActionId;
                    if (aid == 38328u) { Assert.Equal(decoyCastLoc, sink.Hazards[i].Origin); Assert.Equal(4.0f, sink.Hazards[i].EndSec - t0, 2); }
                    else if (aid == 35428u) { Assert.Equal(castLoc, sink.Hazards[i].Origin); Assert.Equal(3.0f, sink.Hazards[i].EndSec - t0, 2); }
                }
                mod.ResetRun();
            }

            // Boss 2 Deceiver: all 4 are SourceActor (36370:8f, 36372:5f, 36365:4.7f, 36366:5f)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(-172f, -142f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss2, pos) };
                var t0 = StepBoss(script, tracker, sink, 20_000L, ref frameIdx, pos, entities,
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36370u, 20_000L, seq++, 3UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36372u, 20_000L, seq++, 4UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36365u, 20_000L, seq++, 5UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36366u, 20_000L, seq++, 6UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }
                    ], out var mod);
                Assert.Equal(4, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    Assert.Equal(decoyCastLoc, sink.Hazards[i].Origin);
                    var expected = sink.HazardMeta[i].ActionId switch { 36370u => 8.0f, 36365u => 4.7f, _ => 5.0f };
                    Assert.Equal(expected, sink.Hazards[i].EndSec - t0, 2);
                }
                mod.ResetRun();
            }

            // Boss 3 Ambrose: 36428(10f SA), 36429(6f CL), 39233(5f SA), 39072(9.8f SA), 36431(1f SA)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(190f, 0f);
                var castLoc = new Vector2(198f, 6f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss3, pos) };
                var t0 = StepBoss(script, tracker, sink, 30_000L, ref frameIdx, pos, entities,
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36428u, 30_000L, seq++, 7UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36429u, 30_000L, seq++, 8UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 39233u, 30_000L, seq++, 9UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 39072u, 30_000L, seq++, 10UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36431u, 30_000L, seq++, 11UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }
                    ], out var mod);
                Assert.Equal(5, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var aid = sink.HazardMeta[i].ActionId;
                    var expectedOrigin = aid == 36429u ? castLoc : decoyCastLoc;
                    var expectedDur = aid switch { 36428u => 10.0f, 36429u => 6.0f, 39233u => 5.0f, 39072u => 9.8f, _ => 1.0f };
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
