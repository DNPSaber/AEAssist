using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Castrum Fluminis Normal (t04tsukuyomi, Territory 778).
/// Covers three-bucket ownership, explicit Lumina cast durations (incl. Tsuki-no-Maiogi 5.0s, Blades 3.0s, Zenos cleaves 1.7s/2.1s),
/// Lunacy stack (11259/11260), Torment Unto Death tankbusters (11235/11955, 4.0s),
/// Soot raidwide resolve link (11243->11242), and strict EX4 Tsukuyomi / auto-sensed Omen exclusions.
/// </summary>
public sealed class T04TsukuyomiMechanicsTests
{
    private const uint TerritoryTsukuyomiNormal = 778u;
    private const uint OidBoss = 0x2210u;

    private const uint AidReprimand = 11234u;
    private const uint AidTormentA = 11235u;
    private const uint AidLeadOfUnderworld = 11238u;
    private const uint AidSpearOfUnderworld = 11239u;
    private const uint AidSootResolve = 11242u;
    private const uint AidSoot = 11243u;
    private const uint AidTsukiNoMaiogi = 11245u;
    private const uint AidNightbloom = 11246u;
    private const uint AidMoonfallOmen = 11252u;
    private const uint AidMoonlightOmen = 11254u;
    private const uint AidLunarRise = 11255u;
    private const uint AidNightfallBeauty = 11256u;
    private const uint AidBrightBlade = 11257u;
    private const uint AidDarkBlade = 11258u;
    private const uint AidLunacyStack = 11259u;
    private const uint AidLunacyRepeat = 11260u;
    private const uint AidLunarHalo = 11379u;
    private const uint AidZenosCleaveA = 11436u;
    private const uint AidZenosCleaveB = 11437u;
    private const uint AidNightbloomRepeat = 11440u;
    private const uint AidLeadHelper = 11441u;
    private const uint AidDanceOfTheDead = 11897u;
    private const uint AidTormentB = 11955u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong TankAllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;
    private const ulong HelperId = 1073753255UL;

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

