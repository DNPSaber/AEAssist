using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>d_f1r1_1039</c> (The Thousand Maws of Toto-Rak, Territory 1039, CFC 1):
/// verifies all 3 boss encounters (Coeurl O' Nine Tails x2 sharing 0x10E via SetArenaModifier and Graffias 0x103),
/// 6.1 reworked arenas matching flow.json, Warden's Whip / Tail / Comesmite priority rules,
/// manual ownership of Mitigation and instant Graffias action IDs, SourceActor origins and explicit durations
/// for PodBurst (730) and Silkscreen (701), PollenZone (2000404) voidzone, and ResetRun cleanup.
/// </summary>
public sealed class DF1r11039MechanicsTests
{
    private const uint TerritoryId = 1039u;

    private const uint OidCoeurl = 0x10Eu;
    private const uint OidWardensWhip = 0x10Fu;
    private const uint OidWardensWhipAlt = 0x54Bu;

    private const uint OidGraffias = 0x103u;
    private const uint OidComesmite = 0x104u;
    private const uint OidGraffiasTail = 0x10Au;
    private const uint OidFleshyPod = 0x23Cu;
    private const uint OidPollenZone = 2000404u;

    private const uint AidRealmShaker = 697u;
    private const uint AidStickyWeb = 698u;
    private const uint AidSilkscreen = 701u;
    private const uint AidDeadlyThrust = 702u;
    private const uint AidTailMolt = 704u;
    private const uint AidPodBurst = 730u;

