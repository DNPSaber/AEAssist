using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d31amdaporkeephard</c> (Amdapor Keep (Hard), Territory 189, CFC 29):
/// verifies all 3 boss arenas, strict isolation from normal Amdapor Keep (d16amdapor, T167),
/// boss-scoped cleaves (3164/3165/3180u), explicit Mitigation ID ownership (3183u),
/// CN Lumina SimpleAoe durations (including 9.0s 3186u) and origins, and ResetRun cleanup.
/// </summary>
public sealed class D31AmdaporKeepHardMechanicsTests
{
    private const uint TerritoryAmdaporHard = 189u;

    private const uint OidAnchag = 0xD60u;
    private const uint OidBoogyman = 0xD62u;
    private const uint OidFerdiad = 0xD68u;
    private const uint OidFerdiadAdd = 0xD6Bu;

    private const uint AidB1Puddle = 3166u;
    private const uint AidB1Bait = 3167u;
    private const uint AidB1Cleave1 = 3165u;
    private const uint AidB1Cleave2 = 3164u;
    private const uint AidB2Cone = 3173u;
    private const uint AidB2Spread = 3169u;
    private const uint AidB3Rect = 3188u;
    private const uint AidB3Reap = 3186u;
    private const uint AidB3Cleave = 3180u;
    private const uint AidB3Mitigation = 3183u;
    private const uint AidB3Raidwide = 3182u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d31akhard_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d31amdaporkeephard", "scripts", "D31amdaporkeephardEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d31amdaporkeephard script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryAmdaporHard, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 50,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 12_000u,
                MaxHp: 12_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 50, 12_000u, 12_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 50, 8_000u, 8_000u, 10_000u, 10_000u, false)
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
    public void AllThreeBosses_HaveBoundedArenasOwnership_AndExcludeNormalAmdaporIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);
            ulong frameIdx = 1UL;
            uint[] normalForbidden = [167u, 584u, 1045u, 1046u, 1047u, 1072u, 1073u, 1074u, 1077u, 1088u, 1486u];

            // Boss 1: Anchag
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(-124f, 4f), new EntitySnapshot[] { MakeNpc(BossEntityId, OidAnchag, new Vector2(-124.2f, -0.25f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-124.2f, -0.25f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-90f, -0.25f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB1Puddle));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB1Bait));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB1Cleave1));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB1Cleave2));
                for (var i = 0; i < normalForbidden.Length; i++)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, normalForbidden[i]));
            }

            // Boss 2: Boogyman
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(200f, -146f), new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoogyman, new Vector2(200f, -150f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(200f, -150f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(230f, -150f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB2Cone));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB2Spread));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, 3179u));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, 3170u));
                for (var i = 0; i < normalForbidden.Length; i++)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, normalForbidden[i]));
            }

            // Boss 3: Ferdiad (manual Mitigation ID 3183u)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 3_000L, ref frameIdx,
                    new Vector2(200f, 234f), new EntitySnapshot[] { MakeNpc(BossEntityId, OidFerdiad, new Vector2(200f, 230f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(200f, 230f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(230f, 230f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB3Rect));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB3Reap));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB3Cleave));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB3Mitigation));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB3Raidwide));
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
    public void BossScopedCleave_LuminaSimpleAoeDurationsAndOrigins_AndResetRun_WorkCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Boss 1: 3166u (3.0s CL), 3167u bait on ally
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var puddlePos = new Vector2(-120f, 4f);
                var nowSec = StepBoss(script, tracker, sink, 10_000L, ref frameIdx,
                    new Vector2(-124f, 4f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidAnchag, new Vector2(-124.2f, -0.25f)) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB1Puddle, 10_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(puddlePos.X, 0f, puddlePos.Y)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB1Bait, 10_000L, 0, seq++, TargetObjectId: Ally1Id)
                    ],
                    out var b1Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var aid = sink.HazardMeta[i].ActionId;
                    if (aid == AidB1Puddle)
                    {
                        Assert.Equal(puddlePos, sink.Hazards[i].Origin);
                        Assert.Equal(3.0f, sink.Hazards[i].EndSec - nowSec, 2);
                        matched++;
                    }
                    else if (aid == AidB1Bait)
                    {
                        Assert.Equal(3.0f, sink.Hazards[i].EndSec - nowSec, 2);
                        matched++;
                    }
                }
                Assert.Equal(2, matched);
                b1Module.ResetRun();
            }

            // Boss 2: 3173u (2.5s SA)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(200f, -150f);
                var nowSec = StepBoss(script, tracker, sink, 20_000L, ref frameIdx,
                    new Vector2(200f, -146f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoogyman, bossPos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB2Cone, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(215f, 0f, -135f)
                        }
                    ],
                    out var b2Module);

                Assert.Equal(1, sink.Hazards.Length);
                Assert.Equal(bossPos, sink.Hazards[0].Origin);
                Assert.Equal(2.5f, sink.Hazards[0].EndSec - nowSec, 2);
                b2Module.ResetRun();
            }

            // Boss 3: add targeting ally must NOT emit 3180u; 3186u (9.0s SA), 3188u (3.0s SA), and ResetRun clears casts
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(200f, 230f);
                StepBoss(script, tracker, sink, 30_000L, ref frameIdx,
                    new Vector2(200f, 234f),
                    new EntitySnapshot[]
                    {
                        MakeNpc(BossEntityId, OidFerdiad, bossPos, targetObjectId: SelfPlayerId),
                        MakeNpc(AddEntityId, OidFerdiadAdd, new Vector2(205f, 230f), targetObjectId: Ally1Id)
                    },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(0, sink.Hazards.Length);

                var nowSec = StepBoss(script, tracker, sink, 31_000L, ref frameIdx,
                    new Vector2(200f, 234f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidFerdiad, bossPos, targetObjectId: Ally1Id) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB3Reap, 31_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(215f, 0f, 240f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB3Rect, 31_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(215f, 0f, 240f)
                        }
                    ],
                    out var b3Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var aid = sink.HazardMeta[i].ActionId;
                    if (aid == AidB3Cleave) matched++;
                    else if (aid == AidB3Reap)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(9.0f, h.EndSec - nowSec, 2);
                        matched++;
                    }
                    else if (aid == AidB3Rect)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                        matched++;
                    }
                }
                Assert.Equal(3, matched);

                b3Module.ResetRun();
                StepBoss(script, tracker, sink, 32_000L, ref frameIdx,
                    new Vector2(200f, 234f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidFerdiad, bossPos, targetObjectId: Ally1Id) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(1, sink.Hazards.Length);
                Assert.Equal(AidB3Cleave, sink.HazardMeta[0].ActionId);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
