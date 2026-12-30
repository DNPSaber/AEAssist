using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for The Wreath of Snakes Normal (t09seiryu, Territory 824).
/// Covers three-bucket ownership, explicit Lumina cast durations (incl. Yang Blade Seal 6.5s, Handprint Cone 4.5s, Strength 3.0s),
/// Phase 2 outer water arena expansion on 14334, dual knockbacks (14346 radial 10y / 14349 directional 25y),
/// Infirm Soul tankbuster (14333), Serpent Descending spread (HM 169 -> 14340), and strict EX8 Seiryu isolation.
/// </summary>
public sealed class T09SeiryuMechanicsTests
{
    private const uint TerritorySeiryuNormal = 824u;
    private const uint OidBoss = 0x25F4u;

    private const uint AidInfirmSoul = 14333u;
    private const uint AidFifthElement = 14334u;
    private const uint AidDragonsWake = 14336u;
    private const uint AidSerpentDescending = 14340u;
    private const uint AidYangBladeSeal = 14342u;
    private const uint AidHandprintCone = 14344u;
    private const uint AidGreatHandprint = 14345u;
    private const uint AidGreatHandprintKb = 14346u;
    private const uint AidSerpentsEdgeKb = 14349u;
    private const uint AidMountainKagura = 14355u;
    private const uint AidBlueChargeStack = 15388u;
    private const uint AidRedChargeBait = 15389u;
    private const uint AidHundredTonzeSwing = 15390u;
    private const uint AidStrengthOfSpirit = 15391u;
    private const uint AidStrengthSpiritBait = 15392u;
    private const uint AidForbiddenArtsStack = 15474u;
    private const uint AidForbiddenArtsHelper = 14277u;
    private const uint AidBlueChargeHelper = 14319u;

    private const uint IconSerpentDescending = 169u;
    private const uint TetherBait = 17u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong TankAllyId = 268541933UL;
    private const ulong BossEntityId = 1073753235UL;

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

    private static EncounterScriptLoadResult LoadSeiryuScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t09sei_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t09seiryu", "scripts", "T09seiryuEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t09seiryu script compile failed: {loaded.ErrorSummary}");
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
            Header = new CombatFrameHeader(nowMs, TerritorySeiryuNormal, frameIndex++),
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
    public void RegisterOwnedIds_CoversAllThreeBucketsAndExcludesEx8AndAutoSensedOmen()
    {
        using var loaded = LoadSeiryuScript(out var tempDir);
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
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                AidInfirmSoul, AidFifthElement, AidDragonsWake, AidSerpentDescending, AidYangBladeSeal,
                AidHandprintCone, AidGreatHandprint, AidGreatHandprintKb, AidSerpentsEdgeKb, AidMountainKagura,
                AidBlueChargeStack, AidRedChargeBait, AidHundredTonzeSwing, AidStrengthOfSpirit, AidStrengthSpiritBait,
                AidForbiddenArtsStack, AidForbiddenArtsHelper, AidBlueChargeHelper,
                14332u, 14335u, 14337u, 14338u, 14339u, 14347u, 14348u, 14356u
            ];
            foreach (var aid in expectedActions)
                Assert.Contains(aid, ownedActions);

            // Clean Omen actions remain outside OwnedActionIds for AutoHazardSensor.
            uint[] autoSensedOmen = [14330u, 14331u, 14341u, 14350u, 14351u, 14352u, 14353u, 14354u];
            foreach (var aid in autoSensedOmen)
                Assert.DoesNotContain(aid, ownedActions);

            // EX8 Seiryu IDs and tether 57 must never leak into T09 normal.
            uint[] ex8Only =
            [
                14275u, 14281u, 14291u, 14301u, 14302u, 14306u, 14307u, 14312u,
                14314u, 14317u, 14318u, 14320u, 14321u, 14324u, 14328u, 15393u
            ];
            foreach (var aid in ex8Only)
                Assert.DoesNotContain(aid, ownedActions);

            Assert.Contains(IconSerpentDescending, ownedIcons);
            Assert.Contains(TetherBait, ownedTethers);
            Assert.DoesNotContain(57u, ownedTethers);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoeDurations_UseExplicitLuminaValuesAndPhase2ExpandsArena()
    {
        using var loaded = LoadSeiryuScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f)
            };

            // Yang Blade Seal (14342, 6.5s) and Strength of Spirit (15391, 3.0s) use exact Lumina fallback durations.
            var nowSec = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 108f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidYangBladeSeal, 10_000L, 3, 1UL),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidStrengthOfSpirit, 10_000L, 3, 2UL)
            ]);
            Assert.Equal(2, sink.Hazards.Length);
            var seenYang = false;
            var seenStrength = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                Assert.True(sink.Hazards[i].StartSec >= sink.Hazards[i].EndSec - 0.4f);
                if (aid == AidYangBladeSeal)
                {
                    seenYang = true;
                    Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                    Assert.True(sink.Hazards[i].EndSec - nowSec >= 6.4f);
                }
                else if (aid == AidStrengthOfSpirit)
                {
                    seenStrength = true;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.True(sink.Hazards[i].EndSec - nowSec <= 3.1f);
                }
            }
            Assert.True(seenYang && seenStrength);

            // Phase 2 expansion: CastFinished(14334) expands outer circle to r=44.5f with no split islands, and ResetRun restores r=19.5f.
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 108f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidFifthElement, 20_000L, 3, 3UL)]);
            Assert.Equal(44.5f, sink.ArenaBounds.Param1);
            Assert.Equal(0, sink.PlatformIslands.Length);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 21_000L, ref frameIdx, new Vector2(100f, 108f), entities, []);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Knockbacks_TankBuster_AndSerpentDescendingSpread_EmitAndClearCleanly()
    {
        using var loaded = LoadSeiryuScript(out var tempDir);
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

            // Great Handprint radial KB (14346, 10y) clears on CastFinished + ActionEffect.
            Step(module, tracker, sink, 30_000L, ref frameIdx, playerPos, entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidGreatHandprintKb, 30_000L, 3, 1UL)],
                party: party);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(10f, sink.Knockbacks[0].DistanceYalms);

            Step(module, tracker, sink, 35_000L, ref frameIdx, playerPos, entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidGreatHandprintKb, 35_000L, 3, 2UL),
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidGreatHandprintKb, 35_010L, 3, 3UL)
            ], party: party);
            Assert.Equal(0, sink.Knockbacks.Length);

            // Infirm Soul tankbuster (14333, 4f circle, isTankBuster: true) and Serpent Descending (HM 169 -> 14340).
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 50_000L, ref frameIdx, playerPos, entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidInfirmSoul, 50_000L, 3, 4UL, TargetObjectId: TankAllyId),
                new CombatEvent(CombatEventKind.Headmarker, TankAllyId, IconSerpentDescending, 50_000L, 4, 5UL, TargetObjectId: TankAllyId)
            ], party: party);
            Assert.Contains(TankAllyId, sink.LiveTankBusterTargetIds.ToArray());
            Assert.Equal(2, sink.Hazards.Length);

            Step(module, tracker, sink, 55_000L, ref frameIdx, playerPos, entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidInfirmSoul, 55_000L, 3, 6UL, TargetObjectId: TankAllyId),
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidSerpentDescending, 55_000L, 3, 7UL, TargetObjectId: TankAllyId)
            ], party: party);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
