using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d06aetherochemical_research_facility</c> (Territory 1110, CFC 38):
/// verifies all 11 stages via SyncActiveBoss have strictly bounded arenas (all 7 unbounded sites removed),
/// non-overlapping trash corridors aligned to planmap.lgb / flow.json, BiocultureHoleComponent ResetRun cleanup,
/// explicit CN Lumina SimpleAoe durations (including 6.0s Boss 3/4 casts and 4.5s Boss 1 spread) and origins,
/// and preservation of rich custom boss mechanics.
/// </summary>
public sealed class D06AetherochemicalMechanicsTests
{
    private const uint TerritoryArf = 1110u;

    private const uint OidEnforcementDroid = 0xFA5u;
    private const uint OidScrambledIronGiant = 0xFA3u;
    private const uint OidVanguardH1 = 0x1350u;
    private const uint OidRegula = 0xE97u;
    private const uint OidBiocultureNode = 0xF4Du;
    private const uint OidHarmachis = 0xE9Au;
    private const uint OidDreadnaught = 0xF54u;
    private const uint OidClonedConjurer = 0xF56u;
    private const uint OidCulturedShabti = 0xF58u;
    private const uint OidLahabrea = 0x3DA4u;
    private const uint OidAscianPrime = 0x3DA7u;

    private const uint AidRegulaCone = 4316u;
    private const uint AidRegulaSlug = 4315u;
    private const uint AidLahabreaCone = 32790u;
    private const uint AidAscianCross = 31923u;
    private const uint AidAscianFire = 31909u;
    private const uint AidAscianBlizzard = 31915u;
    private const uint AidShabtiRect = 1260u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d06arf_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d06aetherochemical_research_facility", "scripts",
            "D06aetherochemicalResearchFacilityEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d06aetherochemical script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryArf, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 60,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 25_000u,
                MaxHp: 25_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 60, 25_000u, 25_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 60, 18_000u, 18_000u, 10_000u, 10_000u, false)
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
    public void AllElevenStages_AreStrictlyBoundedAndNonOverlappingWithBossArenas()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(11, script.BossStageCount);
            ulong frameIdx = 1UL;

            (uint Oid, Vector2 Pos, Vector2 ForbiddenPoint)[] stages =
            [
                (OidEnforcementDroid, new Vector2(-241f, -345f), new Vector2(-110.7f, -295.5f)),
                (OidScrambledIronGiant, new Vector2(-262f, -320f), new Vector2(-110.7f, -295.5f)),
                (OidVanguardH1, new Vector2(-170f, -356f), new Vector2(-110.7f, -295.5f)),
                (OidRegula, new Vector2(-110.7f, -295.5f), new Vector2(-262f, -320f)),
                (OidBiocultureNode, new Vector2(28f, 224f), new Vector2(248f, 272f)),
                (OidHarmachis, new Vector2(248f, 272f), new Vector2(28f, 224f)),
                (OidDreadnaught, new Vector2(-360f, -250f), new Vector2(230f, -181f)),
                (OidClonedConjurer, new Vector2(270f, 242f), new Vector2(230f, -181f)),
                (OidCulturedShabti, new Vector2(228f, 50f), new Vector2(230f, -181f)),
                (OidLahabrea, new Vector2(230f, -181f), new Vector2(230f, 79f)),
                (OidAscianPrime, new Vector2(230f, 79f), new Vector2(230f, -181f)),
            ];

            for (var i = 0; i < stages.Length; i++)
            {
                var s = stages[i];
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                StepBoss(script, tracker, sink, 1_000L + (i * 1_000L), ref frameIdx,
                    s.Pos, new EntitySnapshot[] { MakeNpc(BossEntityId, s.Oid, s.Pos) },
                    Array.Empty<CombatEvent>(), out _);

                Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
                Assert.True(sink.ArenaBounds.ContainsRawPoint(s.Pos), $"OID 0x{s.Oid:X} pos {s.Pos} should be inside bounds");
                Assert.False(sink.ArenaBounds.ContainsRawPoint(s.ForbiddenPoint), $"OID 0x{s.Oid:X} should not overlap {s.ForbiddenPoint}");
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BiocultureNode_ResetRun_RestoresBoundedSection2Arena()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            StepBoss(script, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(28f, 224f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidBiocultureNode, new Vector2(28f, 224f)) },
                Array.Empty<CombatEvent>(), out var bioModule);

            bioModule.ResetRun();
            Assert.NotEqual(ArenaBoundsKind.Unbounded, bioModule.CurrentBounds.Shape == ArenaShape.Rect ? ArenaBoundsKind.Rect : ArenaBoundsKind.Unbounded);
            Assert.Equal(new Vector2(56.5f, 151f), bioModule.CurrentBounds.CenterXZ);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BossAndTrash_SimpleAoe_EmitVerifiedLuminaDurationsAndOrigins()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Boss 1: 4316u (4.5s SourceActor), 4315u (2.5s SourceActor)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(-112f, -294f);
                var nowSec = StepBoss(script, tracker, sink, 20_000L, ref frameIdx,
                    new Vector2(-110f, -286f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidRegula, bossPos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidRegulaCone, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(-90f, 0f, -280f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidRegulaSlug, 20_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(-90f, 0f, -280f)
                        }
                    ],
                    out var b1Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var dur = h.EndSec - nowSec;
                    if (sink.HazardMeta[i].ActionId == AidRegulaCone)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(4.5f, dur, 2);
                        matched++;
                    }
                    else if (sink.HazardMeta[i].ActionId == AidRegulaSlug)
                    {
                        Assert.Equal(bossPos, h.Origin);
                        Assert.Equal(2.5f, dur, 2);
                        matched++;
                    }
                }
                Assert.Equal(2, matched);
                b1Module.ResetRun();
            }

            // Boss 3: 32790u (6.0s SourceActor)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(230f, -181f);
                var nowSec = StepBoss(script, tracker, sink, 30_000L, ref frameIdx,
                    new Vector2(230f, -173f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidLahabrea, bossPos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidLahabreaCone, 30_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(245f, 0f, -165f)
                        }
                    ],
                    out var b3Module);
                Assert.Equal(1, sink.Hazards.Length);
                Assert.Equal(AidLahabreaCone, sink.HazardMeta[0].ActionId);
                Assert.Equal(new Vector2(245f, -165f), sink.Hazards[0].Origin);
                Assert.Equal(6.0f, sink.Hazards[0].EndSec - nowSec, 2);
                b3Module.ResetRun();
            }

            // Boss 4: 31923u (6.0s SourceActor), 31915u (6.0s SourceActor), 31909u (5.0s CastLocation)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector2(230f, 79f);
                var firePos = new Vector2(235f, 84f);
                var nowSec = StepBoss(script, tracker, sink, 40_000L, ref frameIdx,
                    new Vector2(230f, 87f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidAscianPrime, bossPos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAscianCross, 40_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(245f, 0f, 95f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAscianBlizzard, 40_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(245f, 0f, 95f)
                        },
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAscianFire, 40_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(firePos.X, 0f, firePos.Y)
                        }
                    ],
                    out var b4Module);

                var matched = 0;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    var h = sink.Hazards[i];
                    var dur = h.EndSec - nowSec;
                    switch (sink.HazardMeta[i].ActionId)
                    {
                        case AidAscianCross:
                            Assert.Equal(new Vector2(245f, 95f), h.Origin);
                            Assert.Equal(6.0f, dur, 2);
                            matched++;
                            break;
                        case AidAscianBlizzard:
                            Assert.Equal(new Vector2(245f, 95f), h.Origin);
                            Assert.Equal(6.0f, dur, 2);
                            matched++;
                            break;
                        case AidAscianFire:
                            Assert.Equal(firePos, h.Origin);
                            Assert.Equal(5.0f, dur, 2);
                            matched++;
                            break;
                    }
                }
                Assert.Equal(3, matched);
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 139u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 161u));
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 384u));
                Assert.True(ContainsId(sink.EngineOwnedTetherIds, 9u));
                b4Module.ResetRun();
            }

            // Trash: 1260u (2.0s SourceActor)
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var pos = new Vector2(228f, 50f);
                var nowSec = StepBoss(script, tracker, sink, 50_000L, ref frameIdx,
                    new Vector2(228f, 56f),
                    new EntitySnapshot[] { MakeNpc(BossEntityId, OidCulturedShabti, pos) },
                    [
                        new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidShabtiRect, 50_000L, 0, seq++)
                        {
                            EffectPositionYalms = new Vector3(240f, 0f, 60f)
                        }
                    ],
                    out var shabtiModule);
                Assert.Equal(1, sink.Hazards.Length);
                Assert.Equal(pos, sink.Hazards[0].Origin);
                Assert.Equal(2.0f, sink.Hazards[0].EndSec - nowSec, 2);
                shabtiModule.ResetRun();
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
