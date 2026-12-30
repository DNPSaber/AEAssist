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
    private const uint OidFlameVoidzone = 2002331u;
    private const uint OidHelper = 9020u;

    private const uint AidSideCanon = 25376u;
    private const uint AidFrontRockets = 25379u;
    private const uint AidOmegaSlide = 25386u;
    private const uint AidMustardBomb = 25387u;
    private const uint AidMissileDetonate = 25383u;
    private const uint IconSpreadB1 = 139u;
    private const uint IconStackB1 = 663u;
    private const uint IconTankbuster = 218u;
    private const uint TetherMissile = 17u;

    private const uint AidAssaultCast = 25515u;
    private const uint AidRushStep = 25516u;
    private const uint AidRushFinal = 25517u;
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
    private const ulong Ally2Id = 0x1000_0003UL;
    private const ulong Ally3Id = 0x1000_0004UL;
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
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAssaultCast));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRushStep));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRushFinal));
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
                        Assert.Equal(new Vector2(-130f, -120f), h.Origin);
                        Assert.Equal(7.0f, dur, 2);
                        matched++;
                    }
                    else if (sink.HazardMeta[i].ActionId == AidFrontRockets)
                    {
                        Assert.Equal(new Vector2(-130f, -120f), h.Origin);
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
                        Assert.Equal(new Vector2(15f, 15f), h.Origin);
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
                            Assert.Equal(new Vector2(15f, 15f), h.Origin);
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

    private static EntitySnapshot MakeEventObj(ulong entityId, uint dataId, Vector2 posXZ, byte eventState = 0) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Friendly,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 0f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: false,
        IsHostile: false,
        IsDead: false,
        InCombat: false,
        CurrentHp: 0u,
        MaxHp: 0u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.EventObj,
        EventState = eventState
    };

    private static EntitySnapshot MakeHelper(ulong entityId, uint dataId, Vector2 posXZ, float facingRad = 0f) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Friendly,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 0.5f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: false,
        IsHostile: false,
        IsDead: false,
        InCombat: false,
        CurrentHp: 44u,
        MaxHp: 44u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static EntitySnapshot MakePartyEntity(ulong entityId, Vector2 posXZ, uint dataId = 0u, bool isNpcBuddy = false) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.PartyMember,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 0.5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: false,
        IsDead: false,
        InCombat: true,
        CurrentHp: 53_208u,
        MaxHp: 53_208u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        CurrentTargetObjectId: BossEntityId)
    {
        ObjectKind = isNpcBuddy ? EntityObjectKind.BattleNpc : EntityObjectKind.Player
    };

    private static float StepBossFullParty(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfXZ,
        Vector2 ally1XZ,
        Vector2 ally2XZ,
        Vector2 ally3XZ,
        EntitySnapshot[] extraEntities,
        CombatEvent[] events,
        out EncounterModule activeModule,
        bool npcBuddies = false)
    {
        var entities = new EntitySnapshot[extraEntities.Length + 4];
        entities[0] = MakePartyEntity(SelfPlayerId, selfXZ);
        entities[1] = MakePartyEntity(Ally1Id, ally1XZ, dataId: npcBuddies ? 9901u : 0u, isNpcBuddy: npcBuddies);
        entities[2] = MakePartyEntity(Ally2Id, ally2XZ, dataId: npcBuddies ? 9902u : 0u, isNpcBuddy: npcBuddies);
        entities[3] = MakePartyEntity(Ally3Id, ally3XZ, dataId: npcBuddies ? 9903u : 0u, isNpcBuddy: npcBuddies);
        Array.Copy(extraEntities, 0, entities, 4, extraEntities.Length);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryStigma, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.RedMage,
                Level: 90,
                PositionYalms: new Vector3(selfXZ.X, 0f, selfXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 53_208u,
                MaxHp: 53_208u,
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
                Role = JobRole.MagicDps
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.RedMage, 90, 53_208u, 53_208u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MagicDps,
                    PositionYalms = new Vector3(selfXZ.X, 0f, selfXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 90, 53_208u, 53_208u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(ally1XZ.X, 0f, ally1XZ.Y),
                    IsNpcBuddy = npcBuddies
                },
                new(2, Ally2Id, JobId.Pictomancer, 90, 51_264u, 51_264u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MagicDps,
                    PositionYalms = new Vector3(ally2XZ.X, 0f, ally2XZ.Y),
                    IsNpcBuddy = npcBuddies
                },
                new(3, Ally3Id, JobId.DarkKnight, 90, 84_783u, 84_783u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(ally3XZ.X, 0f, ally3XZ.Y),
                    IsNpcBuddy = npcBuddies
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

    private static SolverResult SolveFromSink(
        EncounterMechanicSink sink,
        Vector2 playerXZ,
        float nowSec,
        float speed = 6.0f)
    {
        var domain = WalkableDomain.FromArena(sink.ArenaBounds);
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var player = SolverPlayerState.Standing(playerXZ, speed);
        var hardConstraints = sink.HasGoal && sink.GoalIsMandatory
            ? HardConstraintBuffer.FromGoal(sink.Goal, HardConstraintPriority.High)
            : HardConstraintBuffer.Empty;
        var combatValue = CombatValueField.None;
        return solver.Solve(ws, in domain, sink.Hazards, in hardConstraints, in combatValue, in player, nowSec, in cfg, sink.FutureHazards);
    }

    [Fact]
    public void Issue382_Boss1_BurnFirePuddles_EmitsPersistent6yVoidzonesAndSolverEscapes()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Exact live log coordinates (20261230_125210_T986_RDM_0004.jsonl):
            // 3 persistent 6y fire puddles (EventObj 2002331u) after Burn (25385u), player standing inside puddle #3.
            var bossPos = new Vector2(-143.877f, -137.621f);
            var puddle1 = new Vector2(-137.364f, -128.508f);
            var puddle2 = new Vector2(-143.563f, -124.186f);
            var puddle3 = new Vector2(-147.259f, -131.735f);
            var playerPos = new Vector2(-146.994f, -126.961f);

            var nowSec = StepBoss(script, tracker, sink, 26_286L, ref frameIdx,
                playerPos,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidProtoOmega, bossPos),
                    MakeEventObj(0x4000_0803UL, OidFlameVoidzone, puddle1),
                    MakeEventObj(0x4000_0804UL, OidFlameVoidzone, puddle2),
                    MakeEventObj(0x4000_0805UL, OidFlameVoidzone, puddle3)
                },
                Array.Empty<CombatEvent>(), out _);

            Assert.Equal(3, sink.Hazards.Length);
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                Assert.Equal(6.0f, sink.Hazards[i].Param1, 2);
                Assert.Equal(nowSec, sink.Hazards[i].StartSec, 2);
            }

            // Standing inside an active StartSec==nowSec voidzone triggers immediate emergency escape outside all 3 puddles.
            var res = SolveFromSink(sink, playerPos, nowSec);
            Assert.True(res.NeedsMove);
            Assert.True(Vector2.Distance(res.TargetPoint, puddle1) >= 6.2f, $"Target {res.TargetPoint} inside puddle 1");
            Assert.True(Vector2.Distance(res.TargetPoint, puddle2) >= 6.2f, $"Target {res.TargetPoint} inside puddle 2");
            Assert.True(Vector2.Distance(res.TargetPoint, puddle3) >= 6.2f, $"Target {res.TargetPoint} inside puddle 3");

            // Once outside all 3 puddles, solver stays put safely.
            var safeRes = SolveFromSink(sink, res.TargetPoint, nowSec);
            Assert.Equal(SolveTier.L0Stay, safeRes.Tier);
            Assert.False(safeRes.NeedsMove);

            // Despawn puddles -> hazards clear cleanly.
            StepBoss(script, tracker, sink, 52_500L, ref frameIdx,
                res.TargetPoint,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidProtoOmega, bossPos) },
                Array.Empty<CombatEvent>(), out _);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Issue382_Boss1_GuidedMissileTether_KitesContinuouslyAndClearsOnZeroIdTetherBroken()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var bossPos = new Vector2(-143.45f, -140.551f);
            const ulong selfMissileId = 0x4000_0822UL;
            const ulong allyMissileId = 0x4000_0823UL;

            // Tether 17u attaches both missiles at t=45.343s.
            var selfPosInit = new Vector2(-154.865f, -131.183f);
            var nowSec = StepBoss(script, tracker, sink, 45_343L, ref frameIdx,
                selfPosInit,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidProtoOmega, bossPos),
                    MakeHelper(selfMissileId, OidGuidedMissile, new Vector2(-144f, -116f), -3.142f),
                    MakeHelper(allyMissileId, OidGuidedMissile, new Vector2(-124f, -136f), -1.571f)
                },
                [
                    new CombatEvent(CombatEventKind.Tether, selfMissileId, TetherMissile, 45_343L, 0, seq++, TargetObjectId: SelfPlayerId),
                    new CombatEvent(CombatEventKind.Tether, allyMissileId, TetherMissile, 45_343L, 0, seq++, TargetObjectId: Ally1Id)
                ], out _);

            // Self missile emits 4.5y lethal core Circle; ally missile emits 4.5y core Circle + forward chase Capsule.
            Assert.Equal(3, sink.Hazards.Length);
            Assert.True(sink.HasGoal);
            Assert.True(sink.GoalIsMandatory);
            Assert.Equal(GoalKind.StayOutside, sink.Goal.Kind);
            Assert.Equal(10.5f, sink.Goal.MinRangeYalms, 2);

            // Mid-chase live frame (t=51.627s): missile at (-150.4,-125.0), self at (-154.9,-131.2) (dist 7.60y).
            // Outside 4.5y lethal core -> smooth non-Unavoidable continuous kiting to >=10y away!
            var missileMid = new Vector2(-150.4f, -125.0f);
            var playerMid = new Vector2(-154.9f, -131.2f);
            nowSec = StepBoss(script, tracker, sink, 51_627L, ref frameIdx,
                playerMid,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidProtoOmega, bossPos),
                    MakeHelper(selfMissileId, OidGuidedMissile, missileMid, -2.521f),
                    MakeHelper(allyMissileId, OidGuidedMissile, new Vector2(-133.7f, -141.3f), -2.521f)
                },
                Array.Empty<CombatEvent>(), out _);

            var midRes = SolveFromSink(sink, playerMid, nowSec);
            Assert.NotEqual(SolveTier.Unavoidable, midRes.Tier);
            Assert.True(midRes.NeedsMove);
            Assert.True(Vector2.Distance(midRes.TargetPoint, missileMid) >= 10.0f,
                $"Expected continuous kite target >=10y from missile, got {Vector2.Distance(midRes.TargetPoint, missileMid):F2}y at {midRes.TargetPoint}.");

            // Corner-escape check: player pushed into SW corner (-162,-154) with missile closing from NE (-156,-148) (dist 8.49y).
            var missileCorner = new Vector2(-156f, -148f);
            var playerCorner = new Vector2(-162f, -154f);
            nowSec = StepBoss(script, tracker, sink, 55_500L, ref frameIdx,
                playerCorner,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidProtoOmega, bossPos),
                    MakeHelper(selfMissileId, OidGuidedMissile, missileCorner, 2.356f)
                },
                Array.Empty<CombatEvent>(), out _);

            var cornerRes = SolveFromSink(sink, playerCorner, nowSec);
            Assert.NotEqual(SolveTier.Unavoidable, cornerRes.Tier);
            Assert.True(cornerRes.NeedsMove);
            Assert.True(Vector2.Distance(cornerRes.TargetPoint, missileCorner) >= 10.0f,
                $"Expected corner-escape target >=10y from missile, got {Vector2.Distance(cornerRes.TargetPoint, missileCorner):F2}y.");

            // Live log hit frame (t=58.269s): missile at (-153.127,-148.111), self at (-154.139,-151.661) (dist 3.69y).
            // Old 3y static Voidzone returned L0Stay (NeedsMove=false); new 4.5y core forces immediate escape!
            var missileClose = new Vector2(-153.127f, -148.111f);
            var playerClose = new Vector2(-154.139f, -151.661f);
            nowSec = StepBoss(script, tracker, sink, 58_269L, ref frameIdx,
                playerClose,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidProtoOmega, bossPos),
                    MakeHelper(selfMissileId, OidGuidedMissile, missileClose, 2.722f),
                    MakeHelper(allyMissileId, OidGuidedMissile, new Vector2(-140.703f, -149.462f), 2.976f)
                },
                Array.Empty<CombatEvent>(), out _);

            var closeRes = SolveFromSink(sink, playerClose, nowSec);
            Assert.True(closeRes.NeedsMove);
            Assert.True(Vector2.Distance(closeRes.TargetPoint, missileClose) >= 4.7f,
                $"Expected immediate escape outside 4.5y lethal core, got {Vector2.Distance(closeRes.TargetPoint, missileClose):F2}y.");

            // Live TetherBroken arrives with ActionId=0u while missile entity lingers ~2s post-detonation:
            // must immediately clear missile hazard and StayOutside goal.
            StepBoss(script, tracker, sink, 58_800L, ref frameIdx,
                cornerRes.TargetPoint,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidProtoOmega, bossPos),
                    MakeHelper(selfMissileId, OidGuidedMissile, missileClose, 2.722f)
                },
                [
                    new CombatEvent(CombatEventKind.TetherBroken, selfMissileId, 0u, 58_800L, 0, seq++)
                ], out _);

            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Issue382_Boss2_AssaultCannonConsecutiveCharges_KeepsDelayedDashesAndGuidesBehindFinalWaveCannon()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            const ulong h1 = 0x4000_1132UL;
            const ulong h2 = 0x4000_1131UL;
            const ulong h3 = 0x4000_1130UL;
            const ulong h4 = 0x4000_1129UL;

            // Exact Fight 4 Occurrence 1 coordinates (20261230_125616_T986_RDM_0007.jsonl, t=21.569s..35.227s):
            var playerPos = new Vector2(-0.312f, 6.135f);
            EntitySnapshot[] helpersOcc1 =
            [
                MakeNpc(BossEntityId, OidArchLambda, new Vector2(-0.015f, -0.015f)),
                MakeHelper(h1, OidHelper, new Vector2(0f, 0f), 1.571f),
                MakeHelper(h2, OidHelper, new Vector2(18f, 0f), -1.964f),
                MakeHelper(h3, OidHelper, new Vector2(-12.728f, -12.728f), 0.393f),
                MakeHelper(h4, OidHelper, new Vector2(0f, 18f), 3.142f)
            ];

            StepBoss(script, tracker, sink, 21_569L, ref frameIdx, playerPos, helpersOcc1,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAssaultCast, 21_569L, 0, seq++)], out _);

            StepBoss(script, tracker, sink, 23_652L, ref frameIdx, playerPos, helpersOcc1,
                [new CombatEvent(CombatEventKind.CastStarted, h1, AidRushCharge, 23_652L, 0, seq++) { EffectPositionYalms = new Vector3(17.99f, 0f, -0.015f) }], out _);
            StepBoss(script, tracker, sink, 24_610L, ref frameIdx, playerPos, helpersOcc1,
                [new CombatEvent(CombatEventKind.CastStarted, h2, AidRushCharge, 24_610L, 0, seq++) { EffectPositionYalms = new Vector3(-12.741f, 0f, -12.741f) }], out _);
            StepBoss(script, tracker, sink, 25_060L, ref frameIdx, playerPos, helpersOcc1,
                [new CombatEvent(CombatEventKind.CastFinished, h1, AidRushCharge, 25_060L, 0, seq++)], out _);
            StepBoss(script, tracker, sink, 25_619L, ref frameIdx, playerPos, helpersOcc1,
                [new CombatEvent(CombatEventKind.CastStarted, h3, AidRushCharge, 25_619L, 0, seq++) { EffectPositionYalms = new Vector3(-0.015f, 0f, 17.99f) }], out _);
            StepBoss(script, tracker, sink, 26_102L, ref frameIdx, playerPos, helpersOcc1,
                [new CombatEvent(CombatEventKind.CastFinished, h2, AidRushCharge, 26_102L, 0, seq++)], out _);
            var t4StartSec = StepBoss(script, tracker, sink, 26_652L, ref frameIdx, playerPos, helpersOcc1,
                [new CombatEvent(CombatEventKind.CastStarted, h4, AidRushCharge, 26_652L, 0, seq++) { EffectPositionYalms = new Vector3(-0.015f, 0f, -14.023f) }], out _);

            // Even after all 4 telegraphs finish (25518u CastFinished), all 4 delayed dash rects + predicted 25519u cone MUST stay active.
            var afterTelegraphsSec = StepBoss(script, tracker, sink, 28_060L, ref frameIdx, playerPos, helpersOcc1,
                [
                    new CombatEvent(CombatEventKind.CastFinished, h3, AidRushCharge, 27_119L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastFinished, h4, AidRushCharge, 28_060L, 0, seq++)
                ], out _);

            Assert.Equal(5, sink.Hazards.Length); // 4 dashes + 1 predicted 180-deg Wave Cannon cone
            var coneCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidWaveCannon)
                {
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(-14.023f, sink.Hazards[i].Origin.Y, 2);
                    coneCount++;
                }
            }
            Assert.Equal(1, coneCount);

            // Solver from live hit coordinate (-0.312, 6.135) must advance North toward the safe crescent
            // while dodging all 4 delayed dashes, and arrive behind (-0.015, -14.023) before 25519u resolves!
            var simPos = playerPos;
            var resOcc1 = SolveFromSink(sink, simPos, afterTelegraphsSec);
            Assert.NotEqual(SolveTier.Unavoidable, resOcc1.Tier);
            Assert.True(resOcc1.NeedsMove);
            Assert.True(resOcc1.TargetPoint.Y < simPos.Y - 10f,
                $"Expected solver to move strongly North toward safe crescent, got {resOcc1.TargetPoint} from {simPos}.");
            simPos = AdvanceTowards(simPos, resOcc1.TargetPoint, speed: 6.0f, dtSec: 1.4f);

            // Pop 3x 25516u (including a duplicate multi-target ActionEffect within 0.05s) + 1x 25517u while walking at 6 y/s:
            var step1Sec = StepBoss(script, tracker, sink, 28_100L, ref frameIdx, simPos, helpersOcc1,
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidRushStep, 28_100L, 0, seq++),
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidRushStep, 28_120L, 0, seq++)
                ], out _);
            Assert.Equal(4, sink.Hazards.Length); // 3 remaining dashes + 1 cone
            var step1Res = SolveFromSink(sink, simPos, step1Sec);
            Assert.NotEqual(SolveTier.Unavoidable, step1Res.Tier);
            simPos = AdvanceTowards(simPos, step1Res.TargetPoint, speed: 6.0f, dtSec: 1.1f);

            var step2Sec = StepBoss(script, tracker, sink, 29_200L, ref frameIdx, simPos, helpersOcc1,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidRushStep, 29_200L, 0, seq++)], out _);
            Assert.Equal(3, sink.Hazards.Length); // 2 remaining dashes + 1 cone
            var step2Res = SolveFromSink(sink, simPos, step2Sec);
            Assert.NotEqual(SolveTier.Unavoidable, step2Res.Tier);
            simPos = AdvanceTowards(simPos, step2Res.TargetPoint, speed: 6.0f, dtSec: 1.1f);

            var step3Sec = StepBoss(script, tracker, sink, 30_300L, ref frameIdx, simPos, helpersOcc1,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidRushStep, 30_300L, 0, seq++)], out _);
            Assert.Equal(2, sink.Hazards.Length); // 1 remaining dash + 1 cone
            var step3Res = SolveFromSink(sink, simPos, step3Sec);
            Assert.NotEqual(SolveTier.Unavoidable, step3Res.Tier);
            simPos = AdvanceTowards(simPos, step3Res.TargetPoint, speed: 6.0f, dtSec: 1.1f);

            var step4Sec = StepBoss(script, tracker, sink, 31_400L, ref frameIdx, simPos, helpersOcc1,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidRushFinal, 31_400L, 0, seq++) { EffectPositionYalms = new Vector3(-0.015f, 0f, -14.023f) }], out _);
            Assert.Equal(1, sink.Hazards.Length); // Only predicted 25519u cone remains
            Assert.Equal(AidWaveCannon, sink.HazardMeta[0].ActionId);
            var step4Res = SolveFromSink(sink, simPos, step4Sec);
            Assert.NotEqual(SolveTier.Unavoidable, step4Res.Tier);
            simPos = AdvanceTowards(simPos, step4Res.TargetPoint, speed: 6.0f, dtSec: 1.4f);

            // Real CastStarted 25519u replaces predicted cone without duplication; player is safely in North crescent!
            var coneSec = StepBoss(script, tracker, sink, 32_802L, ref frameIdx, simPos,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidArchLambda, new Vector2(-0.015f, -14.023f), 0f) },
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidWaveCannon, 32_802L, 0, seq++)], out _);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidWaveCannon, sink.HazardMeta[0].ActionId);
            Assert.True(simPos.Y < -14.023f,
                $"Expected player to have arrived in safe North crescent (Z < -14.023) before 25519u cast, got {simPos}.");
            Assert.True(sink.Hazards[0].SignedDistance(simPos) >= 0.25f,
                $"Player at {simPos} still clipped 25519u cone (sdf={sink.Hazards[0].SignedDistance(simPos):F2}).");
            var coneRes = SolveFromSink(sink, simPos, coneSec);
            Assert.Equal(SolveTier.L0Stay, coneRes.Tier);

            StepBoss(script, tracker, sink, 35_227L, ref frameIdx, simPos,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidArchLambda, new Vector2(-0.015f, -14.023f), 0f) },
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidWaveCannon, 35_227L, 0, seq++)], out _);
            Assert.Equal(0, sink.Hazards.Length);

            // Also verify Occurrence 2 mirrored South ending (0, +13.992) -> safe South crescent goal (Z > +13.992).
            EntitySnapshot[] helpersOcc2 =
            [
                MakeNpc(BossEntityId, OidArchLambda, new Vector2(-0.015f, -0.015f)),
                MakeHelper(h1, OidHelper, new Vector2(0f, 0f), -1.571f),
                MakeHelper(h2, OidHelper, new Vector2(-18f, 0f), 1.178f),
                MakeHelper(h3, OidHelper, new Vector2(12.728f, 12.728f), -2.749f),
                MakeHelper(h4, OidHelper, new Vector2(0f, -18f), 0f)
            ];
            StepBoss(script, tracker, sink, 91_623L, ref frameIdx, Vector2.Zero, helpersOcc2,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAssaultCast, 91_623L, 0, seq++)], out _);
            StepBoss(script, tracker, sink, 93_617L, ref frameIdx, Vector2.Zero, helpersOcc2,
                [new CombatEvent(CombatEventKind.CastStarted, h1, AidRushCharge, 93_617L, 0, seq++) { EffectPositionYalms = new Vector3(-18.021f, 0f, -0.015f) }], out _);
            StepBoss(script, tracker, sink, 94_594L, ref frameIdx, Vector2.Zero, helpersOcc2,
                [new CombatEvent(CombatEventKind.CastStarted, h2, AidRushCharge, 94_594L, 0, seq++) { EffectPositionYalms = new Vector3(12.711f, 0f, 12.711f) }], out _);
            StepBoss(script, tracker, sink, 95_680L, ref frameIdx, Vector2.Zero, helpersOcc2,
                [new CombatEvent(CombatEventKind.CastStarted, h3, AidRushCharge, 95_680L, 0, seq++) { EffectPositionYalms = new Vector3(-0.015f, 0f, -18.021f) }], out _);
            var occ2Sec = StepBoss(script, tracker, sink, 96_711L, ref frameIdx, new Vector2(1f, -5f), helpersOcc2,
                [new CombatEvent(CombatEventKind.CastStarted, h4, AidRushCharge, 96_711L, 0, seq++) { EffectPositionYalms = new Vector3(-0.015f, 0f, 13.992f) }], out _);

            Assert.True(sink.HasGoal);
            Assert.True(sink.Goal.TargetPosition.Y > 13.992f,
                $"Expected safe crescent goal South of final dash (+13.992), got {sink.Goal.TargetPosition}.");
            var simPos2 = new Vector2(1f, -5f);
            var resOcc2 = SolveFromSink(sink, simPos2, occ2Sec);
            Assert.NotEqual(SolveTier.Unavoidable, resOcc2.Tier);
            simPos2 = AdvanceTowards(simPos2, resOcc2.TargetPoint, speed: 6.0f, dtSec: 1.0f);

            var occ2Step1Sec = StepBoss(script, tracker, sink, 97_700L, ref frameIdx, simPos2, helpersOcc2,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidRushStep, 97_700L, 0, seq++)], out _);
            var occ2Step1Res = SolveFromSink(sink, simPos2, occ2Step1Sec);
            Assert.NotEqual(SolveTier.Unavoidable, occ2Step1Res.Tier);
            simPos2 = AdvanceTowards(simPos2, occ2Step1Res.TargetPoint, speed: 6.0f, dtSec: 1.1f);

            var occ2Step2Sec = StepBoss(script, tracker, sink, 98_800L, ref frameIdx, simPos2, helpersOcc2,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidRushStep, 98_800L, 0, seq++)], out _);
            var occ2Step2Res = SolveFromSink(sink, simPos2, occ2Step2Sec);
            Assert.NotEqual(SolveTier.Unavoidable, occ2Step2Res.Tier);
            simPos2 = AdvanceTowards(simPos2, occ2Step2Res.TargetPoint, speed: 6.0f, dtSec: 1.1f);

            var occ2Step3Sec = StepBoss(script, tracker, sink, 99_900L, ref frameIdx, simPos2, helpersOcc2,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidRushStep, 99_900L, 0, seq++)], out _);
            var occ2Step3Res = SolveFromSink(sink, simPos2, occ2Step3Sec);
            Assert.NotEqual(SolveTier.Unavoidable, occ2Step3Res.Tier);
            simPos2 = AdvanceTowards(simPos2, occ2Step3Res.TargetPoint, speed: 6.0f, dtSec: 1.1f);

            var occ2Step4Sec = StepBoss(script, tracker, sink, 101_000L, ref frameIdx, simPos2, helpersOcc2,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidRushFinal, 101_000L, 0, seq++) { EffectPositionYalms = new Vector3(-0.015f, 0f, 13.992f) }], out _);
            var occ2Step4Res = SolveFromSink(sink, simPos2, occ2Step4Sec);
            Assert.NotEqual(SolveTier.Unavoidable, occ2Step4Res.Tier);
            simPos2 = AdvanceTowards(simPos2, occ2Step4Res.TargetPoint, speed: 6.0f, dtSec: 1.7f);

            var occ2ConeSec = StepBoss(script, tracker, sink, 102_691L, ref frameIdx, simPos2,
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidArchLambda, new Vector2(-0.015f, 13.992f), MathF.PI) },
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidWaveCannon, 102_691L, 0, seq++)], out _);
            Assert.True(simPos2.Y > 13.992f,
                $"Expected player to arrive in safe South crescent (Z > +13.992) before 25519u cast, got {simPos2}.");
            Assert.True(sink.Hazards[0].SignedDistance(simPos2) >= 0.25f,
                $"Player at {simPos2} clipped Occ 2 25519u cone (sdf={sink.Hazards[0].SignedDistance(simPos2):F2}).");
            Assert.Equal(SolveTier.L0Stay, SolveFromSink(sink, simPos2, occ2ConeSec).Tier);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    private static Vector2 AdvanceTowards(Vector2 from, Vector2 to, float speed, float dtSec)
    {
        var delta = to - from;
        var dist = delta.Length();
        var maxStep = speed * dtSec;
        return dist <= maxStep || dist < 1e-4f ? to : from + ((delta / dist) * maxStep);
    }

    [Fact]
    public void Issue382_Boss2_SniperCannonLimitCut_GuidesNumber4ToBaitPositionAndAvoidsAllyBeams()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Exact Fight 4 Sniper Cannon coordinates (20261230_125616_T986_RDM_0007.jsonl, t=62.549s..70.245s):
            const ulong h1 = 0x4000_1127UL; // (0, -12) #1 (79u)
            const ulong h2 = 0x4000_1126UL; // (0,  -4) #2 (80u)
            const ulong h3 = 0x4000_1125UL; // (0,   4) #3 (81u)
            const ulong h4 = 0x4000_1124UL; // (0,  12) #4 (82u)
            const ulong hLine = 0x4000_1128UL; // (0, -19.5) 25521u center line

            var selfPos = new Vector2(6.378f, -10.451f); // Self got #4 (82u) while standing far North!
            var ally1Pos = new Vector2(7.584f, -0.717f); // #1 (79u)
            var ally2Pos = new Vector2(-11.255f, -4.166f); // #2 (80u)
            var ally3Pos = new Vector2(5.9f, -15.9f); // #3 (81u) - beam from (0,4) through (5.9,-15.9) hits (6.378,-10.451)!

            EntitySnapshot[] npcs =
            [
                MakeNpc(BossEntityId, OidArchLambda, new Vector2(-0.015f, -19.516f), 0f),
                MakeHelper(h1, OidHelper, new Vector2(0f, -12f), 0f),
                MakeHelper(h2, OidHelper, new Vector2(0f, -4f), 0f),
                MakeHelper(h3, OidHelper, new Vector2(0f, 4f), 0f),
                MakeHelper(h4, OidHelper, new Vector2(0f, 12f), 0f),
                MakeHelper(hLine, OidHelper, new Vector2(0f, -19.5f), 0f)
            ];

            var nowSec = StepBossFullParty(script, tracker, sink, 62_549L, ref frameIdx,
                selfPos, ally1Pos, ally2Pos, ally3Pos, npcs,
                [
                    new CombatEvent(CombatEventKind.Headmarker, h1, 79u, 62_549L, 0, seq++, TargetObjectId: h1),
                    new CombatEvent(CombatEventKind.Headmarker, Ally1Id, 79u, 62_549L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.Headmarker, h2, 80u, 62_549L, 0, seq++, TargetObjectId: h2),
                    new CombatEvent(CombatEventKind.Headmarker, Ally2Id, 80u, 62_549L, 0, seq++, TargetObjectId: Ally2Id),
                    new CombatEvent(CombatEventKind.Headmarker, h3, 81u, 62_549L, 0, seq++, TargetObjectId: h3),
                    new CombatEvent(CombatEventKind.Headmarker, Ally3Id, 81u, 62_549L, 0, seq++, TargetObjectId: Ally3Id),
                    new CombatEvent(CombatEventKind.Headmarker, h4, 82u, 62_549L, 0, seq++, TargetObjectId: h4),
                    new CombatEvent(CombatEventKind.Headmarker, SelfPlayerId, 82u, 62_549L, 0, seq++, TargetObjectId: SelfPlayerId)
                ], out _);

            nowSec = StepBossFullParty(script, tracker, sink, 62_723L, ref frameIdx,
                selfPos, ally1Pos, ally2Pos, ally3Pos, npcs,
                [
                    new CombatEvent(CombatEventKind.CastStarted, hLine, AidAssaultManeuver, 62_723L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSniperCast, 62_723L, 0, seq++)
                ], out _);

            // Expect 1x 25521u center line + 3x 25522u ally sniper beams (excluding self #4's unavoidable beam).
            var sniperBeamCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidSniperShot)
                {
                    Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                    Assert.Equal(40f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(3f, sink.Hazards[i].Param2, 2);
                    sniperBeamCount++;
                }
            }
            Assert.Equal(3, sniperBeamCount);

            // Mandatory PointAnchor goal guides #4 next to Helper 4 (0, 12), perpendicular outside 25521u (|X| > 4).
            Assert.True(sink.HasGoal);
            Assert.True(sink.GoalIsMandatory);
            Assert.Equal(GoalKind.PointAnchor, sink.Goal.Kind);
            Assert.Equal(12f, sink.Goal.TargetPosition.Y, 1);
            Assert.True(MathF.Abs(sink.Goal.TargetPosition.X) >= 6.0f,
                $"Expected bait spot outside 4y center line, got {sink.Goal.TargetPosition}.");

            var res = SolveFromSink(sink, selfPos, nowSec);
            Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
            Assert.True(res.NeedsMove);
            Assert.True(Vector2.Distance(res.TargetPoint, sink.Goal.TargetPosition) <= 2.0f,
                $"Expected solver to move near #4 bait spot {sink.Goal.TargetPosition}, got {res.TargetPoint}.");
            for (var i = 0; i < sink.Hazards.Length; i++)
                Assert.True(sink.Hazards[i].SignedDistance(res.TargetPoint) >= 0.20f,
                    $"Bait target {res.TargetPoint} clipped hazard action={sink.HazardMeta[i].ActionId}.");

            // If ally #3 moves to aim their beam directly over East (+6.5, 12), component flips #4 to West (-6.5, 12).
            var ally3BlockingEast = new Vector2(6.5f, 12f);
            nowSec = StepBossFullParty(script, tracker, sink, 64_000L, ref frameIdx,
                selfPos, ally1Pos, ally2Pos, ally3BlockingEast, npcs,
                Array.Empty<CombatEvent>(), out _);
            Assert.True(sink.HasGoal);
            Assert.True(sink.Goal.TargetPosition.X <= -6.0f,
                $"Expected #4 bait spot to flip West when East is blocked by ally #3's beam, got {sink.Goal.TargetPosition}.");

            // All 4 helpers fire 25522u -> all sniper beams and bait goal clear cleanly.
            StepBossFullParty(script, tracker, sink, 70_250L, ref frameIdx,
                sink.Goal.TargetPosition, ally1Pos, ally2Pos, ally3Pos, npcs,
                [
                    new CombatEvent(CombatEventKind.ActionEffect, h1, AidSniperShot, 69_971L, 0, seq++),
                    new CombatEvent(CombatEventKind.ActionEffect, h2, AidSniperShot, 70_046L, 0, seq++),
                    new CombatEvent(CombatEventKind.ActionEffect, h3, AidSniperShot, 70_121L, 0, seq++),
                    new CombatEvent(CombatEventKind.ActionEffect, h4, AidSniperShot, 70_245L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastFinished, hLine, AidAssaultManeuver, 70_129L, 0, seq++)
                ], out _);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.HasGoal);

            // Verify Duty Support / Trust NPC buddies (DataId != 0, IsNpcBuddy=true, PartySlot>=0) are tracked as party, not helpers.
            StepBossFullParty(script, tracker, sink, 130_000L, ref frameIdx,
                selfPos, ally1Pos, ally2Pos, ally3Pos, npcs,
                [
                    new CombatEvent(CombatEventKind.Headmarker, h1, 79u, 130_000L, 0, seq++, TargetObjectId: h1),
                    new CombatEvent(CombatEventKind.Headmarker, Ally1Id, 79u, 130_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.Headmarker, h4, 82u, 130_000L, 0, seq++, TargetObjectId: h4),
                    new CombatEvent(CombatEventKind.Headmarker, SelfPlayerId, 82u, 130_000L, 0, seq++, TargetObjectId: SelfPlayerId)
                ], out _, npcBuddies: true);
            Assert.True(sink.HasGoal);
            Assert.Equal(12f, sink.Goal.TargetPosition.Y, 1);
            Assert.Single(sink.Hazards.ToArray()); // Ally1 NPC buddy laser emitted
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
