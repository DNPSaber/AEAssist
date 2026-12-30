using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for Anamnesis Anyder (d10anamnesis_anyder, Territory 898, CFC 714):
/// exercises all 3 bosses (Unknown, Kyklops, Rukshs Dheem) via SyncActiveBoss, verifies all 14
/// explicit CN Lumina SimpleAoeComponent durations and origins (including 19310=14.0s SA),
/// all 4 matched FFLogs player headmarkers (62/96/135/198), and clean ResetRun teardown.
/// </summary>
public sealed class D10AnamnesisAnyderMechanicsTests
{
    private const uint TerritoryId = 898u;
    private const uint OidUnknown = 0x2CD9u;
    private const uint OidKyklops = 0x2CFEu;
    private const uint OidRukshsDheem = 0x2CFFu;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d10anamnesis_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d10anamnesis_anyder", "scripts", "D10anamnesisAnyderEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d10anamnesis_anyder script compile failed: {loaded.ErrorSummary}");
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
        Level: 80,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 50_000u,
        MaxHp: 50_000u,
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
        HitboxRadiusYalms: 4f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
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
                new(0, SelfPlayerId, JobId.Bard, 80, 50_000u, 50_000u, 10_000u, 10_000u, false)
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
    public void AllThreeBosses_ExplicitDurationsOriginsHeadmarkersAndReset()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Boss 1: Unknown (19310=14.0s SA, 20007=5.0s CL, 19307=3.0s SA; HM 198 owned).
            var b1Pos = new Vector3(-40f, 0f, 290f);
            var b1Loc = new Vector3(-30f, 0f, 300f);
            EntitySnapshot[] b1Entities = [MakeBoss(Boss1EntityId, OidUnknown, b1Pos)];
            var t1 = Step(script, tracker, sink, 10_000L, ref frameIdx, new Vector2(-40f, 296f), Boss1EntityId, b1Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, 19310u, 10_000L, (ushort)1, 1UL) { EffectPositionYalms = b1Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, 20007u, 10_000L, (ushort)2, 2UL) { EffectPositionYalms = b1Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, 19307u, 10_000L, (ushort)3, 3UL) { EffectPositionYalms = b1Loc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 198u));
            var i19310 = FindHazardByAction(sink, 19310u);
            var i20007 = FindHazardByAction(sink, 20007u);
            var i19307 = FindHazardByAction(sink, 19307u);
            Assert.True(i19310 >= 0 && i20007 >= 0 && i19307 >= 0);
            Assert.Equal(new Vector2(b1Pos.X, b1Pos.Z), sink.Hazards[i19310].Origin);
            Assert.InRange(sink.Hazards[i19310].EndSec - t1, 13.8f, 14.2f);
            Assert.Equal(new Vector2(b1Loc.X, b1Loc.Z), sink.Hazards[i20007].Origin);
            Assert.InRange(sink.Hazards[i20007].EndSec - t1, 4.8f, 5.2f);
            Assert.Equal(new Vector2(b1Loc.X, b1Loc.Z), sink.Hazards[i19307].Origin);
            Assert.InRange(sink.Hazards[i19307].EndSec - t1, 2.8f, 3.2f);
            script.ActiveBossModule?.ResetRun();

            // Boss 2: Kyklops (19284/19285/19287=4.0s SA, 19286=3.0s CL; HM 62/96 owned).
            var b2Pos = new Vector3(20f, 0f, -80.1f);
            var b2Loc = new Vector3(28f, 0f, -72f);
            EntitySnapshot[] b2Entities = [MakeBoss(Boss2EntityId, OidKyklops, b2Pos)];
            var t2 = Step(script, tracker, sink, 40_000L, ref frameIdx, new Vector2(20f, -76f), Boss2EntityId, b2Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss2EntityId, 19284u, 40_000L, (ushort)1, 4UL) { EffectPositionYalms = b2Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss2EntityId, 19286u, 40_000L, (ushort)2, 5UL) { EffectPositionYalms = b2Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss2EntityId, 19287u, 40_000L, (ushort)3, 6UL) { EffectPositionYalms = b2Loc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 62u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 96u));
            var i19284 = FindHazardByAction(sink, 19284u);
            var i19286 = FindHazardByAction(sink, 19286u);
            var i19287 = FindHazardByAction(sink, 19287u);
            Assert.True(i19284 >= 0 && i19286 >= 0 && i19287 >= 0);
            Assert.Equal(new Vector2(b2Loc.X, b2Loc.Z), sink.Hazards[i19284].Origin);
            Assert.InRange(sink.Hazards[i19284].EndSec - t2, 3.8f, 4.2f);
            Assert.Equal(new Vector2(b2Loc.X, b2Loc.Z), sink.Hazards[i19286].Origin);
            Assert.InRange(sink.Hazards[i19286].EndSec - t2, 2.8f, 3.2f);
            Assert.Equal(new Vector2(b2Loc.X, b2Loc.Z), sink.Hazards[i19287].Origin);
            Assert.InRange(sink.Hazards[i19287].EndSec - t2, 3.8f, 4.2f);
            script.ActiveBossModule?.ResetRun();

            // Boss 3: Rukshs Dheem (19339=3.0s CL, 19337=5.0s SA, 19330=5.0s SA; HM 62/135/198 owned).
            var b3Pos = new Vector3(0f, 0f, -450f);
            var b3Loc = new Vector3(10f, 0f, -440f);
            EntitySnapshot[] b3Entities = [MakeBoss(Boss3EntityId, OidRukshsDheem, b3Pos)];
            var t3 = Step(script, tracker, sink, 70_000L, ref frameIdx, new Vector2(0f, -445f), Boss3EntityId, b3Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 19339u, 70_000L, (ushort)1, 7UL) { EffectPositionYalms = b3Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 19337u, 70_000L, (ushort)2, 8UL) { EffectPositionYalms = b3Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 19330u, 70_000L, (ushort)3, 9UL) { EffectPositionYalms = b3Loc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 62u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 135u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 198u));
            var i19339 = FindHazardByAction(sink, 19339u);
            var i19337 = FindHazardByAction(sink, 19337u);
            var i19330 = FindHazardByAction(sink, 19330u);
            Assert.True(i19339 >= 0 && i19337 >= 0 && i19330 >= 0);
            Assert.Equal(new Vector2(b3Loc.X, b3Loc.Z), sink.Hazards[i19339].Origin);
            Assert.InRange(sink.Hazards[i19339].EndSec - t3, 2.8f, 3.2f);
            Assert.Equal(new Vector2(b3Loc.X, b3Loc.Z), sink.Hazards[i19337].Origin);
            Assert.InRange(sink.Hazards[i19337].EndSec - t3, 4.8f, 5.2f);
            Assert.Equal(new Vector2(b3Loc.X, b3Loc.Z), sink.Hazards[i19330].Origin);
            Assert.InRange(sink.Hazards[i19330].EndSec - t3, 4.8f, 5.2f);

            script.ActiveBossModule?.ResetRun();
            Step(script, tracker, sink, 70_100L, ref frameIdx, new Vector2(0f, -445f), Boss3EntityId, b3Entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
