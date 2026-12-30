using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d11meso_terminal</c> (The Meso Terminal, Territory 1292, CFC 1028):
/// verifies all three Boss arenas (including Boss 3 Rect(0,0,20,20) confirmed non-placeholder via flow.json
/// and planmap.lgb), explicit Lumina/FFLogs SimpleAoeComponent durations and origins (43802u 5.0s SourceActor,
/// 43818u 5.0s CastLocation, 43810u 5.0s SourceActor), ownership isolation, and clean CastFinished teardown.
/// </summary>
public sealed class D11MesoTerminalMechanicsTests
{
    private const uint TerritoryMesoTerminal = 1292u;
    private const uint OidChirurgeonGeneral = 0x488Fu;
    private const uint OidFourHeadsmen = 0x4891u;
    private const uint OidImmortalRemains = 0x48BEu;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d11meso_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d11meso_terminal", "scripts", "D11mesoTerminalEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d11meso_terminal script compile failed: {loaded.ErrorSummary}");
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
        CurrentHp: 5_000_000u,
        MaxHp: 5_000_000u,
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
            Header = new CombatFrameHeader(nowMs, TerritoryMesoTerminal, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 100,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 150_000u,
                MaxHp: 150_000u,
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
                new(0, SelfPlayerId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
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
    public void AllThreeBossArenas_MatchFlowJsonAndPlanmap()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            // Boss 1: Rect((270, 12), 21.5, 21.5)
            var t1 = new EncounterWorldTracker();
            var s1 = new EncounterMechanicSink();
            var f1 = 1UL;
            Step(script, t1, s1, 10_000L, ref f1, new Vector2(270f, 7f), [MakeBoss(BossEntityId, OidChirurgeonGeneral, new Vector2(270f, 12f))], [], out var b1);
            Assert.Equal(ArenaShape.Rect, b1.CurrentBounds.Shape);
            Assert.Equal(270f, b1.CurrentBounds.CenterXZ.X, precision: 2);
            Assert.Equal(12f, b1.CurrentBounds.CenterXZ.Y, precision: 2);
            Assert.Equal(21.5f, b1.CurrentBounds.HalfWidthOrRadius, precision: 2);

            // Boss 2: CustomDiff((60, -258), 29.5, 22)
            var t2 = new EncounterWorldTracker();
            var s2 = new EncounterMechanicSink();
            var f2 = 1UL;
            Step(script, t2, s2, 20_000L, ref f2, new Vector2(60f, -257f), [MakeBoss(BossEntityId, OidFourHeadsmen, new Vector2(60f, -258f))], [], out var b2);
            Assert.Equal(ArenaShape.CustomDiff, b2.CurrentBounds.Shape);
            Assert.Equal(60f, b2.CurrentBounds.CenterXZ.X, precision: 2);
            Assert.Equal(-258f, b2.CurrentBounds.CenterXZ.Y, precision: 2);

            // Boss 3: Rect((0, 0), 20, 20) - verified real arena from flow.json and LVD_Boss3_Base.
            var t3 = new EncounterWorldTracker();
            var s3 = new EncounterMechanicSink();
            var f3 = 1UL;
            Step(script, t3, s3, 30_000L, ref f3, new Vector2(0.347f, -6.215f), [MakeBoss(BossEntityId, OidImmortalRemains, new Vector2(0f, 0f))], [], out var b3);
            Assert.Equal(ArenaShape.Rect, b3.CurrentBounds.Shape);
            Assert.Equal(0f, b3.CurrentBounds.CenterXZ.X, precision: 2);
            Assert.Equal(0f, b3.CurrentBounds.CenterXZ.Y, precision: 2);
            Assert.Equal(20f, b3.CurrentBounds.HalfWidthOrRadius, precision: 2);
            Assert.Equal(20f, b3.CurrentBounds.HalfLength, precision: 2);
            Assert.True(b3.CurrentBounds.ToArenaBounds().ContainsRawPoint(new Vector2(0.347f, -6.215f)));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss1AndBoss3SimpleAoes_UseFiveSecondLuminaDurationsAndCorrectOrigins()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var seq = 1UL;

            // Boss 1: 43802u 5.0s SourceActor rect (ignores offset CastLocation).
            var t1 = new EncounterWorldTracker();
            var s1 = new EncounterMechanicSink();
            var f1 = 1UL;
            var b1Pos = new Vector2(270f, 12f);
            var b1Ents = new[] { MakeBoss(BossEntityId, OidChirurgeonGeneral, b1Pos) };
            var now1 = Step(script, t1, s1, 10_000L, ref f1, b1Pos + new Vector2(0f, -5f), b1Ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 43802u, 10_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(290f, 0f, 30f)
                }
            ], out _);
            Assert.True(ContainsId(s1.EngineOwnedActionIds, 43802u));
            Assert.Equal(1, s1.Hazards.Length);
            Assert.Equal(HazardKind.Rect, s1.Hazards[0].Kind);
            Assert.Equal(b1Pos.X, s1.Hazards[0].Origin.X, precision: 2);
            Assert.Equal(b1Pos.Y, s1.Hazards[0].Origin.Y, precision: 2);
            Assert.Equal(5.0f, s1.Hazards[0].EndSec - now1, precision: 2);
            Assert.Equal(43802u, s1.HazardMeta[0].ActionId);

            // Boss 3: 43818u 5.0s CastLocation circle + 43810u 5.0s SourceActor rect.
            var t3 = new EncounterWorldTracker();
            var s3 = new EncounterMechanicSink();
            var f3 = 1UL;
            var b3Pos = new Vector2(0f, 0f);
            var b3Ents = new[] { MakeBoss(BossEntityId, OidImmortalRemains, b3Pos) };
            var castLoc = new Vector2(6f, -4f);
            var now3 = Step(script, t3, s3, 20_000L, ref f3, b3Pos, b3Ents,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 43818u, 20_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(castLoc.X, 0f, castLoc.Y)
                },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 43810u, 20_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(18f, 0f, 18f)
                }
            ], out _);
            Assert.True(ContainsId(s3.EngineOwnedActionIds, 43818u));
            Assert.True(ContainsId(s3.EngineOwnedActionIds, 43810u));
            Assert.Equal(2, s3.Hazards.Length);
            for (var i = 0; i < s3.Hazards.Length; i++)
            {
                if (s3.HazardMeta[i].ActionId == 43818u)
                {
                    Assert.Equal(HazardKind.Circle, s3.Hazards[i].Kind);
                    Assert.Equal(castLoc.X, s3.Hazards[i].Origin.X, precision: 2);
                    Assert.Equal(castLoc.Y, s3.Hazards[i].Origin.Y, precision: 2);
                    Assert.Equal(5.0f, s3.Hazards[i].EndSec - now3, precision: 2);
                }
                else if (s3.HazardMeta[i].ActionId == 43810u)
                {
                    Assert.Equal(HazardKind.Rect, s3.Hazards[i].Kind);
                    Assert.Equal(b3Pos.X, s3.Hazards[i].Origin.X, precision: 2);
                    Assert.Equal(b3Pos.Y, s3.Hazards[i].Origin.Y, precision: 2);
                    Assert.Equal(5.0f, s3.Hazards[i].EndSec - now3, precision: 2);
                }
            }

            // CastFinished clears both Boss 3 hazards cleanly.
            Step(script, t3, s3, 25_000L, ref f3, b3Pos, b3Ents,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 43818u, 25_000L, 0, seq++, TargetObjectId: BossEntityId),
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 43810u, 25_000L, 0, seq++, TargetObjectId: BossEntityId)
            ], out _);
            Assert.Equal(0, s3.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
