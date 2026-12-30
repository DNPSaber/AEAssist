using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for The Final Day Normal (t03endsinger, Territory 997, CFC 796):
/// verifies arena metadata, full action ownership across all 12 migrated SimpleAoeComponents,
/// 10 raidwides, spreads/tankbuster/knockback/Ekstasis, explicit CN Lumina cast durations and
/// SourceActor vs CastLocation origins (no 4.0s default truncation), Hubris tankbuster on ally,
/// and clean ResetRun teardown.
/// </summary>
public sealed class T03EndsingerMechanicsTests
{
    private const uint TerritoryId = 997u;
    private const uint BossDataId = 0x34F3u;
    private const uint HelperDataId = 13557u;

    private const uint AidCollision = 26199u;
    private const uint AidCelestialImpactLong = 26158u;
    private const uint AidCelestialImpactShort = 26171u;
    private const uint AidElegeiaRect = 26164u;
    private const uint AidStarCollision = 26619u;
    private const uint AidElenchosDouble = 26179u;
    private const uint AidElenchosSingle = 26180u;
    private const uint AidElenchosNarrowA = 26174u;
    private const uint AidElenchosNarrowB = 26175u;
    private const uint AidPoison = 26188u;
    private const uint AidCollapsedStar = 24142u;
    private const uint AidDescendants = 26182u;
    private const uint AidHubrisTb = 26195u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong HelperEntityId = 0x4000_0101UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t03endsinger_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t03endsinger", "scripts", "T03endsingerEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t03endsinger script compile failed: {loaded.ErrorSummary}");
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

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static int FindHazardByAction(EncounterMechanicSink sink, uint actionId)
    {
        for (var i = 0; i < sink.HazardMeta.Length; i++)
        {
            if (sink.HazardMeta[i].ActionId == actionId)
                return i;
        }
        return -1;
    }

