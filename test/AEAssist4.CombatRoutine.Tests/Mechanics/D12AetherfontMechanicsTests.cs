using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d12aetherfont (The Aetherfont, Territory 1126 / CFC 822):
/// all 3 bosses bounded via SyncActiveBoss, FFLogs-verified headmarker ownership (96u/139u/161u/218u),
/// explicit CN Lumina defaultDurationSec and SourceActor/CastLocation origins across representative
/// SimpleAoeComponents (incl. 16.5s 34551u, 10.0s 33351u/33354u, 9.0s 33348u, 6.0s 33353u/33360u,
/// 5.5s 33367u, 3.5s 33362u/33363u/33365u, 3.0s 33346u), and ResetRun cleanup.
/// </summary>
public sealed class D12AetherfontMechanicsTests
{
    private const uint TerritoryId = 1126u;
    private const uint OidLyngbakr = 0x3EEBu;
    private const uint OidArkas = 0x3EEAu;
    private const uint OidOctomammoth = 0x3EAAu;
    private const uint OidHelper = 9020u;

    private static readonly Vector2 LyngbakrCenter = new(-322f, 120f);
    private static readonly Vector2 ArkasCenter = new(425f, -440f);
    private static readonly Vector2 OctoCenter = new(-370f, -368f);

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d12_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d12aetherfont", "scripts", "D12aetherfontEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"d12aetherfont compile failed: {loaded.ErrorSummary}");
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
            new(0, SelfPlayerId, JobId.Paladin, 90, 110_000u, 110_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.Scholar, 90, 75_000u, 75_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 5f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 90,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            110_000u, 110_000u, 10_000u, 10_000u,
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
            Assert.Equal(8, multi.BossStageCount);
            Assert.Equal(TerritoryId, multi.TerritoryId);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Boss 1: Lyngbakr owns HM 96u (33342u) and 161u (33343u).
            Step(multi, tracker, sink, 1_000L, ref frameIdx, LyngbakrCenter, [MakeEnemy(BossEntityId, OidLyngbakr, LyngbakrCenter)], Array.Empty<CombatEvent>(), out var b1);
            Assert.NotEqual(ArenaShape.Unbounded, b1.DefaultBounds.Shape);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 96u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 161u));

            // Boss 2: Arkas owns HM 161u (34712u) and 218u (33368u TB).
            multi.ResetRun();
            tracker.Reset();
            Step(multi, tracker, sink, 2_000L, ref frameIdx, ArkasCenter, [MakeEnemy(BossEntityId, OidArkas, ArkasCenter)], Array.Empty<CombatEvent>(), out var b2);
            Assert.NotEqual(ArenaShape.Unbounded, b2.DefaultBounds.Shape);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 161u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 218u));

            // Boss 3: Octomammoth owns HM 139u (34436u).
            multi.ResetRun();
            tracker.Reset();
            Step(multi, tracker, sink, 3_000L, ref frameIdx, OctoCenter + new Vector2(0f, 20f), [MakeEnemy(BossEntityId, OidOctomammoth, OctoCenter)], Array.Empty<CombatEvent>(), out var b3);
            Assert.NotEqual(ArenaShape.Unbounded, b3.DefaultBounds.Shape);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 139u));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Theory]
    [InlineData(OidLyngbakr, 33344u, HazardKind.Cone, 5.0f, false)]
    [InlineData(OidArkas, 33365u, HazardKind.Circle, 3.5f, false)]
    [InlineData(OidArkas, 33367u, HazardKind.Circle, 5.5f, false)]
    [InlineData(OidArkas, 33360u, HazardKind.Circle, 6.0f, false)]
    [InlineData(OidArkas, 33362u, HazardKind.Circle, 3.5f, true)]
    [InlineData(OidArkas, 33363u, HazardKind.Rect, 3.5f, false)]
    [InlineData(OidOctomammoth, 33353u, HazardKind.Circle, 6.0f, true)]
    [InlineData(OidOctomammoth, 33351u, HazardKind.Circle, 10.0f, true)]
    [InlineData(OidOctomammoth, 33354u, HazardKind.Cone, 10.0f, false)]
    [InlineData(OidOctomammoth, 34551u, HazardKind.Cone, 16.5f, false)]
    [InlineData(OidOctomammoth, 33355u, HazardKind.Donut, 4.0f, false)]
    [InlineData(OidOctomammoth, 33348u, HazardKind.Cone, 9.0f, false)]
    [InlineData(OidOctomammoth, 33346u, HazardKind.Rect, 3.0f, false)]
    public void BossSimpleAoes_ExplicitDurationsAndOrigins_MatchLumina(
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
                OidLyngbakr => LyngbakrCenter,
                OidArkas => ArkasCenter,
                _ => OctoCenter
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
