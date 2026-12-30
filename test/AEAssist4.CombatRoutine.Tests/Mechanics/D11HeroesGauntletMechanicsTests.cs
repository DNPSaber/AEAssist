using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d11heroes_gauntlet</c> (The Heroes' Gauntlet, Territory 916, CFC 737):
/// verifies all 3 boss arenas via SyncActiveBoss, three-bucket ownership including all 5 boss
/// FFLogs headmarkers (23/93/169/198/229u) and tether 79u, explicit CN Lumina SimpleAoeComponent
/// durations and origins for all 6 updated calls, and ResetRun cleanup.
/// </summary>
public sealed class D11HeroesGauntletMechanicsTests
{
    private const uint TerritoryGauntlet = 916u;
    private const uint OidBoss1 = 0x2DECu;
    private const uint OidBoss2 = 0x2DF1u;
    private const uint OidBoss3 = 0x2EFDu;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d11hg_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d11heroes_gauntlet", "scripts", "D11heroesGauntletEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d11heroes_gauntlet script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryGauntlet, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 80,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 45_000u,
                MaxHp: 45_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 80, 45_000u, 45_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.WhiteMage, 80, 32_000u, 32_000u, 10_000u, 10_000u, false)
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
    public void AllThreeBosses_BoundedArenas_AndFFLogsHeadmarkerOwnership_AreComplete()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);
            ulong frameIdx = 1UL;

            // Boss 1: Spectral Thief (HM 169u, 198u)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(-680f, 454f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss1, new Vector2(-680f, 450f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-680f, 450f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-640f, 450f)));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 169u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 198u));
                uint[] b1Actions = [20439u, 21455u, 20427u, 20428u];
                for (var i = 0; i < b1Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b1Actions[i]), $"Missing B1 action {b1Actions[i]}");
            }

            // Boss 2: Spectral Necromancer (HM 23u, 198u; Tether 79u)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(-450f, -527f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss2, new Vector2(-450f, -531f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-450f, -531f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-410f, -531f)));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 23u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 198u));
                Assert.True(ContainsId(sink.EngineOwnedTetherIds, 79u));
                uint[] b2Actions = [20323u, 20317u, 20321u, 20320u, 20318u, 20388u];
                for (var i = 0; i < b2Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, b2Actions[i]), $"Missing B2 action {b2Actions[i]}");
            }

            // Boss 3: Spectral Berserker (HM 93u, 229u)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 3_000L, ref frameIdx,
                    new Vector2(750f, 486f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss3, new Vector2(750f, 482f)) },
                    Array.Empty<CombatEvent>(), out _);
                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(750f, 482f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(790f, 482f)));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 93u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 229u));
                uint[] b3Actions = [21002u, 21003u, 20995u, 20996u, 21004u, 21000u, 21001u, 20999u];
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
    public void AllSixSimpleAoes_VerifyLuminaDurationsAndOrigins_AndResetRun()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            ulong frameIdx = 1UL;
            ushort seq = 1;
            var decoyCastLoc = new Vector2(0f, 0f);

            // Boss 1: 20439u (3.0f SA)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(-680f, 450f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss1, pos) };
                var t0 = StepBoss(script, tracker, sink, 10_000L, ref frameIdx, pos, entities,
                    [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 20439u, 10_000L, seq++, 1UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }],
                    out var mod);
                Assert.Equal(1, sink.Hazards.Length);
                Assert.Equal(20439u, sink.HazardMeta[0].ActionId);
                Assert.Equal(decoyCastLoc, sink.Hazards[0].Origin);
                Assert.Equal(3.0f, sink.Hazards[0].EndSec - t0, 2);
                mod.ResetRun();
            }

            // Boss 2: 20317u (5.0f CL), 20321u (5.0f SA)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(-450f, -531f);
                var castLoc = new Vector2(-444f, -525f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss2, pos) };
                var t0 = StepBoss(script, tracker, sink, 20_000L, ref frameIdx, pos, entities,
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 20317u, 20_000L, seq++, 2UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 20321u, 20_000L, seq++, 3UL) { EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y) }
                    ], out var mod);
                Assert.Equal(2, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var aid = sink.HazardMeta[i].ActionId;
                    Assert.Equal(aid == 20317u ? castLoc : decoyCastLoc, sink.Hazards[i].Origin);
                    Assert.Equal(5.0f, sink.Hazards[i].EndSec - t0, 2);
                }
                mod.ResetRun();
            }

            // Boss 3: 21002u (3.7f CL), 21003u (2.5f CL), 20995u (5.7f CL) + ResetRun cleanup
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(750f, 482f);
                var castLoc = new Vector2(756f, 488f);
                var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss3, pos) };
                var t0 = StepBoss(script, tracker, sink, 30_000L, ref frameIdx, pos, entities,
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 21002u, 30_000L, seq++, 4UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 21003u, 30_000L, seq++, 5UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 20995u, 30_000L, seq++, 6UL) { EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y) }
                    ], out var mod);
                Assert.Equal(3, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var aid = sink.HazardMeta[i].ActionId;
                    var expectedDur = aid switch { 21002u => 3.7f, 21003u => 2.5f, _ => 5.7f };
                    Assert.Equal(castLoc, sink.Hazards[i].Origin);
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
