using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

public sealed class T17BigKeepMechanicsTests
{
    private const uint TerritoryId = 396u;
    private const uint OidGilgameshP1 = 0xE24u;
    private const uint OidGilgameshP2 = 0xE25u;
    private const ulong P1EntityId = 0x40000100UL;
    private const ulong P2EntityId = 0x40000101UL;
    private const ulong SelfPlayerId = 0x10000001UL;
    private const ulong Ally1Id = 0x10000002UL;

    private const uint AidAeroII = 3316u;
    private const uint AidMissile = 3320u;
    private const uint AidSonicBoom = 3321u;
    private const uint AidWhirlwindP1 = 3381u;
    private const uint AidBitterEndCleaveP1 = 3382u;
    private const uint AidParadamant = 3383u;
    private const uint AidBitterEndCast = 3476u;

    private const uint AidMasamune = 3325u;
    private const uint AidElectro = 3327u;
    private const uint AidDragonFire = 3329u;
    private const uint AidDragonBreath = 3330u;
    private const uint AidGetsuP2 = 3338u;
    private const uint AidHanaP2 = 3339u;
    private const uint AidWhirlwindP2 = 3349u;
    private const uint AidBitterEndCleaveP2 = 3350u;
    private const uint AidGetsuP2Alt = 3512u;
    private const uint AidHanaP2Alt = 3513u;

