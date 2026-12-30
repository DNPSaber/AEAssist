using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d10pharossiriushard</c> (Pharos Sirius (Hard), Territory 510, CFC 40):
/// verifies all 3 boss arenas, strict isolation from normal Pharos Sirius (d17pharossirius, T160),
/// boss-scoped cleaves (5307u, 5319u), explicit CN Lumina SimpleAoe durations and origins,
/// FFLogs-verified prey marker/tether ownership (61u, 45u, 17u, 6u), and ResetRun cleanup.
/// </summary>
public sealed class D10PharosSiriusHardMechanicsTests
{
    private const uint TerritoryPharosHard = 510u;

    private const uint OidGhrah = 0x143Cu;
    private const uint OidGhrahAdd = 0x143Du;
    private const uint OidBeGu = 0x1441u;
    private const uint OidBeGuAdd = 0x1443u;
    private const uint OidProgenitrix = 0x1447u;

    private const uint AidB1Cleave = 5307u;
    private const uint AidB1Rect = 5310u;
    private const uint AidB1Cone = 5312u;
    private const uint AidB1Prey = 5305u;
    private const uint IconPrey = 61u;
    private const uint TetherPrey = 45u;

    private const uint AidB2Cleave = 5319u;
    private const uint AidB2Proximity = 5317u;
    private const uint AidB2Puddle = 5320u;
    private const uint TetherSlime = 17u;
    private const uint TetherEngine = 6u;

    private const uint AidB3BigBang = 5327u;
    private const uint AidB3GroundBlast = 5323u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d10pharoshard_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d10pharossiriushard", "scripts", "D10pharossiriushardEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d10pharossiriushard script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeNpc(
        ulong entityId,
        uint dataId,
        Vector2 posXZ,
        ulong? targetObjectId = null) => new(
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
        CurrentTargetObjectId: targetObjectId ?? SelfPlayerId)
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
            Header = new CombatFrameHeader(nowMs, TerritoryPharosHard, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 60,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 25_000u,
                MaxHp: 25_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 60, 25_000u, 25_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 60, 18_000u, 18_000u, 10_000u, 10_000u, false)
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
    public void AllThreeBosses_HaveBoundedArenasOwnership_AndExcludeNormalPharosIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);
            ulong frameIdx = 1UL;
            uint[] normalForbidden = [1482u, 1483u, 1484u, 1485u, 1486u, 1487u, 1488u, 1491u, 1494u, 1498u, 1499u, 1502u, 1542u, 1658u, 1674u];

            // Boss 1: Ghrah Luminary
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(0f, 6f), new EntitySnapshot[] { MakeNpc(BossEntityId, OidGhrah, new Vector2(0f, 0f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, 0f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(25f, 0f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB1Cleave));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB1Rect));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB1Cone));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB1Prey));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconPrey));
                Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherPrey));
                for (var i = 0; i < normalForbidden.Length; i++)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, normalForbidden[i]));
            }

            // Boss 2: Be'Gu
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(42f, -50f), new EntitySnapshot[] { MakeNpc(BossEntityId, OidBeGu, new Vector2(42f, -56f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(42f, -56f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(80f, -56f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB2Cleave));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB2Proximity));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB2Puddle));
                Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherSlime));
                Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherEngine));
                for (var i = 0; i < normalForbidden.Length; i++)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, normalForbidden[i]));
            }

            // Boss 3: Progenitrix
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 3_000L, ref frameIdx,
                    new Vector2(-95f, -285f), new EntitySnapshot[] { MakeNpc(BossEntityId, OidProgenitrix, new Vector2(-95.4f, -291.7f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-95.4f, -291.7f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-130f, -291.7f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB3BigBang));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB3GroundBlast));
                for (var i = 0; i < normalForbidden.Length; i++)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, normalForbidden[i]));
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BossScopedCleaves_LuminaDurationsAndOrigins_AndResetRun_WorkCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Boss 1: add targeting ally must NOT emit 5307u; boss targeting ally MUST emit it; 5310u/5312u use 3.0s SA
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 10_000L, ref frameIdx,
                    new Vector2(0f, 6f),
                    new EntitySnapshot[]
                    {
                        MakeNpc(BossEntityId, OidGhrah, new Vector2(0f, 0f), targetObjectId: SelfPlayerId),
                        MakeNpc(AddEntityId, OidGhrahAdd, new Vector2(5f, 0f), targetObjectId: Ally1Id)
                    },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(0, sink.Hazards.Length);

                var bossPos = new Vector2(1f, 2f);
                var nowSec = StepBoss(script, tracker, sink, 11_000L, ref frameIdx,
                    new Vector2(0f, 6f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidGhrah, bossPos, targetObjectId: Ally1Id) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB1Rect, 11_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(10f, 0f, 10f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB1Cone, 11_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(10f, 0f, 10f)
                        }
                    ],
                    out var b1Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var aid = sink.HazardMeta[i].ActionId;
                    if (aid == AidB1Cleave) matched++;
                    else if (aid is AidB1Rect or AidB1Cone)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                        matched++;
                    }
                }
                Assert.Equal(3, matched);
                b1Module.ResetRun();
            }

            // Boss 2: add targeting ally must NOT emit 5319u; 5317u uses 5.0f CL; 5320u uses 3.0f SA
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(42f, -56f);
                var proxPos = new Vector2(50f, -60f);
                var nowSec = StepBoss(script, tracker, sink, 20_000L, ref frameIdx,
                    new Vector2(42f, -50f),
                    new EntitySnapshot[]
                    {
                        MakeNpc(BossEntityId, OidBeGu, bossPos, targetObjectId: SelfPlayerId),
                        MakeNpc(AddEntityId, OidBeGuAdd, new Vector2(46f, -56f), targetObjectId: Ally1Id)
                    },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB2Proximity, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(proxPos.X, 0f, proxPos.Y)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB2Puddle, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(55f, 0f, -65f)
                        }
                    ],
                    out var b2Module);

                Assert.Equal(2, sink.Hazards.Length);
                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var aid = sink.HazardMeta[i].ActionId;
                    if (aid == AidB2Proximity)
                    {
                        Assert.Equal(proxPos, h.Origin);
                        Assert.Equal(5.0f, h.EndSec - nowSec, 2);
                        matched++;
                    }
                    else if (aid == AidB2Puddle)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                        matched++;
                    }
                }
                Assert.Equal(2, matched);
                b2Module.ResetRun();
            }

            // Boss 3: 5323u uses 5.0f CL; 5327u uses 4.0f SA; ResetRun clears cleanly
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(-95.4f, -291.7f);
                var blastPos = new Vector2(-90f, -285f);
                var nowSec = StepBoss(script, tracker, sink, 30_000L, ref frameIdx,
                    new Vector2(-95f, -285f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidProgenitrix, bossPos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB3BigBang, 30_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(-80f, 0f, -280f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB3GroundBlast, 30_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(blastPos.X, 0f, blastPos.Y)
                        }
                    ],
                    out var b3Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var aid = sink.HazardMeta[i].ActionId;
                    if (aid == AidB3BigBang)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(4.0f, h.EndSec - nowSec, 2);
                        matched++;
                    }
                    else if (aid == AidB3GroundBlast)
                    {
                        Assert.Equal(blastPos, h.Origin);
                        Assert.Equal(5.0f, h.EndSec - nowSec, 2);
                        matched++;
                    }
                }
                Assert.Equal(2, matched);

                b3Module.ResetRun();
                StepBoss(script, tracker, sink, 31_000L, ref frameIdx,
                    new Vector2(-95f, -285f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidProgenitrix, bossPos) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(0, sink.Hazards.Length);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
