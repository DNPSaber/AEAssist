using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>t10ramuhh</c> (The Striking Tree Hard, Territory 374, CFC 77):
/// verifies Circle(0,0,21.5) arena bounds, strict Hard-only ownership (2274-2283, zero EX5 2284-2292/2370 leakage),
/// explicit SimpleAoe durations (2282/2275 3.0s SourceActor, 2277 4.0s CastLocation), Shock Strike (2274) scoped to 0xBAB,
/// Judgment Bolt (2279) Raidwide hint, Chaotic Strike boss-sourced HM 21 cleanse goal fix, and ResetRun cleanup.
/// </summary>
public sealed class T10RamuhhMechanicsTests
{
    private const uint TerritoryId = 374u;
    private const uint OidRamuhHard = 0xBABu;
    private const uint OidArbiter = 0xBACu;

    private const uint AidShockStrike = 2274u;
    private const uint AidThunderspark = 2275u;
    private const uint AidThunderstormShell = 2276u;
    private const uint AidThunderstormGround = 2277u;
    private const uint AidThunderstormPlayer = 2278u;
    private const uint AidJudgmentBolt = 2279u;
    private const uint AidChaoticStrike = 2280u;
    private const uint AidRollingThunder = 2281u;
    private const uint AidThunderstrike = 2282u;
    private const uint AidStaticCharge = 2283u;

    private const uint IconChaoticStrike = 1u;
    private const uint IconThunderstorm = 21u;
    private const uint SidTerror = 66u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong ArbiterEntityId = 0x4000_0101UL;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("AEAssist4.sln not found.");
    }

    private static EncounterScriptLoadResult LoadScript(out string tempDir)
    {
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t10ramuhh_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t10ramuhh", "scripts", "T10ramuhhEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"t10ramuhh script compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient cleanup failures.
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

    private static void AssertNoExtremeIds(ReadOnlySpan<uint> ownedActions)
    {
        for (var id = 2284u; id <= 2292u; id++)
            Assert.False(ContainsId(ownedActions, id), $"Unexpected EX5 ActionId {id} in owned actions.");
        Assert.False(ContainsId(ownedActions, 2370u), "Unexpected EX5 ActionId 2370 in owned actions.");
    }

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        ulong targetObjectId = Ally1Id,
        float hitboxRadius = 4.2f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 1_500_000u,
        MaxHp: 1_500_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: targetObjectId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot[] entities,
        StatusSnapshot[] statuses,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 50, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 10_000u, 10_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y) }
            },
            Statuses = statuses,
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void ArenaBoundsAndOwnership_MatchHardBlock2274To2283Only()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(-5f, 0f), new Vector2(5f, 0f),
                new EntitySnapshot[] { MakeNpc(BossEntityId, OidRamuhHard, Vector2.Zero) },
                Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(21.5f, sink.ArenaBounds.Param1);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(20f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(23f, 0f)));

            for (var id = AidShockStrike; id <= AidStaticCharge; id++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, id), $"Expected ActionId {id} in owned actions.");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconChaoticStrike));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconThunderstorm));
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);
            AssertNoExtremeIds(sink.EngineOwnedActionIds);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoeDurations_ShockStrikeCleave_AndJudgmentBoltHint()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidRamuhHard, Vector2.Zero, targetObjectId: Ally1Id),
                MakeNpc(ArbiterEntityId, OidArbiter, new Vector2(-12f, 0f), targetObjectId: Ally1Id, hitboxRadius: 2.0f)
            };
            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, ArbiterEntityId, AidThunderstrike, 20_000L, 1, 1UL, TargetObjectId: ArbiterEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidThunderspark, 20_000L, 2, 2UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidThunderstormGround, 20_000L, 3, 3UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(10f, 0f, -6f) },
                new(CombatEventKind.CastStarted, BossEntityId, AidJudgmentBolt, 20_000L, 4, 4UL, TargetObjectId: BossEntityId)
            };

            var nowSec = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(-5f, 0f), new Vector2(5f, 0f),
                entities, Array.Empty<StatusSnapshot>(), events);

            var checkedCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                var dur = h.EndSec - nowSec;
                switch (aid)
                {
                    case AidThunderstrike:
                        Assert.Equal(HazardKind.Rect, h.Kind);
                        Assert.Equal(50f, h.Param1, 1);
                        Assert.Equal(2f, h.Param2, 1);
                        Assert.Equal(new Vector2(-12f, 0f), h.Origin);
                        Assert.Equal(3.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidThunderspark:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(7.2f, h.Param1, 1);
                        Assert.Equal(3.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidThunderstormGround:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(5f, h.Param1, 1);
                        Assert.Equal(4.0f, dur, 2);
                        Assert.Equal(new Vector2(10f, -6f), h.Origin);
                        checkedCount++;
                        break;
                    case AidShockStrike:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(5f, h.Param1, 1);
                        Assert.Equal(new Vector2(5f, 0f), h.Origin);
                        checkedCount++;
                        break;
                }
            }

            Assert.Equal(4, checkedCount);
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidJudgmentBolt));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ChaoticStrikeCleanseGoal_UsesTargetEntityIdWhenBossIsEventActor()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[] { MakeNpc(BossEntityId, OidRamuhHard, Vector2.Zero, targetObjectId: SelfPlayerId) };
            var statuses = new StatusSnapshot[]
            {
                new(Ally1Id, SidTerror, BossEntityId, 15_000L, 1)
            };
            // Actor is BossEntityId (NOT SelfPlayerId); targetEntityId is authoritative.
            var events = new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, BossEntityId, IconChaoticStrike, 30_000L, 1, 1UL, TargetObjectId: Ally1Id),
                new(CombatEventKind.Headmarker, BossEntityId, IconThunderstorm, 30_000L, 2, 2UL, TargetObjectId: SelfPlayerId)
            };

            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(-6f, 0f), new Vector2(9f, -4f), entities, statuses, events);

            Assert.True(sink.HasGoal);
            Assert.Equal(new Vector2(9f, -4f), sink.Goal.TargetPosition);

            module.ResetRun();
            Step(module, tracker, sink, 31_000L, ref frameIdx, new Vector2(-6f, 0f), new Vector2(9f, -4f),
                Array.Empty<EntitySnapshot>(), Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());
            Assert.False(sink.HasGoal);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
