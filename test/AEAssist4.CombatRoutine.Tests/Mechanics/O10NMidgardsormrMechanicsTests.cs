using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>o10nmidgardsormr</c> (Alphascape V2.0, Territory 799, CFC 588):
/// verifies arena bounds, three-bucket ownership, strict isolation from Savage o10s IDs,
/// explicit SimpleAoeComponent durations and origins (13867/12865/12755/13755/13756u),
/// Ancient Dragon cleave scoping (13294u), BaitAway headmarkers (40/67u),
/// FlipSpin prediction, Protostar raidwide hints, Akh Rhai puddles, and ResetRun cleanup.
/// </summary>
public sealed class O10NMidgardsormrMechanicsTests
{
    private const uint TerritoryO10N = 799u;

    private const uint OidMidgardsormr = 0x2448u;
    private const uint OidDragonfire = 0x244Au;
    private const uint OidAncientDragon = 0x244Cu;

    private const uint AidCrimsonBreath = 13867u;
    private const uint AidCauterize = 12865u;
    private const uint AidHorridRoar = 12755u;
    private const uint AidOrbSmall = 13755u;
    private const uint AidOrbLarge = 13756u;

    private const uint AidFrostBreath = 13294u;
    private const uint AidDryIce = 13874u;
    private const uint AidThunderstorm = 12754u;
    private const uint AidAkhMorn = 12742u;
    private const uint AidAkhMornRepeat = 12795u;
    private const uint AidEarthshaker = 12753u;
    private const uint AidExaflareFirst = 13871u;
    private const uint AidExaflareRest = 13869u;
    private const uint AidAkhRhaiVisual = 13858u;
    private const uint AidAkhRhaiSpawn = 13872u;
    private const uint AidAkhRhaiPulse = 13860u;

    private const uint AidFirstSpin = 12743u;
    private const uint AidFirstFlip = 12744u;
    private const uint AidSecondSpin = 12745u;
    private const uint AidSecondFlip = 12747u;
    private const uint AidAzureWingsOut = 12749u;
    private const uint AidStygianMawIn = 12751u;
    private const uint AidCrimsonBreathCross = 12752u;

    private const uint AidProtostarVisual = 12739u;
    private const uint AidProtostarHit = 12757u;
    private const uint AidNorthernCross = 13865u;
    private const uint AidTailEnd = 12741u;
    private const uint AidRimeWreath = 13295u;

