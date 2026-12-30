using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d08stigma</c> (The Stigma Dreamscape, Territory 986, CFC 784):
/// verifies all 3 boss arenas (confirmed real via planmap.lgb and FFLogs), explicit CN Lumina
/// SimpleAoe durations (fixing 2.0s-6.0s truncations) and SourceActor origins, FFLogs-verified
/// headmarker suppression (139/218/663/79..82), tether 17u ownership, and ResetRun cleanup.
/// </summary>
public sealed class D08StigmaMechanicsTests
{
    private const uint TerritoryStigma = 986u;

    private const uint OidProtoOmega = 0x3417u;
    private const uint OidArchLambda = 0x3416u;
    private const uint OidStigma4 = 0x3428u;
    private const uint OidGuidedMissile = 13336u;

    private const uint AidSideCanon = 25376u;
    private const uint AidFrontRockets = 25379u;
    private const uint AidOmegaSlide = 25386u;
    private const uint AidMustardBomb = 25387u;
    private const uint AidMissileDetonate = 25383u;
    private const uint IconSpreadB1 = 139u;
    private const uint IconStackB1 = 663u;
    private const uint IconTankbuster = 218u;
    private const uint TetherMissile = 17u;

    private const uint AidWaveCannon = 25519u;
    private const uint AidAssaultManeuver = 25521u;
    private const uint AidRushCharge = 25518u;
    private const uint AidWheelTb = 25525u;
    private const uint AidAtomicFlame = 25524u;
    private const uint AidSniperCast = 25520u;
    private const uint AidSniperShot = 25522u;

    private const uint AidStigmaRush = 25645u;
    private const uint AidProtoWave = 25642u;
    private const uint AidAirDrop = 26873u;
    private const uint AidFlameBreath = 25646u;
    private const uint AidElectroCircle = 25652u;
    private const uint AidElectroDonut = 25650u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d08stigma_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d08stigma", "scripts", "D08stigmaEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d08stigma script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeNpc(ulong entityId, uint dataId, Vector2 posXZ, float facingRad = 0f) => new(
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
            Header = new CombatFrameHeader(nowMs, TerritoryStigma, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 90,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 110_000u,
                MaxHp: 110_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 90, 110_000u, 110_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 90, 80_000u, 80_000u, 10_000u, 10_000u, false)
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
    public void AllThreeBosses_HaveVerifiedBoundedArenasAndOwnership()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);
            ulong frameIdx = 1UL;

            // Boss 1: Proto-Omega
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(-144f, -130f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidProtoOmega, new Vector2(-144f, -136f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.Equal(new Vector2(-144f, -136f), sink.ArenaBounds.Center);
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSideCanon));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidFrontRockets));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidOmegaSlide));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMustardBomb));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMissileDetonate));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconSpreadB1));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconStackB1));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconTankbuster));
                Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherMissile));
            }

            // Boss 2: Arch-Lambda
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(0f, 6f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidArchLambda, new Vector2(0f, 0f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
                Assert.Equal(new Vector2(0f, 0f), sink.ArenaBounds.Center);
                Assert.Equal(20f, sink.ArenaBounds.Param1, 2);
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidWaveCannon));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAssaultManeuver));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRushCharge));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidWheelTb));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAtomicFlame));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSniperCast));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSniperShot));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconTankbuster));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 79u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 80u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 81u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 82u));
            }

            // Boss 3: Stigma-4
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 3_000L, ref frameIdx,
                    new Vector2(0f, 8f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidStigma4, new Vector2(0f, -13f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.Equal(new Vector2(0f, 2.5f), sink.ArenaBounds.Center);
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidStigmaRush));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidProtoWave));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAirDrop));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidFlameBreath));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidElectroCircle));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidElectroDonut));
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_UsesVerifiedLuminaDurationsAndSourceActorOrigins_AndClearsOnReset()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Boss 1: 25376u (7.0s SourceActor), 25379u (7.5s SourceActor), tether 17u emits no bogus walls
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(-145f, -138f);
                var nowSec = StepBoss(script, tracker, sink, 10_000L, ref frameIdx,
                    new Vector2(-144f, -130f),
                    new EntitySnapshot[]
                    {
                        MakeNpc(BossEntityId, OidProtoOmega, bossPos),
                        MakeNpc(HelperEntityId, OidGuidedMissile, new Vector2(-135f, -137f))
                    },
                    [
                        new CombatEvent(CombatEventKind.Tether, HelperEntityId, TetherMissile, 10_000L, 0, seq++, TargetObjectId: SelfPlayerId),
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSideCanon, 10_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(-130f, 0f, -120f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidFrontRockets, 10_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(-130f, 0f, -120f)
                        }
                    ],
                    out var b1Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var dur = h.EndSec - nowSec;
                    if (sink.HazardMeta[i].ActionId == AidSideCanon)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(7.0f, dur, 2);
                        matched++;
                    }
                    else if (sink.HazardMeta[i].ActionId == AidFrontRockets)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(7.5f, dur, 2);
                        matched++;
                    }
                }
                Assert.Equal(2, matched);
                b1Module.ResetRun();
            }

            // Boss 2: 25521u (7.5s SourceActor), 25519u (2.5s SourceActor)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(0f, -19.5f);
                var nowSec = StepBoss(script, tracker, sink, 20_000L, ref frameIdx,
                    new Vector2(0f, 6f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidArchLambda, bossPos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAssaultManeuver, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(15f, 0f, 15f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidWaveCannon, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(15f, 0f, 15f)
                        }
                    ],
                    out var b2Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var dur = h.EndSec - nowSec;
                    if (sink.HazardMeta[i].ActionId == AidAssaultManeuver)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(7.5f, dur, 2);
                        matched++;
                    }
                    else if (sink.HazardMeta[i].ActionId == AidWaveCannon)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(2.5f, dur, 2);
                        matched++;
                    }
                }
                Assert.Equal(2, matched);
                b2Module.ResetRun();
            }

            // Boss 3: 25652u (10.0s SourceActor), 25650u (10.0s SourceActor Donut 60/7), 26873u (2.0s SourceActor)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(0f, -13f);
                var nowSec = StepBoss(script, tracker, sink, 30_000L, ref frameIdx,
                    new Vector2(0f, 8f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidStigma4, bossPos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidElectroCircle, 30_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(15f, 0f, 15f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidElectroDonut, 30_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(15f, 0f, 15f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAirDrop, 30_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(15f, 0f, 15f)
                        }
                    ],
                    out var b3Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var dur = h.EndSec - nowSec;
                    switch (sink.HazardMeta[i].ActionId)
                    {
                        case AidElectroCircle:
                            Assert.Equal(bossPos, h.Origin);
                            Assert.Equal(10.0f, dur, 2);
                            matched++;
                            break;
                        case AidElectroDonut:
                            Assert.Equal(HazardKind.Donut, h.Kind);
                            Assert.Equal(bossPos, h.Origin);
                            Assert.Equal(60f, h.Param1, 2);
                            Assert.Equal(7f, h.Param2, 2);
                            Assert.Equal(10.0f, dur, 2);
                            matched++;
                            break;
                        case AidAirDrop:
                            Assert.Equal(bossPos, h.Origin);
                            Assert.Equal(2.0f, dur, 2);
                            matched++;
                            break;
                    }
                }
                Assert.Equal(3, matched);

                b3Module.ResetRun();
                StepBoss(script, tracker, sink, 31_000L, ref frameIdx,
                    new Vector2(0f, 8f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidStigma4, bossPos) },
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
