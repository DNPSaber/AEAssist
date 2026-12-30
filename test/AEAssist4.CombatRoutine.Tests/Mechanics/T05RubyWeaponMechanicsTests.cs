using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Cinder Drift Normal (t05rubyweapon, Territory 897).
/// Covers three-bucket ownership (including all 5 Mitigation visual IDs), ex4rubyweapon exclusion,
/// AutoHazardSensor exclusions, explicit Lumina cast durations (Circle/Rect/Donut),
/// headmarker stacks/spreads (62/139/224), CombatHints, and ResetRun hygiene.
/// </summary>
public sealed class T05RubyWeaponMechanicsTests
{
    private const uint TerritoryT05 = 897u;
    private const uint OidBoss = 0x2CDCu;

    private const uint AidRavensclaw = 19091u;
    private const uint AidBurstLarge = 19092u;
    private const uint AidBurstSmall = 19093u;
    private const uint AidLiquefaction = 19094u;
    private const uint AidUndermine = 19095u;
    private const uint AidRubyDynamo = 19104u;
    private const uint AidRavensflight = 19105u;
    private const uint AidOptimizedUltimaP1 = 19112u;
    private const uint AidOptimizedUltimaP2 = 19113u;
    private const uint AidScreech = 19124u;
    private const uint AidBradamante = 19132u;
    private const uint AidRubyClaw = 19135u;
    private const uint AidRubyFlare = 19137u;
    private const uint AidHomingLasers = 19139u;
    private const uint AidHighPowerLasers = 19141u;
    private const uint AidRubyRay = 19142u;
    private const uint AidStamp = 19143u;
    private const uint AidOutrage = 19144u;
    private const uint AidBurstDelayed = 19714u;
    private const uint AidBurstFast = 19715u;
    private const uint AidLanding = 20011u;
    private const uint AidMeteorStream = 20071u;

    private const uint IconStack = 62u;
    private const uint IconHomingLaser = 139u;
    private const uint IconMeteorStream = 224u;

    private const ulong LocalPlayerId = 268541932UL;
    private const ulong AllyId = 268541933UL;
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

    private static EncounterScriptLoadResult LoadT05Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t05_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t05rubyweapon", "scripts", "T05rubyweaponEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t05rubyweapon script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.Paladin,
        Level: 80,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 120_000u,
        MaxHp: 120_000u,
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
        Role = JobRole.Tank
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
            Header = new CombatFrameHeader(nowMs, TerritoryT05, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 80, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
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
    public void RegisterOwnedIds_CoversMitigationAndShells_LeavesOmen_AndExcludesEx4()
    {
        using var loaded = LoadT05Script(out var tempDir);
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
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 106f), entities, []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] requiredActions =
            [
                19090u, AidRavensclaw, AidBurstLarge, AidBurstSmall, AidLiquefaction, AidUndermine,
                19096u, 19097u, 19100u, AidRubyDynamo, AidRavensflight, AidOptimizedUltimaP1,
                AidOptimizedUltimaP2, 19114u, 19115u, 19116u, 19120u, AidScreech, 19126u, 19127u,
                19128u, 19131u, AidBradamante, 19133u, AidRubyClaw, 19136u, AidRubyFlare, 19138u,
                AidHomingLasers, 19140u, AidHighPowerLasers, AidRubyRay, AidStamp, AidOutrage,
                AidBurstDelayed, AidBurstFast, AidLanding, AidMeteorStream
            ];
            foreach (var aid in requiredActions)
                Assert.Contains(aid, ownedActions);

            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(IconStack, ownedIcons);
            Assert.Contains(IconHomingLaser, ownedIcons);
            Assert.Contains(IconMeteorStream, ownedIcons);

            // Clean Omen actions and Omen 27 decay stay unowned for AutoHazardSensor.
            uint[] sensorActions = [19089u, 19098u, 19101u, 19102u, 19103u, 19123u];
            foreach (var aid in sensorActions)
                Assert.DoesNotContain(aid, ownedActions);

