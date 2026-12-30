using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Full-pipeline tests for AAC Heavyweight M1 Normal (m09nvampfatale, Territory 1320):
/// verifies three-bucket ownership (actions including Mitigation 45885 and all 6 headmarkers),
/// non-ownership of Omen 188 auto-sensed action (47570), zero M9S-only ID leaks,
/// headmarker-paired spreads/stacks/tankbusters, Brutal Rain 4-hit stack lifecycle,
/// and StageFloor MapEffect transitions.
/// </summary>
public sealed class M09NVampFataleMechanicsTests
{
    private const uint TerritoryM09N = 1320u;
    private const uint OidVampFatale = 0x4ADCu;
    private const uint OidCoffinmaker = 0x4ADDu;

    private const uint AidSadisticScreechCast = 45875u;
    private const uint AidSadisticScreechResolve = 45876u;
    private const uint AidDeadWakeAoe = 45877u;
    private const uint AidGravegrazerWide = 45881u;
    private const uint AidGravegrazerNarrow = 45882u;
    private const uint AidBarbedBurst = 45885u;
    private const uint AidCrowdKillCast = 45886u;
    private const uint AidCrowdKillResolve = 45887u;
    private const uint AidFinaleFataleResolve1 = 45890u;
    private const uint AidFinaleFataleResolve2 = 45891u;
    private const uint AidInsatiableThirstResolve = 45893u;
    private const uint AidAetherlettingCast = 45895u;
    private const uint AidAetherlettingSpread = 45896u;
    private const uint AidVampStompCast = 45898u;
    private const uint AidHardcoreCast = 45914u;
    private const uint AidHardcoreSmall = 45915u;
    private const uint AidHardcoreBig = 45916u;
    private const uint AidBrutalRainCast = 45917u;
    private const uint AidBrutalRainResolve = 45920u;
    private const uint AidFlayingFryCast = 45922u;
    private const uint AidFlayingFrySpread = 45923u;
    private const uint AidPenetratingPitchCast = 45924u;
    private const uint AidPenetratingPitchStack = 45925u;
    private const uint AidCoffinDeadWakeCast = 46853u;
    private const uint AidCoffinfillerCast = 46854u;
    private const uint AidHalfMoonVisual1 = 48823u;
    private const uint AidAutoSensedOmen188 = 47570u;

    private const uint IconBrutalRain = 305u;
    private const uint IconHardcoreSmall = 344u;
    private const uint IconFlayingFry = 376u;
    private const uint IconHardcoreBig = 649u;
    private const uint IconAetherletting = 655u;
    private const uint IconPenetratingPitch = 656u;

