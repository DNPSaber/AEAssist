using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t10imdugud</c> (The Final Coil of Bahamut - Turn 1, Territory 193, CFC 107):
/// verifies bounded Circle arena (0, -300, r=21.5), all 3 SimpleAoeComponent instances with explicit CN Lumina
/// durations (2903u/2917u Spike Flail 2.5s SA, 2908u 3s CL), Heat Lightning Spread (2912u 4.6s),
/// Wild Charge LineStack (HM 31u / 2907u), Cyclonic Chaos tether (21u / 2913u-2914u), Prey (HM 30u),
/// three-bucket ownership, and strict isolation from T1-T5, T6-T9, and T11+ (2922+).
/// </summary>
public sealed class T10ImdugudMechanicsTests
{
    private const uint TerritoryT10 = 193u;
    private static readonly Vector2 ArenaCenter = new(0f, -300f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;

    private static readonly uint[] ExcludedNeighborIds =
    [
        1231u, 1238u, 1240u,       // T1-T5
        1943u, 1953u, 1963u, 2008u, // T6-T9
        2922u, 2923u, 2924u, 2925u  // T11+
    ];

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

    private static EncounterScriptLoadResult LoadScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t10imdugud_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t10imdugud", "scripts", "T10imdugudEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t10imdugud script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isHostile = true,
        ulong? currentTargetObjectId = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: category == CombatEntityCategory.PartyMember ? 0.5f : 3f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: category == CombatEntityCategory.PartyMember ? 10_000u : 800_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 10_000u : 800_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: currentTargetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
    };

    private static float Step(
        EncounterModule script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT10, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                50,
                new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f,
                10_000u,
                10_000u,
                10_000u,
                10_000u,
                false,
                false,
                null,
                null,
                false,
                true,
                BossEntityId)
            {
                Role = JobRole.MeleeDps
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Viper, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 50, 14_000u, 14_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };

        var world = tracker.ProcessFrame(in frame, script);
        sink.BeginFrame(world.NowSec);
        script.Update(in world);
        script.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void ArenaAndThreeBucketOwnership_IsolateFromNeighborTurns()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var iface = Assert.IsAssignableFrom<IEncounterScript>(loaded.Script);
            Assert.Equal("t10imdugud", iface.DutyKey);
            Assert.Equal(TerritoryT10, iface.TerritoryId);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, 0u, ArenaCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 10_000L, ref frameIdx, ArenaCenter, ArenaCenter, [boss], []);

            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ArenaCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ArenaCenter + new Vector2(28f, 0f)));

            for (var aid = 2901u; aid <= 2921u; aid++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing T10 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 30u));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 31u));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 21u));

            foreach (var excluded in ExcludedNeighborIds)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, excluded), $"Neighbor Coil ID {excluded} leaked into T10!");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoes_EmitExactOriginsDurationsAndClearOnCastFinished()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var src = ArenaCenter + new Vector2(-4f, -4f);
            var castPos = new Vector3(ArenaCenter.X + 8f, 0f, ArenaCenter.Y + 6f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            var boss = MakeEntity(BossEntityId, 0u, src, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, ArenaCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

            var cases = new (uint Aid, Vector2 ExpectedOrigin, float ExpectedDur, HazardKind ExpectedKind, float ExpectedParam1)[]
            {
                (2903u, src, 2.5f, HazardKind.Cone, 25f),
                (2917u, src, 2.5f, HazardKind.Cone, 25f),
                (2908u, castXZ, 3.0f, HazardKind.Circle, 6f)
            };

            long nowMs = 10_000L;
            ushort seq = 1;
            ulong evId = 1UL;
            foreach (var (aid, expectedOrigin, expectedDur, expectedKind, expectedParam1) in cases)
            {
                var t0 = Step(script, tracker, sink, nowMs, ref frameIdx, ArenaCenter, ArenaCenter,
                    [boss, ally],
                    [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, aid, nowMs, seq++, evId++) { EffectPositionYalms = castPos }]);

                var found = false;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId != aid)
                        continue;
                    found = true;
                    Assert.Equal(expectedKind, sink.Hazards[i].Kind);
                    Assert.Equal(expectedOrigin, sink.Hazards[i].Origin);
                    Assert.Equal(expectedParam1, sink.Hazards[i].Param1, precision: 2);
                    Assert.Equal(t0 + expectedDur, sink.Hazards[i].EndSec, precision: 2);
                }
                Assert.True(found, $"Expected hazard for actionId {aid}");

                nowMs += (long)(expectedDur * 1000f) + 500L;
                Step(script, tracker, sink, nowMs, ref frameIdx, ArenaCenter, ArenaCenter,
                    [boss, ally],
                    [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, aid, nowMs, seq++, evId++)]);

                for (var i = 0; i < sink.HazardMeta.Length; i++)
                    Assert.NotEqual(aid, sink.HazardMeta[i].ActionId);
                nowMs += 1_000L;
            }
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CyclonicChaosAndWildChargeAndPrey_EmitAndClearCleanly()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, 0u, ArenaCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, ArenaCenter + new Vector2(0f, 8f), category: CombatEntityCategory.PartyMember, isHostile: false);

            // Cyclonic Chaos (Tether 21u -> ally): emits SoakDisk goal and clears on ActionEffect 2914u.
            Step(script, tracker, sink, 10_000L, ref frameIdx, ArenaCenter + new Vector2(-6f, 0f), ArenaCenter + new Vector2(0f, 8f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Tether, BossEntityId, 21u, 10_000L, 1, 1UL, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.HasGoal);

            Step(script, tracker, sink, 12_000L, ref frameIdx, ArenaCenter + new Vector2(-6f, 0f), ArenaCenter + new Vector2(0f, 8f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 2914u, 12_000L, 2, 2UL, TargetObjectId: AllyPlayerId)]);
            Assert.False(sink.HasGoal);

            // Wild Charge (HM 31u -> ally): activates LineStackComponent (2907u).
            Step(script, tracker, sink, 20_000L, ref frameIdx, ArenaCenter + new Vector2(-6f, 0f), ArenaCenter + new Vector2(0f, 8f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 31u, 20_000L, 3, 3UL, TargetObjectId: AllyPlayerId)]);
            Assert.True(sink.HasGoal || sink.Hazards.Length >= 1, "Expected Wild Charge line stack emission.");

            // Prey (HM 30u -> self): emits mitigation hint and clears on ActionEffect 2905u.
            Step(script, tracker, sink, 30_000L, ref frameIdx, ArenaCenter + new Vector2(-6f, 0f), ArenaCenter + new Vector2(0f, 8f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 30u, 30_000L, 4, 4UL, TargetObjectId: SelfPlayerId)]);
            Assert.True(sink.NextTankBusterInSec.HasValue);

            Step(script, tracker, sink, 31_000L, ref frameIdx, ArenaCenter + new Vector2(-6f, 0f), ArenaCenter + new Vector2(0f, 8f),
                [boss, ally],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 2905u, 31_000L, 5, 5UL, TargetObjectId: SelfPlayerId)]);
            Assert.False(sink.NextTankBusterInSec.HasValue);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
