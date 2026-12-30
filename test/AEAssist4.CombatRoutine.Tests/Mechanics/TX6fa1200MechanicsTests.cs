using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t_x6fa_1200</c> (Everkeep / Zoraal Ja, Territory 1200, CFC 995):
/// verifies P1 and P2 rotated diamond arenas, three-bucket ownership, strict isolation from
/// EX sibling <c>ex70b</c> (Territory 1201, CFC 996), explicit Lumina SimpleAoeComponent durations
/// and SourceActor origins for all 8 migrated calls, CastFinished/ResetRun cleanup.
/// </summary>
public sealed class TX6fa1200MechanicsTests
{
    private const uint TerritoryT1200 = 1200u;

    private const uint OidBossP1 = 0x42A9u;
    private const uint OidBossP2 = 0x42B4u;
    private const uint OidOrb = 0x42ABu;

    // P1 SimpleAoe IDs
    private const uint AidBladeWarpLong = 38184u;
    private const uint AidBladeWarpShort = 37712u;
    private const uint AidBurst = 37709u;

    // P2 SimpleAoe IDs
    private const uint AidHalfCircuit = 37741u;
    private const uint AidBitterWhirlwindOut = 37735u;
    private const uint AidHalfCircuitOut = 37743u;
    private const uint AidBitterWhirlwindIn = 37734u;
    private const uint AidHalfCircuitIn = 37742u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong OrbEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t1200_mech_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t_x6fa_1200", "scripts", "TX6fa1200EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t_x6fa_1200 script compile failed: {loaded.ErrorSummary}");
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
        HitboxRadiusYalms: 4f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 2_000_000u,
        MaxHp: 2_000_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryT1200, frameIdx++),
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
                new(1, AllyPlayerId, JobId.BlackMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MagicDps,
                    PositionYalms = new Vector3(100f, 0f, 110f)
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
    public void BothPhases_OwnershipBuckets_AndEx70bIsolation()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(2, script.BossStageCount);
            ulong frameIdx = 1UL;

            // Sample of EX-only (ex70b, Territory 1201) IDs; shared 35567u marker is intentionally excluded here.
            uint[] exForbidden =
            [
                37727u, 37736u, 37737u, 37755u, 37756u, 37757u, 37758u, 37759u, 37760u,
                37763u, 37764u, 37766u, 37767u, 37769u, 37770u, 37771u, 37772u, 37773u,
                37774u, 37775u, 37776u, 37777u, 37778u, 37779u, 37780u, 37781u, 37782u,
                37783u, 37784u, 37785u, 37786u, 37788u, 37789u, 37790u, 37791u, 37792u,
                37793u, 37794u, 37795u, 37796u, 38055u, 39227u, 39228u, 39229u, 39230u,
                39232u, 39274u, 39282u, 39322u, 39323u, 39324u, 39325u, 39560u
            ];

            // P1: Zoraal Ja
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L, ref frameIdx,
                    new Vector2(100f, 108f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBossP1, new Vector2(100f, 100f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(100f, 100f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(135f, 100f)));

                uint[] p1Actions = [37714u, AidBladeWarpLong, AidBladeWarpShort, AidBurst, 37715u, 37707u, 37744u, 37708u];
                for (var i = 0; i < p1Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, p1Actions[i]), $"Missing P1 owned action {p1Actions[i]}");
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 218u));
                for (var i = 0; i < exForbidden.Length; i++)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, exForbidden[i]), $"EX ID {exForbidden[i]} leaked into P1");
            }

            // P2: Zoraal Ja P2
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 2_000L, ref frameIdx,
                    new Vector2(100f, 108f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidBossP2, new Vector2(100f, 100f)) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(100f, 100f)));
                Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(135f, 100f)));

                uint[] p2Actions =
                [
                    37720u, 37722u, 37738u, AidHalfCircuit, 37729u, 37730u, 35567u, 37750u, 37752u,
                    AidBitterWhirlwindOut, AidHalfCircuitOut, AidBitterWhirlwindIn, AidHalfCircuitIn,
                    37753u, 37754u, 37716u, 37718u
                ];
                for (var i = 0; i < p2Actions.Length; i++)
                    Assert.True(ContainsId(sink.EngineOwnedActionIds, p2Actions[i]), $"Missing P2 owned action {p2Actions[i]}");
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 218u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 376u));
                Assert.True(ContainsId(sink.EngineOwnedTetherIds, 86u));
                for (var i = 0; i < exForbidden.Length; i++)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, exForbidden[i]), $"EX ID {exForbidden[i]} leaked into P2");
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Phase1SimpleAoes_VerifyLuminaDurationsAndOrigins()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;

            var bossPos = new Vector2(100f, 100f);
            var orbPos = new Vector2(92f, 104f);
            var decoyCastLoc = new Vector2(114f, 112f);
            var chargeTarget = new Vector2(110f, 100f);
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBossP1, bossPos),
                MakeNpc(OrbEntityId, OidOrb, orbPos)
            };

            var t0 = StepBoss(script, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(100f, 108f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBladeWarpLong, 10_000L, seq++, 1UL)
                    {
                        EffectPositionYalms = new Vector3(chargeTarget.X, 0f, chargeTarget.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, OrbEntityId, AidBurst, 10_000L, seq++, 2UL)
                    {
                        EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                    }
                ],
                out var p1Mod);

            var matched = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidBladeWarpLong)
                {
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.Equal(bossPos, h.Origin);
                    Assert.Equal(4.3f, h.EndSec - t0, 2);
                    Assert.True(h.StartSec >= h.EndSec - 0.36f);
                    matched++;
                }
                else if (aid == AidBurst)
                {
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(orbPos, h.Origin);
                    Assert.Equal(8f, h.Param1, 2);
                    Assert.Equal(8.0f, h.EndSec - t0, 2);
                    Assert.True(h.StartSec >= h.EndSec - 0.36f);
                    matched++;
                }
            }
            Assert.Equal(2, matched);

            // Blade Warp short variant (37712u: 2.3s charge rect)
            var t1 = StepBoss(script, tracker, sink, 11_000L, ref frameIdx,
                new Vector2(100f, 108f), entities,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidBladeWarpLong, 11_000L, seq++, 3UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBladeWarpShort, 11_000L, seq++, 4UL)
                    {
                        EffectPositionYalms = new Vector3(chargeTarget.X, 0f, chargeTarget.Y)
                    }
                ],
                out _);

            var sawShort = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidBladeWarpShort)
                {
                    sawShort = true;
                    Assert.Equal(2.3f, sink.Hazards[i].EndSec - t1, 2);
                    Assert.Equal(bossPos, sink.Hazards[i].Origin);
                }
            }
            Assert.True(sawShort, "Expected 37712u charge rect with 2.3s duration");

            p1Mod.ResetRun();
            StepBoss(script, tracker, sink, 12_000L, ref frameIdx, new Vector2(100f, 108f), entities, Array.Empty<CombatEvent>(), out _);
            Assert.True(sink.Hazards.Length == 0, $"Expected 0 hazards after P1 ResetRun, got {sink.Hazards.Length}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Phase2SimpleAoes_VerifyLuminaDurationsSourceActorOrigins_AndResetRun()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;

            var bossPos = new Vector2(100f, 100f);
            var decoyCastLoc = new Vector2(115f, 115f);
            var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBossP2, bossPos) };

            var t0 = StepBoss(script, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(100f, 108f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidHalfCircuit, 20_000L, seq++, 1UL)
                    {
                        EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBitterWhirlwindOut, 20_000L, seq++, 2UL)
                    {
                        EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidHalfCircuitOut, 20_000L, seq++, 3UL)
                    {
                        EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBitterWhirlwindIn, 20_000L, seq++, 4UL)
                    {
                        EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidHalfCircuitIn, 20_000L, seq++, 5UL)
                    {
                        EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                    }
                ],
                out var p2Mod);

            var matched = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidHalfCircuit)
                {
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.Equal(decoyCastLoc, h.Origin);
                    Assert.Equal(7.3f, h.EndSec - t0, 2);
                    matched++;
                }
                else if (aid == AidBitterWhirlwindOut || aid == AidHalfCircuitOut)
                {
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(bossPos, h.Origin);
                    Assert.Equal(10f, h.Param1, 2);
                    Assert.Equal(7.0f, h.EndSec - t0, 2);
                    matched++;
                }
                else if (aid == AidBitterWhirlwindIn || aid == AidHalfCircuitIn)
                {
                    Assert.Equal(HazardKind.Donut, h.Kind);
                    Assert.Equal(decoyCastLoc, h.Origin);
                    Assert.Equal(30f, h.Param1, 2);
                    Assert.Equal(10f, h.Param2, 2);
                    Assert.Equal(7.0f, h.EndSec - t0, 2);
                    matched++;
                }
            }
            Assert.Equal(5, matched);

            p2Mod.ResetRun();
            StepBoss(script, tracker, sink, 21_000L, ref frameIdx, new Vector2(100f, 108f), entities, Array.Empty<CombatEvent>(), out _);
            Assert.True(sink.Hazards.Length == 0, $"Expected 0 hazards after P2 ResetRun, got {sink.Hazards.Length}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
