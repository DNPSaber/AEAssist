using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for The Dancing Plague Normal (t01titania, Territory 845).
/// Covers three-bucket ownership, strict isolation from Ex1 Titania (T858) IDs,
/// fixed Gentle Breeze half-width (2.0f) and duration (2.5s), Frost Rune (6.0s), Phantom Rune Donut (60/5, 5.0s),
/// Flame Hammer stack (HM 62, 6.0f / 5.5s), Uplift spread (6.0f), Divination Rune TB (HM 230),
/// Puck's Rebuke knockback (10y), and ResetRun cleanup.
/// </summary>
public sealed class T01TitaniaMechanicsTests
{
    private const uint TerritoryT01 = 845u;
    private const uint OidBoss = 0x27EDu;

    private const uint AidPeasebombShell = 15668u;
    private const uint AidFrostRune = 15694u;
    private const uint AidBeingMortal = 15697u;
    private const uint AidPeasebombResolve = 15698u;
    private const uint AidHardSwipe = 15699u;
    private const uint AidPummel = 15700u;
    private const uint AidLeafstormFast = 15701u;
    private const uint AidPucksCaprice = 15702u;
    private const uint AidPucksBreath = 15703u;
    private const uint AidPucksRebukeCircle = 15704u;
    private const uint AidPucksRebukeKb = 15705u;
    private const uint AidExplosionRaidwide = 15706u;
    private const uint AidDivinationRune = 15707u;
    private const uint AidBrightSabbath = 15708u;
    private const uint AidPhantomRuneOut = 15709u;
    private const uint AidPhantomRuneIn = 15710u;
    private const uint AidPeasebombLarge = 15789u;
    private const uint AidLeafstormSlow = 15875u;
    private const uint AidGentleBreeze = 16259u;
    private const uint AidUplift = 16927u;
    private const uint AidFlameHammer = 17267u;

    // Ex1 Titania (T858) blacklist IDs that must never enter T01 ownership.
    private const uint AidEx1FlameHammer = 15688u;
    private const uint AidEx1DivinationRune = 15690u;
    private const uint AidEx1PhantomIn = 15693u;
    private const uint AidEx1GentleBreeze = 16258u;
    private const uint AidEx1Uplift = 16926u;

    private const uint IconStack = 62u;
    private const uint IconDivinationTb = 230u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong AddEntityId = 0x40000201UL;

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

