using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for t_y6fa_1195 (Valigarmanda Normal, Territory 1195 / CFC 832):
/// Rect(100,100,20,15) bounds, three-bucket ownership (incl. 36189u Mitigation/Knockback),
/// strict EX isolation from ex70a, all 5 explicit SimpleAoeComponent durations and origins
/// (36174u 7.8s TargetActor+follow, 36191u 3.0s CastLocation, 36195u 5.0s SourceActor,
/// 39129u 9.7s CastLocation, 36158u 7.3s SourceActor), BaitAway 36185u (5.0s TB),
/// Mitigation hint while tank soaks 36187u tower during 36189u knockback, and ResetRun cleanup.
/// </summary>
public sealed class TY6fa1195MechanicsTests
{
    private const uint TerritoryId = 1195u;
    private const uint OidBoss = 16661u;
    private const uint OidHelper = 9020u;

    private static readonly Vector2 Center = new(100f, 100f);

    private static readonly uint[] ExpectedOwnedActions =
    [
        26708u, 34722u,
        36156u, 36158u, 36160u,
        36162u, 36163u, 36165u, 36167u, 36361u, 38545u,
        36168u, 36169u,
        36172u, 36173u, 36174u, 36176u,
        36177u,
        36185u, 36187u, 36189u,
        36191u, 36194u, 36195u,
        39001u, 39129u,
        39264u, 39265u
    ];

    private static readonly uint[] ExpectedOwnedHeadmarkers = [225u, 344u];

