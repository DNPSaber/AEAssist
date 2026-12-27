using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 回归测试：高 <c>SampledAtMs</c>（战斗重置后）下声明式机制时钟纪元与宿主协调器对齐，
/// 以及 5s 长读条不被默认 <c>durationSec=4</c> 提前过期，确保避险求解与全屏/击退提示生效。
/// </summary>
public sealed class BossAvoidanceEpochRegressionTests
{
    private const uint OrigenicsTerritoryId = 1208u;
    private const uint HerpekarisPoisonActionId = 38518u;
    private const uint HerpekarisRaidwideActionId = 36519u;
    private const ulong BossObjectId = 1073762114UL;
    private const ulong HelperObjectId = 1073762146UL;
    private static readonly Vector3 PlayerBoss1Pos = new(-87.75f, -120f, -181.13f);
    private static readonly Vector3 Boss1Pos = new(-88.0f, -120f, -185.0f);

    [Fact]
    public void DeclarativeBossHazardAtHighSampledAtMsTriggersTakeoverAndPersistsThroughFiveSecondCast()
    {
        using var rig = new OrigenicsRig();

        // Simulate prior trash combat followed by combat end to trigger ResetRun() and re-anchor EncounterWorldTracker.
        rig.Step(400_000L, PlayerBoss1Pos, inCombat: true, entities: [TrashEnemy()]);
        rig.Step(410_000L, PlayerBoss1Pos, inCombat: false, entities: []);

        // Engage Boss 1 (d051herpekaris) inside arena bounds.
        rig.Step(430_821L, PlayerBoss1Pos, inCombat: true, entities: [BossEnemy()]);
        Assert.Equal("d05origenics", rig.Host.ActiveDutyKey);
        Assert.True(rig.Coordinator.IsBossEngaged);

        // At t = 455.845s, helper casts 38518 (JSON durationSec=4, real live cast=5000ms) centered on player.
        var castStarted = new CombatEvent(
            CombatEventKind.CastStarted,
            HelperObjectId,
            HerpekarisPoisonActionId,
            ObservedAtMs: 455_845L,
            SourceOrdinal: 1,
            SourceSequence: 322UL);
        rig.Step(
            455_845L,
            PlayerBoss1Pos,
            inCombat: true,
            entities: [BossEnemy(), HelperCaster(HerpekarisPoisonActionId, isCasting: true, remainingMs: 5_000L, totalMs: 5_000L)],
            events: [castStarted]);

        Span<HazardPrimitive> resolved = new HazardPrimitive[16];
        var resolvedCount = rig.Coordinator.CopyResolvedHazardPrimitives(resolved);
        Assert.True(resolvedCount >= 1);
        Assert.InRange(resolved[0].EndSec, 460.7f, 461.0f);
        Assert.True(rig.Coordinator.GetSolveStats().LastResult.NeedsMove);
        Assert.True(rig.Coordinator.LastTakeoverActive);
        Assert.Equal(MechanicsTakeoverReason.HazardAvoidance, rig.Coordinator.LastTakeoverReason);
        Assert.True(rig.Coordinator.LatestMicroRequest.IsActive);

        // At t + 4.5s (460.345s, past the JSON default durationSec=4), caster is still casting (500ms left).
        rig.Step(
            460_345L,
            PlayerBoss1Pos,
            inCombat: true,
            entities: [BossEnemy(), HelperCaster(HerpekarisPoisonActionId, isCasting: true, remainingMs: 500L, totalMs: 5_000L)]);

        var lateResolvedCount = rig.Coordinator.CopyResolvedHazardPrimitives(resolved);
        Assert.True(lateResolvedCount >= 1);
        Assert.True(rig.Coordinator.LastTakeoverActive);
        Assert.Equal(MechanicsTakeoverReason.HazardAvoidance, rig.Coordinator.LastTakeoverReason);
        Assert.True(rig.Coordinator.LatestMicroRequest.IsActive);

        // CastFinished clears the hazard cleanly.
        var castFinished = new CombatEvent(
            CombatEventKind.CastFinished,
            HelperObjectId,
            HerpekarisPoisonActionId,
            ObservedAtMs: 460_845L,
            SourceOrdinal: 1,
            SourceSequence: 353UL);
        rig.Step(
            460_845L,
            PlayerBoss1Pos,
            inCombat: true,
            entities: [BossEnemy(), HelperCaster(0u, isCasting: false, remainingMs: 0L, totalMs: 0L)],
            events: [castFinished]);

        Assert.Equal(0, rig.Coordinator.CopyResolvedHazardPrimitives(resolved));
    }

