using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for Alexander - The Breath of the Creator (Normal, a10nlamebrix, Territory 581).
/// Covers confirmed origin-centered arena bounds (Rect (0,0) 9.5x19.5), three-bucket ownership
/// (excluding all 27 A10S-only action IDs and leaving auto-attack 870 unowned), explicit Lumina
/// durations (Steam Roller 6836 = 14.7s, Hand Cannon 6866 = 3.0s), paired HM 23 + Tether 57 ->
/// 6865 (6.8s), HM 25 -> 6861 spread (5.1s), HM 62 -> 6862 stack (goalRadius 4.8f), and TB 6863.
/// </summary>
public sealed class A10NLamebrixMechanicsTests
{
    private const uint TerritoryA10N = 581u;
    private const uint OidBoss = 0x1802u;
    private const uint OidSteamRoller = 0x1803u;
    private const uint OidHelper = 0x1807u;

    private const uint AidAutoAttack = 870u;
    private const uint AidGoblinRushHit = 6679u;
    private const uint AidSingleCharge = 6807u;
    private const uint AidBrighteyesTrigger = 6812u;
    private const uint AidHelper1aa2 = 6818u;
    private const uint AidTriggerTrapA = 6832u;
    private const uint AidTriggerTrapB = 6833u;
    private const uint AidSteamRoller = 6836u;
    private const uint AidHelper1ab8 = 6840u;
    private const uint AidHelper1ab9 = 6841u;
    private const uint AidTrapHammer = 6854u;
    private const uint AidTrapFrostArrow = 6855u;
    private const uint AidTrapBlade = 6856u;
    private const uint AidSteamRollerAdd = 6857u;
    private const uint AidSteamRollerFollow = 6858u;
    private const uint AidGobflowFlurry = 6859u;
    private const uint AidGobflowCyclone = 6860u;
    private const uint AidBrighteyesResolve = 6861u;
    private const uint AidGobskinStack = 6862u;
    private const uint AidGoblinRushTb = 6863u;
    private const uint AidGobflowQuake = 6864u;
    private const uint AidGobflowVacuumSlash = 6865u;
    private const uint AidIlluminatiCannon = 6866u;
    private const uint AidVacuumSlashEcho = 7629u;

    private const uint IconPreyBait = 23u;
    private const uint IconBrighteyesSpread = 25u;
    private const uint IconStack = 62u;
    private const uint TetherPreyBait = 57u;

    private const ulong SelfPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong DpsAllyId = 0x10000003UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong HelperEntityId = 0x40000110UL;
    private const ulong AddEntityId = 0x40000120UL;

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

