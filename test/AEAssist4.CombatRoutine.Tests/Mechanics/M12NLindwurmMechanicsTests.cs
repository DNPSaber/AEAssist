using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for AAC Heavyweight M4 Normal (m12nlindwurm, Territory 1326, CFC 1074):
/// verifies arena bounds, complete action/headmarker ownership (with 47557 left unowned),
/// explicit Lumina SimpleAoeComponent durations and origins (no 4.0s truncation, ta=false -> SourceActor),
/// Visceral Burst tankbuster classification (46226/46227/HM 344), CellExplosionSpread (HM 139 -> 48371),
/// and clean ResetRun teardown.
/// </summary>
public sealed class M12NLindwurmMechanicsTests
{
    private const uint TerritoryId = 1326u;
    private const uint BossDataId = 0x4AF7u; // 19191 Lindwurm (Normal)
    private const uint HelperDataId = 19193u;

    private const uint AidBloodshedLeft = 46181u;
    private const uint AidBloodshedRight = 46182u;
    private const uint AidRavenousReach = 46189u;
    private const uint AidBurst = 46191u;
    private const uint AidSkinsplitter = 46195u;
    private const uint AidCoilVisual = 46198u;
    private const uint AidConstrictor = 46199u;
    private const uint AidGrandEntranceSrc = 46202u;
    private const uint AidGrandEntranceLoc = 46203u;
    private const uint AidBringDownHouse = 46205u;
    private const uint AidSplitScourge = 46207u;
    private const uint AidVenomousScourge = 46208u;
    private const uint AidDramaticLysisInstant = 46211u;
    private const uint AidFourthWallFusion = 46212u;
    private const uint AidHemorrhagicProj = 46213u;
    private const uint AidVisceralBurstCast = 46226u;
    private const uint AidVisceralBurstHit = 46227u;
    private const uint AidTheFixer = 46228u;
    private const uint AidSkinsplitterRing = 46396u;
    private const uint AidSerpentineScourge = 47547u;
    private const uint AidSplattershedB = 47549u;
    private const uint AidSplattershedA = 47552u;
    private const uint AidSplattershedResolve = 47557u;
    private const uint AidMindlessFlesh1 = 48090u;
    private const uint AidMindlessFlesh2 = 48091u;
    private const uint AidMindlessFlesh3 = 48092u;
    private const uint AidMindlessFlesh4 = 48093u;
    private const uint AidMindlessFlesh5 = 48094u;
    private const uint AidMindlessFleshWide = 48095u;
    private const uint AidSplattershedLate = 48096u;
    private const uint AidSplattershedLateHit = 48097u;
    private const uint AidDramaticLysisCast = 48371u;

    private const uint IconStack = 93u;
    private const uint IconCellExplosion = 139u;
    private const uint IconVisceralBurstTb = 344u;
    private const uint IconDirectedFacing = 354u;
    private const uint IconVenomousSpread = 376u;
    private const uint IconForcedMarchWave = 654u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong HelperEntityId = 0x4000_0101UL;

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

    private static EncounterScriptLoadResult LoadM12NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m12n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "m12nlindwurm", "scripts", "M12nlindwurmEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"m12nlindwurm script compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient cleanup failures.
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

    private static int FindHazardByAction(EncounterMechanicSink sink, uint actionId)
    {
        for (var i = 0; i < sink.HazardMeta.Length; i++)
        {
            if (sink.HazardMeta[i].ActionId == actionId)
                return i;
        }
        return -1;
    }

    private static PlayerSnapshot MakePlayer(Vector2 posXZ) => new(
        ObjectId: SelfPlayerId,
        JobId: JobId.Bard,
        Level: 100,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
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
        Role = JobRole.RangedDps
    };

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Friendly,
        bool isTargetable = false,
        bool isHostile = false,
        float hitboxRadius = 0.5f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null,
        float facingRad = 0f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static float Step(
        EncounterModule module,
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
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Bard, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.RangedDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.DarkKnight, 100, 220_000u, 220_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(112f, 0f, 94f)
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
    public void OwnedIds_AndArenaBounds_MatchVerifiedM12NContract()
    {
        using var loaded = LoadM12NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Rect, bounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), bounds.Center);
            Assert.Equal(20f, bounds.Param1);
            Assert.Equal(15f, bounds.Param2);

