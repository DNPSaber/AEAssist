using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for The Windward Wilds Normal (t06arkveld, Territory 1300, CFC 1043):
/// verifies arena metadata, full three-bucket ownership across all 18 migrated SimpleAoeComponents,
/// 6 raidwide hints, custom mechanics and 4 headmarkers, explicit CN Lumina durations and SourceActor
/// origins (no 4.0s default truncation), and clean ResetRun teardown.
/// </summary>
public sealed class T06ArkveldMechanicsTests
{
    private const uint TerritoryId = 1300u;
    private const uint BossDataId = 0x48E2u;

    private const uint AidSteeltail1 = 44804u;
    private const uint AidSteeltail2 = 45064u;
    private const uint AidOuroblade1 = 43849u;
    private const uint AidOuroblade2 = 43851u;
    private const uint AidOuroblade3 = 45061u;
    private const uint AidOuroblade4 = 45063u;
    private const uint AidRadianceCleave1 = 43832u;
    private const uint AidRadianceCleave2 = 43833u;
    private const uint AidRadianceCleave3 = 45056u;
    private const uint AidRadianceCleave4 = 45059u;
    private const uint AidChainblade1 = 43830u;
    private const uint AidChainblade2 = 43831u;
    private const uint AidChainblade3 = 45050u;
    private const uint AidChainblade4 = 45051u;
    private const uint AidChainblade5 = 45054u;
    private const uint AidChainblade6 = 45055u;
    private const uint AidChainblade7 = 45057u;
    private const uint AidChainblade8 = 45058u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t06arkveld_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t06arkveld", "scripts", "T06arkveldEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t06arkveld script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeBoss(Vector3 pos, float facingRad = 0f) => new(
        ObjectId: BossEntityId,
        DataId: BossDataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: pos,
        HitboxRadiusYalms: 5f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 10_000_000u,
        MaxHp: 10_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc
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
    public void OwnedIds_AndArenaBounds_CoverAllMigratedSimpleAoesAndRaidwides()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            Assert.Equal("t06arkveld", module.DutyKey);
            Assert.Equal(TerritoryId, module.TerritoryId);

            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Circle, bounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), bounds.Center);
            Assert.Equal(20f, bounds.Param1);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            EntitySnapshot[] entities = [MakeBoss(new Vector3(100f, 0f, 100f))];
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 108f), entities, Array.Empty<CombatEvent>());

            var ownedActions = sink.EngineOwnedActionIds;
            uint[] expectedActions =
            [
                AidSteeltail1, AidSteeltail2,
                AidOuroblade1, AidOuroblade2, AidOuroblade3, AidOuroblade4,
                AidRadianceCleave1, AidRadianceCleave2, AidRadianceCleave3, AidRadianceCleave4,
                AidChainblade1, AidChainblade2, AidChainblade3, AidChainblade4,
                AidChainblade5, AidChainblade6, AidChainblade7, AidChainblade8,
                43869u, 43870u, 44790u, 44791u, 43886u, 45201u,
                45046u, 45048u, 43875u, 43873u,
                43876u, 43877u, 43878u,
                43879u, 43880u, 43881u, 43882u,
                43841u, 43842u, 43843u, 45075u, 43844u, 43845u, 43846u, 43847u,
                43852u, 43853u, 43854u, 43855u, 43856u,
                43860u, 43861u, 43857u, 43858u, 44807u, 44808u,
                44811u, 43866u
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(ownedActions, expectedActions[i]), $"Missing owned action {expectedActions[i]}");

            var ownedIcons = sink.EngineOwnedHeadmarkerIds;
            uint[] expectedIcons = [501u, 502u, 100u, 101u];
            for (var i = 0; i < expectedIcons.Length; i++)
                Assert.True(ContainsId(ownedIcons, expectedIcons[i]), $"Missing owned headmarker {expectedIcons[i]}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MigratedSimpleAoes_UseLuminaDurationsAndSourceActorOrigin_AndResetCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var bossPos = new Vector3(95f, 0f, 92f);
            var decoyCastLoc = new Vector3(115f, 0f, 114f);
            EntitySnapshot[] entities = [MakeBoss(bossPos)];

            // 1. Wyvern's Radiance Cleave (43832u): 7.2s, SourceActor origin (not decoyCastLoc).
            var t0 = Step(module, tracker, sink, 50_000L, ref frameIdx, new Vector2(100f, 105f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidRadianceCleave1, 50_000L, (ushort)1, 1UL)
                {
                    EffectPositionYalms = decoyCastLoc
                }
            ]);
            var cleaveIdx = FindHazardByAction(sink, AidRadianceCleave1);
            Assert.True(cleaveIdx >= 0);
            Assert.Equal(HazardKind.Rect, sink.Hazards[cleaveIdx].Kind);
            Assert.Equal(new Vector2(decoyCastLoc.X, decoyCastLoc.Z), sink.Hazards[cleaveIdx].Origin);
            Assert.Equal(80f, sink.Hazards[cleaveIdx].Param1);
            Assert.Equal(14f, sink.Hazards[cleaveIdx].Param2);
            Assert.InRange(sink.Hazards[cleaveIdx].EndSec - t0, 7.0f, 7.4f);

            // Still active past old 4.0s default truncation.
            Step(module, tracker, sink, 56_000L, ref frameIdx, new Vector2(100f, 105f), entities, Array.Empty<CombatEvent>());
            Assert.True(FindHazardByAction(sink, AidRadianceCleave1) >= 0);
            Step(module, tracker, sink, 56_100L, ref frameIdx, new Vector2(100f, 105f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidRadianceCleave1, 56_100L, (ushort)1, 2UL)]);
            Assert.True(FindHazardByAction(sink, AidRadianceCleave1) < 0);

            // 2. Ouroblade (43849u: 7.0s cone) + Chainblade (43831u: 6.6s rect) + Steeltail (45064u: 3.0s rect).
            var t1 = Step(module, tracker, sink, 70_000L, ref frameIdx, new Vector2(100f, 105f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidOuroblade1, 70_000L, (ushort)1, 3UL) { EffectPositionYalms = decoyCastLoc },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidChainblade2, 70_000L, (ushort)2, 4UL) { EffectPositionYalms = decoyCastLoc },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSteeltail2, 70_000L, (ushort)3, 5UL) { EffectPositionYalms = decoyCastLoc }
            ]);
            var ouroIdx = FindHazardByAction(sink, AidOuroblade1);
            var chainIdx = FindHazardByAction(sink, AidChainblade2);
            var tailIdx = FindHazardByAction(sink, AidSteeltail2);
            Assert.True(ouroIdx >= 0 && chainIdx >= 0 && tailIdx >= 0);
            Assert.Equal(new Vector2(decoyCastLoc.X, decoyCastLoc.Z), sink.Hazards[ouroIdx].Origin);
            Assert.InRange(sink.Hazards[ouroIdx].EndSec - t1, 6.8f, 7.2f);
            Assert.Equal(new Vector2(decoyCastLoc.X, decoyCastLoc.Z), sink.Hazards[chainIdx].Origin);
            Assert.InRange(sink.Hazards[chainIdx].EndSec - t1, 6.4f, 6.8f);
            Assert.Equal(new Vector2(decoyCastLoc.X, decoyCastLoc.Z), sink.Hazards[tailIdx].Origin);
            Assert.InRange(sink.Hazards[tailIdx].EndSec - t1, 2.8f, 3.2f);

            // 3. ResetRun clears all active hazards cleanly.
            module.ResetRun();
            Step(module, tracker, sink, 70_100L, ref frameIdx, new Vector2(100f, 105f), entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
