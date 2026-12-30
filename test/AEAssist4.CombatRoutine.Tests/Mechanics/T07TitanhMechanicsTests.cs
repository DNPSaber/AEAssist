using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

public sealed class T07TitanhMechanicsTests
{
    private const uint TerritoryId = 293u;
    private const uint OidTitan = 0xF7u;
    private const uint OidBomb = 0x100u;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong BombEntityId = 0x40000101UL;
    private const ulong SelfPlayerId = 0x10000001UL;
    private const ulong Ally1Id = 0x10000002UL;

    private const uint AidMountainBuster = 643u;
    private const uint AidBombBurst = 1052u;
    private const uint AidRockBuster = 1360u;
    private const uint AidTumult = 1361u;
    private const uint AidWeightCastShell = 1362u;
    private const uint AidWeightOfTheLand = 1363u;
    private const uint AidLandslide = 1364u;
    private const uint AidGeocrush = 1365u;
    private const uint AidEarthenFury = 1366u;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t07titanh_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t07titanh", "scripts", "T07titanhEncounterScript.cs");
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

    private static EntitySnapshot MakeNpc(
        ulong id,
        uint dataId,
        Vector2 posXZ,
        ulong targetId = Ally1Id,
        bool isCasting = false,
        uint castActionId = 0u,
        long? castRemainingMs = null,
        Vector2? castLoc = null,
        float facing = 0f) =>
        new(
            ObjectId: id,
            DataId: dataId,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
            HitboxRadiusYalms: 5.25f,
            FacingRadians: facing,
            IsMoving: false,
            IsCasting: isCasting,
            CastActionId: isCasting ? castActionId : null,
            CastRemainingMs: castRemainingMs,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 500_000u,
            MaxHp: 500_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: targetId)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            CastLocation = castLoc.HasValue ? new Vector3(castLoc.Value.X, 0f, castLoc.Value.Y) : null
        };

    private static EntitySnapshot MakePlayerEntity(ulong id, Vector2 posXZ) =>
        new(
            ObjectId: id,
            DataId: 0u,
            Category: CombatEntityCategory.PartyMember,
            PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: false,
            IsDead: false,
            InCombat: true,
            CurrentHp: 12_000u,
            MaxHp: 12_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            CurrentTargetObjectId: BossEntityId)
        {
            ObjectKind = EntityObjectKind.Player
        };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfPosXZ,
        Vector2 allyPosXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 50,
                new Vector3(selfPosXZ.X, 0f, selfPosXZ.Y),
                0f, 12_000u, 12_000u, 10_000u, 10_000u,
                false, false, null, null, false, true, BossEntityId)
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
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void OwnershipAndBounds_ContainHardIds_AndExcludeEx3AndStoryIds()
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
                MakeNpc(BossEntityId, OidTitan, Vector2.Zero),
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 10f)),
                MakePlayerEntity(Ally1Id, new Vector2(10f, 0f))
            };
            Step(module, tracker, sink, 1000L, ref frameIdx, new Vector2(0f, 10f), new Vector2(10f, 0f), entities, Array.Empty<CombatEvent>());

            uint[] expectedActions = [
                AidMountainBuster, AidBombBurst, AidRockBuster, AidTumult,
                AidWeightCastShell, AidWeightOfTheLand, AidLandslide, AidGeocrush, AidEarthenFury
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedActions[i]), $"Missing ActionId {expectedActions[i]}");

            // Strictly absent ex3titan (1463..1477) and 4p MSQ Titan (28415..29671) IDs
            uint[] forbiddenIds = [1463u, 1464u, 1465u, 1467u, 1470u, 1471u, 1472u, 1473u, 1477u, 28415u, 28417u, 28999u, 29001u, 29671u];
            for (var i = 0; i < forbiddenIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, forbiddenIds[i]), $"Cross-difficulty ID leaked: {forbiddenIds[i]}");

            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(24f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(26f, 0f)));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitLuminaDurations_Landslide22_Weight25_Bomb50_AndClearCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var bombPos = new Vector2(-8f, 6f);
            var weightPos = new Vector2(10f, 0f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidTitan, Vector2.Zero, targetId: Ally1Id),
                MakeNpc(BombEntityId, OidBomb, bombPos, targetId: Ally1Id),
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 10f)),
                MakePlayerEntity(Ally1Id, weightPos)
            };

            var startEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidLandslide, 2000L, 0, 1UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = Vector3.Zero },
                new(CombatEventKind.CastStarted, BossEntityId, AidWeightOfTheLand, 2000L, 1, 2UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = new Vector3(weightPos.X, 0f, weightPos.Y) },
                new(CombatEventKind.CastStarted, BombEntityId, AidBombBurst, 2000L, 2, 3UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = new Vector3(bombPos.X, 0f, bombPos.Y) }
            };
            var nowSec = Step(module, tracker, sink, 2000L, ref frameIdx, new Vector2(0f, 10f), weightPos, entities, startEvents);

            var foundLandslide = false;
            var foundWeight = false;
            var foundBomb = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidLandslide)
                {
                    foundLandslide = true;
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.InRange(h.EndSec - nowSec, 2.05f, 2.35f);
                }
                else if (aid == AidWeightOfTheLand)
                {
                    foundWeight = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(weightPos, h.Origin);
                    Assert.InRange(h.EndSec - nowSec, 2.35f, 2.65f);
                }
                else if (aid == AidBombBurst)
                {
                    foundBomb = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(bombPos, h.Origin);
                    Assert.InRange(h.EndSec - nowSec, 4.85f, 5.15f);
                }
            }
            Assert.True(foundLandslide);
            Assert.True(foundWeight);
            Assert.True(foundBomb);

            var finishEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, BossEntityId, AidLandslide, 7000L, 0, 10UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastFinished, BossEntityId, AidWeightOfTheLand, 7000L, 1, 11UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastFinished, BombEntityId, AidBombBurst, 7000L, 2, 12UL, null, ErrorCode.None, 0u)
            };
            Step(module, tracker, sink, 7000L, ref frameIdx, new Vector2(0f, 10f), weightPos, entities, finishEvents);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                Assert.NotEqual(AidLandslide, sink.HazardMeta[i].ActionId);
                Assert.NotEqual(AidWeightOfTheLand, sink.HazardMeta[i].ActionId);
                Assert.NotEqual(AidBombBurst, sink.HazardMeta[i].ActionId);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Cleaves_TrackTitanOnly_AndIgnoreBombBoulder()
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
                MakeNpc(BossEntityId, OidTitan, Vector2.Zero, targetId: Ally1Id),
                MakeNpc(BombEntityId, OidBomb, new Vector2(-10f, 0f), targetId: Ally1Id),
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 10f)),
                MakePlayerEntity(Ally1Id, new Vector2(10f, 0f))
            };
            Step(module, tracker, sink, 1000L, ref frameIdx, new Vector2(0f, 10f), new Vector2(10f, 0f), entities, Array.Empty<CombatEvent>());

            var mbCount = 0;
            var rbCount = 0;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidMountainBuster)
                {
                    mbCount++;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(21.25f, sink.Hazards[i].Param1, 1);
                }
                else if (sink.HazardMeta[i].ActionId == AidRockBuster)
                {
                    rbCount++;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(11.25f, sink.Hazards[i].Param1, 1);
                }
            }
            Assert.Equal(1, mbCount);
            Assert.Equal(1, rbCount);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
