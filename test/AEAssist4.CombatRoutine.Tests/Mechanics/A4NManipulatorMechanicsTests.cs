using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Full-pipeline tests for Alexander - The Burden of the Father (a4nmanipulator, Territory 445):
/// verifies three-bucket ownership (including manually owned Mitigation IDs 3934/3938, dummy 5096,
/// cast shells 3937/3939/5053/5054, headmarkers 31/36/37, and tether 17), non-ownership of Omen
/// action 5072, removal of the bogus Jagd Doll (3907) voidzone while preserving Steam Gasket (3905)
/// and adds priority (3906/3907), Carnage tether (17) 4y/6s bait duration and TetherBroken teardown,
/// Discoid/Nisi headmarker spreads (31/36/37), and Mortal Revolution/Mitigation hints.
/// </summary>
public sealed class A4NManipulatorMechanicsTests
{
    private const uint TerritoryA4N = 445u;
    private const uint OidManipulator = 0xF3Eu;
    private const uint OidSteamBit = 0xF40u;
    private const uint OidSteamGasket = 3905u;
    private const uint OidPanzerDoll = 0xF42u;
    private const uint OidJagdDoll = 0xF43u;

    private const uint AidCarnageZero = 3934u;
    private const uint AidDiscoid = 3937u;
    private const uint AidEmergencyQuarantine = 3938u;
    private const uint AidCarnage = 3939u;
    private const uint AidMortalRevolution = 4013u;
    private const uint AidJudgmentNisiA = 5053u;
    private const uint AidJudgmentNisiB = 5054u;
    private const uint AidSeedOfTheSkyAuto = 5072u;
    private const uint AidMortalRevolutionDummy = 5096u;

