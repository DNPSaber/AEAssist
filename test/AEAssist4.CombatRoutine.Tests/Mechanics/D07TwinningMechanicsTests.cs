using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for <c>d07twinning</c> (The Twinning, Territory 840, CFC 655):
/// verifies all 3 boss arenas (zero Unbounded), SourceActor origins and explicit durations,
/// FFLogs-verified headmarker ownership (50-53, 90, 93, 160, 169), ForlornImpact baits with
/// self-exclusion and IronCage cones, PounceErrant spreads, TemporalParadox/MagitekRay laser
/// emitters (0x1EAC39), and clean ResetRun teardown.
/// </summary>
public sealed class D07TwinningMechanicsTests
{
    private const uint TerritoryId = 840u;

    private const uint OidAlphaZaghnal = 0x27D1u;
    private const uint OidIronCage = 0x27D3u;
    private const uint OidChargeVoidzone = 2001141u;
    private const uint OidMithridates = 0x2803u;
    private const uint OidTheTycoon = 0x2805u;
    private const uint OidLasers = 0x1EAC39u;

    private const uint AidPounceErrant1 = 15711u;
    private const uint AidForlornImpact1 = 15713u;
    private const uint AidForlornImpact2 = 15718u;
    private const uint AidForlornImpact3 = 15719u;
    private const uint AidForlornImpact4 = 15720u;
    private const uint AidPounceErrant2 = 15721u;
    private const uint AidPounceErrant3 = 15722u;
    private const uint AidPounceErrant4 = 16842u;
    private const uint AidChargeEradicated = 15715u;
    private const uint AidBeastlyRoar = 15716u;
    private const uint AidAugurium = 15717u;

    private const uint AidLaserblade = 15852u;
    private const uint AidThunderBeam = 15853u;
    private const uint AidAllaganThunder = 15855u;

    private const uint AidMagitekRay = 15859u;
    private const uint AidTemporalParadoxVisual = 15862u;
    private const uint AidTemporalParadox = 15863u;
    private const uint AidHighGravity = 15866u;
    private const uint AidRailCannon = 15867u;
    private const uint AidHighTensionDischarger = 15868u;
    private const uint AidShatteredCrystal = 17306u;

    private const uint IconForlornTarget1 = 50u;
    private const uint IconForlornTarget2 = 51u;
    private const uint IconForlornTarget3 = 52u;
    private const uint IconForlornTarget4 = 53u;
    private const uint IconPounceErrant = 90u;
    private const uint IconChargeEradicated = 93u;
    private const uint IconAllaganThunder = 160u;
    private const uint IconShatteredCrystal = 169u;