    private const uint IconEarthshaker = 40u;
    private const uint IconAkhMorn = 62u;
    private const uint IconDryIce = 67u;
    private const uint IconThunderstorm = 160u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong DragonfireEntityId = 0x4000_0200UL;
    private const ulong AncientDragonEntityId = 0x4000_0300UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_o10n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "o10nmidgardsormr", "scripts", "O10nmidgardsormrEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"o10nmidgardsormr script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryO10N, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 70,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 50_000u,
                MaxHp: 50_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 70, 50_000u, 50_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.BlackMage, 70, 35_000u, 35_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MagicDps,
                    PositionYalms = new Vector3(100f, 0f, 110f)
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
    public void ArenaBounds_OwnershipBuckets_AndO10SIsolation()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(100f, 108f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidMidgardsormr, new Vector2(100f, 100f)) },
                Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(100f, 100f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(81f, 119f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(125f, 100f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(100f, 75f)));

            uint[] expectedOwnedActions =
            [
                AidCrimsonBreath, AidCauterize, AidHorridRoar, AidOrbSmall, AidOrbLarge,
                AidFrostBreath, AidDryIce, AidThunderstorm, AidAkhMorn, AidAkhMornRepeat,
                AidEarthshaker, AidExaflareFirst, AidExaflareRest,
                AidAkhRhaiVisual, AidAkhRhaiSpawn, AidAkhRhaiPulse,
                AidFirstSpin, AidFirstFlip, AidSecondSpin, AidSecondFlip,
                AidAzureWingsOut, AidStygianMawIn, AidCrimsonBreathCross,
                AidProtostarVisual, AidProtostarHit, AidNorthernCross, AidTailEnd, AidRimeWreath
            ];
            for (var i = 0; i < expectedOwnedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedOwnedActions[i]), $"Missing owned action {expectedOwnedActions[i]}");

            uint[] expectedHeadmarkers = [IconEarthshaker, IconAkhMorn, IconDryIce, IconThunderstorm];
            for (var i = 0; i < expectedHeadmarkers.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, expectedHeadmarkers[i]), $"Missing owned headmarker {expectedHeadmarkers[i]}");

            // Adjacent O10S (Savage) action IDs must never leak into O10N.
            uint[] savageForbidden =
            [
                12730u, 12731u, 12732u, 12733u, 12734u, 12735u, 12737u, 12738u, 12740u,
                12750u, 12758u, 12794u, 12797u, 13859u, 13861u, 13866u, 13868u, 13870u, 13873u
            ];
            for (var i = 0; i < savageForbidden.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, savageForbidden[i]), $"Savage ID {savageForbidden[i]} leaked into O10N");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MigratedSimpleAoes_VerifyLuminaDurationsAndOrigins_AndCleaveBaitOwnership()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var bossEdgePos = new Vector2(100f, 70f);
            var dragonfirePos = new Vector2(82f, 96f);
            var roarCastLoc = new Vector2(108f, 106f);
            var decoyCastLoc = new Vector2(115f, 115f);
            var orbSmallPos = new Vector2(90f, 90f);
            var orbLargePos = new Vector2(112f, 92f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidMidgardsormr, bossEdgePos, facingRad: 0f),
                MakeNpc(DragonfireEntityId, OidDragonfire, dragonfirePos, facingRad: MathF.PI * 0.5f),
                MakeNpc(0x4000_0400UL, 0x2449u, orbSmallPos),
                MakeNpc(0x4000_0500UL, 0x2449u, orbLargePos)
            };

            var t0 = Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(100f, 100f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, DragonfireEntityId, AidCrimsonBreath, 10_000L, 0, seq++)
                    {
                        EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidCauterize, 10_000L, 0, seq++)
                    {
                        EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidHorridRoar, 10_000L, 0, seq++)
                    {
                        EffectPositionYalms = new Vector3(roarCastLoc.X, 0f, roarCastLoc.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, 0x4000_0400UL, AidOrbSmall, 10_000L, 0, seq++)
                    {
                        EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, 0x4000_0500UL, AidOrbLarge, 10_000L, 0, seq++)
                    {
                        EffectPositionYalms = new Vector3(decoyCastLoc.X, 0f, decoyCastLoc.Y)
                    }
                ]);

            var matched = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidCrimsonBreath)
                {
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.Equal(dragonfirePos, h.Origin);
                    Assert.Equal(81f, h.Param1, 2);
                    Assert.Equal(2f, h.Param2, 2);
                    Assert.Equal(2.0f, h.EndSec - t0, 2);
                    Assert.True(h.StartSec >= h.EndSec - 0.36f);
                    matched++;
                }
                else if (aid == AidCauterize)
                {
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.Equal(bossEdgePos, h.Origin);
                    Assert.Equal(50f, h.Param1, 2);
                    Assert.Equal(10f, h.Param2, 2);
                    Assert.Equal(4.5f, h.EndSec - t0, 2);
                    Assert.True(h.StartSec >= h.EndSec - 0.36f);
                    matched++;
                }
                else if (aid == AidHorridRoar)
                {
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(roarCastLoc, h.Origin);
                    Assert.Equal(6f, h.Param1, 2);
                    Assert.Equal(3.5f, h.EndSec - t0, 2);
                    Assert.True(h.StartSec >= h.EndSec - 0.36f);
                    matched++;
                }
                else if (aid == AidOrbSmall)
                {
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(orbSmallPos, h.Origin);
                    Assert.Equal(9f, h.Param1, 2);
                    Assert.Equal(2.0f, h.EndSec - t0, 2);
                    Assert.True(h.StartSec >= h.EndSec - 0.36f);
                    matched++;
                }
                else if (aid == AidOrbLarge)
                {
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(orbLargePos, h.Origin);
                    Assert.Equal(12f, h.Param1, 2);
                    Assert.Equal(2.0f, h.EndSec - t0, 2);
                    Assert.True(h.StartSec >= h.EndSec - 0.36f);
                    matched++;
                }
            }
            Assert.Equal(5, matched);

            // CastFinished removes non-delayed casts cleanly.
            Step(module, tracker, sink, 12_100L, ref frameIdx,
                new Vector2(100f, 100f), entities,
                [
                    new CombatEvent(CombatEventKind.CastFinished, DragonfireEntityId, AidCrimsonBreath, 12_100L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidCauterize, 12_100L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidHorridRoar, 12_100L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastFinished, 0x4000_0400UL, AidOrbSmall, 12_100L, 0, seq++),
                    new CombatEvent(CombatEventKind.CastFinished, 0x4000_0500UL, AidOrbLarge, 12_100L, 0, seq++)
                ]);
            Assert.True(sink.Hazards.Length == 0, $"Expected 0 hazards after CastFinished, got {sink.Hazards.Length}");

            // Ancient Dragon (0x244C) cleave targets AllyPlayerId; headmarkers 67 (Dry Ice) and 40 (Earthshaker) emit baits.
            var addPos = new Vector2(105f, 100f);
            Step(module, tracker, sink, 13_000L, ref frameIdx,
                new Vector2(100f, 100f),
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidMidgardsormr, new Vector2(100f, 100f), targetObjectId: AllyPlayerId),
                    MakeNpc(AncientDragonEntityId, OidAncientDragon, addPos, targetObjectId: AllyPlayerId)
                },
                [
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconDryIce, 13_000L, 0, seq++, TargetObjectId: AllyPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconEarthshaker, 13_000L, 0, seq++, TargetObjectId: AllyPlayerId)
                ]);

            var sawCleave = false;
            var sawDryIce = false;
            var sawEarthshaker = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                var meta = sink.HazardMeta[i];
                if (meta.ActionId == AidFrostBreath)
                {
                    sawCleave = true;
                    Assert.Equal(AncientDragonEntityId, h.OwnerEntityId);
                    Assert.Equal(addPos, h.Origin);
                }
                else if (meta.ActionId == AidDryIce)
                {
                    sawDryIce = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(6f, h.Param1, 2);
                }
                else if (meta.ActionId == AidEarthshaker)
                {
                    sawEarthshaker = true;
                    Assert.Equal(HazardKind.Cone, h.Kind);
                    Assert.Equal(60f, h.Param1, 2);
                }
            }
            Assert.True(sawCleave, "Expected Ancient Dragon 13294u cleave on AllyPlayerId");
            Assert.True(sawDryIce, "Expected Dry Ice 13874u bait on AllyPlayerId");
            Assert.True(sawEarthshaker, "Expected Earthshaker 12753u bait on AllyPlayerId");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FlipSpinPrediction_Protostar_AkhRhai_AndResetRun_WorkCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var bossPos = new Vector2(100f, 100f);
            var bossArr = new EntitySnapshot[] { MakeNpc(BossEntityId, OidMidgardsormr, bossPos) };

            // Spin (12743) + Flip (12747) => predicted Stygian Maw Donut (12751, inner=10, outer=40).
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(99.135f, 111.447f), bossArr,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidFirstSpin, 20_000L, 0, seq++)]);
            var tFlip = Step(module, tracker, sink, 21_500L, ref frameIdx, new Vector2(99.135f, 111.447f), bossArr,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidSecondFlip, 21_500L, 0, seq++)]);

            var sawDonut = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidStygianMawIn)
                {
                    sawDonut = true;
                    Assert.Equal(HazardKind.Donut, sink.Hazards[i].Kind);
                    Assert.Equal(40f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(10f, sink.Hazards[i].Param2, 2);
                    Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.36f);
                }
            }
            Assert.True(sawDonut, "Expected predicted Stygian Maw (12751u) Donut");

            var domain = WalkableDomain.FromArena(sink.ArenaBounds);
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
            var player = SolverPlayerState.Standing(new Vector2(99.135f, 111.447f), 6.0f);
            var res = solver.Solve(ws, in domain, sink.Hazards, GoalSpec.None(), in player, tFlip, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
            Assert.True(Vector2.Distance(res.TargetPoint, bossPos) <= 9.8f);

            // Protostar visual (12739) emits Raidwide hint for 12757, and Akh Rhai (13872/13860) emits persistent r=4 puddle.
            var puddlePos = new Vector2(85.8f, 98.65f);
            var tPuddle = Step(module, tracker, sink, 23_000L, ref frameIdx, new Vector2(99.135f, 111.447f), bossArr,
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidProtostarVisual, 23_000L, 0, seq++),
                    new CombatEvent(CombatEventKind.ActionEffect, 0x4000_0600UL, AidAkhRhaiSpawn, 23_000L, 0, seq++)
                    {
                        EffectPositionYalms = new Vector3(puddlePos.X, 0f, puddlePos.Y)
                    }
                ]);

            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidProtostarHit));
            var sawPuddle = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidAkhRhaiPulse)
                {
                    sawPuddle = true;
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(puddlePos, sink.Hazards[i].Origin);
                    Assert.Equal(4f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(tPuddle, sink.Hazards[i].StartSec, 2);
                }
            }
            Assert.True(sawPuddle, "Expected Akh Rhai (13860u) persistent puddle");

            // ResetRun clears all active hazards and hints cleanly.
            module.ResetRun();
            Step(module, tracker, sink, 24_000L, ref frameIdx, new Vector2(100f, 100f), bossArr, Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.Length == 0, $"Expected 0 hazards after ResetRun, got {sink.Hazards.Length}");
            Assert.Null(sink.NextRaidwideInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
