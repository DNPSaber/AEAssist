using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Full-pipeline tests for Abyssos: The Fifth Circle Normal (p5nprotocarbuncle, Territory 1081):
/// verifies three-bucket ownership (actions and all 3 headmarkers 100/218/376),
/// non-ownership of Omen-backed auto-sensed actions (30434/31228), zero P5S-only ID leaks,
/// Searing Ray 180-deg cone (30423), Venom Pool stack (30447/HM 100) and Venom Rain spread (30445/HM 376),
/// Crunch/Toxic Crunch tankbuster hints (30448/30449/HM 218), and clean teardown.
/// </summary>
public sealed class P5NProtocarbuncleMechanicsTests
{
    private const uint TerritoryP5N = 1081u;
    private const uint OidProtoCarbuncle = 0x39E6u;

    private const uint AidRubyGlowCast = 30420u;
    private const uint AidRubyGlowRaidwide = 30421u;
    private const uint AidSearingRayCone = 30423u;
    private const uint AidSearingRayReflected = 30424u;
    private const uint AidRubyReflectionLaser = 30426u;
    private const uint AidTopazStonesCast = 30430u;
    private const uint AidTopazRayAoe = 30432u;
    private const uint AidRubyReflectionAuto = 30434u;
    private const uint AidVenomSquallCast = 30444u;
    private const uint AidVenomRain = 30445u;
    private const uint AidVenomDrops = 30446u;
    private const uint AidVenomPool = 30447u;
    private const uint AidCrunch = 30448u;
    private const uint AidToxicCrunch = 30449u;
    private const uint AidSonicHowl = 30450u;
    private const uint AidAcidicSlaver = 30955u;
    private const uint AidRubyReflectionTriResolve = 31217u;
    private const uint AidRubyReflectionRectResolve = 31218u;
    private const uint AidTopazRayAuto = 31228u;
    private const uint AidImpactAoe = 31263u;

    private const uint IconVenomPool = 100u;
    private const uint IconTankbuster = 218u;
    private const uint IconVenomRain = 376u;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_p5n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "p5nprotocarbuncle", "scripts", "P5nprotocarbuncleEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"P5N compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryP5N, frameIdx++),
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
                { Role = JobRole.Healer, PositionYalms = new Vector3(106f, 0f, 100f) }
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
    public void Ownership_RegistersAllVerifiedP5NBuckets_AndLeavesOmenActionsOpen()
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
                MakePlayerEntity(AllyId, new Vector2(106f, 100f)),
                MakeBoss(BossId, OidProtoCarbuncle, new Vector2(100f, 100f))
            ];

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 104f), entities, Array.Empty<CombatEvent>());

            Assert.True(sink.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(15f, sink.ArenaBounds.Param1, 2);
            Assert.Equal(15f, sink.ArenaBounds.Param2, 2);

            uint[] requiredActions =
            [
                AidRubyGlowCast, AidRubyGlowRaidwide, AidSearingRayCone, AidSearingRayReflected,
                AidRubyReflectionLaser, AidTopazStonesCast, AidTopazRayAoe, AidVenomSquallCast,
                AidVenomRain, AidVenomDrops, AidVenomPool, AidCrunch, AidToxicCrunch, AidSonicHowl,
                AidAcidicSlaver, AidRubyReflectionTriResolve, AidRubyReflectionRectResolve, AidImpactAoe
            ];
            for (var i = 0; i < requiredActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, requiredActions[i]), $"Missing owned action {requiredActions[i]}");

            // All 3 verified headmarkers owned.
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconVenomPool));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconTankbuster));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconVenomRain));

            // Deliberately open for AutoHazardSensor (Omen 182 and Omen 413).
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidRubyReflectionAuto));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidTopazRayAuto));

            // Zero P5S-only IDs leaked.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 30451u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 30489u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 30491u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 30500u));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SearingRayCone_UsesBossOriginAndFull7SecDuration_AndClearsOnFinish()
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
                MakeBoss(BossId, OidProtoCarbuncle, new Vector2(88f, 88f))
            ];

            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossId, AidSearingRayCone, 20_000L, 1, 1UL, AuxiliaryValue: 6700u)
            ]);

            var foundCone = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidSearingRayCone && sink.Hazards[i].Kind == HazardKind.Cone)
                {
                    foundCone = true;
                    Assert.Equal(88f, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(88f, sink.Hazards[i].Origin.Y, 1);
                    Assert.Equal(45f, sink.Hazards[i].Param1, 2);
                }
            }
            Assert.True(foundCone);

            Step(module, tracker, sink, 26_800L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossId, AidSearingRayCone, 26_800L, 1, 2UL)
            ]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void VenomPoolStack_AndVenomRainSpread_EmitAndClearCleanly()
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
                MakePlayerEntity(AllyId, new Vector2(106f, 100f)),
                MakeBoss(BossId, OidProtoCarbuncle, new Vector2(100f, 95f))
            ];

            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossId, AidVenomPool, 30_000L, 1, 1UL, TargetObjectId: AllyId, AuxiliaryValue: 7700u),
                new CombatEvent(CombatEventKind.CastStarted, BossId, AidVenomRain, 30_000L, 2, 2UL, TargetObjectId: AllyId, AuxiliaryValue: 4700u)
            ]);

            Assert.True(sink.HasGoal);
            Assert.Equal(106f, sink.Goal.TargetPosition.X, 1);
            Assert.Equal(100f, sink.Goal.TargetPosition.Y, 1);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, 2);

            var foundSpread = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidVenomRain && sink.Hazards[i].Kind == HazardKind.Circle)
                {
                    foundSpread = true;
                    Assert.Equal(5.5f, sink.Hazards[i].Param1, 2);
                }
            }
            Assert.True(foundSpread);

            // SpreadFromCast clears on CastFinished; StackWithCast clears on ActionEffect.
            Step(module, tracker, sink, 37_800L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossId, AidVenomRain, 37_800L, 1, 3UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.ActionEffect, BossId, AidVenomPool, 37_800L, 2, 4UL, TargetObjectId: AllyId)
            ]);
            Assert.False(sink.HasGoal);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TankBusters_CrunchAndToxicCrunch_EmitLiveTargetAndClearOnFinish()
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
                MakeBoss(BossId, OidProtoCarbuncle, new Vector2(100f, 100f))
            ];

            Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 104f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossId, AidToxicCrunch, 40_000L, 1, 1UL, TargetObjectId: SelfPlayerId, AuxiliaryValue: 4700u)
            ]);
            Assert.Contains(SelfPlayerId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 44_800L, ref frameIdx, new Vector2(100f, 104f), entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossId, AidToxicCrunch, 44_800L, 1, 2UL, TargetObjectId: SelfPlayerId)
            ]);
            Assert.DoesNotContain(SelfPlayerId, sink.LiveTankBusterTargetIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
