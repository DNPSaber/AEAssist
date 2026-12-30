using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d14hullbreakerislehard</c> (Hullbreaker Isle Hard, Territory 557, CFC 172):
/// verifies all three Boss polygon arenas, isolation from normal mode d23hullbreakerisle IDs,
/// explicit Lumina/FFLogs SimpleAoeComponent durations and SourceActor origins, removal of duplicate
/// 6135u SimpleAoe/BaitAway emission, boss-scoped 6129u cleave, and Ymir tether/icon ownership.
/// </summary>
public sealed class D14HullbreakerIsleHardMechanicsTests
{
    private const uint TerritoryHullbreakerHard = 557u;
    private const uint OidSanguineSirens = 0x1638u;
    private const uint OidYmir = 0x1643u;
    private const uint OidSlafyrsyn = 0x1646u;
    private const uint OidSlafyrsynAdd = 0x1647u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d14hullhard_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d14hullbreakerislehard", "scripts", "D14hullbreakerislehardEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d14hullbreakerislehard script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: 500_000u,
        MaxHp: 500_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryHullbreakerHard, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 60,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 25_000u,
                MaxHp: 25_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 60, 25_000u, 25_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.WhiteMage, 60, 20_000u, 20_000u, 10_000u, 10_000u, false)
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
    public void SanguineSirensAndYmir_UseExactDurations_AndExcludeNormalModeIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var seq = 1UL;

            // Boss 1 Sanguine Sirens: 1003u 3.5s SA, 6109u 3.0s SA, 6110u 3.0s SA, 6112u 3.0s CL.
            var t1 = new EncounterWorldTracker();
            var s1 = new EncounterMechanicSink();
            var f1 = 1UL;
            var p1 = new Vector2(220f, -14f);
            var e1 = new[] { MakeNpc(BossEntityId, OidSanguineSirens, p1) };
            var now1 = Step(script, t1, s1, 10_000L, ref f1, p1, e1,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 1003u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(240f, 0f, 0f)
                },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 6110u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(240f, 0f, 0f)
                },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 6112u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(225f, 0f, -10f)
                }
            ], out var act1);

            Assert.Equal(ArenaShape.ComplexPolygon, act1.CurrentBounds.Shape);
            Assert.True(ContainsId(s1.EngineOwnedActionIds, 1003u));
            uint[] normalIds = [2206u, 2208u, 2209u, 2210u, 2212u, 2218u, 2228u, 2230u, 361u];
            for (var i = 0; i < normalIds.Length; i++)
                Assert.False(ContainsId(s1.EngineOwnedActionIds, normalIds[i]));

            Assert.Equal(3, s1.Hazards.Length);
            for (var i = 0; i < s1.Hazards.Length; i++)
            {
                var aid = s1.HazardMeta[i].ActionId;
                if (aid == 1003u)
                {
                    Assert.Equal(3.5f, s1.Hazards[i].EndSec - now1, precision: 2);
                    Assert.Equal(240f, s1.Hazards[i].Origin.X, precision: 2);
                }
                else if (aid == 6110u)
                {
                    Assert.Equal(3.0f, s1.Hazards[i].EndSec - now1, precision: 2);
                    Assert.Equal(p1.X, s1.Hazards[i].Origin.X, precision: 2);
                }
                else if (aid == 6112u)
                {
                    Assert.Equal(3.0f, s1.Hazards[i].EndSec - now1, precision: 2);
                    Assert.Equal(225f, s1.Hazards[i].Origin.X, precision: 2);
                }
            }

            // Boss 2 Ymir: owns tether 50u and icon 67u; 6116u 3.0s CL; 6122u left to AutoHazardSensor.
            var t2 = new EncounterWorldTracker();
            var s2 = new EncounterMechanicSink();
            var f2 = 1UL;
            var p2 = new Vector2(-80f, -124f);
            var e2 = new[] { MakeNpc(BossEntityId, OidYmir, p2) };
            var now2 = Step(script, t2, s2, 20_000L, ref f2, p2, e2,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 6116u, 20_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(-75f, 0f, -120f)
                }
            ], out var act2);
            Assert.Equal(ArenaShape.ComplexPolygon, act2.CurrentBounds.Shape);
            Assert.True(ContainsId(s2.EngineOwnedTetherIds, 50u));
            Assert.True(ContainsId(s2.EngineOwnedHeadmarkerIds, 67u));
            Assert.False(ContainsId(s2.EngineOwnedActionIds, 6122u));
            Assert.Equal(1, s2.Hazards.Length);
            Assert.Equal(3.0f, s2.Hazards[0].EndSec - now2, precision: 2);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Slafyrsyn_RemovesDuplicate6135_UsesFiveSecondBait_AndScopes6129Cleave()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var f = 1UL;
            var seq = 1UL;
            var bossPos = new Vector2(-354f, 56f);
            var addPos = new Vector2(-345f, 56f);
            var ents = new[]
            {
                MakeNpc(BossEntityId, OidSlafyrsyn, bossPos, targetId: AllyPlayerId),
                MakeNpc(AddEntityId, OidSlafyrsynAdd, addPos, targetId: AllyPlayerId)
            };

            // Verify 6135u on an ally emits exactly ONE hazard (from BaitAwayComponent, 5.0s duration - no duplicate 4.0s SimpleAoe).
            var now = Step(script, tracker, sink, 10_000L, ref f, bossPos + new Vector2(0f, 6f), ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 6135u, 10_000L, 0, seq++, TargetObjectId: AllyPlayerId)
                {
                    EffectPositionYalms = new Vector3(bossPos.X + 8f, 0f, bossPos.Y + 6f)
                }
            ], out var active);
            Assert.Equal(ArenaShape.ComplexPolygon, active.CurrentBounds.Shape);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 6135u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 1u));

            var count6135 = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 6135u)
                {
                    count6135++;
                    Assert.Equal(5.0f, sink.Hazards[i].EndSec - now, precision: 2);
                    Assert.Equal(bossPos.X + 8f, sink.Hazards[i].Origin.X, precision: 2);
                }
            }
            Assert.Equal(1, count6135);

            // Verify 6129u 20.6y cone cleave is emitted ONLY by boss (OidSlafyrsyn), never by add (OidSlafyrsynAdd).
            var countBoss6129 = 0;
            var countAdd6129 = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 6129u)
                {
                    if (sink.Hazards[i].OwnerEntityId == BossEntityId)
                        countBoss6129++;
                    else if (sink.Hazards[i].OwnerEntityId == AddEntityId)
                        countAdd6129++;
                }
            }
            Assert.Equal(1, countBoss6129);
            Assert.Equal(0, countAdd6129);

            // CastFinished clears 6135u cleanly.
            Step(script, tracker, sink, 15_000L, ref f, bossPos + new Vector2(0f, 6f), ents,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 6135u, 15_000L, 0, seq++, TargetObjectId: AllyPlayerId)
            ], out _);
            var remaining6135 = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 6135u)
                    remaining6135++;
            }
            Assert.Equal(0, remaining6135);

            // Verify 6135u targeting self emits NO self-chasing circle (BaitAwayComponent skips selfId circle).
            Step(script, tracker, sink, 16_000L, ref f, bossPos + new Vector2(0f, 6f), ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 6135u, 16_000L, 0, seq++, TargetObjectId: SelfPlayerId)
            ], out _);
            var selfCount6135 = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 6135u)
                    selfCount6135++;
            }
            Assert.Equal(0, selfCount6135);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
