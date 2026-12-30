using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d04doma_castle</c> (Doma Castle, Territory 1144, CFC 241):
/// covers all 3 bosses (Magitek Rearguard, Magitek Hexadrone, Hypertuned Grynewaht) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 6 SimpleAoeComponent instances with explicit CN Lumina durations (8351u/8352u/8353u/8354u 3s,
/// 8369u 6s charge rect, 8367u 10s proximity bomb) and SourceActor origins for non-targetArea casts,
/// Boss 1 CleaveComponent (8349u) scoped to 0x1BCCu, ChainMine (tether 60 / id 9287u),
/// ThermobaricChargeBait (status 1253 / id 8366u), and three-bucket ownership.
/// </summary>
public sealed class D04DomaCastleMechanicsTests
{
    private const uint TerritoryDomaCastle = 1144u;
    private const uint OidRearguard = 0x1BCCu;
    private const uint OidHexadrone = 0x1BD0u;
    private const uint OidGrynewaht = 0x1BD4u;
    private const uint OidUnrelatedAdd = 0x9999u;

    private static readonly Vector2 RearguardCenter = new(124.64f, 17.54f);
    private static readonly Vector2 HexadroneCenter = new(-240f, 130.5f);
    private static readonly Vector2 GrynewahtCenter = new(-240f, -198f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong AddEntityId = 0x4000_0200UL;
    private const ulong MineEntityId = 0x4000_0300UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d04doma_castle_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d04doma_castle", "scripts", "D04domaCastleEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d04doma_castle script compile failed: {loaded.ErrorSummary}");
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
        bool isTargetable = true,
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
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: category == CombatEntityCategory.PartyMember ? 100_000u : 2_000_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 100_000u : 2_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: currentTargetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
    };