            // EX4 Ruby Weapon extreme-only IDs must never be owned.
            uint[] ex4Ids =
            [
                19121u, 19134u, 19146u, 19148u, 19149u, 19150u, 19151u, 19152u, 19154u, 19155u,
                19156u, 19158u, 19160u, 19182u, 19185u, 19186u, 19192u, 19196u, 19198u, 19199u,
                19201u, 19202u, 19203u, 19204u, 19205u, 19209u, 19245u, 19716u, 20072u, 20144u, 20145u
            ];
            foreach (var badId in ex4Ids)
                Assert.DoesNotContain(badId, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_UsesExplicitLuminaDurationsAndDonutParamOrder()
    {
        using var loaded = LoadT05Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, 0u, center, isCasting: true, castActionId: AidRubyDynamo, castRemainingMs: 5_000L, castTotalMs: 5_000L, castLocation: center),
                MakeNpc(HelperId + 1UL, 0u, center, isCasting: true, castActionId: AidRavensclaw, castRemainingMs: 7_000L, castTotalMs: 7_000L, castLocation: center),
                MakeNpc(HelperId + 2UL, 0u, center, isCasting: true, castActionId: AidBurstDelayed, castRemainingMs: 6_700L, castTotalMs: 6_700L, castLocation: center),
                MakeNpc(HelperId + 3UL, 0u, center, isCasting: true, castActionId: AidBurstFast, castRemainingMs: 1_200L, castTotalMs: 1_200L, castLocation: center),
                MakeNpc(HelperId + 4UL, 0u, center, isCasting: true, castActionId: AidBradamante, castRemainingMs: 5_000L, castTotalMs: 5_000L, castLocation: center),
                MakeNpc(HelperId + 5UL, 0u, center, isCasting: true, castActionId: AidRubyRay, castRemainingMs: 5_000L, castTotalMs: 5_000L, castLocation: center),
                MakeNpc(HelperId + 6UL, 0u, center, isCasting: true, castActionId: AidScreech, castRemainingMs: 1_500L, castTotalMs: 1_500L, castLocation: center)
            };

