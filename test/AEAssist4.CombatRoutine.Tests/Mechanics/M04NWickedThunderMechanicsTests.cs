using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for AAC Light-heavyweight M4 Normal (m04nwickedthunder, Territory 1231).
/// Covers three-bucket ownership, headmarker alignment (161/316/345/471), Stampeding Thunder (40x30y + 5 ticks),
/// Charged Cannon sustained laser (40x10y), and keeping Omen-telegraphed Sidewise Spark/Explosions on AutoHazardSensor.
/// </summary>
public sealed class M04NWickedThunderMechanicsTests
{
    private const uint TerritoryM4N = 1231u;
    private const uint BossDataId = 0x4263u;    // 16995 Wicked Thunder (Normal)
    private const uint HelperDataId = 17769u;

    private const uint AidWrathOfZeus = 37575u;
    private const uint AidWickedJolt = 37576u;
    private const uint AidWickedBoltShell = 37570u;
    private const uint AidWickedBoltHit = 37571u;
    private const uint AidSoulLeapStack = 37569u;
    private const uint AidLightningStorm = 37573u;
    private const uint AidWickedFire = 37574u;
    private const uint AidBewitchingFlightShell = 36326u;
    private const uint AidBewitchingFlightShellB = 36324u;
    private const uint AidBewitchingFlightLine = 37560u;
    private const uint AidStampedingShell = 35334u;
    private const uint AidStampedingCast = 36150u;
    private const uint AidStampedingTick = 35335u;
    private const uint AidThreefoldBlastA = 37549u;
    private const uint AidThreefoldBlastB = 37552u;
    private const uint AidFourfoldBlastA = 39759u;
    private const uint AidFourfoldBlastB = 39765u;
    private const uint AidFivefoldBlastA = 39766u;
    private const uint AidFivefoldBlastB = 39767u;
    private const uint AidWickedCannonA = 20032u;
    private const uint AidWickedCannonB = 37550u;
    private const uint AidWickedCannonC = 37551u;
    private const uint AidWickedCannonD = 39852u;
    private const uint AidWickedCannonE = 39870u;
    private const uint AidChargedCannonA = 37553u;
    private const uint AidChargedCannonTick = 37555u;

    private const uint SidCannonDirection = 2970u;
    private const ushort CannonParamNorth = 723;
    private const ushort CannonParamSouth = 724;

    // Omen-telegraphed actions intentionally left to AutoHazardSensor.
    private const uint AidSidewiseSpark = 37564u;
    private const uint AidBewitchingExplosion = 37561u;

    private const uint IconSoulLeap = 161u;
    private const uint IconWickedBolt = 316u;
    private const uint IconLightningStorm = 345u;
    private const uint IconWickedJolt = 471u;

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

