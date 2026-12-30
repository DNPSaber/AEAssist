using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d18sohmalhard</c> (Sohm Al (Hard), Territory 617, CFC 221):
/// verifies all 3 boss arenas, strict isolation from normal Sohm Al (d_d2d2_1065),
/// boss-scoped Wild Horn cleave (7213u), explicit CN Lumina SimpleAoe durations and origins,
/// and ResetRun cleanup.
/// </summary>
public sealed class D18SohmAlHardMechanicsTests
{
    private const uint TerritorySohmAlHard = 617u;

    private const uint OidLeightonward = 0x1913u;
    private const uint OidGowrow = 0x1916u;
    private const uint OidLavaScorpion = 0x1918u;
    private const uint OidAdd = 0x1919u;

    private const uint AidWildHorn = 7213u;
    private const uint AidRipperClaw = 7223u;
    private const uint AidTailSwing = 7222u;
    private const uint AidFireball = 7227u;
    private const uint AidVolcanic = 7231u;
    private const uint AidHiss = 7234u;
    private const uint AidTailSweep = 7235u;
    private const uint AidPressSpread = 7230u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d18sohmalhard_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d18sohmalhard", "scripts", "D18sohmalhardEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d18sohmalhard script compile failed: {loaded.ErrorSummary}");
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
        float facingRad = 0f,
        ulong? targetObjectId = null) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 3f,
        FacingRadians: facingRad,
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
            Header = new CombatFrameHeader(nowMs, TerritorySohmAlHard, frameIdx++),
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
    public void AllThreeBosses_HaveBoundedPolygons_AndExcludeNormalSohmAlIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);
            ulong frameIdx = 1UL;
            uint[] normalForbidden = [3324u, 3887u, 3889u, 3890u, 3891u, 3893u, 30181u, 30184u, 30190u, 31233u, 31234u];

            (uint Oid, Vector2 Center, Vector2 Outside, uint[] Expected)[] bosses =
            [
                (OidLeightonward, new Vector2(158f, 256f), new Vector2(158f, 300f), [7213u, 7214u, 7216u]),
                (OidGowrow, new Vector2(291f, 124f), new Vector2(291f, 170f), [7221u, 7222u, 7223u, 7225u, 7226u, 7227u]),
                (OidLavaScorpion, new Vector2(128f, -305f), new Vector2(128f, -250f), [7230u, 7231u, 7232u, 7233u, 7234u, 7235u, 7236u, 7240u]),
            ];

            for (var i = 0; i < bosses.Length; i++)
            {
                var b = bosses[i];
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L + (i * 1_000L), ref frameIdx,
                    b.Center, new EntitySnapshot[] { MakeNpc(BossEntityId, b.Oid, b.Center) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(b.Center));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(b.Outside));
                for (var j = 0; j < b.Expected.Length; j++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b.Expected[j]), $"Missing {b.Expected[j]}");
                for (var j = 0; j < normalForbidden.Length; j++)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, normalForbidden[j]), $"Leaked normal ID {normalForbidden[j]}");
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

            // Boss 1: add targeting ally must NOT emit 7213u Wild Horn; boss targeting ally MUST emit it.
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 10_000L, ref frameIdx,
                    new Vector2(158f, 260f),
                    new EntitySnapshot[]
                    {
                        MakeNpc(BossEntityId, OidLeightonward, new Vector2(158f, 256f), targetObjectId: SelfPlayerId),
                        MakeNpc(AddEntityId, OidAdd, new Vector2(162f, 256f), targetObjectId: Ally1Id)
                    },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(0, sink.Hazards.Length);

                StepBoss(script, tracker, sink, 11_000L, ref frameIdx,
                    new Vector2(158f, 260f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidLeightonward, new Vector2(158f, 256f), targetObjectId: Ally1Id) },
                    Array.Empty<CombatEvent>(), out var b1Module);
                Assert.Equal(1, sink.Hazards.Length);
                Assert.Equal(AidWildHorn, sink.HazardMeta[0].ActionId);
                b1Module.ResetRun();
            }

            // Boss 2: 7223u (3.0s SA), 7222u (3.0s SA), 7227u (3.5s CL)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(291f, 124f);
                var firePos = new Vector2(295f, 130f);
                var nowSec = StepBoss(script, tracker, sink, 20_000L, ref frameIdx,
                    new Vector2(291f, 130f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidGowrow, bossPos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidRipperClaw, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(300f, 0f, 140f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidTailSwing, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(300f, 0f, 140f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidFireball, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(firePos.X, 0f, firePos.Y)
                        }
                    ],
                    out var b2Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var dur = h.EndSec - nowSec;
                    switch (sink.HazardMeta[i].ActionId)
                    {
                        case AidRipperClaw:
                            Assert.Equal(bossPos, h.Origin);
                            Assert.Equal(3.0f, dur, 2);
                            matched++;
                            break;
                        case AidTailSwing:
                            Assert.Equal(bossPos, h.Origin);
                            Assert.Equal(3.0f, dur, 2);
                            matched++;
                            break;
                        case AidFireball:
                            Assert.Equal(firePos, h.Origin);
                            Assert.Equal(3.5f, dur, 2);
                            matched++;
                            break;
                    }
                }
                Assert.Equal(3, matched);
                b2Module.ResetRun();
            }

            // Boss 3: 7235u (3.0s SA), 7234u (3.0s SA Donut 13.6/5), 7231u (3.0s CL), 7230u spread (4.0s)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(128f, -305f);
                var lavaPos = new Vector2(132f, -300f);
                var nowSec = StepBoss(script, tracker, sink, 30_000L, ref frameIdx,
                    new Vector2(128f, -295f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidLavaScorpion, bossPos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidTailSweep, 30_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(140f, 0f, -290f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidHiss, 30_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(140f, 0f, -290f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidVolcanic, 30_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(lavaPos.X, 0f, lavaPos.Y)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPressSpread, 30_000L, 0, seq++, TargetObjectId: Ally1Id)
                    ],
                    out var b3Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var dur = h.EndSec - nowSec;
                    switch (sink.HazardMeta[i].ActionId)
                    {
                        case AidTailSweep:
                            Assert.Equal(bossPos, h.Origin);
                            Assert.Equal(3.0f, dur, 2);
                            matched++;
                            break;
                        case AidHiss:
                            Assert.Equal(HazardKind.Donut, h.Kind);
                            Assert.Equal(new Vector2(140f, -290f), h.Origin);
                            Assert.Equal(13.6f, h.Param1, 2);
                            Assert.Equal(5f, h.Param2, 2);
                            Assert.Equal(3.0f, dur, 2);
                            matched++;
                            break;
                        case AidVolcanic:
                            Assert.Equal(lavaPos, h.Origin);
                            Assert.Equal(3.0f, dur, 2);
                            matched++;
                            break;
                        case AidPressSpread:
                            Assert.True(dur >= 3.5f);
                            matched++;
                            break;
                    }
                }
                Assert.Equal(4, matched);

                b3Module.ResetRun();
                StepBoss(script, tracker, sink, 31_000L, ref frameIdx,
                    new Vector2(128f, -295f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidLavaScorpion, bossPos) },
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