    private const uint MapEffectStateShow = 0x00020001u;
    private const uint MapEffectStateReset = 0x00080004u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyId = 0x1000_0002UL;
    private const ulong BossId = 0x4000_0100UL;
    private const ulong CoffinId = 0x4000_0101UL;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("AEAssist4.sln not found.");
    }

    private static EncounterScriptLoadResult LoadScript(out string tempDir)
    {
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_m09n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "m09nvampfatale", "scripts", "M09nvampfataleEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"M09N compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeBoss(ulong id, uint dataId, Vector2 posXZ) => new(
        id, dataId, CombatEntityCategory.Hostile, new Vector3(posXZ.X, 0f, posXZ.Y), 3f, 0f,
        false, false, null, null, true, true, false, true, 10_000_000u, 10_000_000u, 0u, 0u, null)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static EntitySnapshot MakePlayerEntity(ulong id, Vector2 posXZ) => new(
        id, 0u, CombatEntityCategory.PartyMember, new Vector3(posXZ.X, 0f, posXZ.Y), 0.5f, 0f,
        false, false, null, null, true, false, false, true, 150_000u, 150_000u, 10_000u, 10_000u, null)
    {
        ObjectKind = EntityObjectKind.Player
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryM09N, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 100, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                150_000u, 150_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(selfXZ.X, 0f, selfXZ.Y) },
                new(1, AllyId, JobId.WhiteMage, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Healer, PositionYalms = new Vector3(108f, 0f, 100f) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(
                Math.Max(0L, nowMs - 16L),
                nowMs,
                new EventLoss(EventLossKind.Complete, null),
                events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void Ownership_RegistersAllVerifiedM09NBuckets_AndLeavesOmen188Open()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            EntitySnapshot[] entities =
            [
                MakePlayerEntity(SelfPlayerId, new Vector2(100f, 104f)),
                MakePlayerEntity(AllyId, new Vector2(108f, 100f)),
                MakeBoss(BossId, OidVampFatale, new Vector2(100f, 100f))
            ];

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 104f), entities, Array.Empty<CombatEvent>());

            Assert.True(sink.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);
            Assert.Equal(20f, sink.ArenaBounds.Param2, 2);

            // Mitigation 45885 must be explicitly owned, along with resolve and shell IDs.
            uint[] requiredOwnedActions =
            [
                AidSadisticScreechCast, AidSadisticScreechResolve, AidDeadWakeAoe,
                AidGravegrazerWide, AidGravegrazerNarrow, AidBarbedBurst,
                AidCrowdKillCast, AidCrowdKillResolve, AidFinaleFataleResolve1, AidFinaleFataleResolve2,
                AidInsatiableThirstResolve, AidAetherlettingCast, AidAetherlettingSpread,
                AidVampStompCast, AidHardcoreCast, AidHardcoreSmall, AidHardcoreBig,
                AidBrutalRainCast, AidBrutalRainResolve, AidFlayingFryCast, AidFlayingFrySpread,
                AidPenetratingPitchCast, AidPenetratingPitchStack,
                AidCoffinDeadWakeCast, AidCoffinfillerCast, AidHalfMoonVisual1
            ];
            for (var i = 0; i < requiredOwnedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, requiredOwnedActions[i]), $"Missing owned action {requiredOwnedActions[i]}");

            // All 6 verified headmarkers must be owned.
            uint[] requiredIcons = [IconBrutalRain, IconHardcoreSmall, IconFlayingFry, IconHardcoreBig, IconAetherletting, IconPenetratingPitch];
            for (var i = 0; i < requiredIcons.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, requiredIcons[i]), $"Missing owned icon {requiredIcons[i]}");

            // Deliberately left open for AutoHazardSensor (Omen 188).
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidAutoSensedOmen188));

            // Zero M9S-only tethers/actions leaked.
            Assert.False(ContainsId(sink.EngineOwnedTetherIds, 353u));
            Assert.False(ContainsId(sink.EngineOwnedTetherIds, 354u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 46857u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 47235u));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void HeadmarkerPairedSpreadsAndTankbusters_EmitWithHitboxClearanceAndClear()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            EntitySnapshot[] entities =
            [
                MakePlayerEntity(SelfPlayerId, new Vector2(100f, 100f)),
                MakePlayerEntity(AllyId, new Vector2(108f, 100f)),
                MakeBoss(BossId, OidVampFatale, new Vector2(100f, 95f))
            ];

            // Aetherletting spread (6f + 0.5f player hitbox) + Hardcore big tankbuster (15f + 0.5f).
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossId, AidAetherlettingSpread, 20_000L, 1, 1UL, TargetObjectId: AllyId, AuxiliaryValue: 5000u),
                new CombatEvent(CombatEventKind.CastStarted, BossId, AidHardcoreBig, 20_000L, 2, 2UL, TargetObjectId: AllyId, AuxiliaryValue: 5000u)
            ]);

            var foundAether = false;
            var foundHardcoreBig = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidAetherlettingSpread && sink.Hazards[i].Kind == HazardKind.Circle)
                {
                    foundAether = true;
                    Assert.Equal(6.5f, sink.Hazards[i].Param1, 2);
                }
                if (sink.HazardMeta[i].ActionId == AidHardcoreBig && sink.Hazards[i].Kind == HazardKind.Circle)
                {
                    foundHardcoreBig = true;
                    Assert.Equal(15.5f, sink.Hazards[i].Param1, 2);
                }
            }
            Assert.True(foundAether);
            Assert.True(foundHardcoreBig);

            Step(module, tracker, sink, 25_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossId, AidAetherlettingSpread, 25_000L, 1, 3UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.CastFinished, BossId, AidHardcoreBig, 25_000L, 2, 4UL, TargetObjectId: AllyId)
            ]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BrutalRain_Icon305_EmitsGatherGoal_AndClearsAfterFourHits()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            EntitySnapshot[] entities =
            [
                MakePlayerEntity(SelfPlayerId, new Vector2(100f, 100f)),
                MakePlayerEntity(AllyId, new Vector2(108f, 100f)),
                MakeBoss(BossId, OidVampFatale, new Vector2(100f, 95f))
            ];

            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, BossId, IconBrutalRain, 30_000L, 1, 1UL, TargetObjectId: AllyId)
            ]);

            Assert.True(sink.HasGoal);
            Assert.Equal(108f, sink.Goal.TargetPosition.X, 1);
            Assert.Equal(100f, sink.Goal.TargetPosition.Y, 1);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, 2);

            // Hits 1..3 keep the multi-hit stack alive.
            for (var hit = 1; hit <= 3; hit++)
            {
                Step(module, tracker, sink, 30_000L + hit * 1000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossId, AidBrutalRainResolve, 30_000L + hit * 1000L, 1, (ulong)(hit + 1), TargetObjectId: AllyId)
                ]);
                Assert.True(sink.HasGoal, $"Expected Brutal Rain stack goal to remain active after hit {hit}/4");
            }

            // Hit 4 clears it cleanly.
            Step(module, tracker, sink, 34_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossId, AidBrutalRainResolve, 34_000L, 1, 5UL, TargetObjectId: AllyId)
            ]);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void StageFloor_ScreechAndMapEffects_TransitionAndResetArena()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            EntitySnapshot[] entities =
            [
                MakePlayerEntity(SelfPlayerId, new Vector2(100f, 100f)),
                MakeBoss(BossId, OidVampFatale, new Vector2(100f, 95f)),
                MakeBoss(CoffinId, OidCoffinmaker, new Vector2(100f, 80f))
            ];

            // Sadistic Screech emits 2 delayed side rects (x=85, x=115).
            Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossId, AidSadisticScreechCast, 40_000L, 1, 1UL, AuxiliaryValue: 5000u)
            ]);
            var screechRects = 0;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidSadisticScreechCast && sink.Hazards[i].Kind == HazardKind.Rect)
                    screechRects++;
            }
            Assert.Equal(2, screechRects);

            // MapEffect index 0 state 0x00020001 switches to narrow strip (hw=10, hl=20).
            Step(module, tracker, sink, 45_800L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.MapEffect, 0UL, MapEffectStateShow, 45_800L, 1, 2UL, AuxiliaryValue: 0u)
            ]);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(10f, sink.ArenaBounds.Param1, 2);
            Assert.Equal(20f, sink.ArenaBounds.Param2, 2);
            Assert.Equal(0, sink.Hazards.Length);

            // Dead Wake CastFinished shrinks strip by 5y (hl=15).
            Step(module, tracker, sink, 50_000L, ref frameIdx, new Vector2(100f, 105f), entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, CoffinId, AidDeadWakeAoe, 50_000L, 1, 3UL)
            ]);
            Assert.Equal(10f, sink.ArenaBounds.Param1, 2);
            Assert.Equal(15f, sink.ArenaBounds.Param2, 2);

            // MapEffect index 0x10 state 0x00020001 switches to circle (r=20).
            Step(module, tracker, sink, 55_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.MapEffect, 0UL, MapEffectStateShow, 55_000L, 1, 4UL, AuxiliaryValue: 0x10u)
            ]);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);

            // Reset restores base 20x20 rect.
            Step(module, tracker, sink, 60_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.MapEffect, 0UL, MapEffectStateReset, 60_000L, 1, 5UL, AuxiliaryValue: 0u)
            ]);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);
            Assert.Equal(20f, sink.ArenaBounds.Param2, 2);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
