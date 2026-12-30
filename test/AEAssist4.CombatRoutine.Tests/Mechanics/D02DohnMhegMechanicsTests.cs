using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for Dohn Mheg (d02dohn_mheg, Territory 821, CFC 649):
/// exercises all 3 bosses (Aenc Thon, Griaule, Aenc Thon Lord of the Lingering Gaze) via
/// SyncActiveBoss, verifies all 4 explicit CN Lumina SimpleAoeComponent durations and origins
/// (8852=4.0s CL, 8893=3.0s CL, 13550=4.0s CL, 13551=4.0s SA), ownership across all custom
/// components, and clean ResetRun teardown.
/// </summary>
public sealed class D02DohnMhegMechanicsTests
{
    private const uint TerritoryId = 821u;
    private const uint OidBoss1 = 0x3F2u;
    private const uint OidBoss2 = 0x98Eu;
    private const uint OidBoss3 = 0xF14u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Boss1EntityId = 0x4000_0100UL;
    private const ulong Boss2EntityId = 0x4000_0200UL;
    private const ulong Boss3EntityId = 0x4000_0300UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d02dohn_mheg_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d02dohn_mheg", "scripts", "D02dohnMhegEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d02dohn_mheg script compile failed: {loaded.ErrorSummary}");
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
        Level: 73,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 35_000u,
        MaxHp: 35_000u,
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

    private static EntitySnapshot MakeBoss(ulong objectId, uint dataId, Vector3 pos) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: pos,
        HitboxRadiusYalms: 3.5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 800_000u,
        MaxHp: 800_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc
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
                new(0, SelfPlayerId, JobId.Bard, 73, 35_000u, 35_000u, 10_000u, 10_000u, false)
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
    public void AllThreeBosses_ExplicitDurationsOriginsOwnershipAndReset()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Boss 1: Aenc Thon (8852=4.0s CL, 8893=3.0s CL; 8800/8840/7822/8857 owned; HM 62 owned).
            var b1Pos = new Vector3(0f, 0f, 30f);
            var b1Loc = new Vector3(8f, 0f, 36f);
            EntitySnapshot[] b1Entities = [MakeBoss(Boss1EntityId, OidBoss1, b1Pos)];
            var t1 = Step(script, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 35f), Boss1EntityId, b1Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, 8852u, 10_000L, (ushort)1, 1UL) { EffectPositionYalms = b1Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, 8893u, 10_000L, (ushort)2, 2UL) { EffectPositionYalms = b1Loc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 8800u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 8840u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 7822u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 8857u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 62u));
            var i8852 = FindHazardByAction(sink, 8852u);
            var i8893 = FindHazardByAction(sink, 8893u);
            Assert.True(i8852 >= 0 && i8893 >= 0);
            Assert.Equal(new Vector2(b1Loc.X, b1Loc.Z), sink.Hazards[i8852].Origin);
            Assert.InRange(sink.Hazards[i8852].EndSec - t1, 3.8f, 4.2f);
            Assert.Equal(new Vector2(b1Loc.X, b1Loc.Z), sink.Hazards[i8893].Origin);
            Assert.InRange(sink.Hazards[i8893].EndSec - t1, 2.8f, 3.2f);
            script.ActiveBossModule?.ResetRun();

            // Boss 2: Griaule ownership (8906 Swinge, 8915 Raidwide, tether 8899).
            var b2Pos = new Vector3(7.156f, 0f, -339.132f);
            EntitySnapshot[] b2Entities = [MakeBoss(Boss2EntityId, OidBoss2, b2Pos)];
            Step(script, tracker, sink, 30_000L, ref frameIdx, new Vector2(7f, -330f), Boss2EntityId, b2Entities, Array.Empty<CombatEvent>());
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 8906u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 8915u));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 8899u));
            script.ActiveBossModule?.ResetRun();

            // Boss 3: Aenc Thon Lord of the Lingering Gaze (13550=4.0s CL, 13551=4.0s SA).
            var b3Pos = new Vector3(-128.5f, 0f, -244f);
            var b3Loc = new Vector3(-120f, 0f, -236f);
            EntitySnapshot[] b3Entities = [MakeBoss(Boss3EntityId, OidBoss3, b3Pos)];
            var t3 = Step(script, tracker, sink, 60_000L, ref frameIdx, new Vector2(-128.5f, -238f), Boss3EntityId, b3Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 13550u, 60_000L, (ushort)1, 3UL) { EffectPositionYalms = b3Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 13551u, 60_000L, (ushort)2, 4UL) { EffectPositionYalms = b3Loc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13547u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13548u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13552u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13952u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13953u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13732u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 13708u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 15723u));
            var i13550 = FindHazardByAction(sink, 13550u);
            var i13551 = FindHazardByAction(sink, 13551u);
            Assert.True(i13550 >= 0 && i13551 >= 0);
            Assert.Equal(new Vector2(b3Loc.X, b3Loc.Z), sink.Hazards[i13550].Origin);
            Assert.InRange(sink.Hazards[i13550].EndSec - t3, 3.8f, 4.2f);
            Assert.Equal(new Vector2(b3Pos.X, b3Pos.Z), sink.Hazards[i13551].Origin);
            Assert.InRange(sink.Hazards[i13551].EndSec - t3, 3.8f, 4.2f);

            script.ActiveBossModule?.ResetRun();
            Step(script, tracker, sink, 60_100L, ref frameIdx, new Vector2(-128.5f, -238f), Boss3EntityId, b3Entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
