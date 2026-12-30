using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t08asura</c> (The Gilded Araya Normal, T1136 / C944):
/// verifies removal of Unbounded() in favor of Circle(100,100,20f), owned CastType=1 controllers,
/// Omen-backed skills remaining unowned for AutoHazardSensor, Asuri Chakra 6.0s donut radii,
/// Cutting Jewel TB (36000), Skyward spread (36003), and Lower Realm raidwide hint (36001).
/// </summary>
public sealed class T08AsuraMechanicsTests
{
    private const uint TerritoryAsura = 1136u;
    private const uint OidBoss = 0x409Bu;
    private const ulong BossEntityId = 0x40000300UL;
    private const ulong SelfPlayerId = 0x10000031UL;
    private const ulong OtherPlayerId = 0x10000032UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t08a_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t08asura", "scripts", "T08asuraEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t08asura compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeBoss() => new(
        BossEntityId, OidBoss, CombatEntityCategory.Hostile,
        new Vector3(100f, 0f, 100f), 6f, 0f,
        false, false, null, null, true, true, false, true,
        10_000_000u, 10_000_000u, 0u, 0u, SelfPlayerId)
    { ObjectKind = EntityObjectKind.BattleNpc };

    private static EntitySnapshot MakePlayerEntity(ulong id, Vector2 posXZ) => new(
        id, 0u, CombatEntityCategory.Friendly,
        new Vector3(posXZ.X, 0f, posXZ.Y), 0.5f, 0f,
        false, false, null, null, true, true, false, true,
        120_000u, 120_000u, 10_000u, 10_000u, 0UL)
    { ObjectKind = EntityObjectKind.Player };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfXZ,
        Vector2 otherXZ,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryAsura, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 90, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                120_000u, 120_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = new EntitySnapshot[]
            {
                MakeBoss(),
                MakePlayerEntity(OtherPlayerId, otherXZ)
            },
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 90, 120_000u, 120_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(selfXZ.X, 0f, selfXZ.Y) },
                new(1, OtherPlayerId, JobId.WhiteMage, 90, 100_000u, 100_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Healer, PositionYalms = new Vector3(otherXZ.X, 0f, otherXZ.Y) }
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
    public void BaseArena_ReplacesUnboundedWithCircleRadius20()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(108f, 108f), []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(100f, sink.ArenaBounds.Center.X, 2);
            Assert.Equal(100f, sink.ArenaBounds.Center.Y, 2);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);
            Assert.True(sink.ArenaBounds.ContainsPlayer(new Vector2(100f, 118f)));
            Assert.False(sink.ArenaBounds.ContainsPlayer(new Vector2(100f, 121f)));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void RegisterOwnedIds_IncludesControllersAndLeavesOmenSkillsUnowned()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(108f, 108f), []);

            var owned = sink.EngineOwnedActionIds.ToArray();
            uint[] expectedOwned =
            [
                35969u, 35970u, 35971u, 35972u, 35973u, 35974u,
                35976u, 35983u, 35984u, 35985u, 35986u, 35987u, 35988u, 35989u,
                35990u, 35993u, 35994u, 35995u, 35996u, 35997u, 35998u, 35999u,
                36000u, 36001u, 36003u, 36020u, 36021u
            ];
            foreach (var id in expectedOwned)
                Assert.Contains(id, owned);

            // AutoHazardSensor must retain Omen-backed cones/circles.
            uint[] expectedUnowned = [35991u, 36005u, 36011u, 36012u, 36013u, 36015u, 36016u];
            foreach (var id in expectedUnowned)
                Assert.DoesNotContain(id, owned);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AsuriChakraRing5_EmitsDonut20Over18With6SecDurationAndClearsOnFinish()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(108f, 108f), []);

            var nowSec = Step(module, tracker, sink, 2_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(108f, 108f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 35999u, 2_000L, 0, seq++)
                {
                    EffectPositionYalms = new Vector3(100f, 0f, 100f)
                }
            ]);

            Assert.Single(sink.Hazards.ToArray());
            var ring = sink.Hazards[0];
            Assert.Equal(HazardKind.Donut, ring.Kind);
            Assert.Equal(20f, ring.Param1, 2);
            Assert.Equal(18f, ring.Param2, 2);
            Assert.Equal(nowSec + 6.0f, ring.EndSec, 1);
            Assert.Equal(35999u, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 8_100L, ref frameIdx, new Vector2(100f, 108f), new Vector2(108f, 108f),
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 35999u, 8_100L, 0, seq++)
            ]);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CuttingJewelSkywardAndLowerRealm_EmitTbSpreadAndRaidwideHints()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 108f), []);

            Step(module, tracker, sink, 2_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 108f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36000u, 2_000L, 0, seq++, TargetObjectId: SelfPlayerId)
            ]);
            Assert.Contains(SelfPlayerId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 7_100L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 108f),
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 36000u, 7_100L, 0, seq++, TargetObjectId: SelfPlayerId)
            ]);
            Assert.DoesNotContain(SelfPlayerId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 8_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 108f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36003u, 8_000L, 0, seq++, TargetObjectId: OtherPlayerId)
            ]);
            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(36003u, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 13_100L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 108f),
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 36003u, 13_100L, 0, seq++, TargetObjectId: OtherPlayerId)
            ]);

            Step(module, tracker, sink, 14_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 108f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 36001u, 14_000L, 0, seq++, TargetObjectId: BossEntityId)
            ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(36001u, sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
