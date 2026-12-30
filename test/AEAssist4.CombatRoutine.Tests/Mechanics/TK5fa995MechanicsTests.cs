using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for t_k5fa_995 (The Mothercrystal / Hydaelyn Normal, Territory 995 / CFC 790):
/// Circle(100,100,20) bounds, ownership buckets (17 actions + 5 headmarkers), strict EX isolation
/// from ex2hydaelyn, all 3 explicit SimpleAoeComponent durations and origins
/// (26060u 6.0s SourceActor, 26063u 5.0s SourceActor, 26062u 5.2s SourceActor charge),
/// TankBuster/Spread/Stack components (26069u/27738u/27737u/26070u), and ResetRun cleanup.
/// </summary>
public sealed class TK5fa995MechanicsTests
{
    private const uint TerritoryId = 995u;
    private const uint OidHydaelyn = 0x34EAu;
    private const uint OidHelper = 9020u;

    private static readonly Vector2 Center = new(100f, 100f);

    private static readonly uint[] ExpectedOwnedActions =
    [
        26055u, 26056u, 26058u,
        26060u, 26061u, 26062u, 26063u, 26064u, 26065u, 26066u,
        26069u, 26070u, 26071u, 26072u,
        26255u,
        27737u, 27738u
    ];

    private static readonly uint[] ExpectedOwnedHeadmarkers = [96u, 161u, 218u, 259u, 305u];

    // Hydaelyn EX (ex2hydaelyn, Territory 996 / CFC 791) IDs that must never leak into Normal.
    private static readonly uint[] ExtremeActionIds = [26047u, 26048u, 26256u, 27794u, 28434u, 28436u];

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong HelperEntityId = 0x4000_0201UL;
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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t995_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "t_k5fa_995", "scripts", "TK5fa995EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"t_k5fa_995 compile failed: {loaded.ErrorSummary}");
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
        float facingRad = 0f,
        bool isTargetable = true,
        ulong? targetId = null) =>
        new(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 3f, facingRad,
            false, false, null, null,
            isTargetable, isTargetable, false, true, 500_000u, 500_000u, 10_000u, 10_000u, targetId);

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var party = new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Paladin, 89, 100_000u, 100_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.WhiteMage, 89, 70_000u, 70_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(108f, 0f, 100f), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 89,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            100_000u, 100_000u, 10_000u, 10_000u,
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

        var world = tracker.ProcessFrame(in frame, module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void ArenaBounds_OwnershipBuckets_AndExtremeIsolation()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var script = Assert.IsAssignableFrom<IEncounterScript>(loaded.Script);
            Assert.Equal("t_k5fa_995", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var entities = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidHydaelyn, Center) };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), entities, Array.Empty<CombatEvent>());

            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Circle, bounds.Kind);
            Assert.Equal(Center, bounds.Center);
            Assert.Equal(20f, bounds.Param1);
            Assert.True(bounds.ContainsRawPoint(new Vector2(100f, 118f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(125f, 100f)));

            foreach (var actionId in ExpectedOwnedActions)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, actionId), $"Missing owned actionId {actionId}");
            foreach (var hmId in ExpectedOwnedHeadmarkers)
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, hmId), $"Missing owned headmarkerId {hmId}");

            foreach (var exId in ExtremeActionIds)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, exId), $"Extreme actionId {exId} leaked into t_k5fa_995");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(26060u, 45f, 15f, 6.0f, true)]
    [InlineData(26063u, 45f, 3f, 5.0f, true)]
    [InlineData(26062u, 12f, 3f, 5.2f, false)]
    public void SimpleAoe_ExplicitDurationsAndSourceActorOrigin_MatchLumina(
        uint actionId,
        float expectedLength,
        float expectedHalfWidth,
        float expectedDurationSec,
        bool expectCastLocation)
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var casterPos = new Vector2(100f, 88f);
            var castLocXZ = new Vector2(100f, 100f);
            var entities = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidHydaelyn, Center),
                MakeEnemy(HelperEntityId, OidHelper, casterPos, isTargetable: false)
            };

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(112f, 100f), entities, Array.Empty<CombatEvent>());

            var castEv = MakeEvent(CombatEventKind.CastStarted, 10_100L, HelperEntityId, HelperEntityId, actionId, 0, new Vector3(castLocXZ.X, 0f, castLocXZ.Y));
            var tStart = Step(module, tracker, sink, 10_100L, ref frameIdx, new Vector2(112f, 100f), entities, [castEv]);

            Assert.Single(sink.Hazards.ToArray());
            var h = sink.Hazards[0];
            Assert.Equal(actionId, sink.HazardMeta[0].ActionId);
            Assert.Equal(HazardKind.Rect, h.Kind);
            var expectedOrigin = expectCastLocation ? castLocXZ : casterPos;
            Assert.True(Vector2.Distance(h.Origin, expectedOrigin) < 0.1f, $"Expected origin {expectedOrigin}, got {h.Origin}");
            Assert.Equal(expectedLength, h.Param1, precision: 1);
            Assert.Equal(expectedHalfWidth, h.Param2, precision: 2);
            Assert.InRange(h.EndSec - tStart, expectedDurationSec - 0.1f, expectedDurationSec + 0.1f);
            Assert.InRange(h.StartSec, h.EndSec - 0.36f, h.EndSec - 0.34f);

            var finishEv = MakeEvent(CombatEventKind.CastFinished, 10_100L + (long)(expectedDurationSec * 1000f), HelperEntityId, HelperEntityId, actionId, 0);
            Step(module, tracker, sink, 10_100L + (long)(expectedDurationSec * 1000f), ref frameIdx, new Vector2(112f, 100f), entities, [finishEv]);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TankBuster_Spread_Stack_AndResetRunCleanup()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var entities = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidHydaelyn, Center) };
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 110f), entities, Array.Empty<CombatEvent>());

            var tbEv = MakeEvent(CombatEventKind.CastStarted, 20_100L, BossEntityId, AllyPlayerId, 26069u, 0);
            var spreadEv = MakeEvent(CombatEventKind.CastStarted, 20_100L, BossEntityId, AllyPlayerId, 27738u, 0);
            var tCast = Step(module, tracker, sink, 20_100L, ref frameIdx, new Vector2(100f, 110f), entities, [tbEv, spreadEv]);

            var hasTb = false;
            var hasSpread = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == 26069u)
                {
                    hasTb = true;
                    Assert.Equal(HazardKind.Cone, h.Kind);
                    Assert.Equal(40f, h.Param1, precision: 2);
                    Assert.InRange(h.EndSec - tCast, 4.9f, 5.1f);
                }
                else if (aid == 27738u)
                {
                    hasSpread = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.InRange(h.Param1, 5f, 6f);
                    Assert.InRange(h.EndSec - tCast, 4.9f, 5.1f);
                }
            }
            Assert.True(hasTb, "Expected BaitAway 26069u tankbuster cone");
            Assert.True(hasSpread, "Expected SpreadFromCast 27738u circle");

            var stackEv = MakeEvent(CombatEventKind.CastStarted, 20_200L, BossEntityId, AllyPlayerId, 27737u, 0);
            Step(module, tracker, sink, 20_200L, ref frameIdx, new Vector2(100f, 110f), entities, [stackEv]);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 21_000L, ref frameIdx, new Vector2(100f, 110f), entities, Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.IsEmpty);
            Assert.False(sink.HasGoal);
            Assert.Null(sink.NextRaidwideInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