    [Fact]
    public void DeclarativeRaidwideHintAtHighSampledAtMsPublishesFutureRaidwideAtMs()
    {
        using var rig = new OrigenicsRig();

        rig.Step(400_000L, PlayerBoss1Pos, inCombat: true, entities: [TrashEnemy()]);
        rig.Step(410_000L, PlayerBoss1Pos, inCombat: false, entities: []);
        rig.Step(430_821L, PlayerBoss1Pos, inCombat: true, entities: [BossEnemy()]);

        var raidwideCast = new CombatEvent(
            CombatEventKind.CastStarted,
            BossObjectId,
            HerpekarisRaidwideActionId,
            ObservedAtMs: 437_035L,
            SourceOrdinal: 1,
            SourceSequence: 242UL,
            TargetObjectId: BossObjectId);
        rig.Step(
            437_035L,
            PlayerBoss1Pos,
            inCombat: true,
            entities: [BossEnemy(castActionId: HerpekarisRaidwideActionId, isCasting: true, remainingMs: 4_900L, totalMs: 4_900L)],
            events: [raidwideCast]);

        var raidwideAtMs = rig.Hints.LatestOutput.RaidwideAtMs;
        Assert.NotNull(raidwideAtMs);
        Assert.InRange(raidwideAtMs.Value, 441_500L, 442_500L);
    }

