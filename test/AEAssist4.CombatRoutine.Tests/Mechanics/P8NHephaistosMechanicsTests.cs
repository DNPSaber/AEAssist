using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>p8nhephaistos</c> (Abyssos: The Eighth Circle Normal, T1087 / C883):
/// verifies 3-bucket ownership (including Mitigation 30973 and Tether 5), zero P8S Savage ID contamination,
/// Suneater circles (30965/30966/31053) remaining unowned, corner proximity 30961 not blocking the arena,
/// Flameviper TB (30984 + HM 230), Hemitheos's Flare spread (30983 + HM 139), and Blazing Footfalls knockbacks.
/// </summary>
public sealed class P8NHephaistosMechanicsTests
{
    private const uint TerritoryP8N = 1087u;
    private const uint OidBoss = 0x3AC5u;
    private const ulong BossEntityId = 0x40000200UL;
    private const ulong SelfPlayerId = 0x10000021UL;
    private const ulong OtherPlayerId = 0x10000022UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_p8n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "p8nhephaistos", "scripts", "P8nhephaistosEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"p8nhephaistos compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeBoss(Vector2 posXZ, float facingRad = 0f) => new(
        BossEntityId, OidBoss, CombatEntityCategory.Hostile,
        new Vector3(posXZ.X, 0f, posXZ.Y), 6f, facingRad,
        false, false, null, null, true, true, false, true,
        10_000_000u, 10_000_000u, 0u, 0u, SelfPlayerId)
    { ObjectKind = EntityObjectKind.BattleNpc };

