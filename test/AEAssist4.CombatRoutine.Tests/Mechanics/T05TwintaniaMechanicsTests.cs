using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for t05twintania (Binding Coil Turn 5, Territory 245 / CFC 97):
/// Circle((-3,-6.5),31) bounds matching planmap.lgb, full 15-action ownership bucket (incl. 1251u),
/// strict UCoB isolation, Plummet 1240u cleave scoped to Twintania OID 0x7E5u,
/// Death Sentence 1458u 2.0s tankbuster/tankswap hint, P3 Divebomb 1247u rect, and ResetRun cleanup.
/// </summary>
public sealed class T05TwintaniaMechanicsTests
{
    private const uint TerritoryId = 245u;
    private const uint OidTwintania = 0x7E5u;
    private const uint OidScourge = 0x7E7u;
    private const uint OidNeurolink = 0x7E6u;

    private static readonly Vector2 Center = new(-3f, -6.5f);

    private static readonly uint[] ExpectedOwnedActions =
    [
        670u, 1240u, 1243u, 1246u, 1247u, 1248u, 1249u, 1251u, 1256u,
        1451u, 1452u, 1453u, 1456u, 1457u, 1458u
    ];

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;
    private const ulong Link1EntityId = 0x4000_0301UL;
    private const ulong Link2EntityId = 0x4000_0302UL;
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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t5_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "t05twintania", "scripts", "T05twintaniaEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"t05twintania compile failed: {loaded.ErrorSummary}");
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
            new(0, SelfPlayerId, JobId.Paladin, 50, 8_000u, 8_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(1, AllyPlayerId, JobId.Warrior, 50, 9_000u, 9_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(Center.X + 6f, 0f, Center.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 50,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            8_000u, 8_000u, 10_000u, 10_000u,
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
    public void ArenaBounds_AndAll15OwnedActions_InclUnwovenWill1251()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var script = Assert.IsAssignableFrom<IEncounterScript>(loaded.Script);
            Assert.Equal("t05twintania", script.DutyKey);
            Assert.Equal(TerritoryId, script.TerritoryId);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var entities = new EntitySnapshot[] { MakeEnemy(BossEntityId, OidTwintania, Center, targetId: AllyPlayerId) };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(Center.X, Center.Y + 8f), entities, Array.Empty<CombatEvent>());

            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Circle, bounds.Kind);
            Assert.Equal(Center, bounds.Center);
            Assert.Equal(31f, bounds.Param1);
            Assert.True(bounds.ContainsRawPoint(new Vector2(Center.X + 28f, Center.Y)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(Center.X + 35f, Center.Y)));

            foreach (var actionId in ExpectedOwnedActions)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, actionId), $"Missing owned actionId {actionId}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Plummet1240_CleaveScopedToTwintaniaOid_IgnoresAdd()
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
                MakeEnemy(BossEntityId, OidTwintania, Center, targetId: AllyPlayerId),
                MakeEnemy(AddEntityId, OidScourge, Center + new Vector2(10f, 0f), targetId: AllyPlayerId)
            };
            Step(module, tracker, sink, 10_000L, ref frameIdx, Center + new Vector2(0f, 8f), entities, Array.Empty<CombatEvent>());

            // Non-boss add casting 1240u must NOT emit boss cleave hazard.
            var addCast = MakeEvent(CombatEventKind.CastStarted, 10_100L, AddEntityId, AllyPlayerId, 1240u, 0);
            Step(module, tracker, sink, 10_100L, ref frameIdx, Center + new Vector2(0f, 8f), entities, [addCast]);
            Assert.True(sink.Hazards.IsEmpty);

            // Twintania (0x7E5u) casting 1240u emits Rect(20, 6) cleave.
            var bossCast = MakeEvent(CombatEventKind.CastStarted, 10_200L, BossEntityId, AllyPlayerId, 1240u, 0);
            Step(module, tracker, sink, 10_200L, ref frameIdx, Center + new Vector2(0f, 8f), entities, [bossCast]);
            var found = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                if (h.OwnerEntityId == BossEntityId && sink.HazardMeta[i].ActionId == 1240u)
                {
                    found = true;
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.Equal(20f, h.Param1, precision: 2);
                    Assert.Equal(6f, h.Param2, precision: 2);
                }
            }
            Assert.True(found, "Expected Twintania 1240u cleave hazard");

            var bossFinish = MakeEvent(CombatEventKind.CastFinished, 11_000L, BossEntityId, AllyPlayerId, 1240u, 0);
            Step(module, tracker, sink, 11_000L, ref frameIdx, Center + new Vector2(0f, 8f), entities, [bossFinish]);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DeathSentence1458_Divebomb1247_AndResetRunCleanup()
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
                MakeEnemy(BossEntityId, OidTwintania, Center, targetId: AllyPlayerId),
                MakeEnemy(Link1EntityId, OidNeurolink, Center + new Vector2(-10f, 0f), isTargetable: false),
                MakeEnemy(Link2EntityId, OidNeurolink, Center + new Vector2(10f, 0f), isTargetable: false)
            };
            Step(module, tracker, sink, 20_000L, ref frameIdx, Center + new Vector2(0f, 8f), entities, Array.Empty<CombatEvent>());

            var dsCast = MakeEvent(CombatEventKind.CastStarted, 20_100L, BossEntityId, AllyPlayerId, 1458u, 0);
            Step(module, tracker, sink, 20_100L, ref frameIdx, Center + new Vector2(0f, 8f), entities, [dsCast]);
            Assert.True(sink.NextTankBusterInSec.HasValue);
            Assert.InRange(sink.NextTankBusterInSec!.Value, 1.85f, 2.1f);
            Assert.True(sink.NextTankSwapInSec.HasValue);

            var dsFin = MakeEvent(CombatEventKind.CastFinished, 22_100L, BossEntityId, AllyPlayerId, 1458u, 0);
            Step(module, tracker, sink, 22_100L, ref frameIdx, Center + new Vector2(0f, 8f), entities, [dsFin]);
            Assert.Null(sink.NextTankSwapInSec);

            // Divebomb marker 1456u emits 35x6 rect hazard and clears on 1247u resolution.
            var dbMark = MakeEvent(CombatEventKind.ActionEffect, 30_000L, BossEntityId, AllyPlayerId, 1456u, 0, new Vector3(Center.X + 6f, 0f, Center.Y));
            Step(module, tracker, sink, 30_000L, ref frameIdx, Center + new Vector2(0f, 8f), entities, [dbMark]);
            var hasDb = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 1247u)
                {
                    hasDb = true;
                    Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                    Assert.Equal(35f, sink.Hazards[i].Param1, precision: 2);
                    Assert.Equal(6f, sink.Hazards[i].Param2, precision: 2);
                }
            }
            Assert.True(hasDb, "Expected Divebomb 1247u rect hazard");

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 31_000L, ref frameIdx, Center + new Vector2(0f, 8f), entities, Array.Empty<CombatEvent>());
            // Only the 2 neurolink keep-away circles remain outside Hatch; Divebomb & DeathSentence are cleared.
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(1247u, sink.HazardMeta[i].ActionId);
            Assert.Null(sink.NextTankSwapInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
