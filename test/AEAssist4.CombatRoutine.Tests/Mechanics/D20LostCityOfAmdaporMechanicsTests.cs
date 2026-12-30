using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d20lostcityofamdapor</c> (The Lost City of Amdapor, Territory 363, CFC 22):
/// verifies all three Boss circle arenas, isolation from hard mode d12lostcityofamdaporhard IDs,
/// explicit Lumina SimpleAoeComponent durations and SourceActor origins, boss-scoped cleaves (1900u/1882u),
/// ally-targeted 1890u Gravity Ball bait, and clean CastFinished teardown.
/// </summary>
public sealed class D20LostCityOfAmdaporMechanicsTests
{
    private const uint TerritoryAmdapor = 363u;
    private const uint OidDecayingGourmand = 0xA80u;
    private const uint OidArioch = 0xA8Du;
    private const uint OidDiabolos = 0xA7Cu;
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d20amdapor_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d20lostcityofamdapor", "scripts", "D20lostcityofamdaporEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d20lostcityofamdapor script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritoryAmdapor, frameIdx++),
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
    public void GourmandAndArioch_UseLuminaDurations_Scope1900Cleave_AndExcludeHardIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var seq = 1UL;

            // Boss 1 Gourmand: 1848u 2.0s SA rect, 941u 2.5s CL circle.
            var t1 = new EncounterWorldTracker();
            var s1 = new EncounterMechanicSink();
            var f1 = 1UL;
            var p1 = new Vector2(100f, -18f);
            var e1 = new[] { MakeNpc(BossEntityId, OidDecayingGourmand, p1) };
            var now1 = Step(script, t1, s1, 10_000L, ref f1, p1, e1,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1848u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(115f, 0f, -5f)
                },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 941u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(106f, 0f, -14f)
                }
            ], out var act1);
            Assert.Equal(ArenaShape.Circle, act1.CurrentBounds.Shape);
            uint[] hardIds = [5571u, 5573u, 5574u, 5583u, 5587u, 5595u, 5597u, 5600u, 5604u, 5757u];
            for (var i = 0; i < hardIds.Length; i++)
                Assert.False(ContainsId(s1.EngineOwnedActionIds, hardIds[i]));
            Assert.Equal(2, s1.Hazards.Length);
            for (var i = 0; i < s1.Hazards.Length; i++)
            {
                var aid = s1.HazardMeta[i].ActionId;
                if (aid == 1848u)
                {
                    Assert.Equal(2.0f, s1.Hazards[i].EndSec - now1, precision: 2);
                    Assert.Equal(p1.X, s1.Hazards[i].Origin.X, precision: 2);
                }
                else if (aid == 941u)
                {
                    Assert.Equal(2.5f, s1.Hazards[i].EndSec - now1, precision: 2);
                    Assert.Equal(106f, s1.Hazards[i].Origin.X, precision: 2);
                }
            }

            // Boss 2 Arioch: 1904u 2.5s SA, 1903u 3.0s SA, 1898u 2.5s SA; 1900u scoped to OidArioch.
            var t2 = new EncounterWorldTracker();
            var s2 = new EncounterMechanicSink();
            var f2 = 1UL;
            var p2 = new Vector2(-18f, 72f);
            var e2 = new[]
            {
                MakeNpc(BossEntityId, OidArioch, p2, targetId: AllyPlayerId),
                MakeNpc(AddEntityId, OidGenericAdd, p2 + new Vector2(-5f, 0f), targetId: AllyPlayerId)
            };
            var now2 = Step(script, t2, s2, 20_000L, ref f2, p2, e2,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1904u, 20_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(0f, 0f, 80f)
                },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1903u, 20_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1898u, 20_000L, 0, seq++, TargetObjectId: BossEntityId)
            ], out var act2);
            Assert.Equal(ArenaShape.Circle, act2.CurrentBounds.Shape);
            var boss1900 = 0;
            var add1900 = 0;
            for (var i = 0; i < s2.Hazards.Length; i++)
            {
                var aid = s2.HazardMeta[i].ActionId;
                if (aid == 1900u)
                {
                    if (s2.Hazards[i].OwnerEntityId == BossEntityId) boss1900++;
                    else if (s2.Hazards[i].OwnerEntityId == AddEntityId) add1900++;
                }
                else if (aid == 1904u) Assert.Equal(2.5f, s2.Hazards[i].EndSec - now2, precision: 2);
                else if (aid == 1903u) Assert.Equal(3.0f, s2.Hazards[i].EndSec - now2, precision: 2);
                else if (aid == 1898u) Assert.Equal(2.5f, s2.Hazards[i].EndSec - now2, precision: 2);
            }
            Assert.Equal(1, boss1900);
            Assert.Equal(0, add1900);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Diabolos_UsesLuminaDurations_Scopes1882Cleave_AndEmitsAllyBait1890()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var f = 1UL;
            var seq = 1UL;
            var p3 = new Vector2(0f, 0f);
            var e3 = new[]
            {
                MakeNpc(BossEntityId, OidDiabolos, p3, targetId: AllyPlayerId),
                MakeNpc(AddEntityId, OidGenericAdd, new Vector2(-6f, 0f), targetId: AllyPlayerId)
            };

            var now = Step(script, tracker, sink, 10_000L, ref f, p3, e3,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1895u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(4f, 0f, -5f)
                },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1894u, 10_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1890u, 10_000L, 0, seq++, TargetObjectId: AllyPlayerId)
            ], out var act3);

            Assert.Equal(ArenaShape.Circle, act3.CurrentBounds.Shape);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 1u));
            var boss1882 = 0;
            var add1882 = 0;
            var count1890 = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == 1882u)
                {
                    if (sink.Hazards[i].OwnerEntityId == BossEntityId) boss1882++;
                    else if (sink.Hazards[i].OwnerEntityId == AddEntityId) add1882++;
                }
                else if (aid == 1895u)
                {
                    Assert.Equal(3.0f, sink.Hazards[i].EndSec - now, precision: 2);
                    Assert.Equal(4f, sink.Hazards[i].Origin.X, precision: 2);
                }
                else if (aid == 1894u)
                {
                    Assert.Equal(HazardKind.Donut, sink.Hazards[i].Kind);
                    Assert.Equal(4.0f, sink.Hazards[i].EndSec - now, precision: 2);
                }
                else if (aid == 1890u)
                {
                    count1890++;
                    Assert.Equal(8f, sink.Hazards[i].Origin.X, precision: 2);
                }
            }
            Assert.Equal(1, boss1882);
            Assert.Equal(0, add1882);
            Assert.Equal(1, count1890);

            // CastFinished clears 1895/1894/1890 cleanly (live 1882 cleave remains for AllyPlayerId).
            Step(script, tracker, sink, 14_000L, ref f, p3, e3,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 1895u, 14_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 1894u, 14_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 1890u, 14_000L, 0, seq++, TargetObjectId: AllyPlayerId)
            ], out _);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(1882u, sink.HazardMeta[0].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
