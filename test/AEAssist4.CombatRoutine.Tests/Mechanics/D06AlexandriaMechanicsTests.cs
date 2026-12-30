using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d06alexandria (Alexandria, Territory 1199 / CFC 827):
/// all 3 bosses bounded and matching flow.json via SyncActiveBoss, all 13 explicit SimpleAoeComponent
/// durations and SourceActor/CastLocation origins verified against CN Lumina,
/// FFLogs-verified headmarker ownership (62u/139u/344u), and ResetRun cleanup.
/// </summary>
public sealed class D06AlexandriaMechanicsTests
{
    private const uint TerritoryId = 1199u;
    private const uint OidAntivirusX = 0x4173u;
    private const uint OidAmalgam = 0x416Au;
    private const uint OidEliminator = 0x41CEu;
    private const uint OidHelper = 9020u;

    private static readonly Vector2 AntivirusCenter = new(852f, 823f);
    private static readonly Vector2 AmalgamCenter = new(-533f, -373f);
    private static readonly Vector2 EliminatorCenter = new(-759f, -648f);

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d06_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d06alexandria", "scripts", "D06alexandriaEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"d06alexandria compile failed: {loaded.ErrorSummary}");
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
            new(0, SelfPlayerId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.BlackMage, 100, 110_000u, 110_000u, 10_000u, 10_000u, false)
            { Role = JobRole.MagicDps, PositionYalms = new Vector3(playerXZ.X + 5f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 100,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            150_000u, 150_000u, 10_000u, 10_000u,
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
    public void AllThreeBosses_BoundsAndHeadmarkerOwnership_MatchFlowAndFFLogs()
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

            // Boss 1: Antivirus X owns HM 62u and 344u.
            Step(multi, tracker, sink, 1_000L, ref frameIdx, AntivirusCenter, [MakeEnemy(BossEntityId, OidAntivirusX, AntivirusCenter)], Array.Empty<CombatEvent>(), out var b1);
            var b1Bounds = b1.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Rect, b1Bounds.Kind);
            Assert.Equal(AntivirusCenter, b1Bounds.Center);
            Assert.Equal(22.5f, b1Bounds.Param1);
            Assert.Equal(17.5f, b1Bounds.Param2);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 62u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 344u));

            // Boss 2: Amalgam owns HM 139u (Static Spark 36334u).
            multi.ResetRun();
            tracker.Reset();
            Step(multi, tracker, sink, 2_000L, ref frameIdx, AmalgamCenter, [MakeEnemy(BossEntityId, OidAmalgam, AmalgamCenter)], Array.Empty<CombatEvent>(), out var b2);
            var b2Bounds = b2.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Rect, b2Bounds.Kind);
            Assert.Equal(AmalgamCenter, b2Bounds.Center);
            Assert.Equal(23f, b2Bounds.Param1);
            Assert.Equal(23f, b2Bounds.Param2);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 139u));

            // Boss 3: Eliminator owns HM 139u (Electray 39243u).
            multi.ResetRun();
            tracker.Reset();
            Step(multi, tracker, sink, 3_000L, ref frameIdx, EliminatorCenter, [MakeEnemy(BossEntityId, OidEliminator, EliminatorCenter)], Array.Empty<CombatEvent>(), out var b3);
            var b3Bounds = b3.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Rect, b3Bounds.Kind);
            Assert.Equal(EliminatorCenter, b3Bounds.Center);
            Assert.Equal(15.5f, b3Bounds.Param1);
            Assert.Equal(15.5f, b3Bounds.Param2);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 139u));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(OidEliminator, 36793u, HazardKind.Circle, 6.0f, true)]
    [InlineData(OidEliminator, 39239u, HazardKind.Rect, 8.5f, false)]
    [InlineData(OidEliminator, 39616u, HazardKind.Donut, 7.0f, false)]
    [InlineData(OidEliminator, 39615u, HazardKind.Rect, 7.0f, false)]
    [InlineData(OidEliminator, 39007u, HazardKind.Cone, 5.0f, false)]
    [InlineData(OidEliminator, 39238u, HazardKind.Cone, 7.0f, false)]
    [InlineData(OidEliminator, 39249u, HazardKind.Cone, 7.0f, false)]
    [InlineData(OidEliminator, 39008u, HazardKind.Cone, 5.0f, false)]
    [InlineData(OidAmalgam, 36336u, HazardKind.Circle, 4.0f, false)]
    [InlineData(OidAmalgam, 39138u, HazardKind.Rect, 7.8f, false)]
    [InlineData(OidAmalgam, 36331u, HazardKind.Rect, 5.0f, false)]
    [InlineData(OidAmalgam, 36330u, HazardKind.Rect, 5.0f, false)]
    [InlineData(OidAmalgam, 36327u, HazardKind.Rect, 5.0f, false)]
    public void AllThirteenSimpleAoes_ExplicitDurationsAndOrigins_MatchLumina(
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

            var bossPos = bossOid == OidEliminator ? EliminatorCenter : AmalgamCenter;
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
