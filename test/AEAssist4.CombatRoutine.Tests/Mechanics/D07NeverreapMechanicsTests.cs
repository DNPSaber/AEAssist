using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>d07neverreap</c> (Neverreap, Territory 420, CFC 33):
/// verifies all 3 boss arenas (zero Unbounded), SourceActor origins and Lumina durations
/// (3885=3.0s, 4985=1.0s, 4111=2.0s), enemyOids scoping on Filoplumes (3883) and Fin Rays (4117),
/// FFLogs-verified headmarkers (23->4108/4109 with 24y totem exclusion, 1->4118), add priorities,
/// Windwall (679) forbidden targeting, and clean ResetRun teardown.
/// </summary>
public sealed class D07NeverreapMechanicsTests
{
    private const uint TerritoryId = 420u;

    private const uint OidNunyenunc = 0xF6Bu;
    private const uint OidNunyenuncsShadow = 0xF80u;
    private const uint OidNunyenuncsFeather = 0xF81u;
    private const uint OidCanuVanu = 0xF82u;
    private const uint OidCanuVanusTotem = 0xEC8u;
    private const uint OidTotem1 = 0x1E997Du;
    private const uint OidWaukkeon = 0xF83u;
    private const uint OidDivineMist = 0xF85u;
    private const uint OidDivineGale = 0x10DBu;

    private const uint AidFiloplumes = 3883u;
    private const uint AidFeatherSquall = 3885u;
    private const uint AidSacredTotemVisual = 4108u;
    private const uint AidSacredTotem = 4109u;
    private const uint AidVanuStripe = 4111u;
    private const uint AidWriggle = 4985u;
    private const uint AidTurbine = 4116u;
    private const uint AidFinRays = 4117u;
    private const uint AidSeventyFourDegrees = 4118u;
    private const uint SidWindwall = 679u;
    private const uint IconSacredTotem = 23u;
    private const uint IconSeventyFourDegrees = 1u;

