using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 3D 场景引导宿主集成回归测试：覆盖防击退接管门控（含覆盖/过期/不可免疫/战士死斗 409 与 null 剩余时间）、
/// BuildResultFromPlan Stage-0 目标防劫持、同步/前瞻轨迹段一致性以及视觉快照紧迫度/读条预告/4 态击退引导项语义。
/// </summary>
public sealed class MechanicsSceneGuideHostTests
{
    private const ulong PlayerId = 1001UL;
    private const ulong AllyId = 1002UL;
    private const ulong BossId = 9001UL;

    [Fact]
    public void ShouldTakeOverMovementRespectsKnockbackImmunityDurationUnblockableAndPartyMask()
    {
        var stayResult = new SolverResult
        {
            NeedsMove = false,
            PlanNeedsMove = false,
            MovePermittedNow = true,
            Tier = SolveTier.L0Stay
        };
        var noGoal = GoalSpec.None();
        var kbImminentBlockable = new KinematicsSpec
        {
            Kind = KinematicsKind.Knockback,
            OriginXZ = Vector2.Zero,
            DistanceYalms = 15f,
            IsRadial = true,
            StartSec = 10.0f,
            EndSec = 12.0f,
            ImmuneCanNegate = true,
            TargetPartyMask = PartyBitMask.FromSlot(0)
        };
        var kbUnblockable = kbImminentBlockable with { ImmuneCanNegate = false };
        var kbOtherSlot = kbImminentBlockable with { TargetPartyMask = PartyBitMask.FromSlot(3) };

        // 1. 免疫 Buff 覆盖击退结算（4.0s >= 2.0s）：不应因击退触发接管。
        var coveredPlayer = new SolverPlayerState
        {
            Position = new Vector2(2f, 0f),
            HasObservedAntiKnockbackImmunity = true,
            AntiKnockbackImmunityRemainingSec = 4.0f
        };
        var coveredTakeover = MechanicsCoordinator.ShouldTakeOverMovement(
            controlMove: true,
            isTurretMode: false,
            in stayResult,
            in noGoal,
            goalIsMandatory: false,
            coveredPlayer.Position,
            in coveredPlayer,
            hasActiveHazardOrBranch: false,
            isUnboundedArena: false,
            lockedFacingRad: null,
            [kbImminentBlockable],
            nowSec: 10.0f,
            localPlayerSlot: 0,
            out var coveredReason);
        Assert.False(coveredTakeover);
        Assert.Equal(MechanicsTakeoverReason.None, coveredReason);

        // 2. 免疫 Buff 将在击退结算前过期（1.0s < 2.0s）：必须接管进入击退预站位。
        var expiringPlayer = coveredPlayer with { AntiKnockbackImmunityRemainingSec = 1.0f };
        var expiringTakeover = MechanicsCoordinator.ShouldTakeOverMovement(
            controlMove: true,
            isTurretMode: false,
            in stayResult,
            in noGoal,
            goalIsMandatory: false,
            expiringPlayer.Position,
            in expiringPlayer,
            hasActiveHazardOrBranch: false,
            isUnboundedArena: false,
            lockedFacingRad: null,
            [kbImminentBlockable],
            nowSec: 10.0f,
            localPlayerSlot: 0,
            out var expiringReason);
        Assert.True(expiringTakeover);
        Assert.Equal(MechanicsTakeoverReason.KnockbackPrePosition, expiringReason);

        // 3. 无视防击退的强制击退：即使持有 6s 免疫仍必须接管。
        var unblockablePlayer = coveredPlayer with { AntiKnockbackImmunityRemainingSec = 6.0f };
        var unblockableTakeover = MechanicsCoordinator.ShouldTakeOverMovement(
            controlMove: true,
            isTurretMode: false,
            in stayResult,
            in noGoal,
            goalIsMandatory: false,
            unblockablePlayer.Position,
            in unblockablePlayer,
            hasActiveHazardOrBranch: false,
            isUnboundedArena: false,
            lockedFacingRad: null,
            [kbUnblockable],
            nowSec: 10.0f,
            localPlayerSlot: 0,
            out var unblockableReason);
        Assert.True(unblockableTakeover);
        Assert.Equal(MechanicsTakeoverReason.KnockbackPrePosition, unblockableReason);

        // 4. 仅针对其他小队成员槽位的击退：不应接管本地玩家。
        var notImmunePlayer = coveredPlayer with { HasObservedAntiKnockbackImmunity = false, AntiKnockbackImmunityRemainingSec = 0f };
        var otherSlotTakeover = MechanicsCoordinator.ShouldTakeOverMovement(
            controlMove: true,
            isTurretMode: false,
            in stayResult,
            in noGoal,
            goalIsMandatory: false,
            notImmunePlayer.Position,
            in notImmunePlayer,
            hasActiveHazardOrBranch: false,
            isUnboundedArena: false,
            lockedFacingRad: null,
            [kbOtherSlot],
            nowSec: 10.0f,
            localPlayerSlot: 0,
            out var otherSlotReason);
        Assert.False(otherSlotTakeover);
        Assert.Equal(MechanicsTakeoverReason.None, otherSlotReason);
    }

