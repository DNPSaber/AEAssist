using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Full-pipeline tests for AAC Heavyweight M2 Normal (m10ndaringdevils, Territory 1322):
/// verifies three-bucket ownership (actions, all 11 headmarkers, tethers 372/380/381),
/// non-ownership of Omen-backed auto-sensed actions (46495/46496/47247),
/// Hot Impact (46464/HM 259), Deep Impact (46465/HM 344), Alley-Oop Inferno (46471/HM 660),
/// Xtreme Spectacular beam width 20y (46499) and follow-up raidwides (46555/47049),
/// Hot Aerial tower (46476), and clean teardown on EventCast/CastFinished.
/// </summary>
public sealed class M10NDaringDevilsMechanicsTests
{
    private const uint TerritoryM10N = 1322u;
    private const uint OidRedHot = 0x4B53u;
    private const uint OidDeepBlue = 0x4B54u;
    private const uint OidXtremeBros = 0x4BDEu;

    private const uint AidHotImpact = 46464u;
    private const uint AidDeepImpact = 46465u;
    private const uint AidAlleyOopInfernoCast = 46470u;
    private const uint AidAlleyOopInfernoAoe = 46471u;
    private const uint AidPyrotationResolve = 46473u;
    private const uint AidHotAerialTower = 46476u;
    private const uint AidCutbackBlazeResolve = 46479u;
    private const uint AidSickSwellKb = 46481u;
    private const uint AidMaelstromCone1 = 46495u;
    private const uint AidMaelstromCone2 = 46496u;
    private const uint AidDeepVarialAuto = 47247u;
    private const uint AidXtremeSpectacularBeam = 46499u;
    private const uint AidXtremeSpectacularPulse = 46555u;
    private const uint AidXtremeSpectacularFinale = 47049u;
    private const uint AidBlastingSnapCone = 46505u;
    private const uint AidPlungingSnapCone = 46506u;

    private const uint IconHotImpact = 259u;
    private const uint IconDeepImpact = 344u;
    private const uint IconPyrotation = 659u;
    private const uint IconAlleyOopInferno = 660u;
    private const uint IconCutbackBlaze = 664u;
    private const uint IconInsaneAirBlue = 635u;
    private const uint IconInsaneAirRed = 636u;
    private const uint IconInsaneAirArrow1 = 651u;
    private const uint IconInsaneAirMark1 = 661u;
    private const uint IconInsaneAirMark2 = 662u;
    private const uint IconInsaneAirArrow2 = 665u;