    private static readonly Vector2 Boss1Center = new(-112.565f, 111.973f);
    private static readonly Vector2 Boss2Center = new(-79.708f, -47.811f);
    private static readonly Vector2 Boss3Center = new(222.593f, -143.524f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong CoeurlEntityId = 0x4000_0100UL;
    private const ulong Whip1EntityId = 0x4000_0101UL;
    private const ulong Whip2EntityId = 0x4000_0102UL;
    private const ulong GraffiasEntityId = 0x4000_0200UL;
    private const ulong PodEntityId = 0x4000_0201UL;
    private const ulong TailEntityId = 0x4000_0202UL;
    private const ulong ComesmiteEntityId = 0x4000_0203UL;
    private const ulong PollenEntityId = 0x4000_0204UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d1039_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d_f1r1_1039", "scripts", "DF1r11039EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"d_f1r1_1039 script compile failed: {loaded.ErrorSummary}");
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
        float hitboxRadius = 2.5f,
        float facingRad = 0f,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = true,
        bool isHostile = true,
        bool isDead = false,
        EntityObjectKind objectKind = EntityObjectKind.BattleNpc,
        uint? castActionId = null,
        long? castRemainingMs = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: castActionId.HasValue,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: isDead,
        InCombat: true,
        CurrentHp: isDead ? 0u : 50_000u,
        MaxHp: 50_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: Ally1Id)
    {
        ObjectKind = objectKind
    };

    private static CombatFrame BuildFrame(
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events) => new()
    {
        Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
        Player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 24, new Vector3(playerXZ.X, 0f, playerXZ.Y),
            0f, 1_800u, 1_800u, 10_000u, 10_000u, false, false, null, null, false, true, 0UL)
        { Role = JobRole.Tank },
        Entities = entities,
        Party = new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Paladin, 24, 1_800u, 1_800u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
            new(1, Ally1Id, JobId.Warrior, 24, 1_800u, 1_800u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X + 2f, 0f, playerXZ.Y) }
        },
        Statuses = Array.Empty<StatusSnapshot>(),
        Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
    };

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = BuildFrame(nowMs, ref frameIdx, playerXZ, entities, events);
        var active = script.SyncActiveBoss(in frame);
        Assert.NotNull(active);
        var world = tracker.ProcessFrame(in frame, activeModule: active);
        sink.BeginFrame(world.NowSec);
        active.Update(in world);
        active.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void CoeurlEncounters_SwitchBetweenBoss1AndBoss2Arenas_AndPrioritizeWardensWhip()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(2, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Boss 1: Coeurl O' Nine Tails (0x10E) at (-112.565, 111.973), r=13.3.
            Step(script, tracker, sink, 10_000L, ref frameIdx, Boss1Center,
                new EntitySnapshot[] { MakeNpc(CoeurlEntityId, OidCoeurl, Boss1Center, hitboxRadius: 2.2f) },
                Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Boss1Center, sink.ArenaBounds.Center);
            Assert.Equal(13.3f, sink.ArenaBounds.Param1, 2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss1Center + new Vector2(12f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(Boss1Center + new Vector2(14f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(Boss2Center));
            Assert.Equal(0, sink.EngineOwnedActionIds.Length);

            // Boss 2: Same 0x10E DataId at (-79.708, -47.811), r=11.2, with Warden's Whip adds.
            Step(script, tracker, sink, 15_000L, ref frameIdx, Boss2Center,
                new EntitySnapshot[]
                {
                    MakeNpc(CoeurlEntityId, OidCoeurl, Boss2Center, hitboxRadius: 2.2f),
                    MakeNpc(Whip1EntityId, OidWardensWhip, Boss2Center + new Vector2(3f, 0f), hitboxRadius: 1.1f),
                    MakeNpc(Whip2EntityId, OidWardensWhipAlt, Boss2Center + new Vector2(-3f, 0f), hitboxRadius: 1.1f)
                },
                Array.Empty<CombatEvent>());

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Boss2Center, sink.ArenaBounds.Center);
            Assert.Equal(11.2f, sink.ArenaBounds.Param1, 2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss2Center + new Vector2(10f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(Boss2Center + new Vector2(12f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(Boss1Center));

            var priorities = sink.PriorityTargets.ToArray();
            Assert.Equal(2, priorities.Length);
            Assert.Contains(priorities, p => p.DataId == OidWardensWhip && p.Priority == 10);
            Assert.Contains(priorities, p => p.DataId == OidWardensWhipAlt && p.Priority == 10);

            // ResetRun clears the Boss 2 arena modifier cleanly back to Boss 1 default.
            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
            Step(script, tracker, sink, 20_000L, ref frameIdx, Boss1Center,
                new EntitySnapshot[] { MakeNpc(CoeurlEntityId, OidCoeurl, Boss1Center, hitboxRadius: 2.2f) },
                Array.Empty<CombatEvent>());
            Assert.Equal(Boss1Center, sink.ArenaBounds.Center);
            Assert.Equal(13.3f, sink.ArenaBounds.Param1, 2);
            Assert.Equal(0, sink.PriorityTargets.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Graffias_ArenaOwnershipSourceActorAoes_HintsVoidzoneAndAddPriority()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var podPos = Boss3Center + new Vector2(6f, 2f);
            var bossPos = Boss3Center + new Vector2(-4f, -2f);
            var decoyCastLoc = new Vector3(Boss3Center.X - 15f, 0f, Boss3Center.Y + 15f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(GraffiasEntityId, OidGraffias, bossPos, hitboxRadius: 2.8f, facingRad: 0f, castActionId: AidSilkscreen, castRemainingMs: 2500L),
                MakeNpc(PodEntityId, OidFleshyPod, podPos, hitboxRadius: 1.0f, castActionId: AidPodBurst, castRemainingMs: 3000L),
                MakeNpc(PollenEntityId, OidPollenZone, Boss3Center + new Vector2(0f, 8f), hitboxRadius: 1f, category: CombatEntityCategory.Friendly, isTargetable: false, isHostile: false, objectKind: EntityObjectKind.EventObj),
                MakeNpc(TailEntityId, OidGraffiasTail, Boss3Center + new Vector2(-2f, 4f), hitboxRadius: 1.5f),
                MakeNpc(ComesmiteEntityId, OidComesmite, Boss3Center + new Vector2(3f, -4f), hitboxRadius: 1.6f)
            };

            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, PodEntityId, AidPodBurst, 10_000L, 2, 2UL, TargetObjectId: PodEntityId)
                { EffectPositionYalms = decoyCastLoc },
                new(CombatEventKind.CastStarted, GraffiasEntityId, AidSilkscreen, 10_000L, 3, 3UL, TargetObjectId: GraffiasEntityId)
                { EffectPositionYalms = decoyCastLoc },
                new(CombatEventKind.CastStarted, GraffiasEntityId, AidDeadlyThrust, 10_000L, 4, 4UL, TargetObjectId: Ally1Id),
                new(CombatEventKind.CastStarted, GraffiasEntityId, AidStickyWeb, 10_000L, 5, 5UL, TargetObjectId: Ally1Id)
            };

            var nowSec = Step(script, tracker, sink, 10_000L, ref frameIdx, Boss3Center, entities, events);

            // Arena matches 6.1 flow.json (not old pre-6.1 (215,-145) r=20).
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Boss3Center, sink.ArenaBounds.Center);
            Assert.Equal(15.6f, sink.ArenaBounds.Param1, 2);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss3Center + new Vector2(14f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(200f, -145f)));

            // Full ownership bucket including manually registered Mitigation and instant actions.
            foreach (var aid in new[] { AidPodBurst, AidSilkscreen, AidDeadlyThrust, AidStickyWeb, AidRealmShaker, AidTailMolt })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Expected ActionId {aid} in owned actions.");

            // Verify PodBurst (730), Silkscreen (701), and PollenZone (2000404).
            var seenPod = false;
            var seenSilk = false;
            var seenPollen = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidPodBurst)
                {
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(7.05f, h.Param1, 2);
                    Assert.Equal(podPos.X, h.Origin.X, 2);
                    Assert.Equal(podPos.Y, h.Origin.Y, 2);
                    Assert.Equal(3.0f, h.EndSec - nowSec, 2);
                    Assert.True(h.StartSec >= h.EndSec - 0.5f);
                    seenPod = true;
                }
                else if (aid == AidSilkscreen)
                {
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.Equal(18f, h.Param1, 2);
                    Assert.Equal(2f, h.Param2, 2);
                    Assert.Equal(bossPos.X, h.Origin.X, 2);
                    Assert.Equal(bossPos.Y, h.Origin.Y, 2);
                    Assert.Equal(2.5f, h.EndSec - nowSec, 2);
                    Assert.True(h.StartSec >= h.EndSec - 0.5f);
                    seenSilk = true;
                }
                else if (h.Kind == HazardKind.Circle && MathF.Abs(h.Param1 - 10f) < 0.05f)
                {
                    Assert.Equal(nowSec, h.StartSec, 3);
                    seenPollen = true;
                }
            }

            Assert.True(seenPod, "Expected PodBurst (730) hazard.");
            Assert.True(seenSilk, "Expected Silkscreen (701) hazard.");
            Assert.True(seenPollen, "Expected PollenZone (2000404) persistent voidzone.");

            // Mitigation hint emitted for DeadlyThrust (702) and StickyWeb (698).
            Assert.True(sink.NextMitigationInSec is > 0f);

            // While tail is alive, both Tail (0x10A) and Comesmite (0x104) have priority 20.
            var prioWithTail = sink.PriorityTargets.ToArray();
            Assert.Contains(prioWithTail, p => p.DataId == OidGraffiasTail && p.Priority == 20);
            Assert.Contains(prioWithTail, p => p.DataId == OidComesmite && p.Priority == 20);

            // Finish casts, destroy PollenZone, kill tail -> hazards clear and Comesmite drops to priority 10.
            var cleanupEntities = new EntitySnapshot[]
            {
                MakeNpc(GraffiasEntityId, OidGraffias, bossPos, hitboxRadius: 2.8f),
                MakeNpc(ComesmiteEntityId, OidComesmite, Boss3Center + new Vector2(3f, -4f), hitboxRadius: 1.6f)
            };
            var cleanupEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, PodEntityId, AidPodBurst, 13_100L, 6, 6UL),
                new(CombatEventKind.CastFinished, GraffiasEntityId, AidSilkscreen, 13_100L, 7, 7UL),
                new(CombatEventKind.CastFinished, GraffiasEntityId, AidDeadlyThrust, 13_100L, 8, 8UL),
                new(CombatEventKind.CastFinished, GraffiasEntityId, AidStickyWeb, 13_100L, 9, 9UL)
            };

            Step(script, tracker, sink, 13_100L, ref frameIdx, Boss3Center, cleanupEntities, cleanupEvents);
            Assert.Equal(0, sink.Hazards.Length);
            var prioNoTail = sink.PriorityTargets.ToArray();
            Assert.Single(prioNoTail);
            Assert.Equal(OidComesmite, prioNoTail[0].DataId);
            Assert.Equal(10, prioNoTail[0].Priority);

            // ResetRun wipes stage state cleanly.
            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