            EntitySnapshot[] entities =
            [
                MakeEntity(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f)
            ];
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 106f), entities, Array.Empty<CombatEvent>());

            var ownedActions = sink.EngineOwnedActionIds;
            uint[] expectedActions =
            [
                AidBloodshedLeft, AidBloodshedRight, AidSerpentineScourge, AidBurst,
                AidHemorrhagicProj, AidMindlessFlesh1, AidMindlessFlesh2, AidMindlessFlesh3,
                AidMindlessFlesh4, AidMindlessFlesh5, AidMindlessFleshWide,
                AidGrandEntranceSrc, AidGrandEntranceLoc, AidSplitScourge, AidBringDownHouse,
                AidRavenousReach, AidSkinsplitter, AidCoilVisual, AidConstrictor, AidSkinsplitterRing,
                AidDramaticLysisInstant, AidDramaticLysisCast, AidVenomousScourge, AidFourthWallFusion,
                AidVisceralBurstCast, AidVisceralBurstHit, AidSplattershedA, AidSplattershedB,
                AidSplattershedLate, AidSplattershedLateHit, AidTheFixer
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(ownedActions, expectedActions[i]), $"Missing owned action {expectedActions[i]}");

            // Keep 47557 unowned per LogTriageComponentRegressionTests contract.
            Assert.False(ContainsId(ownedActions, AidSplattershedResolve));

            var ownedIcons = sink.EngineOwnedHeadmarkerIds;
            uint[] expectedIcons =
            [
                IconStack, IconCellExplosion, IconVisceralBurstTb,
                IconDirectedFacing, IconVenomousSpread, IconForcedMarchWave
            ];
            for (var i = 0; i < expectedIcons.Length; i++)
                Assert.True(ContainsId(ownedIcons, expectedIcons[i]), $"Missing owned headmarker {expectedIcons[i]}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_ExplicitDurationsAndOrigins_PreserveLongCastsAndClearOnFinish()
    {
        using var loaded = LoadM12NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var bossPos = new Vector3(100f, 0f, 92f);
            var decoyCastLoc = new Vector3(114f, 0f, 110f);
            var helperPos = new Vector3(88f, 0f, 100f);

            // 1. Mindless Flesh wide (48095u): 16.1s duration, SourceActor origin (not CastLocation).
            EntitySnapshot[] entities =
            [
                MakeEntity(BossEntityId, BossDataId, bossPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeEntity(HelperEntityId, HelperDataId, helperPos, isCasting: false)
            ];
            var t0 = Step(module, tracker, sink, 100_000L, ref frameIdx, new Vector2(100f, 105f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidMindlessFleshWide, 100_000L, 1, 1UL)
                {
                    EffectPositionYalms = decoyCastLoc
                }
            ]);

            var wideIdx = FindHazardByAction(sink, AidMindlessFleshWide);
            Assert.True(wideIdx >= 0);
            Assert.Equal(HazardKind.Rect, sink.Hazards[wideIdx].Kind);
            Assert.Equal(new Vector2(decoyCastLoc.X, decoyCastLoc.Z), sink.Hazards[wideIdx].Origin);
            Assert.Equal(30f, sink.Hazards[wideIdx].Param1);
            Assert.Equal(17.5f, sink.Hazards[wideIdx].Param2);
            Assert.InRange(sink.Hazards[wideIdx].EndSec - t0, 15.9f, 16.3f);

            // Still alive well past the old 4.0s default truncation.
            Step(module, tracker, sink, 110_000L, ref frameIdx, new Vector2(100f, 105f), entities, Array.Empty<CombatEvent>());
            Assert.True(FindHazardByAction(sink, AidMindlessFleshWide) >= 0);

            Step(module, tracker, sink, 110_100L, ref frameIdx, new Vector2(100f, 105f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidMindlessFleshWide, 110_100L, 1, 2UL)]);
            Assert.True(FindHazardByAction(sink, AidMindlessFleshWide) < 0);

            // 2. Ravenous Reach (46189u): 10.6s cone, SourceActor origin.
            var t1 = Step(module, tracker, sink, 120_000L, ref frameIdx, new Vector2(100f, 105f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidRavenousReach, 120_000L, 1, 3UL)
                {
                    EffectPositionYalms = decoyCastLoc
                }
            ]);
            var rrIdx = FindHazardByAction(sink, AidRavenousReach);
            Assert.True(rrIdx >= 0);
            Assert.Equal(HazardKind.Cone, sink.Hazards[rrIdx].Kind);
            Assert.Equal(new Vector2(decoyCastLoc.X, decoyCastLoc.Z), sink.Hazards[rrIdx].Origin);
            Assert.InRange(sink.Hazards[rrIdx].EndSec - t1, 10.4f, 10.8f);

            Step(module, tracker, sink, 128_000L, ref frameIdx, new Vector2(100f, 105f), entities, Array.Empty<CombatEvent>());
            Assert.True(FindHazardByAction(sink, AidRavenousReach) >= 0);
            Step(module, tracker, sink, 128_100L, ref frameIdx, new Vector2(100f, 105f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidRavenousReach, 128_100L, 1, 4UL)]);
            Assert.True(FindHazardByAction(sink, AidRavenousReach) < 0);

            // 3. Burst (46191u, ta=true): CastLocation origin and 2.5s duration.
            var burstLoc = new Vector3(110f, 0f, 104f);
            EntitySnapshot[] burstEntities =
            [
                MakeEntity(BossEntityId, BossDataId, bossPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeEntity(HelperEntityId, HelperDataId, helperPos, isCasting: true, castActionId: AidBurst, castRemainingMs: 2_500L, castTotalMs: 2_500L, castLocation: burstLoc)
            ];
            var t2 = Step(module, tracker, sink, 130_000L, ref frameIdx, new Vector2(100f, 105f), burstEntities,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidBurst, 130_000L, 1, 5UL)
                {
                    EffectPositionYalms = burstLoc
                }
            ]);
            var burstIdx = FindHazardByAction(sink, AidBurst);
            Assert.True(burstIdx >= 0);
            Assert.Equal(HazardKind.Circle, sink.Hazards[burstIdx].Kind);
            Assert.Equal(new Vector2(burstLoc.X, burstLoc.Z), sink.Hazards[burstIdx].Origin);
            Assert.Equal(12f, sink.Hazards[burstIdx].Param1);
            Assert.InRange(sink.Hazards[burstIdx].EndSec - t2, 2.3f, 2.7f);

            // 4. Grand Entrance 46202 (SourceActor, 3.0s) vs 46203 (CastLocation, 3.5s).
            var geEntities = new EntitySnapshot[]
            {
                MakeEntity(BossEntityId, BossDataId, bossPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeEntity(HelperEntityId, HelperDataId, helperPos, isCasting: true, castActionId: AidGrandEntranceLoc, castRemainingMs: 3_500L, castTotalMs: 3_500L, castLocation: decoyCastLoc)
            };
            var t3 = Step(module, tracker, sink, 140_000L, ref frameIdx, new Vector2(100f, 105f), geEntities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGrandEntranceSrc, 140_000L, 1, 6UL)
                {
                    EffectPositionYalms = decoyCastLoc
                },
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidGrandEntranceLoc, 140_000L, 2, 7UL)
                {
                    EffectPositionYalms = decoyCastLoc
                }
            ]);
            var geSrcIdx = FindHazardByAction(sink, AidGrandEntranceSrc);
            var geLocIdx = FindHazardByAction(sink, AidGrandEntranceLoc);
            Assert.True(geSrcIdx >= 0);
            Assert.True(geLocIdx >= 0);
            Assert.Equal(new Vector2(bossPos.X, bossPos.Z), sink.Hazards[geSrcIdx].Origin);
            Assert.InRange(sink.Hazards[geSrcIdx].EndSec - t3, 2.8f, 3.2f);
            Assert.Equal(new Vector2(decoyCastLoc.X, decoyCastLoc.Z), sink.Hazards[geLocIdx].Origin);
            Assert.InRange(sink.Hazards[geLocIdx].EndSec - t3, 3.3f, 3.7f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void VisceralBurst_Headmarkers_AndResetHygiene()
    {
        using var loaded = LoadM12NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var allyPos = new Vector3(112f, 0f, 94f);
            EntitySnapshot[] entities =
            [
                MakeEntity(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeEntity(AllyPlayerId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
            ];

            // 1. Visceral Burst cast (46226) + headmarker (344) on tank ally -> TB hint + DeterministicStatic circle.
            var t0 = Step(module, tracker, sink, 87_500L, ref frameIdx, new Vector2(92f, 104f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidVisceralBurstCast, 87_500L, 1, 1UL, TargetObjectId: AllyPlayerId),
                new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconVisceralBurstTb, 87_500L, 2, 2UL, TargetObjectId: AllyPlayerId)
            ]);
            Assert.True(sink.HasLiveTankBusterTarget(AllyPlayerId, t0));
            var tbIdx = FindHazardByAction(sink, AidVisceralBurstHit);
            Assert.True(tbIdx >= 0);
            Assert.Equal(HazardKind.Circle, sink.Hazards[tbIdx].Kind);
            Assert.Equal(HazardCertainty.DeterministicStatic, sink.Hazards[tbIdx].Certainty);
            Assert.Equal(6f, sink.Hazards[tbIdx].Param1);
            Assert.Equal(new Vector2(allyPos.X, allyPos.Z), sink.Hazards[tbIdx].Origin);

            // Clear on resolve (46227) + cast finish (46226).
            Step(module, tracker, sink, 92_500L, ref frameIdx, new Vector2(92f, 104f), entities,
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidVisceralBurstHit, 92_500L, 1, 3UL, TargetObjectId: AllyPlayerId),
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidVisceralBurstCast, 92_500L, 2, 4UL, TargetObjectId: AllyPlayerId)
            ]);
            Assert.True(FindHazardByAction(sink, AidVisceralBurstHit) < 0);

            // 2. CellExplosionSpread (HM 139) clears on 48371 cast resolve.
            Step(module, tracker, sink, 134_700L, ref frameIdx, new Vector2(92f, 104f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconCellExplosion, 134_700L, 1, 5UL, TargetObjectId: AllyPlayerId)]);
            Assert.True(FindHazardByAction(sink, AidDramaticLysisInstant) >= 0);

            Step(module, tracker, sink, 139_600L, ref frameIdx, new Vector2(92f, 104f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidDramaticLysisCast, 139_600L, 1, 6UL, TargetObjectId: AllyPlayerId)]);
            Assert.True(FindHazardByAction(sink, AidDramaticLysisInstant) < 0);

            // 3. ResetRun wipes any active spread hazard cleanly.
            Step(module, tracker, sink, 150_000L, ref frameIdx, new Vector2(92f, 104f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconCellExplosion, 150_000L, 1, 7UL, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.Hazards.Length > 0);

            module.ResetRun();
            Step(module, tracker, sink, 150_100L, ref frameIdx, new Vector2(92f, 104f), entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