    private const uint TetherSickSwell = 372u;
    private const uint TetherWatersnaking = 380u;
    private const uint TetherFiresnaking = 381u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyId = 0x1000_0002UL;
    private const ulong RedHotId = 0x4000_0100UL;
    private const ulong DeepBlueId = 0x4000_0101UL;
    private const ulong BrosId = 0x4000_0102UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_m10n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "m10ndaringdevils", "scripts", "M10ndaringdevilsEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"M10N compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryM10N, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 100, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                150_000u, 150_000u, 10_000u, 10_000u, false, false, null, null, false, true, RedHotId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(selfXZ.X, 0f, selfXZ.Y) },
                new(1, AllyId, JobId.WhiteMage, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Healer, PositionYalms = new Vector3(105f, 0f, 100f) }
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
    public void Ownership_RegistersAllVerifiedBuckets_AndLeavesOmenAutoSensedActionsOpen()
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
                MakePlayerEntity(AllyId, new Vector2(105f, 100f)),
                MakeBoss(RedHotId, OidRedHot, new Vector2(100f, 100f)),
                MakeBoss(DeepBlueId, OidDeepBlue, new Vector2(100f, 94f))
            ];

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 104f), entities, Array.Empty<CombatEvent>());

            Assert.True(sink.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);
            Assert.Equal(20f, sink.ArenaBounds.Param2, 2);

            // Actions owned.
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidHotImpact));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDeepImpact));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAlleyOopInfernoCast));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidAlleyOopInfernoAoe));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPyrotationResolve));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidHotAerialTower));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCutbackBlazeResolve));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSickSwellKb));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidXtremeSpectacularBeam));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidXtremeSpectacularPulse));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidXtremeSpectacularFinale));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidBlastingSnapCone));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidPlungingSnapCone));

            // Headmarkers owned (all 11 verified M10N markers).
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconHotImpact));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconDeepImpact));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconPyrotation));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconAlleyOopInferno));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconCutbackBlaze));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconInsaneAirBlue));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconInsaneAirRed));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconInsaneAirArrow1));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconInsaneAirMark1));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconInsaneAirMark2));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconInsaneAirArrow2));

            // Tethers owned (all 3 verified M10N tethers).
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherSickSwell));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherWatersnaking));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherFiresnaking));

            // Deliberately left to AutoHazardSensor.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidMaelstromCone1));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidMaelstromCone2));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidDeepVarialAuto));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void XtremeSpectacularBeam_UsesLuminaHalfWidth20_AndFollowUpRaidwidesEmitHint()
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
                MakeBoss(BrosId, OidXtremeBros, new Vector2(100f, 80f))
            ];

            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 104f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BrosId, AidXtremeSpectacularBeam, 20_000L, 1, 1UL, AuxiliaryValue: 7100u)
                {
                    EffectPositionYalms = new Vector3(100f, 0f, 80f)
                }
            ]);

            var foundBeam = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidXtremeSpectacularBeam && sink.Hazards[i].Kind == HazardKind.Rect)
                {
                    foundBeam = true;
                    Assert.Equal(50f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(20f, sink.Hazards[i].Param2, 2);
                    Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.5f);
                }
            }
            Assert.True(foundBeam, $"Expected 46499 Rect hazard; count={sink.Hazards.Length}, firstAid={(sink.HazardMeta.Length > 0 ? sink.HazardMeta[0].ActionId : 0u)}, firstKind={(sink.Hazards.Length > 0 ? sink.Hazards[0].Kind.ToString() : "none")}");
            Assert.True(sink.NextRaidwideInSec.HasValue);
            // KnownRaidwideActionIds records active/recently-fired Raidwide hints (46499 here);
            // 46555 and 47049 enter this span when their own cast events fire.
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidXtremeSpectacularBeam));

            Step(module, tracker, sink, 27_200L, ref frameIdx, new Vector2(100f, 104f), entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, BrosId, AidXtremeSpectacularBeam, 27_200L, 1, 2UL)
            ]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void HotAerialTower_AndAlleyOopSpread_EmitAndClearCleanly()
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
                MakePlayerEntity(AllyId, new Vector2(105f, 100f)),
                MakeBoss(RedHotId, OidRedHot, new Vector2(100f, 95f))
            ];

            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, RedHotId, AidHotAerialTower, 30_000L, 1, 3UL, AuxiliaryValue: 5700u)
                {
                    EffectPositionYalms = new Vector3(110f, 0f, 100f)
                },
                new CombatEvent(CombatEventKind.CastStarted, RedHotId, AidAlleyOopInfernoAoe, 30_000L, 2, 4UL, TargetObjectId: AllyId, AuxiliaryValue: 4700u)
                {
                    EffectPositionYalms = new Vector3(105f, 0f, 100f)
                }
            ]);

            Assert.True(sink.HasGoal);
            Assert.Equal(110f, sink.Goal.TargetPosition.X, 1);
            Assert.Equal(100f, sink.Goal.TargetPosition.Y, 1);

            var foundSpread = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidAlleyOopInfernoAoe && sink.Hazards[i].Kind == HazardKind.Circle)
                    foundSpread = true;
            }
            Assert.True(foundSpread);

            Step(module, tracker, sink, 36_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, RedHotId, AidHotAerialTower, 36_000L, 1, 5UL),
                new CombatEvent(CombatEventKind.ActionEffect, RedHotId, AidAlleyOopInfernoAoe, 36_000L, 2, 6UL, TargetObjectId: AllyId)
            ]);
            Assert.False(sink.HasGoal);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