    private static EntitySnapshot MakePlayerEntity(ulong id, Vector2 posXZ) => new(
        id, 0u, CombatEntityCategory.Friendly,
        new Vector3(posXZ.X, 0f, posXZ.Y), 0.5f, 0f,
        false, false, null, null, true, true, false, true,
        120_000u, 120_000u, 10_000u, 10_000u, 0UL)
    { ObjectKind = EntityObjectKind.Player };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfXZ,
        Vector2 otherXZ,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryP8N, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 90, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                120_000u, 120_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = new EntitySnapshot[]
            {
                MakeBoss(new Vector2(100f, 100f)),
                MakePlayerEntity(OtherPlayerId, otherXZ)
            },
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 90, 120_000u, 120_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(selfXZ.X, 0f, selfXZ.Y) },
                new(1, OtherPlayerId, JobId.BlackMage, 90, 90_000u, 90_000u, 10_000u, 10_000u, false)
                { Role = JobRole.MagicDps, PositionYalms = new Vector3(otherXZ.X, 0f, otherXZ.Y) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void RegisterOwnedIds_CoversNormalMechanicsAndExcludesSavageIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(108f, 108f), []);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                26403u, 28631u, 28931u,
                30956u, 30957u, 30958u, 30959u, 30960u, 30961u, 30962u, 30963u, 30964u,
                30967u, 30968u, 30971u, 30972u, 30973u, 30974u, 30975u,
                30976u, 30978u, 30980u, 30981u, 30982u, 30983u, 30984u,
                30987u, 30988u, 30989u, 31051u, 31052u, 31147u
            ];
            foreach (var id in expectedActions)
                Assert.Contains(id, ownedActions);

            // AutoHazardSensor must retain Omen-1 Suneater 23y circles.
            Assert.DoesNotContain(30965u, ownedActions);
            Assert.DoesNotContain(30966u, ownedActions);
            Assert.DoesNotContain(31053u, ownedActions);

            // P8S Savage IDs must never leak into P8N.
            uint[] forbiddenSavage = [30992u, 30993u, 30994u, 30995u, 31015u, 31058u, 31059u, 31060u, 31368u, 31370u];
            foreach (var id in forbiddenSavage)
                Assert.DoesNotContain(id, ownedActions);

            Assert.Contains(139u, ownedIcons);
            Assert.Contains(230u, ownedIcons);
            Assert.Contains(5u, ownedTethers);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CornerFlameStorm30961_EmitsRaidwideHintWithoutBlockingArenaCircles()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 100f), new Vector2(105f, 105f), []);

            Step(module, tracker, sink, 2_000L, ref frameIdx, new Vector2(100f, 100f), new Vector2(105f, 105f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 30961u, 2_000L, 0, seq++)
                {
                    EffectPositionYalms = new Vector3(85f, 0f, 85f)
                }
            ]);

            Assert.Empty(sink.Hazards.ToArray());
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(30961u, sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FlameviperAndHemitheosFlare_EmitLiveTankBusterAndSpreadCircle()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 108f), []);

            // Flameviper TB (30984 + HM 230) flags live TB target and clears on CastFinished.
            Step(module, tracker, sink, 2_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 108f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 30984u, 2_000L, 0, seq++, TargetObjectId: SelfPlayerId),
                new CombatEvent(CombatEventKind.Headmarker, SelfPlayerId, 230u, 2_000L, 0, seq++, TargetObjectId: SelfPlayerId)
            ]);
            Assert.Contains(SelfPlayerId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 7_100L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 108f),
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 30984u, 7_100L, 0, seq++, TargetObjectId: SelfPlayerId)
            ]);
            Assert.DoesNotContain(SelfPlayerId, sink.LiveTankBusterTargetIds.ToArray());

            // Hemitheos's Flare spread (30983 + HM 139) emits circle hazard centered on other player.
            Step(module, tracker, sink, 9_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 108f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 30983u, 9_000L, 0, seq++, TargetObjectId: OtherPlayerId),
                new CombatEvent(CombatEventKind.Headmarker, OtherPlayerId, 139u, 9_000L, 0, seq++, TargetObjectId: OtherPlayerId)
            ]);
            Assert.Single(sink.Hazards.ToArray());
            var spread = sink.Hazards[0];
            Assert.Equal(HazardKind.Circle, spread.Kind);
            Assert.Equal(110f, spread.Origin.X, 2);
            Assert.Equal(108f, spread.Origin.Y, 2);
            Assert.Equal(30983u, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 14_100L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 108f),
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 30983u, 14_100L, 0, seq++, TargetObjectId: OtherPlayerId)
            ]);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BlazingFootfalls_EmitsSplitAndRadialKnockbacksWithoutPreviewRaidRect()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(96f, 100f), new Vector2(104f, 100f), []);

            // Preview telegraph 30987 must not emit a raidwide hint or lethal rect.
            Step(module, tracker, sink, 2_000L, ref frameIdx, new Vector2(96f, 100f), new Vector2(104f, 100f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 30987u, 2_000L, 0, seq++)
                {
                    EffectPositionYalms = new Vector3(100f, 0f, 120f)
                }
            ]);
            Assert.Empty(sink.Hazards.ToArray());
            Assert.Null(sink.NextRaidwideInSec);

            // Actual split left/right knockback (30989).
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(96f, 100f), new Vector2(104f, 100f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 30989u, 10_000L, 0, seq++)
                {
                    EffectPositionYalms = new Vector3(100f, 0f, 120f)
                }
            ]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.False(sink.Knockbacks[0].IsRadial);
            Assert.True(sink.Knockbacks[0].IsSplitLeftRight);

            Step(module, tracker, sink, 10_700L, ref frameIdx, new Vector2(96f, 100f), new Vector2(104f, 100f),
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 30989u, 10_700L, 0, seq++)
            ]);
            Assert.Equal(0, sink.Knockbacks.Length);

            // Actual radial knockback (28931).
            Step(module, tracker, sink, 12_000L, ref frameIdx, new Vector2(85f, 100f), new Vector2(90f, 100f),
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 28931u, 12_000L, 0, seq++)
                {
                    EffectPositionYalms = new Vector3(80f, 0f, 100f)
                }
            ]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(15f, sink.Knockbacks[0].DistanceYalms, 2);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