    private static EncounterScriptLoadResult LoadA10nScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_a10n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "a10nlamebrix", "scripts", "A10nlamebrixEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"a10nlamebrix script compile failed: {loaded.ErrorSummary}");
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
        ObjectId: SelfPlayerId,
        JobId: JobId.Monk,
        Level: 60,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 25_000u,
        MaxHp: 25_000u,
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
        Role = JobRole.MeleeDps
    };

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category,
        bool isTargetable,
        bool isHostile,
        ulong? targetObjectId = null,
        float hitboxRadius = 0.5f,
        bool isCasting = false,
        uint? castActionId = null,
        int? castRemainingMs = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 500_000u,
        MaxHp: 500_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: targetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
    };

    private static PartyMemberSnapshot[] MakeParty(Vector2 selfPos, Vector2 tankPos, Vector2 dpsPos) =>
        new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Monk, 60, 25_000u, 25_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MeleeDps,
                PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y)
            },
            new(1, TankAllyId, JobId.Paladin, 60, 35_000u, 35_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
            },
            new(2, DpsAllyId, JobId.Bard, 60, 25_000u, 25_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.RangedDps,
                PositionYalms = new Vector3(dpsPos.X, 0f, dpsPos.Y)
            }
        };

    private static EntitySnapshot[] MakeActors(
        Vector2 bossPos,
        Vector2 tankPos,
        Vector2 dpsPos,
        bool includeHelper = true,
        bool includeAdd = false,
        bool bossCasting = false,
        uint? bossCastActionId = null,
        int? bossCastRemainingMs = null,
        bool helperCasting = false,
        uint? helperCastActionId = null,
        int? helperCastRemainingMs = null)
    {
        var list = new List<EntitySnapshot>(5)
        {
            MakeEntity(BossEntityId, OidBoss, new Vector3(bossPos.X, 0f, bossPos.Y),
                CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, targetObjectId: TankAllyId,
                hitboxRadius: 1.8f, isCasting: bossCasting, castActionId: bossCastActionId, castRemainingMs: bossCastRemainingMs),
            MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y),
                CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false),
            MakeEntity(DpsAllyId, 0u, new Vector3(dpsPos.X, 0f, dpsPos.Y),
                CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
        };
        if (includeHelper)
        {
            list.Add(MakeEntity(HelperEntityId, OidHelper, Vector3.Zero,
                CombatEntityCategory.Hostile, isTargetable: false, isHostile: true,
                hitboxRadius: 0.5f, isCasting: helperCasting, castActionId: helperCastActionId, castRemainingMs: helperCastRemainingMs));
        }
        if (includeAdd)
        {
            list.Add(MakeEntity(AddEntityId, OidSteamRoller, new Vector3(0f, 0f, -15f),
                CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 3f));
        }
        return list.ToArray();
    }

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfPos,
        EntitySnapshot[] entities,
        PartyMemberSnapshot[] party,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryA10N, frameIdx++),
            Player = MakePlayer(selfPos),
            Entities = entities,
            Party = party,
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
    public void ArenaBounds_MatchesConfirmedOriginPlanmapAndFflogsBounds()
    {
        using var loaded = LoadA10nScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = new Vector2(0f, -4f);
            var selfPos = new Vector2(0f, 4f);
            var tankPos = new Vector2(0f, -10f);
            var dpsPos = new Vector2(6f, 2f);

            Step(module, tracker, sink, 1_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), MakeParty(selfPos, tankPos, dpsPos), []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(9.5f, sink.ArenaBounds.Param1);
            Assert.Equal(19.5f, sink.ArenaBounds.Param2);

            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(9.4f, 0f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-9.4f, 0f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, -19.4f)));
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, 19.4f)));

            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(10.1f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-10.1f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, -20.1f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(0f, 20.1f)));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ThreeBucketOwnership_CoversVerifiedA10nIdsAndExcludesA10sOnlyIds()
    {
        using var loaded = LoadA10nScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = new Vector2(0f, -4f);
            var selfPos = new Vector2(0f, 4f);
            var tankPos = new Vector2(0f, -10f);
            var dpsPos = new Vector2(6f, 2f);

            Step(module, tracker, sink, 1_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), MakeParty(selfPos, tankPos, dpsPos), []);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedA10nActions =
            [
                AidGoblinRushHit, AidSingleCharge, AidBrighteyesTrigger, AidHelper1aa2,
                AidTriggerTrapA, AidTriggerTrapB, AidSteamRoller, AidHelper1ab8, AidHelper1ab9,
                AidTrapHammer, AidTrapFrostArrow, AidTrapBlade, AidSteamRollerAdd, AidSteamRollerFollow,
                AidGobflowFlurry, AidGobflowCyclone, AidBrighteyesResolve, AidGobskinStack,
                AidGoblinRushTb, AidGobflowQuake, AidGobflowVacuumSlash, AidIlluminatiCannon,
                AidVacuumSlashEcho
            ];
            for (var i = 0; i < expectedA10nActions.Length; i++)
                Assert.Contains(expectedA10nActions[i], ownedActions);

            Assert.Contains(IconPreyBait, ownedIcons);
            Assert.Contains(IconBrighteyesSpread, ownedIcons);
            Assert.Contains(IconStack, ownedIcons);
            Assert.Contains(TetherPreyBait, ownedTethers);

            // Auto-attack stays unowned.
            Assert.DoesNotContain(AidAutoAttack, ownedActions);

            // A10S-only action IDs (FFLogs Zone 13 Enc 35) must never appear.
            uint[] a10sOnlyBlacklist =
            [
                6678u, 6795u, 6796u, 6797u, 6798u, 6805u, 6806u, 6808u, 6810u, 6811u,
                6813u, 6814u, 6815u, 6816u, 6817u, 6819u, 6820u, 6822u, 6823u, 6824u,
                6825u, 6826u, 6834u, 6835u, 6842u, 6843u, 7628u
            ];
            for (var i = 0; i < a10sOnlyBlacklist.Length; i++)
                Assert.DoesNotContain(a10sOnlyBlacklist[i], ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SteamRollerAndHandCannon_PreserveExplicitLuminaDurationsAndClear()
    {
        using var loaded = LoadA10nScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = new Vector2(0f, -4f);
            var selfPos = new Vector2(0f, 4f);
            var tankPos = new Vector2(0f, -10f);
            var dpsPos = new Vector2(6f, 2f);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            // Steam Roller 6836 (14.7s, Rect 15.5x10).
            var rollerLoc = new Vector3(0f, 0f, -12f);
            var tRoller = Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, helperCasting: true, helperCastActionId: AidSteamRoller, helperCastRemainingMs: 14_700),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, HelperEntityId, AidSteamRoller, 10_000L, 1, 1UL) { EffectPositionYalms = rollerLoc }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(AidSteamRoller, sink.HazardMeta[0].ActionId);
            Assert.Equal(15.5f, sink.Hazards[0].Param1);
            Assert.Equal(10f, sink.Hazards[0].Param2);
            Assert.Equal(14.7f, sink.Hazards[0].EndSec - tRoller, 1);

            Step(module, tracker, sink, 24_700L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), party,
                [new CombatEvent(CombatEventKind.CastFinished, HelperEntityId, AidSteamRoller, 24_700L, 2, 2UL)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Illuminati Hand Cannon 6866 (3.0s, Rect 51.8x3).
            var tCannon = Step(module, tracker, sink, 30_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossCasting: true, bossCastActionId: AidIlluminatiCannon, bossCastRemainingMs: 3_000),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidIlluminatiCannon, 30_000L, 3, 3UL) { EffectPositionYalms = new Vector3(bossPos.X, 0f, bossPos.Y) }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(AidIlluminatiCannon, sink.HazardMeta[0].ActionId);
            Assert.Equal(51.8f, sink.Hazards[0].Param1);
            Assert.Equal(3f, sink.Hazards[0].Param2);
            Assert.Equal(3.0f, sink.Hazards[0].EndSec - tCannon, 1);

            Step(module, tracker, sink, 33_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), party,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidIlluminatiCannon, 33_000L, 4, 4UL)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MarkersAndTether_BaitAwaySpreadStackTankbusterAndReset()
    {
        using var loaded = LoadA10nScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = new Vector2(0f, -4f);
            var selfPos = new Vector2(-5f, 4f);
            var tankPos = new Vector2(0f, -10f);
            var dpsPos = new Vector2(6f, 2f);
            var party = MakeParty(selfPos, tankPos, dpsPos);

            // HM 23 + Tether 57 on DPS ally deduplicates to a single 51.8x2 rect bait (6.8s).
            var tBait = Step(module, tracker, sink, 29_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), party,
                [
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconPreyBait, 29_000L, 1, 1UL, TargetObjectId: DpsAllyId),
                    new CombatEvent(CombatEventKind.Tether, BossEntityId, TetherPreyBait, 29_000L, 2, 2UL, TargetObjectId: DpsAllyId)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(51.8f, sink.Hazards[0].Param1);
            Assert.Equal(2f, sink.Hazards[0].Param2);
            Assert.Equal(AidGobflowVacuumSlash, sink.HazardMeta[0].ActionId);
            Assert.Equal(6.8f, sink.Hazards[0].EndSec - tBait, 1);

            Step(module, tracker, sink, 35_700L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), party,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidGobflowVacuumSlash, 35_700L, 3, 3UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(0, sink.Hazards.Length);

            // HM 25 spread marker (4f, 5.1s) cleared by 6861.
            var tSpread = Step(module, tracker, sink, 73_100L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), party,
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconBrighteyesSpread, 73_100L, 4, 4UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(4f, sink.Hazards[0].Param1);
            Assert.Equal(5.1f, sink.Hazards[0].EndSec - tSpread, 1);

            Step(module, tracker, sink, 78_100L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), party,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperEntityId, AidBrighteyesResolve, 78_100L, 5, 5UL, TargetObjectId: DpsAllyId)]);
            Assert.Equal(0, sink.Hazards.Length);

            // HM 62 stack marker -> goal on DPS ally with radius 6 * 0.8 = 4.8f, cleared by 6862.
            Step(module, tracker, sink, 107_500L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), party,
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconStack, 107_500L, 6, 6UL, TargetObjectId: DpsAllyId)]);
            Assert.True(sink.HasGoal);
            Assert.Equal(dpsPos, sink.Goal.TargetPosition);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, 2);

            Step(module, tracker, sink, 112_600L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), party,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidGobskinStack, 112_600L, 7, 7UL, TargetObjectId: DpsAllyId)]);
            Assert.False(sink.HasGoal);

            // Goblinrush 6863 TankBuster hint on tank ally.
            Step(module, tracker, sink, 121_600L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos, bossCasting: true, bossCastActionId: AidGoblinRushTb, bossCastRemainingMs: 5_000),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGoblinRushTb, 121_600L, 8, 8UL, TargetObjectId: TankAllyId)]);
            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);
            Step(module, tracker, sink, 125_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, dpsPos), party, []);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.HasGoal);
            Assert.Empty(sink.LiveTankBusterTargetIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
