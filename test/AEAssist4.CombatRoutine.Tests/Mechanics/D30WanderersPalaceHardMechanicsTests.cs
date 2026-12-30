using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d30wandererspalacehard</c> (The Wanderer's Palace (Hard), Territory 188, CFC 30):
/// verifies all 3 boss arenas, strict isolation from normal Wanderer's Palace (d15wandererspalace, T159),
/// boss-scoped cleave 3211u, explicit Mitigation ID ownership (3219u), Lumina SimpleAoe durations and origins,
/// Boss 3 Gaze (3230u), and ResetRun cleanup.
/// </summary>
public sealed class D30WanderersPalaceHardMechanicsTests
{
    private const uint TerritoryWanderersHard = 188u;

    private const uint OidKoheelJa = 0xDCAu;
    private const uint OidKoheelAdd = 0xDCBu;
    private const uint OidZoloolJa = 0xDCCu;
    private const uint OidMolaaJaJa = 0xDCEu;

    private const uint AidB1Cleave = 3211u;
    private const uint AidB1Fire = 3214u;
    private const uint AidB2Mitigation = 3219u;
    private const uint AidB2Tankbuster = 3217u;
    private const uint AidB3Cone = 3229u;
    private const uint AidB3Circle = 3228u;
    private const uint AidB3Gaze = 3230u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d30wphard_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d30wandererspalacehard", "scripts", "D30wandererspalacehardEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d30wandererspalacehard script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryWanderersHard, frameIdx++),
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
    public void AllThreeBosses_HaveBoundedArenasOwnership_AndExcludeNormalIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);
            ulong frameIdx = 1UL;
            uint[] normalForbidden = [941u, 942u, 947u, 1090u, 1327u, 1394u];

            // Boss 1
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(125f, 112f), new EntitySnapshot[] { MakeNpc(BossEntityId, OidKoheelJa, new Vector2(125f, 107.75f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(125f, 107.75f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(150f, 107.75f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB1Cleave));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB1Fire));
                for (var i = 0; i < normalForbidden.Length; i++)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, normalForbidden[i]));
            }

            // Boss 2 (manual Mitigation ID 3219u registration)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(43f, -225f), new EntitySnapshot[] { MakeNpc(BossEntityId, OidZoloolJa, new Vector2(43f, -231.7f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(43f, -231.7f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(80f, -231.7f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB2Mitigation));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB2Tankbuster));
                for (var i = 0; i < normalForbidden.Length; i++)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, normalForbidden[i]));
            }

            // Boss 3
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 3_000L, ref frameIdx,
                    new Vector2(73f, -430f), new EntitySnapshot[] { MakeNpc(BossEntityId, OidMolaaJaJa, new Vector2(73f, -435f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(73f, -435f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(120f, -435f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB3Cone));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB3Circle));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidB3Gaze));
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

            // Boss 1: add targeting ally must NOT emit 3211u; boss targeting ally MUST emit it; 3214u uses 2.5s CL
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 10_000L, ref frameIdx,
                    new Vector2(125f, 112f),
                    new EntitySnapshot[]
                    {
                        MakeNpc(BossEntityId, OidKoheelJa, new Vector2(125f, 107.75f), targetObjectId: SelfPlayerId),
                        MakeNpc(AddEntityId, OidKoheelAdd, new Vector2(130f, 107.75f), targetObjectId: Ally1Id)
                    },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(0, sink.Hazards.Length);

                var firePos = new Vector2(132f, 115f);
                var nowSec = StepBoss(script, tracker, sink, 11_000L, ref frameIdx,
                    new Vector2(125f, 112f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidKoheelJa, new Vector2(125f, 107.75f), targetObjectId: Ally1Id) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB1Fire, 11_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(firePos.X, 0f, firePos.Y)
                        }
                    ],
                    out var b1Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var aid = sink.HazardMeta[i].ActionId;
                    if (aid == AidB1Cleave) matched++;
                    else if (aid == AidB1Fire)
                    {
                        Assert.Equal(firePos, h.Origin);
                        Assert.Equal(2.5f, h.EndSec - nowSec, 2);
                        matched++;
                    }
                }
                Assert.Equal(2, matched);
                b1Module.ResetRun();
            }

            // Boss 3: 3229u (3.5s SA), 3228u (2.5s SA), and ResetRun clears cleanly
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(73f, -435f);
                var nowSec = StepBoss(script, tracker, sink, 20_000L, ref frameIdx,
                    new Vector2(73f, -430f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidMolaaJaJa, bossPos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB3Cone, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(90f, 0f, -420f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidB3Circle, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(90f, 0f, -420f)
                        }
                    ],
                    out var b3Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var dur = h.EndSec - nowSec;
                    if (sink.HazardMeta[i].ActionId == AidB3Cone)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(3.5f, dur, 2);
                        matched++;
                    }
                    else if (sink.HazardMeta[i].ActionId == AidB3Circle)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(2.5f, dur, 2);
                        matched++;
                    }
                }
                Assert.Equal(2, matched);

                b3Module.ResetRun();
                StepBoss(script, tracker, sink, 21_000L, ref frameIdx,
                    new Vector2(73f, -430f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidMolaaJaJa, bossPos) },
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