    private static EncounterScriptLoadResult LoadTsukuyomiScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t04tsu_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t04tsukuyomi", "scripts", "T04tsukuyomiEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t04tsukuyomi script compile failed: {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakePlayer(Vector2 posXZ) => new(
        ObjectId: LocalPlayerId,
        JobId: JobId.Bard,
        Level: 70,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 45_000u,
        MaxHp: 45_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: false,
        InCombat: true,
        CurrentTargetObjectId: BossEntityId)
    {
        Role = JobRole.RangedDps
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Friendly,
        bool isTargetable = false,
        bool isHostile = false,
        float hitboxRadius = 0.5f,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIndex,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        PartyMemberSnapshot[]? party = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryTsukuyomiNormal, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Bard, 70, 45_000u, 45_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.RangedDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                }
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
    public void RegisterOwnedIds_CoversActionsAndExcludesEx4AndAutoSensedOmen()
    {
        using var loaded = LoadTsukuyomiScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f)
            };
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), entities, []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] expectedActions =
            [
                AidReprimand, AidTormentA, AidLeadOfUnderworld, AidSpearOfUnderworld, AidSoot,
                AidTsukiNoMaiogi, AidNightbloom, AidLunarRise, AidNightfallBeauty, AidBrightBlade,
                AidDarkBlade, AidLunacyStack, AidLunacyRepeat, AidLunarHalo, AidZenosCleaveA,
                AidZenosCleaveB, AidNightbloomRepeat, AidLeadHelper, AidDanceOfTheDead, AidTormentB,
                11236u, 11237u, 11240u, 11241u, 11244u, 11247u, 11248u, 11249u, 11250u, 11251u, 11253u, 11438u
            ];
            foreach (var aid in expectedActions)
                Assert.Contains(aid, ownedActions);

            // Clean Omen=1 circles and resolve-only ID remain outside OwnedActionIds.
            Assert.DoesNotContain(AidMoonfallOmen, ownedActions);
            Assert.DoesNotContain(AidMoonlightOmen, ownedActions);
            Assert.DoesNotContain(AidSootResolve, ownedActions);

            // EX4 Tsukuyomi IDs must never leak into T04 normal.
            uint[] ex4Only =
            [
                11194u, 11195u, 11196u, 11197u, 11206u, 11207u, 11214u, 11217u,
                11220u, 11222u, 11224u, 11226u, 11227u, 11228u, 11229u, 11232u, 11233u,
                11439u, 11472u, 11954u
            ];
            foreach (var aid in ex4Only)
                Assert.DoesNotContain(aid, ownedActions);

            // Zero fabricated headmarkers or tethers.
            Assert.Equal(0, sink.EngineOwnedHeadmarkerIds.Length);
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoeDurations_UseExplicitLuminaValuesAndClearOnCastFinished()
    {
        using var loaded = LoadTsukuyomiScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            // Tsuki-no-Maiogi (11245, 5.0s, Circle 10) must NOT truncate to 4.0s.
            var fanEntities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, OidBoss, new Vector3(106f, 0f, 100f), isCasting: true, castActionId: AidTsukiNoMaiogi, castRemainingMs: 4_700L, castTotalMs: 4_700L, castLocation: new Vector3(106f, 0f, 100f))
            };
            var fanNow = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(92f, 100f), fanEntities,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidTsukiNoMaiogi, 10_000L, 3, 1UL)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(10f, sink.Hazards[0].Param1);
            Assert.Equal(AidTsukiNoMaiogi, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - fanNow >= 4.5f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.4f);

            Step(module, tracker, sink, 15_000L, ref frameIdx, new Vector2(92f, 100f), fanEntities,
                [new CombatEvent(CombatEventKind.CastFinished, HelperId, AidTsukiNoMaiogi, 15_000L, 3, 2UL)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Dark Blade (11258, 3.0s) and Zenos Cleave A (11436, 1.7s) use exact fallback durations.
            module.ResetRun();
            tracker.Reset();
            var idle = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f)
            };
            var bladeNow = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(92f, 100f), idle,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDarkBlade, 20_000L, 3, 3UL),
                new CombatEvent(CombatEventKind.CastStarted, HelperId, AidZenosCleaveA, 20_000L, 3, 4UL)
            ]);

            Assert.Equal(2, sink.Hazards.Length);
            var seenBlade = false;
            var seenCleave = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.4f);
                if (aid == AidDarkBlade)
                {
                    seenBlade = true;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.True(sink.Hazards[i].EndSec - bladeNow <= 3.1f);
                }
                else if (aid == AidZenosCleaveA)
                {
                    seenCleave = true;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.True(sink.Hazards[i].EndSec - bladeNow <= 1.8f);
                }
            }
            Assert.True(seenBlade && seenCleave);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void LunacyStack_TormentTankbuster_AndSootResolveHint()
    {
        using var loaded = LoadTsukuyomiScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);
            var allyPos = new Vector3(108f, 0f, 100f);
            var playerPos = new Vector2(100f, 108f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(TankAllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };
            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Bard, 70, 45_000u, 45_000u, 10_000u, 10_000u, false) { Role = JobRole.RangedDps, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y) },
                new(1, TankAllyId, JobId.Paladin, 70, 60_000u, 60_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = allyPos }
            };

            // Lunacy stack (11259, 6f -> goal radius 4.8f), clears on repeat resolve (11260).
            Step(module, tracker, sink, 40_000L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidLunacyStack, 40_000L, 3, 1UL, TargetObjectId: TankAllyId)],
                party: party);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, precision: 3);

            Step(module, tracker, sink, 45_000L, ref frameIdx, new Vector2(allyPos.X, allyPos.Z), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidLunacyRepeat, 45_000L, 3, 2UL, TargetObjectId: TankAllyId)],
                party: party);
            Assert.False(sink.HasGoal);

            // Torment Unto Death (11235, 4.0s default, Cone 15/0.654, TankBuster).
            module.ResetRun();
            tracker.Reset();
            var tbNow = Step(module, tracker, sink, 60_000L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidTormentA, 60_000L, 3, 3UL, TargetObjectId: TankAllyId)],
                party: party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(15f, sink.Hazards[0].Param1);
            Assert.Equal(AidTormentA, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - tbNow <= 4.1f);
            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 64_000L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidTormentA, 64_000L, 3, 4UL, TargetObjectId: TankAllyId)],
                party: party);
            Assert.Equal(0, sink.Hazards.Length);

            // Soot (11243) links resolve ID (11242) into KnownRaidwideActionIds.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 80_000L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSoot, 80_000L, 3, 5UL)],
                party: party);
            var known = sink.KnownRaidwideActionIds.ToArray();
            Assert.Contains(AidSoot, known);
            Assert.Contains(AidSootResolve, known);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
