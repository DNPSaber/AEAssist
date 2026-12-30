using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d04vanguard (Vanguard, Territory 1198 / CFC 831):
/// all 3 bosses bounded via SyncActiveBoss, explicit Lumina defaultDurationSec and SourceActor/CastLocation
/// origins across representative SimpleAoeComponents (incl. 9.0s 36570u, 10.0s 36575u, 10.5s 39240u,
/// 5.6/6.2/6.8s Zander cones, Protector 2.5/3.0/5.0s AoEs), SpreadFromCast 37349u (8.0s),
/// and ResetRun cleanup.
/// </summary>
public sealed class D04VanguardMechanicsTests
{
    private const uint TerritoryId = 1198u;
    private const uint OidCommander = 0x411Du;
    private const uint OidProtector = 0x4237u;
    private const uint OidZander = 0x411Eu;
    private const uint OidHelper = 9020u;

    private static readonly Vector2 CommanderCenter = new(-100f, 207f);
    private static readonly Vector2 ProtectorCenter = new(0f, -100f);
    private static readonly Vector2 ZanderCenter = new(90f, -430f);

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d04_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d04vanguard", "scripts", "D04vanguardEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"d04vanguard compile failed: {loaded.ErrorSummary}");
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
            new(0, SelfPlayerId, JobId.Paladin, 97, 130_000u, 130_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.WhiteMage, 97, 90_000u, 90_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 5f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 97,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            130_000u, 130_000u, 10_000u, 10_000u,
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
    public void AllThreeBosses_HaveBoundedArenas_AndSyncCleanly()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(7, multi.BossStageCount);
            Assert.Equal(TerritoryId, multi.TerritoryId);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var nowMs = 1_000L;

            (uint oid, Vector2 center)[] bosses =
            [
                (OidCommander, CommanderCenter),
                (OidProtector, ProtectorCenter),
                (OidZander, ZanderCenter)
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
    [InlineData(OidCommander, 36570u, HazardKind.Circle, 9.0f, false)]
    [InlineData(OidProtector, 37160u, HazardKind.Circle, 3.0f, true)]
    [InlineData(OidProtector, 37350u, HazardKind.Circle, 5.0f, true)]
    [InlineData(OidProtector, 39016u, HazardKind.Circle, 3.0f, false)]
    [InlineData(OidProtector, 37155u, HazardKind.Rect, 2.5f, false)]
    [InlineData(OidProtector, 37156u, HazardKind.Circle, 2.5f, false)]
    [InlineData(OidProtector, 37151u, HazardKind.Rect, 3.0f, false)]
    [InlineData(OidZander, 36581u, HazardKind.Cone, 5.6f, false)]
    [InlineData(OidZander, 36583u, HazardKind.Cone, 6.8f, false)]
    [InlineData(OidZander, 36575u, HazardKind.Rect, 10.0f, false)]
    [InlineData(OidZander, 39240u, HazardKind.Rect, 10.5f, false)]
    public void AllThreeBosses_SimpleAoeDurationsAndOrigins_MatchLumina(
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
                OidCommander => CommanderCenter,
                OidProtector => ProtectorCenter,
                _ => ZanderCenter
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

    [Fact]
    public void ProtectorSpread37349_Uses8sDuration_AndResetRunClears()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var entities = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidProtector, ProtectorCenter) };
            Step(multi, tracker, sink, 20_000L, ref frameIdx, ProtectorCenter, entities, Array.Empty<CombatEvent>(), out _);

            var spreadEv = MakeEvent(CombatEventKind.CastStarted, 20_100L, BossEntityId, AllyPlayerId, 37349u, 0);
            var tStart = Step(multi, tracker, sink, 20_100L, ref frameIdx, ProtectorCenter, entities, [spreadEv], out _);

            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(37349u, sink.HazardMeta[0].ActionId);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.InRange(sink.Hazards[0].Param1, 8f, 9f);
            Assert.InRange(sink.Hazards[0].EndSec - tStart, 7.9f, 8.1f);

            multi.ResetRun();
            tracker.Reset();
            Step(multi, tracker, sink, 21_000L, ref frameIdx, ProtectorCenter, entities, Array.Empty<CombatEvent>(), out _);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
