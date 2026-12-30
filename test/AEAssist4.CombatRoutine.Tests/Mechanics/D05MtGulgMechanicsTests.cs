using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d05mt_gulg</c> (Mt. Gulg, Territory 822, CFC 659):
/// verifies all 6 stages via SyncActiveBoss, complete removal of unbounded trash arenas with
/// bounded planmap.lgb / flow.json corridor switching, preserved rich boss components
/// (Exegesis, JudgmentDay, PerfectContrition, PenancePianissimo, GoldChaser),
/// explicit CN Lumina SimpleAoe durations and SourceActor origins, and ResetRun cleanup.
/// </summary>
public sealed class D05MtGulgMechanicsTests
{
    private const uint TerritoryMtGulg = 822u;

    private const uint OidCruelty = 0x27CAu;
    private const uint OidWhimsy = 0x27CCu;
    private const uint OidObscenity = 0x27CEu;
    private const uint OidApathy = 0x28F0u;
    private const uint OidPrejudice = 0x28F2u;
    private const uint OidRevelry = 0x28F3u;

    private const uint AidTyphoonWingShort = 15616u;
    private const uint AidTyphoonWingLong = 17153u;
    private const uint AidLumenInfinitum = 16818u;
    private const uint AidCycloneWing = 15619u;
    private const uint AidEarthShaker = 16245u;
    private const uint AidSanctifiedGale = 16813u;
    private const uint AidSanctifiedLight = 16814u;
    private const uint AidCatechism = 15625u;
    private const uint AidExegesisCross = 16988u;
    private const uint AidExegesisHit = 15623u;
    private const uint AidSolitaireRing = 15642u;
    private const uint AidPenanceDonut = 18025u;
    private const uint AidGloriousRight = 16248u;
    private const uint AidRayShot = 16251u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d05mt_gulg_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d05mt_gulg", "scripts", "D05mtGulgEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d05mt_gulg script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryMtGulg, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 79,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 80_000u,
                MaxHp: 80_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 79, 80_000u, 80_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 79, 60_000u, 60_000u, 10_000u, 10_000u, false)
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
    public void AllSixStages_HaveBoundedArenasAndCorridorSwitching()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(6, script.BossStageCount);
            ulong frameIdx = 1UL;

            // Boss 1: Forgiven Cruelty (CustomMultiDiff preserved)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(188f, -162f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidCruelty, new Vector2(188f, -170f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(188f, -170f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidTyphoonWingShort));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidTyphoonWingLong));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidLumenInfinitum));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCycloneWing));
            }

            // Boss 2: Forgiven Whimsy (Rect preserved)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(-240f, -44f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidWhimsy, new Vector2(-240f, -50f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.Equal(new Vector2(-240f, -50f), sink.ArenaBounds.Center);
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidExegesisHit));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCatechism));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, 15630u));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, 15633u));
            }

            // Boss 3: Forgiven Obscenity (Rect preserved)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 3_000L, ref frameIdx,
                    new Vector2(-240f, 240f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidObscenity, new Vector2(-240f, 237f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.Equal(new Vector2(-240f, 237f), sink.ArenaBounds.Center);
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSolitaireRing));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPenanceDonut));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, 15655u));
            }

            // Trash: Forgiven Apathy (bounded Section 2 corridor)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 4_000L, ref frameIdx,
                    new Vector2(-127f, -185f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidApathy, new Vector2(-130f, -180f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-127f, -185f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(188f, -170f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-240f, -50f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidEarthShaker));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSanctifiedLight));
            }

            // Trash: Forgiven Prejudice (starts in Section 1, switches cleanly to Section 3, resets to Section 1)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 5_000L, ref frameIdx,
                    new Vector2(327f, 33f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidPrejudice, new Vector2(327f, 30f)) },
                    Array.Empty<CombatEvent>(), out var prejModule);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(327f, 33f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(188f, -170f)));
                Assert.True(sink.PriorityTargets.Length >= 1);
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSanctifiedGale));

                StepBoss(script, tracker, sink, 6_000L, ref frameIdx,
                    new Vector2(-240f, 100f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidPrejudice, new Vector2(-240f, 95f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-240f, 100f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-240f, 237f)));

                prejModule.ResetRun();
                Assert.Equal(new Vector2(290.5f, -24f), prejModule.CurrentBounds.CenterXZ);
            }

            // Mini-boss: Forgiven Revelry (Rect preserved)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 7_000L, ref frameIdx,
                    new Vector2(-240f, 182f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidRevelry, new Vector2(-240f, 176.3f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.Equal(new Vector2(-240f, 176.3f), sink.ArenaBounds.Center);
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidGloriousRight));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRayShot));
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_UsesVerifiedLuminaDurationsAndSourceActorOrigins()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Boss 1: 15616u (5.0s), 17153u (7.0s), 16818u (3.7s SourceActor), 15619u (5.0s SourceActor)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(185f, -172f);
                var nowSec = StepBoss(script, tracker, sink, 10_000L, ref frameIdx,
                    new Vector2(188f, -162f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidCruelty, bossPos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidTyphoonWingShort, 10_000L, 0, seq++),
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidTyphoonWingLong, 10_000L, 0, seq++),
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidLumenInfinitum, 10_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(199f, 0f, -150f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidCycloneWing, 10_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(199f, 0f, -150f)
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
                        case AidTyphoonWingShort:
                            Assert.Equal(5.0f, dur, 2);
                            matched++;
                            break;
                        case AidTyphoonWingLong:
                            Assert.Equal(7.0f, dur, 2);
                            matched++;
                            break;
                        case AidLumenInfinitum:
                            Assert.Equal(new Vector2(199f, -150f), h.Origin);
                            Assert.Equal(3.7f, dur, 2);
                            matched++;
                            break;
                        case AidCycloneWing:
                            Assert.Equal(bossPos, h.Origin);
                            Assert.Equal(5.0f, dur, 2);
                            matched++;
                            break;
                    }
                }
                Assert.Equal(4, matched);

                b1Module.ResetRun();
                StepBoss(script, tracker, sink, 11_000L, ref frameIdx,
                    new Vector2(188f, -162f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidCruelty, bossPos) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(0, sink.Hazards.Length);
            }

            // Trash & Mini-boss: 16245u (5.0s SourceActor), 16248u (4.5s SourceActor), 16251u (4.0s SourceActor)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(-130f, -180f);
                var nowSec = StepBoss(script, tracker, sink, 20_000L, ref frameIdx,
                    new Vector2(-127f, -185f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidApathy, pos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidEarthShaker, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(-110f, 0f, -160f)
                        }
                    ],
                    out var apathyModule);
                Assert.Equal(1, sink.Hazards.Length);
                Assert.Equal(new Vector2(-110f, -160f), sink.Hazards[0].Origin);
                Assert.Equal(5.0f, sink.Hazards[0].EndSec - nowSec, 2);
                apathyModule.ResetRun();
            }

            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(-240f, 176.3f);
                var nowSec = StepBoss(script, tracker, sink, 30_000L, ref frameIdx,
                    new Vector2(-240f, 182f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidRevelry, pos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGloriousRight, 30_000L, 0, seq++),
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidRayShot, 30_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(-225f, 0f, 190f)
                        }
                    ],
                    out var revModule);
                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var dur = sink.Hazards[i].EndSec - nowSec;
                    if (sink.HazardMeta[i].ActionId == AidGloriousRight)
                    {
                        Assert.Equal(4.5f, dur, 2);
                        matched++;
                    }
                    else if (sink.HazardMeta[i].ActionId == AidRayShot)
                    {
                        Assert.Equal(new Vector2(-225f, 190f), sink.Hazards[i].Origin);
                        Assert.Equal(4.0f, dur, 2);
                        matched++;
                    }
                }
                Assert.Equal(2, matched);
                revModule.ResetRun();
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2ExegesisCross_AndResetRun_PreserveRichMechanics()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            StepBoss(script, tracker, sink, 40_000L, ref frameIdx,
                new Vector2(-240f, -44f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidWhimsy, new Vector2(-240f, -50f)) },
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidExegesisCross, 40_000L, 0, 1UL)],
                out var b2Module);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cross, sink.Hazards[0].Kind);
            Assert.Equal(AidExegesisHit, sink.HazardMeta[0].ActionId);

            b2Module.ResetRun();
            StepBoss(script, tracker, sink, 41_000L, ref frameIdx,
                new Vector2(-240f, -44f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidWhimsy, new Vector2(-240f, -50f)) },
                Array.Empty<CombatEvent>(), out _);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
