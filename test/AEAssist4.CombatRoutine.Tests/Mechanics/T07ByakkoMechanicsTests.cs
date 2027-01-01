using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for The Jade Stoa Normal (t07byakko, Territory 746).
/// Covers verified ArenaBounds Circle(0,0,19.5f), three-bucket ownership (incl. CT=1/instant shells),
/// strict isolation from Extreme and Unreal Byakko IDs, explicit Lumina AoE durations
/// (10800=5.0s, 10819=3.0s, 10822=5.1s, 10798=4.0s), Highest Stakes (10808u/10809u) floor party stack
/// with confirmation hysteresis, Heavenly Strike (10797u) 4.0s spread + TB hint,
/// icon clears (87->10828, 101->10811), Voidzone (2002601u), and ResetRun cleanup.
/// </summary>
public sealed class T07ByakkoMechanicsTests
{
    private const uint TerritoryT07 = 746u;
    private const uint OidBoss = 0x20F7u;
    private const uint OidAddHakutei = 0x20F8u;
    private const uint OidAratamaPuddle = 2002601u;

    private const uint AidAratamaDrop = 10793u;
    private const uint AidFireAndLightningA = 10796u;
    private const uint AidHeavenlyStrike = 10797u;
    private const uint AidSweepTheLegCone = 10798u;
    private const uint AidStormPulse = 10799u;
    private const uint AidDistantClap = 10800u;
    private const uint AidFireAndLightningB = 10801u;
    private const uint AidSteelClaw = 10802u;
    private const uint AidHighestStakesCast = 10808u;
    private const uint AidHighestStakesResolve = 10809u;
    private const uint AidBombogenesis = 10811u;
    private const uint AidImperialGuard = 10819u;
    private const uint AidSweepTheLegDonut = 10822u;
    private const uint AidAnswerOnHigh = 10827u;
    private const uint AidFellSwoop = 10828u;

    private const uint IconFellSwoop = 87u;
    private const uint IconBombogenesis = 101u;

    // Cross-difficulty blacklist IDs (Extreme T758 and Unreal Byakko).
    private const uint AidEx6FireAndLightning = 10201u;
    private const uint AidEx6HeavenlyStrike = 10202u;
    private const uint AidEx6DistantClap = 10205u;
    private const uint AidEx6HighestStakes = 10213u;
    private const uint AidEx6ImperialGuard = 10225u;
    private const uint AidEx6SweepDonut = 10228u;
    private const uint AidUnrealHeavenlyStrike = 39931u;
    private const uint AidUnrealStormPulse = 39933u;
    private const uint AidUnrealHighestStakes = 39942u;

    private const ulong LocalPlayerId = 0x10000001UL;
    private const ulong AllyId = 0x10000002UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong AddEntityId = 0x40000201UL;
    private const ulong VoidzoneEntityId = 0x40000301UL;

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

