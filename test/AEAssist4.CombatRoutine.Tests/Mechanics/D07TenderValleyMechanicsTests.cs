using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d07tendervalley</c> (Tender Valley, Territory 1203, CFC 834):
/// verifies all 4 encounter stages (3 bosses + Yok Huy Attestant mini-boss) via SyncActiveBoss,
/// complete removal of unbounded arena, explicit Lumina durations and SourceActor origins,
/// FFLogs-verified headmarker suppression (161u, 311u, 341u), statue tether ownership (37u),
/// tankbuster cast shell hint (36744u), exclusion of auto-sensed / curse-clear cues, and ResetRun cleanup.
/// </summary>
public sealed class D07TenderValleyMechanicsTests
{
    private const uint TerritoryTenderValley = 1203u;

    private const uint OidBarreltender = 0x4234u;
    private const uint OidAnthracite = 0x41BEu;
    private const uint OidYokHuyAttestant = 0x4253u;
    private const uint OidBlackenedStatue = 0x4254u;
    private const uint OidYokHuyAltar = 0x448Du;
    private const uint OidGreatestSerpent = 0x4164u;
    private const uint OidLesserSerpent = 0x41DEu;

    private const uint AidPricklyLeft = 39154u;
    private const uint AidPricklyRight = 39155u;
    private const uint AidHeavyweightNeedles = 37386u;
    private const uint AidCactusSmall = 37388u;
    private const uint AidCactusBig = 37389u;
    private const uint AidBarrelBreaker = 37390u;
    private const uint AidSucculentStomp = 37391u;
    private const uint AidBarbedBellow = 37392u;
    private const uint AidHeavyweightSmash = 39242u;
    private const uint IconStackBoss1 = 161u;

    private const uint AidHotBlastLong = 36545u;
    private const uint AidHotBlastShort = 36551u;
    private const uint AidGreyBombLong = 36401u;
    private const uint AidGreyBombShort = 36402u;
    private const uint AidBombDropLong = 36543u;
    private const uint AidBombDropShort = 36549u;
    private const uint AidAnthraSpread = 36553u;
    private const uint AidAnthraStack = 36555u;
    private const uint AidCarbonaceousCombustion = 36557u;
    private const uint AidChimneySmack = 38468u;
    private const uint IconSpreadBoss2 = 311u;

    private const uint AidEarthshakerAltar = 39221u;
    private const uint AidSunToss = 38539u;
    private const uint AidBoulderToss = 38540u;
    private const uint AidRageWaveShell = 38538u;
    private const uint AidRageWaveShort = 39823u;
    private const uint AidRageWaveMid = 39824u;
    private const uint AidRageWaveLong = 39825u;
    private const uint TetherStatueLaser = 37u;