    private const uint IconDiscoid = 31u;
    private const uint IconNisiB = 36u;
    private const uint IconNisiA = 37u;
    private const uint TetherCarnage = 17u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyId = 0x1000_0002UL;
    private const ulong BossId = 0x4000_0100UL;
    private const ulong SteamBitId = 0x4000_0200UL;
    private const ulong GasketId = 0x4000_0300UL;
    private const ulong JagdDollId = 0x4000_0400UL;
    private const ulong PanzerDollId = 0x4000_0500UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_a4n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "a4nmanipulator", "scripts", "A4nmanipulatorEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"A4N compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeHostile(ulong id, uint dataId, Vector2 posXZ, float hitbox = 2f) => new(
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
            Header = new CombatFrameHeader(nowMs, TerritoryA4N, frameIdx++),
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
                { Role = JobRole.Healer, PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y) }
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
    public void Ownership_RegistersAllVerifiedA4NBuckets_AndLeavesSeedOfTheSkyOpen()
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
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 0f)),
                MakePlayerEntity(AllyId, new Vector2(6f, 0f)),
                MakeHostile(BossId, OidManipulator, new Vector2(0f, -13.86f), hitbox: 4f)
            };

            Step(module, tracker, sink, 10_000L, ref frameIdx,
                new Vector2(0f, 0f), new Vector2(6f, 0f), entities, Array.Empty<CombatEvent>());

            Assert.True(sink.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(0f, sink.ArenaBounds.Center.X, 2);
            Assert.Equal(0f, sink.ArenaBounds.Center.Y, 2);
            Assert.Equal(24f, sink.ArenaBounds.Param1, 2);

            var requiredActions = new uint[]
            {
                AidCarnageZero, AidDiscoid, AidEmergencyQuarantine, AidCarnage,
                AidMortalRevolution, AidJudgmentNisiA, AidJudgmentNisiB, AidMortalRevolutionDummy
            };
            for (var i = 0; i < requiredActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, requiredActions[i]), $"Missing owned action {requiredActions[i]}");

            // All 3 verified headmarkers and tether 17 owned.
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconDiscoid));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconNisiB));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconNisiA));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherCarnage));

            // Deliberately open for AutoHazardSensor (Omen 1: general_1bf, targetArea=true).
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidSeedOfTheSkyAuto));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AddsAndOrbs_JagdDollIsPriorityOnly_SteamGasketIs4yVoidzone()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            // Frame 1 establishes empty arena; frame 2 spawns adds and Steam Gasket so OnActorCreated fires.
            var initialEntities = new EntitySnapshot[]
            {
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 0f)),
                MakePlayerEntity(AllyId, new Vector2(6f, 0f)),
                MakeHostile(BossId, OidManipulator, new Vector2(0f, -13.86f), hitbox: 4f)
            };
            Step(module, tracker, sink, 19_900L, ref frameIdx,
                new Vector2(0f, 0f), new Vector2(6f, 0f), initialEntities, Array.Empty<CombatEvent>());

            var entities = new EntitySnapshot[]
            {
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 0f)),
                MakePlayerEntity(AllyId, new Vector2(6f, 0f)),
                MakeHostile(BossId, OidManipulator, new Vector2(0f, -13.86f), hitbox: 4f),
                MakeHostile(JagdDollId, OidJagdDoll, new Vector2(5f, 4f), hitbox: 1.5f),
                MakeHostile(PanzerDollId, OidPanzerDoll, new Vector2(102f, 10f), hitbox: 1.5f),
                MakeHostile(GasketId, OidSteamGasket, new Vector2(-10f, 2f), hitbox: 1f)
            };

            Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(0f, 0f), new Vector2(6f, 0f), entities, Array.Empty<CombatEvent>());

            var priorityArr = sink.PriorityTargets.ToArray();
            Assert.Equal(2, priorityArr.Length);
            Assert.Contains(priorityArr, p => p.DataId == OidJagdDoll);
            Assert.Contains(priorityArr, p => p.DataId == OidPanzerDoll);

            // Steam Gasket (3905) with moveHintLength=3 emits a 4y Capsule; Jagd Doll (3907) must NOT emit a voidzone.
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Capsule, sink.Hazards[0].Kind);
            Assert.Equal(-10f, sink.Hazards[0].Origin.X, 1);
            Assert.Equal(2f, sink.Hazards[0].Origin.Y, 1);
            Assert.Equal(4f, sink.Hazards[0].Param1, 2);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CarnageTether_Emits4y6sCircleOnAlly_AndClearsOnTetherBroken()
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
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 0f)),
                MakePlayerEntity(AllyId, new Vector2(8f, 2f)),
                MakeHostile(BossId, OidManipulator, new Vector2(0f, -13.86f), hitbox: 4f),
                MakeHostile(SteamBitId, OidSteamBit, new Vector2(20.8f, 8.5f), hitbox: 1f)
            };

            var startSec = Step(module, tracker, sink, 30_000L, ref frameIdx,
                new Vector2(0f, 0f), new Vector2(8f, 2f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.Tether, SteamBitId, TetherCarnage, 30_000L, 1, 1UL, TargetObjectId: AllyId)
                });

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(8f, sink.Hazards[0].Origin.X, 1);
            Assert.Equal(2f, sink.Hazards[0].Origin.Y, 1);
            Assert.Equal(4f, sink.Hazards[0].Param1, 2);
            Assert.InRange(sink.Hazards[0].EndSec - startSec, 5.9f, 6.1f);

            Step(module, tracker, sink, 31_000L, ref frameIdx,
                new Vector2(0f, 0f), new Vector2(8f, 2f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.TetherBroken, SteamBitId, TetherCarnage, 31_000L, 1, 2UL, TargetObjectId: AllyId)
                });
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Headmarkers_DiscoidAndNisi_EmitExpectedSpreadRadii_AndExpireCleanly()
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
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 0f)),
                MakePlayerEntity(AllyId, new Vector2(10f, 0f)),
                MakeHostile(BossId, OidManipulator, new Vector2(0f, -13.86f), hitbox: 4f)
            };

            var startSec = Step(module, tracker, sink, 40_000L, ref frameIdx,
                new Vector2(0f, 0f), new Vector2(10f, 0f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.Headmarker, AllyId, IconDiscoid, 40_000L, 1, 1UL, TargetObjectId: AllyId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyId, IconNisiA, 40_000L, 2, 2UL, TargetObjectId: AllyId)
                });

            Assert.Equal(2, sink.Hazards.Length);
            var foundDiscoid = false;
            var foundNisiA = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                if (MathF.Abs(h.Param1 - 4f) < 0.05f)
                {
                    foundDiscoid = true;
                    Assert.InRange(h.EndSec - startSec, 4.9f, 5.1f);
                }
                else if (MathF.Abs(h.Param1 - 3f) < 0.05f)
                {
                    foundNisiA = true;
                    Assert.InRange(h.EndSec - startSec, 3.9f, 4.1f);
                }
            }
            Assert.True(foundDiscoid);
            Assert.True(foundNisiA);

            Step(module, tracker, sink, 46_000L, ref frameIdx,
                new Vector2(0f, 0f), new Vector2(10f, 0f), entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Hints_MortalRevolutionAndMitigation_EmitAndClearOnFinish_Dummy5096NoHazard()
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
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 0f)),
                MakePlayerEntity(AllyId, new Vector2(6f, 0f)),
                MakeHostile(BossId, OidManipulator, new Vector2(0f, -13.86f), hitbox: 4f)
            };

            Step(module, tracker, sink, 50_000L, ref frameIdx,
                new Vector2(0f, 0f), new Vector2(6f, 0f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidMortalRevolution, 50_000L, 1, 1UL, AuxiliaryValue: 5700u),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidMortalRevolutionDummy, 50_000L, 2, 2UL, AuxiliaryValue: 5700u),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, AidCarnageZero, 50_000L, 3, 3UL, AuxiliaryValue: 2700u)
                });

            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.NotNull(sink.NextMitigationInSec);
            Assert.Equal(0, sink.Hazards.Length);

            Step(module, tracker, sink, 56_000L, ref frameIdx,
                new Vector2(0f, 0f), new Vector2(6f, 0f), entities,
                new CombatEvent[]
                {
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidMortalRevolution, 56_000L, 1, 4UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidMortalRevolutionDummy, 56_000L, 2, 5UL),
                    new CombatEvent(CombatEventKind.CastFinished, BossId, AidCarnageZero, 56_000L, 3, 6UL)
                });

            Assert.Null(sink.NextRaidwideInSec);
            Assert.Null(sink.NextMitigationInSec);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