    private static float Step(
        MultiBossEncounterScript script,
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
            Header = new CombatFrameHeader(nowMs, TerritoryDomaCastle, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                67,
                new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f,
                100_000u,
                100_000u,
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
                new(0, SelfPlayerId, JobId.Viper, 67, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 67, 140_000u, 140_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };

        var active = script.SyncActiveBoss(in frame);
        var world = tracker.ProcessFrame(in frame, active);
        sink.BeginFrame(world.NowSec);
        script.Update(in world);
        script.Emit(in world, sink);
        return world.NowSec;
    }

    private static void VerifyAoeCases(
        MultiBossEncounterScript script,
        uint bossOid,
        Vector2 arenaCenter,
        Vector2 sourcePos,
        Vector3 castLoc,
        (uint Aid, Vector2 ExpectedOrigin, float ExpectedDur, float? ExpectedParam1)[] cases)
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        ulong frameIdx = 1UL;
        var boss = MakeEntity(BossEntityId, bossOid, sourcePos, currentTargetObjectId: AllyPlayerId);
        var ally = MakeEntity(AllyPlayerId, 0u, arenaCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

        long nowMs = 10_000L;
        ushort seq = 1;
        ulong evId = 1UL;
        foreach (var (aid, expectedOrigin, expectedDur, expectedParam1) in cases)
        {
            var t0 = Step(script, tracker, sink, nowMs, ref frameIdx, arenaCenter, arenaCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, aid, nowMs, seq++, evId++) { EffectPositionYalms = castLoc }]);

            var found = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId != aid)
                    continue;
                found = true;
                Assert.Equal(expectedOrigin, hazards[i].Origin);
                Assert.Equal(t0 + expectedDur, hazards[i].EndSec, precision: 2);
                Assert.Equal(BossEntityId, hazards[i].OwnerEntityId);
                if (expectedParam1.HasValue)
                    Assert.Equal(expectedParam1.Value, hazards[i].Param1, precision: 2);
            }
            Assert.True(found, $"Expected hazard for actionId {aid} on boss 0x{bossOid:X}");

            nowMs += (long)(expectedDur * 1000f) + 500L;
            Step(script, tracker, sink, nowMs, ref frameIdx, arenaCenter, arenaCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, aid, nowMs, seq++, evId++)]);

            var postMeta = sink.HazardMeta;
            for (var i = 0; i < postMeta.Length; i++)
                Assert.NotEqual(aid, postMeta[i].ActionId);
            nowMs += 1_000L;
        }
    }

    [Fact]
    public void Boss1Rearguard_SimpleAoesScopedCleaveAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d04doma_castle", script.DutyKey);
            Assert.Equal(TerritoryDomaCastle, script.TerritoryId);

            var src = new Vector2(118f, 12f);
            var castPos = new Vector3(132f, 0f, 24f);
            VerifyAoeCases(script, OidRearguard, RearguardCenter, src, castPos,
            [
                (8351u, src, 3f, 6f),
                (8352u, src, 3f, 6f),
                (8353u, src, 3f, 45.9f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidRearguard, RearguardCenter, currentTargetObjectId: AllyPlayerId);
            var unrelatedAdd = MakeEntity(AddEntityId, OidUnrelatedAdd, RearguardCenter + new Vector2(6f, 0f), currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, RearguardCenter + new Vector2(0f, 5f), category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 20_000L, ref frameIdx, RearguardCenter + new Vector2(-4f, 0f), RearguardCenter + new Vector2(0f, 5f),
                [boss, unrelatedAdd, ally],
                []);

            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(RearguardCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(RearguardCenter + new Vector2(30f, 0f)));

            var cleaveCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 8349u)
                    continue;
                cleaveCount++;
                Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                Assert.Equal(43.5f, sink.Hazards[i].Param1, precision: 2);
                Assert.Equal(3f, sink.Hazards[i].Param2, precision: 2);
                Assert.Equal(BossEntityId, sink.Hazards[i].OwnerEntityId);
            }
            Assert.Equal(1, cleaveCount);

            // Non-boss enemy targeting ally and even casting 8349u must not emit the scoped cleave.
            var trackerAdd = new EncounterWorldTracker();
            var sinkAdd = new EncounterMechanicSink();
            ulong addFrameIdx = 1UL;
            var bossNoTarget = MakeEntity(BossEntityId, OidRearguard, RearguardCenter, currentTargetObjectId: null);
            Step(script, trackerAdd, sinkAdd, 25_000L, ref addFrameIdx, RearguardCenter + new Vector2(-4f, 0f), RearguardCenter + new Vector2(0f, 5f),
                [bossNoTarget, unrelatedAdd, ally],
                [new CombatEvent(CombatEventKind.CastStarted, AddEntityId, 8349u, 25_000L, 1, 1UL)]);

            for (var i = 0; i < sinkAdd.HazardMeta.Length; i++)
                Assert.NotEqual(8349u, sinkAdd.HazardMeta[i].ActionId);

            foreach (var aid in new[] { 8349u, 8351u, 8352u, 8353u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Hexadrone_SimpleAoeChainMineAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var src = new Vector2(-245f, 125f);
            var castPos = new Vector3(-232f, 0f, 138f);
            VerifyAoeCases(script, OidHexadrone, HexadroneCenter, src, castPos,
            [
                (8354u, src, 3f, 8.24f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidHexadrone, HexadroneCenter, currentTargetObjectId: AllyPlayerId);
            var mine = MakeEntity(MineEntityId, 7121u, new Vector2(-250f, 130.5f), isTargetable: false);
            var ally = MakeEntity(AllyPlayerId, 0u, HexadroneCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

            var t0 = Step(script, tracker, sink, 15_000L, ref frameIdx, HexadroneCenter, HexadroneCenter,
                [boss, mine, ally],
                [new CombatEvent(CombatEventKind.Tether, MineEntityId, 60u, 15_000L, 1, 1UL, TargetObjectId: AllyPlayerId)]);

            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(HexadroneCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(HexadroneCenter + new Vector2(30f, 0f)));

            var foundMine = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.Hazards[i].Id != 9287u)
                    continue;
                foundMine = true;
                Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                Assert.Equal(40f, sink.Hazards[i].Param1, precision: 2);
                Assert.Equal(2f, sink.Hazards[i].Param2, precision: 2);
                Assert.Equal(t0 + 5.6f, sink.Hazards[i].EndSec, precision: 2);
            }
            Assert.True(foundMine, "Expected ChainMine rect hazard (id 9287u) after tether 60.");

            Step(script, tracker, sink, 16_000L, ref frameIdx, HexadroneCenter, HexadroneCenter,
                [boss, mine, ally],
                [new CombatEvent(CombatEventKind.TetherBroken, MineEntityId, 60u, 16_000L, 2, 2UL, TargetObjectId: AllyPlayerId)]);

            for (var i = 0; i < sink.Hazards.Length; i++)
                Assert.NotEqual(9287u, sink.Hazards[i].Id);

            foreach (var aid in new[] { 8354u, 8355u, 8357u, 9287u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 62u));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 60u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Grynewaht_SimpleAoesThermobaricAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var src = new Vector2(-246f, -204f);
            var castPos = new Vector3(-230f, 0f, -192f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            var chargeDist = Vector2.Distance(src, castXZ);

            VerifyAoeCases(script, OidGrynewaht, GrynewahtCenter, src, castPos,
            [
                (8369u, src, 6f, chargeDist),
                (8367u, castXZ, 10f, 30f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidGrynewaht, GrynewahtCenter, currentTargetObjectId: AllyPlayerId);
            var ally = MakeEntity(AllyPlayerId, 0u, GrynewahtCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

            Step(script, tracker, sink, 18_000L, ref frameIdx, GrynewahtCenter, GrynewahtCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, 1253u, 18_000L, 1, 1UL, TargetObjectId: SelfPlayerId)]);

            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(GrynewahtCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(GrynewahtCenter + new Vector2(30f, 0f)));

            var foundBait = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.Hazards[i].Id != 8366u)
                    continue;
                foundBait = true;
                Assert.Equal(GrynewahtCenter, sink.Hazards[i].Origin);
                Assert.Equal(23f, sink.Hazards[i].Param1, precision: 2);
            }
            Assert.True(foundBait, "Expected ThermobaricChargeBait hazard (id 8366u) when local player has Prey status 1253.");

            Step(script, tracker, sink, 19_000L, ref frameIdx, GrynewahtCenter, GrynewahtCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.StatusRemoved, BossEntityId, 1253u, 19_000L, 2, 2UL, TargetObjectId: SelfPlayerId)]);

            for (var i = 0; i < sink.Hazards.Length; i++)
                Assert.NotEqual(8366u, sink.Hazards[i].Id);

            foreach (var aid in new[] { 8360u, 8361u, 8362u, 8363u, 8365u, 8366u, 8367u, 8369u, 9287u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, 99u));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, 60u));
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