    private const uint AidBouncyRect = 36750u;
    private const uint AidBouncyCircle = 36749u;
    private const uint AidMoistPuddle = 36754u;
    private const uint AidMoistPuddleClear = 36755u;
    private const uint AidFloodKnockback = 36756u;
    private const uint AidScreesShell = 36744u;
    private const uint AidScreesResolve = 36757u;
    private const uint AidLabyrinth = 36745u;
    private const uint AidTulidisaster = 36748u;
    private const uint IconTankbusterBoss3 = 341u;
    private const uint IconSpreadBoss3 = 139u;
    private const uint IconCurseClearCue = 503u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d07tendervalley_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d07tendervalley", "scripts", "D07tendervalleyEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d07tendervalley script compile failed: {loaded.ErrorSummary}");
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
        bool isDead = false) => new(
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
        IsTargetable: !isDead,
        IsHostile: true,
        IsDead: isDead,
        InCombat: true,
        CurrentHp: isDead ? 0u : 500_000u,
        MaxHp: 500_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: SelfPlayerId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static CombatFrame BuildFrame(
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events) => new()
    {
        Header = new CombatFrameHeader(nowMs, TerritoryTenderValley, frameIdx++),
        Player = new PlayerSnapshot(
            ObjectId: SelfPlayerId,
            JobId: JobId.Paladin,
            Level: 100,
            PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
            FacingRadians: 0f,
            CurrentHp: 150_000u,
            MaxHp: 150_000u,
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
            new(0, SelfPlayerId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
            },
            new(1, Ally1Id, JobId.WhiteMage, 100, 110_000u, 110_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Healer,
                PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
            }
        },
        Statuses = Array.Empty<StatusSnapshot>(),
        Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
    };

    private static float StepBoss(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        out EncounterModule activeModule)
    {
        var frame = BuildFrame(nowMs, ref frameIdx, playerXZ, allyXZ, entities, events);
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
    public void AllFourEncounters_HaveBoundedArenasAndExpectedOwnership()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(4, script.BossStageCount);
            ulong frameIdx = 1UL;

            // Boss 1: Barreltender
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(-65f, 478f), new Vector2(-60f, 470f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBarreltender, new Vector2(-65f, 470f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.Equal(new Vector2(-65f, 470f), sink.ArenaBounds.Center);
                Assert.Equal(24.5f, sink.ArenaBounds.Param1, 2);
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPricklyLeft));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPricklyRight));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidHeavyweightNeedles));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidBarrelBreaker));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSucculentStomp));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidBarbedBellow));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidHeavyweightSmash));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconStackBoss1));
                // Omen 257 cactus circles stay with AutoHazardSensor.
                Assert.False(ContainsId(sink.EngineOwnedActionIds, AidCactusSmall));
                Assert.False(ContainsId(sink.EngineOwnedActionIds, AidCactusBig));
            }

            // Boss 2: Anthracite
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(-130f, -45f), new Vector2(-124f, -51f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidAnthracite, new Vector2(-130f, -51f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.Equal(new Vector2(-130f, -51f), sink.ArenaBounds.Center);
                Assert.Equal(18f, sink.ArenaBounds.Param1, 2);
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidHotBlastLong));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidHotBlastShort));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidGreyBombLong));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidGreyBombShort));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAnthraSpread));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAnthraStack));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCarbonaceousCombustion));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidChimneySmack));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconSpreadBoss2));
                // 0-damage bomb drop shells remain unowned.
                Assert.False(ContainsId(sink.EngineOwnedActionIds, AidBombDropLong));
                Assert.False(ContainsId(sink.EngineOwnedActionIds, AidBombDropShort));
            }

            // Mini-boss: Yok Huy Attestant (bounded corridor verified)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 3_000L, ref frameIdx,
                    new Vector2(-130f, -475f), new Vector2(-125f, -479f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidYokHuyAttestant, new Vector2(-130f, -479f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.Equal(new Vector2(-130f, -475.5f), sink.ArenaBounds.Center);
                Assert.Equal(17.5f, sink.ArenaBounds.Param1, 2);
                Assert.Equal(24f, sink.ArenaBounds.Param2, 2);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-130f, -479f)));
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-147f, -479f)));
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-113f, -479f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-155f, -479f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-130f, -505f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidEarthshakerAltar));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSunToss));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidBoulderToss));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRageWaveShell));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRageWaveShort));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRageWaveMid));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRageWaveLong));
                Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherStatueLaser));
            }

            // Boss 3: Greatest Serpent of Tural
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 4_000L, ref frameIdx,
                    new Vector2(-130f, -548f), new Vector2(-126f, -554f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidGreatestSerpent, new Vector2(-130f, -554f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.Equal(new Vector2(-130f, -554f), sink.ArenaBounds.Center);
                Assert.Equal(14.5f, sink.ArenaBounds.Param1, 2);
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidBouncyRect));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidBouncyCircle));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMoistPuddle));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMoistPuddleClear));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidFloodKnockback));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidScreesShell));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidScreesResolve));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidLabyrinth));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidTulidisaster));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, 39981u));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, 39982u));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, 39983u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconSpreadBoss3));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconTankbusterBoss3));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 543u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 542u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 62u));
                // Post-Labyrinth curse-clear visual cue must NOT be swallowed as a hazard.
                Assert.False(ContainsId(sink.EngineOwnedHeadmarkerIds, IconCurseClearCue));
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss1AndBoss2_EmitVerifiedDurationsOriginsAndClearOnFinish()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Boss 1: 39154u (7.0s SourceActor) and 37386u (6.5s SourceActor)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var nowSec = StepBoss(script, tracker, sink, 10_000L, ref frameIdx,
                    new Vector2(-65f, 480f), new Vector2(-60f, 470f),
                    new EntitySnapshot[]
                    {
                        MakeNpc(BossEntityId, OidBarreltender, new Vector2(-62f, 468f), facingRad: 0.5f),
                        MakeNpc(HelperEntityId, OidBarreltender, new Vector2(-65f, 470f), facingRad: 1.2f)
                    },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPricklyLeft, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                        {
                            EffectPositionYalms = new Vector3(-50f, 0f, 450f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidHeavyweightNeedles, 10_000L, 0, seq++, TargetObjectId: HelperEntityId)
                        {
                            EffectPositionYalms = new Vector3(-80f, 0f, 460f)
                        }
                    ],
                    out var b1Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var dur = h.EndSec - nowSec;
                    switch (sink.HazardMeta[i].ActionId)
                    {
                        case AidPricklyLeft:
                            Assert.Equal(HazardKind.Cone, h.Kind);
                            Assert.Equal(new Vector2(-62f, 468f), h.Origin);
                            Assert.Equal(7.0f, dur, 2);
                            matched++;
                            break;
                        case AidHeavyweightNeedles:
                            Assert.Equal(HazardKind.Cone, h.Kind);
                            Assert.Equal(new Vector2(-65f, 470f), h.Origin);
                            Assert.Equal(6.5f, dur, 2);
                            matched++;
                            break;
                    }
                }
                Assert.Equal(2, matched);

                b1Module.ResetRun();
                StepBoss(script, tracker, sink, 11_000L, ref frameIdx,
                    new Vector2(-65f, 480f), new Vector2(-60f, 470f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBarreltender, new Vector2(-62f, 468f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(0, sink.Hazards.Length);
            }

            // Boss 2: 36545u (11.5s SourceActor rect hw=3) and 36401u (11.5s CastLocation circle r=10)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var nowSec = StepBoss(script, tracker, sink, 20_000L, ref frameIdx,
                    new Vector2(-130f, -45f), new Vector2(-124f, -51f),
                    new EntitySnapshot[]
                    {
                        MakeNpc(BossEntityId, OidAnthracite, new Vector2(-130f, -51f)),
                        MakeNpc(HelperEntityId, OidAnthracite, new Vector2(-148f, -36f), facingRad: 1.57f)
                    },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidHotBlastLong, 20_000L, 0, seq++, TargetObjectId: HelperEntityId),
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGreyBombLong, 20_000L, 0, seq++, TargetObjectId: Ally1Id)
                        {
                            EffectPositionYalms = new Vector3(-118.7f, 0f, -39.7f)
                        },
                        new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconSpreadBoss2, 20_000L, 0, seq++, TargetObjectId: Ally1Id),
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAnthraSpread, 20_000L, 0, seq++, TargetObjectId: Ally1Id)
                    ],
                    out var b2Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var dur = h.EndSec - nowSec;
                    switch (sink.HazardMeta[i].ActionId)
                    {
                        case AidHotBlastLong:
                            Assert.Equal(HazardKind.Rect, h.Kind);
                            Assert.Equal(new Vector2(-148f, -36f), h.Origin);
                            Assert.Equal(11.5f, dur, 2);
                            matched++;
                            break;
                        case AidGreyBombLong:
                            Assert.Equal(HazardKind.Circle, h.Kind);
                            Assert.Equal(10f, h.Param1, 2);
                            Assert.Equal(11.5f, dur, 2);
                            matched++;
                            break;
                        case AidAnthraSpread:
                            Assert.Equal(HazardKind.Circle, h.Kind);
                            Assert.True(dur >= 5.5f, $"Expected spread 36553u >= 5.5s, got {dur}");
                            matched++;
                            break;
                    }
                }
                Assert.Equal(3, matched);

                b2Module.ResetRun();
                StepBoss(script, tracker, sink, 21_000L, ref frameIdx,
                    new Vector2(-130f, -45f), new Vector2(-124f, -51f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidAnthracite, new Vector2(-130f, -51f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(0, sink.Hazards.Length);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MiniBossAndBoss3_StatueTetherNoBogusWalls_LesserSerpentOriginsAndTankbusterLead()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Mini-boss: tether 37u emits zero fabricated hazards while 39221u/38539u use 3.0s durations.
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var nowSec = StepBoss(script, tracker, sink, 30_000L, ref frameIdx,
                    new Vector2(-130f, -475f), new Vector2(-125f, -479f),
                    new EntitySnapshot[]
                    {
                        MakeNpc(BossEntityId, OidYokHuyAttestant, new Vector2(-130f, -479f)),
                        MakeNpc(HelperEntityId, OidBlackenedStatue, new Vector2(-147.5f, -479f)),
                        MakeNpc(0x4000_0300UL, OidYokHuyAltar, new Vector2(-126f, -472f))
                    },
                    [
                        new CombatEvent(CombatEventKind.Tether, HelperEntityId, TetherStatueLaser, 30_000L, 0, seq++, TargetObjectId: BossEntityId),
                        new CombatEvent(CombatEventKind.CastStarted, 0x4000_0300UL, AidEarthshakerAltar, 30_000L, 0, seq++, TargetObjectId: 0x4000_0300UL),
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSunToss, 30_000L, 0, seq++, TargetObjectId: Ally1Id)
                        {
                            EffectPositionYalms = new Vector3(-125f, 0f, -479f)
                        }
                    ],
                    out var yhModule);

                Assert.Equal(2, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var dur = sink.Hazards[i].EndSec - nowSec;
                    Assert.Equal(3.0f, dur, 2);
                    if (sink.HazardMeta[i].ActionId == AidEarthshakerAltar)
                        Assert.Equal(new Vector2(-126f, -472f), sink.Hazards[i].Origin);
                }

                yhModule.ResetRun();
                StepBoss(script, tracker, sink, 31_000L, ref frameIdx,
                    new Vector2(-130f, -475f), new Vector2(-125f, -479f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidYokHuyAttestant, new Vector2(-130f, -479f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(0, sink.Hazards.Length);
            }

            // Boss 3: Lesser Serpent 36750u/36749u (7.0s SourceActor) + 341u tankbuster lead (6.0s) + 36744u hint.
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var nowSec = StepBoss(script, tracker, sink, 40_000L, ref frameIdx,
                    new Vector2(-130f, -548f), new Vector2(-126f, -554f),
                    new EntitySnapshot[]
                    {
                        MakeNpc(BossEntityId, OidGreatestSerpent, new Vector2(-130f, -554f)),
                        MakeNpc(HelperEntityId, OidLesserSerpent, new Vector2(-136f, -560f), facingRad: 0.78f)
                    },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidBouncyRect, 40_000L, 0, seq++, TargetObjectId: HelperEntityId),
                        new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidBouncyCircle, 40_000L, 0, seq++, TargetObjectId: HelperEntityId),
                        new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconTankbusterBoss3, 40_000L, 0, seq++, TargetObjectId: SelfPlayerId),
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidScreesShell, 40_000L, 0, seq++, TargetObjectId: SelfPlayerId)
                    ],
                    out var b3Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var dur = h.EndSec - nowSec;
                    switch (sink.HazardMeta[i].ActionId)
                    {
                        case AidBouncyRect:
                            Assert.Equal(HazardKind.Rect, h.Kind);
                            Assert.Equal(new Vector2(-136f, -560f), h.Origin);
                            Assert.Equal(7.0f, dur, 2);
                            matched++;
                            break;
                        case AidBouncyCircle:
                            Assert.Equal(HazardKind.Circle, h.Kind);
                            Assert.Equal(new Vector2(-136f, -560f), h.Origin);
                            Assert.Equal(7.0f, dur, 2);
                            matched++;
                            break;
                    }
                }
                Assert.Equal(2, matched);
                Assert.True(sink.HasLiveTankBusterTarget(SelfPlayerId, nowSec));
                Assert.NotNull(sink.NextTankBusterInSec);
                Assert.True(sink.NextTankBusterInSec!.Value >= 3.5f);

                b3Module.ResetRun();
                StepBoss(script, tracker, sink, 41_000L, ref frameIdx,
                    new Vector2(-130f, -548f), new Vector2(-126f, -554f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidGreatestSerpent, new Vector2(-130f, -554f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(0, sink.Hazards.Length);
                Assert.Null(sink.NextTankBusterInSec);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
