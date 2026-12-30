using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for The Dead Ends (d06dead_ends, Territory 973, CFC 792):
/// exercises all 3 bosses (Caustic Grebuloff, Peacekeeper, Ra-la) via SyncActiveBoss,
/// verifies all 9 explicit CN Lumina SimpleAoeComponent durations and origins (no 4.0s
/// default truncation), all 4 matched FFLogs player headmarkers (62/139/218/230),
/// and clean ResetRun teardown.
/// </summary>
public sealed class D06DeadEndsMechanicsTests
{
    private const uint TerritoryId = 973u;
    private const uint OidGrebuloff = 0x34C4u;
    private const uint OidPeacekeeper = 0x34C6u;
    private const uint OidRala = 0x34C7u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d06dead_ends_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d06dead_ends", "scripts", "D06deadEndsEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d06dead_ends script compile failed: {loaded.ErrorSummary}");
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
        Level: 90,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 80_000u,
        MaxHp: 80_000u,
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
        CurrentHp: 1_500_000u,
        MaxHp: 1_500_000u,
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
                new(0, SelfPlayerId, JobId.Bard, 90, 80_000u, 80_000u, 10_000u, 10_000u, false)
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

            // Boss 1: Grebuloff (25918=4.0s CL; HM 62/139/218 owned).
            var b1Pos = new Vector3(266.5f, 0f, -178f);
            var b1Loc = new Vector3(274f, 0f, -170f);
            EntitySnapshot[] b1Entities = [MakeBoss(Boss1EntityId, OidGrebuloff, b1Pos)];
            var t1 = Step(script, tracker, sink, 10_000L, ref frameIdx, new Vector2(266.5f, -174f), Boss1EntityId, b1Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, 25918u, 10_000L, (ushort)1, 1UL) { EffectPositionYalms = b1Loc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 62u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 139u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 218u));
            var i25918 = FindHazardByAction(sink, 25918u);
            Assert.True(i25918 >= 0);
            Assert.Equal(new Vector2(b1Loc.X, b1Loc.Z), sink.Hazards[i25918].Origin);
            Assert.InRange(sink.Hazards[i25918].EndSec - t1, 3.8f, 4.2f);
            script.ActiveBossModule?.ResetRun();

            // Boss 2: Peacekeeper (28352=5.0s SA, 25934=7.0s SA, 25927=4.0s SA; HM 139/230 owned).
            var b2Pos = new Vector3(-105f, 0f, -210f);
            var b2Decoy = new Vector3(-95f, 0f, -200f);
            EntitySnapshot[] b2Entities = [MakeBoss(Boss2EntityId, OidPeacekeeper, b2Pos)];
            var t2 = Step(script, tracker, sink, 30_000L, ref frameIdx, new Vector2(-105f, -205f), Boss2EntityId, b2Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss2EntityId, 28352u, 30_000L, (ushort)1, 2UL) { EffectPositionYalms = b2Decoy },
                new CombatEvent(CombatEventKind.CastStarted, Boss2EntityId, 25934u, 30_000L, (ushort)2, 3UL) { EffectPositionYalms = b2Decoy },
                new CombatEvent(CombatEventKind.CastStarted, Boss2EntityId, 25927u, 30_000L, (ushort)3, 4UL) { EffectPositionYalms = b2Decoy }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 139u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 230u));
            var i28352 = FindHazardByAction(sink, 28352u);
            var i25934 = FindHazardByAction(sink, 25934u);
            var i25927 = FindHazardByAction(sink, 25927u);
            Assert.True(i28352 >= 0 && i25934 >= 0 && i25927 >= 0);
            Assert.Equal(new Vector2(b2Decoy.X, b2Decoy.Z), sink.Hazards[i28352].Origin);
            Assert.InRange(sink.Hazards[i28352].EndSec - t2, 4.8f, 5.2f);
            Assert.Equal(new Vector2(b2Pos.X, b2Pos.Z), sink.Hazards[i25934].Origin);
            Assert.InRange(sink.Hazards[i25934].EndSec - t2, 6.8f, 7.2f);
            Assert.Equal(new Vector2(b2Pos.X, b2Pos.Z), sink.Hazards[i25927].Origin);
            Assert.InRange(sink.Hazards[i25927].EndSec - t2, 3.8f, 4.2f);
            script.ActiveBossModule?.ResetRun();

            // Boss 3: Ra-la (25943/25944=7.0s SA, 25940=4.0s SA, 25951=3.0s SA, 25939=6.0s SA; HM 62/139 owned).
            var b3Pos = new Vector3(-380f, 0f, -135f);
            var b3Decoy = new Vector3(-368f, 0f, -125f);
            EntitySnapshot[] b3Entities = [MakeBoss(Boss3EntityId, OidRala, b3Pos)];
            var t3 = Step(script, tracker, sink, 60_000L, ref frameIdx, new Vector2(-380f, -130f), Boss3EntityId, b3Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 25943u, 60_000L, (ushort)1, 5UL) { EffectPositionYalms = b3Decoy },
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 25940u, 60_000L, (ushort)2, 6UL) { EffectPositionYalms = b3Decoy },
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 25951u, 60_000L, (ushort)3, 7UL) { EffectPositionYalms = b3Decoy },
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, 25939u, 60_000L, (ushort)4, 8UL) { EffectPositionYalms = b3Decoy }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 62u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 139u));
            var i25943 = FindHazardByAction(sink, 25943u);
            var i25940 = FindHazardByAction(sink, 25940u);
            var i25951 = FindHazardByAction(sink, 25951u);
            var i25939 = FindHazardByAction(sink, 25939u);
            Assert.True(i25943 >= 0 && i25940 >= 0 && i25951 >= 0 && i25939 >= 0);
            Assert.Equal(new Vector2(b3Decoy.X, b3Decoy.Z), sink.Hazards[i25943].Origin);
            Assert.InRange(sink.Hazards[i25943].EndSec - t3, 6.8f, 7.2f);
            Assert.Equal(new Vector2(b3Decoy.X, b3Decoy.Z), sink.Hazards[i25940].Origin);
            Assert.InRange(sink.Hazards[i25940].EndSec - t3, 3.8f, 4.2f);
            Assert.Equal(new Vector2(b3Decoy.X, b3Decoy.Z), sink.Hazards[i25951].Origin);
            Assert.InRange(sink.Hazards[i25951].EndSec - t3, 2.8f, 3.2f);
            Assert.Equal(new Vector2(b3Pos.X, b3Pos.Z), sink.Hazards[i25939].Origin);
            Assert.InRange(sink.Hazards[i25939].EndSec - t3, 5.8f, 6.2f);

            // ResetRun clears active hazards cleanly.
            script.ActiveBossModule?.ResetRun();
            Step(script, tracker, sink, 60_100L, ref frameIdx, new Vector2(-380f, -130f), Boss3EntityId, b3Entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
