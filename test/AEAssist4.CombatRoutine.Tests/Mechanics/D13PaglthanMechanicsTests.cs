using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d13paglthan (Paglth'an, Territory 938 / CFC 777):
/// all 3 bosses bounded via SyncActiveBoss (including Boss 2 dual-layer platform switching),
/// FFLogs-verified headmarker ownership (218u/305u/23u/260u), all 10 explicit SimpleAoeComponent
/// durations and SourceActor/CastLocation origins verified against CN Lumina and FFLogs,
/// Akh Morn stack ActionEffect clearing, Megaflare spread, and ResetRun cleanup.
/// </summary>
public sealed class D13PaglthanMechanicsTests
{
    private const uint TerritoryId = 938u;
    private const uint OidAmhuluk = 0x3169u;
    private const uint OidMagitekCore = 0x32FEu;
    private const uint OidLunarBahamut = 0x316Au;

    private static readonly Vector2 AmhulukCenter = new(-520f, 145f);
    private static readonly Vector2 FortressBottomCenter = new(-175f, 43f);
    private static readonly Vector2 FortressTopCenter = new(-175f, 8.5f);
    private static readonly Vector2 BahamutCenter = new(796.65f, -97.55f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d13paglthan_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d13paglthan", "scripts", "D13paglthanEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"d13paglthan compile failed: {loaded.ErrorSummary}");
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

    private static bool TryFindHazardIndex(EncounterMechanicSink sink, uint actionId, out int index)
    {
        for (var i = 0; i < sink.HazardMeta.Length; i++)
        {
            if (sink.HazardMeta[i].ActionId == actionId)
            {
                index = i;
                return true;
            }
        }
        index = -1;
        return false;
    }

    private static CombatEvent MakeEvent(
        CombatEventKind kind,
        long nowMs,
        ulong actorId,
        ulong targetId,
        uint actionId,
        ushort ordinal,
        Vector3? effectPos = null) =>
        new(kind, actorId, actionId, nowMs, ordinal, _eventSeq++, targetId) { EffectPositionYalms = effectPos };

    private static EntitySnapshot MakeEnemy(
        ulong id,
        uint dataId,
        Vector2 xz,
        float y = 0f,
        bool isTargetable = true,
        ulong? targetId = null,
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null,
        ulong? castTargetObjectId = null) =>
        new(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, y, xz.Y), 3f, 0f,
            false, isCasting, castActionId, castRemainingMs,
            isTargetable, isTargetable, false, true, 500_000u, 500_000u, 10_000u, 10_000u, targetId)
        { CastTargetObjectId = castTargetObjectId };

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        out EncounterModule activeModule,
        float playerY = 0f)
    {
        var party = new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Paladin, 80, 60_000u, 60_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, playerY, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.Scholar, 80, 42_000u, 42_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 5f, playerY, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 80,
            new Vector3(playerXZ.X, playerY, playerXZ.Y), 0f,
            60_000u, 60_000u, 10_000u, 10_000u,
            false, false, null, null, false, true, BossEntityId)
        { Role = JobRole.Tank, HitboxRadiusYalms = 0.5f };

        var batch = new CombatEventBatch(
            Math.Max(0L, nowMs - 16L), nowMs,
            new EventLoss(EventLossKind.Complete, null), events);

        var frame = new CombatFrame(
            new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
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

        activeModule = script.SyncActiveBoss(in frame)!;
        Assert.NotNull(activeModule);
        var world = tracker.ProcessFrame(in frame, activeModule);
        sink.BeginFrame(world.NowSec);
        activeModule.Update(in world);
        activeModule.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void AllThreeBosses_BoundsPlatformSwitchingAndHeadmarkerOwnership()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d13paglthan", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);
            Assert.Equal(3, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            ulong frameIdx = 1UL;

            // Boss 1: Amhuluk (owns HM 218u for TB 23630u + raidwide 23629u + cones/orbs/lightning).
            var sink1 = new EncounterMechanicSink();
            var boss1 = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidAmhuluk, AmhulukCenter) };
            Step(script, tracker, sink1, 1_000L, ref frameIdx, AmhulukCenter, boss1, Array.Empty<CombatEvent>(), out var m1);
            Assert.NotEqual(ArenaShape.Unbounded, m1.DefaultBounds.Shape);
            Assert.Equal(AmhulukCenter.X, m1.CurrentBounds.CenterXZ.X, 1);
            Assert.Equal(AmhulukCenter.Y, m1.CurrentBounds.CenterXZ.Y, 1);
            Assert.True(ContainsId(sink1.EngineOwnedHeadmarkerIds, 218u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 23630u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 23629u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 24773u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 23631u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 23634u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 23635u));
            Assert.True(ContainsId(sink1.EngineOwnedActionIds, 23628u));

            // Boss 2: Magitek Fortress (dual elevation bounds switching between BottomY=-25 and TopY=-18).
            script.ResetRun();
            tracker.Reset();
            var sink2 = new EncounterMechanicSink();
            var boss2 = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidMagitekCore, FortressBottomCenter, y: -25f) };
            Step(script, tracker, sink2, 2_000L, ref frameIdx, FortressBottomCenter, boss2,
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 2_000L, 1, _eventSeq++, AuxiliaryValue: 0x0Du)],
                out var m2, playerY: -25f);
            Assert.NotEqual(ArenaShape.Unbounded, m2.DefaultBounds.Shape);
            Assert.Equal(FortressBottomCenter.Y, m2.CurrentBounds.CenterXZ.Y, 1);
            Assert.Equal(1, sink2.Affordances.Length);
            Assert.Equal((byte)0, sink2.Affordances[0].FromIslandId);
            Assert.Equal((byte)1, sink2.Affordances[0].ToIslandId);
            Assert.True(sink2.Affordances[0].IsPortal);

            Step(script, tracker, sink2, 2_100L, ref frameIdx, FortressTopCenter, boss2, Array.Empty<CombatEvent>(), out m2, playerY: -18f);
            Assert.Equal(FortressTopCenter.Y, m2.CurrentBounds.CenterXZ.Y, 1);
            Assert.Equal(0, sink2.Affordances.Length);

            Step(script, tracker, sink2, 2_200L, ref frameIdx, FortressBottomCenter, boss2, Array.Empty<CombatEvent>(), out m2, playerY: -25f);
            Assert.Equal(FortressBottomCenter.Y, m2.CurrentBounds.CenterXZ.Y, 1);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 23700u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 23701u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 23703u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 23704u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 23705u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 23708u));
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, 23710u));

            // Boss 3: Lunar Bahamut (owns HM 305u, 23u, 260u + all simple AoEs and Kan Rhai actions).
            script.ResetRun();
            tracker.Reset();
            var sink3 = new EncounterMechanicSink();
            var boss3 = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidLunarBahamut, BahamutCenter) };
            Step(script, tracker, sink3, 3_000L, ref frameIdx, BahamutCenter, boss3, Array.Empty<CombatEvent>(), out var m3);
            Assert.NotEqual(ArenaShape.Unbounded, m3.DefaultBounds.Shape);
            Assert.Equal(BahamutCenter.X, m3.CurrentBounds.CenterXZ.X, 1);
            Assert.Equal(BahamutCenter.Y, m3.CurrentBounds.CenterXZ.Y, 1);
            Assert.True(ContainsId(sink3.EngineOwnedHeadmarkerIds, 305u));
            Assert.True(ContainsId(sink3.EngineOwnedHeadmarkerIds, 23u));
            Assert.True(ContainsId(sink3.EngineOwnedHeadmarkerIds, 260u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23381u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23382u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23373u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23376u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23377u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23370u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23371u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23378u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23374u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23385u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23368u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 24667u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23367u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23383u));
            Assert.True(ContainsId(sink3.EngineOwnedActionIds, 23384u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(23701u, HazardKind.Circle, false, 5.0f)]
    [InlineData(23705u, HazardKind.Rect, false, 4.0f)]
    [InlineData(23708u, HazardKind.Circle, false, 4.0f)]
    public void Boss2_SimpleAoe_ExplicitDurationsAndOrigins(uint actionId, HazardKind expectedKind, bool expectSourceActor, float expectedDurationSec)
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var casterPos = FortressBottomCenter + new Vector2(-3f, -2f);
            var castLoc = FortressBottomCenter + new Vector2(6f, 5f);
            var boss = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidMagitekCore, casterPos, y: -25f) };

            Step(script, tracker, sink, 10_000L, ref frameIdx, FortressBottomCenter, boss, Array.Empty<CombatEvent>(), out _, playerY: -25f);
            var t0 = Step(
                script, tracker, sink, 10_100L, ref frameIdx, FortressBottomCenter, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastStarted, 10_100L, BossEntityId, BossEntityId, actionId, 0, new Vector3(castLoc.X, -25f, castLoc.Y)) },
                out _,
                playerY: -25f);

            Assert.True(TryFindHazardIndex(sink, actionId, out var idx), $"Expected hazard for action {actionId}.");
            var h = sink.Hazards[idx];
            Assert.Equal(expectedKind, h.Kind);
            Assert.InRange(h.EndSec - t0, expectedDurationSec - 0.1f, expectedDurationSec + 0.1f);
            Assert.InRange(h.StartSec, h.EndSec - 0.36f, h.EndSec - 0.34f);

            var expectedOrigin = expectSourceActor ? casterPos : castLoc;
            Assert.True(Vector2.Distance(h.Origin, expectedOrigin) < 0.1f, $"Expected origin {expectedOrigin}, got {h.Origin}");

            var finishMs = 10_100L + (long)(expectedDurationSec * 1000f);
            Step(script, tracker, sink, finishMs, ref frameIdx, FortressBottomCenter, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastFinished, finishMs, BossEntityId, BossEntityId, actionId, 0) },
                out _, playerY: -25f);
            Assert.False(TryFindHazardIndex(sink, actionId, out _));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(23371u, HazardKind.Circle, false, 10.0f)]
    [InlineData(23370u, HazardKind.Circle, false, 10.0f)]
    [InlineData(23378u, HazardKind.Rect, false, 4.0f)]
    [InlineData(23374u, HazardKind.Circle, false, 3.0f)]
    [InlineData(23385u, HazardKind.Cone, false, 5.0f)]
    [InlineData(23368u, HazardKind.Circle, false, 4.0f)]
    [InlineData(24667u, HazardKind.Circle, true, 3.0f)]
    public void Boss3_SimpleAoe_ExplicitDurationsAndOrigins(uint actionId, HazardKind expectedKind, bool expectSourceActor, float expectedDurationSec)
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var casterPos = BahamutCenter + new Vector2(-4f, -3f);
            var castLoc = BahamutCenter + new Vector2(7f, 6f);
            var boss = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidLunarBahamut, casterPos) };

            Step(script, tracker, sink, 20_000L, ref frameIdx, BahamutCenter, boss, Array.Empty<CombatEvent>(), out _);
            var t0 = Step(
                script, tracker, sink, 20_100L, ref frameIdx, BahamutCenter, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastStarted, 20_100L, BossEntityId, BossEntityId, actionId, 0, new Vector3(castLoc.X, 0f, castLoc.Y)) },
                out _);

            Assert.True(TryFindHazardIndex(sink, actionId, out var idx), $"Expected hazard for action {actionId}.");
            var h = sink.Hazards[idx];
            Assert.Equal(expectedKind, h.Kind);
            Assert.InRange(h.EndSec - t0, expectedDurationSec - 0.1f, expectedDurationSec + 0.1f);
            Assert.InRange(h.StartSec, h.EndSec - 0.36f, h.EndSec - 0.34f);

            var expectedOrigin = expectSourceActor ? casterPos : castLoc;
            Assert.True(Vector2.Distance(h.Origin, expectedOrigin) < 0.1f, $"Expected origin {expectedOrigin}, got {h.Origin}");

            // Long-duration Lunar Flare (10s) must stay active well past the old 4s default truncation.
            if (expectedDurationSec >= 10f)
            {
                Step(script, tracker, sink, 29_100L, ref frameIdx, BahamutCenter, boss, Array.Empty<CombatEvent>(), out _);
                Assert.True(TryFindHazardIndex(sink, actionId, out var lateIdx));
                Assert.InRange(sink.Hazards[lateIdx].EndSec - t0, expectedDurationSec - 0.1f, expectedDurationSec + 0.1f);
            }

            var finishMs = 20_100L + (long)(expectedDurationSec * 1000f);
            Step(script, tracker, sink, finishMs, ref frameIdx, BahamutCenter, boss,
                new CombatEvent[] { MakeEvent(CombatEventKind.CastFinished, finishMs, BossEntityId, BossEntityId, actionId, 0) },
                out _);
            Assert.False(TryFindHazardIndex(sink, actionId, out _));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_AkhMornStackAndMegaflareSpreadAndResetRun()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var bossIdle = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidLunarBahamut, BahamutCenter) };
            Step(script, tracker, sink, 29_900L, ref frameIdx, BahamutCenter, bossIdle, Array.Empty<CombatEvent>(), out _);

            // Akh Morn stack starts (4 hits total: 23381 + 3x 23382).
            var bossStack = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidLunarBahamut, BahamutCenter, isCasting: true, castActionId: 23381u, castRemainingMs: 5_000L, castTargetObjectId: AllyPlayerId)
            };
            Step(script, tracker, sink, 30_000L, ref frameIdx, BahamutCenter, bossStack, Array.Empty<CombatEvent>(), out _);
            Step(script, tracker, sink, 30_300L, ref frameIdx, BahamutCenter, bossStack, Array.Empty<CombatEvent>(), out _);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);

            // Clears on ActionEffect (4 total hits), not CastFinished.
            Step(script, tracker, sink, 35_000L, ref frameIdx, BahamutCenter, bossIdle,
                new CombatEvent[] { MakeEvent(CombatEventKind.ActionEffect, 35_000L, BossEntityId, AllyPlayerId, 23381u, 1) }, out _);
            Assert.True(sink.HasGoal);

            Step(script, tracker, sink, 36_000L, ref frameIdx, BahamutCenter, bossIdle,
                new CombatEvent[] { MakeEvent(CombatEventKind.ActionEffect, 36_000L, BossEntityId, AllyPlayerId, 23382u, 1) }, out _);
            Step(script, tracker, sink, 37_000L, ref frameIdx, BahamutCenter, bossIdle,
                new CombatEvent[] { MakeEvent(CombatEventKind.ActionEffect, 37_000L, BossEntityId, AllyPlayerId, 23382u, 1) }, out _);
            Assert.True(sink.HasGoal);

            Step(script, tracker, sink, 38_000L, ref frameIdx, BahamutCenter, bossIdle,
                new CombatEvent[] { MakeEvent(CombatEventKind.ActionEffect, 38_000L, BossEntityId, AllyPlayerId, 23382u, 1) }, out _);
            Assert.False(sink.HasGoal);

            // Megaflare spread (23373u, HM 23u suppressed) emits ally-owned 5y spread hazard.
            var bossSpread = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidLunarBahamut, BahamutCenter, isCasting: true, castActionId: 23373u, castRemainingMs: 5_000L, castTargetObjectId: AllyPlayerId)
            };
            Step(script, tracker, sink, 40_000L, ref frameIdx, BahamutCenter, bossSpread, Array.Empty<CombatEvent>(), out _);
            Assert.True(TryFindHazardIndex(sink, 23373u, out var spreadIdx));
            Assert.Equal(HazardKind.Circle, sink.Hazards[spreadIdx].Kind);

            // ResetRun clears all lingering state cleanly.
            script.ResetRun();
            tracker.Reset();
            Step(script, tracker, sink, 40_100L, ref frameIdx, BahamutCenter, bossIdle, Array.Empty<CombatEvent>(), out _);
            Assert.False(sink.HasGoal);
            Assert.False(TryFindHazardIndex(sink, 23373u, out _));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