    [Fact]
    public void ReadPlayerMobilityStatusesRecognizesHolmgangAndTreatsNullRemainingAsCovered()
    {
        var frameHolmgang = MakeCombatFrame(
            sampledAtMs: 5_000L,
            playerPos: Vector3.Zero,
            statuses:
            [
                new StatusSnapshot(PlayerId, KnockbackPreImage.HolmgangStatusId, PlayerId, RemainingMs: 8_000L, Stacks: null)
            ]);

        MechanicsCoordinator.ReadPlayerMobilityStatuses(
            in frameHolmgang,
            out var hasAntiKb,
            out var remSec,
            out _);
        Assert.True(hasAntiKb);
        Assert.InRange(remSec, 7.99f, 8.01f);

        // RemainingMs == null 表示无上限/持续覆写免疫，应视为正无穷（完整覆盖）而非 0。
        var frameInfinite = MakeCombatFrame(
            sampledAtMs: 5_000L,
            playerPos: Vector3.Zero,
            statuses:
            [
                new StatusSnapshot(PlayerId, KnockbackPreImage.ArmsLengthStatusId, PlayerId, RemainingMs: null, Stacks: null)
            ]);
        MechanicsCoordinator.ReadPlayerMobilityStatuses(
            in frameInfinite,
            out var hasInf,
            out var infRem,
            out _);
        Assert.True(hasInf);
        Assert.True(float.IsPositiveInfinity(infRem));

        // 同步验证 FrameworkActionDecision：无免疫时建议亲疏自行，持有战士死斗 409 时不再重复建议。
        var actionsStub = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.AreUseConditionsMet) => true,
            nameof(IMemApiAction.IsActionOffCooldown) => true,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var decisionSettings = new CombatRoutineSettings { AutoAntiKnockback = true };
        var decision = new FrameworkActionDecision(decisionSettings, actionsStub);
        var warriorBase = frameHolmgang with
        {
            Encounter = new EncounterSnapshot { DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = frameHolmgang.Player with { JobId = JobId.Warrior, Role = JobRole.Tank, InCombat = true, IsDead = false }
        };
        var withoutHolmgang = warriorBase with { Statuses = ReadOnlyMemory<StatusSnapshot>.Empty };
        var expectedArmsLength = decision.Select(in withoutHolmgang, canUseOgcd: true, out _, knockbackAtMs: 7_000L);
        Assert.NotNull(expectedArmsLength);
        Assert.True(FrameworkActionDecision.IsAntiKnockback(expectedArmsLength.Value.Intent.ActionKey));

        var withHolmgang = decision.Select(in warriorBase, canUseOgcd: true, out _, knockbackAtMs: 7_000L);
        Assert.Null(withHolmgang);
    }

