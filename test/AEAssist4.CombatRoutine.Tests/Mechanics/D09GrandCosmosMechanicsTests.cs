using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d09grand_cosmos (The Grand Cosmos, Territory 884 / CFC 692):
/// all 3 bosses bounded and matching flow.json via SyncActiveBoss, FFLogs-verified headmarker ownership
/// (62u/96u/198u/218u/25u/50u..53u), all 8 explicit SimpleAoeComponent durations and SourceActor/CastLocation
/// origins verified against CN Lumina (incl. 1.6s 18279u, 2.0s 18273u, 2.5s 18268u), and ResetRun cleanup.
/// </summary>
public sealed class D09GrandCosmosMechanicsTests
{
    private const uint TerritoryId = 884u;
    private const uint OidSeeker = 0x2C1Au;
    private const uint OidLeananSith = 0x2C04u;
    private const uint OidLugus = 0x2C13u;
    private const uint OidHelper = 9020u;

    private static readonly Vector2 SeekerCenter = new(0f, 187f);
    private static readonly Vector2 LeananCenter = new(0f, -60f);
    private static readonly Vector2 LugusCenter = new(0f, -340f);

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d09cosmos_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d09grand_cosmos", "scripts", "D09grandCosmosEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"d09grand_cosmos compile failed: {loaded.ErrorSummary}");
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
        bool isTargetable = true,
        ulong? targetId = null) =>
        new(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 3f, 0f,
            false, false, null, null,
            isTargetable, isTargetable, false, true, 500_000u, 500_000u, 10_000u, 10_000u, targetId);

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
        var party = new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Paladin, 80, 60_000u, 60_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.Scholar, 80, 42_000u, 42_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 5f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 80,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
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
    public void AllThreeBosses_BoundsAndFFLogsHeadmarkerOwnership()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, multi.BossStageCount);
            Assert.Equal(TerritoryId, multi.TerritoryId);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Boss 1: Seeker owns 62u, 96u, 198u.
            Step(multi, tracker, sink, 1_000L, ref frameIdx, SeekerCenter, [MakeEnemy(BossEntityId, OidSeeker, SeekerCenter)], Array.Empty<CombatEvent>(), out var b1);
            Assert.NotEqual(ArenaShape.Unbounded, b1.DefaultBounds.Shape);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 62u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 96u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 198u));

            // Boss 2: Leanan Sith owns 96u, 198u.
            multi.ResetRun();
            tracker.Reset();
            Step(multi, tracker, sink, 2_000L, ref frameIdx, LeananCenter, [MakeEnemy(BossEntityId, OidLeananSith, LeananCenter)], Array.Empty<CombatEvent>(), out var b2);
            Assert.NotEqual(ArenaShape.Unbounded, b2.DefaultBounds.Shape);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 96u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 198u));

            // Boss 3: Lugus owns 25u, 50u..53u, 218u.
            multi.ResetRun();
            tracker.Reset();
            Step(multi, tracker, sink, 3_000L, ref frameIdx, LugusCenter, [MakeEnemy(BossEntityId, OidLugus, LugusCenter)], Array.Empty<CombatEvent>(), out var b3);
            Assert.NotEqual(ArenaShape.Unbounded, b3.DefaultBounds.Shape);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 25u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 50u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 53u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 218u));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(OidSeeker, 18287u, HazardKind.Circle, 3.0f, false)]
    [InlineData(OidLeananSith, 18768u, HazardKind.Donut, 4.0f, false)]
    [InlineData(OidLeananSith, 18211u, HazardKind.Circle, 5.0f, false)]
    [InlineData(OidLugus, 18279u, HazardKind.Circle, 1.6f, true)]
    [InlineData(OidLugus, 18268u, HazardKind.Cross, 2.5f, false)]
    [InlineData(OidLugus, 18275u, HazardKind.Cone, 5.0f, false)]
    [InlineData(OidLugus, 18274u, HazardKind.Cone, 5.0f, false)]
    [InlineData(OidLugus, 18273u, HazardKind.Cone, 2.0f, false)]
    public void AllEightSimpleAoes_ExplicitDurationsAndOrigins_MatchLumina(
        uint bossOid,
        uint actionId,
        HazardKind expectedKind,
        float expectedDurationSec,
        bool expectSourceActorOrigin)
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var bossPos = bossOid switch
            {
                OidSeeker => SeekerCenter,
                OidLeananSith => LeananCenter,
                _ => LugusCenter
            };
            var helperPos = bossPos + new Vector2(-4f, -3f);
            var castLocXZ = bossPos + new Vector2(8f, 6f);
            var entities = new EntitySnapshot[]
            {
                MakeEnemy(BossEntityId, bossOid, bossPos),
                MakeEnemy(HelperEntityId, OidHelper, helperPos, isTargetable: false)
            };

            Step(multi, tracker, sink, 10_000L, ref frameIdx, bossPos, entities, Array.Empty<CombatEvent>(), out _);

            var castEv = MakeEvent(CombatEventKind.CastStarted, 10_100L, HelperEntityId, HelperEntityId, actionId, 0, new Vector3(castLocXZ.X, 0f, castLocXZ.Y));
            var tStart = Step(multi, tracker, sink, 10_100L, ref frameIdx, bossPos, entities, [castEv], out _);

            Assert.Single(sink.Hazards.ToArray());
            var h = sink.Hazards[0];
            Assert.Equal(actionId, sink.HazardMeta[0].ActionId);
            Assert.Equal(expectedKind, h.Kind);
            var expectedOrigin = expectSourceActorOrigin ? helperPos : castLocXZ;
            Assert.True(Vector2.Distance(h.Origin, expectedOrigin) < 0.1f, $"Expected origin {expectedOrigin}, got {h.Origin}");
            Assert.InRange(h.EndSec - tStart, expectedDurationSec - 0.1f, expectedDurationSec + 0.1f);
            Assert.InRange(h.StartSec, h.EndSec - 0.36f, h.EndSec - 0.34f);

            var finishEv = MakeEvent(CombatEventKind.CastFinished, 10_100L + (long)(expectedDurationSec * 1000f), HelperEntityId, HelperEntityId, actionId, 0);
            Step(multi, tracker, sink, 10_100L + (long)(expectedDurationSec * 1000f), ref frameIdx, bossPos, entities, [finishEv], out _);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
