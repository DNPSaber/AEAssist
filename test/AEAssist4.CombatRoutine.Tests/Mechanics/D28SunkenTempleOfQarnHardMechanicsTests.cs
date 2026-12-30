using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d28sunkentempleofqarnhard</c> (The Sunken Temple of Qarn (Hard), Territory 367, CFC 26):
/// verifies all 3 boss arenas, strict isolation from normal Qarn (d_w1d3_1267, T1267),
/// boss-scoped cleave 2897u, Lumina SimpleAoe durations (2.0s/3.0s/4.0s) and SourceActor origins,
/// and ResetRun cleanup (accounting for live persistent cleaves).
/// </summary>
public sealed class D28SunkenTempleOfQarnHardMechanicsTests
{
    private const uint TerritoryQarnHard = 367u;

    private const uint OidAdjudicator = 0xCD4u;
    private const uint OidAdjudicatorAdd = 0xCFDu;
    private const uint OidSabotender = 0xD14u;
    private const uint OidVicegerent = 0xD15u;

    private const uint AidB1Cleave = 2897u;
    private const uint AidB1Storm = 2898u;
    private const uint AidB1Bait = 2899u;
    private const uint AidB2Needles3k = 3106u;
    private const uint AidB2Needles5k = 3104u;
    private const uint AidB2Interrupt = 3105u;
    private const uint AidB3Slash = 3110u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d28qarnhard_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d28sunkentempleofqarnhard", "scripts", "D28sunkentempleofqarnhardEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d28sunkentempleofqarnhard script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryQarnHard, frameIdx++),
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
    public void AllThreeBosses_HaveBoundedArenasOwnership_AndExcludeNormalQarnIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);
            ulong frameIdx = 1UL;
            uint[] normalForbidden = [5187u, 42229u, 42231u, 42232u, 42233u, 42234u, 42235u, 42236u, 42238u, 42241u, 42248u];

            // Boss 1
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(-44.5f, 4f), new EntitySnapshot[] { MakeNpc(BossEntityId, OidAdjudicator, new Vector2(-44.5f, -0.75f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-44.5f, -0.75f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-10f, -0.75f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB1Cleave));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB1Storm));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB1Bait));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 22u));
                for (var i = 0; i < normalForbidden.Length; i++)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, normalForbidden[i]));
            }

            // Boss 2
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(238f, 4f), new EntitySnapshot[] { MakeNpc(BossEntityId, OidSabotender, new Vector2(238f, 0f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(238f, 0f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(270f, 0f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB2Needles3k));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB2Needles5k));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB2Interrupt));
                for (var i = 0; i < normalForbidden.Length; i++)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, normalForbidden[i]));
            }

            // Boss 3
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 3_000L, ref frameIdx,
                    new Vector2(115f, 4f), new EntitySnapshot[] { MakeNpc(BossEntityId, OidVicegerent, new Vector2(115f, 0f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(115f, 0f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(150f, 0f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB3Slash));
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

            // Boss 1: add targeting ally must NOT emit 2897u; boss targeting ally emits 2897u; 2898u is 2.0f SA
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 10_000L, ref frameIdx,
                    new Vector2(-44.5f, 4f),
                    new EntitySnapshot[]
                    {
                        MakeNpc(BossEntityId, OidAdjudicator, new Vector2(-44.5f, -0.75f), targetObjectId: SelfPlayerId),
                        MakeNpc(AddEntityId, OidAdjudicatorAdd, new Vector2(-40f, -0.75f), targetObjectId: Ally1Id)
                    },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(0, sink.Hazards.Length);

                var bossPos = new Vector2(-44.5f, -0.75f);
                var nowSec = StepBoss(script, tracker, sink, 11_000L, ref frameIdx,
                    new Vector2(-44.5f, 4f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidAdjudicator, bossPos, targetObjectId: Ally1Id) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB1Storm, 11_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(-30f, 0f, 10f)
                        }
                    ],
                    out var b1Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var aid = sink.HazardMeta[i].ActionId;
                    if (aid == AidB1Cleave) matched++;
                    else if (aid == AidB1Storm)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(2.0f, h.EndSec - nowSec, 2);
                        matched++;
                    }
                }
                Assert.Equal(2, matched);

                b1Module.ResetRun();
                StepBoss(script, tracker, sink, 12_000L, ref frameIdx,
                    new Vector2(-44.5f, 4f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidAdjudicator, bossPos, targetObjectId: SelfPlayerId) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(0, sink.Hazards.Length);
            }

            // Boss 2: 3106u (3.0s CL), 3104u (4.0s SA)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(238f, 0f);
                var targetPos = new Vector2(244f, 6f);
                var nowSec = StepBoss(script, tracker, sink, 20_000L, ref frameIdx,
                    new Vector2(238f, 4f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidSabotender, bossPos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB2Needles3k, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(targetPos.X, 0f, targetPos.Y)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB2Needles5k, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(250f, 0f, 12f)
                        }
                    ],
                    out var b2Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var aid = sink.HazardMeta[i].ActionId;
                    if (aid == AidB2Needles3k)
                    {
                        Assert.Equal(targetPos, h.Origin);
                        Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                        matched++;
                    }
                    else if (aid == AidB2Needles5k)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(4.0f, h.EndSec - nowSec, 2);
                        matched++;
                    }
                }
                Assert.Equal(2, matched);
                b2Module.ResetRun();
            }

            // Boss 3: 3110u (2.0s SA) and ResetRun clears cleanly
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(115f, 0f);
                var nowSec = StepBoss(script, tracker, sink, 30_000L, ref frameIdx,
                    new Vector2(115f, 4f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidVicegerent, bossPos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB3Slash, 30_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(130f, 0f, 15f)
                        }
                    ],
                    out var b3Module);

                Assert.Equal(1, sink.Hazards.Length);
                Assert.Equal(bossPos, sink.Hazards[0].Origin);
                Assert.Equal(2.0f, sink.Hazards[0].EndSec - nowSec, 2);

                b3Module.ResetRun();
                StepBoss(script, tracker, sink, 31_000L, ref frameIdx,
                    new Vector2(115f, 4f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidVicegerent, bossPos) },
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