    [Fact]
    public void BuildResultFromPlanPreservesStage0TargetWhenFutureLookaheadSegmentsExist()
    {
        var stage0Target = new Vector2(6f, 0f);
        var stage1Target = new Vector2(-9f, 4f);
        var stage2Target = new Vector2(0f, -10f);

        var plan = new CommittedTrajectoryPlan
        {
            IsValid = true,
            NeedsMove = true,
            PlanNeedsMove = true,
            MovePermittedNow = true,
            Regime = CasterMovementRegime.PlannedInstant,
            SolvedAtSec = 10.0f,
            SlackToDeadlineSec = 0.8f,
            EarliestThreatSec = 12.2f,
            PathLengthYalms = 6.5f,
            EstimatedTravelSec = 1.08f,
            UrgencyTier = GuideUrgencyTier.Tightening,
            Urgency01 = 0.6f,
            TimeUntilMandatoryMoveSec = 0.5f,
            TargetPointXZ = stage0Target,
            NextWaypointXZ = new Vector2(3f, 2f),
            SegmentCount = 4
        };
        plan.Segments[0] = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = new Vector2(3f, 2f),
            ArriveAtSec = 10.6f,
            DepartAtSec = 10.6f,
            MoveMode = TrajectoryMoveMode.Run,
            StageIndex = 0
        };
        plan.Segments[1] = new TrajectorySegment
        {
            StartXZ = new Vector2(3f, 2f),
            EndXZ = stage0Target,
            ArriveAtSec = 11.1f,
            DepartAtSec = 11.1f,
            MoveMode = TrajectoryMoveMode.Run,
            StageIndex = 0,
            Flags = TrajectorySegmentFlags.IsTerminalOfStage
        };
        plan.Segments[2] = new TrajectorySegment
        {
            StartXZ = stage0Target,
            EndXZ = stage1Target,
            ArriveAtSec = 13.5f,
            DepartAtSec = 13.5f,
            MoveMode = TrajectoryMoveMode.Run,
            StageIndex = 1,
            Flags = TrajectorySegmentFlags.IsFutureLookahead | TrajectorySegmentFlags.IsTerminalOfStage
        };
        plan.Segments[3] = new TrajectorySegment
        {
            StartXZ = stage1Target,
            EndXZ = stage2Target,
            ArriveAtSec = 14.7f,
            DepartAtSec = 14.7f,
            MoveMode = TrajectoryMoveMode.Run,
            StageIndex = 2,
            Flags = TrajectorySegmentFlags.IsFutureLookahead | TrajectorySegmentFlags.IsTerminalOfStage
        };

        var guard = new RealtimeGuardDecision
        {
            Reason = RealtimeGuardReason.TrackingCommittedPlan,
            NeedsMove = true,
            TargetPointXZ = new Vector2(3f, 2f)
        };
        var freePlayer = SolverPlayerState.Standing(Vector2.Zero);

        var res = MechanicsSolveDispatcher.BuildResultFromPlan(plan, in guard, in freePlayer, nowSec: 10.1f);
        Assert.Equal(stage0Target, res.TargetPoint);
        Assert.Equal(2, res.WaypointCount);
        Assert.Equal(GuideUrgencyTier.Tightening, res.UrgencyTier);
        Assert.Equal(12.2f, res.EarliestThreatSec, 1e-3f);
        Assert.Equal(6.5f, res.PathLengthYalms, 1e-3f);
        Assert.Equal(1.08f, res.EstimatedTravelSec, 1e-3f);

        // 读条中、滑步窗外且宽裕足够完成当前读条（castWait=0.45s <= liveSlack=0.70s）：NeedsMove 被门控为 false，保留 PlanNeedsMove、Stage-0 预告目标与 PreviewHold 档位。
        var castingPlayer = freePlayer with { IsCasting = true, RemainingCastSec = 0.9f, SlidecastWindowActive = false };
        var previewRes = MechanicsSolveDispatcher.BuildResultFromPlan(plan, in guard, in castingPlayer, nowSec: 10.1f);
        Assert.False(previewRes.NeedsMove);
        Assert.True(previewRes.PlanNeedsMove);
        Assert.Equal(stage0Target, previewRes.TargetPoint);
        Assert.Equal(GuideUrgencyTier.PreviewHold, previewRes.UrgencyTier);