    private static readonly Vector2 Boss1Center = new(53f, 222f);
    private static readonly Vector2 Boss2Center = new(170f, -9f);
    private static readonly Vector2 Boss3Center = new(171f, -342f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong Add1EntityId = 0x4000_0101UL;
    private const ulong Add2EntityId = 0x4000_0102UL;
    private const ulong TotemObjId = 0x4000_0201UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d07nevr_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d07neverreap", "scripts", "D07neverreapEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"d07neverreap script compile failed: {loaded.ErrorSummary}");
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
        float hitboxRadius = 2.8f,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = true,
        bool isHostile = true,
        EntityObjectKind objectKind = EntityObjectKind.BattleNpc,
        uint? castActionId = null,
        long? castRemainingMs = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: castActionId.HasValue,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: 50_000u,
        MaxHp: 50_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: Ally1Id)
    {
        ObjectKind = objectKind
    };

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        StatusSnapshot[] statuses,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 60, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 35_000u, 35_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 60, 35_000u, 35_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 60, 35_000u, 35_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X + 2f, 0f, playerXZ.Y) }
            },
            Statuses = statuses,
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var active = script.SyncActiveBoss(in frame);
        Assert.NotNull(active);
        var world = tracker.ProcessFrame(in frame, activeModule: active);
        sink.BeginFrame(world.NowSec);
        active.Update(in world);
        active.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void Boss1_Nunyenunc_3sFeatherSquall_ScopedCleave_AndAddPriorities()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var sqPos = Boss1Center + new Vector2(4f, 4f);

            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, Boss1Center + new Vector2(-3f, 0f),
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidNunyenunc, Boss1Center),
                    MakeNpc(Add1EntityId, OidNunyenuncsFeather, Boss1Center + new Vector2(6f, 0f), hitboxRadius: 0.5f),
                    MakeNpc(Add2EntityId, OidNunyenuncsShadow, Boss1Center + new Vector2(-6f, 0f))
                },
                Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidFeatherSquall, 10_000L, 1, 1UL, TargetObjectId: 0UL)
                    { EffectPositionYalms = new Vector3(sqPos.X, 0f, sqPos.Y) }
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss1Center));

            var seenSquall = false;
            var seenCleave = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidFeatherSquall)
                {
                    Assert.Equal(3.0f, sink.Hazards[i].EndSec - t0, 2);
                    seenSquall = true;
                }
                else if (aid == AidFiloplumes)
                {
                    Assert.Equal(BossEntityId, sink.Hazards[i].OwnerEntityId);
                    seenCleave = true;
                }
            }
            Assert.True(seenSquall);
            Assert.True(seenCleave);

            var prio = sink.PriorityTargets.ToArray();
            Assert.Contains(prio, p => p.DataId == OidNunyenuncsFeather && p.Priority == 20);
            Assert.Contains(prio, p => p.DataId == OidNunyenuncsShadow && p.Priority == 15);

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2_CanuVanu_ShortDurations_SourceActor_AndSacredTotem23()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var decoyLoc = new Vector3(400f, 0f, 400f);

            var t0 = Step(script, tracker, sink, 20_000L, ref frameIdx, Boss2Center,
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidCanuVanu, Boss2Center, hitboxRadius: 1.6f),
                    MakeNpc(Add1EntityId, OidCanuVanusTotem, Boss2Center + new Vector2(5f, 0f), hitboxRadius: 1f),
                    MakeNpc(TotemObjId, OidTotem1, Boss2Center + new Vector2(-8f, 0f), hitboxRadius: 0.5f, category: CombatEntityCategory.Friendly, isTargetable: false, isHostile: false, objectKind: EntityObjectKind.EventObj)
                },
                Array.Empty<StatusSnapshot>(),
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, Add1EntityId, AidWriggle, 20_000L, 1, 1UL, TargetObjectId: 0UL) { EffectPositionYalms = new Vector3(Boss2Center.X + 5f, 0f, Boss2Center.Y) },
                    new(CombatEventKind.CastStarted, BossEntityId, AidVanuStripe, 20_000L, 2, 2UL, TargetObjectId: BossEntityId) { EffectPositionYalms = decoyLoc },
                    new(CombatEventKind.Headmarker, SelfPlayerId, IconSacredTotem, 20_000L, 3, 3UL, TargetObjectId: SelfPlayerId)
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconSacredTotem));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSacredTotemVisual));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSacredTotem));

            var seenWriggle = false;
            var seenStripe = false;
            var seenTotemZone = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidWriggle)
                {
                    Assert.Equal(1.0f, h.EndSec - t0, 2);
                    seenWriggle = true;
                }
                else if (aid == AidVanuStripe)
                {
                    Assert.Equal(Boss2Center.X, h.Origin.X, 2);
                    Assert.Equal(2.0f, h.EndSec - t0, 2);
                    seenStripe = true;
                }
                else if (aid == AidSacredTotem)
                {
                    Assert.Equal(24f, h.Param1, 2);
                    seenTotemZone = true;
                }
            }
            Assert.True(seenWriggle);
            Assert.True(seenStripe);
            Assert.True(seenTotemZone);

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_Waukkeon_ScopedCleave_WindwallForbidden_Priorities_AndIcon1()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(script, tracker, sink, 30_000L, ref frameIdx, Boss3Center + new Vector2(-4f, 0f),
                new EntitySnapshot[]
                {
                    MakeNpc(BossEntityId, OidWaukkeon, Boss3Center, hitboxRadius: 4.375f),
                    MakeNpc(Add1EntityId, OidDivineMist, Boss3Center + new Vector2(6f, 0f), hitboxRadius: 0.8f),
                    MakeNpc(Add2EntityId, OidDivineGale, Boss3Center + new Vector2(-6f, 6f), hitboxRadius: 0.8f)
                },
                new StatusSnapshot[]
                {
                    new(BossEntityId, SidWindwall, BossEntityId, 15_000L, null)
                },
                new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossEntityId, AidTurbine, 30_000L, 1, 1UL, TargetObjectId: BossEntityId)
                });

            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconSeventyFourDegrees));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSeventyFourDegrees));
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidTurbine));

            var prio = sink.PriorityTargets.ToArray();
            Assert.Contains(prio, p => p.DataId == OidDivineMist && p.Priority == 20);
            Assert.Contains(prio, p => p.DataId == OidDivineGale && p.Priority == 15);
            Assert.Contains(sink.ForbiddenTargets.ToArray(), f => f.EntityId == BossEntityId);

            var cleaveCount = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidFinRays)
                {
                    Assert.Equal(BossEntityId, sink.Hazards[i].OwnerEntityId);
                    cleaveCount++;
                }
            }
            Assert.Equal(1, cleaveCount);

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
