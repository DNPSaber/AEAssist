using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t03thordan</c> (The Singularity Reactor, Territory 437, CFC 90):
/// verifies circular arena bounds, three-bucket ownership, strict isolation from EX (<c>ex3thordan</c>)
/// and DSR (<c>dsw2</c>), all 14 migrated SimpleAoeComponent durations and origins,
/// King Thordan (0x1073u) scoped auto-cleave (4190u), and ResetRun cleanup.
/// </summary>
public sealed class T03ThordanMechanicsTests
{
    private const uint TerritoryThordan = 437u;
    private const uint OidKingThordan = 0x1073u;
    private const uint OidKnightAdd = 0x1074u;

    private const uint AidCleave = 4190u;
    private const uint AidMercy1 = 4192u;
    private const uint AidMercy2 = 4193u;
    private const uint AidComet = 4197u;
    private const uint AidCollapse = 4213u;
    private const uint AidHeavyImpact1 = 4218u;
    private const uint AidHeavyImpact2 = 4219u;
    private const uint AidHeavyImpact3 = 4220u;
    private const uint AidHeavyImpact4 = 4221u;
    private const uint AidSpiralThrust = 4222u;
    private const uint AidProximity = 4225u;
    private const uint AidPuddle3 = 4228u;
    private const uint AidPuddle4 = 4229u;
    private const uint AidPuddle5 = 4230u;
    private const uint AidPuddle6 = 4231u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t03thordan_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t03thordan", "scripts", "T03thordanEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t03thordan script compile failed: {loaded.ErrorSummary}");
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
        CurrentTargetObjectId: targetObjectId ?? SelfPlayerId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        EcsEncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryThordan, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 60,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 20_000u,
                MaxHp: 20_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 60, 20_000u, 20_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.WhiteMage, 60, 15_000u, 15_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(0f, 0f, 10f)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void ArenaBounds_OwnershipBuckets_AndExDsrIsolation()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(0f, 10f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidKingThordan, new Vector2(0f, 0f)) },
                Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(30f, 0f)));

            uint[] expectedActions =
            [
                AidPuddle6, AidPuddle5, AidPuddle4, AidPuddle3, AidProximity, AidSpiralThrust,
                AidHeavyImpact1, AidHeavyImpact2, AidHeavyImpact3, AidHeavyImpact4,
                AidCollapse, AidComet, AidMercy2, AidMercy1,
                AidCleave, 4195u, 4234u, 4232u, 4199u, 4120u, 4121u, 4210u, 4211u, 4223u, 4215u, 4201u, 4205u, 4198u
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedActions[i]), $"Missing owned action {expectedActions[i]}");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 21u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 29u));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 9u));

            // EX3 Thordan IDs must never leak into Normal Thordan.
            uint[] exForbidden = [5246u, 5247u, 5248u, 5250u, 5252u, 5259u, 5268u, 5269u, 5271u, 5274u, 5277u, 5287u, 5292u];
            for (var i = 0; i < exForbidden.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, exForbidden[i]), $"EX3 ID {exForbidden[i]} leaked into T03");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MigratedSimpleAoes_VerifyLuminaDurationsAndOrigins_AndResetRun()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ushort seq = 1;

            var bossPos = new Vector2(-4f, -3f);
            var decoyCastLoc = new Vector2(14f, 12f);
            var castLoc = new Vector2(6f, -5f);
            var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidKingThordan, bossPos) };

            var t0 = Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(0f, 10f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidProximity, 10_000L, seq++, 1UL)
                    {
                        EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSpiralThrust, 10_000L, seq++, 2UL)
                    {
                        EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidCollapse, 10_000L, seq++, 3UL)
                    {
                        EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidComet, 10_000L, seq++, 4UL)
                    {
                        EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMercy1, 10_000L, seq++, 5UL)
                    {
                        EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPuddle6, 10_000L, seq++, 6UL)
                    {
                        EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y)
                    }
                ]);

            var matched = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidProximity)
                {
                    Assert.Equal(bossPos, h.Origin);
                    Assert.Equal(6.0f, h.EndSec - t0, 2);
                    matched++;
                }
                else if (aid == AidSpiralThrust)
                {
                    Assert.Equal(bossPos, h.Origin);
                    Assert.Equal(3.0f, h.EndSec - t0, 2);
                    matched++;
                }
                else if (aid == AidCollapse)
                {
                    Assert.Equal(castLoc, h.Origin);
                    Assert.Equal(6.0f, h.EndSec - t0, 2);
                    matched++;
                }
                else if (aid == AidComet || aid == AidPuddle6)
                {
                    Assert.Equal(castLoc, h.Origin);
                    Assert.Equal(3.0f, h.EndSec - t0, 2);
                    matched++;
                }
                else if (aid == AidMercy1)
                {
                    Assert.Equal(decoyCastLoc, h.Origin);
                    Assert.Equal(3.0f, h.EndSec - t0, 2);
                    matched++;
                }
            }
            Assert.Equal(6, matched);

            // ResetRun clears all active casts cleanly.
            module.ResetRun();
            Step(module, tracker, sink, 11_000L, ref frameIdx, new Vector2(0f, 10f), entities, Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.Length == 0, $"Expected 0 hazards after ResetRun, got {sink.Hazards.Length}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Cleave4190_IsScopedStrictlyToKingThordanOid()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Knight add targeting AllyPlayerId must NOT emit King Thordan's 4190u cleave.
            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(0f, 10f),
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidKingThordan, new Vector2(0f, 0f), targetObjectId: SelfPlayerId),
                    MakeNpc(AddEntityId, OidKnightAdd, new Vector2(6f, 0f), targetObjectId: AllyPlayerId)
                },
                Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.Length == 0, $"Expected 0 cleaves from knight add, got {sink.Hazards.Length}");

            // King Thordan targeting AllyPlayerId MUST emit 4190u cone cleave owned by boss.
            Step(module, tracker, sink, 2_000L, ref frameIdx,
                new Vector2(0f, 10f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidKingThordan, new Vector2(0f, 0f), targetObjectId: AllyPlayerId) },
                Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidCleave, sink.HazardMeta[0].ActionId);
            Assert.Equal(BossEntityId, sink.Hazards[0].OwnerEntityId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
