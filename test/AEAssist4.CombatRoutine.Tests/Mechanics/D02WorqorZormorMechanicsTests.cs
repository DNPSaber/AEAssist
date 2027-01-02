using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d02worqor_zormor</c> (Worqor Zormor, Territory 1193, CFC 824):
/// verifies all 3 boss arenas via SyncActiveBoss, three-bucket ownership, explicit Lumina
/// SimpleAoeComponent durations and SourceActor origins for all 5 updated calls, SpreadFromCast
/// explicit durations (incl. 36295u 6.0s), and ResetRun cleanup.
/// </summary>
public sealed class D02WorqorZormorMechanicsTests
{
    private const uint TerritoryWz = 1193u;
    private const uint OidBoss1 = 0x4159u;
    private const uint OidBoss2 = 0x415Du;
    private const uint OidBoss3 = 0x415Fu;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d02wz_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d02worqor_zormor", "scripts", "D02worqorZormorEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d02worqor_zormor script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryWz, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 93,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 90_000u,
                MaxHp: 90_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 93, 90_000u, 90_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.WhiteMage, 93, 70_000u, 70_000u, 10_000u, 10_000u, false)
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

            // Boss 1: Ryoqor Terteh
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(-108f, 122f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss1, new Vector2(-108f, 119f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-108f, 119f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-60f, 119f)));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, 36278u));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, 36280u));
                Assert.True(ContainsId(sink.EngineOwnedActionIds, 36281u));
            }

            // Boss 2: Kahderyor
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(-53f, -53f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss2, new Vector2(-53f, -57f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-53f, -57f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-10f, -57f)));
                uint[] b2Actions = [36298u, 36297u, 36294u, 36293u, 36295u, 36153u, 36290u, 36282u, 36299u];
                for (var i = 0; i < b2Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b2Actions[i]), $"Missing B2 action {b2Actions[i]}");
            }

            // Boss 3: Gurfurlur
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 3_000L, ref frameIdx,
                    new Vector2(-54f, -191f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss3, new Vector2(-54f, -195f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-54f, -195f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-10f, -195f)));
                uint[] b3Actions = [36302u, 36306u, 36310u, 36320u, 36307u, 36314u, 39074u, 36375u, 36315u, 36321u, 36322u];
                for (var i = 0; i < b3Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b3Actions[i]), $"Missing B3 action {b3Actions[i]}");
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AllFiveSimpleAoes_AndSpread36295_VerifyLuminaDurationsAndSourceActorOrigins_AndResetRun()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            ulong frameIdx = 1UL;
            ushort seq = 1;
            var decoyCastLoc = new Vector2(0f, 0f);

            // Boss 1: 36278u (4.0f SA)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(-108f, 119f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss1, pos) };
                var t0 = StepBoss(script, tracker, sink, 10_000L, ref frameIdx, pos, entities,
                    [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36278u, 10_000L, seq++, 1UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }],
                    out var mod);
                Assert.Equal(1, sink.Hazards.Length);
                Assert.Equal(36278u, sink.Hazards[0].ActionId);
                Assert.Equal(decoyCastLoc, sink.Hazards[0].Origin);
                Assert.Equal(4.0f, sink.Hazards[0].EndSec - t0, 2);
                mod.ResetRun();
            }

            // Boss 2: 36294u(5.0f SA), 36293u(5.0f SA), 36290u(4.0f SA), 36295u spread(6.0f)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(-53f, -57f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss2, pos) };
                var t0 = StepBoss(script, tracker, sink, 20_000L, ref frameIdx, pos, entities,
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36294u, 20_000L, seq++, 2UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36293u, 20_000L, seq++, 3UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36290u, 20_000L, seq++, 4UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36295u, 20_000L, seq++, 5UL, TargetObjectId: AllyPlayerId)
                    ], out var mod);
                Assert.Equal(4, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var aid = sink.Hazards[i].ActionId;
                    if (aid == 36294u) { Assert.Equal(decoyCastLoc, sink.Hazards[i].Origin); Assert.Equal(5.0f, sink.Hazards[i].EndSec - t0, 2); }
                    else if (aid == 36293u) { Assert.Equal(pos, sink.Hazards[i].Origin); Assert.Equal(5.0f, sink.Hazards[i].EndSec - t0, 2); }
                    else if (aid == 36290u) { Assert.Equal(decoyCastLoc, sink.Hazards[i].Origin); Assert.Equal(4.0f, sink.Hazards[i].EndSec - t0, 2); }
                    else if (aid == 36295u) { Assert.Equal(6.0f, sink.Hazards[i].EndSec - t0, 2); }
                }
                mod.ResetRun();
            }

            // Boss 3: 36302u (6.8f SA) + ResetRun cleanup
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(-54f, -195f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss3, pos) };
                var t0 = StepBoss(script, tracker, sink, 30_000L, ref frameIdx, pos, entities,
                    [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36302u, 30_000L, seq++, 6UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }],
                    out var mod);
                Assert.Equal(1, sink.Hazards.Length);
                Assert.Equal(36302u, sink.Hazards[0].ActionId);
                Assert.Equal(decoyCastLoc, sink.Hazards[0].Origin);
                Assert.Equal(6.8f, sink.Hazards[0].EndSec - t0, 2);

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
    public void Issue465_Boss2Kahderyor_GazePreLocksFacingEarlierUnderLowLatency()
    {
        var lowLatency = new LatencyBudgetModel(30f, hasRttSample: true);
        Assert.True(lowLatency.ComputeFacingPreLockSec(isReturnStun: false) >= 0.65f);
        Assert.True(lowLatency.ComputeFacingPreLockSec(isReturnStun: true) >= 0.70f);

        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Live coordinates from 20270101_024819_T1193_NIN_0006.jsonl (36297u gaze).
            var bossPos = new Vector2(-53.025f, -57.023f);
            var playerPos = new Vector2(-68.13f, -59.35f);
            var boss = MakeNpc(BossEntityId, OidBoss2, bossPos) with { IsCasting = true, CastActionId = 36297u, CastRemainingMs = 4700 };
            var tStart = StepBoss(script, tracker, sink, 100_470L, ref frameIdx, playerPos, [boss],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36297u, 100_470L, 0, seq++)
                {
                    EffectPositionYalms = new Vector3(bossPos.X, 0f, bossPos.Y)
                }], out var mod);

            // At 0.55s before gaze resolution (104.62s), player facing boss (1.418 rad) must already be pre-locked away.
            var bossLate = boss with { CastRemainingMs = 550 };
            var tCheck = StepBoss(script, tracker, sink, 104_620L, ref frameIdx, playerPos, [bossLate], Array.Empty<CombatEvent>(), out _);
            Assert.Equal(1, sink.Gazes.Length);
            Span<ForbiddenFacingArc> arcs = stackalloc ForbiddenFacingArc[2];
            var arcCount = CombatObjectiveBuilder.BuildGazeForbiddenArcs(sink.Gazes, playerPos, arcs);
            Assert.Equal(1, arcCount);

            var locked = SyncRealtimeGuard.TrySolveMinimumSafeFacing(
                currentFacingRad: 1.418f,
                nowSec: tCheck,
                in lowLatency,
                arcs[..arcCount],
                ReadOnlySpan<ForbiddenFacingArc>.Empty,
                out var safeFacingRad);
            Assert.True(locked, $"Expected gaze pre-lock active at rem={sink.Gazes[0].EndSec - tCheck:F2}s (start={tStart:F2}s).");
            var angleDiff = MathF.Abs(MechanicsMath.WrapAngleRad(safeFacingRad - arcs[0].CenterAngleRad));
            Assert.True(angleDiff >= arcs[0].HalfAngleRad - 1e-3f, $"Expected safeFacingRad outside forbidden arc, diff={angleDiff:F3}");

            // FacingConstraintSnapshot must also block instant boss-facing action (e.g. Throwing Dagger 2247).
            var gate = new FacingConstraintSnapshot();
            gate.Begin(tCheck, available: true);
            gate.TryAddArc(new FacingArcObservation
            {
                CenterAngleRad = arcs[0].CenterAngleRad,
                HalfAngleRad = arcs[0].HalfAngleRad,
                ActivateAtSec = arcs[0].ActivateAtSec,
                ExpireAtSec = arcs[0].ExpireAtSec,
                IsReturnStun = false,
                Reason = FacingConstraintReason.Gaze
            });
            gate.Seal(lowLatency);
            var preview = new FacingActionPreview
            {
                TurnKind = FacingActionTurnKind.TargetFacing,
                TargetBearingRad = MathF.Atan2(bossPos.X - playerPos.X, bossPos.Y - playerPos.Y),
                AngularHalfWidthRad = 0.05f,
                StartSec = tCheck,
                EndSec = tCheck,
                DirectionKnown = true
            };
            Assert.Equal(FacingGateVerdict.Forbidden, gate.Evaluate(in preview).Verdict);

            mod.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Issue465_Boss3Gurfurlur_Windswrath2KeepsAnchorAfterCastFinishedAndAvoidsMovingWhirlwinds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var bossPos = new Vector2(-54f, -195f);
            var boss = MakeNpc(BossEntityId, OidBoss3, bossPos);

            const ulong w1 = 0x4000_7001UL;
            const ulong w2 = 0x4000_7002UL;
            const ulong w3 = 0x4000_7003UL;
            const ulong w4 = 0x4000_7004UL;

            EntitySnapshot[] BuildEntitiesAt(float dtSec)
            {
                // Live moving whirlwinds moving +/-3.0 y/s along X at Z=-180/-190/-200/-210.
                return
                [
                    boss,
                    MakeNpc(w1, 0x4160u, new Vector2(-58.4f + 3.0f * dtSec, -180f)),
                    MakeNpc(w2, 0x4160u, new Vector2(-49.7f - 3.0f * dtSec, -190f)),
                    MakeNpc(w3, 0x4160u, new Vector2(-58.4f + 3.0f * dtSec, -200f)),
                    MakeNpc(w4, 0x4160u, new Vector2(-49.7f - 3.0f * dtSec, -210f))
                ];
            }

            // Start Windswrath 2 (39074u) and sample moving winds across two ticks 0.5s apart so velocity (3.0 y/s) is established.
            StepBoss(script, tracker, sink, 143_270L, ref frameIdx, new Vector2(-50.3f, -194.4f), BuildEntitiesAt(0f),
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 39074u, 143_270L, 0, seq++)
                {
                    EffectPositionYalms = new Vector3(bossPos.X, 0f, bossPos.Y)
                }], out var mod);
            StepBoss(script, tracker, sink, 157_000L, ref frameIdx, new Vector2(-50.3f, -194.4f), BuildEntitiesAt(0f), Array.Empty<CombatEvent>(), out _);
            StepBoss(script, tracker, sink, 157_500L, ref frameIdx, new Vector2(-50.3f, -194.4f), BuildEntitiesAt(0.5f), Array.Empty<CombatEvent>(), out _);

            // Moving whirlwinds must emit forward-lookahead Capsule hazards tagged with 36311u.
            Assert.True(sink.Hazards.Length >= 4);
            for (var i = 0; i < 4; i++)
            {
                Assert.Equal(HazardKind.Capsule, sink.Hazards[i].Kind);
                Assert.Equal(36311u, sink.Hazards[i].ActionId);
            }

            // Finish cast at 158.29s; anchor must remain active at 158.89s (+0.60s) during server KB delay.
            StepBoss(script, tracker, sink, 158_290L, ref frameIdx, new Vector2(-50.3f, -194.4f), BuildEntitiesAt(1.29f),
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 39074u, 158_290L, 0, seq++)], out _);
            StepBoss(script, tracker, sink, 158_890L, ref frameIdx, new Vector2(-50.3f, -194.4f), BuildEntitiesAt(1.89f), Array.Empty<CombatEvent>(), out _);

            Assert.True(sink.Knockbacks.Length > 0, "Expected knockback override kept alive after CastFinished.");
            Assert.True(sink.HasGoal, "Expected mandatory safe knockback anchor kept alive after CastFinished.");

            var anchor = sink.Goal.TargetPosition;
            var dir = Vector2.Normalize(anchor - bossPos);
            var landing = bossPos + dir * (3.5f + 15f);
            // Verify 15y knockback landing clears all 4 extrapolated whirlwinds at t=159.79s (+0.90s).
            var landingWinds = BuildEntitiesAt(2.79f);
            for (var i = 1; i < landingWinds.Length; i++)
            {
                var wPos = new Vector2(landingWinds[i].PositionYalms!.Value.X, landingWinds[i].PositionYalms!.Value.Z);
                var dist = Vector2.Distance(landing, wPos);
                Assert.True(dist > 5.0f, $"Knockback landing {landing} hit whirlwind {i} at {wPos} (dist={dist:F2}y).");
            }

            mod.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Issue483_Boss2Kahderyor_GazeWithNpcCastFinishDelayPreLocksBeforeInstantActionWindow()
    {
        var lowLatency = new LatencyBudgetModel(30f, hasRttSample: true);
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Live coordinates from 20270101_081600_T1193_SMN_0025.jsonl (116.191s CastStarted 36297u, CastTotal=4700ms, CastRem=4933ms).
            var bossPos = new Vector2(-53.025f, -57.023f);
            var playerPos = new Vector2(-49.681f, -42.011f);
            const ulong gazeActorId = 0x4000_0201UL;
            var boss = MakeNpc(BossEntityId, OidBoss2, bossPos);
            var gazeCaster = MakeNpc(gazeActorId, 9020u, new Vector2(-53f, -57f)) with
            {
                IsCasting = true,
                CastActionId = 36297u,
                CastTotalMs = 4700L,
                CastRemainingMs = 4633L,
                EffectiveResolveRemainingMs = 4933L
            };

            StepBoss(script, tracker, sink, 116_191L, ref frameIdx, playerPos, [boss, gazeCaster],
                [new CombatEvent(CombatEventKind.CastStarted, gazeActorId, 36297u, 116_191L, 0, seq++)
                {
                    EffectPositionYalms = new Vector3(bossPos.X, 0f, bossPos.Y)
                }], out var mod);

            // At 120.391s (where enkindle-bahamut 7429 previously slipped through), gaze must already be pre-locked.
            var casterPre = gazeCaster with { CastRemainingMs = 433L, EffectiveResolveRemainingMs = 733L };
            var tCheck = StepBoss(script, tracker, sink, 120_391L, ref frameIdx, playerPos, [boss, casterPre], Array.Empty<CombatEvent>(), out _);
            Assert.Equal(1, sink.Gazes.Length);
            Span<ForbiddenFacingArc> arcs = stackalloc ForbiddenFacingArc[2];
            var arcCount = CombatObjectiveBuilder.BuildGazeForbiddenArcs(sink.Gazes, playerPos, arcs);
            Assert.Equal(1, arcCount);

            var facingBoss = MathF.Atan2(bossPos.X - playerPos.X, bossPos.Y - playerPos.Y);
            Assert.True(SyncRealtimeGuard.TrySolveMinimumSafeFacing(
                facingBoss, tCheck, in lowLatency, arcs[..arcCount], ReadOnlySpan<ForbiddenFacingArc>.Empty, out var safeFacing));
            Assert.True(MathF.Abs(MechanicsMath.WrapAngleRad(safeFacing - arcs[0].CenterAngleRad)) >= arcs[0].HalfAngleRad - 1e-3f);

            var gate = new FacingConstraintSnapshot();
            gate.Begin(tCheck, available: true);
            gate.TryAddArc(new FacingArcObservation
            {
                CenterAngleRad = arcs[0].CenterAngleRad,
                HalfAngleRad = arcs[0].HalfAngleRad,
                ActivateAtSec = arcs[0].ActivateAtSec,
                ExpireAtSec = arcs[0].ExpireAtSec,
                IsReturnStun = false,
                Reason = FacingConstraintReason.Gaze
            });
            gate.Seal(lowLatency);
            var preview = new FacingActionPreview
            {
                TurnKind = FacingActionTurnKind.TargetFacing,
                TargetBearingRad = facingBoss,
                AngularHalfWidthRad = 0.05f,
                StartSec = tCheck,
                EndSec = tCheck,
                DirectionKnown = true
            };
            Assert.Equal(FacingGateVerdict.Forbidden, gate.Evaluate(in preview).Verdict);

            // At 121.10s (waiting for server CastFinished), lock must remain active instead of expiring early.
            var casterTail = gazeCaster with { CastRemainingMs = 300L };
            var tTail = StepBoss(script, tracker, sink, 121_100L, ref frameIdx, playerPos, [boss, casterTail], Array.Empty<CombatEvent>(), out _);
            Assert.Equal(1, sink.Gazes.Length);
            var tailArcCount = CombatObjectiveBuilder.BuildGazeForbiddenArcs(sink.Gazes, playerPos, arcs);
            Assert.Equal(1, tailArcCount);
            Assert.True(SyncRealtimeGuard.TrySolveMinimumSafeFacing(
                facingBoss, tTail, in lowLatency, arcs[..tailArcCount], ReadOnlySpan<ForbiddenFacingArc>.Empty, out _));

            mod.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Issue483_Boss2Kahderyor_EarthLinesUseDelayedSnapshotAndEscapeToNearSafePocket()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var bossPos = new Vector2(-53.025f, -57.023f);
            var boss = MakeNpc(BossEntityId, OidBoss2, bossPos);
            const ulong npc1 = 0x1000_0011UL;
            const ulong npc2 = 0x1000_0012UL;
            const ulong npc3 = 0x1000_0013UL;

            CombatFrame MakePartyFrame(long nowMs, Vector2 meXZ, Vector2 p1XZ, Vector2 p2XZ, Vector2 p3XZ, CombatEvent[] events) => new()
            {
                Header = new CombatFrameHeader(nowMs, TerritoryWz, frameIdx++),
                Player = new PlayerSnapshot(
                    SelfPlayerId, JobId.Summoner, 93, new Vector3(meXZ.X, 0f, meXZ.Y), 0f,
                    76_135u, 76_135u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
                {
                    Role = JobRole.MagicDps
                },
                Entities = new EntitySnapshot[] { boss },
                Party = new PartyMemberSnapshot[]
                {
                    new(0, SelfPlayerId, JobId.Summoner, 93, 76_135u, 76_135u, 10_000u, 10_000u, false) { Role = JobRole.MagicDps, PositionYalms = new Vector3(meXZ.X, 0f, meXZ.Y) },
                    new(1, npc1, JobId.WhiteMage, 93, 85_000u, 85_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = new Vector3(p1XZ.X, 0f, p1XZ.Y) },
                    new(2, npc2, JobId.Monk, 93, 85_000u, 85_000u, 10_000u, 10_000u, false) { Role = JobRole.MeleeDps, PositionYalms = new Vector3(p2XZ.X, 0f, p2XZ.Y) },
                    new(3, npc3, JobId.Paladin, 93, 134_000u, 134_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(p3XZ.X, 0f, p3XZ.Y) }
                },
                Statuses = Array.Empty<StatusSnapshot>(),
                Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
            };

            EncounterModule mod;
            float Step(long nowMs, Vector2 meXZ, Vector2 p1XZ, Vector2 p2XZ, Vector2 p3XZ, CombatEvent[] events, out EncounterModule m)
            {
                var f = MakePartyFrame(nowMs, meXZ, p1XZ, p2XZ, p3XZ, events);
                m = script.SyncActiveBoss(in f)!;
                var w = tracker.ProcessFrame(in f, activeModule: m);
                sink.BeginFrame(w.NowSec);
                m.Update(in w);
                m.Emit(in w, sink);
                return w.NowSec;
            }

            // 154.034s MapEffect index=0x20 state=0x00200010 (EarthLinesHazard).
            var tMap = Step(154_034L, new Vector2(-50.57f, -41.98f), new Vector2(-46.0f, -54.0f), new Vector2(-53.0f, -50.0f), new Vector2(-53.0f, -64.0f),
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00200010u, 154_034L, 0, seq++, AuxiliaryValue: 0x20u)], out mod);
            Assert.True(sink.Hazards.Length >= 4);
            var lineCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.Hazards[i].ActionId == 36299u && sink.Hazards[i].Param2 == 7f)
                {
                    lineCount++;
                    Assert.True(sink.Hazards[i].StartSec >= tMap + 5.5f, $"Expected delayed StartSec for earth line, got {sink.Hazards[i].StartSec - tMap:F2}s");
                }
            }
            Assert.Equal(3, lineCount);

            // 154.167s 36295u spread casts start on all 4 party members.
            Step(154_167L, new Vector2(-50.57f, -41.98f), new Vector2(-46.0f, -54.0f), new Vector2(-53.0f, -50.0f), new Vector2(-53.0f, -64.0f),
                [
                    new CombatEvent(CombatEventKind.CastStarted, 0x4000_0301UL, 36295u, 154_167L, 0, seq++, TargetObjectId: SelfPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, 0x4000_0302UL, 36295u, 154_167L, 0, seq++, TargetObjectId: npc1),
                    new CombatEvent(CombatEventKind.CastStarted, 0x4000_0303UL, 36295u, 154_167L, 0, seq++, TargetObjectId: npc2),
                    new CombatEvent(CombatEventKind.CastStarted, 0x4000_0304UL, 36295u, 154_167L, 0, seq++, TargetObjectId: npc3),
                ], out _);

            // 157.769s NPCs take South pocket; player at (-50.23, -40.04) must find a reachable pocket (< 20y), not Unavoidable 26.6m East.
            var me157 = new Vector2(-50.23f, -40.04f);
            var tSolve = Step(157_769L, me157, new Vector2(-44.2f, -41.4f), new Vector2(-53.02f, -47.5f), new Vector2(-53.02f, -58.5f), Array.Empty<CombatEvent>(), out _);
            var solver = new HybridAvoidanceSolver();
            var workspace = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(sink.ArenaBounds);
            var playerState = new SolverPlayerState
            {
                Position = me157,
                MoveSpeedYalmsPerSec = 6.0f,
                IsCasting = false
            };
            var result = solver.Solve(
                workspace,
                in domain,
                sink.Hazards,
                GoalSpec.None(),
                in playerState,
                tSolve,
                SolverConfig.CasterTurret);
            var escapeDist = Vector2.Distance(me157, result.TargetPoint);
            Assert.NotEqual(SolveTier.Unavoidable, result.Tier);
            Assert.True(escapeDist < 20f, $"Expected near safe pocket (<20y), got {escapeDist:F2}y to {result.TargetPoint} (tier={result.Tier})");

            // 159.967s MapEffect clear state arrives 72ms before 36299u hit: hazards must stay alive through grace window.
            Step(159_967L, me157, new Vector2(-44.02f, -40.02f), new Vector2(-53.02f, -39.02f), new Vector2(-53.02f, -58.03f),
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x01000001u, 159_967L, 0, seq++, AuxiliaryValue: 0x20u)], out _);
            Step(160_039L, me157, new Vector2(-44.02f, -40.02f), new Vector2(-53.02f, -39.02f), new Vector2(-53.02f, -58.03f), Array.Empty<CombatEvent>(), out _);
            var keptAlive = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
                if (sink.Hazards[i].ActionId == 36299u && sink.Hazards[i].Param2 == 7f)
                    keptAlive++;
            Assert.Equal(3, keptAlive);

            // Real 36299u ActionEffect clears immediately.
            Step(160_050L, me157, new Vector2(-44.02f, -40.02f), new Vector2(-53.02f, -39.02f), new Vector2(-53.02f, -58.03f),
                [new CombatEvent(CombatEventKind.ActionEffect, 0x4000_0399UL, 36299u, 160_050L, 0, seq++, TargetObjectId: SelfPlayerId)], out _);
            var afterClear = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
                if (sink.Hazards[i].ActionId == 36299u)
                    afterClear++;
            Assert.Equal(0, afterClear);

            mod.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Issue483_Boss3Gurfurlur_AuraSphereLeadsAheadWhenApproachingFromBehind()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var bossPos = new Vector2(-54f, -195f);
            var boss = MakeNpc(BossEntityId, OidBoss3, bossPos);
            const ulong orbBehindId = 0x4000_8059UL;
            const ulong orbLateId = 0x4000_8060UL;
            var velDir = Vector2.Normalize(bossPos - new Vector2(-60.1f, -197.5f));
            var orbVel = velDir * 2.5f;

            // Player stands behind O59 moving toward Boss center at 2.5 y/s.
            var mePos = new Vector2(-61.2f, -198.0f);
            var orb0Pos = new Vector2(-60.1f, -197.5f);
            var orb1Pos = orb0Pos + orbVel * 0.5f;

            StepBoss(script, tracker, sink, 108_700L, ref frameIdx, mePos,
                [boss, MakeNpc(orbBehindId, 0x4162u, orb0Pos)], Array.Empty<CombatEvent>(), out var mod);
            StepBoss(script, tracker, sink, 109_200L, ref frameIdx, mePos,
                [boss, MakeNpc(orbBehindId, 0x4162u, orb1Pos)], Array.Empty<CombatEvent>(), out _);

            Assert.True(sink.HasGoal);
            Assert.Equal(GoalKind.PointAnchor, sink.Goal.Kind);
            Assert.True(sink.Goal.DeadbandYalms <= 0.30f, $"Expected tight PointAnchor radius, got {sink.Goal.DeadbandYalms}");
            var aheadProj = Vector2.Dot(sink.Goal.TargetPosition - orb1Pos, velDir);
            Assert.True(aheadProj > 0.3f, $"Expected aim point ahead of moving orb (proj={aheadProj:F2}y), target={sink.Goal.TargetPosition}, orb={orb1Pos}");

            // When an orb is already too close to Boss (unreachable before impact), prefer another reachable orb.
            var late0Pos = bossPos + new Vector2(-4.2f, 0f);
            var late1Pos = late0Pos + new Vector2(0.25f, 0f); // ~0.15s left before Boss collision at 3.8y
            var reach0Pos = new Vector2(-70f, -195f);
            var reach1Pos = reach0Pos + new Vector2(1.25f, 0f);
            var farPlayer = new Vector2(-69f, -195f);

            mod.ResetRun();
            StepBoss(script, tracker, sink, 110_000L, ref frameIdx, farPlayer,
                [boss, MakeNpc(orbLateId, 0x4162u, late0Pos), MakeNpc(orbBehindId, 0x4162u, reach0Pos)],
                Array.Empty<CombatEvent>(), out _);
            StepBoss(script, tracker, sink, 110_500L, ref frameIdx, farPlayer,
                [boss, MakeNpc(orbLateId, 0x4162u, late1Pos), MakeNpc(orbBehindId, 0x4162u, reach1Pos)],
                Array.Empty<CombatEvent>(), out _);

            Assert.True(sink.HasGoal);
            Assert.True(Vector2.Distance(sink.Goal.TargetPosition, reach1Pos) < Vector2.Distance(sink.Goal.TargetPosition, late1Pos),
                $"Expected reachable orb near {reach1Pos}, got {sink.Goal.TargetPosition}");

            mod.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