    [Fact]
    public void EncounterMechanicSinkShiftsAllEncounterEpochTimestampsWithoutDoubleShifting()
    {
        const float coordinatorNowSec = 455.845f;
        const float worldNowSec = 25.024f;
        const float offsetSec = coordinatorNowSec - worldNowSec;

        var sink = new EncounterMechanicSink();
        sink.BeginFrame(coordinatorNowSec);
        sink.SetEncounterTimeOffset(offsetSec);

        // 1. Direct hazard (including rotating MotionRefSec and ActionEffectConfirmedAtSec).
        sink.SubmitHazard(HazardSpec.Cone(
            Vector2.Zero,
            facingRad: 0f,
            radiusYalms: 10f,
            halfAngleRad: 0.5f,
            startSec: worldNowSec + 1.0f,
            endSec: worldNowSec + 4.0f,
            id: 11u,
            isRotating: true,
            angularVelocityRadPerSec: 0.5f,
            motionRefSec: worldNowSec));

        // 2. SlotAssignmentSpec.ResolveAtSec.
        sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = 21u,
            StageIndex = 0,
            SlotCount = 1,
            ResolveAtSec = worldNowSec + 3.5f,
            AllowedPartyMask = PartyBitMask.All8
        });

        // 3. CoupledBandSpec (must shift ONCE, not double-shift internal hazard).
        sink.SubmitCoupledBand(new CoupledBandSpec
        {
            RuleId = 31u,
            Kind = CoupledBandKind.PairDistanceBand,
            PartnerEntityId = 42UL,
            AnchorXZ = new Vector2(3f, 0f),
            MinDistanceYalms = 3f,
            MaxDistanceYalms = 10f,
            ExclusionRadiusYalms = 1f,
            StartSec = worldNowSec,
            EndSec = worldNowSec + 4.0f,
            Weight = 2f
        });

        // 4. CloneProjectionSpec.ResolveAtSec.
        sink.SubmitCloneProjection(new CloneProjectionSpec
        {
            CloneEntityId = 500UL,
            SourceEntityId = 100UL,
            OriginXZ = new Vector2(-4f, 4f),
            Shape = HazardShape.Circle,
            Param1 = 5f,
            ResolveAtSec = worldNowSec + 3.0f
        });

        // 5. DebuffWaveSpec.ResolveAtSec.
        sink.SubmitDebuffWave(new DebuffWaveSpec
        {
            WaveId = 41u,
            StatusId = 999u,
            AffectedPartyMask = PartyBitMask.FromSlot(0),
            TargetXZ = new Vector2(6f, 0f),
            RadiusYalms = 4.5f,
            ResolveAtSec = worldNowSec + 4.2f,
            RequiresSpread = true
        });

        // 6. TrailingWaveSpec.FirstHitAtSec (must NOT be discarded as expired).
        sink.SubmitTrailingWave(new TrailingWaveSpec
        {
            WaveId = 51u,
            OriginXZ = new Vector2(0f, 5f),
            DirectionXZ = Vector2.UnitX,
            RadiusYalms = 3f,
            StepDistanceYalms = 3f,
            IntervalSec = 1.0f,
            FirstHitAtSec = worldNowSec + 1.0f,
            RemainingSteps = 2
        });

        // 7. KinematicsSpec (Knockback EndSec -> positive NextKnockbackInSec).
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.Knockback,
            OriginXZ = Vector2.Zero,
            DistanceYalms = 10f,
            StartSec = worldNowSec,
            EndSec = worldNowSec + 3.0f,
            IsRadial = true,
            ImmuneCanNegate = true,
            TargetPartyMask = PartyBitMask.All8
        });

        // 8. CombatHintSpec (Raidwide + TankBuster TriggerAtSec -> positive lead times).
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.Raidwide,
            TriggerAtSec = worldNowSec + 4.0f,
            TargetPartyMask = PartyBitMask.All8,
            HintCode = "raidwide"
        });
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.TankBuster,
            TriggerAtSec = worldNowSec + 2.5f,
            TargetPartyMask = PartyBitMask.FromSlot(0),
            HintCode = "tank_buster"
        });

        // 9. RadarMarkerSpec (timed shifted; persistent 0f stays 0f).
        sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 1u, ExpiresAtSec = worldNowSec + 5.0f, Label = "timed" });
        sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 2u, ExpiresAtSec = 0f, Label = "perm" });

        // Assertions: every timestamp aligned to coordinatorNowSec (~455.845f) without double-shifting.
        Assert.Equal(6, sink.Hazards.Length);
        Assert.InRange(sink.Hazards[0].StartSec, coordinatorNowSec + 0.99f, coordinatorNowSec + 1.01f);
        Assert.InRange(sink.Hazards[0].EndSec, coordinatorNowSec + 3.99f, coordinatorNowSec + 4.01f);
        Assert.InRange(sink.Hazards[0].MotionRefSec, coordinatorNowSec - 0.01f, coordinatorNowSec + 0.01f);
        Assert.InRange(sink.Hazards[1].EndSec, coordinatorNowSec + 3.99f, coordinatorNowSec + 4.01f);
        Assert.InRange(sink.Hazards[2].EndSec, coordinatorNowSec + 2.99f, coordinatorNowSec + 3.01f);
        Assert.InRange(sink.Hazards[3].EndSec, coordinatorNowSec + 4.19f, coordinatorNowSec + 4.21f);
        Assert.InRange(sink.Hazards[4].EndSec, coordinatorNowSec + 1.14f, coordinatorNowSec + 1.16f);
        Assert.InRange(sink.Hazards[5].EndSec, coordinatorNowSec + 2.14f, coordinatorNowSec + 2.16f);

        Assert.Equal(1, sink.SlotAssignments.Length);
        Assert.InRange(sink.SlotAssignments[0].ResolveAtSec, coordinatorNowSec + 3.49f, coordinatorNowSec + 3.51f);

        Assert.NotNull(sink.NextKnockbackInSec);
        Assert.InRange(sink.NextKnockbackInSec.Value, 2.99f, 3.01f);
        Assert.InRange(sink.Knockbacks[0].EndSec, coordinatorNowSec + 2.99f, coordinatorNowSec + 3.01f);

        Assert.NotNull(sink.NextRaidwideInSec);
        Assert.InRange(sink.NextRaidwideInSec.Value, 3.99f, 4.01f);
        Assert.NotNull(sink.NextTankBusterInSec);
        Assert.InRange(sink.NextTankBusterInSec.Value, 2.49f, 2.51f);

        Assert.Equal(2, sink.RadarMarkers.Length);
        Assert.InRange(sink.RadarMarkers[0].ExpiresAtSec, coordinatorNowSec + 4.99f, coordinatorNowSec + 5.01f);
        Assert.Equal(0f, sink.RadarMarkers[1].ExpiresAtSec);

        // Non-finite offset guards to 0f and BeginFrame resets offset to 0f.
        sink.SetEncounterTimeOffset(float.NaN);
        sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 5f, 10f, 14f, id: 99u));
        Assert.Equal(14f, sink.Hazards[^1].EndSec);

        sink.BeginFrame(500f);
        sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 5f, 500f, 504f, id: 100u));
        Assert.Equal(504f, sink.Hazards[0].EndSec);
    }

    private static EntitySnapshot TrashEnemy() => new()
    {
        ObjectId = 200UL,
        DataId = 200u,
        Category = CombatEntityCategory.Hostile,
        PositionYalms = new Vector3(-170f, -504f, 75f),
        HitboxRadiusYalms = 1f,
        IsHostile = true,
        IsDead = false,
        IsTargetable = true,
        InCombat = true,
        IsBoss = false
    };

    private static EntitySnapshot BossEnemy(
        uint castActionId = 0u,
        bool isCasting = false,
        long remainingMs = 0L,
        long totalMs = 0L) => new()
    {
        ObjectId = BossObjectId,
        DataId = 16773u,
        Category = CombatEntityCategory.Hostile,
        PositionYalms = Boss1Pos,
        HitboxRadiusYalms = 3f,
        IsHostile = true,
        IsDead = false,
        IsTargetable = true,
        InCombat = true,
        IsBoss = true,
        IsCasting = isCasting,
        CastActionId = castActionId,
        CastRemainingMs = remainingMs,
        CastTotalMs = totalMs
    };

    private static EntitySnapshot HelperCaster(
        uint castActionId,
        bool isCasting,
        long remainingMs,
        long totalMs) => new()
    {
        ObjectId = HelperObjectId,
        DataId = 16774u,
        Category = CombatEntityCategory.Friendly,
        ObjectKind = EntityObjectKind.BattleNpc,
        PositionYalms = PlayerBoss1Pos,
        HitboxRadiusYalms = 0.5f,
        IsHostile = false,
        IsDead = false,
        IsTargetable = false,
        InCombat = true,
        IsBoss = false,
        IsCasting = isCasting,
        CastActionId = castActionId,
        CastRemainingMs = remainingMs,
        CastTotalMs = totalMs
    };

    private static string FindDutiesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
            dir = dir.Parent;
        return Path.Combine(Assert.IsType<DirectoryInfo>(dir).FullName, "data", "packs", "_official", "duties");
    }

    private sealed class OrigenicsRig : IDisposable
    {
        private readonly string _scriptCacheDir;

        public OrigenicsRig()
        {
            Config = new Configuration();
            Config.Mechanics.Enabled = true;
            Config.Mechanics.ControlMovement = true;
            Config.Mechanics.Radar.Enabled = true;
            Config.Mechanics.Radar.ShowWorld3DOverlay = true;
            Config.Mechanics.AsyncSolverEnabled = false;
            Config.Mechanics.CustomDutiesDirectory = FindDutiesDirectory();
            _scriptCacheDir = Path.Combine(Path.GetTempPath(), "ae4-origenics-cache-" + Guid.NewGuid().ToString("N"));
            var clock = new ZeroClock();
            Host = new EncounterHost(Config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
            Host.PrewarmTerritoryForReplay(OrigenicsTerritoryId, TimeSpan.FromSeconds(30));
            Hints = new MechanicsWorldHintsChannel();
            Coordinator = new MechanicsCoordinator(
                Config,
                Host,
                new AutoHazardSensor(data: new AEAssist4.Simulator.Mocks.MockMemApiData()),
                new MechanicsSolveDispatcher(Config, clock),
                Hints,
                new MechanicsUnplannedHitTracker());
        }

        public Configuration Config { get; }
        public EncounterHost Host { get; }
        public MechanicsWorldHintsChannel Hints { get; }
        public MechanicsCoordinator Coordinator { get; }

        public void Step(
            long sampledAtMs,
            Vector3 playerPos,
            bool inCombat,
            EntitySnapshot[] entities,
            CombatEvent[]? events = null)
        {
            var batch = events is { Length: > 0 }
                ? new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), events)
                : default;
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader { SampledAtMs = sampledAtMs, TerritoryId = OrigenicsTerritoryId, RuntimeSessionId = 1UL },
                Encounter = new EncounterSnapshot { TerritoryId = OrigenicsTerritoryId },
                Player = new PlayerSnapshot
                {
                    ObjectId = 268637223UL,
                    PositionYalms = playerPos,
                    InCombat = inCombat,
                    Role = JobRole.MagicDps,
                    IsCasting = false
                },
                Entities = entities,
                Events = batch
            };
            Coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        }

        public void Dispose()
        {
            Coordinator.Dispose();
            Host.Dispose();
            try
            {
                if (Directory.Exists(_scriptCacheDir))
                    Directory.Delete(_scriptCacheDir, recursive: true);
            }
            catch
            {
                // 忽略临时脚本缓存目录清理时的延迟释放。
            }
        }
    }

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }
}