            var nowSec = Step(
                module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 106f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, HelperId, AidRubyDynamo, 20_000L, 3, 1UL) { EffectPositionYalms = center },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 1UL, AidRavensclaw, 20_000L, 3, 2UL) { EffectPositionYalms = center },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 2UL, AidBurstDelayed, 20_000L, 3, 3UL) { EffectPositionYalms = center },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 3UL, AidBurstFast, 20_000L, 3, 4UL) { EffectPositionYalms = center },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 4UL, AidBradamante, 20_000L, 3, 5UL) { EffectPositionYalms = center },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 5UL, AidRubyRay, 20_000L, 3, 6UL) { EffectPositionYalms = center },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 6UL, AidScreech, 20_000L, 3, 7UL) { EffectPositionYalms = center }
                ]);

            void AssertHazard(uint aid, HazardKind kind, float expectedDuration, float expectedParam1, float expectedParam2 = 0f)
            {
                var found = -1;
                for (var i = 0; i < sink.HazardMeta.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId == aid)
                    {
                        found = i;
                        break;
                    }
                }
                Assert.True(found >= 0, $"Missing hazard for action {aid}");
                var h = sink.Hazards[found];
                Assert.Equal(kind, h.Kind);
                Assert.Equal(expectedParam1, h.Param1, 2);
                Assert.Equal(expectedParam2, h.Param2, 2);
                Assert.Equal(expectedDuration, h.EndSec - nowSec, 1);
                Assert.True(h.StartSec >= h.EndSec - 0.4f, $"Delayed snapshot violated for {aid}: start={h.StartSec} end={h.EndSec}");
            }

            AssertHazard(AidRubyDynamo, HazardKind.Donut, 5.0f, 40f, 8.5f);
            AssertHazard(AidRavensclaw, HazardKind.Circle, 7.0f, 8f);
            AssertHazard(AidBurstDelayed, HazardKind.Circle, 6.7f, 6f);
            AssertHazard(AidBurstFast, HazardKind.Circle, 1.2f, 6f);
            AssertHazard(AidBradamante, HazardKind.Rect, 5.0f, 40f, 3f);
            AssertHazard(AidRubyRay, HazardKind.Rect, 5.0f, 40f, 8.5f);
            AssertHazard(AidScreech, HazardKind.Circle, 1.5f, 8f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Headmarkers62_139_224_EmitStackAndSpreads_WithHysteresisAndClear()
    {
        using var loaded = LoadT05Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);
            var allyPos = new Vector3(106f, 0f, 100f);

            var party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 80, 120_000u, 120_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = center },
                new(1, AllyId, JobId.Dragoon, 80, 90_000u, 90_000u, 10_000u, 10_000u, false) { Role = JobRole.MeleeDps, PositionYalms = allyPos }
            };
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(AllyId, 0u, allyPos, CombatEntityCategory.PartyMember, isTargetable: true)
            };

            // HM 62 -> 19141 stack (5.5s) with 0.2s hysteresis.
            Step(
                module, tracker, sink, 50_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconStack, 50_000L, 4, 1UL, TargetObjectId: AllyId)],
                party);
            Assert.True(sink.HasGoal);
            Assert.Equal(new Vector2(106f, 100f), sink.Goal.TargetPosition);
            Step(module, tracker, sink, 50_250L, ref frameIdx, new Vector2(100f, 100f), entities, [], party);
            Assert.True(sink.Goal.IsPartyStack);
            Step(
                module, tracker, sink, 55_500L, ref frameIdx, new Vector2(106f, 100f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidHighPowerLasers, 55_500L, 3, 2UL, TargetObjectId: AllyId)],
                party);
            Assert.False(sink.HasGoal);

            // HM 139 -> 19139 spread (6y, 4.9s).
            var s139 = Step(
                module, tracker, sink, 60_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconHomingLaser, 60_000L, 4, 3UL, TargetObjectId: AllyId)],
                party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(6f, sink.Hazards[0].Param1, 2);
            Assert.Equal(4.9f, sink.Hazards[0].EndSec - s139, 1);
            Step(
                module, tracker, sink, 65_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidHomingLasers, 65_000L, 3, 4UL, TargetObjectId: AllyId)],
                party);
            Assert.Equal(0, sink.Hazards.Length);

            // HM 224 -> 20071 Meteor Stream spread (4y, 4.1s).
            var s224 = Step(
                module, tracker, sink, 70_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconMeteorStream, 70_000L, 4, 5UL, TargetObjectId: AllyId)],
                party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(4f, sink.Hazards[0].Param1, 2);
            Assert.Equal(4.1f, sink.Hazards[0].EndSec - s224, 1);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 72_000L, ref frameIdx, new Vector2(100f, 100f), [entities[0]], [], party);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CombatHints_EmitMitigationTankBusterAndRaidwide()
    {
        using var loaded = LoadT05Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            var boss = MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidLanding, castRemainingMs: 6_000L, castTotalMs: 6_000L);
            Step(
                module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 106f), [boss],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidLanding, 10_000L, 3, 1UL)]);
            Assert.NotNull(sink.NextMitigationInSec);
            Assert.Equal(6.0f, sink.NextMitigationInSec.Value, 1);

            boss = MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidStamp, castRemainingMs: 5_000L, castTotalMs: 5_000L);
            Step(
                module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 106f), [boss],
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidLanding, 16_000L, 3, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidStamp, 20_000L, 3, 3UL, TargetObjectId: LocalPlayerId)
                ]);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.Equal(5.0f, sink.NextTankBusterInSec.Value, 1);

            boss = MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidOutrage, castRemainingMs: 7_000L, castTotalMs: 7_000L);
            Step(
                module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 106f), [boss],
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidStamp, 25_000L, 3, 4UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidOutrage, 30_000L, 3, 5UL)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(AidOutrage, sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