    private static EncounterScriptLoadResult LoadT01Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t01_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t01titania", "scripts", "T01titaniaEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t01titania script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.Dancer,
        Level: 73,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 80_000u,
        MaxHp: 80_000u,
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
        float hitboxRadius = 3f,
        bool isTargetable = true,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        Vector2? tankPosXZ = null)
    {
        var tankPos = tankPosXZ ?? new Vector2(100f, 92f);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT01, frameIdx++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Dancer, 73, 80_000u, 80_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.RangedDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, TankAllyId, JobId.Paladin, 73, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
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
    public void RegisterOwnedIds_CoversT01BucketsAndExcludesEx1()
    {
        using var loaded = LoadT01Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 106f),
                [MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), hitboxRadius: 4f)], []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var actions = sink.EngineOwnedActionIds.ToArray();
            var icons = sink.EngineOwnedHeadmarkerIds.ToArray();

            Assert.Contains(AidPeasebombShell, actions);
            Assert.Contains(AidFrostRune, actions);
            Assert.Contains(AidBeingMortal, actions);
            Assert.Contains(AidPeasebombResolve, actions);
            Assert.Contains(AidHardSwipe, actions);
            Assert.Contains(AidPummel, actions);
            Assert.Contains(AidLeafstormFast, actions);
            Assert.Contains(AidPucksCaprice, actions);
            Assert.Contains(AidPucksBreath, actions);
            Assert.Contains(AidPucksRebukeCircle, actions);
            Assert.Contains(AidPucksRebukeKb, actions);
            Assert.Contains(AidExplosionRaidwide, actions);
            Assert.Contains(AidDivinationRune, actions);
            Assert.Contains(AidBrightSabbath, actions);
            Assert.Contains(AidPhantomRuneOut, actions);
            Assert.Contains(AidPhantomRuneIn, actions);
            Assert.Contains(AidPeasebombLarge, actions);
            Assert.Contains(AidLeafstormSlow, actions);
            Assert.Contains(AidGentleBreeze, actions);
            Assert.Contains(AidUplift, actions);
            Assert.Contains(AidFlameHammer, actions);

            Assert.Contains(IconStack, icons);
            Assert.Contains(IconDivinationTb, icons);
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);

            // Ex1 Titania IDs must never appear.
            Assert.DoesNotContain(AidEx1FlameHammer, actions);
            Assert.DoesNotContain(AidEx1DivinationRune, actions);
            Assert.DoesNotContain(AidEx1PhantomIn, actions);
            Assert.DoesNotContain(AidEx1GentleBreeze, actions);
            Assert.DoesNotContain(AidEx1Uplift, actions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void GentleBreeze_FrostRune_AndPhantomDonut_UseExactLuminaGeometryAndDurations()
    {
        using var loaded = LoadT01Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Gentle Breeze (16259u): fixed half-width 2.0f and 2.5s duration.
            var addEntities = new EntitySnapshot[]
            {
                MakeNpc(AddEntityId, 0x27F0u, new Vector3(100f, 0f, 82f), hitboxRadius: 2f,
                    isCasting: true, castActionId: AidGentleBreeze, castRemainingMs: 2_500L, castTotalMs: 2_500L,
                    castLocation: new Vector3(100f, 0f, 82f))
            };
            var nowBreeze = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(108f, 100f), addEntities,
                [new CombatEvent(CombatEventKind.CastStarted, AddEntityId, AidGentleBreeze, 10_000L, 3, 1UL)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(60f, sink.Hazards[0].Param1);
            Assert.Equal(2f, sink.Hazards[0].Param2);
            Assert.Equal(AidGentleBreeze, sink.HazardMeta[0].ActionId);
            Assert.InRange(sink.Hazards[0].EndSec - nowBreeze, 2.3f, 2.7f);
            Assert.True(sink.Hazards[0].StartSec >= sink.Hazards[0].EndSec - 0.4f);

            // Frost Rune (15694u): 6.0s duration.
            var bossFrost = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), hitboxRadius: 4f,
                    isCasting: true, castActionId: AidFrostRune, castRemainingMs: 6_000L, castTotalMs: 6_000L,
                    castLocation: new Vector3(100f, 0f, 100f))
            };
            var nowFrost = Step(module, tracker, sink, 15_000L, ref frameIdx, new Vector2(108f, 100f), bossFrost,
                [
                    new CombatEvent(CombatEventKind.CastFinished, AddEntityId, AidGentleBreeze, 12_500L, 3, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidFrostRune, 15_000L, 3, 3UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(10f, sink.Hazards[0].Param1);
            Assert.InRange(sink.Hazards[0].EndSec - nowFrost, 5.8f, 6.2f);

            // Phantom Rune In (15710u): Donut 60/5, 5.0s duration.
            var bossDonut = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), hitboxRadius: 4f,
                    isCasting: true, castActionId: AidPhantomRuneIn, castRemainingMs: 5_000L, castTotalMs: 5_000L,
                    castLocation: new Vector3(100f, 0f, 100f))
            };
            var nowDonut = Step(module, tracker, sink, 25_000L, ref frameIdx, new Vector2(100f, 100f), bossDonut,
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidFrostRune, 21_000L, 3, 4UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPhantomRuneIn, 25_000L, 3, 5UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(60f, sink.Hazards[0].Param1);
            Assert.Equal(5f, sink.Hazards[0].Param2);
            Assert.InRange(sink.Hazards[0].EndSec - nowDonut, 4.8f, 5.2f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FlameHammerStack_AndUpliftSpread_UseVerified6yRadiusAndTiming()
    {
        using var loaded = LoadT01Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), hitboxRadius: 4f)
            };

            // Flame Hammer (HM 62 -> 17267u): 6y * 0.8 = 4.8f stack radius, survives past old 3.0s expiry.
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 106f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, TankAllyId, IconStack, 10_000L, 4, 1UL, TargetObjectId: TankAllyId)]);
            Assert.True(sink.HasGoal);
            Assert.InRange(sink.Goal.MaxRangeYalms, 4.7f, 4.9f);

            // Still active at +4.5s (would have expired under old durationSec=3.0f).
            Step(module, tracker, sink, 14_500L, ref frameIdx, new Vector2(100f, 106f), entities, []);
            Assert.True(sink.HasGoal);

            // Clears on ActionEffect(17267u).
            Step(module, tracker, sink, 15_300L, ref frameIdx, new Vector2(100f, 106f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidFlameHammer, 15_300L, 3, 2UL, TargetObjectId: TankAllyId)]);
            Assert.False(sink.HasGoal);

            // Uplift spread (16927u): 6y + 0.5y hitbox = 6.5f (fixed from 8.0f).
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 106f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidUplift, 20_000L, 3, 3UL, TargetObjectId: TankAllyId)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6.5f, sink.Hazards[0].Param1);
            Assert.Equal(AidUplift, sink.HazardMeta[0].ActionId);

            Step(module, tracker, sink, 25_000L, ref frameIdx, new Vector2(100f, 106f), entities,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidUplift, 25_000L, 3, 4UL, TargetObjectId: TankAllyId)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DivinationRune_EmitsTankBusterConeAndHint_AndRebukeKnockbackClears()
    {
        using var loaded = LoadT01Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), hitboxRadius: 4f,
                    isCasting: true, castActionId: AidDivinationRune, castRemainingMs: 4_000L, castTotalMs: 4_000L)
            };
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 108f), entities,
                [
                    new CombatEvent(CombatEventKind.Headmarker, TankAllyId, IconDivinationTb, 10_000L, 4, 1UL, TargetObjectId: TankAllyId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDivinationRune, 10_000L, 3, 2UL, TargetObjectId: TankAllyId)
                ],
                tankPosXZ: new Vector2(100f, 92f));

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(60f, sink.Hazards[0].Param1);
            Assert.Equal(AidDivinationRune, sink.HazardMeta[0].ActionId);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.True(float.IsFinite(sink.NextTankBusterInSec.Value));

            // Clear TB on ActionEffect.
            var idle = new EntitySnapshot[] { MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), hitboxRadius: 4f) };
            Step(module, tracker, sink, 14_000L, ref frameIdx, new Vector2(100f, 108f), idle,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidDivinationRune, 14_000L, 3, 3UL, TargetObjectId: TankAllyId)],
                tankPosXZ: new Vector2(100f, 92f));
            Assert.Equal(0, sink.Hazards.Length);

            // Puck's Rebuke radial knockback (10y) + ResetRun cleanup.
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 108f),
                [MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), hitboxRadius: 4f,
                    isCasting: true, castActionId: AidPucksRebukeKb, castRemainingMs: 5_000L, castTotalMs: 5_000L)],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPucksRebukeKb, 20_000L, 3, 4UL)]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(10f, sink.Knockbacks[0].DistanceYalms);

            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 20_500L, ref frameIdx, new Vector2(100f, 108f), idle, []);
            Assert.Equal(0, sink.Knockbacks.Length);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void RaidwideHints_IncludeExplosion15706AndBrightSabbath()
    {
        using var loaded = LoadT01Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, new Vector3(100f, 0f, 100f), hitboxRadius: 4f,
                    isCasting: true, castActionId: AidExplosionRaidwide, castRemainingMs: 4_000L, castTotalMs: 4_000L)
            };
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 108f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidExplosionRaidwide, 10_000L, 3, 1UL)]);

            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));
            Assert.Contains(AidExplosionRaidwide, sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
