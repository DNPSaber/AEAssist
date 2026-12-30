using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for Mistwake (d12mistwake, Territory 1314, CFC 1064):
/// exercises all 3 bosses via SyncActiveBoss, verifies full ownership across all 9 migrated
/// SimpleAoeComponents and all 5 FFLogs headmarkers (218/342/524/558/641 plus 305/376),
/// confirms explicit CN Lumina cast durations and origins (including 45293 -> SourceActor and
/// live-log CastLocation for 45297/45302), and verifies clean ResetRun teardown.
/// </summary>
public sealed class D12MistwakeMechanicsTests
{
    private const uint TerritoryId = 1314u;
    private const uint OidBoss1 = 0x4841u;
    private const uint OidBoss2 = 0x4A77u;
    private const uint OidBoss3 = 0x4A65u;
    private const uint OidHelper3 = 19046u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Boss1EntityId = 0x4000_0100UL;
    private const ulong Boss2EntityId = 0x4000_0200UL;
    private const ulong Boss3EntityId = 0x4000_0300UL;
    private const ulong HelperEntityId = 0x4000_0310UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d12mistwake_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d12mistwake", "scripts", "D12MistwakeEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d12mistwake script compile failed: {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakePlayer(Vector2 posXZ, ulong targetId) => new(
        ObjectId: SelfPlayerId,
        JobId: JobId.Bard,
        Level: 100,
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
        CurrentTargetObjectId: targetId)
    {
        Role = JobRole.RangedDps
    };

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = true,
        bool isHostile = true,
        float hitboxRadius = 3f,
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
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
        ObjectKind = EntityObjectKind.BattleNpc,
        CastLocation = castLocation
    };

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        ulong targetId,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = MakePlayer(playerXZ, targetId),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Bard, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.RangedDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var active = script.SyncActiveBoss(in frame);
        var world = tracker.ProcessFrame(in frame, activeModule: active);
        sink.BeginFrame(world.NowSec);
        if (active is not null)
        {
            active.Update(in world);
            active.Emit(in world, sink);
        }
        return world.NowSec;
    }

    [Fact]
    public void AllThreeBosses_MigratedSimpleAoes_OwnershipDurationsOriginsAndReset()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Boss 1: Treno Catoblepas (43332/43335 CastLocation 5.0s; headmarkers 342/524/641).
            var b1Pos = new Vector3(84f, 0f, 370f);
            var b1CastLoc = new Vector3(92f, 0f, 378f);
            EntitySnapshot[] b1Entities = [MakeEntity(Boss1EntityId, OidBoss1, b1Pos, hitboxRadius: 4f)];
            var t1 = Step(script, tracker, sink, 10_000L, ref frameIdx, new Vector2(84f, 375f), Boss1EntityId, b1Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, 43332u, 10_000L, (ushort)1, 1UL) { EffectPositionYalms = b1CastLoc },
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, 43335u, 10_000L, (ushort)2, 2UL) { EffectPositionYalms = b1CastLoc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 43332u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 43335u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 43327u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 43329u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 342u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 524u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 641u));
            var b1CircleIdx = FindHazardByAction(sink, 43332u);
            var b1ConeIdx = FindHazardByAction(sink, 43335u);
            Assert.True(b1CircleIdx >= 0 && b1ConeIdx >= 0);
            Assert.Equal(new Vector2(b1CastLoc.X, b1CastLoc.Z), sink.Hazards[b1CircleIdx].Origin);
            Assert.InRange(sink.Hazards[b1CircleIdx].EndSec - t1, 4.8f, 5.2f);
            Assert.Equal(new Vector2(b1CastLoc.X, b1CastLoc.Z), sink.Hazards[b1ConeIdx].Origin);
            Assert.InRange(sink.Hazards[b1ConeIdx].EndSec - t1, 4.8f, 5.2f);
            script.ActiveBossModule?.ResetRun();

            // Boss 2: Amdusias (45337/45342 CastLocation 5.5s; headmarkers 218/305/376).
            var b2Pos = new Vector3(281f, 0f, -285f);
            var b2CastLoc = new Vector3(289f, 0f, -280f);
            EntitySnapshot[] b2Entities = [MakeEntity(Boss2EntityId, OidBoss2, b2Pos, hitboxRadius: 4f)];
            var t2 = Step(script, tracker, sink, 30_000L, ref frameIdx, new Vector2(281f, -280f), Boss2EntityId, b2Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss2EntityId, 45337u, 30_000L, (ushort)1, 3UL) { EffectPositionYalms = b2CastLoc },
                new CombatEvent(CombatEventKind.CastStarted, Boss2EntityId, 45342u, 30_000L, (ushort)2, 4UL) { EffectPositionYalms = b2CastLoc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 45337u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 45342u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 45348u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 45349u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 218u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 305u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 376u));
            var c1Idx = FindHazardByAction(sink, 45337u);
            var c2Idx = FindHazardByAction(sink, 45342u);
            Assert.True(c1Idx >= 0 && c2Idx >= 0);
            Assert.Equal(new Vector2(b2CastLoc.X, b2CastLoc.Z), sink.Hazards[c1Idx].Origin);
            Assert.InRange(sink.Hazards[c1Idx].EndSec - t2, 5.3f, 5.7f);
            Assert.Equal(new Vector2(b2CastLoc.X, b2CastLoc.Z), sink.Hazards[c2Idx].Origin);
            Assert.InRange(sink.Hazards[c2Idx].EndSec - t2, 5.3f, 5.7f);
            script.ActiveBossModule?.ResetRun();

            // Boss 3: Thundergust Griffin (45293 -> SourceActor 5.0s; 45296..45298 -> CastLocation 5.5s; 45302 -> CastLocation 6.0s).
            var b3Pos = new Vector3(281f, 0f, -620f);
            var helperPos = new Vector3(281f, 0f, -620f);
            var edgeCastLoc = new Vector3(281f, 0f, -640f);
            var decoyLoc = new Vector3(295f, 0f, -630f);
            EntitySnapshot[] b3Entities =
            [
                MakeEntity(Boss3EntityId, OidBoss3, b3Pos, hitboxRadius: 4f),
                MakeEntity(HelperEntityId, OidHelper3, helperPos, isTargetable: false, isHostile: false, hitboxRadius: 0.5f, castLocation: edgeCastLoc)
            ];
            var t3 = Step(script, tracker, sink, 60_000L, ref frameIdx, new Vector2(281f, -615f), Boss3EntityId, b3Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 45293u, 60_000L, (ushort)1, 5UL) { EffectPositionYalms = decoyLoc },
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, 45296u, 60_000L, (ushort)2, 6UL) { EffectPositionYalms = edgeCastLoc },
                new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, 45302u, 60_000L, (ushort)3, 7UL) { EffectPositionYalms = edgeCastLoc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 45293u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 45296u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 45297u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 45298u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 45302u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 45304u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 218u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 558u));

            var strikeIdx = FindHazardByAction(sink, 45293u);
            var boltIdx = FindHazardByAction(sink, 45296u);
            var rushIdx = FindHazardByAction(sink, 45302u);
            Assert.True(strikeIdx >= 0 && boltIdx >= 0 && rushIdx >= 0);
            Assert.Equal(new Vector2(b3Pos.X, b3Pos.Z), sink.Hazards[strikeIdx].Origin);
            Assert.InRange(sink.Hazards[strikeIdx].EndSec - t3, 4.8f, 5.2f);
            Assert.Equal(new Vector2(edgeCastLoc.X, edgeCastLoc.Z), sink.Hazards[boltIdx].Origin);
            Assert.InRange(sink.Hazards[boltIdx].EndSec - t3, 5.3f, 5.7f);
            Assert.Equal(new Vector2(edgeCastLoc.X, edgeCastLoc.Z), sink.Hazards[rushIdx].Origin);
            Assert.InRange(sink.Hazards[rushIdx].EndSec - t3, 5.8f, 6.2f);

            // ResetRun clears active hazards cleanly.
            script.ActiveBossModule?.ResetRun();
            Step(script, tracker, sink, 60_100L, ref frameIdx, new Vector2(281f, -615f), Boss3EntityId, b3Entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
