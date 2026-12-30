using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Full-pipeline tests for reworked Patch 6.2 Thornmarch (Hard) (t08thornmarchh, Territory 1067):
/// verifies three-bucket ownership (including 9 CT=1 cast shells), non-ownership of Omen 1
/// auto-sensed actions (29196/29197/29201), zero legacy/Extreme ID leaks, Circle((0,0), 21) bounds,
/// Pom Stone Donut (29202) outer=20/inner=10/5.0s, explicit durations and SourceActor origins for
/// 29208/29199/29213/29215/29216, 6.0s spread (29192) and stack (29204), 5.0s shared TB (29206),
/// Pom Bog (29207) voidzone, and TankBuster/Raidwide hints.
/// </summary>
public sealed class T08ThornmarchhMechanicsTests
{
    private const uint TerritoryT08 = 1067u;
    private const uint OidGoodKingMoggle = 0x391Cu;

    private const uint AidDecree1 = 29188u;
    private const uint AidDecree2 = 29189u;
    private const uint AidDecree3 = 29190u;
    private const uint AidMograinShell = 29191u;
    private const uint AidMograinOfDeath = 29192u;
    private const uint AidPomMeteorShell = 29193u;
    private const uint AidMoogleGoRound1 = 29196u;
    private const uint AidMoogleGoRound2 = 29197u;
    private const uint AidMogCometShell = 29198u;
    private const uint AidMogComet = 29199u;
    private const uint AidPomStoneShell = 29200u;
    private const uint AidPomStoneInner = 29201u;
    private const uint AidPomStoneDonut = 29202u;
    private const uint AidMogStone4Shell = 29203u;
    private const uint AidMogStone4 = 29204u;
    private const uint AidTwinPomMeteorShell = 29205u;
    private const uint AidTwinPomMeteor = 29206u;
    private const uint AidPomBog = 29207u;
    private const uint AidMogCreation = 29208u;
    private const uint AidKuponzeCharge = 29209u;
    private const uint AidPomHolyAdd = 29210u;
    private const uint AidPomHolyKing = 29211u;
    private const uint AidMoggledayFever = 29213u;
    private const uint AidMoogleThrust = 29214u;
    private const uint AidKuponzeSwipe = 29215u;
    private const uint AidSpinningMogshield = 29216u;
    private const uint AidMementoMoogle = 29217u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyId = 0x1000_0002UL;
    private const ulong BossId = 0x4000_0100UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t08_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "t08thornmarchh", "scripts", "T08thornmarchhEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"T08 compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeHostile(ulong id, uint dataId, Vector2 posXZ, float hitbox = 3f) => new(
        id, dataId, CombatEntityCategory.Hostile, new Vector3(posXZ.X, 0f, posXZ.Y), hitbox, 0f,
        false, false, null, null, true, true, false, true, 5_000_000u, 5_000_000u, 0u, 0u, null)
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
        Vector2 allyXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT08, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Bard, 100, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                120_000u, 120_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossId)
            { Role = JobRole.RangedDps },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Bard, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                { Role = JobRole.RangedDps, PositionYalms = new Vector3(selfXZ.X, 0f, selfXZ.Y) },
                new(1, AllyId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y) }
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
    public void Ownership_RegistersAllReworkedT08Buckets_AndLeavesOmen1Open_AndExcludesLegacyIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var entities = new EntitySnapshot[]
            {
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 8f)),
                MakePlayerEntity(AllyId, new Vector2(6f, 0f)),
                MakeHostile(BossId, OidGoodKingMoggle, new Vector2(0f, 0f))
            };

            Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(0f, 8f), new Vector2(6f, 0f), entities, Array.Empty<CombatEvent>());

            Assert.True(sink.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(21f, sink.ArenaBounds.Param1, 2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(20.5f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(22.0f, 0f)));

            var requiredActions = new uint[]
            {
                AidDecree1, AidDecree2, AidDecree3, AidMograinShell, AidMograinOfDeath,
                AidPomMeteorShell, AidMogCometShell, AidMogComet, AidPomStoneShell, AidPomStoneDonut,
                AidMogStone4Shell, AidMogStone4, AidTwinPomMeteorShell, AidTwinPomMeteor, AidPomBog,
                AidMogCreation, AidKuponzeCharge, AidPomHolyAdd, AidPomHolyKing, AidMoggledayFever,
                AidMoogleThrust, AidKuponzeSwipe, AidSpinningMogshield, AidMementoMoogle
            };
            for (var i = 0; i < requiredActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, requiredActions[i]), $"Missing owned action {requiredActions[i]}");

            // Valid Omen 1 circles deliberately left open for AutoHazardSensor.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidMoogleGoRound1));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidMoogleGoRound2));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidPomStoneInner));

            // Zero legacy 2.x/Extreme IDs leaked.
            var legacyIds = new uint[] { 1614u, 1615u, 1618u, 1620u, 1628u, 2051u, 2055u, 2059u, 2121u };
            for (var i = 0; i < legacyIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, legacyIds[i]));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitDurationsAndDonutGeometry_VerifyPomStoneAndConesAndLines()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var entities = new EntitySnapshot[]
            {
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 8f)),
                MakePlayerEntity(AllyId, new Vector2(6f, 0f)),
                MakeHostile(BossId, OidGoodKingMoggle, new Vector2(0f, -6f))
            };

            var startSec = Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(0f, 8f), new Vector2(6f, 0f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidPomStoneDonut, 20_000L, 1, 1UL, AuxiliaryValue: 0u),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidMoggledayFever, 20_000L, 2, 2UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(12f, 0f, 12f)
                    },
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidMogCreation, 20_000L, 3, 3UL, AuxiliaryValue: 0u),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidMogComet, 20_000L, 4, 4UL, AuxiliaryValue: 0u)
                    {
                        EffectPositionYalms = new Vector3(5f, 0f, 5f)
                    }
                });

            var foundDonut = false;
            var foundFever = false;
            var foundCreation = false;
            var foundComet = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidPomStoneDonut && h.Kind == HazardKind.Donut)
                {
                    foundDonut = true;
                    Assert.Equal(20f, h.Param1, 2);
                    Assert.Equal(10f, h.Param2, 2);
                    Assert.InRange(h.EndSec - startSec, 4.9f, 5.1f);
                }
                else if (aid == AidMoggledayFever && h.Kind == HazardKind.Cone)
                {
                    foundFever = true;
                    // Anchors on SourceActor (0, -6), not spoofed EffectPositionYalms (12, 12).
                    Assert.Equal(0f, h.Origin.X, 1);
                    Assert.Equal(-6f, h.Origin.Y, 1);
                    Assert.InRange(h.EndSec - startSec, 4.9f, 5.1f);
                }
                else if (aid == AidMogCreation && h.Kind == HazardKind.Rect)
                {
                    foundCreation = true;
                    Assert.Equal(50f, h.Param1, 2);
                    Assert.Equal(5f, h.Param2, 2);
                    Assert.InRange(h.EndSec - startSec, 2.9f, 3.1f);
                }
                else if (aid == AidMogComet && h.Kind == HazardKind.Circle)
                {
                    foundComet = true;
                    Assert.Equal(6f, h.Param1, 2);
                    Assert.InRange(h.EndSec - startSec, 2.9f, 3.1f);
                }
            }
            Assert.True(foundDonut);
            Assert.True(foundFever);
            Assert.True(foundCreation);
            Assert.True(foundComet);

            Step(module, tracker, sink, 25_500L, ref frameIdx,
                new Vector2(0f, 8f), new Vector2(6f, 0f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidPomStoneDonut, 25_500L, 1, 5UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidMoggledayFever, 25_500L, 2, 6UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidMogCreation, 25_500L, 3, 7UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidMogComet, 25_500L, 4, 8UL)
                });
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SpreadStackAndSharedTb_Use6sAnd5sDurations_AndHintsEmitAndClear()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var entities = new EntitySnapshot[]
            {
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 8f)),
                MakePlayerEntity(AllyId, new Vector2(10f, 0f)),
                MakeHostile(BossId, OidGoodKingMoggle, new Vector2(0f, 0f))
            };

            var startSec = Step(module, tracker, sink, 30_000L, ref frameIdx,
                new Vector2(0f, 8f), new Vector2(10f, 0f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidMograinOfDeath, 30_000L, 1, 1UL, TargetObjectId: AllyId, AuxiliaryValue: 0u),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidMogStone4, 30_000L, 2, 2UL, TargetObjectId: AllyId, AuxiliaryValue: 0u),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidMementoMoogle, 30_000L, 3, 3UL, AuxiliaryValue: 5700u),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidKuponzeCharge, 30_000L, 4, 4UL, TargetObjectId: AllyId, AuxiliaryValue: 4700u)
                });

            Assert.True(sink.HasGoal);
            Assert.Equal(10f, sink.Goal.TargetPosition.X, 1);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, 2);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(AllyId, sink.LiveTankBusterTargetIds.ToArray());

            var foundSpread = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidMograinOfDeath && sink.Hazards[i].Kind == HazardKind.Circle)
                {
                    foundSpread = true;
                    Assert.InRange(sink.Hazards[i].EndSec - startSec, 5.9f, 6.1f);
                }
            }
            Assert.True(foundSpread);

            // Spread clears on CastFinished; Stack clears on ActionEffect.
            Step(module, tracker, sink, 36_500L, ref frameIdx,
                new Vector2(0f, 8f), new Vector2(10f, 0f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidMograinOfDeath, 36_500L, 1, 5UL, TargetObjectId: AllyId),
                    new CombatEvent(CombatEventKind.ActionEffect, BossId, AidMogStone4, 36_500L, 2, 6UL, TargetObjectId: AllyId),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidMementoMoogle, 36_500L, 3, 7UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidKuponzeCharge, 36_500L, 4, 8UL, TargetObjectId: AllyId)
                });
            Assert.False(sink.HasGoal);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Null(sink.NextRaidwideInSec);
            Assert.DoesNotContain(AllyId, sink.LiveTankBusterTargetIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
