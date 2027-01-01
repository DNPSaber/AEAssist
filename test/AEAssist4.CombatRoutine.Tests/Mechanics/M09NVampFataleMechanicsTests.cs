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
    private const uint AidHalfMoon1 = 45906u;
    private const uint AidHalfMoon2 = 45907u;
    private const uint AidHalfMoon3 = 45908u;
    private const uint AidHalfMoon4 = 45909u;
    private const uint AidHalfMoon5 = 45910u;
    private const uint AidHalfMoon6 = 45911u;
    private const uint AidHalfMoon7 = 45912u;
    private const uint AidHalfMoon8 = 45913u;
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
    private const ulong Helper1Id = 0x4000_0201UL;
    private const ulong Helper2Id = 0x4000_0202UL;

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
                AidCoffinDeadWakeCast, AidCoffinfillerCast, AidHalfMoonVisual1,
                AidHalfMoon1, AidHalfMoon2, AidHalfMoon3, AidHalfMoon4,
                AidHalfMoon5, AidHalfMoon6, AidHalfMoon7, AidHalfMoon8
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

    [Fact]
    public void HalfMoon_Issue491_EmitsFirstCutImmediately_AndPromotesSecondCutImmediatelyAfterFirstFinishes()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var livePlayerXZ = new Vector2(115.72f, 107.33f);

            // 1. 复现 0003.jsonl 圆形场地 (MapEffect index=0x10 state=0x00020001)。
            EntitySnapshot[] baseEntities =
            [
                MakePlayerEntity(SelfPlayerId, livePlayerXZ),
                MakeBoss(BossId, OidVampFatale, new Vector2(99.992f, 99.992f))
            ];
            Step(module, tracker, sink, 380_000L, ref frameIdx, livePlayerXZ, baseEntities,
            [
                new CombatEvent(CombatEventKind.MapEffect, 0UL, MapEffectStateShow, 380_000L, 1, 1UL, AuxiliaryValue: 0x10u)
            ]);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);

            // 2. 复现 t=384,264ms：45912（东半场大刀，4.966s）与 45913（西半场大刀，8.466s）同时起读条。
            var helper1Cast = new EntitySnapshot(
                Helper1Id, 9020u, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 100f), 0.5f, 3.141f,
                false, true, AidHalfMoon7, 4_966L, false, false, false, true, 1u, 1u, 0u, 0u, null)
            {
                ObjectKind = EntityObjectKind.BattleNpc,
                CastLocation = new Vector3(95.995f, 0.137f, 99.992f),
                CastRotation = 1.571f
            };
            var helper2Cast = new EntitySnapshot(
                Helper2Id, 9020u, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 100f), 0.5f, 3.141f,
                false, true, AidHalfMoon8, 8_466L, false, false, false, true, 1u, 1u, 0u, 0u, null)
            {
                ObjectKind = EntityObjectKind.BattleNpc,
                CastLocation = new Vector3(103.99f, 0.137f, 99.992f),
                CastRotation = -1.571f
            };
            EntitySnapshot[] castingEntities =
            [
                MakePlayerEntity(SelfPlayerId, livePlayerXZ),
                MakeBoss(BossId, OidVampFatale, new Vector2(99.992f, 99.992f)),
                helper1Cast,
                helper2Cast
            ];

            Step(module, tracker, sink, 384_264L, ref frameIdx, livePlayerXZ, castingEntities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Helper1Id, AidHalfMoon7, 384_264L, 2, 2UL),
                new CombatEvent(CombatEventKind.CastStarted, Helper2Id, AidHalfMoon8, 384_264L, 2, 3UL)
            ]);

            // 3. 读条后 100ms（剩余 ~4.87s，远早于旧 riskyWithSecondsLeft=2f 门槛）：
            // 第一刀 45912 立刻作为活跃危险发射，第二刀 45913 同步作为 FutureHazard 预告。
            var helper1After100 = helper1Cast with { CastRemainingMs = 4_866L };
            var helper2After100 = helper2Cast with { CastRemainingMs = 8_366L };
            EntitySnapshot[] entitiesAfter100 =
            [
                MakePlayerEntity(SelfPlayerId, livePlayerXZ),
                MakeBoss(BossId, OidVampFatale, new Vector2(99.992f, 99.992f)),
                helper1After100,
                helper2After100
            ];
            var nowSec = Step(module, tracker, sink, 384_364L, ref frameIdx, livePlayerXZ, entitiesAfter100, Array.Empty<CombatEvent>());

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidHalfMoon7, sink.HazardMeta[0].ActionId);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(64f, sink.Hazards[0].Param1, 2);
            Assert.True(sink.Hazards[0].SignedDistance(livePlayerXZ) < 0f);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(90f, 100f)) > 0f);

            Assert.Equal(1, sink.FutureHazards.Length);
            Assert.Equal(AidHalfMoon8 ^ unchecked((uint)Helper2Id), sink.FutureHazards[0].Id);
            Assert.Equal(HazardKind.Cone, sink.FutureHazards[0].Kind);
            Assert.Equal(64f, sink.FutureHazards[0].Param1, 2);
            Assert.True(sink.FutureHazards[0].SignedDistance(new Vector2(90f, 100f)) < 0f);
            Assert.True(sink.FutureHazards[0].SignedDistance(new Vector2(110f, 100f)) > 0f);

            // 验算求解器：在 384.364s（剩余 ~4.87s）下玩家可以从 (115.72, 107.33) 求得可行安全点。
            var solver = new HybridAvoidanceSolver();
            var workspace = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(sink.ArenaBounds);
            var playerState = SolverPlayerState.Standing(livePlayerXZ);
            var solved = solver.Solve(workspace, in domain, sink.Hazards, GoalSpec.None(), in playerState, nowSec: nowSec, config: SolverConfig.CasterTurret);
            Assert.NotEqual(SolveTier.Unavoidable, solved.Tier);
            Assert.True(solved.TargetPoint.X < 95.995f, $"Expected safe point west of 95.995, got X={solved.TargetPoint.X:F2}");

            // 4. 第一刀 45912 CastFinished（389,281ms）后，第二刀 45913（仍剩 ~3.5s）立刻晋升为活跃危险，无空窗期。
            var helper2AfterFirst = helper2Cast with { CastRemainingMs = 3_449L };
            EntitySnapshot[] entitiesAfterFirst =
            [
                MakePlayerEntity(SelfPlayerId, new Vector2(94f, 100f)),
                MakeBoss(BossId, OidVampFatale, new Vector2(99.992f, 99.992f)),
                helper2AfterFirst
            ];
            Step(module, tracker, sink, 389_281L, ref frameIdx, new Vector2(94f, 100f), entitiesAfterFirst,
            [
                new CombatEvent(CombatEventKind.CastFinished, Helper1Id, AidHalfMoon7, 389_281L, 3, 4UL)
            ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidHalfMoon8, sink.HazardMeta[0].ActionId);
            Assert.Equal(0, sink.FutureHazards.Length);

            // 5. 第二刀 45913 CastFinished 后全部清空。
            Step(module, tracker, sink, 392_764L, ref frameIdx, new Vector2(102f, 100f), baseEntities,
            [
                new CombatEvent(CombatEventKind.CastFinished, Helper2Id, AidHalfMoon8, 392_764L, 4, 5UL)
            ]);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.FutureHazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
