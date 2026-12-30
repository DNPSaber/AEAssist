using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Eden's Promise: Anamorphosis Normal (e11fatebreaker, Territory 944).
/// Covers three-bucket ownership (including Mitigation 22077 and tethers 2/5/6), E11S exclusion,
/// explicit Lumina cast durations, Blastburn (22061/22084) split L/R knockback, Demi-Gukumatz (22091)
/// radial knockback, HM 100/101/138 stacks/spreads, CombatHints, and clean teardown/ResetRun.
/// </summary>
public sealed class E11FatebreakerMechanicsTests
{
    private const uint TerritoryE11N = 944u;
    private const uint OidBoss = 0x3070u;
    private const uint OidImage = 0x3071u;
    private const uint OidDemiGukumatz = 0x3073u;

    private const uint AidBurntStrikeFire = 22060u;
    private const uint AidBlastburn = 22061u;
    private const uint AidBurntStrikeLightning = 22062u;
    private const uint AidBurnout = 22063u;
    private const uint AidBurntStrikeHoly = 22064u;
    private const uint AidShineBlade = 22065u;
    private const uint AidSinFlame = 22067u;
    private const uint AidSinsight = 22071u;
    private const uint AidBrightfireSmall = 22075u;
    private const uint AidBrightfireLarge = 22076u;
    private const uint AidPrismaticDeception = 22077u;
    private const uint AidBurntStrikeFireClone = 22083u;
    private const uint AidBlastburnClone = 22084u;
    private const uint AidBurntStrikeLevinClone = 22085u;
    private const uint AidBurnoutClone = 22086u;
    private const uint AidSerpentKnockback = 22091u;
    private const uint AidResoundingCrack = 22093u;
    private const uint AidPowderMark = 22094u;
    private const uint AidBurnMark = 22095u;
    private const uint AidBurnishedGlory = 22096u;

    private const uint IconSinFlameStack = 100u;
    private const uint IconSinsightSpread = 101u;
    private const uint IconBurnMark = 138u;

    private const uint TetherBoundHoly = 2u;
    private const uint TetherBoundFire = 5u;
    private const uint TetherBoundLightning = 6u;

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

    private static EncounterScriptLoadResult LoadE11NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_e11n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "e11fatebreaker", "scripts", "E11fatebreakerEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"e11fatebreaker script compile failed: {loaded.ErrorSummary}");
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
        float facingRad = 0f,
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
        FacingRadians: facingRad,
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
            Header = new CombatFrameHeader(nowMs, TerritoryE11N, frameIndex++),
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
    public void RegisterOwnedIds_CoversAllThreeBucketsAndExcludesE11SIds()
    {
        using var loaded = LoadE11NScript(out var tempDir);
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

            // Circular arena r=20 verified by planmap.lgb and FFLogs.
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1, 2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] requiredActions =
            [
                19224u, 19225u, 19227u,
                AidBurntStrikeFire, AidBlastburn, AidBurntStrikeLightning, AidBurnout, AidBurntStrikeHoly,
                AidShineBlade, 22066u, AidSinFlame, 22068u, 22069u, 22070u, AidSinsight, 22072u,
                22073u, 22074u, AidBrightfireSmall, AidBrightfireLarge, AidPrismaticDeception,
                22078u, 22079u, AidBurntStrikeFireClone, AidBlastburnClone, AidBurntStrikeLevinClone,
                AidBurnoutClone, AidSerpentKnockback, 22092u, AidResoundingCrack,
                AidPowderMark, AidBurnMark, AidBurnishedGlory, 22097u, 22772u, 22790u, 22792u
            ];
            foreach (var aid in requiredActions)
                Assert.Contains(aid, ownedActions);

            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(IconSinFlameStack, ownedIcons);
            Assert.Contains(IconSinsightSpread, ownedIcons);
            Assert.Contains(IconBurnMark, ownedIcons);

            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();
            Assert.Contains(TetherBoundHoly, ownedTethers);
            Assert.Contains(TetherBoundFire, ownedTethers);
            Assert.Contains(TetherBoundLightning, ownedTethers);

