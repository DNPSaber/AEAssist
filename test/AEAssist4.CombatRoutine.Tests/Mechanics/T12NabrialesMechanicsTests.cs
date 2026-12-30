using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

public sealed class T12NabrialesMechanicsTests
{
    private const uint TerritoryId = 426u;
    private const uint OidNabriales = 0xE41u;
    private const uint OidAetherialTear = 0xE48u;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong TearEntityId = 0x40000101UL;
    private const ulong SelfPlayerId = 0x10000001UL;
    private const ulong Ally1Id = 0x10000002UL;

    private const uint AidDarkIV = 3420u;
    private const uint AidEndOfDaysCone = 3424u;
    private const uint AidSpark = 3432u;
    private const uint AidEndOfDaysLine = 3434u;
    private const uint AidEndOfDaysLineSensor = 3435u;
    private const uint AidBlightSensor = 3426u;
    private const uint AidQuake = 3437u;
    private const uint AidComet = 3429u;
    private const uint AidMeteor = 3430u;
    private const uint AidDouble = 3443u;
    private const uint AidTriple = 3444u;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t12nabriales_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t12nabriales", "scripts", "T12nabrialesEncounterScript.cs");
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
    public void MainStage_OwnershipBounds_AndExplicit25sAoes()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var bossPos = new Vector2(5f, -4f);
            var lineOrigin = new Vector2(-10f, 2f);
            var entities = new EntitySnapshot[] { MakeBoss(BossEntityId, OidNabriales, bossPos) };

            var syncFrame = BuildFrame(1000L, 1UL, new Vector2(0f, 10f), new Vector2(10f, 0f), entities, Array.Empty<CombatEvent>());
            var module = script.SyncActiveBoss(in syncFrame);
            Assert.NotNull(module);

            var startEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidEndOfDaysCone, 2000L, 0, 1UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = new Vector3(12f, 0f, 12f) },
                new(CombatEventKind.CastStarted, BossEntityId, AidEndOfDaysLine, 2000L, 1, 2UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = new Vector3(lineOrigin.X, 0f, lineOrigin.Y) }
            };
            var startFrame = BuildFrame(2000L, 2UL, new Vector2(0f, 10f), new Vector2(10f, 0f), entities, startEvents);
            var nowSec = Step(module, tracker, sink, in startFrame);

            uint[] expected = [
                AidDarkIV, AidEndOfDaysCone, AidSpark, AidEndOfDaysLine, AidQuake,
                3419u, 3421u, 3422u, 3423u, 3425u, 3427u, 3428u, AidComet, AidMeteor,
                3431u, 3433u, 3436u, AidDouble, AidTriple
            ];
            for (var i = 0; i < expected.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expected[i]), $"Missing ActionId {expected[i]}");

            // Clean Omen actions intentionally left unowned for AutoHazardSensor
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidBlightSensor));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidEndOfDaysLineSensor));

            // Bounds verified from planmap.lgb LVD_gimmick_01 cylinder (0,0) r=28 -> 27f
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(26.5f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(28.0f, 0f)));

            var foundCone = false;
            var foundLine = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidEndOfDaysCone)
                {
                    foundCone = true;
                    Assert.Equal(HazardKind.Cone, h.Kind);
                    Assert.Equal(bossPos, h.Origin); // SourceActor origin, not bogus CastLocation
                    Assert.InRange(h.EndSec - nowSec, 2.35f, 2.65f);
                }
                else if (aid == AidEndOfDaysLine)
                {
                    foundLine = true;
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.Equal(lineOrigin, h.Origin);
                    Assert.InRange(h.EndSec - nowSec, 2.35f, 2.65f);
                }
            }
            Assert.True(foundCone);
            Assert.True(foundLine);

            // Finish casts cleanly
            var endEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, BossEntityId, AidEndOfDaysCone, 5000L, 0, 3UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastFinished, BossEntityId, AidEndOfDaysLine, 5000L, 1, 4UL, null, ErrorCode.None, 0u)
            };
            var endFrame = BuildFrame(5000L, 3UL, new Vector2(0f, 10f), new Vector2(10f, 0f), entities, endEvents);
            Step(module, tracker, sink, in endFrame);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void RiftStage_ActivatesWithVerified220CenterBounds_AndOwnsCometMeteor()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var entities = new EntitySnapshot[] { MakeBoss(TearEntityId, OidAetherialTear, new Vector2(220f, 0f)) };

            var frame = BuildFrame(1000L, 1UL, new Vector2(220f, 10f), new Vector2(225f, 0f), entities, Array.Empty<CombatEvent>());
            var module = script.SyncActiveBoss(in frame);
            Assert.NotNull(module);
            Step(module, tracker, sink, in frame);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(246.5f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, 0f)));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidComet));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMeteor));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
