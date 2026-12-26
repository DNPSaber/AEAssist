using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>T1295 实战复盘回归测试：软目标不污染硬约束、BLM 以太步归属与队友择优、以太步落点视界与排队读条保护。</summary>
public sealed class T1295SolverAndCastBreakRegressionTests
{
    private const ulong PlayerId = 1UL;
    private const ulong BossId = 100UL;
    private const uint BlmAetherialManipId = 155u;
    private const uint TestCircleAoeActionId = 44611u;

    [Fact]
    public void SoftPointAnchorGoal_DoesNotPolluteHardConstraintsOrTriggerHardMobility()
    {
        var config = CreateMechanicsConfig();
        var host = new EncounterHost(config);
        var sensor = new AutoHazardSensor(data: new TestAoeDataStub());
        var hintsChannel = new MechanicsWorldHintsChannel();
        var unplanned = new MechanicsUnplannedHitTracker();
        using var dispatcher = new MechanicsSolveDispatcher(config, new ZeroClock());
        using var coordinator = new MechanicsCoordinator(config, host, sensor, dispatcher, hintsChannel, unplanned);

        var sink = coordinator.Perception.Sink;
        var bossPos = new Vector2(100f, 78f);
        var playerPos = new Vector2(100.54f, 98.68f); // r=20.68y > 20.25y 硬安全边界

        sink.BeginFrame(nowSec: 355.4f);
        var circle = HazardSpec.Circle(bossPos, 20f, startSec: 355.45f, endSec: 355.8f, id: 45181u);
        sink.SubmitHazard(in circle);
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.PointAnchor,
            TargetXZ = bossPos,
            RadiusYalms = 15f,
            Weight = 2f,
            StartSec = 355.4f,
            EndSec = 355.8f,
            IsMandatory = false
        });

        var frame = MakeBlmFrame(
            nowMs: 355_400L,
            playerPos: playerPos,
            bossPos: bossPos,
            bossHitbox: 20f,
            party:
            [
                MakeAlly(2, 20UL, new Vector2(95.99f, 101.98f), JobRole.Healer)
            ]);

        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 18f, 15f);
        var perception = new PerceptionFrameSnapshot
        {
            NowSec = 355.4f,
            NowMs = 355_400L,
            PlayerPos3D = new Vector3(playerPos.X, 0f, playerPos.Y),
            PlayerXZ = playerPos,
            SelfFacingRad = 0f,
            InCombat = true,
            HasSprintStatus = false,
            Arena = arena,
            Domain = WalkableDomain.FromArena(arena),
            LocalPlayerSlot = 0
        };

        var objective = coordinator.ObjectiveBuilder.Build(
            in frame,
            coordinator.Perception,
            in perception,
            isCombatPaused: false,
            isCombatStopped: false,
            combatRoutineEnabled: true,
            mobilityLease: default);

        Assert.True(objective.HardConstraints.IsEmpty, "Non-mandatory PointAnchor soft goal must NOT be inserted into HardConstraintBuffer.");
        Assert.False(objective.GoalIsMandatory);
        Assert.True(float.IsPositiveInfinity(objective.GoalDeadlineSec), "Non-mandatory soft goal must NOT propagate a hard GoalDeadlineSec.");
        Assert.True(objective.EffectiveCombatValue.ValueZones.TryGetSoftDriftZone(out _), "Soft PointAnchor should be routed into SpatialValueZoneSet as SoftDrift.");
    }

    [Fact]
    public void BuildMobilityOptions_MarksUnleasedBlm155SurvivalOnly_AndPrefersCloserSafeAllyOverFarthest()
    {
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 25f, 25f);
        var domain = WalkableDomain.FromArena(arena);
        var playerPos = new Vector2(113f, 86f);
        var closerSafeAlly = new Vector2(106f, 92f); // ~9.2y
        var farthestSafeAlly = new Vector2(96f, 102f); // ~23.3y

        var frame = MakeBlmFrame(
            nowMs: 451_000L,
            playerPos: playerPos,
            bossPos: new Vector2(100f, 78f),
            bossHitbox: 20f,
            party:
            [
                MakeAlly(2, 20UL, closerSafeAlly, JobRole.Healer),
                MakeAlly(3, 30UL, farthestSafeAlly, JobRole.RangedDps)
            ]);

        // 1. 未授显式租约时：黑魔 155 与 7419 一致，仅在生存必选（IsSurvivalOnly）放行。
        var unleased = CombatObjectiveBuilder.BuildMobilityOptions(
            in frame,
            playerPos,
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            nowSec: 451.0f,
            safetyMargin: 0.25f,
            MobilityExecutionPolicy.Conservative,
            hasAvoidanceContext: true,
            lease: default,
            actions: null);

        Assert.True(unleased.Count >= 2, $"Expected multiple safe ally options for 155, got {unleased.Count}.");
        for (var i = 0; i < unleased.Count; i++)
        {
            if (unleased[i].ActionId == BlmAetherialManipId)
                Assert.True(unleased[i].IsSurvivalOnly, "Unleased BLM 155 must be IsSurvivalOnly on Host.");
        }
        Assert.Equal(20UL, unleased[0].TargetEntityId);

        // 2. 显式授予 MobilityLease(155u, Evade) 时：解除 IsSurvivalOnly 限制，并拒绝 <5y 短距队友。
        var shortAllyFrame = MakeBlmFrame(
            nowMs: 451_000L,
            playerPos: playerPos,
            bossPos: new Vector2(100f, 78f),
            bossHitbox: 20f,
            party:
            [
                MakeAlly(2, 21UL, playerPos + new Vector2(-3.0f, 0f), JobRole.Healer),
                MakeAlly(3, 22UL, closerSafeAlly, JobRole.RangedDps)
            ]);
        var lease = MobilityLease.Grant(BlmAetherialManipId, MobilityUsageFlags.Evade, 5_000, 450_000L);
        var leased = CombatObjectiveBuilder.BuildMobilityOptions(
            in shortAllyFrame,
            playerPos,
            in domain,
            ReadOnlySpan<HazardPrimitive>.Empty,
            nowSec: 451.0f,
            safetyMargin: 0.25f,
            MobilityExecutionPolicy.Conservative,
            hasAvoidanceContext: true,
            in lease,
            actions: null);

        Assert.Equal(1, leased.Count);
        Assert.False(leased[0].IsSurvivalOnly);
        Assert.Equal(22UL, leased[0].TargetEntityId);
    }

    [Fact]
    public void WorldHintsTeleportAlly_RejectsAllyInside3500msHazardAndSelectsSafeAlly()
    {
        var config = CreateMechanicsConfig();
        var host = new EncounterHost(config);
        var sensor = new AutoHazardSensor(data: new TestAoeDataStub());
        var hintsChannel = new MechanicsWorldHintsChannel();
        var unplanned = new MechanicsUnplannedHitTracker();
        using var dispatcher = new MechanicsSolveDispatcher(config, new ZeroClock());
        using var coordinator = new MechanicsCoordinator(config, host, sensor, dispatcher, hintsChannel, unplanned);

        // 复现 T1295 31.46s / 44.36s：3.5s 后结算的 12y 钢铁圈中心在 (10, 0)，玩家在 (8, 0) 朝西 (-3.25, 0) 逃生（walkDist≈11.25y）。
        // 队友 20 在 (0, 0) 仍处 3.5s AoE 内（距圆心 10y < 12y；旧 1.8s 落点视界会误判其安全且收益 +6.5y）；
        // 队友 30 在 (-4.5, 0) 真正安全（距圆心 14.5y > 12y）。修复后仅队友 20 存在时必须拒绝，两者并存时必须选择队友 30！
        EntitySnapshot bossCast = new(
            ObjectId: BossId,
            DataId: 18544u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(10f, 0f, 0f),
            HitboxRadiusYalms: 2.0f,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: true,
            CastActionId: TestCircleAoeActionId,
            CastRemainingMs: 3_500L,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: PlayerId);

        // 1. 仅存在身处 3.5s AoE 内的队友 20：必须拒绝推荐以太步。
        var unsafeOnlyFrame = MakeBlmFrame(
            nowMs: 1_000L,
            playerPos: new Vector2(8f, 0f),
            bossPos: new Vector2(10f, 0f),
            bossHitbox: 2f,
            party:
            [
                MakeAlly(1, PlayerId, new Vector2(8f, 0f), JobRole.MagicDps),
                MakeAlly(2, 20UL, new Vector2(0f, 0f), JobRole.Healer)
            ],
            extraEntities: [bossCast]);

        coordinator.OnCombatFrame(in unsafeOnlyFrame, isCombatPaused: false, isCombatStopped: false);
        var unsafeMob = hintsChannel.LatestOutput.WorldHints.CasterMobility;
        Assert.False(unsafeMob.IsTeleportLandingSafe, "Ally standing inside a 3.5s AoE must NOT be marked teleport-safe.");
        Assert.Equal(0UL, unsafeMob.RecommendedTeleportAllyObjectId);

        // 2. 同时存在安全队友 30 (-4.5, 0)：必须跳过不安全队友 20 并选择安全队友 30。
        var frame = MakeBlmFrame(
            nowMs: 1_100L,
            playerPos: new Vector2(8f, 0f),
            bossPos: new Vector2(10f, 0f),
            bossHitbox: 2f,
            party:
            [
                MakeAlly(1, PlayerId, new Vector2(8f, 0f), JobRole.MagicDps),
                MakeAlly(2, 20UL, new Vector2(0f, 0f), JobRole.Healer),
                MakeAlly(3, 30UL, new Vector2(-4.5f, 0f), JobRole.RangedDps)
            ],
            extraEntities: [bossCast]);

        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        var mob = hintsChannel.LatestOutput.WorldHints.CasterMobility;
        Assert.True(mob.IsAvailable);
        Assert.True(mob.IsTeleportLandingSafe);
        Assert.Equal(30UL, mob.RecommendedTeleportAllyObjectId);
        Assert.NotEqual(20UL, mob.RecommendedTeleportAllyObjectId);
    }

    [Fact]
    public void PendingQueuedHardcast_HoldsNonEmergencyMove_AndStillAllowsEmergencyBreak()
    {
        var config = CreateMechanicsConfig();
        var host = new EncounterHost(config);
        var sensor = new AutoHazardSensor(data: new TestAoeDataStub());
        var hintsChannel = new MechanicsWorldHintsChannel();
        var unplanned = new MechanicsUnplannedHitTracker();
        using var dispatcher = new MechanicsSolveDispatcher(config, new ZeroClock());
        using var coordinator = new MechanicsCoordinator(config, host, sensor, dispatcher, hintsChannel, unplanned);

        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var playerPos = new Vector2(113f, 86f);
        var frame = MakeBlmFrame(nowMs: 451_042L, playerPos: playerPos, bossPos: new Vector2(100f, 78f), bossHitbox: 20f, party: []);
        var perception = new PerceptionFrameSnapshot
        {
            NowSec = 451.042f,
            NowMs = 451_042L,
            PlayerPos3D = new Vector3(playerPos.X, 0f, playerPos.Y),
            PlayerXZ = playerPos,
            SelfFacingRad = 0f,
            InCombat = true,
            HasSprintStatus = false,
            Arena = arena,
            Domain = domain,
            LocalPlayerSlot = 0
        };

        // 模拟 450.899s 已在 FFXIV 450ms 排队窗提交的 1904ms 火4（将在 223ms 后起条，总剩余 2127ms），但 frame.Player.IsCasting 尚为 false。
        coordinator.ObjectiveBuilder.UpdateSchedulerRuntimeHints(
            sampledAtMs: 451_042L,
            hasPendingQueuedHardcast: true,
            pendingCastTotalMs: 1_904L,
            pendingCastRemainingMs: 2_127L,
            hasRecentMobilityAction: false);

        var objective = coordinator.ObjectiveBuilder.Build(
            in frame,
            coordinator.Perception,
            in perception,
            isCombatPaused: false,
            isCombatStopped: false,
            combatRoutineEnabled: true,
            mobilityLease: default);

        Assert.True(objective.PlayerState.IsCasting, "Pending queued hardcast must propagate to SolverPlayerState.IsCasting.");
        Assert.False(objective.PlayerState.SlidecastWindowActive, "Pending cast not yet started must NOT set SlidecastWindowActive.");
        Assert.InRange(objective.PlayerState.RemainingCastSec, 2.10f, 2.15f);

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.CasterTurret;
        var playerState = objective.PlayerState;

        // 1. 复现 451.042s 大十字月环（距判定 6.1s，步行 10.4y 需 1.73s，宽裕 3.9s >> castWait 1.68s）：保持 TurretHold 不抢步拉断读条！
        var generousDonut = HazardPrimitive.CreateDonut(new Vector2(100f, 100f), innerRadiusYalms: 9f, outerRadiusYalms: 60f, startSec: 457.2f, endSec: 457.55f, id: 44603u);
        var holdRes = solver.Solve(ws, in domain, [generousDonut], HardConstraintBuffer.Empty, CombatValueField.None, in playerState, nowSec: 451.042f, in cfg);
        Assert.Equal(CasterMovementRegime.TurretHold, holdRes.Regime);
        Assert.False(holdRes.MovePermittedNow);
        Assert.False(holdRes.MustInterruptCast);

        // 2. 紧迫致命圈（距判定 1.8s，步行 5.6y 需 0.93s，宽裕 0.42s < castWait 1.68s）：必须立即升级 EmergencyBreak 允许强断逃生（绝不 fail-open）！
        solver.ResetHysteresis();
        var urgentCircle = HazardPrimitive.CreateCircle(new Vector2(113f, 86f), radiusYalms: 5.5f, startSec: 452.842f, endSec: 453.2f, id: 45181u);
        var breakRes = solver.Solve(ws, in domain, [urgentCircle], HardConstraintBuffer.Empty, CombatValueField.None, in playerState, nowSec: 451.042f, in cfg);
        Assert.Equal(CasterMovementRegime.EmergencyBreak, breakRes.Regime);
        Assert.True(breakRes.MovePermittedNow);
        Assert.True(breakRes.MustInterruptCast);
    }

    private static Configuration CreateMechanicsConfig()
    {
        var cfg = new Configuration();
        cfg.Mechanics.Enabled = true;
        cfg.Mechanics.ControlMovement = true;
        cfg.Mechanics.AutoSprintEnabled = true;
        cfg.Mechanics.MobilityPolicy = MobilityExecutionPolicy.Conservative;
        cfg.Mechanics.Coop.SafetyMarginYalms = 0.25f;
        cfg.Mechanics.Coop.ExtraSafetyClearanceYalms = 1.0f;
        return cfg;
    }

    private static PartyMemberSnapshot MakeAlly(byte index, ulong id, Vector2 pos, JobRole role) => new(
        index,
        id,
        role == JobRole.Healer ? JobId.WhiteMage : (role == JobRole.MagicDps ? JobId.BlackMage : JobId.Bard),
        100,
        80_000u,
        80_000u,
        10_000u,
        10_000u,
        false)
    {
        Role = role,
        PositionYalms = new Vector3(pos.X, 0f, pos.Y),
        IsTargetable = true
    };

    private static CombatFrame MakeBlmFrame(
        long nowMs,
        Vector2 playerPos,
        Vector2 bossPos,
        float bossHitbox,
        PartyMemberSnapshot[] party,
        EntitySnapshot[]? extraEntities = null)
    {
        EntitySnapshot boss = new(
            ObjectId: BossId,
            DataId: 18544u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(bossPos.X, 0f, bossPos.Y),
            HitboxRadiusYalms: bossHitbox,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: PlayerId);

        var entities = extraEntities is { Length: > 0 } ? extraEntities : [boss];
        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, 1295u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 1295u, DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = new PlayerSnapshot(
                ObjectId: PlayerId,
                JobId: JobId.BlackMage,
                Level: 100,
                PositionYalms: new Vector3(playerPos.X, 0f, playerPos.Y),
                FacingRadians: 0f,
                CurrentHp: 100_000u,
                MaxHp: 100_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                InCombat: true,
                IsDead: false)
            {
                Role = JobRole.MagicDps
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Party = party,
            Entities = entities,
            ActionStates = new ActionStateSnapshot[]
            {
                new ActionStateSnapshot(
                    ActionKey: new ActionCatalogKey("aetherial-manipulation"),
                    Availability: Availability.Available,
                    CanonicalId: BlmAetherialManipId,
                    ResolvedId: BlmAetherialManipId,
                    IsUnlocked: true,
                    IsUsable: true,
                    CooldownDurationMs: 10_000L,
                    CooldownRemainingMs: 0L,
                    CurrentCharges: 1,
                    MaximumCharges: 1,
                    NextChargeRemainingMs: 0L,
                    CastTimeMs: 0L,
                    AnimationLockMs: 800L,
                    RecastGroup: 0,
                    RangeYalms: 25f,
                    TargetCompatibility: ActionTargetCompatibility.Friendly,
                    IsOffCooldown: true,
                    IsResourceSufficient: true)
            }
        };
    }

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class TestAoeDataStub : IMemApiData
    {
        public string? GetActionName(uint actionId) => null;
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];

        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }

        public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info)
        {
            if (actionId == TestCircleAoeActionId)
            {
                info = new ActionGeometryInfo(CastType: 2, EffectRange: 12, XAxisModifier: 0);
                return true;
            }
            info = default;
            return false;
        }
    }
}
