using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d02tower_of_babil (The Tower of Babil, Territory 969 / CFC 785):
/// all 3 bosses bounded and matching flow.json via SyncActiveBoss, all 17 explicit SimpleAoeComponent
/// durations and SourceActor/CastLocation origins verified against CN Lumina (incl. 9.5s 25329u/25327u,
/// 7.0s 25158u/25328u/25157u/25326u/25337u/25343u, 6.0s 25356u/25357u), and ResetRun cleanup.
/// </summary>
public sealed class D02TowerOfBabilMechanicsTests
{
    private const uint TerritoryId = 969u;
    private const uint OidBarnabas = 0x33F7u;
    private const uint OidLugae = 0x33FAu;
    private const uint OidAnima = 0x33FDu;
    private const uint OidHelper = 9020u;

    private static readonly Vector2 BarnabasCenter = new(-300f, 71f);
    private static readonly Vector2 LugaeCenter = new(221f, 306f);
    private static readonly Vector2 AnimaCenter = new(0f, -180f);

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d02babil_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d02tower_of_babil", "scripts", "D02towerOfBabilEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"d02tower_of_babil compile failed: {loaded.ErrorSummary}");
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
            new(0, SelfPlayerId, JobId.Paladin, 83, 80_000u, 80_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.WhiteMage, 83, 55_000u, 55_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 5f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 83,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            80_000u, 80_000u, 10_000u, 10_000u,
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
    public void AllThreeBosses_HaveBoundedArenas_MatchingFlowJson()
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
            var nowMs = 1_000L;

            (uint oid, Vector2 center)[] bosses =
            [
                (OidBarnabas, BarnabasCenter),
                (OidLugae, LugaeCenter),
                (OidAnima, AnimaCenter)
            ];

            foreach (var (oid, center) in bosses)
            {
                multi.ResetRun();
                tracker.Reset();
                Step(multi, tracker, sink, nowMs, ref frameIdx, center, [MakeEnemy(BossEntityId, oid, center)], Array.Empty<CombatEvent>(), out var active);
                Assert.NotEqual(ArenaShape.Unbounded, active.DefaultBounds.Shape);
                Assert.True(active.CurrentBounds.ToArenaBounds().ContainsRawPoint(center));
                nowMs += 500L;
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(OidBarnabas, 25329u, HazardKind.Circle, 9.5f, true)]
    [InlineData(OidBarnabas, 25158u, HazardKind.Circle, 7.0f, true)]
    [InlineData(OidBarnabas, 25328u, HazardKind.Circle, 7.0f, true)]
    [InlineData(OidBarnabas, 25323u, HazardKind.Circle, 3.0f, true)]
    [InlineData(OidBarnabas, 25330u, HazardKind.Circle, 3.0f, true)]
    [InlineData(OidBarnabas, 25327u, HazardKind.Rect, 9.5f, false)]
    [InlineData(OidBarnabas, 25159u, HazardKind.Rect, 3.5f, false)]
    [InlineData(OidBarnabas, 25322u, HazardKind.Rect, 3.5f, false)]
    [InlineData(OidBarnabas, 25157u, HazardKind.Rect, 7.0f, false)]
    [InlineData(OidBarnabas, 25326u, HazardKind.Rect, 7.0f, false)]
    [InlineData(OidLugae, 25335u, HazardKind.Circle, 3.5f, false)]
    [InlineData(OidLugae, 25337u, HazardKind.Cross, 7.0f, false)]
    [InlineData(OidLugae, 25340u, HazardKind.Rect, 3.0f, false)]
    [InlineData(OidAnima, 25356u, HazardKind.Circle, 6.0f, true)]
    [InlineData(OidAnima, 25357u, HazardKind.Rect, 6.0f, false)]
    [InlineData(OidAnima, 24168u, HazardKind.Rect, 3.5f, false)]
    [InlineData(OidAnima, 25343u, HazardKind.Rect, 7.0f, false)]
    public void AllSeventeenSimpleAoes_ExplicitDurationsAndOrigins_MatchLumina(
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
                OidBarnabas => BarnabasCenter,
                OidLugae => LugaeCenter,
                _ => AnimaCenter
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
            // ArenaChangeComponent emits a follow-up donut after 25159u/25322u finishes; verify the SimpleAoe itself cleared.
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (actionId is 25159u or 25322u && sink.Hazards[i].Kind == HazardKind.Donut)
                    continue;
                Assert.NotEqual(actionId, sink.HazardMeta[i].ActionId);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
