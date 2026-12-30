using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for p6nhegemone (Abyssos: The Sixth Circle, Territory 1083 / CFC 880):
/// arena bounds, three-bucket ownership (incl. FFLogs-verified 31250u), Savage isolation from p6s,
/// explicit SimpleAoeComponent migration for 30809u/30810u (5.0s, 90-deg Cone, SourceActor),
/// Synergy BaitAway tankbusters (30812u/30813u), Dark Ashes spread (30815u + HM 101u),
/// Hemitheos's Dark IV raidwide hint (30798u), Strophe Ixou 31250u cancel, and ResetRun cleanup.
/// </summary>
public sealed class P6nHegemoneMechanicsTests
{
    private const uint TerritoryId = 1083u;
    private const uint OidBoss = 0x3A35u;
    private const uint OidHelper = 9020u;

    private static readonly Vector2 Center = new(100f, 100f);

    private static readonly uint[] ExpectedOwnedActions =
    [
        30797u, 30798u, 30799u,
        30803u, 30804u, 30805u, 30806u, 30807u, 30808u,
        30809u, 30810u, 30811u, 30812u, 30813u, 30814u, 30815u,
        31213u,
        31249u, 31250u, 31251u, 31252u, 31253u, 31254u, 31255u
    ];

    private static readonly uint[] ExpectedOwnedHeadmarkers = [101u, 167u, 168u, 343u, 354u];
    private static readonly uint[] ExpectedOwnedTethers = [207u, 208u];