    private static PlayerSnapshot MakePlayer(Vector2 posXZ) => new(
        ObjectId: SelfPlayerId,
        JobId: JobId.Bard,
        Level: 90,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 120_000u,
        MaxHp: 120_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: false,
        InCombat: true,
        CurrentTargetObjectId: BossEntityId)
    {
        Role = JobRole.RangedDps
    };

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Friendly,
        bool isTargetable = false,
        bool isHostile = false,
        float hitboxRadius = 0.5f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Bard, 90, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.RangedDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 90, 180_000u, 180_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(110f, 0f, 95f)
                }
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
    public void OwnedIds_AndArenaBounds_CoverAllMigratedMechanics()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            Assert.Equal("t03endsinger", module.DutyKey);
            Assert.Equal(TerritoryId, module.TerritoryId);

            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Circle, bounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), bounds.Center);
            Assert.Equal(20f, bounds.Param1);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            EntitySnapshot[] entities =
            [
                MakeEntity(BossEntityId, BossDataId, new Vector3(100f, 0f, 80f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f)
            ];
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 100f), entities, Array.Empty<CombatEvent>());

            var owned = sink.EngineOwnedActionIds;
            uint[] expected =
            [
                AidCollapsedStar, AidCollision, AidStarCollision, AidDescendants, AidPoison,
                AidElenchosNarrowA, AidElenchosNarrowB, AidElenchosDouble, AidElenchosSingle,
                AidElegeiaRect, AidCelestialImpactLong, AidCelestialImpactShort,
                26207u, 26208u, 26209u, 27481u, 26156u, 26618u, 26187u, 26242u, 26203u, 26206u,
                26205u, 26197u, 26190u, AidHubrisTb, 27754u, 26181u, 26183u, 26184u
            ];
            for (var i = 0; i < expected.Length; i++)
                Assert.True(ContainsId(owned, expected[i]), $"Missing owned action {expected[i]}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MigratedSimpleAoes_PreserveLuminaDurationsAndOrigins_AndResetCleanly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var bossPos = new Vector3(100f, 0f, 80f);
            var helperPos = new Vector3(88f, 0f, 96f);
            var decoyCastLoc = new Vector3(114f, 0f, 112f);
            var entities = new EntitySnapshot[]
            {
                MakeEntity(BossEntityId, BossDataId, bossPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeEntity(HelperEntityId, HelperDataId, helperPos, isCasting: false)
            };

            // 1. Collision (26199u, ta=true): CastLocation origin, 9.0s (not truncated to 4.0s).
            var t0 = Step(module, tracker, sink, 50_000L, ref frameIdx, new Vector2(100f, 105f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidCollision, 50_000L, (ushort)1, 1UL)
                {
                    EffectPositionYalms = decoyCastLoc
                }
            ]);
            var colIdx = FindHazardByAction(sink, AidCollision);
            Assert.True(colIdx >= 0);
            Assert.Equal(HazardKind.Circle, sink.Hazards[colIdx].Kind);
            Assert.Equal(new Vector2(decoyCastLoc.X, decoyCastLoc.Z), sink.Hazards[colIdx].Origin);
            Assert.Equal(15f, sink.Hazards[colIdx].Param1);
            Assert.InRange(sink.Hazards[colIdx].EndSec - t0, 8.8f, 9.2f);

            // Still alive well past 4.0s default.
            Step(module, tracker, sink, 57_000L, ref frameIdx, new Vector2(100f, 105f), entities, Array.Empty<CombatEvent>());
            Assert.True(FindHazardByAction(sink, AidCollision) >= 0);
            Step(module, tracker, sink, 57_100L, ref frameIdx, new Vector2(100f, 105f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidCollision, 57_100L, (ushort)1, 2UL)]);
            Assert.True(FindHazardByAction(sink, AidCollision) < 0);

            // 2. Celestial Impact (26158u: 7.0s SA) + Elenchos Double (26179u: 6.0s SA, p3=40) + Star Collision (26619u: 5.0s SA).
            var t1 = Step(module, tracker, sink, 70_000L, ref frameIdx, new Vector2(100f, 105f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidCelestialImpactLong, 70_000L, (ushort)1, 3UL) { EffectPositionYalms = decoyCastLoc },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidElenchosDouble, 70_000L, (ushort)2, 4UL) { EffectPositionYalms = decoyCastLoc },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidStarCollision, 70_000L, (ushort)3, 5UL) { EffectPositionYalms = decoyCastLoc }
            ]);
            var ciIdx = FindHazardByAction(sink, AidCelestialImpactLong);
            var edIdx = FindHazardByAction(sink, AidElenchosDouble);
            var scIdx = FindHazardByAction(sink, AidStarCollision);
            Assert.True(ciIdx >= 0 && edIdx >= 0 && scIdx >= 0);
            Assert.Equal(new Vector2(helperPos.X, helperPos.Z), sink.Hazards[ciIdx].Origin);
            Assert.InRange(sink.Hazards[ciIdx].EndSec - t1, 6.8f, 7.2f);
            Assert.Equal(new Vector2(decoyCastLoc.X, decoyCastLoc.Z), sink.Hazards[edIdx].Origin);
            Assert.Equal(40f, sink.Hazards[edIdx].Param3);
            Assert.InRange(sink.Hazards[edIdx].EndSec - t1, 5.8f, 6.2f);
            Assert.Equal(new Vector2(decoyCastLoc.X, decoyCastLoc.Z), sink.Hazards[scIdx].Origin);
            Assert.InRange(sink.Hazards[scIdx].EndSec - t1, 4.8f, 5.2f);

            // 3. Hubris tankbuster (26195u) on ally tank -> TankBuster hint + DeterministicStatic circle.
            var allyPos = new Vector3(110f, 0f, 95f);
            var entitiesWithAlly = new EntitySnapshot[]
            {
                MakeEntity(BossEntityId, BossDataId, bossPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 6f),
                MakeEntity(AllyPlayerId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
            };
            var t2 = Step(module, tracker, sink, 80_000L, ref frameIdx, new Vector2(96f, 105f), entitiesWithAlly,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidHubrisTb, 80_000L, (ushort)1, 6UL, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.HasLiveTankBusterTarget(AllyPlayerId, t2));
            var tbIdx = FindHazardByAction(sink, AidHubrisTb);
            Assert.True(tbIdx >= 0);
            Assert.Equal(HazardCertainty.DeterministicStatic, sink.Hazards[tbIdx].Certainty);
            Assert.Equal(new Vector2(allyPos.X, allyPos.Z), sink.Hazards[tbIdx].Origin);

            // 4. ResetRun wipes all active hazards cleanly.
            module.ResetRun();
            Step(module, tracker, sink, 80_100L, ref frameIdx, new Vector2(96f, 105f), entitiesWithAlly, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