    private static readonly Vector2 Boss1Center = new(200f, 285f);
    private static readonly Vector2 Boss2Center = new(200f, 68f);
    private static readonly Vector2 Boss3Center = new(0f, -329f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong CageEntityId = 0x4000_0101UL;
    private const ulong VoidzoneEntityId = 0x4000_0102UL;
    private const ulong LaserEntityId = 0x4000_0201UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_d07twin_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d07twinning", "scripts", "D07twinningEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"d07twinning script compile failed: {loaded.ErrorSummary}");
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
        float hitboxRadius = 4f,
        float facingRad = 0f,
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
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: castActionId.HasValue,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: 100_000u,
        MaxHp: 100_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: Ally1Id)
    {
        ObjectKind = objectKind
    };

    private static EntitySnapshot MakeAllyEntity(Vector2 posXZ) => new(
        ObjectId: Ally1Id,
        DataId: 0u,
        Category: CombatEntityCategory.PartyMember,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 0.5f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: false,
        IsDead: false,
        InCombat: true,
        CurrentHp: 80_000u,
        MaxHp: 80_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        CurrentTargetObjectId: 0UL)
    {
        ObjectKind = EntityObjectKind.Player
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
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 80, new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f, 90_000u, 90_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 80, 90_000u, 90_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y) },
                new(1, Ally1Id, JobId.Warrior, 80, 90_000u, 90_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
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
    public void Boss1_AlphaZaghnal_ArenaBaitsSpreadsStackAndVoidzone()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, script.BossStageCount);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = Boss1Center + new Vector2(8f, 0f);
            var cagePos = Boss1Center + new Vector2(-10f, 10f);
            var decoyLoc = new Vector3(Boss1Center.X + 18f, 0f, Boss1Center.Y - 18f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidAlphaZaghnal, Boss1Center, hitboxRadius: 6f, castActionId: AidAugurium, castRemainingMs: 4000L),
                MakeNpc(CageEntityId, OidIronCage, cagePos, hitboxRadius: 0.5f, isTargetable: false),
                MakeNpc(VoidzoneEntityId, OidChargeVoidzone, Boss1Center + new Vector2(0f, -10f), hitboxRadius: 0.5f, category: CombatEntityCategory.Friendly, isTargetable: false, isHostile: false, objectKind: EntityObjectKind.EventObj),
                MakeAllyEntity(allyPos)
            };

            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidAugurium, 10_000L, 1, 1UL, TargetObjectId: BossEntityId)
                { EffectPositionYalms = decoyLoc },
                new(CombatEventKind.CastStarted, BossEntityId, AidBeastlyRoar, 10_000L, 2, 2UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.Headmarker, Ally1Id, IconForlornTarget1, 10_000L, 3, 3UL, TargetObjectId: Ally1Id),
                new(CombatEventKind.Headmarker, SelfPlayerId, IconForlornTarget2, 10_000L, 4, 4UL, TargetObjectId: SelfPlayerId),
                new(CombatEventKind.Headmarker, Ally1Id, IconPounceErrant, 10_000L, 5, 5UL, TargetObjectId: Ally1Id)
            };

            var nowSec = Step(script, tracker, sink, 10_000L, ref frameIdx, Boss1Center + new Vector2(0f, 5f), allyPos, entities, events);

            // Arena bounds match Boss 1 square.
            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss1Center + new Vector2(18f, 18f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(Boss1Center + new Vector2(21f, 0f)));

            // Ownership buckets include all FFLogs-verified IDs.
            foreach (var aid in new[] { AidAugurium, AidBeastlyRoar, AidChargeEradicated, AidForlornImpact1, AidForlornImpact2, AidForlornImpact3, AidForlornImpact4, AidPounceErrant1, AidPounceErrant2, AidPounceErrant3, AidPounceErrant4 })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing owned ActionId {aid}");
            foreach (var hm in new[] { IconForlornTarget1, IconForlornTarget2, IconForlornTarget3, IconForlornTarget4, IconPounceErrant, IconChargeEradicated })
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, hm), $"Missing owned HeadmarkerId {hm}");

            var seenAugurium = false;
            var seenAllyBaitRect = false;
            var seenCageProtectCone = false;
            var seenAllySpread = false;
            var seenVoidzone = false;

            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidAugurium)
                {
                    Assert.Equal(HazardKind.Cone, h.Kind);
                    Assert.Equal(Boss1Center.X, h.Origin.X, 2);
                    Assert.Equal(Boss1Center.Y, h.Origin.Y, 2);
                    Assert.Equal(4.0f, h.EndSec - nowSec, 2);
                    seenAugurium = true;
                }
                else if (aid == AidForlornImpact1 && h.Kind == HazardKind.Rect)
                {
                    Assert.Equal(50f, h.Param1, 2);
                    Assert.Equal(3f, h.Param2, 2);
                    Assert.Equal(7.2f, h.EndSec - nowSec, 2);
                    seenAllyBaitRect = true;
                }
                else if (aid == AidForlornImpact2 && h.Kind == HazardKind.Cone)
                {
                    Assert.Equal(CageEntityId, h.OwnerEntityId);
                    seenCageProtectCone = true;
                }
                else if (aid == AidPounceErrant1 && h.Kind == HazardKind.Circle && MathF.Abs(h.Param1 - 10f) < 0.05f)
                {
                    Assert.Equal(4.8f, h.EndSec - nowSec, 2);
                    seenAllySpread = true;
                }
                else if (h.Kind == HazardKind.Circle && MathF.Abs(h.Param1 - 8f) < 0.05f)
                {
                    Assert.Equal(nowSec, h.StartSec, 3);
                    seenVoidzone = true;
                }
            }

            Assert.True(seenAugurium, "Expected Augurium cone at SourceActor.");
            Assert.True(seenAllyBaitRect, "Expected ForlornImpact rect for ally target.");
            Assert.True(seenCageProtectCone, "Expected IronCage protection cone for self ForlornImpact.");
            Assert.True(seenAllySpread, "Expected PounceErrant spread circle.");
            Assert.True(seenVoidzone, "Expected ChargeEradicated persistent voidzone.");
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidBeastlyRoar));

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2_Mithridates_BoundedArenaSourceActorRectAndHeadmarker160()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = Boss2Center + new Vector2(6f, 0f);
            var decoyLoc = new Vector3(Boss2Center.X - 15f, 0f, Boss2Center.Y - 15f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidMithridates, Boss2Center, hitboxRadius: 3.6f, castActionId: AidLaserblade, castRemainingMs: 5500L),
                MakeAllyEntity(allyPos)
            };
            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidLaserblade, 20_000L, 1, 1UL, TargetObjectId: BossEntityId)
                { EffectPositionYalms = decoyLoc },
                new(CombatEventKind.CastStarted, BossEntityId, AidThunderBeam, 20_000L, 2, 2UL, TargetObjectId: SelfPlayerId),
                new(CombatEventKind.CastStarted, BossEntityId, AidAllaganThunder, 20_000L, 3, 3UL, TargetObjectId: Ally1Id)
            };

            var nowSec = Step(script, tracker, sink, 20_000L, ref frameIdx, Boss2Center + new Vector2(-4f, 0f), allyPos, entities, events);

            // Unbounded removed; matches Circle((200,68), 19.5) with north/south door sill cutouts.
            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss2Center + new Vector2(18f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(Boss2Center + new Vector2(21f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(200f, 88f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(200f, 48f)));

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconAllaganThunder));
            Assert.True(sink.HasLiveTankBusterTarget(SelfPlayerId, nowSec));

            var seenLaserblade = false;
            var seenSpread = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidLaserblade)
                {
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.Equal(50f, h.Param1, 2);
                    Assert.Equal(4f, h.Param2, 2);
                    Assert.Equal(Boss2Center.X, h.Origin.X, 2);
                    Assert.Equal(Boss2Center.Y, h.Origin.Y, 2);
                    Assert.Equal(5.5f, h.EndSec - nowSec, 2);
                    seenLaserblade = true;
                }
                else if (aid == AidAllaganThunder)
                {
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(5.0f, h.EndSec - nowSec, 2);
                    seenSpread = true;
                }
            }

            Assert.True(seenLaserblade, "Expected Laserblade rect at SourceActor with 5.5s duration.");
            Assert.True(seenSpread, "Expected AllaganThunder spread with 5.0s duration.");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3_TheTycoon_BoundedArena6sGravityHeadmarker169AndLasers()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = Boss3Center + new Vector2(5f, 0f);
            var gravityPos = Boss3Center + new Vector2(-6f, 6f);
            var laserPos = Boss3Center + new Vector2(-12f, -4f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidTheTycoon, Boss3Center, hitboxRadius: 7.2f),
                MakeNpc(LaserEntityId, OidLasers, laserPos, hitboxRadius: 0.5f, facingRad: MathF.PI * 0.5f, category: CombatEntityCategory.Friendly, isTargetable: false, isHostile: false, objectKind: EntityObjectKind.EventObj),
                MakeAllyEntity(allyPos)
            };
            var events = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidHighGravity, 30_000L, 1, 1UL, TargetObjectId: 0UL)
                { EffectPositionYalms = new Vector3(gravityPos.X, 0f, gravityPos.Y) },
                new(CombatEventKind.CastStarted, BossEntityId, AidRailCannon, 30_000L, 2, 2UL, TargetObjectId: SelfPlayerId),
                new(CombatEventKind.CastStarted, BossEntityId, AidHighTensionDischarger, 30_000L, 3, 3UL, TargetObjectId: BossEntityId),
                new(CombatEventKind.CastStarted, BossEntityId, AidShatteredCrystal, 30_000L, 4, 4UL, TargetObjectId: Ally1Id)
            };

            var nowSec = Step(script, tracker, sink, 30_000L, ref frameIdx, Boss3Center + new Vector2(0f, 5f), allyPos, entities, events);

            // Unbounded removed; matches Circle((0,-329), 19.5) with south door sill cutout.
            Assert.NotEqual(ArenaBoundsKind.Unbounded, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(Boss3Center + new Vector2(18f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(Boss3Center + new Vector2(21f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, -309f)));

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconShatteredCrystal));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidTemporalParadoxVisual));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidTemporalParadox));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMagitekRay));
            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidHighTensionDischarger));
            Assert.True(sink.HasLiveTankBusterTarget(SelfPlayerId, nowSec));

            var seenGravity = false;
            var seenCrystal = false;
            var seenShortLaser = false;
            var seenLongLaser = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                ref readonly var h = ref sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidHighGravity)
                {
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(8f, h.Param1, 2);
                    Assert.Equal(6.0f, h.EndSec - nowSec, 2);
                    seenGravity = true;
                }
                else if (aid == AidShatteredCrystal)
                {
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(6.0f, h.EndSec - nowSec, 2);
                    seenCrystal = true;
                }
                else if (aid == AidTemporalParadoxVisual)
                {
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.Equal(10f, h.Param1, 2);
                    Assert.Equal(4f, h.Param2, 2);
                    Assert.Equal(nowSec, h.StartSec, 3);
                    Assert.Equal(6.5f, h.EndSec - nowSec, 2);
                    seenShortLaser = true;
                }
                else if (aid == AidMagitekRay)
                {
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.Equal(40f, h.Param1, 2);
                    Assert.Equal(4f, h.Param2, 2);
                    Assert.Equal(14.3f, h.EndSec - nowSec, 2);
                    Assert.True(h.StartSec >= h.EndSec - 0.5f);
                    seenLongLaser = true;
                }
            }

            Assert.True(seenGravity, "Expected HighGravity 8y circle with 6.0s duration.");
            Assert.True(seenCrystal, "Expected ShatteredCrystal spread with 6.0s duration.");
            Assert.True(seenShortLaser, "Expected short TemporalParadox laser rect (10x4, 6.5s).");
            Assert.True(seenLongLaser, "Expected long MagitekRay laser rect (40x4, 14.3s).");

            // Destroy laser emitter and finish casts -> all hazards clear.
            var cleanupEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidTheTycoon, Boss3Center, hitboxRadius: 7.2f),
                MakeAllyEntity(allyPos)
            };
            var cleanupEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, BossEntityId, AidHighGravity, 36_100L, 5, 5UL),
                new(CombatEventKind.CastFinished, BossEntityId, AidShatteredCrystal, 36_100L, 6, 6UL, TargetObjectId: Ally1Id)
            };
            Step(script, tracker, sink, 36_100L, ref frameIdx, Boss3Center + new Vector2(0f, 5f), allyPos, cleanupEntities, cleanupEvents);
            Assert.Equal(0, sink.Hazards.Length);

            script.ResetRun();
            Assert.Null(script.ActiveBossModule);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
