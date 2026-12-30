using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d08akadaemia_anyder</c> (Akadaemia Anyder, Territory 841, CFC 661):
/// verifies all 3 boss arenas via SyncActiveBoss, three-bucket ownership including all 3 FFLogs
/// headmarkers (135/120/188u), explicit CN Lumina SimpleAoeComponent durations and origins
/// (incl. 15.0s 15903u and 8.0s 15882/15883u), and ResetRun cleanup.
/// </summary>
public sealed class D08AkadaemiaAnyderMechanicsTests
{
    private const uint TerritoryAnyder = 841u;
    private const uint OidBoss1 = 0x27ABu;
    private const uint OidBoss2 = 0x249Eu;
    private const uint OidBoss3 = 0x28DAu;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d08aa_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d08akadaemia_anyder", "scripts", "D08akadaemiaAnyderEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d08akadaemia_anyder script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryAnyder, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 80,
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
                CurrentTargetObjectId: BossEntityId)
            {
                Role = JobRole.Tank
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 80, 45_000u, 45_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.WhiteMage, 80, 32_000u, 32_000u, 10_000u, 10_000u, false)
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
    public void AllThreeBosses_BoundedArenas_AndHeadmarkerOwnership_MatchFFLogs()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);
            ulong frameIdx = 1UL;

            // Boss 1: Cladoselache (HM 135u == 15877u)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(-305f, 215f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss1, new Vector2(-305f, 211.5f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-305f, 211.5f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-270f, 211.5f)));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 135u));
                uint[] b1Actions = [15877u, 15880u, 15882u, 15883u, 15881u, 15876u, 15878u];
                for (var i = 0; i < b1Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b1Actions[i]), $"Missing B1 action {b1Actions[i]}");
            }

            // Boss 2: Morbol Marquis (HM 120u == 15893u)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(-224f, -34f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss2, new Vector2(-224f, -38f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-224f, -38f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-180f, -38f)));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 120u));
                uint[] b2Actions = [15888u, 15889u, 15890u, 15892u, 15893u, 15894u, 15895u];
                for (var i = 0; i < b2Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b2Actions[i]), $"Missing B2 action {b2Actions[i]}");
            }

            // Boss 3: Quetzalcoatl (HM 188u == 15899u)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 3_000L, ref frameIdx,
                    new Vector2(0f, -375f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss3, new Vector2(0f, -379f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, -379f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(30f, -379f)));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 188u));
                uint[] b3Actions = [15899u, 15900u, 15903u, 15906u, 15907u, 15908u, 15904u, 15901u];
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
    public void AllSevenSimpleAoes_VerifyLuminaDurationsAndOrigins_AndResetRun()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            ulong frameIdx = 1UL;
            ushort seq = 1;
            var decoyCastLoc = new Vector2(100f, 100f);

            // Boss 1: 15880(4f SA), 15882(8f CL), 15883(8f CL), 15881(3.5f SA)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(-305f, 211.5f);
                var castLoc = new Vector2(-298f, 215f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss1, pos) };
                var t0 = StepBoss(script, tracker, sink, 10_000L, ref frameIdx, pos, entities,
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15880u, 10_000L, seq++, 1UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15882u, 10_000L, seq++, 2UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15883u, 10_000L, seq++, 3UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15881u, 10_000L, seq++, 4UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }
                    ], out var mod);
                Assert.Equal(4, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var aid = sink.HazardMeta[i].ActionId;
                    var expectedOrigin = aid is 15882u or 15883u
                        ? castLoc
                        : (aid == 15881u ? decoyCastLoc : pos);
                    var expectedDur = aid switch { 15882u or 15883u => 8.0f, 15881u => 3.5f, _ => 4.0f };
                    Assert.Equal(expectedOrigin, sink.Hazards[i].Origin);
                    Assert.Equal(expectedDur, sink.Hazards[i].EndSec - t0, 2);
                }
                mod.ResetRun();
            }

            // Boss 3: 15900(4.7f CL), 15903(15.0f SA), 15906(5.0f SA) + ResetRun cleanup
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(0f, -379f);
                var castLoc = new Vector2(5f, -374f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss3, pos) };
                var t0 = StepBoss(script, tracker, sink, 20_000L, ref frameIdx, pos, entities,
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15900u, 20_000L, seq++, 5UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15903u, 20_000L, seq++, 6UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 15906u, 20_000L, seq++, 7UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }
                    ], out var mod);
                Assert.Equal(3, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var aid = sink.HazardMeta[i].ActionId;
                    var expectedOrigin = aid == 15900u ? castLoc : decoyCastLoc;
                    var expectedDur = aid switch { 15900u => 4.7f, 15903u => 15.0f, _ => 5.0f };
                    Assert.Equal(expectedOrigin, sink.Hazards[i].Origin);
                    Assert.Equal(expectedDur, sink.Hazards[i].EndSec - t0, 2);
                }

                mod.ResetRun();
                StepBoss(script, tracker, sink, 21_000L, ref frameIdx, pos, entities, Array.Empty<CombatEvent>(), out _);
                Assert.True(sink.Hazards.Length == 0, $"Expected 0 hazards after ResetRun, got {sink.Hazards.Length}");
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