    private static EncounterScriptLoadResult LoadM4NScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m04n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "m04nwickedthunder", "scripts", "M04nwickedthunderEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"m04nwickedthunder script compile failed: {loaded.ErrorSummary}");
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
        Level: 100,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 200_000u,
        MaxHp: 200_000u,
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
        Vector3? castLocation = null,
        float facingRad = 0f) => new(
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
        PartyMemberSnapshot[]? party = null,
        StatusSnapshot[]? statuses = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryM4N, frameIndex++),
            Player = MakePlayer(playerXZ),
            Entities = entities,
            Party = party ?? new PartyMemberSnapshot[]
            {
                new(0, LocalPlayerId, JobId.Paladin, 100, 200_000u, 200_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                }
            },
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void RegisterOwnedIds_CoversHeadmarkersAndNoOmenActions_LeavesOmenConesToAutoSensor()
    {
        using var loaded = LoadM4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            EntitySnapshot[] entities =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 92f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f)
            ];
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 100f), entities, []);

            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
            Assert.Equal(20f, sink.ArenaBounds.Param2);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();

            Assert.Contains(AidWrathOfZeus, ownedActions);
            Assert.Contains(AidWickedJolt, ownedActions);
            Assert.Contains(AidWickedBoltShell, ownedActions);
            Assert.Contains(AidWickedBoltHit, ownedActions);
            Assert.Contains(AidSoulLeapStack, ownedActions);
            Assert.Contains(AidLightningStorm, ownedActions);
            Assert.Contains(AidWickedFire, ownedActions);
            Assert.Contains(AidBewitchingFlightShell, ownedActions);
            Assert.Contains(AidBewitchingFlightShellB, ownedActions);
            Assert.Contains(AidBewitchingFlightLine, ownedActions);
            Assert.Contains(AidStampedingShell, ownedActions);
            Assert.Contains(AidStampedingCast, ownedActions);
            Assert.Contains(AidStampedingTick, ownedActions);
            Assert.Contains(AidThreefoldBlastA, ownedActions);
            Assert.Contains(AidThreefoldBlastB, ownedActions);
            Assert.Contains(AidFourfoldBlastA, ownedActions);
            Assert.Contains(AidFourfoldBlastB, ownedActions);
            Assert.Contains(AidFivefoldBlastA, ownedActions);
            Assert.Contains(AidFivefoldBlastB, ownedActions);
            Assert.Contains(AidWickedCannonA, ownedActions);
            Assert.Contains(AidWickedCannonB, ownedActions);
            Assert.Contains(AidWickedCannonC, ownedActions);
            Assert.Contains(AidWickedCannonD, ownedActions);
            Assert.Contains(AidWickedCannonE, ownedActions);
            Assert.Contains(AidChargedCannonTick, ownedActions);

            Assert.Contains(IconSoulLeap, ownedIcons);
            Assert.Contains(IconWickedBolt, ownedIcons);
            Assert.Contains(IconLightningStorm, ownedIcons);
            Assert.Contains(IconWickedJolt, ownedIcons);

            // Omen-telegraphed Sidewise Spark and Bewitching explosions remain owned by AutoHazardSensor.
            Assert.DoesNotContain(AidSidewiseSpark, ownedActions);
            Assert.DoesNotContain(AidBewitchingExplosion, ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void StampedingThunder_EmitsDelayedCastAndClearsAfterFifthTick()
    {
        using var loaded = LoadM4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var beamOrigin = new Vector3(105f, 0f, 80f);
            EntitySnapshot[] entities =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 80f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, HelperDataId, beamOrigin, isCasting: true, castActionId: AidStampedingCast, castRemainingMs: 7_000L, castTotalMs: 7_000L, castLocation: beamOrigin)
            ];
            var t0 = Step(module, tracker, sink, 79_500L, ref frameIdx, new Vector2(85f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, HelperId, AidStampedingCast, 79_500L, 3, 1UL)]);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(AidStampedingCast, sink.Hazards[0].ActionId);
            // Tick #1 arrives ~0.22s after 36150 starts, so StartSec must warn immediately (not wait until endSec - 0.35s).
            Assert.True(sink.Hazards[0].StartSec <= t0 + 0.5f);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(105f, 100f)) < 0f);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(85f, 100f)) > 0f);

            // All 5 ticks keep the 40x30y hazard active so CombatApproach never walks back onto the doomed floor before 36150 finishes.
            var idle = new[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 80f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, HelperDataId, beamOrigin)
            };
            for (var i = 1; i <= 5; i++)
            {
                Step(module, tracker, sink, 79_800L + i * 1_000L, ref frameIdx, new Vector2(85f, 100f), idle,
                    [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidStampedingTick, 79_800L + i * 1_000L, 3, (ulong)(1 + i))]);
                Assert.Equal(1, sink.Hazards.Length);
                Assert.Equal(AidStampedingTick, sink.Hazards[0].ActionId);
            }
            // Finishing 36150 clears the beam hazard and collapses the East 3/4, shrinking the arena to the West 10y strip (x in [80, 90]).
            Step(module, tracker, sink, 86_500L, ref frameIdx, new Vector2(85f, 100f), idle,
                [new CombatEvent(CombatEventKind.CastFinished, HelperId, AidStampedingCast, 86_500L, 3, 7UL)]);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(new Vector2(85f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(5f, sink.ArenaBounds.Param1);

            // MapEffect 0x00400004 restores the full 40x40y arena.
            Step(module, tracker, sink, 133_000L, ref frameIdx, new Vector2(85f, 100f), idle,
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00400004u, 133_000L, 0, 8UL, AuxiliaryValue: 0u)]);
            Assert.Equal(new Vector2(100f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(20f, sink.ArenaBounds.Param1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ChargedCannonTick_EmitsRaidwideHintAndDoesNotEmitDodgeableHazard()
    {
        using var loaded = LoadM4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            var origin = new Vector3(115f, 0f, 80f);
            EntitySnapshot[] entities =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(115f, 0f, 80f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f,
                    isCasting: true, castActionId: AidChargedCannonA, castRemainingMs: 4_700L, castTotalMs: 4_700L),
                MakeNpc(HelperId, HelperDataId, origin)
            ];
            Step(module, tracker, sink, 224_800L, ref frameIdx, new Vector2(115f, 100f), entities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidChargedCannonA, 224_800L, 3, 1UL)]);
            Assert.Contains(sink.KnownRaidwideActionIds.ToArray(), id => id == AidChargedCannonA);

            // 37555 covers 100% of the remaining 10y strip and must be owned without emitting a cliff-pushing dodgeable Rect.
            // Verify ticks #1 (+0.6s), #5 (+4.6s), and #10 (+9.6s) after 37553 finishes remain classified as known raidwide.
            var idleBoss = new[]
            {
                MakeNpc(BossEntityId, BossDataId, new Vector3(115f, 0f, 80f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(HelperId, HelperDataId, origin)
            };
            Step(module, tracker, sink, 229_800L, ref frameIdx, new Vector2(115f, 100f), idleBoss,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidChargedCannonA, 229_800L, 3, 2UL)]);
            Assert.Contains(sink.KnownRaidwideActionIds.ToArray(), id => id == AidChargedCannonTick);

            long[] tickOffsetsMs = [600L, 4_600L, 9_600L];
            for (var i = 0; i < tickOffsetsMs.Length; i++)
            {
                Step(module, tracker, sink, 229_800L + tickOffsetsMs[i], ref frameIdx, new Vector2(115f, 100f), idleBoss,
                    [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidChargedCannonTick, 229_800L + tickOffsetsMs[i], 3, (ulong)(3 + i)) { EffectPositionYalms = origin }]);
                Assert.Equal(0, sink.Hazards.Length);
                Assert.Contains(AidChargedCannonTick, sink.EngineOwnedActionIds.ToArray());
                Assert.Contains(sink.KnownRaidwideActionIds.ToArray(), id => id == AidChargedCannonTick);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Headmarkers_WickedBolt5HitsAndLightningStormSpread_HandleSemanticsCleanly()
    {
        using var loaded = LoadM4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var allyPos = new Vector2(108f, 100f);

            EntitySnapshot[] entities =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f), CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 5f),
                MakeNpc(AllyId, 0u, new Vector3(allyPos.X, 0f, allyPos.Y), CombatEntityCategory.PartyMember, isTargetable: true)
            ];
            PartyMemberSnapshot[] party2 =
            [
                new(0, LocalPlayerId, JobId.Paladin, 100, 200_000u, 200_000u, 10_000u, 10_000u, false) { Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 100f) },
                new(1, AllyId, JobId.WhiteMage, 100, 150_000u, 150_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = new Vector3(allyPos.X, 0f, allyPos.Y) }
            ];

            // Wicked Bolt (Icon 316): must stay active across hits 1..4 and clear after hit 5.
            Step(module, tracker, sink, 136_100L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.Headmarker, AllyId, IconWickedBolt, 136_100L, 4, 1UL, TargetObjectId: AllyId)],
                party: party2);
            Assert.True(sink.HasGoal);
            for (var hit = 1; hit <= 4; hit++)
            {
                Step(module, tracker, sink, 141_300L + (hit - 1) * 1_000L, ref frameIdx, new Vector2(100f, 100f), entities,
                    [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidWickedBoltHit, 141_300L + (hit - 1) * 1_000L, 3, (ulong)(1 + hit), TargetObjectId: AllyId)],
                    party: party2);
                Assert.True(sink.HasGoal);
            }
            Step(module, tracker, sink, 145_300L, ref frameIdx, new Vector2(100f, 100f), entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidWickedBoltHit, 145_300L, 3, 6UL, TargetObjectId: AllyId)],
                party: party2);
            Assert.False(sink.HasGoal);

            // Lightning Storm (37573) + Icon 345 on ally: single 5y spread circle attributed to 37573.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 308_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.Headmarker, AllyId, IconLightningStorm, 308_000L, 4, 7UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidLightningStorm, 308_010L, 3, 8UL, TargetObjectId: AllyId)
            ], party: party2);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            // SpreadFromCastComponent defaults includePlayerHitbox: true (5f + 0.5f player hitbox = 5.5f).
            Assert.Equal(5.5f, sink.Hazards[0].Param1);
            Assert.Equal(AidLightningStorm, sink.Hazards[0].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MultiFoldBlast_ThreefoldEastStrip_GuidesSolverAcrossMidline()
    {
        using var loaded = LoadM4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var solver = new HybridAvoidanceSolver();
            var workspace = new SolverWorkspace();
            var frameIdx = 1UL;
            ulong seq = 1UL;

            var bossPos = new Vector3(114.977f, 0f, 99.992f);
            EntitySnapshot[] idleEast =
            [
                MakeNpc(BossEntityId, BossDataId, bossPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.9f),
                MakeNpc(HelperId, HelperDataId, new Vector3(115f, 0f, 100f))
            ];
            EntitySnapshot[] castingEast =
            [
                MakeNpc(BossEntityId, BossDataId, bossPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.9f,
                    isCasting: true, castActionId: AidThreefoldBlastB, castRemainingMs: 10_700L, castTotalMs: 10_700L),
                MakeNpc(HelperId, HelperDataId, new Vector3(115f, 0f, 100f))
            ];

            // Collapse floor to the East 10y strip (x in [110, 120], z in [80, 120]).
            Step(module, tracker, sink, 86_534L, ref frameIdx, new Vector2(115f, 108f), idleEast,
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00200010u, 86_534L, 0, seq++, AuxiliaryValue: 0u)]);
            Assert.Equal(new Vector2(115f, 100f), sink.ArenaBounds.Center);
            Assert.Equal(5f, sink.ArenaBounds.Param1);

            // Fight 1: CastStarted 37552 followed by Status 2970: 724 (S) -> 723 (N) -> 724 (S).
            Step(module, tracker, sink, 90_634L, ref frameIdx, new Vector2(115f, 108f), castingEast,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidThreefoldBlastB, 90_634L, 3, seq++)]);

            Step(module, tracker, sink, 92_601L, ref frameIdx, new Vector2(115f, 108f), castingEast,
                [new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidCannonDirection, 92_601L, 0, seq++, TargetObjectId: BossEntityId, AuxiliaryValue: 255u)],
                statuses: [new StatusSnapshot(BossEntityId, SidCannonDirection, 0UL, 1_966L, 255) { ExtraParam = CannonParamSouth }]);
            Step(module, tracker, sink, 95_134L, ref frameIdx, new Vector2(115f, 108f), castingEast,
                [new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidCannonDirection, 95_134L, 0, seq++, TargetObjectId: BossEntityId, AuxiliaryValue: 255u)],
                statuses: [new StatusSnapshot(BossEntityId, SidCannonDirection, 0UL, 1_966L, 255) { ExtraParam = CannonParamNorth }]);
            Step(module, tracker, sink, 97_701L, ref frameIdx, new Vector2(115f, 108f), castingEast,
                [new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidCannonDirection, 97_701L, 0, seq++, TargetObjectId: BossEntityId, AuxiliaryValue: 255u)],
                statuses: [new StatusSnapshot(BossEntityId, SidCannonDirection, 0UL, 1_966L, 255) { ExtraParam = CannonParamSouth }]);

            // CastFinished 37552 -> Shot 0 (south, Z >= 100 unsafe) active + Shot 1 (north, Z <= 100 unsafe) future.
            var t0 = Step(module, tracker, sink, 101_634L, ref frameIdx, new Vector2(115f, 108f), idleEast,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidThreefoldBlastB, 101_634L, 3, seq++)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidWickedCannonA, sink.Hazards[0].ActionId);
            Assert.Equal(1, sink.FutureHazards.Length);
            Assert.Equal(AidWickedCannonD, sink.FutureHazards[0].ActionId);

            var domain = WalkableDomain.FromArena(sink.ArenaBounds);
            var player0 = SolverPlayerState.Standing(new Vector2(115f, 108f), 6f);
            var solve0 = solver.Solve(
                workspace, in domain, sink.Hazards, HardConstraintBuffer.Empty, CombatValueField.None,
                in player0, t0, SolverConfig.Default, sink.FutureHazards);
            Assert.True(solve0.TargetPoint.Y < 100f, $"Expected north safe target (<100), got {solve0.TargetPoint}");
            Assert.True(solve0.TargetPoint.Y > 90f, $"Expected future-wave lookahead near midline (>90), got {solve0.TargetPoint}");

            // Shot 0 resolves (20032) -> Shot 1 (north, Z <= 100 unsafe) active + Shot 2 (south) future.
            var t1 = Step(module, tracker, sink, 102_084L, ref frameIdx, new Vector2(115f, 97f), idleEast,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidWickedCannonA, 102_084L, 3, seq++) { EffectPositionYalms = new Vector3(115f, 0f, 100f) }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidWickedCannonD, sink.Hazards[0].ActionId);
            Assert.Equal(1, sink.FutureHazards.Length);
            Assert.Equal(AidWickedCannonB, sink.FutureHazards[0].ActionId);

            var player1 = SolverPlayerState.Standing(new Vector2(115f, 97f), 6f);
            var solve1 = solver.Solve(
                workspace, in domain, sink.Hazards, HardConstraintBuffer.Empty, CombatValueField.None,
                in player1, t1, SolverConfig.Default, sink.FutureHazards);
            Assert.True(solve1.TargetPoint.Y > 100f, $"Expected south safe target (>100), got {solve1.TargetPoint}");

            // Shot 1 resolves (39852) -> Shot 2 (south, Z >= 100 unsafe) active, no future.
            var t2 = Step(module, tracker, sink, 103_518L, ref frameIdx, new Vector2(115f, 103f), idleEast,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidWickedCannonD, 103_518L, 3, seq++)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidWickedCannonB, sink.Hazards[0].ActionId);
            Assert.Equal(0, sink.FutureHazards.Length);

            var player2 = SolverPlayerState.Standing(new Vector2(115f, 103f), 6f);
            var solve2 = solver.Solve(
                workspace, in domain, sink.Hazards, HardConstraintBuffer.Empty, CombatValueField.None,
                in player2, t2, SolverConfig.Default, sink.FutureHazards);
            Assert.True(solve2.TargetPoint.Y < 100f, $"Expected north safe target (<100), got {solve2.TargetPoint}");

            // Shot 2 resolves (37550) -> all cleared.
            Step(module, tracker, sink, 105_385L, ref frameIdx, new Vector2(115f, 97f), idleEast,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidWickedCannonB, 105_385L, 3, seq++)]);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.FutureHazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void MultiFoldBlast_FourfoldWestStripAndFivefold_HandlesSameSideRepeatsAndDedupe()
    {
        using var loaded = LoadM4NScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            ulong seq = 1UL;

            var bossPos = new Vector3(84.977f, 0f, 99.992f);
            EntitySnapshot[] idleWest =
            [
                MakeNpc(BossEntityId, BossDataId, bossPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.9f),
                MakeNpc(HelperId, HelperDataId, new Vector3(85f, 0f, 100f))
            ];
            EntitySnapshot[] castingFourfold =
            [
                MakeNpc(BossEntityId, BossDataId, bossPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.9f,
                    isCasting: true, castActionId: AidFourfoldBlastA, castRemainingMs: 13_200L, castTotalMs: 13_200L),
                MakeNpc(HelperId, HelperDataId, new Vector3(85f, 0f, 100f))
            ];

            // Collapse floor to the West 10y strip (x in [80, 90], z in [80, 120]).
            Step(module, tracker, sink, 86_461L, ref frameIdx, new Vector2(85f, 105f), idleWest,
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 86_461L, 0, seq++, AuxiliaryValue: 0u)]);

            // Fight 3: Fourfold 39759 with same-side repeat (723 N -> 724 S -> 724 S -> 723 N).
            Step(module, tracker, sink, 108_412L, ref frameIdx, new Vector2(85f, 105f), castingFourfold,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidFourfoldBlastA, 108_412L, 3, seq++)]);

            ushort[] fourfoldParams = [CannonParamNorth, CannonParamSouth, CannonParamSouth, CannonParamNorth];
            long[] fourfoldTimes = [110_329L, 112_829L, 115_398L, 117_928L];
            for (var i = 0; i < fourfoldParams.Length; i++)
            {
                Step(module, tracker, sink, fourfoldTimes[i], ref frameIdx, new Vector2(85f, 105f), castingFourfold,
                    [new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidCannonDirection, fourfoldTimes[i], 0, seq++, TargetObjectId: BossEntityId, AuxiliaryValue: 255u)],
                    statuses: [new StatusSnapshot(BossEntityId, SidCannonDirection, 0UL, 1_966L, 255) { ExtraParam = fourfoldParams[i] }]);
            }

            Step(module, tracker, sink, 121_912L, ref frameIdx, new Vector2(85f, 105f), idleWest,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidFourfoldBlastA, 121_912L, 3, seq++)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(85f, 95f)) < 0f);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(85f, 105f)) > 0f);

            // Slightly late resolve (+0.3s past predicted CastFinished + 0.45s = 122_362ms): hazard must remain alive.
            Step(module, tracker, sink, 122_662L, ref frameIdx, new Vector2(85f, 105f), idleWest, []);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidWickedCannonA, sink.Hazards[0].ActionId);

            // Two rapid ActionEffect packets on the same shot (0.16s apart) must pop only once.
            Step(module, tracker, sink, 122_700L, ref frameIdx, new Vector2(85f, 95f), idleWest,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidWickedCannonA, 122_700L, 3, seq++) { EffectPositionYalms = new Vector3(85f, 0f, 100f) }]);
            Step(module, tracker, sink, 122_860L, ref frameIdx, new Vector2(85f, 95f), idleWest,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidWickedCannonA, 122_860L, 3, seq++) { EffectPositionYalms = new Vector3(85f, 0f, 100f) }]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidWickedCannonE, sink.Hazards[0].ActionId);
            Assert.Equal(1, sink.FutureHazards.Length);
            Assert.Equal(AidWickedCannonE, sink.FutureHazards[0].ActionId);

            // Advance shots 1 (S) -> 2 (S) -> 3 (N) -> cleared.
            Step(module, tracker, sink, 124_140L, ref frameIdx, new Vector2(85f, 95f), idleWest,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidWickedCannonE, 124_140L, 3, seq++)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidWickedCannonE, sink.Hazards[0].ActionId);
            Assert.Equal(AidWickedCannonC, sink.FutureHazards[0].ActionId);

            Step(module, tracker, sink, 125_980L, ref frameIdx, new Vector2(85f, 105f), idleWest,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidWickedCannonE, 125_980L, 3, seq++)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(AidWickedCannonC, sink.Hazards[0].ActionId);
            Assert.Equal(0, sink.FutureHazards.Length);

            Step(module, tracker, sink, 127_820L, ref frameIdx, new Vector2(85f, 105f), idleWest,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidWickedCannonC, 127_820L, 3, seq++)]);
            Assert.Equal(0, sink.Hazards.Length);

            // Fivefold 39766 (N -> S -> N -> S -> N) + CastCancelled cleanup.
            EntitySnapshot[] castingFivefold =
            [
                MakeNpc(BossEntityId, BossDataId, bossPos, CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 4.9f,
                    isCasting: true, castActionId: AidFivefoldBlastA, castRemainingMs: 15_700L, castTotalMs: 15_700L),
                MakeNpc(HelperId, HelperDataId, new Vector3(85f, 0f, 100f))
            ];
            Step(module, tracker, sink, 200_000L, ref frameIdx, new Vector2(85f, 105f), castingFivefold,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidFivefoldBlastA, 200_000L, 3, seq++)]);
            ushort[] fivefoldParams = [CannonParamNorth, CannonParamSouth, CannonParamNorth, CannonParamSouth, CannonParamNorth];
            for (var i = 0; i < fivefoldParams.Length; i++)
            {
                var ts = 202_000L + i * 2_500L;
                Step(module, tracker, sink, ts, ref frameIdx, new Vector2(85f, 105f), castingFivefold,
                    [new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidCannonDirection, ts, 0, seq++, TargetObjectId: BossEntityId, AuxiliaryValue: 255u)],
                    statuses: [new StatusSnapshot(BossEntityId, SidCannonDirection, 0UL, 1_966L, 255) { ExtraParam = fivefoldParams[i] }]);
            }
            Step(module, tracker, sink, 215_700L, ref frameIdx, new Vector2(85f, 105f), idleWest,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidFivefoldBlastA, 215_700L, 3, seq++)]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(1, sink.FutureHazards.Length);

            uint[] fivefoldResolves = [AidWickedCannonA, AidWickedCannonE, AidWickedCannonD, AidWickedCannonE];
            for (var i = 0; i < fivefoldResolves.Length; i++)
            {
                var ts = 216_150L + i * 1_840L;
                Step(module, tracker, sink, ts, ref frameIdx, new Vector2(85f, 100f), idleWest,
                    [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, fivefoldResolves[i], ts, 3, seq++)]);
                Assert.Equal(1, sink.Hazards.Length);
            }
            Assert.Equal(AidWickedCannonC, sink.Hazards[0].ActionId);
            Assert.Equal(0, sink.FutureHazards.Length);
            Step(module, tracker, sink, 223_510L, ref frameIdx, new Vector2(85f, 100f), idleWest,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidWickedCannonC, 223_510L, 3, seq++)]);
            Assert.Equal(0, sink.Hazards.Length);

            // CastCancelled resets queued shots.
            Step(module, tracker, sink, 240_000L, ref frameIdx, new Vector2(85f, 105f), castingFivefold,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidFivefoldBlastB, 240_000L, 3, seq++)]);
            Step(module, tracker, sink, 242_000L, ref frameIdx, new Vector2(85f, 105f), castingFivefold,
                [new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidCannonDirection, 242_000L, 0, seq++, TargetObjectId: BossEntityId, AuxiliaryValue: 255u)],
                statuses: [new StatusSnapshot(BossEntityId, SidCannonDirection, 0UL, 1_966L, 255) { ExtraParam = CannonParamSouth }]);
            Assert.Equal(1, sink.Hazards.Length);
            Step(module, tracker, sink, 243_000L, ref frameIdx, new Vector2(85f, 105f), idleWest,
                [new CombatEvent(CombatEventKind.CastCancelled, BossEntityId, AidFivefoldBlastB, 243_000L, 3, seq++)]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
