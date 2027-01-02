using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d04ktisis_hyperboreia</c> (Ktisis Hyperboreia, Territory 974, CFC 787):
/// verifies all 3 boss arenas via SyncActiveBoss, three-bucket ownership, explicit CN Lumina
/// SimpleAoeComponent durations and origins for all 8 updated calls (incl. 10.0s 27837u and 25745u),
/// StackWithCast 25742u (4.0s), and ResetRun cleanup.
/// </summary>
public sealed class D04KtisisHyperboreiaMechanicsTests
{
    private const uint TerritoryKtisis = 974u;
    private const uint OidLyssa = 0x3323u;
    private const uint OidLadonLord = 0x3425u;
    private const uint OidHermes = 0x348Au;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d04kh_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d04ktisis_hyperboreia", "scripts", "D04ktisisHyperboreiaEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d04ktisis_hyperboreia script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryKtisis, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 87,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 70_000u,
                MaxHp: 70_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 87, 70_000u, 70_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.WhiteMage, 87, 50_000u, 50_000u, 10_000u, 10_000u, false)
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
    public void AllThreeBosses_BoundedArenas_AndOwnershipBuckets_AreComplete()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);
            ulong frameIdx = 1UL;

            // Boss 1: Lyssa
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(-144f, 52f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidLyssa, new Vector2(-144f, 49f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-144f, 49f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-110f, 49f)));
                uint[] b1Actions = [25179u, 25180u, 25181u, 25182u, 25177u, 25375u];
                for (var i = 0; i < b1Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b1Actions[i]), $"Missing Lyssa action {b1Actions[i]}");
            }

            // Boss 2: Ladon Lord
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(0f, 52f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidLadonLord, new Vector2(0f, 48f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, 48f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(30f, 48f)));
                uint[] b2Actions = [25742u, 25745u, 25741u, 25743u];
                for (var i = 0; i < b2Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b2Actions[i]), $"Missing LadonLord action {b2Actions[i]}");
            }

            // Boss 3: Hermes
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 3_000L, ref frameIdx,
                    new Vector2(0f, -46f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidHermes, new Vector2(0f, -50f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, -50f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(30f, -50f)));
                uint[] b3Actions = [25891u, 25906u, 25905u, 27837u, 27836u, 25889u, 25898u, 25897u, 25901u, 25886u, 25907u];
                for (var i = 0; i < b3Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b3Actions[i]), $"Missing Hermes action {b3Actions[i]}");
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 218u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 139u));
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AllEightSimpleAoes_VerifyLuminaDurationsAndOrigins_AndResetRun()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            ulong frameIdx = 1UL;
            ushort seq = 1;
            var decoyCastLoc = new Vector2(80f, 80f);

            // Boss 1 Lyssa: 25179u (3.0f SA)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(-144f, 49f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidLyssa, pos) };
                var t0 = StepBoss(script, tracker, sink, 10_000L, ref frameIdx, pos, entities,
                    [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25179u, 10_000L, seq++, 1UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }],
                    out var mod);
                Assert.Equal(1, sink.Hazards.Length);
                Assert.Equal(25179u, sink.Hazards[0].ActionId);
                Assert.Equal(pos, sink.Hazards[0].Origin);
                Assert.Equal(3.0f, sink.Hazards[0].EndSec - t0, 2);
                mod.ResetRun();
            }

            // Boss 2 Ladon Lord: 25745u (10.0f SA)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(0f, 48f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidLadonLord, pos) };
                var t0 = StepBoss(script, tracker, sink, 20_000L, ref frameIdx, pos, entities,
                    [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25745u, 20_000L, seq++, 2UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }],
                    out var mod);
                Assert.Equal(1, sink.Hazards.Length);
                Assert.Equal(25745u, sink.Hazards[0].ActionId);
                Assert.Equal(HazardKind.Cross, sink.Hazards[0].Kind);
                Assert.Equal(decoyCastLoc, sink.Hazards[0].Origin);
                Assert.Equal(10.0f, sink.Hazards[0].EndSec - t0, 2);
                mod.ResetRun();
            }

            // Boss 3 Hermes: 6 SimpleAoeComponent (3 SA: 25891/27837/25889, 3 CL: 25906/25898/25901) + ResetRun cleanup
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(0f, -50f);
                var castLoc = new Vector2(6f, -44f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidHermes, pos) };
                var t0 = StepBoss(script, tracker, sink, 30_000L, ref frameIdx, pos, entities,
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25891u, 30_000L, seq++, 3UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25906u, 30_000L, seq++, 4UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 27837u, 30_000L, seq++, 5UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25889u, 30_000L, seq++, 6UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25898u, 30_000L, seq++, 7UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25901u, 30_000L, seq++, 8UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) }
                    ], out var mod);
                Assert.Equal(6, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var aid = sink.Hazards[i].ActionId;
                    var expectedOrigin = aid is 25906u or 25898u or 25901u
                        ? castLoc
                        : (aid is 27837u or 25889u ? decoyCastLoc : pos);
                    var expectedDur = aid switch
                    {
                        25891u => 5.0f,
                        25906u or 25901u => 2.5f,
                        27837u => 10.0f,
                        25889u => 4.0f,
                        _ => 3.5f
                    };
                    Assert.Equal(expectedOrigin, sink.Hazards[i].Origin);
                    Assert.Equal(expectedDur, sink.Hazards[i].EndSec - t0, 2);
                }

                mod.ResetRun();
                StepBoss(script, tracker, sink, 31_000L, ref frameIdx, pos, entities, Array.Empty<CombatEvent>(), out _);
                Assert.True(sink.Hazards.Length == 0, $"Expected 0 hazards after ResetRun, got {sink.Hazards.Length}");
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Issue427_Boss3Hermes_SurvivingMeteorStaysBlockerAfterFirstWaveCracksIt_AndSolvesSecondWaveNorthShadow()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            static EntitySnapshot MakeMeteor(ulong id, float x, float z, byte animState2) => new(
                ObjectId: id,
                DataId: 0x348Cu,
                Category: CombatEntityCategory.Friendly,
                PositionYalms: new Vector3(x, 0f, z),
                HitboxRadiusYalms: 2.5f,
                FacingRadians: 0f,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsTargetable: false,
                IsHostile: false,
                IsDead: false,
                InCombat: false,
                CurrentHp: 65_360u,
                MaxHp: 65_360u,
                CurrentMp: 0u,
                MaxMp: 0u,
                CurrentTargetObjectId: null)
            {
                ObjectKind = EntityObjectKind.BattleNpc,
                AnimState2 = animState2
            };

            static EntitySnapshot MakeWindCaster(ulong id, float x, float z, float facingRad) => new(
                ObjectId: id,
                DataId: 0x348Bu,
                Category: CombatEntityCategory.Hostile,
                PositionYalms: new Vector3(x, 0f, z),
                HitboxRadiusYalms: 1f,
                FacingRadians: facingRad,
                IsMoving: false,
                IsCasting: true,
                CastActionId: 27836u,
                CastRemainingMs: 3700,
                IsTargetable: false,
                IsHostile: false,
                IsDead: false,
                InCombat: true,
                CurrentHp: 65_360u,
                MaxHp: 65_360u,
                CurrentMp: 0u,
                MaxMp: 0u,
                CurrentTargetObjectId: null)
            {
                ObjectKind = EntityObjectKind.BattleNpc,
                CastRotation = facingRad
            };

            // Live coordinates from 20261231_113212_T974_SMN_0030.jsonl Window 1.
            var boss = MakeNpc(BossEntityId, OidHermes, new Vector2(0f, -50f));
            var mCracked1 = MakeMeteor(0x4000_2001UL, -13f, -47f, animState2: 1);
            var mCracked2 = MakeMeteor(0x4000_2002UL, 3f, -37f, animState2: 1);
            var mCracked3 = MakeMeteor(0x4000_2003UL, -3f, -63f, animState2: 1);
            var mIntact = MakeMeteor(0x4000_2004UL, 13f, -53f, animState2: 0);

            var e1 = MakeWindCaster(0x4000_3001UL, 22f, -35f, -MathF.PI * 0.5f);
            var e2 = MakeWindCaster(0x4000_3002UL, 22f, -45f, -MathF.PI * 0.5f);
            var e3 = MakeWindCaster(0x4000_3003UL, 22f, -55f, -MathF.PI * 0.5f);
            var e4 = MakeWindCaster(0x4000_3004UL, 22f, -65f, -MathF.PI * 0.5f);

            var s1 = MakeWindCaster(0x4000_3011UL, -15f, -28f, -MathF.PI);
            var s2 = MakeWindCaster(0x4000_3012UL, -5f, -28f, -MathF.PI);
            var s3 = MakeWindCaster(0x4000_3013UL, 5f, -28f, -MathF.PI);
            var s4 = MakeWindCaster(0x4000_3014UL, 15f, -28f, -MathF.PI);

            // Both Hermetica waves overlap: east-to-west starts at 61.42s, south-to-north starts at 64.39s.
            StepBoss(script, tracker, sink, 61_418L, ref frameIdx,
                new Vector2(2.52f, -50.91f),
                [boss, mCracked1, mCracked2, mCracked3, mIntact, e1, e2, e3, e4],
                [
                    new CombatEvent(CombatEventKind.CastStarted, e1.ObjectId, 27836u, 61_418L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastStarted, e2.ObjectId, 27836u, 61_418L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastStarted, e3.ObjectId, 27836u, 61_418L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastStarted, e4.ObjectId, 27836u, 61_418L, 0, seq++)
                ],
                out var b3Module);

            StepBoss(script, tracker, sink, 64_417L, ref frameIdx,
                new Vector2(2.52f, -50.91f),
                [boss, mCracked1, mIntact, e1, e2, e3, e4, s1, s2, s3, s4],
                [
                    new CombatEvent(CombatEventKind.CastStarted, s1.ObjectId, 27836u, 64_417L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastStarted, s2.ObjectId, 27836u, 64_417L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastStarted, s3.ObjectId, 27836u, 64_417L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastStarted, s4.ObjectId, 27836u, 64_417L, 0, seq++)
                ],
                out _);

            Assert.Equal(2, sink.Hazards.Length);
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                Assert.Equal(HazardKind.LineOfSight, sink.Hazards[i].Kind);
                Assert.Equal(1, sink.Hazards[i].LoSBlockerCount);
                Assert.Equal(new Vector2(13f, -53f), sink.Hazards[i].LoSBlockers[0].CenterXZ);
            }

            // Wave 1 finishes and cracks the surviving meteor (AnimState2 -> 1); decoy (-13,-47) is still alive too.
            var mSurvivingCracked = MakeMeteor(0x4000_2004UL, 13f, -53f, animState2: 1);
            var playerAt659 = new Vector2(9.74f, -55.40f);
            var now659 = StepBoss(script, tracker, sink, 65_917L, ref frameIdx,
                playerAt659,
                [boss, mCracked1, mSurvivingCracked, s1, s2, s3, s4],
                [
                    new CombatEvent(CombatEventKind.CastFinished, e1.ObjectId, 27836u, 65_451L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastFinished, e2.ObjectId, 27836u, 65_451L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastFinished, e3.ObjectId, 27836u, 65_451L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastFinished, e4.ObjectId, 27836u, 65_451L, 0, seq++)
                ],
                out _);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.LineOfSight, sink.Hazards[0].Kind);
            Assert.Equal(1, sink.Hazards[0].LoSBlockerCount);
            Assert.Equal(new Vector2(13f, -53f), sink.Hazards[0].LoSBlockers[0].CenterXZ);

            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(0f, -50f), 20f));
            var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };
            var plan = solver.Solve(ws, in domain, sink.Hazards, GoalSpec.None(), SolverPlayerState.Standing(playerAt659, 6.0f), now659, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
            Assert.InRange(plan.TargetPoint.X, 10.5f, 15.5f);
            Assert.True(plan.TargetPoint.Y < -55.0f,
                $"Expected north shadow behind surviving meteor (+13,-53), got {plan.TargetPoint}.");

            b3Module.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Issue427_Boss3Hermes_TrueAeroFirstTracksAllFourTargetsWithoutOverwriting()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var boss = MakeNpc(BossEntityId, OidHermes, new Vector2(0f, -50f));
            var c1 = 0x4000_4001UL;
            var c2 = 0x4000_4002UL;
            var c3 = 0x4000_4003UL;
            var c4 = 0x4000_4004UL;
            var t3 = 0x1000_0003UL;
            var t4 = 0x1000_0004UL;
            var entities = new EntitySnapshot[]
            {
                boss,
                MakeNpc(t3, 0x9001u, new Vector2(-10f, -50f)),
                MakeNpc(t4, 0x9002u, new Vector2(0f, -60f))
            };

            StepBoss(script, tracker, sink, 80_185L, ref frameIdx,
                new Vector2(0f, -40f),
                entities,
                [
                    new CombatEvent(CombatEventKind.ActionEffect, c1, 25887u, 80_185L, 0, seq++, TargetObjectId: SelfPlayerId),
                    new CombatEvent(CombatEventKind.ActionEffect, c2, 25887u, 80_185L, 0, seq++, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.ActionEffect, c3, 25887u, 80_185L, 0, seq++, TargetObjectId: t3),
                    new CombatEvent(CombatEventKind.ActionEffect, c4, 25887u, 80_185L, 0, seq++, TargetObjectId: t4)
                ],
                out var b3Module);

            Assert.Equal(4, sink.Hazards.Length);
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                Assert.Equal(25900u, sink.Hazards[i].ActionId);
            }

            // Clearing one caster leaves the other three lines intact.
            StepBoss(script, tracker, sink, 85_981L, ref frameIdx,
                new Vector2(0f, -40f),
                entities,
                [new CombatEvent(CombatEventKind.ActionEffect, c1, 25900u, 85_981L, 0, seq++)],
                out _);
            Assert.Equal(3, sink.Hazards.Length);

            // Clearing the remaining three clears all hazards.
            StepBoss(script, tracker, sink, 86_000L, ref frameIdx,
                new Vector2(0f, -40f),
                entities,
                [
                    new CombatEvent(CombatEventKind.ActionEffect, c2, 25900u, 86_000L, 0, seq++),
                    new CombatEvent(CombatEventKind.ActionEffect, c3, 25900u, 86_000L, 0, seq++),
                    new CombatEvent(CombatEventKind.ActionEffect, c4, 25900u, 86_000L, 0, seq++)
                ],
                out _);
            Assert.Equal(0, sink.Hazards.Length);

            b3Module.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Issue438_Boss3Hermes_TrueAeroFirstRealCoords_ResolvesMultiAllyLinesAndMovesOutOfTankBeam()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Live coordinates from 20261231_151705_T974_NIN_0220.jsonl (80.537s - 84.0s).
            var playerPos = new Vector2(-2.788f, -50.356f);
            var tankPos = new Vector2(-0.107f, -55.283f);
            var healerPos = new Vector2(0.839f, -43.87f);
            var dpsPos = new Vector2(8.225f, -50.401f);

            const ulong tankId = 0x1000_0002UL;
            const ulong healerId = 0x1000_0003UL;
            const ulong dpsId = 0x1000_0004UL;
            const ulong c1 = 0x4000_5001UL;
            const ulong c2 = 0x4000_5002UL;
            const ulong c3 = 0x4000_5003UL;
            const ulong c4 = 0x4000_5004UL;

            static EntitySnapshot MakePartyEntity(ulong id, uint dataId, Vector2 posXZ, JobRole role) => new(
                ObjectId: id,
                DataId: dataId,
                Category: CombatEntityCategory.Friendly,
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
                CurrentHp: 40_000u,
                MaxHp: 40_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                CurrentTargetObjectId: BossEntityId)
            {
                ObjectKind = EntityObjectKind.Player,
                Role = role
            };

            CombatFrame BuildPartyFrame(long nowMs, CombatEvent[] events)
            {
                var entities = new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidHermes, new Vector2(0f, -50f)),
                    MakePartyEntity(SelfPlayerId, 0u, playerPos, JobRole.MeleeDps),
                    MakePartyEntity(tankId, 0u, tankPos, JobRole.Tank),
                    MakePartyEntity(healerId, 0u, healerPos, JobRole.Healer),
                    MakePartyEntity(dpsId, 0u, dpsPos, JobRole.RangedDps)
                };
                return new CombatFrame
                {
                    Header = new CombatFrameHeader(nowMs, TerritoryKtisis, frameIdx++),
                    Player = new PlayerSnapshot(
                        ObjectId: SelfPlayerId,
                        JobId: JobId.Ninja,
                        Level: 87,
                        PositionYalms: new Vector3(playerPos.X, 0f, playerPos.Y),
                        FacingRadians: 0f,
                        CurrentHp: 40_000u,
                        MaxHp: 40_000u,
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
                        Role = JobRole.MeleeDps
                    },
                    Entities = entities,
                    Party = new PartyMemberSnapshot[]
                    {
                        new(0, SelfPlayerId, JobId.Ninja, 87, 40_000u, 40_000u, 10_000u, 10_000u, false)
                        {
                            Role = JobRole.MeleeDps,
                            PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y)
                        },
                        new(1, tankId, JobId.DarkKnight, 87, 61_901u, 61_901u, 10_000u, 10_000u, false)
                        {
                            Role = JobRole.Tank,
                            PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
                        },
                        new(2, healerId, JobId.Sage, 87, 38_853u, 38_853u, 10_000u, 10_000u, false)
                        {
                            Role = JobRole.Healer,
                            PositionYalms = new Vector3(healerPos.X, 0f, healerPos.Y)
                        },
                        new(3, dpsId, JobId.Machinist, 87, 39_000u, 39_000u, 10_000u, 10_000u, false)
                        {
                            Role = JobRole.RangedDps,
                            PositionYalms = new Vector3(dpsPos.X, 0f, dpsPos.Y)
                        }
                    },
                    Statuses = Array.Empty<StatusSnapshot>(),
                    Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
                };
            }

            var frame0 = BuildPartyFrame(80_537L,
            [
                new CombatEvent(CombatEventKind.ActionEffect, c1, 25887u, 80_537L, 0, seq++, TargetObjectId: SelfPlayerId),
                new CombatEvent(CombatEventKind.ActionEffect, c2, 25887u, 80_537L, 0, seq++, TargetObjectId: tankId),
                new CombatEvent(CombatEventKind.ActionEffect, c3, 25887u, 80_537L, 0, seq++, TargetObjectId: healerId),
                new CombatEvent(CombatEventKind.ActionEffect, c4, 25887u, 80_537L, 0, seq++, TargetObjectId: dpsId)
            ]);
            var b3Module = script.SyncActiveBoss(in frame0);
            Assert.NotNull(b3Module);
            var world0 = tracker.ProcessFrame(in frame0, activeModule: b3Module);
            sink.BeginFrame(world0.NowSec);
            b3Module!.Update(in world0);
            b3Module.Emit(in world0, sink);

            Assert.Equal(4, sink.Hazards.Length);
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                Assert.Equal(25900u, sink.Hazards[i].ActionId);
                Assert.Equal(0.35f, sink.Hazards[i].EndSec - sink.Hazards[i].StartSec, 2);
                Assert.True(sink.Hazards[i].StartSec > world0.NowSec + 5.0f,
                    $"Expected delayed snapshot StartSec for 25900u, got StartSec={sink.Hazards[i].StartSec}, NowSec={world0.NowSec}.");
            }
            Assert.NotNull(sink.NextPersonalDamageInSec);
            Assert.InRange(sink.NextPersonalDamageInSec!.Value, 5.5f, 6.2f);

            // At 84.0s (inside MultiAllyImmediateLeadSec = 5.0s), resolve cooperative hazards and solve.
            var frame1 = BuildPartyFrame(84_000L, Array.Empty<CombatEvent>());
            var world1 = tracker.ProcessFrame(in frame1, activeModule: b3Module);
            sink.BeginFrame(world1.NowSec);
            b3Module.Update(in world1);
            b3Module.Emit(in world1, sink);

            var kinTracker = new AllyKinematicsTracker();
            AllySnapshot[] allies =
            [
                new AllySnapshot { EntityId = SelfPlayerId, Position = playerPos, Role = JobRole.MeleeDps },
                new AllySnapshot { EntityId = tankId, Position = tankPos, Role = JobRole.Tank },
                new AllySnapshot { EntityId = healerId, Position = healerPos, Role = JobRole.Healer },
                new AllySnapshot { EntityId = dpsId, Position = dpsPos, Role = JobRole.RangedDps }
            ];
            kinTracker.Update(allies, new Vector2(0f, -50f), world1.NowSec);
            var coopResolver = new CooperativeHazardResolver();
            var resolved = new HazardPrimitive[16];
            var visuals = new CooperativeHazardVisual[16];
            var coopOut = coopResolver.Resolve(
                sink.Hazards,
                kinTracker,
                SrdResolverOptions.Default,
                playerPos,
                6.0f,
                world1.NowSec,
                0.25f,
                resolved,
                visuals,
                selfEntityId: SelfPlayerId);
            Assert.Equal(6, coopOut.ResolvedHazardCount);

            var activeResolved = resolved.AsSpan(0, coopOut.ResolvedHazardCount);
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(0f, -50f), 20f));
            var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };
            var plan = solver.Solve(ws, in domain, activeResolved, GoalSpec.None(), SolverPlayerState.Standing(playerPos, 6.0f), world1.NowSec, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
            Assert.True(plan.NeedsMove);
            for (var i = 0; i < activeResolved.Length; i++)
            {
                var sdf = activeResolved[i].SignedDistance(plan.TargetPoint);
                Assert.True(sdf >= 0.25f - 1e-2f,
                    $"Expected TargetPoint {plan.TargetPoint} outside resolved hazard {i} with margin, got sdf={sdf}.");
            }

            b3Module.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(7.9f, -36.6f)]
    [InlineData(10.3f, -37.0f)]
    public void Issue456_Boss3Hermes_TrueAeroFirstRangedPlayer_AvoidsSweepingVenatWithSelfBeam(float playerX, float playerZ)
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Live coordinates from 20261231_231738_T974_DNC_0037.jsonl (84.88s & 242.86s).
            var bossPos = new Vector2(0f, -50f);
            var playerPos = new Vector2(playerX, playerZ);
            var emetPos = new Vector2(0f, -56f);
            var hythloPos = new Vector2(6f, -50f);
            var venatPos = new Vector2(1f, -44f);

            const ulong emetId = 0x1000_0002UL;
            const ulong hythloId = 0x1000_0003UL;
            const ulong venatId = 0x1000_0004UL;
            const ulong c1 = 0x4000_6001UL;
            const ulong c2 = 0x4000_6002UL;
            const ulong c3 = 0x4000_6003UL;
            const ulong c4 = 0x4000_6004UL;

            static EntitySnapshot MakePartyEntity(ulong id, Vector2 posXZ, JobRole role) => new(
                ObjectId: id,
                DataId: 0u,
                Category: CombatEntityCategory.Friendly,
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
                CurrentHp: 40_000u,
                MaxHp: 40_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                CurrentTargetObjectId: BossEntityId)
            {
                ObjectKind = EntityObjectKind.Player,
                Role = role
            };

            CombatFrame BuildFrame(long nowMs, CombatEvent[] events)
            {
                var entities = new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidHermes, bossPos),
                    MakePartyEntity(SelfPlayerId, playerPos, JobRole.RangedDps),
                    MakePartyEntity(emetId, emetPos, JobRole.Tank),
                    MakePartyEntity(hythloId, hythloPos, JobRole.RangedDps),
                    MakePartyEntity(venatId, venatPos, JobRole.Healer)
                };
                return new CombatFrame
                {
                    Header = new CombatFrameHeader(nowMs, TerritoryKtisis, frameIdx++),
                    Player = new PlayerSnapshot(
                        ObjectId: SelfPlayerId,
                        JobId: JobId.Dancer,
                        Level: 87,
                        PositionYalms: new Vector3(playerPos.X, 0f, playerPos.Y),
                        FacingRadians: 0f,
                        CurrentHp: 40_000u,
                        MaxHp: 40_000u,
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
                        Role = JobRole.RangedDps
                    },
                    Entities = entities,
                    Party = new PartyMemberSnapshot[]
                    {
                        new(0, SelfPlayerId, JobId.Dancer, 87, 40_000u, 40_000u, 10_000u, 10_000u, false)
                        {
                            Role = JobRole.RangedDps,
                            PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y)
                        },
                        new(1, emetId, JobId.DarkKnight, 87, 60_000u, 60_000u, 10_000u, 10_000u, false)
                        {
                            Role = JobRole.Tank,
                            PositionYalms = new Vector3(emetPos.X, 0f, emetPos.Y)
                        },
                        new(2, hythloId, JobId.Bard, 87, 40_000u, 40_000u, 10_000u, 10_000u, false)
                        {
                            Role = JobRole.RangedDps,
                            PositionYalms = new Vector3(hythloPos.X, 0f, hythloPos.Y)
                        },
                        new(3, venatId, JobId.WhiteMage, 87, 40_000u, 40_000u, 10_000u, 10_000u, false)
                        {
                            Role = JobRole.Healer,
                            PositionYalms = new Vector3(venatPos.X, 0f, venatPos.Y)
                        }
                    },
                    Statuses = Array.Empty<StatusSnapshot>(),
                    Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
                };
            }

            var frame0 = BuildFrame(79_890L,
            [
                new CombatEvent(CombatEventKind.ActionEffect, c1, 25887u, 79_890L, 0, seq++, TargetObjectId: SelfPlayerId),
                new CombatEvent(CombatEventKind.ActionEffect, c2, 25887u, 79_890L, 0, seq++, TargetObjectId: emetId),
                new CombatEvent(CombatEventKind.ActionEffect, c3, 25887u, 79_890L, 0, seq++, TargetObjectId: hythloId),
                new CombatEvent(CombatEventKind.ActionEffect, c4, 25887u, 79_890L, 0, seq++, TargetObjectId: venatId)
            ]);
            var b3Module = script.SyncActiveBoss(in frame0);
            Assert.NotNull(b3Module);
            var world0 = tracker.ProcessFrame(in frame0, activeModule: b3Module);
            sink.BeginFrame(world0.NowSec);
            b3Module!.Update(in world0);
            b3Module.Emit(in world0, sink);

            // At 83.5s (inside MultiAllyImmediateLeadSec = 5.0s), self beam must project protection cones for all 3 NPCs.
            var frame1 = BuildFrame(83_500L, Array.Empty<CombatEvent>());
            var world1 = tracker.ProcessFrame(in frame1, activeModule: b3Module);
            sink.BeginFrame(world1.NowSec);
            b3Module.Update(in world1);
            b3Module.Emit(in world1, sink);

            var kinTracker = new AllyKinematicsTracker();
            kinTracker.Update(
            [
                new AllySnapshot { EntityId = SelfPlayerId, Position = playerPos, Role = JobRole.RangedDps },
                new AllySnapshot { EntityId = emetId, Position = emetPos, Role = JobRole.Tank },
                new AllySnapshot { EntityId = hythloId, Position = hythloPos, Role = JobRole.RangedDps },
                new AllySnapshot { EntityId = venatId, Position = venatPos, Role = JobRole.Healer }
            ], bossPos, world1.NowSec);

            var coopResolver = new CooperativeHazardResolver();
            var resolved = new HazardPrimitive[16];
            var visuals = new CooperativeHazardVisual[16];
            var coopOut = coopResolver.Resolve(
                sink.Hazards,
                kinTracker,
                SrdResolverOptions.Default,
                playerPos,
                6.0f,
                world1.NowSec,
                0.25f,
                resolved,
                visuals,
                selfEntityId: SelfPlayerId);
            Assert.Equal(6, coopOut.ResolvedHazardCount);

            var activeResolved = resolved.AsSpan(0, coopOut.ResolvedHazardCount);
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(bossPos, 20f));
            var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };
            var plan = solver.Solve(ws, in domain, activeResolved, GoalSpec.None(), SolverPlayerState.Standing(playerPos, 6.0f), world1.NowSec, in cfg);

            Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
            Assert.True(plan.NeedsMove);
            for (var i = 0; i < activeResolved.Length; i++)
            {
                var sdf = activeResolved[i].SignedDistance(plan.TargetPoint);
                Assert.True(sdf >= 0.25f - 1e-2f,
                    $"Expected TargetPoint {plan.TargetPoint} outside resolved hazard {i} with margin, got sdf={sdf}.");
            }

            // Verify actual outgoing player 25900 beam from boss to TargetPoint misses every NPC ally.
            var delta = plan.TargetPoint - bossPos;
            var beamFacing = MathF.Atan2(delta.X, delta.Y);
            var selfBeam = HazardPrimitive.CreateRect(bossPos, beamFacing, 40f, 3f, 0f, world1.NowSec, world1.NowSec + 1f);
            Assert.True(selfBeam.SignedDistance(venatPos) > 0f, $"Self beam swept Venat: sdf={selfBeam.SignedDistance(venatPos)}");
            Assert.True(selfBeam.SignedDistance(hythloPos) > 0f, $"Self beam swept Hythlodaeus: sdf={selfBeam.SignedDistance(hythloPos)}");
            Assert.True(selfBeam.SignedDistance(emetPos) > 0f, $"Self beam swept Emet-Selch: sdf={selfBeam.SignedDistance(emetPos)}");

            b3Module.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Issue511_Boss1Lyssa_HeavySmash_SelfTargeted_GathersWithNpcClusterOutsideHardcodedCenterAndAvoidsPillarPierce()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var arenaCenter = new Vector2(-144f, 49f);
            var bossPos = new Vector2(-144f, 49f);
            var playerPos = new Vector2(-142.7f, 35.2f);
            var npc1Pos = new Vector2(-127.0f, 45.0f);
            var npc2Pos = new Vector2(-129.0f, 43.0f);
            var npc3Pos = new Vector2(-131.0f, 37.0f);
            var expectedClusterCenter = (npc1Pos + npc2Pos) * 0.5f;
            var oldHardcodedCenter = new Vector2(-139f, 47f);

            const ulong npc1Id = 0x4000_1001UL;
            const ulong npc2Id = 0x4000_1002UL;
            const ulong npc3Id = 0x4000_1003UL;
            const ulong pillar1Id = 0x4000_2001UL;
            const ulong pillar2Id = 0x4000_2002UL;
            const ulong pillar3Id = 0x4000_2003UL;

            static EntitySnapshot MakeBuddyEntity(ulong id, Vector2 posXZ, JobRole role) => new(
                ObjectId: id,
                DataId: 13270u,
                Category: CombatEntityCategory.Friendly,
                PositionYalms: new Vector3(posXZ.X, 496f, posXZ.Y),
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
                CurrentHp: 40_000u,
                MaxHp: 40_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                CurrentTargetObjectId: BossEntityId)
            {
                ObjectKind = EntityObjectKind.BattleNpc,
                Role = role
            };

            CombatFrame BuildFrame(long nowMs, Vector2 curPlayerPos, CombatEvent[] events)
            {
                var entities = new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidLyssa, bossPos),
                    MakeBuddyEntity(npc1Id, npc1Pos, JobRole.Tank),
                    MakeBuddyEntity(npc2Id, npc2Pos, JobRole.RangedDps),
                    MakeBuddyEntity(npc3Id, npc3Pos, JobRole.Healer),
                    MakeNpc(pillar1Id, 13092u, new Vector2(-135f, 33.422f)),
                    MakeNpc(pillar2Id, 13092u, new Vector2(-135f, 64.588f)),
                    MakeNpc(pillar3Id, 13092u, new Vector2(-162f, 48.994f))
                };
                return new CombatFrame
                {
                    Header = new CombatFrameHeader(nowMs, TerritoryKtisis, frameIdx++),
                    Player = new PlayerSnapshot(
                        ObjectId: SelfPlayerId,
                        JobId: JobId.Bard,
                        Level: 87,
                        PositionYalms: new Vector3(curPlayerPos.X, 496f, curPlayerPos.Y),
                        FacingRadians: 0f,
                        CurrentHp: 40_000u,
                        MaxHp: 40_000u,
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
                        Role = JobRole.RangedDps
                    },
                    Entities = entities,
                    Party = new PartyMemberSnapshot[]
                    {
                        new(0, SelfPlayerId, JobId.Bard, 87, 40_000u, 40_000u, 10_000u, 10_000u, false)
                        {
                            Role = JobRole.RangedDps,
                            PositionYalms = new Vector3(curPlayerPos.X, 496f, curPlayerPos.Y)
                        },
                        new(1, npc1Id, JobId.DarkKnight, 87, 60_000u, 60_000u, 10_000u, 10_000u, false)
                        {
                            Role = JobRole.Tank,
                            IsNpcBuddy = true,
                            PositionYalms = new Vector3(npc1Pos.X, 496f, npc1Pos.Y)
                        },
                        new(2, npc2Id, JobId.Bard, 87, 37_000u, 37_000u, 10_000u, 10_000u, false)
                        {
                            Role = JobRole.RangedDps,
                            IsNpcBuddy = true,
                            PositionYalms = new Vector3(npc2Pos.X, 496f, npc2Pos.Y)
                        },
                        new(3, npc3Id, JobId.WhiteMage, 87, 41_000u, 41_000u, 10_000u, 10_000u, false)
                        {
                            Role = JobRole.Healer,
                            IsNpcBuddy = true,
                            PositionYalms = new Vector3(npc3Pos.X, 496f, npc3Pos.Y)
                        }
                    },
                    Statuses = Array.Empty<StatusSnapshot>(),
                    Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
                };
            }

            // 1) Self-targeted 25180u alongside 3 concurrent Pillar Pierce (25375u) lines.
            var frame0 = BuildFrame(55_000L, playerPos, Array.Empty<CombatEvent>());
            var b1Module = script.SyncActiveBoss(in frame0);
            Assert.NotNull(b1Module);
            var world0 = tracker.ProcessFrame(in frame0, activeModule: b1Module);
            var t0 = world0.NowSec;
            b1Module!.DispatchCastStarted(
                new EncounterActor { EntityId = pillar1Id, DataId = 13092u, PositionYalms = new Vector3(-135f, 496f, 33.422f), FacingRad = -0.524f, IsHostile = true },
                new ActorCastInfo { ActionId = 25375u, LocationXZ = new Vector2(-135f, 33.422f), HasLocation = true, RotationRad = -0.524f, EndSec = t0 + 4.7f },
                t0);
            b1Module.DispatchCastStarted(
                new EncounterActor { EntityId = pillar2Id, DataId = 13092u, PositionYalms = new Vector3(-135f, 496f, 64.588f), FacingRad = -2.618f, IsHostile = true },
                new ActorCastInfo { ActionId = 25375u, LocationXZ = new Vector2(-135f, 64.588f), HasLocation = true, RotationRad = -2.618f, EndSec = t0 + 4.7f },
                t0);
            b1Module.DispatchCastStarted(
                new EncounterActor { EntityId = pillar3Id, DataId = 13092u, PositionYalms = new Vector3(-162f, 496f, 48.994f), FacingRad = 1.571f, IsHostile = true },
                new ActorCastInfo { ActionId = 25375u, LocationXZ = new Vector2(-162f, 48.994f), HasLocation = true, RotationRad = 1.571f, EndSec = t0 + 4.7f },
                t0);
            b1Module.DispatchCastStarted(
                new EncounterActor { EntityId = BossEntityId, DataId = OidLyssa, PositionYalms = new Vector3(bossPos.X, 496f, bossPos.Y), IsHostile = true },
                new ActorCastInfo { ActionId = 25180u, TargetEntityId = SelfPlayerId, EndSec = t0 + 4.7f },
                t0);

            sink.BeginFrame(world0.NowSec);
            b1Module.Update(in world0);
            b1Module.Emit(in world0, sink);

            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.True(sink.GoalIsMandatory);
            Assert.True(Vector2.Distance(sink.Goal.TargetPosition, expectedClusterCenter) < 1.5f,
                $"Expected stack goal near NPC cluster {expectedClusterCenter}, got {sink.Goal.TargetPosition}.");
            Assert.True(Vector2.Distance(sink.Goal.TargetPosition, oldHardcodedCenter) > 8.0f,
                $"Stack goal must not stay at legacy hardcoded center {oldHardcodedCenter}, got {sink.Goal.TargetPosition}.");

            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(sink.ArenaBounds);
            var goalSpec = sink.Goal;
            var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };
            var plan = solver.Solve(ws, in domain, sink.Hazards, in goalSpec, SolverPlayerState.Standing(playerPos, 6.0f), world0.NowSec, in cfg);

            Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
            Assert.True(plan.NeedsMove);
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var sdf = sink.Hazards[i].SignedDistance(plan.TargetPoint);
                Assert.True(sdf >= 0.25f - 1e-2f,
                    $"Expected TargetPoint {plan.TargetPoint} outside hazard {i} (action {sink.Hazards[i].ActionId}), got sdf={sdf}.");
            }

            var alliesWithinStack = 0;
            if (Vector2.Distance(plan.TargetPoint, npc1Pos) <= 6.0f) alliesWithinStack++;
            if (Vector2.Distance(plan.TargetPoint, npc2Pos) <= 6.0f) alliesWithinStack++;
            if (Vector2.Distance(plan.TargetPoint, npc3Pos) <= 6.0f) alliesWithinStack++;
            Assert.True(alliesWithinStack >= 2,
                $"Expected TargetPoint {plan.TargetPoint} within 6.0y of at least 2 NPC buddies, got {alliesWithinStack}.");

            // ActionEffect(25180u) clears stack goal cleanly.
            var frameResolved = BuildFrame(59_800L, plan.TargetPoint,
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 25180u, 59_800L, 0, seq++, TargetObjectId: SelfPlayerId)
            ]);
            var worldResolved = tracker.ProcessFrame(in frameResolved, activeModule: b1Module);
            sink.BeginFrame(worldResolved.NowSec);
            b1Module.Update(in worldResolved);
            b1Module.Emit(in worldResolved, sink);
            Assert.False(sink.HasGoal);

            // 2) NPC-targeted 25180u emits StackOnAlly on the exact carrier immediately, and confirms IsPartyStack after 0.2s.
            var frameNpcStack = BuildFrame(80_000L, playerPos,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25180u, 80_000L, 0, seq++, TargetObjectId: npc2Id)
            ]);
            var worldNpcStack = tracker.ProcessFrame(in frameNpcStack, activeModule: b1Module);
            sink.BeginFrame(worldNpcStack.NowSec);
            b1Module.Update(in worldNpcStack);
            b1Module.Emit(in worldNpcStack, sink);

            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.Equal(npc2Id, sink.Goal.TargetEntityId);
            Assert.Equal(npc2Pos, sink.Goal.TargetPosition);
            Assert.False(sink.Goal.IsPartyStack);

            var frameNpcStackConfirmed = BuildFrame(80_300L, playerPos, Array.Empty<CombatEvent>());
            var worldNpcStackConfirmed = tracker.ProcessFrame(in frameNpcStackConfirmed, activeModule: b1Module);
            sink.BeginFrame(worldNpcStackConfirmed.NowSec);
            b1Module.Update(in worldNpcStackConfirmed);
            b1Module.Emit(in worldNpcStackConfirmed, sink);

            Assert.True(sink.Goal.IsPartyStack);
            Assert.Equal(npc2Id, sink.Goal.TargetEntityId);
            Assert.Equal(npc2Pos, sink.Goal.TargetPosition);

            b1Module.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
