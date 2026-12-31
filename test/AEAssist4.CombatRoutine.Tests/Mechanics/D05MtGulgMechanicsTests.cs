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

    [Fact]
    public void Issue410_Boss3GoldChaser_RectFacesNorthCoversLiveHitAndSolvesSafeEastLanes()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var livePlayerPos = new Vector2(-241.230f, 228.593f);
            var boss = MakeNpc(BossEntityId, OidObscenity, new Vector2(-240f, 263f), facingRad: -MathF.PI);

            static EntitySnapshot MakeRing(ulong id, float x, float z) => new(
                ObjectId: id,
                DataId: 0x1EAB62u,
                Category: CombatEntityCategory.Friendly,
                PositionYalms: new Vector3(x, 210f, z),
                HitboxRadiusYalms: 0.5f,
                FacingRadians: -MathF.PI,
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
                ObjectKind = EntityObjectKind.EventObj
            };

            // 1. 复现 0032.jsonl：15652 (制戒) 于 128.53s 结算。
            StepBoss(script, tracker, sink, 128_530L, ref frameIdx,
                livePlayerPos,
                [boss],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 15652u, 128_530L, 0, seq++)],
                out var b3Module);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 15652u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 15653u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 15655u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 17066u));

            // 2. 6 个金色指环分三批刷出（故意颠倒第二对的到达顺序以验证按起飞侧投影排序）。
            var ring1 = MakeRing(0x4000_9001UL, -252.5f, 253.0f);
            var ring2 = MakeRing(0x4000_9002UL, -247.5f, 251.5f);
            var ring3 = MakeRing(0x4000_9003UL, -242.5f, 250.0f);
            var ring4 = MakeRing(0x4000_9004UL, -237.5f, 248.5f);
            var ring5 = MakeRing(0x4000_9005UL, -232.5f, 247.0f);
            var ring6 = MakeRing(0x4000_9006UL, -227.5f, 241.0f);

            StepBoss(script, tracker, sink, 130_460L, ref frameIdx, livePlayerPos, [boss, ring1, ring2], Array.Empty<CombatEvent>(), out _);
            StepBoss(script, tracker, sink, 130_990L, ref frameIdx, livePlayerPos, [boss, ring1, ring2, ring4, ring3], Array.Empty<CombatEvent>(), out _);
            var solveNowSec = StepBoss(script, tracker, sink, 132_570L, ref frameIdx, livePlayerPos, [boss, ring1, ring2, ring4, ring3, ring5, ring6], Array.Empty<CombatEvent>(), out _);

            Assert.Equal(4, sink.Hazards.Length);

            var coversLivePlayer = false;
            var coversOrbBackOrigin = false;
            var hazards = new HazardPrimitive[sink.Hazards.Length];
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                hazards[i] = h;
                Assert.Equal(HazardKind.Rect, h.Kind);
                Assert.Equal(15655u, sink.HazardMeta[i].ActionId);
                Assert.True(MathF.Abs(MathF.Abs(h.FacingRadians) - MathF.PI) < 0.05f,
                    $"Expected north-facing rect (~+/-PI), got {h.FacingRadians}.");
                if (h.SignedDistance(livePlayerPos) < 0f)
                    coversLivePlayer = true;
                if (MathF.Abs(h.Origin.X - (-242.5f)) < 0.1f && h.SignedDistance(new Vector2(-242.5f, 253.629f)) <= 0f)
                    coversOrbBackOrigin = true;
            }

            Assert.True(coversLivePlayer, "GoldChaser lane 3 (-242.5) must cover live hit point (-241.23, 228.593).");
            Assert.True(coversOrbBackOrigin, "GoldChaser rect must include back-length coverage up to orb cast Z=253.629.");

            // 3. 求解器必须把处于第 3 道内的玩家引导到东侧安全车道（第 5/6 道 X > -235）。
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(sink.ArenaBounds);
            var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };
            var plan = solver.Solve(ws, in domain, hazards, GoalSpec.None(), SolverPlayerState.Standing(livePlayerPos, 6.0f), solveNowSec, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
            Assert.True(plan.NeedsMove);
            Assert.True(plan.TargetPoint.X > -235.0f, $"Expected safe target east of lane 4 (X > -235), got {plan.TargetPoint}.");

            // 4. 预测时刻刚过但 15655 结算稍晚到达时，危险区必须保持存活不提前消失。
            var lateNowSec = StepBoss(script, tracker, sink, 136_000L, ref frameIdx, livePlayerPos, [boss, ring1, ring2, ring4, ring3, ring5, ring6], Array.Empty<CombatEvent>(), out _);
            Assert.Equal(4, sink.Hazards.Length);
            Assert.True(sink.Hazards[0].EndSec > lateNowSec, "Active lane 1 must stay alive until 15655 ActionEffect arrives.");

            // 5. 前三道按实际光球坐标依次结算后，剩余第 4/5/6 道按顺序保留且第 3 道不再覆盖玩家。
            var orb1 = MakeNpc(0x4000_9101UL, 0x27D0u, new Vector2(-252.522f, 256.440f), facingRad: MathF.PI);
            var orb2 = MakeNpc(0x4000_9102UL, 0x27D0u, new Vector2(-247.517f, 255.070f), facingRad: MathF.PI);
            var orb3 = MakeNpc(0x4000_9103UL, 0x27D0u, new Vector2(-242.512f, 253.629f), facingRad: MathF.PI);
            StepBoss(script, tracker, sink, 136_770L, ref frameIdx, livePlayerPos,
                [boss, ring4, ring5, ring6, orb1, orb2, orb3],
                [
                    new CombatEvent(CombatEventKind.ActionEffect, orb1.ObjectId, 15655u, 135_705L, 0, seq++),
                    new CombatEvent(CombatEventKind.ActionEffect, orb2.ObjectId, 15655u, 136_273L, 0, seq++),
                    new CombatEvent(CombatEventKind.ActionEffect, orb3.ObjectId, 15655u, 136_764L, 0, seq++),
                ],
                out _);

            var remainingRects = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 15655u)
                {
                    remainingRects++;
                    Assert.True(sink.Hazards[i].SignedDistance(livePlayerPos) > 0f,
                        "Cleared lanes 1-3 must no longer cover livePlayerPos.");
                }
            }
            Assert.Equal(3, remainingRects);

            b3Module.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Issue428_Boss3GoldChaser_Lane6CoversSouthApproach_MovingOrbCapsulePredicts15654_AndResolvedOrbsClear()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var boss = MakeNpc(BossEntityId, OidObscenity, new Vector2(-240f, 263f), facingRad: -MathF.PI);

            static EntitySnapshot MakeRing(ulong id, float x, float z) => new(
                ObjectId: id,
                DataId: 0x1EAB62u,
                Category: CombatEntityCategory.Friendly,
                PositionYalms: new Vector3(x, 210f, z),
                HitboxRadiusYalms: 0.5f,
                FacingRadians: -MathF.PI,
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
                ObjectKind = EntityObjectKind.EventObj
            };

            static EntitySnapshot MakeOrb(ulong id, float x, float z, float facingRad = MathF.PI, byte eventState = 0) => new(
                ObjectId: id,
                DataId: 0x27D0u,
                Category: CombatEntityCategory.Hostile,
                PositionYalms: new Vector3(x, 210f, z),
                HitboxRadiusYalms: 1f,
                FacingRadians: facingRad,
                IsMoving: true,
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
                ObjectKind = EntityObjectKind.BattleNpc,
                EventState = eventState
            };

            // 1. Live coordinates from 20261231_113253_T822_DRK_0097.jsonl (east -> west order).
            var ring1 = MakeRing(0x4000_9001UL, -227.5f, 253.0f);
            var ring2 = MakeRing(0x4000_9002UL, -232.5f, 251.5f);
            var ring3 = MakeRing(0x4000_9003UL, -237.5f, 250.0f);
            var ring4 = MakeRing(0x4000_9004UL, -242.5f, 248.5f);
            var ring5 = MakeRing(0x4000_9005UL, -247.5f, 247.0f);
            var ring6 = MakeRing(0x4000_9006UL, -252.5f, 241.0f);

            var orb1 = MakeOrb(0x4000_9101UL, -227.527f, 256.405f);
            var orb2 = MakeOrb(0x4000_9102UL, -232.502f, 255.229f);
            var orb3 = MakeOrb(0x4000_9103UL, -237.507f, 253.805f);
            var orb4 = MakeOrb(0x4000_9104UL, -242.512f, 252.284f);
            var orb5 = MakeOrb(0x4000_9105UL, -247.517f, 250.888f);
            var orb6 = MakeOrb(0x4000_9106UL, -252.522f, 249.721f);

            StepBoss(script, tracker, sink, 128_623L, ref frameIdx,
                new Vector2(-241.24f, 245.16f),
                [boss],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 15652u, 128_623L, 0, seq++)],
                out var b3Module);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 15654u));

            // 2. All 6 rings spawned: first 4 lanes in Hazards, lanes 5/6 in FutureHazards.
            StepBoss(script, tracker, sink, 130_220L, ref frameIdx, new Vector2(-241.24f, 245.16f), [boss, ring1, ring2], Array.Empty<CombatEvent>(), out _);
            StepBoss(script, tracker, sink, 131_230L, ref frameIdx, new Vector2(-241.24f, 245.16f), [boss, ring1, ring2, ring3, ring4], Array.Empty<CombatEvent>(), out _);
            StepBoss(script, tracker, sink, 132_230L, ref frameIdx, new Vector2(-246.29f, 245.16f), [boss, ring1, ring2, ring3, ring4, ring5, ring6], Array.Empty<CombatEvent>(), out _);

            Assert.Equal(4, sink.Hazards.Length);
            Assert.Equal(2, sink.FutureHazards.Length);

            // 3. After lanes 1 and 2 resolve (t=136.33s), lane 6 rect must cover south hit/bait points.
            var playerAt136 = new Vector2(-248.93f, 245.16f);
            var liveHitPoint = new Vector2(-251.257f, 246.408f);
            var baitPoint = new Vector2(-251.65f, 246.65f);
            var now136 = StepBoss(script, tracker, sink, 136_330L, ref frameIdx,
                playerAt136,
                [boss, ring3, ring4, ring5, ring6],
                [
                    new CombatEvent(CombatEventKind.ActionEffect, orb1.ObjectId, 15655u, 135_787L, 0, seq++),
                    new CombatEvent(CombatEventKind.ActionEffect, orb2.ObjectId, 15655u, 136_325L, 0, seq++)
                ],
                out _);

            var lane6Found = false;
            var hazards136 = sink.Hazards.ToArray();
            for (var i = 0; i < hazards136.Length; i++)
            {
                ref readonly var h = ref hazards136[i];
                if (h.Kind == HazardKind.Rect && MathF.Abs(h.Origin.X - (-252.5f)) < 0.1f)
                {
                    Assert.True(h.SignedDistance(liveHitPoint) < 0f,
                        "Lane 6 rect must cover live 15654 hit point (-251.257, 246.408).");
                    Assert.True(h.SignedDistance(baitPoint) < 0f,
                        "Lane 6 rect must cover fake south bait point (-251.65, 246.65).");
                    lane6Found = true;
                }
            }
            Assert.True(lane6Found, "Lane 6 rect must be active once lanes 1-2 resolve.");

            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(sink.ArenaBounds);
            var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };
            var plan136 = solver.Solve(ws, in domain, hazards136, GoalSpec.None(), SolverPlayerState.Standing(playerAt136, 6.0f), now136, in cfg);
            Assert.False(plan136.NeedsMove && plan136.TargetPoint.X < -250.0f && plan136.TargetPoint.Y > 245.5f,
                $"Solver must not lure player into lane 6 south trap, got {plan136.TargetPoint}.");

            // 4. After lanes 3/4/5 resolve (t=137.79s), dead orb 5 emits nothing, moving orb 6 emits forward Capsule covering liveHitPoint.
            var orb5Dead = MakeOrb(orb5.ObjectId, -247.517f, 250.04f);
            var playerInLane6 = new Vector2(-251.5f, 241.0f);
            var now137 = StepBoss(script, tracker, sink, 137_790L, ref frameIdx,
                playerInLane6,
                [boss, ring6, orb5Dead, orb6],
                [
                    new CombatEvent(CombatEventKind.ActionEffect, orb3.ObjectId, 15655u, 136_811L, 0, seq++),
                    new CombatEvent(CombatEventKind.ActionEffect, orb4.ObjectId, 15655u, 137_336L, 0, seq++),
                    new CombatEvent(CombatEventKind.ActionEffect, orb5.ObjectId, 15655u, 137_787L, 0, seq++)
                ],
                out _);

            var foundOrb6Capsule = false;
            var hazards137 = sink.Hazards.ToArray();
            for (var i = 0; i < hazards137.Length; i++)
            {
                ref readonly var h = ref hazards137[i];
                Assert.False(MathF.Abs(h.Origin.X - (-247.517f)) < 0.2f && h.Kind == HazardKind.Circle,
                    "Resolved orb 5 must not linger as a blocking voidzone.");
                if (h.Kind == HazardKind.Capsule && sink.HazardMeta[i].ActionId == 15654u)
                {
                    Assert.True(h.SignedDistance(liveHitPoint) < 0f,
                        "Moving orb 6 capsule must predictively cover live hit point (-251.257, 246.408).");
                    foundOrb6Capsule = true;
                }
            }
            Assert.True(foundOrb6Capsule, "Moving orb 6 must emit a forward Capsule hazard for 15654.");

            var plan137 = solver.Solve(ws, in domain, hazards137, GoalSpec.None(), SolverPlayerState.Standing(playerInLane6, 6.0f), now137, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, plan137.Tier);
            Assert.True(plan137.NeedsMove && plan137.TargetPoint.X > -249.5f,
                $"Expected solver to exit lane 6 eastward into cleared lane 5 (X > -249.5), got {plan137.TargetPoint}.");

            // 5. After lane 6 resolves, both its rect and orb hazards clear completely.
            StepBoss(script, tracker, sink, 139_851L, ref frameIdx,
                plan137.TargetPoint,
                [boss, orb6],
                [new CombatEvent(CombatEventKind.ActionEffect, orb6.ObjectId, 15655u, 139_851L, 0, seq++)],
                out _);
            Assert.Equal(0, sink.Hazards.Length);

            b3Module.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
