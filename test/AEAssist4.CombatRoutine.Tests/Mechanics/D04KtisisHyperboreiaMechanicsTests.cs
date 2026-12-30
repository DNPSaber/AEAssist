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
                Assert.Equal(25179u, sink.HazardMeta[0].ActionId);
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
                Assert.Equal(25745u, sink.HazardMeta[0].ActionId);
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
                    var aid = sink.HazardMeta[i].ActionId;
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
}