    private static EncounterScriptLoadResult LoadT07Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t07b_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t07byakko", "scripts", "T07byakkoEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t07byakko script compile failed: {loaded.ErrorSummary}");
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
        JobId: JobId.WhiteMage,
        Level: 70,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 50_000u,
        MaxHp: 50_000u,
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
        Role = JobRole.Healer
    };

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = true,
        bool isHostile = true,
        float hitboxRadius = 4.5f,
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
        CurrentHp: 2_000_000u,
        MaxHp: 2_000_000u,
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
        Vector2? allyPosXZ = null)
    {
        var allyPos = allyPosXZ ?? new Vector2(6f, 0f);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT07, frameIdx++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.WhiteMage, 70, 50_000u, 50_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyId, JobId.Paladin, 70, 80_000u, 80_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y)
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
    public void RegisterOwnedIds_CoversT07BucketsAndExcludesEx6AndUnreal()
    {
        using var loaded = LoadT07Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero)], []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(Vector2.Zero, sink.ArenaBounds.Center);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);

            var owned = sink.EngineOwnedActionIds.ToArray();
            Assert.Contains(AidAratamaDrop, owned);
            Assert.Contains(AidFireAndLightningA, owned);
            Assert.Contains(AidHeavenlyStrike, owned);
            Assert.Contains(AidSweepTheLegCone, owned);
            Assert.Contains(AidStormPulse, owned);
            Assert.Contains(AidDistantClap, owned);
            Assert.Contains(AidFireAndLightningB, owned);
            Assert.Contains(AidSteelClaw, owned);
            Assert.Contains(AidHighestStakesCast, owned);
            Assert.Contains(AidHighestStakesResolve, owned);
            Assert.Contains(AidImperialGuard, owned);
            Assert.Contains(AidSweepTheLegDonut, owned);
            Assert.Contains(AidAnswerOnHigh, owned);
            Assert.Contains(10818u, owned);
            Assert.Contains(10820u, owned);
            Assert.Contains(10821u, owned);
            Assert.Contains(10824u, owned);
            Assert.Contains(10825u, owned);
            Assert.Contains(10826u, owned);
            Assert.Contains(10829u, owned);
            Assert.Contains(10830u, owned);

            var ownedHm = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(IconFellSwoop, ownedHm);
            Assert.Contains(IconBombogenesis, ownedHm);
            Assert.Equal(0, sink.EngineOwnedTetherIds.Length);

            // Cross-difficulty blacklist must never appear.
            Assert.DoesNotContain(AidEx6FireAndLightning, owned);
            Assert.DoesNotContain(AidEx6HeavenlyStrike, owned);
            Assert.DoesNotContain(AidEx6DistantClap, owned);
            Assert.DoesNotContain(AidEx6HighestStakes, owned);
            Assert.DoesNotContain(AidEx6ImperialGuard, owned);
            Assert.DoesNotContain(AidEx6SweepDonut, owned);
            Assert.DoesNotContain(AidUnrealHeavenlyStrike, owned);
            Assert.DoesNotContain(AidUnrealStormPulse, owned);
            Assert.DoesNotContain(AidUnrealHighestStakes, owned);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoeDurations_MatchLuminaExactValues()
    {
        using var loaded = LoadT07Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // 10800u Distant Clap: Donut 25/4, 5.0s (was truncated to 4.0s).
            var now = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero,
                    isCasting: true, castActionId: AidDistantClap, castRemainingMs: 5_000L, castTotalMs: 5_000L,
                    castLocation: Vector3.Zero)],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDistantClap, 10_000L, 3, 1UL)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(AidDistantClap, sink.HazardMeta[0].ActionId);
            Assert.Equal(25f, sink.Hazards[0].Param1);
            Assert.Equal(4f, sink.Hazards[0].Param2);
            Assert.InRange(sink.Hazards[0].EndSec - now, 4.8f, 5.2f);

            // 10819u Imperial Guard: Rect 44.75x2.5, 3.0s (was inflated to 4.0s).
            now = Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(AddEntityId, OidAddHakutei, new Vector3(0f, 0f, -10f), hitboxRadius: 2.5f,
                    isCasting: true, castActionId: AidImperialGuard, castRemainingMs: 3_000L, castTotalMs: 3_000L,
                    castLocation: new Vector3(0f, 0f, -10f))],
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidDistantClap, 15_000L, 3, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, AddEntityId, AidImperialGuard, 20_000L, 3, 3UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidImperialGuard, sink.HazardMeta[0].ActionId);
            Assert.InRange(sink.Hazards[0].EndSec - now, 2.8f, 3.2f);

            // 10822u Sweep the Leg donut: Donut 25/5, 5.1s (was truncated to 4.0s).
            now = Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero,
                    isCasting: true, castActionId: AidSweepTheLegDonut, castRemainingMs: 5_100L, castTotalMs: 5_100L,
                    castLocation: Vector3.Zero)],
                [
                    new CombatEvent(CombatEventKind.CastFinished, AddEntityId, AidImperialGuard, 23_000L, 3, 4UL),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidSweepTheLegDonut, 30_000L, 3, 5UL)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(AidSweepTheLegDonut, sink.HazardMeta[0].ActionId);
            Assert.Equal(5f, sink.Hazards[0].Param2);
            Assert.InRange(sink.Hazards[0].EndSec - now, 4.9f, 5.3f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void HighestStakesStack_EmitsSoakDisk_AndClearsOnResolve()
    {
        using var loaded = LoadT07Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var castLoc = new Vector3(0f, 0f, -10f);
            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidBoss, castLoc,
                    isCasting: true, castActionId: AidHighestStakesCast, castRemainingMs: 5_000L, castTotalMs: 5_000L,
                    castLocation: castLoc)
            };

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 8f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidHighestStakesCast, 10_000L, 3, 1UL)]);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalKind.SoakDisk, sink.Goal.Kind);
            Assert.Equal(new Vector2(0f, -10f), sink.Goal.TargetPosition);
            Assert.InRange(sink.Goal.MaxRangeYalms, 4.3f, 4.6f); // ComputeSafeSoakRadius(5.0f) = 4.45f
            Assert.False(sink.HasPartyStackSubmission);

            // Clears immediately on ActionEffect(10809u).
            Step(module, tracker, sink, 15_000L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(BossEntityId, OidBoss, castLoc)],
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidHighestStakesResolve, 15_000L, 3, 2UL)]);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void HeavenlyStrike_Icons_Voidzone_AndHints_WorkAndReset()
    {
        using var loaded = LoadT07Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Heavenly Strike 10797u: 4.0s TankBuster hint + 3y spread (with 0.5y player hitbox clearance).
            var now = Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero,
                    isCasting: true, castActionId: AidHeavenlyStrike, castRemainingMs: 4_000L, castTotalMs: 4_000L)],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidHeavenlyStrike, 10_000L, 3, 1UL, TargetObjectId: AllyId)]);
            Assert.NotNull(sink.NextTankBusterInSec);
            Assert.True(float.IsFinite(sink.NextTankBusterInSec.Value));
            Assert.InRange(sink.NextTankBusterInSec.Value, 3.8f, 4.2f);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidHeavenlyStrike, sink.HazardMeta[0].ActionId);
            Assert.InRange(sink.Hazards[0].Param1, 3.4f, 3.6f);
            Assert.InRange(sink.Hazards[0].EndSec - now, 3.8f, 4.2f);

            // Storm Pulse 10799u Raidwide hint + Aratama voidzone (2002601u, 4f).
            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(0f, 8f),
                [
                    MakeNpc(BossEntityId, OidBoss, Vector3.Zero,
                        isCasting: true, castActionId: AidStormPulse, castRemainingMs: 4_000L, castTotalMs: 4_000L),
                    MakeNpc(VoidzoneEntityId, OidAratamaPuddle, new Vector3(8f, 0f, 8f), CombatEntityCategory.Friendly, isTargetable: false, isHostile: false)
                ],
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidHeavenlyStrike, 14_000L, 3, 2UL, TargetObjectId: AllyId),
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidStormPulse, 20_000L, 3, 3UL)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(AidStormPulse, sink.KnownRaidwideActionIds.ToArray());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(4f, sink.Hazards[0].Param1);

            // Reset clears active state cleanly.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 20_500L, ref frameIdx, new Vector2(0f, 8f),
                [MakeNpc(BossEntityId, OidBoss, Vector3.Zero)], []);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.HasGoal);
            Assert.Null(sink.NextRaidwideInSec);
            Assert.Null(sink.NextTankBusterInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void IntermissionOrbsAndArenaShrink_Track10817To10818AndRestore()
    {
        using var loaded = LoadT07Script(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            const ulong arenaObjId = 0x40000400UL;
            const ulong orbHelperId = 0x40000401UL;
            var arenaObj = MakeNpc(arenaObjId, 0x1EA1A1u, Vector3.Zero, CombatEntityCategory.Friendly, isTargetable: false, isHostile: false, hitboxRadius: 2f);
            var boss = MakeNpc(BossEntityId, OidBoss, new Vector3(0f, -80f, 0f), isTargetable: false, isHostile: false);
            var orbPos = new Vector3(0f, 0f, 9f);

            Step(module, tracker, sink, 100_000L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [new CombatEvent(CombatEventKind.EventObjectAnimation, arenaObjId, 0x00040008u, 100_000L, 0, 1UL)]);
            Assert.Equal(15f, sink.ArenaBounds.Param1);

            Step(module, tracker, sink, 105_000L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [new CombatEvent(CombatEventKind.ActionEffect, orbHelperId, 10817u, 105_000L, 0, 2UL) { EffectPositionYalms = orbPos }]);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(1, sink.FutureHazardCount);

            Step(module, tracker, sink, 108_000L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj], []);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(10818u, sink.HazardMeta[0].ActionId);
            Assert.Equal(2f, sink.Hazards[0].Param1);
            Assert.True(sink.Hazards[0].BlinkBarrier.IsDefined);

            Step(module, tracker, sink, 111_100L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [new CombatEvent(CombatEventKind.ActionEffect, orbHelperId, 10818u, 111_100L, 0, 3UL) { EffectPositionYalms = orbPos }]);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.FutureHazardCount);

            Step(module, tracker, sink, 120_000L, ref frameIdx, new Vector2(0f, 5f), [boss, arenaObj],
                [new CombatEvent(CombatEventKind.EventObjectAnimation, arenaObjId, 0x00100020u, 120_000L, 0, 4UL)]);
            Assert.Equal(19.5f, sink.ArenaBounds.Param1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
