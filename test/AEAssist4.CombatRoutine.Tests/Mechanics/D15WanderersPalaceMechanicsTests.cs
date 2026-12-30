using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d15wandererspalace (The Wanderer's Palace, Territory 159 / CFC 10):
/// all 3 bosses bounded and matching T159 planmap.lgb, Keeper of Halidom explicit 2.5s 941u / 0.5s 942u
/// and 0x41Cu-scoped 1090u cleave, Giant Bavarois 1394u tankbuster hint, ResetRun cleanup,
/// and strict isolation from d30wandererspalacehard (Territory 188 / CFC 30).
/// </summary>
public sealed class D15WanderersPalaceMechanicsTests
{
    private const uint TerritoryWanderer = 159u;

    private const uint OidTonberryKing = 0x374u;
    private const uint OidKeeperOfHalidom = 0x41Cu;
    private const uint OidGiantBavarois = 0x41Du;
    private const uint OidDummyAdd = 0x41Eu;

    private const uint AidMoldyPhlegm = 941u;
    private const uint AidGoobbuesGrief = 942u;
    private const uint AidMoldySneeze = 1090u;
    private const uint AidFireTankbuster = 1394u;

    // Hard mode (d30wandererspalacehard, Territory 188 / CFC 30) IDs that must never leak.
    private static readonly uint[] HardModeActionIds = [3211u, 3214u, 3217u, 3219u, 3228u, 3229u, 3230u];

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;
    private static ulong _eventSeq = 1UL;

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

    private static EncounterScriptLoadResult LoadScript(out string tempDir)
    {
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d15wp_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d15wandererspalace", "scripts", "D15wandererspalaceEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"Wanderer's Palace script compile failed: {loaded.ErrorSummary}");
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

    private static CombatEvent MakeEvent(CombatEventKind kind, long nowMs, ulong actorId, ulong targetId, uint actionId, ushort ordinal, Vector3? effectPos = null) =>
        new(kind, actorId, actionId, nowMs, ordinal, _eventSeq++, targetId) { EffectPositionYalms = effectPos };

    private static CombatFrame BuildFrame(long nowMs, ref ulong frameIdx, Vector2 playerXZ, EntitySnapshot[] entities, CombatEvent[] events)
    {
        var party = new PartyMemberSnapshot[]
        {
            new(1, SelfPlayerId, JobId.Paladin, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 50,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            10_000u, 10_000u, 10_000u, 10_000u,
            false, false, null, null, false, true, BossEntityId)
        { Role = JobRole.Tank, HitboxRadiusYalms = 0.5f };

        var batch = new CombatEventBatch(
            Math.Max(0L, nowMs - 16L), nowMs,
            new EventLoss(EventLossKind.Complete, null), events);

        return new CombatFrame(
            new CombatFrameHeader(nowMs, TerritoryWanderer, frameIdx++),
            player,
            new CurrentTargetSnapshot(BossEntityId),
            party,
            entities,
            Array.Empty<StatusSnapshot>(),
            null,
            Array.Empty<ActionStateSnapshot>(),
            default,
            default,
            batch,
            default,
            default,
            default);
    }

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        out EncounterModule activeModule)
    {
        var frame = BuildFrame(nowMs, ref frameIdx, playerXZ, entities, events);
        activeModule = script.SyncActiveBoss(in frame)!;
        Assert.NotNull(activeModule);
        var world = tracker.ProcessFrame(in frame, activeModule);
        sink.BeginFrame(world.NowSec);
        activeModule.Update(in world);
        activeModule.Emit(in world, sink);
        return world.NowSec;
    }

    private static EntitySnapshot MakeEnemy(ulong id, uint dataId, Vector2 xz, uint castActionId = 0u, long castRemainingMs = 0L, Vector3? castLocation = null, ulong? targetId = null) =>
        new(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 2f, 0f,
            false, castActionId != 0u, castActionId != 0u ? castActionId : null, castActionId != 0u ? castRemainingMs : null,
            true, true, false, true, 100_000u, 100_000u, 10_000u, 10_000u, targetId)
        {
            CastLocation = castLocation
        };

    [Fact]
    public void AllThreeBosses_HaveBoundedArenas_AndNoHardModeLeaks()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, multi.BossStageCount);
            Assert.Equal(TerritoryWanderer, multi.TerritoryId);

            (uint oid, Vector2 center, ArenaShape shape)[] bosses =
            [
                (OidKeeperOfHalidom, new Vector2(125f, 108f), ArenaShape.Rect),
                (OidGiantBavarois, new Vector2(43f, -232f), ArenaShape.Rect),
                (OidTonberryKing, new Vector2(73f, -435f), ArenaShape.Circle),
            ];

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var nowMs = 1_000L;
            foreach (var b in bosses)
            {
                multi.ResetRun();
                tracker.Reset();
                Step(multi, tracker, sink, nowMs, ref frameIdx, b.center, [MakeEnemy(BossEntityId, b.oid, b.center)], Array.Empty<CombatEvent>(), out var active);
                Assert.NotEqual(ArenaShape.Unbounded, active.DefaultBounds.Shape);
                Assert.Equal(b.shape, active.DefaultBounds.Shape);
                Assert.True(active.CurrentBounds.ToArenaBounds().ContainsRawPoint(b.center));
                foreach (var bad in HardModeActionIds)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, bad), $"d30 hard-mode action {bad} must not leak into d15");
                nowMs += 500L;
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void KeeperOfHalidom_DurationsOriginAndCleaveFilter_AndBavaroisTankBuster()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Boss 1: Keeper of Halidom - 941u (2.5s CastLocation), 942u (0.5s SourceActor), 1090u cleave only 0x41Cu.
            var b1Pos = new Vector2(125f, 108f);
            var keeper = MakeEnemy(BossEntityId, OidKeeperOfHalidom, b1Pos, targetId: AddEntityId);
            var dummyAdd = MakeEnemy(AddEntityId, OidDummyAdd, new Vector2(132f, 114f), targetId: BossEntityId);
            var evPhlegm = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidMoldyPhlegm, 0, new Vector3(120f, 0f, 104f));
            var evGrief = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidGoobbuesGrief, 1, new Vector3(110f, 0f, 95f));
            var nowSec = Step(multi, tracker, sink, 1_000L, ref frameIdx, new Vector2(125f, 100f), [keeper, dummyAdd], [evPhlegm, evGrief], out var b1Mod);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMoldyPhlegm));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidGoobbuesGrief));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMoldySneeze));

            var foundPhlegm = false;
            var foundGrief = false;
            var addCleaveFound = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidMoldyPhlegm)
                {
                    foundPhlegm = true;
                    Assert.Equal(6f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(120f, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(104f, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.2f, 2.8f);
                }
                else if (aid == AidGoobbuesGrief)
                {
                    foundGrief = true;
                    Assert.Equal(6f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(b1Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b1Pos.Y, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 0.2f, 0.8f);
                }
                else if (aid == AidMoldySneeze && Vector2.Distance(sink.Hazards[i].Origin, new Vector2(132f, 114f)) < 0.5f)
                {
                    addCleaveFound = true;
                }
            }
            Assert.True(foundPhlegm, "941u Moldy Phlegm must emit at CastLocation with 2.5s duration");
            Assert.True(foundGrief, "942u Goobbue's Grief must emit at SourceActor with 0.5s duration");
            Assert.False(addCleaveFound, "Non-boss add must not emit 1090u cleave");

            b1Mod.ResetRun();
            Step(multi, tracker, sink, 2_000L, ref frameIdx, b1Pos, [MakeEnemy(BossEntityId, OidKeeperOfHalidom, b1Pos)], Array.Empty<CombatEvent>(), out _);
            Assert.Empty(sink.Hazards.ToArray());

            // Boss 2: Giant Bavarois owns 1394u TankBuster hint.
            multi.ResetRun();
            tracker.Reset();
            var b2Pos = new Vector2(43f, -232f);
            var bavarois = MakeEnemy(BossEntityId, OidGiantBavarois, b2Pos);
            var evFire = MakeEvent(CombatEventKind.CastStarted, 3_000L, BossEntityId, SelfPlayerId, AidFireTankbuster, 0);
            Step(multi, tracker, sink, 3_000L, ref frameIdx, b2Pos, [bavarois], [evFire], out var b2Mod);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidFireTankbuster));
            Assert.NotNull(sink.NextTankBusterInSec);

            b2Mod.ResetRun();
            Step(multi, tracker, sink, 4_000L, ref frameIdx, b2Pos, [bavarois], Array.Empty<CombatEvent>(), out _);
            Assert.Null(sink.NextTankBusterInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
