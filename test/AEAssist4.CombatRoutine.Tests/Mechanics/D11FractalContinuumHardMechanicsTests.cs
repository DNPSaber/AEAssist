using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d11fractalcontinuumhard</c> (The Fractal Continuum Hard, Territory 743, CFC 285):
/// verifies all three Boss arenas, isolation from normal mode d08fractalcontinuum IDs,
/// explicit Lumina/FFLogs SimpleAoeComponent durations and SourceActor origins (including blind-spot 10153u 8.0s),
/// NPC tether ownership (60u/73u), Mitigation 10163u manual ownership, and clean CastFinished teardown.
/// </summary>
public sealed class D11FractalContinuumHardMechanicsTests
{
    private const uint TerritoryFractalHard = 743u;
    private const uint OidUltimaWarrior = 0x20C4u;
    private const uint OidMotherbit = 0x20C6u;
    private const uint OidUltimaBeast = 0x20C8u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong BossEntityId = 0x4000_0100UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d11fractalhard_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d11fractalcontinuumhard", "scripts", "D11fractalcontinuumhardEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d11fractalcontinuumhard script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeBoss(ulong entityId, uint dataId, Vector2 posXZ) => new(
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
        CurrentHp: 800_000u,
        MaxHp: 800_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: SelfPlayerId)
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
            Header = new CombatFrameHeader(nowMs, TerritoryFractalHard, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 70,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 40_000u,
                MaxHp: 40_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 70, 40_000u, 40_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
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
    public void Motherbit_OwnsBlindSpot10153AndTethers_AndUsesExactDurations()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var f = 1UL;
            var seq = 1UL;
            var pos = new Vector2(0f, -350f);
            var ents = new[] { MakeBoss(BossEntityId, OidMotherbit, pos) };

            var now = Step(script, tracker, sink, 10_000L, ref f, pos, ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 10152u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(15f, 0f, -330f)
                },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 10153u, 10_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 10150u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(5f, 0f, -345f)
                }
            ], out var active);

            Assert.Equal(ArenaShape.Rect, active.CurrentBounds.Shape);
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 60u));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 73u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 10153u));

            // Exclude normal mode d08fractalcontinuum ActionIds.
            uint[] normalIds = [3965u, 3968u, 3969u, 3970u, 3971u, 3981u, 3985u, 3987u, 3988u];
            for (var i = 0; i < normalIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, normalIds[i]));

            Assert.Equal(3, sink.Hazards.Length);
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == 10152u)
                {
                    Assert.Equal(2.5f, sink.Hazards[i].EndSec - now, precision: 2);
                    Assert.Equal(pos.X, sink.Hazards[i].Origin.X, precision: 2);
                    Assert.Equal(pos.Y, sink.Hazards[i].Origin.Y, precision: 2);
                }
                else if (aid == 10153u)
                {
                    Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                    Assert.Equal(45f, sink.Hazards[i].Param1, precision: 2);
                    Assert.Equal(8.0f, sink.Hazards[i].EndSec - now, precision: 2);
                }
                else if (aid == 10150u)
                {
                    Assert.Equal(3.0f, sink.Hazards[i].EndSec - now, precision: 2);
                    Assert.Equal(5f, sink.Hazards[i].Origin.X, precision: 2);
                    Assert.Equal(-345f, sink.Hazards[i].Origin.Y, precision: 2);
                }
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void UltimaWarriorAndUltimaBeast_UseLuminaDurations_AndManualMitigationOwnership()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var seq = 1UL;

            // Boss 2 Ultima Warrior: 10130u 4.0s SourceActor rect.
            var t2 = new EncounterWorldTracker();
            var s2 = new EncounterMechanicSink();
            var f2 = 1UL;
            var p2 = new Vector2(-340f, 250f);
            var e2 = new[] { MakeBoss(BossEntityId, OidUltimaWarrior, p2) };
            var now2 = Step(script, t2, s2, 10_000L, ref f2, p2, e2,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 10130u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(-320f, 0f, 270f)
                }
            ], out var act2);
            Assert.Equal(ArenaShape.Circle, act2.CurrentBounds.Shape);
            Assert.Equal(1, s2.Hazards.Length);
            Assert.Equal(4.0f, s2.Hazards[0].EndSec - now2, precision: 2);
            Assert.Equal(p2.X, s2.Hazards[0].Origin.X, precision: 2);
            Assert.Equal(p2.Y, s2.Hazards[0].Origin.Y, precision: 2);

            // Boss 3 Ultima Beast: 10163u Mitigation owned; 10173u 7.0s, 10159u Donut 6.0s, 10157u 6.0s SourceActor.
            var t3 = new EncounterWorldTracker();
            var s3 = new EncounterMechanicSink();
            var f3 = 1UL;
            var p3 = new Vector2(0f, 300f);
            var e3 = new[] { MakeBoss(BossEntityId, OidUltimaBeast, p3) };
            var now3 = Step(script, t3, s3, 20_000L, ref f3, p3, e3,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 10173u, 20_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 10159u, 20_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 10157u, 20_000L, 0, seq++, TargetObjectId: BossEntityId)
            ], out var act3);
            Assert.Equal(ArenaShape.Circle, act3.CurrentBounds.Shape);
            Assert.True(ContainsId(s3.EngineOwnedActionIds, 10163u));
            Assert.Equal(3, s3.Hazards.Length);
            for (var i = 0; i < s3.Hazards.Length; i++)
            {
                var aid = s3.HazardMeta[i].ActionId;
                if (aid == 10173u)
                    Assert.Equal(7.0f, s3.Hazards[i].EndSec - now3, precision: 2);
                else if (aid == 10159u)
                {
                    Assert.Equal(HazardKind.Donut, s3.Hazards[i].Kind);
                    Assert.Equal(30f, s3.Hazards[i].Param1, precision: 2);
                    Assert.Equal(8f, s3.Hazards[i].Param2, precision: 2);
                    Assert.Equal(6.0f, s3.Hazards[i].EndSec - now3, precision: 2);
                }
                else if (aid == 10157u)
                    Assert.Equal(6.0f, s3.Hazards[i].EndSec - now3, precision: 2);
            }

            // CastFinished clears all three cleanly.
            Step(script, t3, s3, 27_000L, ref f3, p3, e3,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 10173u, 27_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 10159u, 27_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 10157u, 27_000L, 0, seq++, TargetObjectId: BossEntityId)
            ], out _);
            Assert.Equal(0, s3.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