        // 读条剩余已超出存活宽裕（castWait=1.15s > liveSlack=0.70s）：必须立即触发紧急断条逃生，禁止继续原地冻结。
        var tightCastPlayer = freePlayer with { IsCasting = true, RemainingCastSec = 1.6f, SlidecastWindowActive = false };
        var emergencyRes = MechanicsSolveDispatcher.BuildResultFromPlan(plan, in guard, in tightCastPlayer, nowSec: 10.1f);
        Assert.True(emergencyRes.NeedsMove);
        Assert.True(emergencyRes.MustInterruptCast);
        Assert.Equal(CasterMovementRegime.EmergencyBreak, emergencyRes.Regime);
    }

    [Fact]
    public void SyncDispatcherPopulatesFutureLookaheadSegmentsWhileKeepingLastWaypointsStage0Only()
    {
        var config = new Configuration();
        config.Mechanics.AsyncSolverEnabled = false;
        using var dispatcher = new MechanicsSolveDispatcher(config, new ZeroComputeClock());

        var arena = ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f);
        var domain = WalkableDomain.FromArena(arena);
        var stage0Hazard = HazardPrimitive.CreateCircle(Vector2.Zero, 5.0f, startSec: 0f, endSec: 2.0f, id: 1u);
        var stage1SlotAnchor = new Vector2(-10f, 10f);
        var player = SolverPlayerState.Standing(Vector2.Zero, 6.0f);

        var res = dispatcher.SolveFrame(
            in domain,
            in arena,
            [stage0Hazard],
            GoalSpec.None(),
            in player,
            nowSec: 0f,
            sampledAtMs: 0L,
            selfVelocityXZ: Vector2.Zero,
            selfFacingRad: 0f,
            allies: ReadOnlySpan<TacticalAllyPose>.Empty,
            playerInDangerHint: true,
            nextStageSlotAnchors: [stage1SlotAnchor],
            nextStageSlotDeadlines: [3.8f]);

        Assert.True(res.NeedsMove);
        Assert.True(dispatcher.LastSegmentCount >= 2);
        var hasFutureSegment = false;
        for (var i = 0; i < dispatcher.LastSegments.Length; i++)
        {
            if ((dispatcher.LastSegments[i].Flags & TrajectorySegmentFlags.IsFutureLookahead) != 0)
                hasFutureSegment = true;
        }
        Assert.True(hasFutureSegment);

        // LastWaypoints 仅包含 Stage 0 航点，不得被 Stage +1 槽位锚点污染。
        Assert.True(dispatcher.LastWaypoints.Length >= 1);
        Assert.True(Vector2.Distance(dispatcher.LastWaypoints[^1], res.TargetPoint) < 0.05f);
        Assert.True(Vector2.Distance(dispatcher.LastWaypoints[^1], stage1SlotAnchor) > 2.0f);
    }

    [Fact]
    public void PopulateKnockbackGuidesFiltersPartyMaskSortsEvaluates4StateImmunityPullClampAndTargetLanding()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 10f);
        var playerXZ = new Vector2(4f, 0f);
        var targetSafeLaunch = new Vector2(-2f, 0f);
        var activeHazardAtSouth = HazardPrimitive.CreateCircle(new Vector2(4f, 6f), 2.5f, startSec: 11.5f, endSec: 13.5f, id: 50u);

        // 构造 4 个击退：1 个属于其他队友（应过滤），1 个径向拉拽（应向原点拉且不反向穿出），
        // 1 个定向推向场外（OutOfBounds + HasTargetLanding），1 个无视防击退（Unblockable，时间最晚）。
        KinematicsSpec[] source =
        [
            new()
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = Vector2.Zero,
                DirectionRad = 0f,
                DistanceYalms = 12f,
                IsRadial = false,
                StartSec = 10.0f,
                EndSec = 16.0f,
                ImmuneCanNegate = false,
                TargetPartyMask = PartyBitMask.All8
            },
            new()
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = Vector2.Zero,
                DistanceYalms = -10f, // 径向吸引，玩家距离原点 4y，应精确钳位到原点 (0, 0)
                IsRadial = true,
                StartSec = 10.0f,
                EndSec = 11.5f,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.Empty // 空掩码 = 生效于所有人
            },
            new()
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = Vector2.Zero,
                DirectionRad = MathF.PI * 0.5f, // +X 方向推 10y -> (14, 0) 场外
                DistanceYalms = 10f,
                IsRadial = false,
                StartSec = 10.0f,
                EndSec = 12.2f,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.FromSlot(1) // 本地玩家在槽位 1
            },
            new()
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = Vector2.Zero,
                DirectionRad = 0f,
                DistanceYalms = 8f,
                IsRadial = false,
                StartSec = 10.0f,
                EndSec = 11.0f,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.FromSlot(0) // 其他队友槽位，应被过滤
            }
        ];

        var scratch = new KinematicsSpec[8];
        var dest = new KnockbackGuideItem[8];
        var solverResult = new SolverResult
        {
            PlanNeedsMove = true,
            NeedsMove = true,
            TargetPoint = targetSafeLaunch
        };
        // 持有 2.3s 防击退：1.5s 击退 (+0.3s 延迟缓冲 = 1.8s <= 2.3s) 为 ImmuneCovered；
        // 2.2s 击退 (+0.3s = 2.5s > 2.3s) 为 ImmunityExpiringBeforeImpact；6.0s 不可免疫为 Unblockable。
        var playerState = new SolverPlayerState
        {
            Position = playerXZ,
            HasObservedAntiKnockbackImmunity = true,
            AntiKnockbackImmunityRemainingSec = 2.3f
        };

        var count = MechanicsCoordinator.PopulateKnockbackGuides(
            source,
            scratch,
            dest,
            playerXZ,
            in arena,
            [activeHazardAtSouth],
            in solverResult,
            in playerState,
            localPlayerSlot: 1,
            nowSec: 10.0f,
            safetyMarginYalms: 0.25f);

        Assert.Equal(3, count);

        // 第 0 项：1.5s 径向拉拽（升序最先）——落点钳位在原点 (0,0)，免疫已覆盖。
        Assert.InRange(dest[0].RemainingSec, 1.49f, 1.51f);
        Assert.Equal(Vector2.Zero, dest[0].PredictedLandingXZ);
        Assert.Equal(KnockbackLandingSafety.Safe, dest[0].LandingSafety);
        Assert.Equal(KnockbackImmunityState.ImmuneCovered, dest[0].ImmunityState);
        Assert.False(dest[0].HasTargetLanding);

        // 第 1 项：2.2s 定向推向场外——免疫提前过期、落点 OutOfBounds，且提供 TargetLandingXZ = (-2,0) + (10,0) = (8,0)。
        Assert.InRange(dest[1].RemainingSec, 2.19f, 2.21f);
        Assert.Equal(KnockbackImmunityState.ImmunityExpiringBeforeImpact, dest[1].ImmunityState);
        Assert.Equal(KnockbackLandingSafety.OutOfBounds, dest[1].LandingSafety);
        Assert.True(dest[1].PredictedLandingXZ.X > 13.5f);
        Assert.True(dest[1].ClampedLandingXZ.X <= 9.6f);
        Assert.True(dest[1].HasTargetLanding);
        Assert.InRange(dest[1].TargetLandingXZ.X, 7.9f, 8.1f);

        // 第 2 项：6.0s 不可免疫击退——标记 Unblockable。
        Assert.InRange(dest[2].RemainingSec, 5.99f, 6.01f);
        Assert.Equal(KnockbackImmunityState.Unblockable, dest[2].ImmunityState);
    }

    [Fact]
    public void CoordinatorVisualSnapshotPublishesUrgencyPreviewHoldSegmentsAndAntiKbState()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = false;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.Radar.ShowWorld3DOverlay = true;

        var clock = new ZeroComputeClock();
        var host = new EncounterHost(config, computeClock: clock);
        var sensor = new AutoHazardSensor(data: new FixedCircleCastStub(radiusYalms: 5.0f));
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            sensor,
            new MechanicsSolveDispatcher(config, clock),
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker());

        var boss = new EntitySnapshot(
            ObjectId: BossId,
            DataId: 777u,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: Vector3.Zero,
            HitboxRadiusYalms: 2.0f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: true,
            CastActionId: 88001u,
            CastRemainingMs: 4_500L,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: PlayerId);

        // 读条黑魔站在 4.5s 后结算的 5y 圆形 AoE 中，剩余读条 1.8s（不在滑步窗）：
        // 应产出 PlanNeedsMove=true、NeedsMove=false、UrgencyTier=PreviewHold，并携带防击退状态与轨迹段。
        var frame = MakeCombatFrame(
            sampledAtMs: 10_000L,
            playerPos: new Vector3(1.0f, 2.5f, 0f),
            role: JobRole.MagicDps,
            jobId: JobId.BlackMage,
            isCasting: true,
            castRemainingMs: 1_800L,
            entities: [boss],
            statuses:
            [
                new StatusSnapshot(PlayerId, KnockbackPreImage.SurecastStatusId, PlayerId, RemainingMs: 5_000L, Stacks: null)
            ]);

        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(coordinator.TryGetSnapshot(out var snap));
        Assert.True(snap.PlanNeedsMove);
        var ally = Assert.Single(snap.Entities[..snap.EntityCount], entity => entity.IsParty && !entity.IsSelf);
        Assert.Equal(PartyPosition.H1, ally.PartyPosition);
        Assert.False(snap.NeedsMove);
        Assert.Equal(GuideUrgencyTier.PreviewHold, snap.UrgencyTier);
        Assert.True(snap.TrajectorySegmentCount >= 1);
        Assert.True(snap.HasAntiKnockbackImmunity);
        Assert.InRange(snap.AntiKnockbackImmunityRemainingSec, 4.9f, 5.1f);
        Assert.True(snap.MoveSpeedYalmsPerSec >= 5.9f);
        Assert.True(Vector2.Distance(snap.SelfPosition, snap.TargetPointXZ) > 3.0f);
    }

    private static CombatFrame MakeCombatFrame(
        long sampledAtMs,
        Vector3 playerPos,
        JobRole role = JobRole.MeleeDps,
        JobId jobId = JobId.Dragoon,
        bool isCasting = false,
        long? castRemainingMs = null,
        EntitySnapshot[]? entities = null,
        StatusSnapshot[]? statuses = null) => new()
    {
        Header = new CombatFrameHeader { SampledAtMs = sampledAtMs },
        Encounter = new EncounterSnapshot { TerritoryId = 9999u, InCombat = true, IsPvp = false },
        Player = new PlayerSnapshot(
            ObjectId: PlayerId,
            JobId: jobId,
            Level: 100,
            PositionYalms: playerPos,
            FacingRadians: 0f,
            CurrentHp: 50_000u,
            MaxHp: 50_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            IsCasting: isCasting,
            CastActionId: isCasting ? 152u : null,
            CastRemainingMs: castRemainingMs,
            InCombat: true)
        {
            Role = role
        },
        Party = new PartyMemberSnapshot[]
        {
            new(1, AllyId, JobId.WhiteMage, 100, 50_000u, 50_000u, 10_000u, 10_000u, false) { Role = JobRole.Healer, PositionYalms = new Vector3(10f, 0f, 0f) },
            new(2, PlayerId, jobId, 100, 50_000u, 50_000u, 10_000u, 10_000u, false) { Role = role, PositionYalms = playerPos, IsCasting = isCasting }
        },
        Entities = entities ?? [],
        Statuses = statuses ?? []
    };

    private sealed class ZeroComputeClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class FixedCircleCastStub(float radiusYalms) : IMemApiData
    {
        public string? GetActionName(uint actionId) => "TestCircle";
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = "TestCircle";
            description = string.Empty;
            macro = string.Empty;
            return true;
        }
        public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info)
        {
            info = new ActionGeometryInfo(CastType: 2, EffectRange: (byte)MathF.Round(radiusYalms), XAxisModifier: 0);
            return true;
        }
    }
}
