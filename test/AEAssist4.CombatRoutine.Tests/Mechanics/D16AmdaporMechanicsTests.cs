using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d16amdapor</c> (Amdapor Keep, Territory 167, CFC 14):
/// verifies all three Boss arenas, isolation from hard mode d31amdaporkeephard IDs,
/// explicit Lumina SimpleAoeComponent durations and SourceActor origins (including 1087u 7.0s, 1046u 2.0s, 584u 1.0s),
/// boss-scoped cleaves (1083u/1072u), and clean CastFinished teardown.
/// </summary>
public sealed class D16AmdaporMechanicsTests
{
    private const uint TerritoryAmdaporKeep = 167u;
    private const uint OidPsycheflayer = 0x5D1u;
    private const uint OidDemonWall = 0x283u;
    private const uint OidAnantaboga = 0x5CCu;
    private const uint OidGenericAdd = 0x999u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d16amdapor_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d16amdapor", "scripts", "D16amdaporEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d16amdapor script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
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
            // Ignore transient temp cleanup failures.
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

    private static EntitySnapshot MakeNpc(ulong entityId, uint dataId, Vector2 posXZ, ulong? targetId = null) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 3f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 200_000u,
        MaxHp: 200_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: targetId ?? SelfPlayerId)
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
        EntitySnapshot[] entities,
        CombatEvent[] events,
        out EncounterModule active)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryAmdaporKeep, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 50,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 12_000u,
                MaxHp: 12_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsDead: false,
                InCombat: true,
                CurrentTargetObjectId: entities.Length > 0 ? entities[0].ObjectId : null)
            {
                Role = JobRole.Tank
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 50, 12_000u, 12_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.WhiteMage, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(playerXZ.X + 8f, 0f, playerXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        active = Assert.IsAssignableFrom<EncounterModule>(script.SyncActiveBoss(in frame));
        var world = tracker.ProcessFrame(in frame, activeModule: active);
        sink.BeginFrame(world.NowSec);
        active.Update(in world);
        active.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void PsycheflayerAndDemonWall_UseLuminaDurations_Scope1083_AndExcludeHardIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var seq = 1UL;

            // Boss 1 Psycheflayer: 1087u 7.0s SA, 1086u 2.5s SA, 1084u 3.0s CL; 1083u scoped to OidPsycheflayer.
            var t1 = new EncounterWorldTracker();
            var s1 = new EncounterMechanicSink();
            var f1 = 1UL;
            var p1 = new Vector2(-29f, 0f);
            var e1 = new[]
            {
                MakeNpc(BossEntityId, OidPsycheflayer, p1, targetId: AllyPlayerId),
                MakeNpc(AddEntityId, OidGenericAdd, p1 + new Vector2(-5f, 0f), targetId: AllyPlayerId)
            };
            var now1 = Step(script, t1, s1, 10_000L, ref f1, p1, e1,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1087u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(-10f, 0f, 10f)
                },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1086u, 10_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1084u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(-24f, 0f, 5f)
                }
            ], out var act1);
            Assert.Equal(ArenaShape.Circle, act1.CurrentBounds.Shape);
            uint[] hardIds = [3164u, 3165u, 3166u, 3167u, 3169u, 3170u, 3173u, 3179u, 3180u, 3182u, 3183u, 3186u, 3188u];
            for (var i = 0; i < hardIds.Length; i++)
                Assert.False(ContainsId(s1.EngineOwnedActionIds, hardIds[i]));

            var boss1083 = 0;
            var add1083 = 0;
            for (var i = 0; i < s1.Hazards.Length; i++)
            {
                var aid = s1.HazardMeta[i].ActionId;
                if (aid == 1083u)
                {
                    if (s1.Hazards[i].OwnerEntityId == BossEntityId) boss1083++;
                    else if (s1.Hazards[i].OwnerEntityId == AddEntityId) add1083++;
                }
                else if (aid == 1087u)
                {
                    Assert.Equal(7.0f, s1.Hazards[i].EndSec - now1, precision: 2);
                    Assert.Equal(p1.X, s1.Hazards[i].Origin.X, precision: 2);
                }
                else if (aid == 1086u) Assert.Equal(2.5f, s1.Hazards[i].EndSec - now1, precision: 2);
                else if (aid == 1084u)
                {
                    Assert.Equal(3.0f, s1.Hazards[i].EndSec - now1, precision: 2);
                    Assert.Equal(-24f, s1.Hazards[i].Origin.X, precision: 2);
                }
            }
            Assert.Equal(1, boss1083);
            Assert.Equal(0, add1083);

            // Boss 2 Demon Wall: 1046u 2.0s SA, 1045u 3.0s SA.
            var t2 = new EncounterWorldTracker();
            var s2 = new EncounterMechanicSink();
            var f2 = 1UL;
            var p2 = new Vector2(200f, -131f);
            var e2 = new[] { MakeNpc(BossEntityId, OidDemonWall, p2) };
            var now2 = Step(script, t2, s2, 20_000L, ref f2, p2 + new Vector2(0f, 10f), e2,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1046u, 20_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(210f, 0f, -120f)
                },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1045u, 20_000L, 0, seq++, TargetObjectId: BossEntityId)
            ], out var act2);
            Assert.Equal(ArenaShape.Rect, act2.CurrentBounds.Shape);
            Assert.InRange(act2.CurrentBounds.HalfWidthOrRadius, 7.0f, 8.0f);
            Assert.Equal(2, s2.Hazards.Length);
            for (var i = 0; i < s2.Hazards.Length; i++)
            {
                var aid = s2.HazardMeta[i].ActionId;
                if (aid == 1046u)
                {
                    Assert.Equal(2.0f, s2.Hazards[i].EndSec - now2, precision: 2);
                    Assert.Equal(p2.X, s2.Hazards[i].Origin.X, precision: 2);
                }
                else if (aid == 1045u)
                    Assert.Equal(3.0f, s2.Hazards[i].EndSec - now2, precision: 2);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Anantaboga_UsesLuminaDurations_Scopes1072Cleave_AndClearsOnCastFinished()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var f = 1UL;
            var seq = 1UL;
            var p3 = new Vector2(10f, 0f);
            var e3 = new[]
            {
                MakeNpc(BossEntityId, OidAnantaboga, p3, targetId: AllyPlayerId),
                MakeNpc(AddEntityId, OidGenericAdd, new Vector2(4f, 0f), targetId: AllyPlayerId)
            };

            var now = Step(script, tracker, sink, 10_000L, ref f, p3, e3,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1077u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(14f, 0f, -4f)
                },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1073u, 10_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 584u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
            ], out var act3);

            Assert.Equal(ArenaShape.Rect, act3.CurrentBounds.Shape);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 1074u));
            var boss1072 = 0;
            var add1072 = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == 1072u)
                {
                    if (sink.Hazards[i].OwnerEntityId == BossEntityId) boss1072++;
                    else if (sink.Hazards[i].OwnerEntityId == AddEntityId) add1072++;
                }
                else if (aid == 1077u) Assert.Equal(3.5f, sink.Hazards[i].EndSec - now, precision: 2);
                else if (aid == 1073u) Assert.Equal(2.5f, sink.Hazards[i].EndSec - now, precision: 2);
                else if (aid == 584u) Assert.Equal(1.0f, sink.Hazards[i].EndSec - now, precision: 2);
            }
            Assert.Equal(1, boss1072);
            Assert.Equal(0, add1072);

            Step(script, tracker, sink, 13_500L, ref f, p3, e3,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 1077u, 13_500L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 1073u, 13_500L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 584u, 13_500L, 0, seq++, TargetObjectId: BossEntityId)
            ], out _);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(1072u, sink.HazardMeta[0].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