            // E11S savage-only IDs and unused JP rows must never be owned.
            uint[] excludedIds =
            [
                22080u, 22081u, 22082u, 22087u, 22088u, 22089u, 22090u,
                22098u, 22099u, 22100u, 22101u, 22104u, 22115u, 22122u,
                22126u, 22130u, 22131u, 22135u, 22137u, 22150u, 22154u
            ];
            foreach (var badId in excludedIds)
                Assert.DoesNotContain(badId, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoe_UsesExplicitLuminaDurationsAndDelayedSnapshots()
    {
        using var loaded = LoadE11NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidBurntStrikeLightning, castRemainingMs: 8_000L, castTotalMs: 8_000L, castLocation: center),
                MakeNpc(HelperId, 0u, center, isCasting: true, castActionId: AidBurnout, castRemainingMs: 9_700L, castTotalMs: 9_700L, castLocation: center),
                MakeNpc(HelperId + 1UL, 0u, center, isCasting: true, castActionId: AidShineBlade, castRemainingMs: 3_000L, castTotalMs: 3_000L, castLocation: center),
                MakeNpc(HelperId + 2UL, 0u, new Vector3(108f, 0f, 100f), isCasting: true, castActionId: AidBrightfireLarge, castRemainingMs: 8_000L, castTotalMs: 8_000L, castLocation: new Vector3(108f, 0f, 100f)),
                MakeNpc(HelperId + 3UL, OidDemiGukumatz, center, isCasting: true, castActionId: AidResoundingCrack, castRemainingMs: 5_000L, castTotalMs: 5_000L, castLocation: center)
            };

