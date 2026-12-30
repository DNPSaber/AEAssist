using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d12aurum_vale</c> (The Aurum Vale Duty Support rework, Territory 1331, CFC 5):
/// covers all 3 bosses (Locksmith, Coincounter, Miser's Mistress) via
/// <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>, verifying bounded arenas,
/// all 7 SimpleAoeComponent instances with explicit CN Lumina durations (45741u 3.5s CL, 45747u 2.5s SA,
/// 45743u 3s SA, 45746u 4s SA, 45745u 5s SA, 45744u 3s SA, 45996u 4s SA), DonutSector outer/inner sizes,
/// CastFinished cleanup, MorbolFruit affordance, and ownership.
/// </summary>
public sealed class D12AurumValeMechanicsTests
{
    private const uint TerritoryAurumVale = 1331u;
    private const uint OidLocksmith = 0x4B0Cu;
    private const uint OidCoincounter = 0x4B0Du;
    private const uint OidMisersMistress = 0x4B0Eu;
    private const uint OidGoldLungFruit = 0x1E8ED9u;

    private static readonly Vector2 LocksmithCenter = new(36.7f, 6.0f);
    private static readonly Vector2 CoincounterCenter = new(-150.779f, -140.829f);
    private static readonly Vector2 MistressCenter = new(-399.8f, -126.0f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong FruitEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d12aurum_vale_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d12aurum_vale", "scripts", "D12aurumValeEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d12aurum_vale script compile failed: {loaded.ErrorSummary}");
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
        HitboxRadiusYalms: category == CombatEntityCategory.PartyMember ? 0.5f : 2.5f,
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
        CombatEvent[] events,
        StatusSnapshot[]? statuses = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryAurumVale, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                49,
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
                new(0, SelfPlayerId, JobId.Viper, 49, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 49, 140_000u, 140_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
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
        (uint Aid, Vector2 ExpectedOrigin, float ExpectedDur, HazardKind ExpectedKind, float ExpectedParam1, float? ExpectedParam2)[] cases)
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        ulong frameIdx = 1UL;
        var boss = MakeEntity(BossEntityId, bossOid, sourcePos, currentTargetObjectId: AllyPlayerId);
        var ally = MakeEntity(AllyPlayerId, 0u, arenaCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

        long nowMs = 10_000L;
        ushort seq = 1;
        ulong evId = 1UL;
        foreach (var (aid, expectedOrigin, expectedDur, expectedKind, expectedParam1, expectedParam2) in cases)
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
                Assert.Equal(expectedKind, hazards[i].Kind);
                Assert.Equal(expectedOrigin, hazards[i].Origin);
                Assert.Equal(t0 + expectedDur, hazards[i].EndSec, precision: 2);
                Assert.Equal(BossEntityId, hazards[i].OwnerEntityId);
                Assert.Equal(expectedParam1, hazards[i].Param1, precision: 2);
                if (expectedParam2.HasValue)
                    Assert.Equal(expectedParam2.Value, hazards[i].Param2, precision: 2);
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
    public void Boss1Locksmith_SimpleAoeFruitAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d12aurum_vale", script.DutyKey);
            Assert.Equal(TerritoryAurumVale, script.TerritoryId);

            var src = new Vector2(30f, 0f);
            var castPos = new Vector3(44f, 0f, 12f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidLocksmith, LocksmithCenter, src, castPos,
            [
                (45741u, castXZ, 3.5f, HazardKind.Circle, 8f, null)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidLocksmith, LocksmithCenter, currentTargetObjectId: AllyPlayerId);
            var fruit = MakeEntity(FruitEntityId, OidGoldLungFruit, LocksmithCenter + new Vector2(6f, 0f), category: CombatEntityCategory.Friendly, isHostile: false);
            var statuses = new[]
            {
                new StatusSnapshot(SelfPlayerId, 302u, BossEntityId, 20_000L, (byte)3)
            };
            Step(script, tracker, sink, 50_000L, ref frameIdx, LocksmithCenter, LocksmithCenter, [boss, fruit], [], statuses);

            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(LocksmithCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(LocksmithCenter + new Vector2(40f, 0f)));
            Assert.True(sink.Affordances.Length >= 1);
            foreach (var aid in new[] { 45741u, 45742u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Coincounter_AllFiveSimpleAoesAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var src = new Vector2(-156f, -146f);
            var castPos = new Vector3(-144f, 0f, -135f);
            VerifyAoeCases(script, OidCoincounter, CoincounterCenter, src, castPos,
            [
                (45747u, src, 2.5f, HazardKind.DonutSector, 19f, 8f),
                (45743u, src, 3f, HazardKind.Rect, 21f, 3.5f),
                (45746u, src, 4f, HazardKind.Circle, 12f, null),
                (45745u, src, 5f, HazardKind.Cone, 10f, null),
                (45744u, src, 3f, HazardKind.Cone, 10f, null)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidCoincounter, CoincounterCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, CoincounterCenter, CoincounterCenter, [boss], []);
            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(CoincounterCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(CoincounterCenter + new Vector2(30f, 0f)));
            foreach (var aid in new[] { 45743u, 45744u, 45745u, 45746u, 45747u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3MisersMistress_SimpleAoeAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);

            var src = new Vector2(-406f, -132f);
            var castPos = new Vector3(-392f, 0f, -118f);
            VerifyAoeCases(script, OidMisersMistress, MistressCenter, src, castPos,
            [
                (45996u, src, 4f, HazardKind.Cone, 15.85f, null)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidMisersMistress, MistressCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, MistressCenter, MistressCenter, [boss], []);
            Assert.False(sink.ArenaBounds.IsUnbounded);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(MistressCenter));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(MistressCenter + new Vector2(40f, 0f)));
            foreach (var aid in new[] { 45996u, 45997u, 45998u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
