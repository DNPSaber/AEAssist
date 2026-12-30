using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t_w1d5_1048</c> (The Porta Decumana, Territory 1048, CFC 830):
/// verifies both circular arenas, three-bucket ownership, explicit Lumina SimpleAoeComponent
/// durations and SourceActor origins for all 13 calls, gate suppression (29021u while 29019u casts),
/// and ResetRun cleanup.
/// </summary>
public sealed class TW1d51048MechanicsTests
{
    private const uint TerritoryT1048 = 1048u;
    private const uint OidP1Boss = 0x38FBu;
    private const uint OidP2Boss = 0x3900u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong HelperEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t1048_mech_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t_w1d5_1048", "scripts", "TW1d51048EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t_w1d5_1048 script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryT1048, frameIdx++),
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
                new(1, AllyPlayerId, JobId.WhiteMage, 50, 9_000u, 9_000u, 10_000u, 10_000u, false)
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
    public void BothPhases_ArenasAndOwnershipBuckets_AreComplete()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(2, script.BossStageCount);
            ulong frameIdx = 1UL;

            // P1
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(-772f, -595f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidP1Boss, new Vector2(-772f, -600f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-772f, -600f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-740f, -600f)));

                uint[] p1Actions = [29003u, 28983u, 28997u, 28980u, 29001u, 29000u, 28981u, 28999u, 29002u, 28996u, 28998u];
                for (var i = 0; i < p1Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, p1Actions[i]), $"Missing P1 owned action {p1Actions[i]}");
            }

            // P2
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(-704f, 485f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidP2Boss, new Vector2(-704f, 480f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-704f, 480f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-670f, 480f)));

                uint[] p2Actions = [29021u, 29020u, 29019u, 29015u, 29016u, 29014u, 29012u, 29008u, 29009u, 29010u, 29023u, 29022u, 29024u];
                for (var i = 0; i < p2Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, p2Actions[i]), $"Missing P2 owned action {p2Actions[i]}");
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 62u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 140u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 218u));
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Phase1SimpleAoes_VerifyLuminaDurationsAndSourceActorOrigins_AndResetRun()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;

            var bossPos = new Vector2(-772f, -600f);
            var decoyCastLoc = new Vector2(-760f, -590f);
            var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidP1Boss, bossPos) };

            var t0 = StepBoss(script, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(-772f, -595f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 28983u, 10_000L, seq++, 1UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 28997u, 10_000L, seq++, 2UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 28980u, 10_000L, seq++, 3UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 29001u, 10_000L, seq++, 4UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 29000u, 10_000L, seq++, 5UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 28981u, 10_000L, seq++, 6UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 28999u, 10_000L, seq++, 7UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }
                ],
                out var p1Mod);

            var matched = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                Assert.Equal(aid is 29000u or 28981u ? decoyCastLoc : bossPos, h.Origin);
                var expected = aid is 28997u or 28999u ? 5.0f : 3.0f;
                Assert.Equal(expected, h.EndSec - t0, 2);
                matched++;
            }
            Assert.Equal(7, matched);

            p1Mod.ResetRun();
            StepBoss(script, tracker, sink, 11_000L, ref frameIdx, new Vector2(-772f, -595f), entities, Array.Empty<CombatEvent>(), out _);
            Assert.True(sink.Hazards.Length == 0, $"Expected 0 hazards after P1 ResetRun, got {sink.Hazards.Length}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Phase2SimpleAoes_VerifyLuminaDurationsSourceActorOrigins_AndResetRun()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;

            var bossPos = new Vector2(-704f, 480f);
            var helperPos = new Vector2(-704f, 464f);
            var decoyCastLoc = new Vector2(-690f, 495f);
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidP2Boss, bossPos),
                MakeNpc(HelperEntityId, 0x3903u, helperPos)
            };

            var t0 = StepBoss(script, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(-704f, 485f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, 29021u, 20_000L, seq++, 1UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 29020u, 20_000L, seq++, 2UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 29008u, 20_000L, seq++, 3UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 29009u, 20_000L, seq++, 4UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 29010u, 20_000L, seq++, 5UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }
                ],
                out var p2Mod);

            var matched = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == 29021u)
                {
                    Assert.Equal(helperPos, h.Origin);
                    Assert.Equal(7.0f, h.EndSec - t0, 2);
                    matched++;
                }
                else if (aid == 29020u)
                {
                    Assert.Equal(decoyCastLoc, h.Origin);
                    Assert.Equal(5.0f, h.EndSec - t0, 2);
                    matched++;
                }
                else if (aid is 29008u or 29009u or 29010u)
                {
                    Assert.Equal(decoyCastLoc, h.Origin);
                    Assert.Equal(2.2f, h.EndSec - t0, 2);
                    matched++;
                }
            }
            Assert.Equal(5, matched);

            // Casting 29019u (4.0s) gates 29021u out until 29019u finishes.
            var t1 = StepBoss(script, tracker, sink, 21_000L, ref frameIdx,
                new Vector2(-704f, 485f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 29019u, 21_000L, seq++, 6UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }],
                out _);

            var saw29019 = false;
            var saw29021 = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 29019u)
                {
                    saw29019 = true;
                    Assert.Equal(decoyCastLoc, sink.Hazards[i].Origin);
                    Assert.Equal(4.0f, sink.Hazards[i].EndSec - t1, 2);
                }
                else if (sink.HazardMeta[i].ActionId == 29021u)
                {
                    saw29021 = true;
                }
            }
            Assert.True(saw29019, "Expected 29019u rect with 4.0s duration");
            Assert.False(saw29021, "Expected 29021u to be gated while 29019u is casting");

            p2Mod.ResetRun();
            StepBoss(script, tracker, sink, 22_000L, ref frameIdx, new Vector2(-704f, 485f), entities, Array.Empty<CombatEvent>(), out _);
            Assert.True(sink.Hazards.Length == 0, $"Expected 0 hazards after P2 ResetRun, got {sink.Hazards.Length}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