    // Representative Valigarmanda EX (ex70a, Territory 1196) IDs that must never leak into Normal.
    private static readonly uint[] ExtremeActionIds =
    [
        36801u, 36835u, 36848u, 36866u, 36898u, 38546u, 39002u, 39130u, 39237u, 39261u
    ];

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t1195_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "t_y6fa_1195", "scripts", "TY6fa1195EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"t_y6fa_1195 compile failed: {loaded.ErrorSummary}");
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
        CombatEvent[] events,
        Vector2? allyXZ = null)
    {
        var allyPos = allyXZ ?? new Vector2(108f, 100f);
        var party = new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Paladin, 93, 120_000u, 120_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.WhiteMage, 93, 80_000u, 80_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 93,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            120_000u, 120_000u, 10_000u, 10_000u,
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
            Assert.Equal("t_y6fa_1195", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var entities = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidBoss, new Vector2(100f, 85f)) };
            Step(module, tracker, sink, 1_000L, ref frameIdx, Center, entities, Array.Empty<CombatEvent>());

            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Rect, bounds.Kind);
            Assert.Equal(Center, bounds.Center);
            Assert.Equal(20f, bounds.Param1);
            Assert.Equal(15f, bounds.Param2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(82f, 113f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(125f, 100f)));

            foreach (var actionId in ExpectedOwnedActions)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, actionId), $"Missing owned actionId {actionId}");
            foreach (var hmId in ExpectedOwnedHeadmarkers)
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, hmId), $"Missing owned headmarkerId {hmId}");

            foreach (var exId in ExtremeActionIds)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, exId), $"Extreme actionId {exId} leaked into t_y6fa_1195");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(36195u, HazardKind.Cone, 40f, 10f, 5.0f, false)]
    [InlineData(36158u, HazardKind.Cone, 24f, 90f, 7.3f, false)]
    [InlineData(36191u, HazardKind.Circle, 6f, 0f, 3.0f, false)]
    [InlineData(39129u, HazardKind.Circle, 6f, 0f, 9.7f, false)]
    public void SimpleAoe_ExplicitDurationsAndOrigins_MatchLumina(
        uint actionId,
        HazardKind expectedKind,
        float expectedParam1,
        float expectedAngleDeg,
        float expectedDurationSec,
        bool expectSourceActorOrigin)
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var helperPos = new Vector2(100f, 90f);
            var castLocXZ = new Vector2(112f, 108f);
            var entities = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidBoss, new Vector2(100f, 85f)),
                MakeEnemy(HelperEntityId, OidHelper, helperPos, isTargetable: false)
            };

            Step(module, tracker, sink, 10_000L, ref frameIdx, Center, entities, Array.Empty<CombatEvent>());

            var castEv = MakeEvent(CombatEventKind.CastStarted, 10_100L, HelperEntityId, HelperEntityId, actionId, 0, new Vector3(castLocXZ.X, 0f, castLocXZ.Y));
            var tStart = Step(module, tracker, sink, 10_100L, ref frameIdx, Center, entities, [castEv]);

            Assert.Single(sink.Hazards.ToArray());
            var h = sink.Hazards[0];
            Assert.Equal(actionId, sink.HazardMeta[0].ActionId);
            Assert.Equal(expectedKind, h.Kind);
            Assert.Equal(expectedParam1, h.Param1, precision: 2);
            if (expectedKind == HazardKind.Cone)
                Assert.Equal(expectedAngleDeg * MathF.PI / 180f, h.Param2, precision: 3);

            var expectedOrigin = expectSourceActorOrigin ? helperPos : castLocXZ;
            Assert.True(Vector2.Distance(h.Origin, expectedOrigin) < 0.1f, $"Expected origin {expectedOrigin}, got {h.Origin}");
            Assert.InRange(h.EndSec - tStart, expectedDurationSec - 0.1f, expectedDurationSec + 0.1f);
            Assert.InRange(h.StartSec, h.EndSec - 0.36f, h.EndSec - 0.34f);

            var finishEv = MakeEvent(CombatEventKind.CastFinished, 10_100L + (long)(expectedDurationSec * 1000f), HelperEntityId, HelperEntityId, actionId, 0);
            Step(module, tracker, sink, 10_100L + (long)(expectedDurationSec * 1000f), ref frameIdx, Center, entities, [finishEv]);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BlightedBolt36174_UsesTargetActorFollowAnd78sDuration()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var initialAlly = new Vector2(106f, 100f);
            var movedAlly = new Vector2(113f, 104f);
            var idleEntities = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidBoss, new Vector2(100f, 85f)),
                MakeEnemy(HelperEntityId, OidHelper, new Vector2(100f, 90f), isTargetable: false, targetId: AllyPlayerId)
            };
            var castEntities = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidBoss, new Vector2(100f, 85f)),
                new(HelperEntityId, OidHelper, CombatEntityCategory.Hostile,
                    new Vector3(100f, 0f, 90f), 1f, 0f,
                    false, true, 36174u, 7_800L,
                    false, true, false, true, 10_000u, 10_000u, 10_000u, 10_000u, AllyPlayerId)
                { CastTargetObjectId = AllyPlayerId }
            };
            var castEntitiesLater = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidBoss, new Vector2(100f, 85f)),
                new(HelperEntityId, OidHelper, CombatEntityCategory.Hostile,
                    new Vector3(100f, 0f, 90f), 1f, 0f,
                    false, true, 36174u, 7_300L,
                    false, true, false, true, 10_000u, 10_000u, 10_000u, 10_000u, AllyPlayerId)
                { CastTargetObjectId = AllyPlayerId }
            };

            Step(module, tracker, sink, 20_000L, ref frameIdx, Center, idleEntities, Array.Empty<CombatEvent>(), initialAlly);
            var tStart = Step(module, tracker, sink, 20_100L, ref frameIdx, Center, castEntities, Array.Empty<CombatEvent>(), initialAlly);

            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(36174u, sink.HazardMeta[0].ActionId);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(7f, sink.Hazards[0].Param1, precision: 2);
            Assert.InRange(sink.Hazards[0].EndSec - tStart, 7.7f, 7.9f);
            Assert.True(Vector2.Distance(sink.Hazards[0].Origin, initialAlly) < 0.1f, $"Expected initial ally {initialAlly}, got {sink.Hazards[0].Origin}");

            // Moving the target ally must move the followed circle.
            Step(module, tracker, sink, 20_600L, ref frameIdx, Center, castEntitiesLater, Array.Empty<CombatEvent>(), movedAlly);
            Assert.Single(sink.Hazards.ToArray());
            Assert.True(Vector2.Distance(sink.Hazards[0].Origin, movedAlly) < 0.1f, $"Expected moved ally {movedAlly}, got {sink.Hazards[0].Origin}");

            var finishEv = MakeEvent(CombatEventKind.CastFinished, 27_900L, HelperEntityId, AllyPlayerId, 36174u, 0);
            Step(module, tracker, sink, 27_900L, ref frameIdx, Center, idleEntities, [finishEv], movedAlly);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void RuinfallMitigationHint_IsOwnedBy36189_BaitAway36185_AndResetRunClears()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var towerPos = new Vector2(100f, 100f);
            var entities = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidBoss, new Vector2(100f, 85f)),
                MakeEnemy(HelperEntityId, OidHelper, towerPos, isTargetable: false)
            };

            Step(module, tracker, sink, 30_000L, ref frameIdx, towerPos, entities, Array.Empty<CombatEvent>());

            var towerEv = MakeEvent(CombatEventKind.CastStarted, 30_100L, HelperEntityId, HelperEntityId, 36187u, 0, new Vector3(towerPos.X, 0f, towerPos.Y));
            var kbEv = MakeEvent(CombatEventKind.CastStarted, 30_100L, BossEntityId, BossEntityId, 36189u, 0);
            var tbEv = MakeEvent(CombatEventKind.CastStarted, 30_100L, BossEntityId, AllyPlayerId, 36185u, 0);
            var tCast = Step(module, tracker, sink, 30_100L, ref frameIdx, towerPos, entities, [towerEv, kbEv, tbEv]);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, 36189u));
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
            Assert.Null(sink.NextMitigationInSec);

            var foundTb = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 36185u)
                {
                    foundTb = true;
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(6f, sink.Hazards[i].Param1, precision: 2);
                    Assert.InRange(sink.Hazards[i].EndSec - tCast, 4.9f, 5.1f);
                }
            }
            Assert.True(foundTb, "Expected BaitAway 36185u circle on ally");

            // Advance near the end of knockback cast so mitigation hint fires within the <5s window.
            Step(module, tracker, sink, 34_000L, ref frameIdx, towerPos, entities, Array.Empty<CombatEvent>());
            Assert.True(sink.NextMitigationInSec.HasValue);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 35_000L, ref frameIdx, towerPos, entities, Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.IsEmpty);
            Assert.False(sink.HasGoal);
            Assert.Null(sink.NextMitigationInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
