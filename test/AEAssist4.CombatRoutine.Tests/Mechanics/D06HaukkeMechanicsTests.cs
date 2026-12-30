using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d06haukke</c> (Haukke Manor, Territory 1040, CFC 6, 6.1 rework):
/// verifies all three Boss polygon arenas, isolation from hard mode d19haukkemanorhard IDs,
/// explicit Lumina SimpleAoeComponent durations and SourceActor origins (705u/855u/860u/28646u),
/// boss-scoped 489u Sweet Steel cleave, manual Mitigation 28649u ownership, and clean CastFinished teardown.
/// </summary>
public sealed class D06HaukkeMechanicsTests
{
    private const uint TerritoryHaukke = 1040u;
    private const uint OidManorClaviger = 0x110u;
    private const uint OidManorSteward = 0x112u;
    private const uint OidLadyAmandine = 0x38A8u;
    private const uint OidGenericAdd = 0x123u;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d06haukke_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d06haukke", "scripts", "D06haukkeEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d06haukke script compile failed: {loaded.ErrorSummary}");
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
        HitboxRadiusYalms: 2f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 40_000u,
        MaxHp: 40_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryHaukke, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 28,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 2_000u,
                MaxHp: 2_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 28, 2_000u, 2_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.WhiteMage, 28, 1_500u, 1_500u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(playerXZ.X + 6f, 0f, playerXZ.Y)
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
    public void Claviger_Scopes489Cleave_UsesLuminaDurations_AndExcludesHardModeIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var f = 1UL;
            var seq = 1UL;
            var bossPos = new Vector2(0.3f, 0.1f);
            var addPos = new Vector2(-4f, 0f);
            var ents = new[]
            {
                MakeNpc(BossEntityId, OidManorClaviger, bossPos, targetId: AllyPlayerId),
                MakeNpc(AddEntityId, OidGenericAdd, addPos, targetId: AllyPlayerId)
            };

            var now = Step(script, tracker, sink, 10_000L, ref f, bossPos, ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 705u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(12f, 0f, 10f)
                },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 855u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(5f, 0f, 3f)
                }
            ], out var active);

            Assert.Equal(ArenaShape.ComplexPolygon, active.CurrentBounds.Shape);
            // Exclude hard mode d19haukkemanorhard IDs.
            uint[] hardIds = [1698u, 1701u, 1704u, 1706u, 1708u, 1709u, 1714u, 1716u, 1717u, 1724u, 1762u, 854u];
            for (var i = 0; i < hardIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, hardIds[i]));

            var boss489 = 0;
            var add489 = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == 489u)
                {
                    if (sink.Hazards[i].OwnerEntityId == BossEntityId) boss489++;
                    else if (sink.Hazards[i].OwnerEntityId == AddEntityId) add489++;
                }
                else if (aid == 705u)
                {
                    Assert.Equal(4.0f, sink.Hazards[i].EndSec - now, precision: 2);
                    Assert.Equal(bossPos.X, sink.Hazards[i].Origin.X, precision: 2);
                    Assert.Equal(bossPos.Y, sink.Hazards[i].Origin.Y, precision: 2);
                }
                else if (aid == 855u)
                {
                    Assert.Equal(3.0f, sink.Hazards[i].EndSec - now, precision: 2);
                    Assert.Equal(5f, sink.Hazards[i].Origin.X, precision: 2);
                    Assert.Equal(3f, sink.Hazards[i].Origin.Y, precision: 2);
                }
            }
            Assert.Equal(1, boss489);
            Assert.Equal(0, add489);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void StewardAndLadyAmandine_UseSourceActorAndManualMitigationOwnership()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var seq = 1UL;

            // Boss 2 Manor Steward: 860u 4.0s SourceActor circle.
            var t2 = new EncounterWorldTracker();
            var s2 = new EncounterMechanicSink();
            var f2 = 1UL;
            var p2 = new Vector2(4f, 0f);
            var e2 = new[] { MakeNpc(BossEntityId, OidManorSteward, p2) };
            var now2 = Step(script, t2, s2, 10_000L, ref f2, p2, e2,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 860u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(16f, 0f, 12f)
                }
            ], out var act2);
            Assert.Equal(ArenaShape.ComplexPolygon, act2.CurrentBounds.Shape);
            Assert.Equal(1, s2.Hazards.Length);
            Assert.Equal(4.0f, s2.Hazards[0].EndSec - now2, precision: 2);
            Assert.Equal(p2.X, s2.Hazards[0].Origin.X, precision: 2);
            Assert.Equal(p2.Y, s2.Hazards[0].Origin.Y, precision: 2);

            // Boss 3 Lady Amandine: 28649u/28643u owned; 28646u 4.0s SourceActor circle, cleared on CastFinished.
            var t3 = new EncounterWorldTracker();
            var s3 = new EncounterMechanicSink();
            var f3 = 1UL;
            var p3 = new Vector2(-0.85f, 5.75f);
            var e3 = new[] { MakeNpc(BossEntityId, OidLadyAmandine, p3) };
            var now3 = Step(script, t3, s3, 20_000L, ref f3, p3, e3,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 28646u, 20_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(12f, 0f, 18f)
                }
            ], out var act3);
            Assert.Equal(ArenaShape.ComplexPolygon, act3.CurrentBounds.Shape);
            Assert.True(ContainsId(s3.EngineOwnedActionIds, 28649u));
            Assert.True(ContainsId(s3.EngineOwnedActionIds, 28643u));
            Assert.True(ContainsId(s3.EngineOwnedActionIds, 28648u));
            Assert.Equal(1, s3.Hazards.Length);
            Assert.Equal(4.0f, s3.Hazards[0].EndSec - now3, precision: 2);
            Assert.Equal(p3.X, s3.Hazards[0].Origin.X, precision: 2);
            Assert.Equal(p3.Y, s3.Hazards[0].Origin.Y, precision: 2);

            Step(script, t3, s3, 24_000L, ref f3, p3, e3,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 28646u, 24_000L, 0, seq++, TargetObjectId: BossEntityId)
            ], out _);
            Assert.Equal(0, s3.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
