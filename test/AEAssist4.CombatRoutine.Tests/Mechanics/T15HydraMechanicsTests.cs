using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>t15hydra</c> (A Relic Reborn: the Hydra, Territory 369, CFC 75):
/// verifies Circle(-257.04, 17.44, 30) arena bounds, strict Hydra-only ownership (excluding neighboring
/// dungeon/Chimera IDs 1282/1285), explicit Lumina SimpleAoe durations (Fear Itself 6.0s, Radiant Breath/Fire/Ice 3.0s,
/// White Breath 2.5s, Balanced Strike 2.0s + knockback), scoped cleaves (1277 -> 0x6A2, 1278 -> 0x6A1),
/// Bravery interrupt ownership, and ResetRun cleanup.
/// </summary>
public sealed class T15HydraMechanicsTests
{
    private const uint TerritoryId = 369u;
    private const uint OidHydra = 0x6A1u;
    private const uint OidWyvern = 0x6A2u;

    private const uint AidWhiteBreath = 683u;
    private const uint AidHeadRegrow = 684u;
    private const uint AidFireball = 685u;
    private const uint AidFireballAlt = 686u;
    private const uint AidIceball = 687u;
    private const uint AidIceballAlt = 688u;
    private const uint AidRadiantBreath = 689u;
    private const uint AidSearingLine = 1277u;
    private const uint AidTriumvirate = 1278u;
    private const uint AidBalancedStrike = 1279u;
    private const uint AidFearItself = 1280u;
    private const uint AidBravery = 1281u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong HydraEntityId = 0x4000_0100UL;
    private const ulong WyvernEntityId = 0x4000_0101UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t15hydra_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t15hydra", "scripts", "T15hydraEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"t15hydra script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        ulong targetObjectId = Ally1Id,
        float hitboxRadius = 4.0f) => new(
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
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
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
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 50, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 10_000u, 10_000u, 10_000u, 10_000u, false, false, null, null, false, true, HydraEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 50, 10_000u, 10_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void ArenaBoundsAndOwnership_MatchHydraOnly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(-250f, 17f), new Vector2(-262f, 17f),
                new EntitySnapshot[] { MakeNpc(HydraEntityId, OidHydra, new Vector2(-257.04f, 17.44f)) },
                Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(-257.04f, 17.44f), sink.ArenaBounds.Center);
            Assert.Equal(30f, sink.ArenaBounds.Param1);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-235f, 17.44f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-220f, 17.44f)));

            foreach (var id in new[] { AidWhiteBreath, AidHeadRegrow, AidFireball, AidFireballAlt, AidIceball, AidIceballAlt, AidRadiantBreath, AidSearingLine, AidTriumvirate, AidBalancedStrike, AidFearItself, AidBravery })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, id), $"Expected ActionId {id} in owned actions.");

            // Neighboring Chimera / dungeon actions strictly excluded.
            foreach (var id in new[] { 682u, 1102u, 1104u, 1105u, 1282u, 1285u })
                Assert.False(ContainsId(sink.EngineOwnedActionIds, id), $"Unexpected neighbor ActionId {id} in owned actions.");

            Assert.Equal(0, sink.EngineOwnedHeadmarkerIds.Length);
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoeDurations_ScopedCleaves_Knockback_AndResetRun()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var hydraPos = new Vector2(-257.04f, 17.44f);
            var wyvernPos = new Vector2(-248f, 10f);
            var entities = new EntitySnapshot[]
            {
                MakeNpc(HydraEntityId, OidHydra, hydraPos, targetObjectId: Ally1Id),
                MakeNpc(WyvernEntityId, OidWyvern, wyvernPos, targetObjectId: Ally1Id, hitboxRadius: 2.0f)
            };
            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, HydraEntityId, AidFearItself, 20_000L, 1, 1UL, TargetObjectId: HydraEntityId),
                new(CombatEventKind.CastStarted, HydraEntityId, AidRadiantBreath, 20_000L, 2, 2UL, TargetObjectId: HydraEntityId),
                new(CombatEventKind.CastStarted, HydraEntityId, AidFireball, 20_000L, 3, 3UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(-262f, 0f, 12f) },
                new(CombatEventKind.CastStarted, HydraEntityId, AidIceball, 20_000L, 4, 4UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(-252f, 0f, 22f) },
                new(CombatEventKind.CastStarted, HydraEntityId, AidWhiteBreath, 20_000L, 5, 5UL, TargetObjectId: HydraEntityId),
                new(CombatEventKind.CastStarted, HydraEntityId, AidBalancedStrike, 20_000L, 6, 6UL, TargetObjectId: HydraEntityId)
            };

            var nowSec = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(-260f, 17f), new Vector2(-250f, 17f), entities, events);

            var checkedCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                var dur = h.EndSec - nowSec;
                switch (aid)
                {
                    case AidFearItself:
                        Assert.Equal(HazardKind.Donut, h.Kind);
                        Assert.Equal(58f, h.Param1, 1);
                        Assert.Equal(6f, h.Param2, 1);
                        Assert.Equal(6.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidRadiantBreath:
                        Assert.Equal(HazardKind.Donut, h.Kind);
                        Assert.Equal(20f, h.Param1, 1);
                        Assert.Equal(6f, h.Param2, 1);
                        Assert.Equal(3.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidFireball:
                    case AidIceball:
                        Assert.Equal(HazardKind.Circle, h.Kind);
                        Assert.Equal(6f, h.Param1, 1);
                        Assert.Equal(3.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidWhiteBreath:
                        Assert.Equal(HazardKind.Cone, h.Kind);
                        Assert.Equal(14f, h.Param1, 1);
                        Assert.Equal(2.5f, dur, 2);
                        checkedCount++;
                        break;
                    case AidBalancedStrike:
                        Assert.Equal(HazardKind.Cone, h.Kind);
                        Assert.Equal(10f, h.Param1, 1);
                        Assert.Equal(2.0f, dur, 2);
                        checkedCount++;
                        break;
                    case AidTriumvirate:
                        Assert.Equal(HazardKind.Cone, h.Kind);
                        Assert.Equal(13f, h.Param1, 1);
                        checkedCount++;
                        break;
                    case AidSearingLine:
                        Assert.Equal(HazardKind.Rect, h.Kind);
                        Assert.Equal(17.88f, h.Param1, 2);
                        Assert.Equal(5.5f, h.Param2, 1);
                        checkedCount++;
                        break;
                }
            }

            Assert.Equal(8, checkedCount);
            Assert.True(sink.Knockbacks.Length >= 1);

            module.ResetRun();
            Step(module, tracker, sink, 27_000L, ref frameIdx, new Vector2(-260f, 17f), new Vector2(-250f, 17f),
                Array.Empty<EntitySnapshot>(), Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
