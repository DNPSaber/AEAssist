using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Full-pipeline tests for Mount Ordeals Normal (t05rubicante, Territory 1095):
/// verifies three-bucket ownership (actions and HM 230), non-ownership of Omen-backed auto-sensed
/// actions (31941/31943/31944/31963), zero Extreme-only ID leaks, Flamerake and Purgation exact
/// Lumina durations and SourceActor origins, Blazing Rapture (31955) raidwide hint,
/// Dualfire (32149/32150) tankbuster hint and cleanup.
/// </summary>
public sealed class T05RubicanteMechanicsTests
{
    private const uint TerritoryT05N = 1095u;
    private const uint OidRubicante = 0x3AEEu;

    private const uint AidOrdealOfPurgationCast = 31940u;
    private const uint AidAutoCone31941 = 31941u;
    private const uint AidPurgationRect = 31942u;
    private const uint AidAutoCircle31943 = 31943u;
    private const uint AidAutoInstant31944 = 31944u;
    private const uint AidArchInfernoOuter1 = 31945u;
    private const uint AidConflagrationRect = 31947u;
    private const uint AidRadialFlagrationCone = 31949u;
    private const uint AidBlazingRaptureLong = 31954u;
    private const uint AidBlazingRaptureShort = 31955u;
    private const uint AidGhastlyFlameRaidwide = 31956u;
    private const uint AidGhastlyTorchSpread = 31957u;
    private const uint AidFlamespireSpread = 31962u;
    private const uint AidAutoInstant31963 = 31963u;
    private const uint AidFlamerakeRect1 = 31967u;
    private const uint AidFlamerakeRect2 = 31968u;
    private const uint AidFlamerakeRect3 = 31969u;
    private const uint AidSweepingImmolation1 = 31970u;
    private const uint AidTotalImmolationSpread = 31972u;
    private const uint AidTotalImmolationStack = 31973u;
    private const uint AidShatteringHeatInstant = 31976u;
    private const uint AidShatteringHeatDash = 31977u;
    private const uint AidInfernoRaidwide = 31978u;
    private const uint AidSearingSpread = 31979u;
    private const uint AidDualfireCast = 32149u;
    private const uint AidDualfireCone = 32150u;

    private const uint IconDualfire = 230u;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t05n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "t05rubicante", "scripts", "T05rubicanteEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"T05N compile failed: {loaded.ErrorSummary}");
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
        id, dataId, CombatEntityCategory.Hostile, new Vector3(posXZ.X, 0f, posXZ.Y), 4f, 0f,
        false, false, null, null, true, true, false, true, 10_000_000u, 10_000_000u, 0u, 0u, null)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static EntitySnapshot MakePlayerEntity(ulong id, Vector2 posXZ) => new(
        id, 0u, CombatEntityCategory.PartyMember, new Vector3(posXZ.X, 0f, posXZ.Y), 0.5f, 0f,
        false, false, null, null, true, false, false, true, 100_000u, 100_000u, 10_000u, 10_000u, null)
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
            Header = new CombatFrameHeader(nowMs, TerritoryT05N, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 90, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                100_000u, 100_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 90, 100_000u, 100_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(selfXZ.X, 0f, selfXZ.Y) },
                new(1, AllyId, JobId.WhiteMage, 90, 90_000u, 90_000u, 10_000u, 10_000u, false)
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
    public void Ownership_RegistersAllNormalBuckets_LeavesAutoSensedOpen_ZeroExtremeLeaks()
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
                MakeBoss(BossId, OidRubicante, new Vector2(100f, 100f))
            ];

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 104f), entities, Array.Empty<CombatEvent>());

            Assert.True(sink.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);

            uint[] requiredActions =
            [
                AidOrdealOfPurgationCast, AidPurgationRect, AidArchInfernoOuter1, AidConflagrationRect,
                AidRadialFlagrationCone, AidBlazingRaptureLong, AidBlazingRaptureShort, AidGhastlyFlameRaidwide,
                AidGhastlyTorchSpread, AidFlamespireSpread, AidFlamerakeRect1, AidFlamerakeRect2, AidFlamerakeRect3,
                AidSweepingImmolation1, AidTotalImmolationSpread, AidTotalImmolationStack,
                AidShatteringHeatInstant, AidShatteringHeatDash, AidInfernoRaidwide, AidSearingSpread,
                AidDualfireCast, AidDualfireCone
            ];
            for (var i = 0; i < requiredActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, requiredActions[i]), $"Missing owned action {requiredActions[i]}");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconDualfire));

            // Deliberately left open for AutoHazardSensor.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidAutoCone31941));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidAutoCircle31943));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidAutoInstant31944));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidAutoInstant31963));

            // Zero Extreme-only IDs/tethers leaked.
            Assert.False(ContainsId(sink.EngineOwnedTetherIds, 192u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 31993u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 32009u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 32037u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 32045u));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void PurgationAndFlamerake_UseSourceActorOriginAndLuminaDurations()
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
                MakeBoss(BossId, OidRubicante, new Vector2(100f, 92f))
            ];

            // Pass 0ms cast duration so SimpleAoeComponent uses its Lumina-aligned fallback defaultDurationSec.
            var nowSec = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossId, AidPurgationRect, 20_000L, 1, 1UL, AuxiliaryValue: 0u),
                new CombatEvent(CombatEventKind.CastStarted, BossId, AidFlamerakeRect1, 20_000L, 2, 2UL, AuxiliaryValue: 0u)
            ]);

            var foundPurgation = false;
            var foundFlamerake = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidPurgationRect && sink.Hazards[i].Kind == HazardKind.Rect)
                {
                    foundPurgation = true;
                    Assert.Equal(100f, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(92f, sink.Hazards[i].Origin.Y, 1);
                    Assert.Equal(2.0f, sink.Hazards[i].EndSec - nowSec, 1);
                    Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.4f);
                }
                if (sink.HazardMeta[i].ActionId == AidFlamerakeRect1 && sink.Hazards[i].Kind == HazardKind.Rect)
                {
                    foundFlamerake = true;
                    Assert.Equal(100f, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(92f, sink.Hazards[i].Origin.Y, 1);
                    Assert.Equal(1.8f, sink.Hazards[i].EndSec - nowSec, 1);
                    Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.4f);
                }
            }
            Assert.True(foundPurgation);
            Assert.True(foundFlamerake);

            Step(module, tracker, sink, 22_200L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossId, AidPurgationRect, 22_200L, 1, 3UL),
                new CombatEvent(CombatEventKind.CastFinished, BossId, AidFlamerakeRect1, 22_200L, 2, 4UL)
            ]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BlazingRapture31955_AndDualfire32149_EmitHintsAndClearOnFinish()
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
                MakeBoss(BossId, OidRubicante, new Vector2(100f, 100f))
            ];

            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 104f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossId, AidBlazingRaptureShort, 30_000L, 1, 1UL, AuxiliaryValue: 9700u),
                new CombatEvent(CombatEventKind.CastStarted, BossId, AidDualfireCast, 30_000L, 2, 2UL, TargetObjectId: SelfPlayerId, AuxiliaryValue: 5000u)
            ]);

            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidBlazingRaptureShort));
            Assert.Contains(SelfPlayerId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 35_200L, ref frameIdx, new Vector2(100f, 104f), entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossId, AidDualfireCast, 35_200L, 1, 3UL, TargetObjectId: SelfPlayerId),
                new CombatEvent(CombatEventKind.CastFinished, BossId, AidBlazingRaptureShort, 35_200L, 2, 4UL)
            ]);
            Assert.DoesNotContain(SelfPlayerId, sink.LiveTankBusterTargetIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