    // Savage (p6shegemone, Territory 1084 / CFC 881) IDs that must never leak into p6n.
    private static readonly uint[] SavageActionIds = [30847u, 30848u, 30860u, 30862u, 30864u, 30866u];

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong AllyPlayer2Id = 0x1000_0003UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong HelperFrontId = 0x4000_0201UL;
    private const ulong HelperBackId = 0x4000_0202UL;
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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_p6n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "p6nhegemone", "scripts", "P6nhegemoneEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"p6nhegemone compile failed: {loaded.ErrorSummary}");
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
            new(0, SelfPlayerId, JobId.DarkKnight, 90, 100_000u, 100_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.Gunbreaker, 90, 100_000u, 100_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(Center.X + 8f, 0f, Center.Y), HitboxRadiusYalms = 0.5f },
            new(2, AllyPlayer2Id, JobId.WhiteMage, 90, 60_000u, 60_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(Center.X - 8f, 0f, Center.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.DarkKnight, 90,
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
    public void ArenaBounds_ThreeBuckets_AndSavageIsolation()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var entities = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidBoss, Center) };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 110f), entities, Array.Empty<CombatEvent>());

            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Rect, bounds.Kind);
            Assert.Equal(Center, bounds.Center);
            Assert.Equal(20f, bounds.Param1);
            Assert.Equal(20f, bounds.Param2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(85f, 115f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(125f, 100f)));

            foreach (var actionId in ExpectedOwnedActions)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, actionId), $"Missing owned actionId {actionId}");
            foreach (var hmId in ExpectedOwnedHeadmarkers)
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, hmId), $"Missing owned headmarkerId {hmId}");
            foreach (var tetherId in ExpectedOwnedTethers)
                Assert.True(ContainsId(sink.EngineOwnedTetherIds, tetherId), $"Missing owned tetherId {tetherId}");

            foreach (var savageId in SavageActionIds)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, savageId), $"Savage actionId {savageId} leaked into p6nhegemone");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(30809u)]
    [InlineData(30810u)]
    public void ChorosIxou_SimpleAoe_Uses5sDuration_90DegCone_AndSourceActorOrigin(uint actionId)
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var helperPos = new Vector2(100f, 100f);
            var decoyCastLoc = new Vector3(114f, 0f, 114f);
            var entities = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidBoss, Center),
                MakeEnemy(HelperFrontId, OidHelper, helperPos, facingRad: 0f, isTargetable: false)
            };

            var t0 = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 112f), entities, Array.Empty<CombatEvent>());
            var castEv = MakeEvent(CombatEventKind.CastStarted, 10_100L, HelperFrontId, HelperFrontId, actionId, 0, decoyCastLoc);
            var tStart = Step(module, tracker, sink, 10_100L, ref frameIdx, new Vector2(100f, 112f), entities, [castEv]);

            Assert.True(tStart >= t0);
            Assert.Single(sink.Hazards.ToArray());
            var hazard = sink.Hazards[0];
            var meta = sink.HazardMeta[0];

            Assert.Equal(actionId, meta.ActionId);
            Assert.Equal(HazardKind.Cone, hazard.Kind);
            var expectedOrigin = new Vector2(decoyCastLoc.X, decoyCastLoc.Z);
            Assert.True(Vector2.Distance(hazard.Origin, expectedOrigin) < 0.1f, $"Expected CastLocation origin {expectedOrigin}, got {hazard.Origin}");
            Assert.Equal(40f, hazard.Param1, precision: 2);
            Assert.Equal(MathF.PI / 4f, hazard.Param2, precision: 3);
            Assert.InRange(hazard.EndSec - tStart, 4.9f, 5.1f);
            Assert.InRange(hazard.StartSec, hazard.EndSec - 0.36f, hazard.EndSec - 0.34f);

            var finishEv = MakeEvent(CombatEventKind.CastFinished, 15_100L, HelperFrontId, HelperFrontId, actionId, 0);
            Step(module, tracker, sink, 15_100L, ref frameIdx, new Vector2(100f, 112f), entities, [finishEv]);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SynergyTankBusters_DarkAshesSpread_AndHemitheosRaidwide()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidBoss, Center),
                MakeEnemy(HelperFrontId, OidHelper, Center, isTargetable: false),
                MakeEnemy(HelperBackId, OidHelper, Center, isTargetable: false)
            };

            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 112f), entities, Array.Empty<CombatEvent>());

            var tb1 = MakeEvent(CombatEventKind.CastStarted, 20_100L, HelperFrontId, AllyPlayerId, 30812u, 0);
            var tb2 = MakeEvent(CombatEventKind.CastStarted, 20_100L, HelperBackId, AllyPlayer2Id, 30813u, 0);
            var rw = MakeEvent(CombatEventKind.CastStarted, 20_100L, BossEntityId, BossEntityId, 30798u, 0);
            var tCast = Step(module, tracker, sink, 20_100L, ref frameIdx, new Vector2(100f, 112f), entities, [tb1, tb2, rw]);

            var has30812 = false;
            var has30813 = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var h = sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == 30812u)
                {
                    has30812 = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(5f, h.Param1, precision: 2);
                    Assert.InRange(h.EndSec - tCast, 4.9f, 5.1f);
                }
                else if (aid == 30813u)
                {
                    has30813 = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(5f, h.Param1, precision: 2);
                    Assert.InRange(h.EndSec - tCast, 4.9f, 5.1f);
                }
            }
            Assert.True(has30812, "Expected 30812u Synergy tankbuster circle");
            Assert.True(has30813, "Expected 30813u Synergy tankbuster circle");

            Assert.True(sink.NextRaidwideInSec.HasValue, "Expected active Raidwide hint for 30798u");
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, 30798u), "Expected 30798u in KnownRaidwideActionIds");

            var finTb1 = MakeEvent(CombatEventKind.CastFinished, 25_100L, HelperFrontId, AllyPlayerId, 30812u, 0);
            var finTb2 = MakeEvent(CombatEventKind.CastFinished, 25_100L, HelperBackId, AllyPlayer2Id, 30813u, 0);
            var finRw = MakeEvent(CombatEventKind.CastFinished, 25_100L, BossEntityId, BossEntityId, 30798u, 0);
            Step(module, tracker, sink, 25_100L, ref frameIdx, new Vector2(100f, 112f), entities, [finTb1, finTb2, finRw]);
            Assert.True(sink.Hazards.IsEmpty);
            Assert.Null(sink.NextRaidwideInSec);

            var spread = MakeEvent(CombatEventKind.CastStarted, 30_000L, HelperFrontId, AllyPlayerId, 30815u, 0);
            var tSpread = Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 112f), entities, [spread]);
            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(30815u, sink.HazardMeta[0].ActionId);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.InRange(sink.Hazards[0].Param1, 6f, 7f);
            Assert.InRange(sink.Hazards[0].EndSec - tSpread, 7.9f, 8.1f);

            var spreadEnd = MakeEvent(CombatEventKind.CastCancelled, 31_000L, HelperFrontId, AllyPlayerId, 30815u, 0);
            Step(module, tracker, sink, 31_000L, ref frameIdx, new Vector2(100f, 112f), entities, [spreadEnd]);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void StropheIxou_Variant31250_CancelsCleanly_AndResetRunClearsAll()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, OidBoss, Center),
                MakeEnemy(HelperFrontId, OidHelper, Center, facingRad: 0f, isTargetable: false),
                MakeEnemy(HelperBackId, OidHelper, Center, facingRad: MathF.PI, isTargetable: false)
            };

            Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 112f), entities, Array.Empty<CombatEvent>());

            var hm = new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 167u, 40_100L, 0, _eventSeq++, BossEntityId);
            var cFront = MakeEvent(CombatEventKind.CastStarted, 40_100L, HelperFrontId, HelperFrontId, 31252u, 0);
            var cBack = MakeEvent(CombatEventKind.CastStarted, 40_100L, HelperBackId, HelperBackId, 31253u, 0);
            var cBoss = MakeEvent(CombatEventKind.CastStarted, 40_100L, BossEntityId, BossEntityId, 31250u, 0);
            Step(module, tracker, sink, 40_100L, ref frameIdx, new Vector2(100f, 112f), entities, [hm, cFront, cBack, cBoss]);
            Assert.False(sink.Hazards.IsEmpty);

            var cancel31250 = MakeEvent(CombatEventKind.CastCancelled, 40_500L, BossEntityId, BossEntityId, 31250u, 0);
            Step(module, tracker, sink, 40_500L, ref frameIdx, new Vector2(100f, 112f), entities, [cancel31250]);
            Assert.True(sink.Hazards.IsEmpty);
            Assert.True(sink.FutureHazards.IsEmpty);

            // Restart and confirm ResetRun clears active hazards cleanly.
            var cFront2 = MakeEvent(CombatEventKind.CastStarted, 41_000L, HelperFrontId, HelperFrontId, 31252u, 0);
            var cBack2 = MakeEvent(CombatEventKind.CastStarted, 41_000L, HelperBackId, HelperBackId, 31253u, 0);
            Step(module, tracker, sink, 41_000L, ref frameIdx, new Vector2(100f, 112f), entities, [cFront2, cBack2]);
            Assert.False(sink.Hazards.IsEmpty);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 42_000L, ref frameIdx, new Vector2(100f, 112f), entities, Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.IsEmpty);
            Assert.True(sink.FutureHazards.IsEmpty);
            Assert.Null(sink.NextRaidwideInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