            var nowSec = Step(
                module, tracker, sink, 14_360L, ref frameIdx, new Vector2(106f, 100f), entities,
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBurntStrikeLightning, 14_360L, 3, 1UL) { EffectPositionYalms = center },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId, AidBurnout, 14_360L, 3, 2UL) { EffectPositionYalms = center },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 1UL, AidShineBlade, 14_360L, 3, 3UL) { EffectPositionYalms = center },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 2UL, AidBrightfireLarge, 14_360L, 3, 4UL) { EffectPositionYalms = new Vector3(108f, 0f, 100f) },
                    new CombatEvent(CombatEventKind.CastStarted, HelperId + 3UL, AidResoundingCrack, 14_360L, 3, 5UL) { EffectPositionYalms = center }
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

            AssertHazard(AidBurntStrikeLightning, HazardKind.Rect, 8.0f, 80f, 5f);
            AssertHazard(AidBurnout, HazardKind.Rect, 9.7f, 80f, 10f);
            AssertHazard(AidShineBlade, HazardKind.Circle, 3.0f, 6f);
            AssertHazard(AidBrightfireLarge, HazardKind.Circle, 8.0f, 10f);
            AssertHazard(AidResoundingCrack, HazardKind.Cone, 5.0f, 40f, 2.356f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BlastburnAndSerpentKnockbacks_EmitCorrectModes_AndClearOnFinish()
    {
        using var loaded = LoadE11NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            // Fire Burnt Strike follow-up Blastburn (22061): 10y split L/R knockback.
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, OidBoss, center, facingRad: 0f, isCasting: true, castActionId: AidBlastburn, castRemainingMs: 10_000L, castTotalMs: 10_000L, castLocation: center)
            };

            Step(
                module, tracker, sink, 70_670L, ref frameIdx, new Vector2(94f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidBlastburn, 70_670L, 3, 1UL) { EffectPositionYalms = center }]);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidBlastburn, sink.Knockbacks[0].ActionId);
            Assert.True(sink.Knockbacks[0].IsSplitLeftRight);
            Assert.Equal(10f, sink.Knockbacks[0].DistanceYalms, 2);

            var leftDir = KnockbackPreImage.ResolveSplitLeftRightDirection(sink.Knockbacks[0].OriginXZ, sink.Knockbacks[0].DirectionRad, new Vector2(94f, 100f));
            var rightDir = KnockbackPreImage.ResolveSplitLeftRightDirection(sink.Knockbacks[0].OriginXZ, sink.Knockbacks[0].DirectionRad, new Vector2(106f, 100f));
            Assert.True(leftDir.X < -0.99f && MathF.Abs(leftDir.Y) < 0.01f);
            Assert.True(rightDir.X > 0.99f && MathF.Abs(rightDir.Y) < 0.01f);

            entities[1] = MakeNpc(HelperId, OidBoss, center);
            Step(
                module, tracker, sink, 80_700L, ref frameIdx, new Vector2(85f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, HelperId, AidBlastburn, 80_700L, 3, 2UL)]);
            Assert.Equal(0, sink.Knockbacks.Length);

            // Clone Blastburn (22084) from Shifting Sky image.
            var clonePos = new Vector3(86f, 0f, 86f);
            entities[1] = MakeNpc(HelperId, OidImage, clonePos, facingRad: MathF.PI * 0.25f, isCasting: true, castActionId: AidBlastburnClone, castRemainingMs: 10_000L, castTotalMs: 10_000L, castLocation: clonePos);
            Step(
                module, tracker, sink, 180_250L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidBlastburnClone, 180_250L, 3, 3UL) { EffectPositionYalms = clonePos }]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidBlastburnClone, sink.Knockbacks[0].ActionId);
            Assert.True(sink.Knockbacks[0].IsSplitLeftRight);

            // Demi-Gukumatz radial knockback (22091, 15y conservative).
            entities[1] = MakeNpc(HelperId, OidDemiGukumatz, center, isCasting: true, castActionId: AidSerpentKnockback, castRemainingMs: 4_000L, castTotalMs: 4_000L, castLocation: center);
            Step(
                module, tracker, sink, 163_450L, ref frameIdx, new Vector2(102f, 100f), entities,
                [
                    new CombatEvent(CombatEventKind.CastCancelled, HelperId, AidBlastburnClone, 163_440L, 3, 4UL),
                    new CombatEvent(CombatEventKind.CastStarted, HelperId, AidSerpentKnockback, 163_450L, 3, 5UL) { EffectPositionYalms = center }
                ]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidSerpentKnockback, sink.Knockbacks[0].ActionId);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(15f, sink.Knockbacks[0].DistanceYalms, 2);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 168_000L, ref frameIdx, new Vector2(100f, 100f), [entities[0]], []);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Headmarkers100_101_138_EmitStackAndSpreads_WithHysteresisAndEventCastClear()
    {
        using var loaded = LoadE11NScript(out var tempDir);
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

            // HM 100 (Sin Flame stack, 8.5s) -> stackConfirmationSec = 0.2f hysteresis.
            Step(
                module, tracker, sink, 98_770L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconSinFlameStack, 98_770L, 4, 1UL, TargetObjectId: AllyId)],
                party);
            Assert.True(sink.HasGoal);
            Assert.Equal(new Vector2(106f, 100f), sink.Goal.TargetPosition);

            Step(module, tracker, sink, 99_050L, ref frameIdx, new Vector2(100f, 100f), entities, [], party);
            Assert.True(sink.Goal.IsPartyStack);

            Step(
                module, tracker, sink, 107_000L, ref frameIdx, new Vector2(106f, 100f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidSinFlame, 107_000L, 3, 2UL, TargetObjectId: AllyId)],
                party);
            Assert.False(sink.HasGoal);

            // HM 138 (Burn Mark tankbuster explosion, 10y, 5.5s) clears on 22095.
            var hm138Sec = Step(
                module, tracker, sink, 74_250L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconBurnMark, 74_250L, 4, 3UL, TargetObjectId: AllyId)],
                party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(10f, sink.Hazards[0].Param1, 2);
            Assert.Equal(5.5f, sink.Hazards[0].EndSec - hm138Sec, 1);

            Step(
                module, tracker, sink, 79_350L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidBurnMark, 79_350L, 3, 4UL, TargetObjectId: AllyId)],
                party);
            Assert.Equal(0, sink.Hazards.Length);

            // HM 101 (Sinsight spread, 6y, 8.5s) clears on 22071.
            var hm101Sec = Step(
                module, tracker, sink, 245_970L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconSinsightSpread, 245_970L, 4, 5UL, TargetObjectId: AllyId)],
                party);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(6f, sink.Hazards[0].Param1, 2);
            Assert.Equal(8.5f, sink.Hazards[0].EndSec - hm101Sec, 1);

            Step(
                module, tracker, sink, 254_060L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidSinsight, 254_060L, 3, 6UL, TargetObjectId: AllyId)],
                party);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CombatHints_EmitTankBusterRaidwideAndMitigation()
    {
        using var loaded = LoadE11NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var center = new Vector3(100f, 0f, 100f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidPowderMark, castRemainingMs: 5_000L, castTotalMs: 5_000L)
            };

            Step(
                module, tracker, sink, 60_520L, ref frameIdx, new Vector2(100f, 104f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPowderMark, 60_520L, 3, 1UL, TargetObjectId: LocalPlayerId)]);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.Equal(5.0f, sink.NextTankBusterInSec.Value, 1);
            Assert.NotEqual((byte)0, sink.TankBusterPlayersMask);

            entities[0] = MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidBurnishedGlory, castRemainingMs: 5_000L, castTotalMs: 5_000L);
            Step(
                module, tracker, sink, 83_830L, ref frameIdx, new Vector2(100f, 104f), entities,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidPowderMark, 65_500L, 3, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidBurnishedGlory, 83_830L, 3, 3UL)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(AidBurnishedGlory, sink.KnownRaidwideActionIds.ToArray());

            entities[0] = MakeNpc(BossEntityId, OidBoss, center, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f, isCasting: true, castActionId: AidPrismaticDeception, castRemainingMs: 6_000L, castTotalMs: 6_000L);
            Step(
                module, tracker, sink, 263_520L, ref frameIdx, new Vector2(100f, 104f), entities,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidBurnishedGlory, 88_800L, 3, 4UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPrismaticDeception, 263_520L, 3, 5UL)
                ]);
            Assert.NotNull(sink.NextMitigationInSec);
            Assert.Equal(6.0f, sink.NextMitigationInSec.Value, 1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