    private static readonly Vector2 Stage1Center = new(-128f, 0f);
    private static readonly Vector2 Stage2Center = new(-25.6f, 0f);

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t17bigkeep_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t17bigkeep", "scripts", "T17bigkeepEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, loaded.ErrorSummary);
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

    private static bool ContainsId(ReadOnlySpan<uint> span, uint value)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == value)
                return true;
        }
        return false;
    }

    private static EntitySnapshot MakeBoss(ulong id, uint dataId, Vector2 posXZ) =>
        new(
            ObjectId: id,
            DataId: dataId,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
            HitboxRadiusYalms: 2.0f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 500_000u,
            MaxHp: 500_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: Ally1Id)
        {
            ObjectKind = EntityObjectKind.BattleNpc
        };

    private static CombatFrame BuildFrame(
        long nowMs,
        ulong frameIdx,
        Vector2 selfPosXZ,
        Vector2 allyPosXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events) => new()
    {
        Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx),
        Player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 50,
            new Vector3(selfPosXZ.X, 0f, selfPosXZ.Y),
            0f, 12_000u, 12_000u, 10_000u, 10_000u,
            false, false, null, null, false, true, entities[0].ObjectId)
        { Role = JobRole.Tank },
        Entities = entities,
        Party = new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Paladin, 50, 12_000u, 12_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(selfPosXZ.X, 0f, selfPosXZ.Y) },
            new(1, Ally1Id, JobId.Bard, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
            { Role = JobRole.RangedDps, PositionYalms = new Vector3(allyPosXZ.X, 0f, allyPosXZ.Y) }
        },
        Statuses = Array.Empty<StatusSnapshot>(),
        Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        in CombatFrame frame)
    {
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void Stage1_OwnershipBoundsDurations_AndExcludesNeighborDuties()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var entities = new EntitySnapshot[] { MakeBoss(P1EntityId, OidGilgameshP1, Stage1Center) };

            var syncFrame = BuildFrame(1000L, 1UL, Stage1Center + new Vector2(0f, 8f), Stage1Center + new Vector2(8f, 0f), entities, Array.Empty<CombatEvent>());
            var module = script.SyncActiveBoss(in syncFrame);
            Assert.NotNull(module);

            var startEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, P1EntityId, AidParadamant, 2000L, 0, 1UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = new Vector3(Stage1Center.X + 4f, 0f, 4f) },
                new(CombatEventKind.CastStarted, P1EntityId, AidSonicBoom, 2000L, 1, 2UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastStarted, P1EntityId, AidMissile, 2000L, 2, 3UL, Ally1Id, ErrorCode.None, 0u),
                new(CombatEventKind.CastStarted, P1EntityId, AidAeroII, 2000L, 3, 4UL, Ally1Id, ErrorCode.None, 0u)
            };
            var frame = BuildFrame(2000L, 2UL, Stage1Center + new Vector2(0f, 8f), Stage1Center + new Vector2(8f, 0f), entities, startEvents);
            var nowSec = Step(module, tracker, sink, in frame);

            uint[] expected = [AidAeroII, AidMissile, AidSonicBoom, AidWhirlwindP1, AidBitterEndCleaveP1, AidParadamant, AidBitterEndCast, 3314u, 3322u, 3323u, 3353u];
            for (var i = 0; i < expected.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expected[i]), $"Missing ActionId {expected[i]}");

            // Exclude t16gilgamesh and t05yojimbo IDs
            uint[] forbidden = [2109u, 2110u, 2111u, 2117u, 2119u, 2159u, 14382u, 14386u, 14400u, 14403u];
            for (var i = 0; i < forbidden.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, forbidden[i]), $"Neighbor ID leaked: {forbidden[i]}");

            Assert.True(sink.ArenaBounds.ContainsRawPoint(Stage1Center + new Vector2(22f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(Stage2Center));

            var foundPara = false;
            var foundSonic = false;
            var foundCleave = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidParadamant)
                {
                    foundPara = true;
                    Assert.InRange(h.EndSec - nowSec, 2.35f, 2.65f);
                }
                else if (aid == AidSonicBoom)
                {
                    foundSonic = true;
                    Assert.Equal(Stage1Center, h.Origin);
                    Assert.InRange(h.EndSec - nowSec, 2.85f, 3.15f);
                }
                else if (aid == AidBitterEndCleaveP1)
                {
                    foundCleave = true;
                }
            }
            Assert.True(foundPara);
            Assert.True(foundSonic);
            Assert.True(foundCleave);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Stage2_ExplicitDurations_Masamune07_Electro20_Hana25_AndCleanExit()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var entities = new EntitySnapshot[] { MakeBoss(P2EntityId, OidGilgameshP2, Stage2Center) };

            var syncFrame = BuildFrame(1000L, 1UL, Stage2Center + new Vector2(0f, 8f), Stage2Center + new Vector2(8f, 0f), entities, Array.Empty<CombatEvent>());
            var module = script.SyncActiveBoss(in syncFrame);
            Assert.NotNull(module);

            var startEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, P2EntityId, AidMasamune, 2000L, 0, 1UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = new Vector3(Stage2Center.X + 12f, 0f, 0f) },
                new(CombatEventKind.CastStarted, P2EntityId, AidElectro, 2000L, 1, 2UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastStarted, P2EntityId, AidHanaP2, 2000L, 2, 3UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastStarted, P2EntityId, AidDragonFire, 2000L, 3, 4UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = new Vector3(Stage2Center.X, 0f, 0f) }
            };
            var frame = BuildFrame(2000L, 2UL, Stage2Center + new Vector2(0f, 8f), Stage2Center + new Vector2(8f, 0f), entities, startEvents);
            var nowSec = Step(module, tracker, sink, in frame);

            uint[] expected = [AidMasamune, AidElectro, AidDragonFire, AidDragonBreath, AidGetsuP2, AidHanaP2, AidWhirlwindP2, AidBitterEndCleaveP2, AidGetsuP2Alt, AidHanaP2Alt, 3326u, 3336u];
            for (var i = 0; i < expected.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expected[i]), $"Missing ActionId {expected[i]}");

            // Clean Omen actions 3334/3337/3511 intentionally left unowned for AutoHazardSensor
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 3334u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 3337u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 3511u));

            Assert.True(sink.ArenaBounds.ContainsRawPoint(Stage2Center + new Vector2(21f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(Stage2Center + new Vector2(22.5f, 0f)));

            var foundMasamune = false;
            var foundElectro = false;
            var foundHana = false;
            var foundFire = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidMasamune)
                {
                    foundMasamune = true;
                    Assert.InRange(h.EndSec - nowSec, 0.55f, 0.85f);
                }
                else if (aid == AidElectro)
                {
                    foundElectro = true;
                    Assert.InRange(h.EndSec - nowSec, 1.85f, 2.15f);
                }
                else if (aid == AidHanaP2)
                {
                    foundHana = true;
                    Assert.Equal(HazardKind.DonutSector, h.Kind);
                    Assert.InRange(h.EndSec - nowSec, 2.35f, 2.65f);
                }
                else if (aid == AidDragonFire)
                {
                    foundFire = true;
                    Assert.InRange(h.EndSec - nowSec, 2.85f, 3.15f);
                }
            }
            Assert.True(foundMasamune);
            Assert.True(foundElectro);
            Assert.True(foundHana);
            Assert.True(foundFire);

            var endEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, P2EntityId, AidMasamune, 6000L, 0, 10UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastFinished, P2EntityId, AidElectro, 6000L, 1, 11UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastFinished, P2EntityId, AidHanaP2, 6000L, 2, 12UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastFinished, P2EntityId, AidDragonFire, 6000L, 3, 13UL, null, ErrorCode.None, 0u)
            };
            var endFrame = BuildFrame(6000L, 3UL, Stage2Center + new Vector2(0f, 8f), Stage2Center + new Vector2(8f, 0f), entities, endEvents);
            Step(module, tracker, sink, in endFrame);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                Assert.NotEqual(AidMasamune, sink.HazardMeta[i].ActionId);
                Assert.NotEqual(AidElectro, sink.HazardMeta[i].ActionId);
                Assert.NotEqual(AidHanaP2, sink.HazardMeta[i].ActionId);
                Assert.NotEqual(AidDragonFire, sink.HazardMeta[i].ActionId);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
