using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for The Underkeep (d10underkeep, Territory 1266, CFC 1027):
/// exercises all 3 bosses (Gargant, Soldier S0, Valia Pira) via SyncActiveBoss, verifies all 7
/// explicit SimpleAoeComponent durations and origins (no 4.0s default truncation), all 6 FFLogs
/// headmarkers (218/376/525/558/586/591), and clean ResetRun teardown.
/// </summary>
public sealed class D10UnderkeepMechanicsTests
{
    private const uint TerritoryId = 1266u;
    private const uint OidGargant = 0x4791u;
    private const uint OidSoldierS0 = 0x47ADu;
    private const uint OidValiaPira = 0x478Eu;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d10underkeep_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d10underkeep", "scripts", "D10underkeepEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d10underkeep script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: 2_000_000u,
        MaxHp: 2_000_000u,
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
    public void AllThreeBosses_ExplicitDurationsOriginsHeadmarkersAndReset()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Boss 1: Gargant (43161=6.0s CL, 42546=4.0s CL, 42543=3.5s SA, HM 558 owned via 43160).
            var b1Pos = new Vector3(-248f, 0f, 122f);
            var b1Loc = new Vector3(-240f, 0f, 128f);
            EntitySnapshot[] b1Entities = [MakeBoss(Boss1EntityId, OidGargant, b1Pos)];
            var t1 = Step(script, tracker, sink, 10_000L, ref frameIdx, new Vector2(-248f, 126f), Boss1EntityId, b1Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, 43161u, 10_000L, (ushort)1, 1UL) { EffectPositionYalms = b1Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, 42546u, 10_000L, (ushort)2, 2UL) { EffectPositionYalms = b1Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, 42543u, 10_000L, (ushort)3, 3UL) { EffectPositionYalms = b1Loc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 558u));
            var i43161 = FindHazardByAction(sink, 43161u);
            var i42546 = FindHazardByAction(sink, 42546u);
            var i42543 = FindHazardByAction(sink, 42543u);
            Assert.True(i43161 >= 0 && i42546 >= 0 && i42543 >= 0);
            Assert.Equal(new Vector2(b1Loc.X, b1Loc.Z), sink.Hazards[i43161].Origin);
            Assert.InRange(sink.Hazards[i43161].EndSec - t1, 5.8f, 6.2f);
            Assert.Equal(new Vector2(b1Loc.X, b1Loc.Z), sink.Hazards[i42546].Origin);
            Assert.InRange(sink.Hazards[i42546].EndSec - t1, 3.8f, 4.2f);
            Assert.Equal(new Vector2(b1Loc.X, b1Loc.Z), sink.Hazards[i42543].Origin);
            Assert.InRange(sink.Hazards[i42543].EndSec - t1, 3.3f, 3.7f);
            script.ActiveBossModule?.ResetRun();

            // Boss 2: Soldier S0 (42573=5.0s SA, HM 218 owned via 43136 TB hint, HM 591 via 42575).
            var b2Pos = new Vector3(0f, 0f, -182f);
            var b2Loc = new Vector3(10f, 0f, -175f);
            EntitySnapshot[] b2Entities = [MakeBoss(Boss2EntityId, OidSoldierS0, b2Pos)];
            var t2 = Step(script, tracker, sink, 30_000L, ref frameIdx, new Vector2(0f, -178f), Boss2EntityId, b2Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss2EntityId, 42573u, 30_000L, (ushort)1, 4UL) { EffectPositionYalms = b2Loc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 218u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 591u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 43136u));
            var i42573 = FindHazardByAction(sink, 42573u);
            Assert.True(i42573 >= 0);
            Assert.Equal(new Vector2(b2Loc.X, b2Loc.Z), sink.Hazards[i42573].Origin);
            Assert.InRange(sink.Hazards[i42573].EndSec - t2, 4.8f, 5.2f);
            script.ActiveBossModule?.ResetRun();

            // Boss 3: Valia Pira (42738=5.0s SA, 42521=7.3s SA, 43130=7.0s SA; HM 376/525/586 owned).
            var b3Pos = new Vector3(0f, 0f, -331f);
            var b3Loc = new Vector3(12f, 0f, -320f);
            EntitySnapshot[] b3Entities = [MakeBoss(Boss3EntityId, OidValiaPira, b3Pos)];
            var t3 = Step(script, tracker, sink, 60_000L, ref frameIdx, new Vector2(0f, -325f), Boss3EntityId, b3Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 42738u, 60_000L, (ushort)1, 5UL) { EffectPositionYalms = b3Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 42521u, 60_000L, (ushort)2, 6UL) { EffectPositionYalms = b3Loc },
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 43130u, 60_000L, (ushort)3, 7UL) { EffectPositionYalms = b3Loc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 376u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 525u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 586u));
            var i42738 = FindHazardByAction(sink, 42738u);
            var i42521 = FindHazardByAction(sink, 42521u);
            var i43130 = FindHazardByAction(sink, 43130u);
            Assert.True(i42738 >= 0 && i42521 >= 0 && i43130 >= 0);
            Assert.Equal(new Vector2(b3Loc.X, b3Loc.Z), sink.Hazards[i42738].Origin);
            Assert.InRange(sink.Hazards[i42738].EndSec - t3, 4.8f, 5.2f);
            Assert.Equal(new Vector2(b3Loc.X, b3Loc.Z), sink.Hazards[i42521].Origin);
            Assert.InRange(sink.Hazards[i42521].EndSec - t3, 7.1f, 7.5f);
            Assert.Equal(new Vector2(b3Loc.X, b3Loc.Z), sink.Hazards[i43130].Origin);
            Assert.InRange(sink.Hazards[i43130].EndSec - t3, 6.8f, 7.2f);

            // ResetRun clears active hazards cleanly.
            script.ActiveBossModule?.ResetRun();
            Step(script, tracker, sink, 60_100L, ref frameIdx, new Vector2(0f, -325f), Boss3EntityId, b3Entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
