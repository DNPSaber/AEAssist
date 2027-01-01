using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// B10 动作方向与位移归属业务行为回归：多眼/反向凝视/非眼同向/薄冰叠加/强制移动/显式与格挡锁向/无安全交集、
/// 失败回退旧禁令与实时护栏，以及位移受理后的落点核验、击退重叠、队友换位、滑行跨坑、回执先于坐标、
/// FireAndForget 未落地、拒绝/超时/取消/过期与账本终态不受空间预期影响。
/// </summary>
public sealed class FacingAndLandingTests
{
    private const ulong PlayerId = 0x3001UL;
    private const ulong BossId = 0x4001UL;
    private const ulong SecondEyeId = 0x4002UL;
    private const ulong AllyId = 0x4003UL;
    private const ulong ThirdEyeId = 0x4004UL;
    private const uint GazeActionId = 12345u;
    private const uint OnslaughtId = 7386u;

    // ───────────────────────── 方向约束纯模型 ─────────────────────────

    private static FacingArcObservation Arc(
        float center,
        float half,
        float activate,
        float expire,
        FacingConstraintReason reason,
        ulong key = 0UL,
        bool returnStun = false) => new()
    {
        CenterAngleRad = center,
        HalfAngleRad = half,
        ActivateAtSec = activate,
        ExpireAtSec = expire,
        Reason = reason,
        ObservationKey = key,
        IsReturnStun = returnStun
    };

    private static FacingLockObservation Lock(
        float required,
        float tolerance,
        float start,
        float end,
        FacingConstraintReason reason,
        ulong key = 0UL) => new()
    {
        RequiredFacingRad = required,
        ToleranceRad = tolerance,
        StartSec = start,
        EndSec = end,
        Reason = reason,
        ObservationKey = key
    };

    private static FacingConstraintSnapshot Snapshot(params FacingArcObservation[] arcs)
    {
        var snapshot = new FacingConstraintSnapshot();
        snapshot.Begin(0f);
        foreach (var arc in arcs)
            Assert.True(snapshot.TryAddArc(in arc));
        snapshot.Seal();
        return snapshot;
    }

    private static FacingConstraintSnapshot SnapshotWithLocks(
        FacingArcObservation[] arcs,
        FacingLockObservation[] locks)
    {
        var snapshot = new FacingConstraintSnapshot();
        snapshot.Begin(0f);
        foreach (var arc in arcs)
            Assert.True(snapshot.TryAddArc(in arc));
        foreach (var lockConstraint in locks)
            Assert.True(snapshot.TryAddLock(in lockConstraint));
        snapshot.Seal();
        return snapshot;
    }

    private static FacingActionPreview Facing(float bearing, float nowSec, float halfWidth = 0f) => new()
    {
        TurnKind = FacingActionTurnKind.TargetFacing,
        TargetBearingRad = bearing,
        AngularHalfWidthRad = halfWidth,
        StartSec = nowSec,
        EndSec = nowSec,
        DirectionKnown = true
    };

    [Fact]
    public void MultipleGazesAndReverseGazeKeepReasonsAndIndependentArcGeometry()
    {
        // 两只眼使用同一动作同时发动（不同来源），以及一只反向凝视；三条均不得按动作号合并。
        var snapshot = Snapshot(
            Arc(0f, 0.25f, 9.9f, 10.2f, FacingConstraintReason.Gaze, key: 101UL),
            Arc(0.6f, 0.25f, 9.9f, 10.2f, FacingConstraintReason.Gaze, key: 102UL),
            Arc(MathF.PI * 0.5f, 0.35f, 9.9f, 10.2f, FacingConstraintReason.ReverseGaze, key: 103UL));

        // 不同观测全部保留：没有错误去重。
        Assert.Equal(3, snapshot.EffectiveArcs.Length);

        var insideEye1 = snapshot.Evaluate(Facing(0f, 10.0f));
        Assert.Equal(FacingGateVerdict.Forbidden, insideEye1.Verdict);
        Assert.True((insideEye1.BlockingReasons & FacingConstraintReasonMask.Gaze) != 0);

        var insideEye2 = snapshot.Evaluate(Facing(0.6f, 10.0f));
        Assert.Equal(FacingGateVerdict.Forbidden, insideEye2.Verdict);
        Assert.True((insideEye2.BlockingReasons & FacingConstraintReasonMask.Gaze) != 0);

        var insideReverse = snapshot.Evaluate(Facing(MathF.PI * 0.5f, 10.0f));
        Assert.Equal(FacingGateVerdict.Forbidden, insideReverse.Verdict);
        Assert.True((insideReverse.BlockingReasons & FacingConstraintReasonMask.ReverseGaze) != 0);

        // 安全方向（−π/2，背对两只正面眼且不落入反向眼）保持放行。
        var safe = snapshot.Evaluate(Facing(-MathF.PI * 0.5f, 10.0f));
        Assert.Equal(FacingGateVerdict.Safe, safe.Verdict);

        // 过期后不再阻断。
        Assert.Equal(FacingGateVerdict.Safe, snapshot.Evaluate(Facing(0f, 10.3f)).Verdict);
    }

    [Fact]
    public void SameObservationConcentricArcsUseActualWindowsAndCountOnce()
    {
        // 同一施法：窄 45° 弧先进入有效窗；宽 72° 弧稍后生效、稍后失效。目标位于中心 +60°。
        var narrow = Arc(0f, MathF.PI * 0.25f, 10.0f, 10.25f, FacingConstraintReason.Gaze, key: 777UL);
        var wide = Arc(0f, MathF.PI * 0.40f, 10.4f, 10.65f, FacingConstraintReason.Gaze, key: 777UL);
        var snapshot = Snapshot(narrow, wide);

        // 去重后按生效窗切片：窄窗、重叠并集窗（取宽弧）、宽窗；每片同观测仅计一次。
        var arcs = snapshot.EffectiveArcs;
        Assert.Equal(3, arcs.Length);
        foreach (var effective in arcs)
        {
            Assert.Equal(1, effective.ObservationCount);
            Assert.Equal(FacingConstraintReasonMask.Gaze, effective.Reasons);
        }

        // 窄弧有效但宽弧尚未生效（窄窗 [9.35, 9.75)）时，60° 目标仍在安全区。
        Assert.Equal(FacingGateVerdict.Safe, snapshot.Evaluate(Facing(MathF.PI / 3f, 9.65f)).Verdict);

        // 宽弧生效期间 60° 落入 72° 半角禁弧，被阻断；重叠段同观测只保留一条原因。
        var blocked = snapshot.Evaluate(Facing(MathF.PI / 3f, 10.20f));
        Assert.Equal(FacingGateVerdict.Forbidden, blocked.Verdict);
        Assert.Equal(FacingConstraintReasonMask.Gaze, blocked.BlockingReasons);
        Assert.Equal(FacingGateVerdict.Forbidden, snapshot.Evaluate(Facing(MathF.PI / 3f, 10.50f)).Verdict);

        // 宽弧失效后不再继续使用 72°：60° 恢复安全。
        Assert.Equal(FacingGateVerdict.Safe, snapshot.Evaluate(Facing(MathF.PI / 3f, 10.70f)).Verdict);

        // 关联不明的两条弧不得被去掉（独立保留）。
        var unassociated = Snapshot(
            Arc(0f, MathF.PI * 0.25f, 10.0f, 10.25f, FacingConstraintReason.Gaze, key: 0UL),
            Arc(0f, MathF.PI * 0.40f, 10.4f, 10.65f, FacingConstraintReason.Gaze, key: 0UL));
        Assert.Equal(2, unassociated.EffectiveArcs.Length);
        Assert.All(unassociated.EffectiveArcs.ToArray(), arc => Assert.Equal(1, arc.ObservationCount));
    }

    [Fact]
    public void NonEyeSameDirectionTargetInsideForbiddenArcIsBlocked()
    {
        // 禁弧来源是 Boss；当前目标却是另一个敌对单位，但朝向它的动作同样会转入禁弧。
        var snapshot = Snapshot(Arc(0f, MathF.PI * 0.40f, 9.9f, 10.2f, FacingConstraintReason.Gaze, key: 201UL));

        var frame = MakeFrame(
            playerPos: new Vector3(0f, 0f, 0f),
            targetPos: new Vector3(0.5f, 0f, 4f),
            gazeSourcePos: new Vector3(0f, 0f, 8f),
            nowMs: 10_000L);
        var host = MakeHost(frame, snapshot, suppressOld: true);
        var target = ResolvedActionTarget.ForObjectId(BossId);

        // 当前目标（正前方偏东 7°）在禁弧内；不因目标 ID 不是凝视源而放行。
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in frame, in host, ActionTarget.CurrentTarget, target, 0L));

        // 把目标移到背对方向（南侧）：动作朝向远离禁弧，可证明安全才放行。
        var safeFrame = MakeFrame(
            playerPos: new Vector3(0f, 0f, 0f),
            targetPos: new Vector3(0f, 0f, -4f),
            gazeSourcePos: new Vector3(0f, 0f, 8f),
            nowMs: 10_000L);
        var safeHost = MakeHost(safeFrame, snapshot, suppressOld: true);
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in safeFrame, in safeHost, ActionTarget.CurrentTarget, target, 0L));
    }

    [Fact]
    public void ThinIceStacksAndForcedMoveCannotBeReleasedEvenWhenGazeArcIsSafe()
    {
        // 薄冰同观测重复表示只计一次；不同来源薄冰叠加与强制移动都必须同时满足。
        var thinStackA = Lock(MathF.PI * 0.5f, 0.15f, 9.7f, 10.5f, FacingConstraintReason.ThinIce, key: 301UL);
        var thinStackADuplicate = Lock(MathF.PI * 0.5f, 0.15f, 9.7f, 10.5f, FacingConstraintReason.ThinIce, key: 301UL);
        var thinStackB = Lock(MathF.PI * 0.5f + 0.10f, 0.15f, 9.7f, 10.5f, FacingConstraintReason.ThinIce, key: 302UL);
        var forcedMove = Lock(MathF.PI * 0.5f, 0.15f, 9.7f, 10.5f, FacingConstraintReason.ForcedMove, key: 303UL);
        var snapshot = SnapshotWithLocks([], [thinStackA, thinStackADuplicate, thinStackB, forcedMove]);

        // 同观测去重后只保留三个必保持观测；允许锥交集仍覆盖 90°±约 0.1 rad 内。
        Assert.All(snapshot.EffectiveLocks.ToArray(), l => Assert.Equal(1, l.ObservationCount));

        // 目标朝向与锁定方向显著不同（0°）→ 不得因凝视弧安全而放行。
        var blocked = snapshot.Evaluate(Facing(0f, 10.0f));
        Assert.Equal(FacingGateVerdict.Forbidden, blocked.Verdict);
        Assert.True((blocked.BlockingReasons & FacingConstraintReasonMask.ThinIce) != 0);
        Assert.True((blocked.BlockingReasons & FacingConstraintReasonMask.ForcedMove) != 0);

        // 朝向仍在叠加后的共同允许锥内 → 合法。
        Assert.Equal(FacingGateVerdict.Safe, snapshot.Evaluate(Facing(MathF.PI * 0.5f + 0.02f, 10.0f)).Verdict);
    }

    [Fact]
    public void ExplicitLockAndDirectionalParryRespectTheirOwnReasons()
    {
        var explicitLock = Lock(-MathF.PI * 0.5f, 0.15f, 9.7f, 10.5f, FacingConstraintReason.ExplicitLock, key: 401UL);
        var parry = Arc(MathF.PI * 0.25f, MathF.PI * 0.25f, 9.9f, 10.5f, FacingConstraintReason.DirectionalParry, key: 0UL);
        var snapshot = SnapshotWithLocks([parry], [explicitLock]);

        // 违反显式锁向（面向 0°，锁定要求 −90°）：阻断并保留 ExplicitLock 原因。
        var lockBlocked = snapshot.Evaluate(Facing(0f, 10.0f));
        Assert.Equal(FacingGateVerdict.Forbidden, lockBlocked.Verdict);
        Assert.True((lockBlocked.BlockingReasons & FacingConstraintReasonMask.ExplicitLock) != 0);

        // 满足显式锁向（−90°）但朝进定向格挡扇区（约 −90° 不在 +45° 扇区）——改为命中格挡扇区又需违反锁向时，阻断原因应含格挡。
        var parryBlocked = snapshot.Evaluate(Facing(MathF.PI * 0.25f, 10.0f));
        Assert.Equal(FacingGateVerdict.Forbidden, parryBlocked.Verdict);
        Assert.True((parryBlocked.BlockingReasons & FacingConstraintReasonMask.DirectionalParry) != 0);
        Assert.True((parryBlocked.BlockingReasons & FacingConstraintReasonMask.ExplicitLock) != 0);

        // 仅格挡（无显式锁向）：朝进格挡扇区阻断，朝外且避开锁向则安全。
        var parryOnly = Snapshot(parry);
        var inParry = parryOnly.Evaluate(Facing(MathF.PI * 0.25f, 10.0f));
        Assert.Equal(FacingGateVerdict.Forbidden, inParry.Verdict);
        Assert.Equal(FacingConstraintReasonMask.DirectionalParry, inParry.BlockingReasons);
        Assert.Equal(FacingGateVerdict.Safe, parryOnly.Evaluate(Facing(MathF.PI, 10.0f)).Verdict);
    }

    [Fact]
    public void DirectionalParryDoesNotInvertFacingGate_BehindAllowed_FrontBlockedOnlyForParryingTarget()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        using var host = new EncounterHost(config, computeClock: new ZeroComputeClock());
        var builder = new CombatObjectiveBuilder(config, host);
        var pipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new EmptyFacingGeometryData()));
        var bossPos = Vector3.Zero;
        var unrelatedAddPos = new Vector3(10f, 0f, 4f);
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);

        CombatObjectiveFrameOutput BuildObj(in CombatFrame frame)
        {
            var pos = frame.Player.PositionYalms!.Value;
            var perception = new PerceptionFrameSnapshot
            {
                IsActive = true,
                IsFrameExecutable = true,
                InCombat = true,
                ControlMovement = true,
                HasEncounterEngine = true,
                NowMs = frame.Header.SampledAtMs,
                NowSec = 10f,
                SafetyMarginYalms = 0.25f,
                PlayerPos3D = pos,
                PlayerXZ = new Vector2(pos.X, pos.Z),
                SelfFacingRad = frame.Player.FacingRadians ?? 0f,
                LocalPlayerSlot = 0,
                CurrentStageId = string.Empty,
                Arena = arena,
                Domain = WalkableDomain.FromArena(arena),
                LocalPartyPosition = PartyPosition.D1
            };
            pipe.Sink.BeginFrame(nowSec: 10f);
            pipe.Sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.DirectionalParry,
                SourceEntityId = BossId,
                DirectionRad = 0f, // Boss 朝北（正面扇区为北侧 z > 0）
                ArcHalfAngleRad = MathF.PI * 0.25f,
                TriggerAtSec = 15f
            });
            return builder.Build(in frame, pipe, in perception, isCombatPaused: false, isCombatStopped: false, combatRoutineEnabled: true, default);
        }

        // 1. 玩家在 Boss 背后 (0, -4) 攻击 Boss（玩家需面向北 0 rad）：不得被定向格挡反相拦截！
        var behindFrame = MakeFrame(playerPos: new Vector3(0f, 0f, -4f), targetPos: bossPos, nowMs: 10_000L);
        var behindObj = BuildObj(in behindFrame);
        Assert.False(behindObj.IsPlayerInDirectionalParryArc);
        Assert.False(behindObj.FacingGate is { HasAnyConstraint: true });
        Assert.False(builder.LastHardConstraints.IsEmpty);
        var stays = new SolverResult { NeedsMove = false, PlanNeedsMove = false, TimeUntilMandatoryMoveSec = float.PositiveInfinity, Tier = SolveTier.L0Stay };
        var behindHints = MechanicsSolverHintsAdapter.Convert(in stays, MechanicsSolverHintsContext.Create(10_000L) with
        {
            NextDirectionalParryInSec = 5f,
            IsPlayerInDirectionalParryArc = behindObj.IsPlayerInDirectionalParryArc,
            FacingGate = behindObj.FacingGate
        });
        Assert.False(behindHints.SuppressTargetFacingActions);
        var behindHost = MakeHost(behindFrame, behindObj.FacingGate!, behindHints.SuppressTargetFacingActions);
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in behindFrame, in behindHost, ActionTarget.CurrentTarget, ResolvedActionTarget.ForObjectId(BossId), 0L));

        // 2. 玩家在 Boss 正面招架扇区 (0, +4) 攻击该 Boss：必须拦截！
        var frontFrame = MakeFrame(playerPos: new Vector3(0f, 0f, 4f), targetPos: bossPos, nowMs: 10_000L);
        var frontObj = BuildObj(in frontFrame);
        Assert.True(frontObj.IsPlayerInDirectionalParryArc);
        var frontHints = MechanicsSolverHintsAdapter.Convert(in stays, MechanicsSolverHintsContext.Create(10_000L) with
        {
            NextDirectionalParryInSec = 5f,
            IsPlayerInDirectionalParryArc = frontObj.IsPlayerInDirectionalParryArc,
            FacingGate = frontObj.FacingGate
        });
        Assert.True(frontHints.SuppressTargetFacingActions);
        var frontHost = MakeHost(frontFrame, frontObj.FacingGate!, frontHints.SuppressTargetFacingActions);
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in frontFrame, in frontHost, ActionTarget.CurrentTarget, ResolvedActionTarget.ForObjectId(BossId), 0L));

        // 3. 玩家仍在 Boss 正面扇区，但目标切换为无关小怪：不因 Boss 的定向格挡拦截对小怪的动作！
        var addFrame = frontFrame with
        {
            CurrentTarget = new CurrentTargetSnapshot(SecondEyeId),
            Entities = new[] { MakeEntity(BossId, bossPos, isHostile: true), MakeEntity(SecondEyeId, unrelatedAddPos, isHostile: true) }
        };
        var addObj = BuildObj(in addFrame);
        Assert.False(addObj.IsPlayerInDirectionalParryArc);
        var addHints = MechanicsSolverHintsAdapter.Convert(in stays, MechanicsSolverHintsContext.Create(10_000L) with
        {
            NextDirectionalParryInSec = 5f,
            IsPlayerInDirectionalParryArc = addObj.IsPlayerInDirectionalParryArc,
            FacingGate = addObj.FacingGate
        });
        Assert.False(addHints.SuppressTargetFacingActions);
        var addHost = MakeHost(addFrame, addObj.FacingGate!, addHints.SuppressTargetFacingActions);
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in addFrame, in addHost, ActionTarget.CurrentTarget, ResolvedActionTarget.ForObjectId(SecondEyeId), 0L));
    }

    [Theory]
    [InlineData(10f)]
    [InlineData(29_880f)] // 8.3h
    [InlineData(36_000f)] // 10h (> 32768s float 精度坍塌阈值)
    [InlineData(86_400f)] // 24h
    public void GazeBlocksInstantActionsAtHighUptimeTimestamps(float nowSec)
    {
        var snapshot = new FacingConstraintSnapshot();
        snapshot.Begin(nowSec);
        var arc = Arc(0f, MathF.PI * 0.40f, nowSec - 0.1f, nowSec + 0.5f, FacingConstraintReason.Gaze, key: 991UL);
        Assert.True(snapshot.TryAddArc(in arc));
        snapshot.Seal();

        var blocked = snapshot.Evaluate(Facing(0f, nowSec));
        Assert.Equal(FacingGateVerdict.Forbidden, blocked.Verdict);
        Assert.True((blocked.BlockingReasons & FacingConstraintReasonMask.Gaze) != 0);

        var safe = snapshot.Evaluate(Facing(MathF.PI, nowSec));
        Assert.Equal(FacingGateVerdict.Safe, safe.Verdict);

        // 经由 FacingGateEvaluator 端到端验证（ms -> sec 换算）。
        var nowMs = (long)(nowSec * 1000d);
        var northFrame = MakeFrame(Vector3.Zero, new Vector3(0f, 0f, 5f), nowMs);
        var northHost = MakeHost(northFrame, snapshot, suppressOld: true);
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in northFrame, in northHost, ActionTarget.CurrentTarget, ResolvedActionTarget.ForObjectId(BossId), 0L));

        var southFrame = MakeFrame(Vector3.Zero, new Vector3(0f, 0f, -5f), nowMs);
        var southHost = MakeHost(southFrame, snapshot, suppressOld: true);
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in southFrame, in southHost, ActionTarget.CurrentTarget, ResolvedActionTarget.ForObjectId(BossId), 0L));
    }

    [Fact]
    public void InstantTargetFacingActionAppliesSmallConservativeAngularMarginAtBoundary()
    {
        var snapshot = Snapshot(Arc(0f, MathF.PI * 0.25f, 9.9f, 10.5f, FacingConstraintReason.Gaze, key: 992UL)); // 45° 半角
        var target = ResolvedActionTarget.ForObjectId(BossId);

        // 46°（仅越界 1°）：瞬发目标面向动作保留约 2.86° 保守裕度，应拦截以防抖动擦边。
        var edgeFrame = MakeFrameWithTargetAt(Vector3.Zero, bearingRad: 46f * MathF.PI / 180f, distance: 5f, nowMs: 10_000L);
        var edgeHost = MakeHost(edgeFrame, snapshot, suppressOld: true);
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in edgeFrame, in edgeHost, ActionTarget.CurrentTarget, target, 0L));

        // 60°（远离 45° 弧 15°）：仍安全放行。
        var clearFrame = MakeFrameWithTargetAt(Vector3.Zero, bearingRad: 60f * MathF.PI / 180f, distance: 5f, nowMs: 10_000L);
        var clearHost = MakeHost(clearFrame, snapshot, suppressOld: true);
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in clearFrame, in clearHost, ActionTarget.CurrentTarget, target, 0L));
    }

    [Fact]
    public void NoSafeIntersectionReportsNoSafeArcInsteadOfFallbackFlip()
    {
        // 两条不同来源的禁弧覆盖整圆（各 180° 且各带少量重叠）：不存在任何安全朝向。
        var first = Arc(0f, MathF.PI * 0.5f, 9.9f, 10.5f, FacingConstraintReason.Gaze, key: 501UL);
        var second = Arc(MathF.PI, MathF.PI * 0.5f, 9.9f, 10.5f, FacingConstraintReason.ReverseGaze, key: 502UL);
        var snapshot = Snapshot(first, second);

        var result = snapshot.Evaluate(Facing(0f, 10.0f));
        Assert.Equal(FacingGateVerdict.NoSafeArc, result.Verdict);
        Assert.True(result.IsBlocked);
        Assert.False(result.IsUnknown);
        Assert.True((result.BlockingReasons & FacingConstraintReasonMask.Gaze) != 0);
        Assert.True((result.BlockingReasons & FacingConstraintReasonMask.ReverseGaze) != 0);

        // 实时护栏的兜底翻转只是给出一个可读角，不等于安全证明；模型必须明确无解。
        var locked = SyncRealtimeGuard.TrySolveMinimumSafeFacing(
            currentFacingRad: 0f,
            nowSec: 10.0f,
            LatencyBudgetModel.Default,
            [new ForbiddenFacingArc { CenterAngleRad = first.CenterAngleRad, HalfAngleRad = first.HalfAngleRad, ActivateAtSec = first.ActivateAtSec, ExpireAtSec = first.ExpireAtSec },
             new ForbiddenFacingArc { CenterAngleRad = second.CenterAngleRad, HalfAngleRad = second.HalfAngleRad, ActivateAtSec = second.ActivateAtSec, ExpireAtSec = second.ExpireAtSec }],
            ReadOnlySpan<ForbiddenFacingArc>.Empty,
            out _);
        Assert.True(locked);
        Assert.NotEqual(FacingGateVerdict.Safe, result.Verdict);

        // 互相冲突的必保持锁向同样明确无解。
        var conflicting = SnapshotWithLocks([], [
            Lock(0f, 0.1f, 9.7f, 10.5f, FacingConstraintReason.ThinIce, key: 601UL),
            Lock(MathF.PI * 0.5f, 0.1f, 9.7f, 10.5f, FacingConstraintReason.ForcedMove, key: 602UL)]);
        var conflict = conflicting.Evaluate(Facing(0f, 10.0f));
        Assert.Equal(FacingGateVerdict.NoSafeArc, conflict.Verdict);
    }

    [Fact]
    public void UnknownGeometryAndAssociationFallBackToOldSuppressionAndRealtimeGuard()
    {
        // 关联不明时两条禁弧都保留；几何非法时标记未解析，整体未知。
        var invalid = new FacingConstraintSnapshot();
        invalid.Begin(0f);
        Assert.False(invalid.TryAddArc(Arc(float.NaN, 0.3f, 9.9f, 10.5f, FacingConstraintReason.Gaze, key: 701UL)));
        invalid.Seal();
        Assert.True(invalid.HasUnresolvedInput);
        Assert.Equal(FacingGateVerdict.Unknown, invalid.Evaluate(Facing(0f, 10.0f)).Verdict);

        var frame = MakeFrame(
            playerPos: new Vector3(0f, 0f, 0f),
            targetPos: new Vector3(0f, 0f, 5f),
            nowMs: 10_000L);
        var target = ResolvedActionTarget.ForObjectId(BossId);

        // 快照不可用 → 回退旧禁向布尔。
        var unavailable = new FacingConstraintSnapshot();
        unavailable.Begin(10f, available: false);
        unavailable.Seal();
        var unavailableHostOn = MakeHost(frame, unavailable, suppressOld: true);
        var unavailableHostOff = MakeHost(frame, unavailable, suppressOld: false);
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in frame, in unavailableHostOn, ActionTarget.CurrentTarget, target, 0L));
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in frame, in unavailableHostOff, ActionTarget.CurrentTarget, target, 0L));

        // 快照存在但未解析 → 回退旧禁向；旧禁向关闭时才放行（无法证明安全时不新增放行）。
        var invalidHostOn = MakeHost(frame, invalid, suppressOld: true);
        var invalidHostOff = MakeHost(frame, invalid, suppressOld: false);
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in frame, in invalidHostOn, ActionTarget.CurrentTarget, target, 0L));
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in frame, in invalidHostOff, ActionTarget.CurrentTarget, target, 0L));

        // 外部显式背对/手动锁向永远阻断，即使机制快照证明安全。
        var safeOnly = Snapshot(Arc(0f, 0.2f, 9.9f, 10.5f, FacingConstraintReason.Gaze, key: 702UL));
        var safeFrame = MakeFrame(
            playerPos: new Vector3(0f, 0f, 0f),
            targetPos: new Vector3(0f, 0f, -5f),
            nowMs: 10_000L);
        var externalHost = MakeHost(safeFrame, safeOnly, suppressOld: true) with { ExternalSuppressTargetFacingActions = true };
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in safeFrame, in externalHost, ActionTarget.CurrentTarget, target, 0L));

        // 自身动作不转向，不因凝视/锁向被阻断。
        var selfHost = MakeHost(frame, safeOnly, suppressOld: true);
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(
            in frame,
            in selfHost,
            ActionTarget.Self,
            ResolvedActionTarget.ForObjectId(PlayerId),
            0L));

        // 实时护栏对活动禁弧仍保持锁向（不因快照模型存在而被绕过）。
        var guard = new SyncRealtimeGuard();
        var guardFrame = FrameWithPlayer();
        var guardDecision = guard.Evaluate(
            new RealtimeGuardInput
            {
                CurrentEpoch = 1UL,
                SampledAtMs = 10_000L,
                NowSec = 10f,
                SelfPositionXZ = Vector2.Zero,
                SelfFacingRad = 0f,
                MoveSpeedYalmsPerSec = 6f,
                LatencyBudget = LatencyBudgetModel.Default,
                WalkableDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded()),
                Goal = GoalSpec.None(),
                SolverConfig = SolverConfig.Default,
                SkipReflexSolve = true
            },
            [],
            [new ForbiddenFacingArc { CenterAngleRad = 0f, HalfAngleRad = MathF.PI * 0.4f, ActivateAtSec = 9.9f, ExpireAtSec = 10.5f }]);
        Assert.True(guardDecision.HasFacingLock);
        Assert.True(guardDecision.SuppressTargetFacingActions);
    }

    [Fact]
    public void PossibleFacingRangeMustBeEntirelyLegalForGroundAndNearTargetActions()
    {
        var snapshot = Snapshot(Arc(0f, MathF.PI * 0.40f, 9.9f, 10.5f, FacingConstraintReason.Gaze, key: 801UL));

        // 可能朝向范围必须整体合法：80°±0.1rad 仍在 72° 禁弧之外 → 安全；80°±0.3rad 跨入 72° → 不可证明安全而阻断。
        var safeBearing = 80f * MathF.PI / 180f;
        Assert.Equal(FacingGateVerdict.Safe, snapshot.Evaluate(Facing(safeBearing, 10f, 0.1f)).Verdict);
        Assert.Equal(FacingGateVerdict.Forbidden, snapshot.Evaluate(Facing(safeBearing, 10f, 0.3f)).Verdict);

        // 地面落点动作按玩家→落点方向判定；自身动作不转向，不因禁弧被阻断。
        var frame = MakeFrame(playerPos: Vector3.Zero, targetPos: new Vector3(0f, 0f, 5f), nowMs: 10_000L);
        var host = MakeHost(frame, snapshot, suppressOld: true);
        var northPoint = new Vector3(0f, 0f, 5f);
        var southPoint = new Vector3(0f, 0f, -5f);
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in frame, in host, ActionTarget.ForLocation(northPoint), ResolvedActionTarget.ForLocation(northPoint), 0L));
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in frame, in host, ActionTarget.ForLocation(southPoint), ResolvedActionTarget.ForLocation(southPoint), 0L));
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in frame, in host, ActionTarget.Self, ResolvedActionTarget.ForObjectId(PlayerId), 0L));

        // 近距离目标在读条到判定之间可能横移 0.6y（3y 处约 11.3°）：84°−11.3°>72° 仍安全；82°−11.3°<72° 不放行。
        var narrowFrame = MakeFrameWithTargetAt(playerPos: Vector3.Zero, bearingRad: 84f * MathF.PI / 180f, distance: 3f, nowMs: 10_000L);
        var narrowTarget = ResolvedActionTarget.ForObjectId(BossId);
        var narrowHost = MakeHost(narrowFrame, snapshot, suppressOld: true);
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in narrowFrame, in narrowHost, ActionTarget.CurrentTarget, narrowTarget, 1_000L));
        var boundaryFrame = MakeFrameWithTargetAt(playerPos: Vector3.Zero, bearingRad: 82f * MathF.PI / 180f, distance: 3f, nowMs: 10_000L);
        var boundaryHost = MakeHost(boundaryFrame, snapshot, suppressOld: true);
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in boundaryFrame, in boundaryHost, ActionTarget.CurrentTarget, narrowTarget, 1_000L));
    }

    [Fact]
    public void QueuedGcdWithStartDelayBlockedWhenExecutionEntersGazeWindow_BuiltInAndBmr()
    {
        // 1. 内置机制快照：凝视判定在 10.80s，默认预锁 0.65s → 有效禁弧窗 [10.15s, 11.05s]。
        //    当前时刻 10.00s 尚未进入禁弧窗，但排队 450ms 的瞬发 GCD 将在 10.45s 才真正自动面向目标并吃凝视。
        var gazeSnapshot = new FacingConstraintSnapshot();
        gazeSnapshot.Begin(10.0f, available: true);
        Assert.True(gazeSnapshot.TryAddArc(Arc(0f, MathF.PI * 0.35f, activate: 10.80f, expire: 11.05f, FacingConstraintReason.Gaze, key: 901UL)));
        gazeSnapshot.Seal(LatencyBudgetModel.Default);

        var northFrame = MakeFrame(playerPos: Vector3.Zero, targetPos: new Vector3(0f, 0f, 5f), nowMs: 10_000L);
        var southFrame = MakeFrame(playerPos: Vector3.Zero, targetPos: new Vector3(0f, 0f, -5f), nowMs: 10_000L);
        var bossTarget = ResolvedActionTarget.ForObjectId(BossId);

        var immediateHost = MakeHost(northFrame, gazeSnapshot, suppressOld: false) with { StartDelayMs = 0L };
        var queuedHost = MakeHost(northFrame, gazeSnapshot, suppressOld: false) with { StartDelayMs = 450L };

        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in northFrame, in immediateHost, ActionTarget.CurrentTarget, bossTarget, 0L, ActionKind.Gcd));
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in northFrame, in queuedHost, ActionTarget.CurrentTarget, bossTarget, 0L, ActionKind.Gcd));
        // oGCD 不受 GCD 排队延迟影响，当前 10.00s 仍可立即安全插出。
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in northFrame, in queuedHost, ActionTarget.CurrentTarget, bossTarget, 0L, ActionKind.Ogcd));
        // 朝向背对凝视源的安全目标时，即使排队 GCD 落入凝视窗也不误拦。
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in southFrame, in queuedHost, ActionTarget.CurrentTarget, bossTarget, 0L, ActionKind.Gcd));

        // 2. BMR 回退路径（无 FacingGate 快照）：凝视剩 950ms（> 750ms，故 SuppressTargetFacingActions=false），
        //    排队 450ms 的瞬发 GCD 会在剩 500ms（<= 750ms）时触发自动转向，必须提前拦截。
        var bmrQueuedHost = new ExecutionHostState(10_000L, PlayerId, 450f, 2_500f, 0f, IsCasting: false)
        {
            StartDelayMs = 450L,
            SuppressTargetFacingActions = false,
            ForbiddenDirectionsNextInMs = 950L,
            FacingGate = null
        };
        Assert.True(FacingGateEvaluator.BlocksTargetFacing(in northFrame, in bmrQueuedHost, ActionTarget.CurrentTarget, bossTarget, 0L, ActionKind.Gcd));
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in northFrame, in bmrQueuedHost, ActionTarget.CurrentTarget, bossTarget, 0L, ActionKind.Ogcd));
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in northFrame, in bmrQueuedHost, ActionTarget.Self, ResolvedActionTarget.ForObjectId(PlayerId), 0L, ActionKind.Gcd));

        // 凝视尚远（1500ms > 750 + 450ms）：排队 GCD 可在凝视锁向前完成，放行。
        var bmrFarHost = bmrQueuedHost with { ForbiddenDirectionsNextInMs = 1_500L };
        Assert.False(FacingGateEvaluator.BlocksTargetFacing(in northFrame, in bmrFarHost, ActionTarget.CurrentTarget, bossTarget, 0L, ActionKind.Gcd));
    }

    // ───────────────────────── 位移归属跟踪器 ─────────────────────────

    private static AttemptId Attempt(long sequence = 1L) => new(1L, sequence);

    private static DisplacementExpectation Expectation(
        long expiryMs = 5_000L,
        bool fireAndForget = false,
        Vector2? origin = null,
        Vector2? landing = null,
        float radius = 0.6f,
        int generation = 2,
        long session = 7L,
        uint actualId = OnslaughtId,
        long sequence = 1L) => new()
    {
        Attempt = Attempt(sequence),
        Session = session,
        Generation = generation,
        ActualId = actualId,
        OriginXZ = origin ?? Vector2.Zero,
        ExpectedLandingXZ = landing ?? new Vector2(10f, 0f),
        ExpectedRadiusYalms = radius,
        ExpiryMs = expiryMs,
        IsFireAndForget = fireAndForget,
        IsBlink = false
    };

    [Fact]
    public void LandingConfirmedOnlyAfterReceiptThenMatchingSafeCoordinate()
    {
        var tracker = new DisplacementAttributionTracker();
        var expectation = Expectation();
        tracker.Begin(in expectation);
        Assert.Equal(expectation.Attempt, tracker.ActiveExpectation.Attempt);
        Assert.Equal(7L, tracker.ActiveExpectation.Session);
        Assert.Equal(2, tracker.ActiveExpectation.Generation);
        Assert.Equal(OnslaughtId, tracker.ActiveExpectation.ActualId);
        Assert.Equal(Vector2.Zero, tracker.ActiveExpectation.OriginXZ);
        Assert.Equal(new Vector2(10f, 0f), tracker.ActiveExpectation.ExpectedLandingXZ);
        Assert.Equal(5_000L, tracker.ActiveExpectation.ExpiryMs);

        // 回执先到、坐标未动：继续等待后续实测，不按预期点提前重锚。
        Assert.Equal(DisplacementAttributionOutcome.ReceiptBeforeLanding, tracker.ObserveReceipt(expectation.Attempt, 1_000L));
        Assert.Equal(DisplacementAttributionOutcome.ReceiptBeforeLanding, tracker.ObservePosition(Vector2.Zero, 1_100L));
        Assert.False(tracker.ReanchorAllowed);
        Assert.True(tracker.HasSpatialExpectation);

        // 滑行中途沿预期路径前进且可通行：仍未确认。
        Assert.Equal(DisplacementAttributionOutcome.ReceiptBeforeLanding, tracker.ObservePosition(new Vector2(5f, 0f), 1_150L, pointWalkable: true, sampleIsLanding: false));
        Assert.False(tracker.ReanchorAllowed);

        // 实测进入预期落点区域且安全：按实测位置（10.1，而非预期 10.0）重锚。
        Assert.Equal(DisplacementAttributionOutcome.ConfirmedLanded, tracker.ObservePosition(new Vector2(10.1f, 0f), 1_200L, pointWalkable: true, landingSafe: true));
        Assert.True(tracker.ReanchorAllowed);
        Assert.Equal(new Vector2(10.1f, 0f), tracker.ReanchorPositionXZ);
        Assert.Equal(DisplacementAttributionPhase.Confirmed, tracker.Phase);
        Assert.False(tracker.HasSpatialExpectation);

        // 后续帧普通实测不再沿用上一帧的重锚许可。
        Assert.Equal(DisplacementAttributionOutcome.None, tracker.ObservePosition(new Vector2(10.2f, 0f), 1_250L));
        Assert.False(tracker.ReanchorAllowed);
    }

    [Fact]
    public void CoordinateBeforeReceiptIsOnlyOrdinaryCorrectionAndLateReceiptDoesNotReanchor()
    {
        var tracker = new DisplacementAttributionTracker();
        var expectation = Expectation();
        tracker.Begin(in expectation);

        // 坐标先到：只作普通实测纠偏，不归因为本动作位移且清除预期。
        var beforeReceipt = tracker.ObservePosition(new Vector2(10f, 0f), 1_100L, pointWalkable: true, landingSafe: true);
        Assert.Equal(DisplacementAttributionOutcome.CoordinateBeforeReceipt, beforeReceipt);
        Assert.False(tracker.ReanchorAllowed);
        Assert.False(tracker.HasSpatialExpectation);

        // 迟到回执不再恢复预期、不再重锚。
        Assert.Equal(DisplacementAttributionOutcome.LateIgnored, tracker.ObserveReceipt(expectation.Attempt, 1_200L));
        Assert.False(tracker.ReanchorAllowed);
        Assert.Equal(DisplacementAttributionOutcome.LateIgnored, tracker.ObservePosition(new Vector2(10f, 0f), 1_250L));
        Assert.False(tracker.ReanchorAllowed);
    }

    [Fact]
    public void FireAndForgetConfirmedSameFrameButNotLandedDoesNotReanchorOrCloseSpatialExpectation()
    {
        var tracker = new DisplacementAttributionTracker();
        var expectation = Expectation(expiryMs: 2_000L, fireAndForget: true);
        tracker.Begin(in expectation);

        // 提交当帧确认（FireAndForget）：回执已到但仍在起点 → 不重锚、不关危险检查。
        Assert.Equal(DisplacementAttributionOutcome.ReceiptBeforeLanding, tracker.ObserveReceipt(expectation.Attempt, 1_000L));
        Assert.Equal(DisplacementAttributionOutcome.ReceiptBeforeLanding, tracker.ObservePosition(Vector2.Zero, 1_050L));
        Assert.False(tracker.ReanchorAllowed);
        Assert.True(tracker.HasSpatialExpectation);
        Assert.True(tracker.ReceiptObserved);
        Assert.Equal(DisplacementAttributionPhase.Pending, tracker.Phase);

        // 到期只清空间预期，不改写账本终态。
        Assert.Equal(DisplacementAttributionOutcome.Expired, tracker.Expire(2_100L));
        Assert.Equal(DisplacementAttributionPhase.Cleared, tracker.Phase);
        Assert.False(tracker.HasSpatialExpectation);
        Assert.False(tracker.ReanchorAllowed);
        Assert.Equal(DisplacementAttributionOutcome.LateIgnored, tracker.ObserveReceipt(expectation.Attempt, 2_200L));
        Assert.Equal(DisplacementAttributionOutcome.LateIgnored, tracker.ObservePosition(new Vector2(10f, 0f), 2_200L));
    }

    [Fact]
    public void LedgerTerminalStateRemainsConfirmedWhenSpatialExpectationExpires()
    {
        var tracker = new DisplacementAttributionTracker();
        var attempt = Attempt(sequence: 9L);
        var attemptRecord = new ActionAttempt(
            attempt,
            ActorId: PlayerId,
            new ActionCatalogKey("mechanics.onslaught"),
            ActionKind.Ogcd,
            ActualId: OnslaughtId,
            ActionLane.Ogcd,
            TargetObjectId: BossId,
            SubmittedAfterEventSequence: 0L,
            DeadlineMs: 2_000L,
            State: ActionAttemptState.Submitted,
            GcdCycle: 1L,
            Source: "test")
        {
            SubmittedAtMs = 1_000L,
            ConfirmPolicy = ConfirmPolicy.FireAndForget
        };
        var ledger = new AttemptLedger(attemptCapacity: 8, historyCapacity: 16);
        ledger.Add(attemptRecord);
        ledger.ConfirmNow(attempt, (_, _, _) => { }, occurredAtMs: 1_000L);
        Assert.Equal(ActionAttemptState.Confirmed, ledger.Attempts[0].State);

        var expectation = Expectation(expiryMs: 2_000L, fireAndForget: true, sequence: 9L);
        tracker.Begin(in expectation);
        tracker.ObserveReceipt(attempt, 1_000L);
        Assert.Equal(DisplacementAttributionOutcome.Expired, tracker.Expire(2_500L));
        Assert.False(tracker.HasSpatialExpectation);
        Assert.False(tracker.ReanchorAllowed);

        // 到期只清空间预期：账本终态保持 Confirmed，不产生 TimedOut/其它改写。
        Assert.Equal(ActionAttemptState.Confirmed, ledger.Attempts[0].State);
        Assert.Single(ledger.Attempts);
    }

    [Fact]
    public void SlideAcrossPitOutOfBoundsAndInPitLandingAreNotMisattributed()
    {
        // 1. 滑行中途观测到不可行走点（跨坑）：清除预期，落到对岸也不得确认。
        var pit = new DisplacementAttributionTracker();
        var pitExpectation = Expectation(landing: new Vector2(10f, 0f), radius: 0.6f);
        pit.Begin(in pitExpectation);
        pit.ObserveReceipt(pitExpectation.Attempt, 1_000L);
        Assert.Equal(DisplacementAttributionOutcome.CrossedUnsafeGround, pit.ObservePosition(new Vector2(5f, 0f), 1_100L, pointWalkable: false, sampleIsLanding: false));
        Assert.False(pit.ReanchorAllowed);
        Assert.Equal(DisplacementAttributionOutcome.LateIgnored, pit.ObservePosition(new Vector2(10f, 0f), 1_200L, pointWalkable: true, landingSafe: true));
        Assert.False(pit.ReanchorAllowed);

        // 2. 落点在预期区域内但越界/坑内（落点不安全）：清除预期、不重锚。
        var unsafeLanding = new DisplacementAttributionTracker();
        var unsafeExpectation = Expectation();
        unsafeLanding.Begin(in unsafeExpectation);
        unsafeLanding.ObserveReceipt(unsafeExpectation.Attempt, 1_000L);
        Assert.Equal(DisplacementAttributionOutcome.UnsafeLanding, unsafeLanding.ObservePosition(new Vector2(10f, 0f), 1_200L, pointWalkable: true, landingSafe: false));
        Assert.False(unsafeLanding.ReanchorAllowed);
        Assert.Equal(DisplacementAttributionPhase.Cleared, unsafeLanding.Phase);

        // 3. 落在预期区域之外（越界/不符）：清除预期、不重锚。
        var outOfRegion = new DisplacementAttributionTracker();
        var outExpectation = Expectation(radius: 0.5f);
        outOfRegion.Begin(in outExpectation);
        outOfRegion.ObserveReceipt(outExpectation.Attempt, 1_000L);
        Assert.Equal(DisplacementAttributionOutcome.LandingMismatch, outOfRegion.ObservePosition(new Vector2(16f, 0f), 1_200L, pointWalkable: true, landingSafe: true));
        Assert.False(outOfRegion.ReanchorAllowed);
    }

    [Fact]
    public void KnockbackOverlapAllySwapAndLateEventsDoNotConfirmDisplacement()
    {
        // 1. 击退重叠：在途预期清除，随后坐标变化不得归因为本位移。
        var knockback = new DisplacementAttributionTracker();
        var kbExpectation = Expectation();
        knockback.Begin(in kbExpectation);
        knockback.ObserveReceipt(kbExpectation.Attempt, 1_000L);
        Assert.Equal(DisplacementAttributionOutcome.KnockbackOverlap, knockback.ObserveKnockback(1_100L));
        Assert.False(knockback.ReanchorAllowed);
        Assert.Equal(DisplacementAttributionOutcome.LateIgnored, knockback.ObservePosition(new Vector2(10f, 0f), 1_150L, pointWalkable: true, landingSafe: true));
        Assert.False(knockback.ReanchorAllowed);

        // 2. 队友换位/其它位移：落点与预期不符 → 清除，不重锚。
        var allySwap = new DisplacementAttributionTracker();
        var swapExpectation = Expectation(origin: new Vector2(0f, 0f), landing: new Vector2(8f, 0f), radius: 0.6f);
        allySwap.Begin(in swapExpectation);
        allySwap.ObserveReceipt(swapExpectation.Attempt, 1_000L);
        // 实际被推到侧后方（队友位置改变/击退偏移），不在预期落点。
        Assert.Equal(DisplacementAttributionOutcome.LandingMismatch, allySwap.ObservePosition(new Vector2(7f, -5f), 1_200L, pointWalkable: true, landingSafe: true));
        Assert.False(allySwap.ReanchorAllowed);

        // 3. 迟到事件（更晚的真实落点）不得恢复已清除的预期。
        Assert.Equal(DisplacementAttributionOutcome.LateIgnored, allySwap.ObservePosition(new Vector2(8f, 0f), 1_400L, pointWalkable: true, landingSafe: true));
        Assert.False(allySwap.ReanchorAllowed);
    }

    [Fact]
    public void RejectionTimeoutCancellationGenerationAndSessionChangesClearExpectation()
    {
        // 拒绝
        var rejected = new DisplacementAttributionTracker();
        var e1 = Expectation(sequence: 1L);
        rejected.Begin(in e1);
        rejected.ObserveReceipt(e1.Attempt, 1_000L);
        Assert.Equal(DisplacementAttributionOutcome.Rejected, rejected.ObserveRejected(e1.Attempt));
        Assert.False(rejected.HasSpatialExpectation);
        Assert.False(rejected.ReanchorAllowed);
        Assert.Equal(DisplacementAttributionOutcome.LateIgnored, rejected.ObservePosition(new Vector2(10f, 0f), 1_100L));

        // 超时
        var timedOut = new DisplacementAttributionTracker();
        var e2 = Expectation(sequence: 2L);
        timedOut.Begin(in e2);
        timedOut.ObserveReceipt(e2.Attempt, 1_000L);
        Assert.Equal(DisplacementAttributionOutcome.TimedOut, timedOut.ObserveTimedOut(e2.Attempt));
        Assert.False(timedOut.ReanchorAllowed);
        Assert.Equal(DisplacementAttributionOutcome.LateIgnored, timedOut.ObserveReceipt(e2.Attempt, 1_200L));

        // 取消
        var cancelled = new DisplacementAttributionTracker();
        var e3 = Expectation(sequence: 3L);
        cancelled.Begin(in e3);
        cancelled.ObserveReceipt(e3.Attempt, 1_000L);
        Assert.Equal(DisplacementAttributionOutcome.Cancelled, cancelled.ObserveCancelled(e3.Attempt));
        Assert.False(cancelled.HasSpatialExpectation);
        Assert.False(cancelled.ReanchorAllowed);

        // 换代（generation 变化）
        var generation = new DisplacementAttributionTracker();
        var e4 = Expectation(sequence: 4L, generation: 2, session: 7L);
        generation.Begin(in e4);
        generation.ObserveReceipt(e4.Attempt, 1_000L);
        Assert.Equal(DisplacementAttributionOutcome.GenerationChanged, generation.ObserveContext(session: 7L, generation: 3));
        Assert.False(generation.ReanchorAllowed);
        Assert.Equal(DisplacementAttributionOutcome.LateIgnored, generation.ObservePosition(new Vector2(10f, 0f), 1_100L));

        // 会话更换（session 变化）
        var session = new DisplacementAttributionTracker();
        var e5 = Expectation(sequence: 5L, session: 7L);
        session.Begin(in e5);
        session.ObserveReceipt(e5.Attempt, 1_000L);
        Assert.Equal(DisplacementAttributionOutcome.SessionChanged, session.ObserveContext(session: 8L, generation: 2));
        Assert.False(session.ReanchorAllowed);
        Assert.False(session.HasSpatialExpectation);

        // 其它 attempt 的终态/回执不影响当前预期，也不得借此重锚。
        var other = new DisplacementAttributionTracker();
        var e6 = Expectation(sequence: 6L);
        other.Begin(in e6);
        other.ObserveReceipt(e6.Attempt, 1_000L);
        Assert.Equal(DisplacementAttributionOutcome.None, other.ObserveRejected(Attempt(99L)));
        Assert.Equal(DisplacementAttributionOutcome.LateIgnored, other.ObserveReceipt(Attempt(99L), 1_100L));
        Assert.True(other.HasSpatialExpectation);
        Assert.False(other.ReanchorAllowed);
    }

    [Theory]
    [InlineData(1_199L, DisplacementAttributionOutcome.ReceiptBeforeLanding, DisplacementAttributionOutcome.ConfirmedLanded)]
    [InlineData(1_200L, DisplacementAttributionOutcome.Expired, DisplacementAttributionOutcome.Expired)]
    public void ReceiptsAndLandingsUseAnExclusiveDeadline(
        long observedAt, DisplacementAttributionOutcome receipt, DisplacementAttributionOutcome landing)
    {
        var expectation = Expectation(expiryMs: 1_200L);
        var waiting = new DisplacementAttributionTracker();
        waiting.Begin(in expectation);
        Assert.Equal(receipt, waiting.ObserveReceipt(expectation.Attempt, observedAt));

        var dispatched = new DisplacementAttributionTracker();
        dispatched.Begin(in expectation);
        dispatched.ObserveReceipt(expectation.Attempt, 1_000L);
        Assert.Equal(landing, dispatched.ObservePosition(expectation.ExpectedLandingXZ, observedAt));
        Assert.Equal(landing == DisplacementAttributionOutcome.ConfirmedLanded, dispatched.ReanchorAllowed);
    }

    [Fact]
    public void UnknownExpectedGeometryDisablesSpecialReanchor()
    {
        var tracker = new DisplacementAttributionTracker();
        var invalid = Expectation() with { ExpectedLandingXZ = new Vector2(float.NaN, 0f) };
        tracker.Begin(in invalid);
        Assert.False(tracker.HasExpectation);
        Assert.False(tracker.ReanchorAllowed);

        // 不可靠几何不启用特殊重锚：后续坐标变化只按普通实测，不再确认成功。
        var outcome = tracker.ObservePosition(new Vector2(10f, 0f), 1_100L);
        Assert.Equal(DisplacementAttributionOutcome.None, outcome);
        Assert.False(tracker.ReanchorAllowed);
    }

    [Fact]
    public void HostCoordinatorRecordsExpectationOnAcceptedAndOnlyReanchorsOnSafeMatchedLanding()
    {
        var coordinator = new MechanicsActuationCoordinator();
        var request = new MobilityScheduleRequest(
            OnslaughtId,
            MobilityTier.Tier0PureUtility,
            MobilityUsageFlags.Evade,
            MobilityExecutionPolicy.Conservative,
            EarliestMs: 1_000L,
            PonrMs: 1_500L,
            DeadlineMs: 4_000L);

        // 仅发布预约尚未受理：不建立位移预期。
        coordinator.PublishPendingMobility(in request, Vector2.Zero, new Vector2(10f, 0f), isBlink: false, expiryMs: 4_000L, session: 7L);
        Assert.False(coordinator.HasDisplacementExpectation);

        // 受理并记账后登记 (attempt, session, actualId, origin, expected landing, expiry)；回执已到但未落地。
        coordinator.ConfirmMobilityActionSubmitted(OnslaughtId, 1_000L, new AttemptId(1L, 1L));
        Assert.True(coordinator.HasDisplacementExpectation);
        Assert.Equal(DisplacementAttributionPhase.Pending, coordinator.DisplacementPhase);
        Assert.Equal(DisplacementAttributionOutcome.ReceiptBeforeLanding, coordinator.LastDisplacementOutcome);
        Assert.False(coordinator.LastDisplacementReanchorAllowed);

        // 坐标未变 → 仍不重锚；实际落点匹配且安全 → 才允许按实测位置重锚。
        coordinator.ObserveDisplacement(1_100L, 7L, coordinator.MobilityGeneration, Vector2.Zero, pointWalkable: true, landingSafe: true, knockbackOverlap: false);
        Assert.False(coordinator.LastDisplacementReanchorAllowed);
        Assert.Equal(DisplacementAttributionOutcome.ConfirmedLanded,
            coordinator.ObserveDisplacement(1_200L, 7L, coordinator.MobilityGeneration, new Vector2(10.1f, 0f), pointWalkable: true, landingSafe: true, knockbackOverlap: false));
        Assert.True(coordinator.LastDisplacementReanchorAllowed);
        Assert.Equal(new Vector2(10.1f, 0f), coordinator.LastDisplacementReanchorPositionXZ);

        // 下一帧普通实测不再沿用重锚许可。
        coordinator.ObserveDisplacement(1_250L, 7L, coordinator.MobilityGeneration, new Vector2(10.1f, 0f), pointWalkable: true, landingSafe: true, knockbackOverlap: false);
        Assert.False(coordinator.LastDisplacementReanchorAllowed);

        // 击退重叠帧清除预期，不得把随后的坐标变化当成本动作成功位移。
        var knockbackCoordinator = new MechanicsActuationCoordinator();
        knockbackCoordinator.PublishPendingMobility(in request, Vector2.Zero, new Vector2(10f, 0f), isBlink: false, expiryMs: 4_000L, session: 7L);
        knockbackCoordinator.ConfirmMobilityActionSubmitted(OnslaughtId, 1_000L, new AttemptId(1L, 2L));
        Assert.Equal(DisplacementAttributionOutcome.KnockbackOverlap,
            knockbackCoordinator.ObserveDisplacement(1_100L, 7L, knockbackCoordinator.MobilityGeneration, Vector2.Zero, pointWalkable: true, landingSafe: true, knockbackOverlap: true));
        Assert.False(knockbackCoordinator.LastDisplacementReanchorAllowed);
        Assert.Equal(DisplacementAttributionOutcome.LateIgnored,
            knockbackCoordinator.ObserveDisplacement(1_200L, 7L, knockbackCoordinator.MobilityGeneration, new Vector2(10f, 0f), pointWalkable: true, landingSafe: true, knockbackOverlap: false));
        Assert.False(knockbackCoordinator.LastDisplacementReanchorAllowed);
    }

    [Theory]
    [InlineData(ActionAttemptState.Rejected, DisplacementAttributionOutcome.Rejected)]
    [InlineData(ActionAttemptState.TimedOut, DisplacementAttributionOutcome.TimedOut)]
    [InlineData(ActionAttemptState.Cancelled, DisplacementAttributionOutcome.Cancelled)]
    public void CoordinatorNotifyMobilityAttemptTerminal_ClearsExpectationAndDedupLockForMatchingAttemptOnly(
        ActionAttemptState terminalState,
        DisplacementAttributionOutcome expectedOutcome)
    {
        var coordinator = new MechanicsActuationCoordinator();
        var request = new MobilityScheduleRequest(
            OnslaughtId,
            MobilityTier.Tier0PureUtility,
            MobilityUsageFlags.Evade,
            MobilityExecutionPolicy.Conservative,
            EarliestMs: 1_000L,
            PonrMs: 1_500L,
            DeadlineMs: 4_000L);
        var attempt = new AttemptId(1L, 10L);
        coordinator.PublishPendingMobility(in request, Vector2.Zero, new Vector2(10f, 0f), isBlink: false, expiryMs: 4_000L, session: 7L);
        coordinator.ConfirmMobilityActionSubmitted(OnslaughtId, 1_000L, attempt);
        Assert.True(coordinator.HasDisplacementExpectation);
        Assert.Equal(OnslaughtId, coordinator.LastConfirmedMobilityActionId);

        // 不匹配的 attempt 不得清预期或去重锁。
        coordinator.NotifyMobilityAttemptTerminal(new AttemptId(1L, 99L), terminalState, 1_050L);
        Assert.True(coordinator.HasDisplacementExpectation);
        Assert.Equal(OnslaughtId, coordinator.LastConfirmedMobilityActionId);

        // Confirmed 非失败终态不得清预期或去重锁。
        coordinator.NotifyMobilityAttemptTerminal(attempt, ActionAttemptState.Confirmed, 1_060L);
        Assert.True(coordinator.HasDisplacementExpectation);
        Assert.Equal(OnslaughtId, coordinator.LastConfirmedMobilityActionId);

        // 匹配的失败终态（Rejected/TimedOut/Cancelled）清理预期与确认/去重锁。
        coordinator.NotifyMobilityAttemptTerminal(attempt, terminalState, 1_100L);
        Assert.False(coordinator.HasDisplacementExpectation);
        Assert.Equal(expectedOutcome, coordinator.LastDisplacementOutcome);
        Assert.Equal(0u, coordinator.LastConfirmedMobilityActionId);
        Assert.Equal(long.MinValue, coordinator.LastConfirmedMobilityAtMs);
    }

    [Theory]
    [InlineData(ActionAttemptState.Rejected, DisplacementAttributionOutcome.Rejected)]
    [InlineData(ActionAttemptState.TimedOut, DisplacementAttributionOutcome.TimedOut)]
    [InlineData(ActionAttemptState.Cancelled, DisplacementAttributionOutcome.Cancelled)]
    public void JobDashFailurePreservesOtherAttemptsWithTheSameAction(
        ActionAttemptState state, DisplacementAttributionOutcome expected)
    {
        var coordinator = new MechanicsActuationCoordinator();
        var request = new MobilityScheduleRequest(
            OnslaughtId,
            MobilityTier.Tier0PureUtility,
            MobilityUsageFlags.Evade,
            MobilityExecutionPolicy.Conservative,
            EarliestMs: 1_000L,
            PonrMs: 1_500L,
            DeadlineMs: 4_000L);
        var scheduled = Attempt(10L);
        coordinator.PublishPendingMobility(in request, Vector2.Zero, new(0f, 9f), false, 4_000L, 1L);
        coordinator.ConfirmMobilityActionSubmitted(OnslaughtId, 1_000L, scheduled);
        var later = request with { EarliestMs = 1_400L };
        coordinator.PublishPendingMobility(in later, Vector2.Zero, new(0f, 9f), false, 4_000L, 1L);
        var ordinary = new ActionAttempt(Attempt(11L), PlayerId, new("job.onslaught"),
            ActionKind.Ogcd, OnslaughtId, ActionLane.Ogcd, BossId, 0L, 2_000L, ActionAttemptState.Submitted)
        {
            SubmittedAtMs = 1_100L
        };
        ((IMobilityScheduleSource)coordinator).ConfirmUnscheduledMovement(in ordinary, 1L, Vector2.Zero, new(0f, 9f), false);
        coordinator.NotifyMobilityAttemptTerminal(ordinary.Id, state, 1_150L);
        Assert.Equal(expected, coordinator.LastDisplacementOutcome);
        Assert.False(coordinator.HasDisplacementExpectation);
        Assert.Equal(OnslaughtId, coordinator.LastConfirmedMobilityActionId);
        Assert.Equal(1_000L, coordinator.LastConfirmedMobilityAtMs);
        Assert.Equal(later, coordinator.PendingMobilityRequest);
        Assert.False(coordinator.ShouldCancelPendingMobility);
        coordinator.NotifyMobilityAttemptTerminal(scheduled, state, 1_200L);
        Assert.Equal(0u, coordinator.LastConfirmedMobilityActionId);
        Assert.Equal(later, coordinator.PendingMobilityRequest);
    }

    private static ServiceProvider CreateMovementHost(
        Configuration config, MechanicsWorldHintsChannel channel, MechanicsActuationCoordinator coordinator)
    {
        var world = new SimulatedCombatWorld();
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(_ => new MockDalamudHost(world));
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton(config);
        services.AddSingleton<IWorldHintsProvider>(new CompositeWorldHintsProvider(channel));
        services.AddSingleton(coordinator);
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void JobDashReanchorsOnceWithoutInterruptingSurvivalSprintOrDelayedReturn(bool sprint)
    {
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoSprintEnabled = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.MobilityPolicy = MobilityExecutionPolicy.Conservative;
        var channel = new MechanicsWorldHintsChannel();
        channel.Publish(default, 1_000L);
        var coordinator = new MechanicsActuationCoordinator();
        using var encounter = new EncounterHost(config, computeClock: new ZeroComputeClock());
        var bridge = new TacticalActuationBridge(config, encounter, channel, coordinator);
        using var provider = CreateMovementHost(config, channel, coordinator);
        var service = provider.GetRequiredService<CombatRoutineService>();
        bridge.SetCombatRoutineServiceForTest(service);
        var perception = new EncounterPerceptionPipeline(config, encounter, new AutoHazardSensor(new EmptyFacingGeometryData()));
        var builder = new CombatObjectiveBuilder(config, encounter);
        using var dispatcher = new MechanicsSolveDispatcher(config, new ZeroComputeClock());
        var planner = new TacticalPlannerRuntime(config, encounter, dispatcher, new MechanicsUnplannedHitTracker());
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var planned = new PlannedMobilityAction
        {
            HasAction = true, ActionId = OnslaughtId, TargetEntityId = BossId,
            EdgeKind = PlannedMobilityEdgeKind.ReEngage, IsSurvivalMandatory = true,
            ExecuteAtSec = 2f, LandingPosXZ = new(0f, 9f)
        };

        CombatFrame Tick(long now, float z, SolverResult result = default)
        {
            var player = new Vector3(0, 0, z);
            var frame = MakeFrame(player, new(0f, 0f, 10f), now);
            var snap = new PerceptionFrameSnapshot
            {
                NowMs = now, NowSec = now / 1000f, InCombat = true, ControlMovement = true,
                PlayerPos3D = player, PlayerXZ = new(0f, z), Arena = arena, Domain = domain
            };
            var objective = new CombatObjectiveFrameOutput
            {
                HasValidTarget = true, MoveSpeedYalmsPerSec = 6f, HasRecentMobilityAction = now > 1_000L
            };
            var solve = new TacticalSolveFrameOutput { Domain = domain, Result = result };
            perception.Sink.BeginFrame(snap.NowSec);
            bridge.ObserveDisplacementBeforeSolve(in frame, in snap, in objective, [], []);
            bridge.Execute(in frame, perception, in snap, builder, in objective, planner, in solve,
                controlMove: true, isCombatPaused: false, isCombatStopped: false);
            return frame;
        }

        var first = Tick(1_000L, 0f, sprint
            ? new SolverResult
            {
                NeedsMove = true, PlanNeedsMove = true, MovePermittedNow = true, WantSprint = true,
                UrgencyTier = GuideUrgencyTier.SprintRequired, Regime = CasterMovementRegime.EmergencyBreak,
                EarliestThreatSec = 1.6f, SlackToDeadlineSec = -0.15f, RequiredMoveDistanceYalms = 8f,
                TargetPoint = new(8f, 0f), NextWaypoint = new(8f, 0f), Tier = SolveTier.L0Analytic
            }
            : new SolverResult { PlanNeedsMove = true, PlannedMobility = planned });
        var reservation = bridge.LastSprintRequest;
        void AssertReserved()
        {
            if (sprint)
            {
                Assert.Equal(SprintSchedulePriority.MandatoryHard, reservation?.Priority);
                Assert.Equal(reservation, bridge.LastSprintRequest);
                Assert.Equal(reservation, service.PendingScheduledSprint);
            }
            else
            {
                Assert.True(bridge.IsDelayingMobilityExecution);
                Assert.Equal(planned, bridge.PendingDelayedMobility);
                Assert.Null(bridge.LastMobilityRequest);
            }
        }

        AssertReserved();
        var attempt = new ActionAttempt(Attempt(10L), PlayerId, new("job.onslaught"),
            ActionKind.Ogcd, OnslaughtId, ActionLane.Ogcd, BossId, 0L, 2_000L, ActionAttemptState.Submitted)
        {
            SubmittedAtMs = 1_000L
        };
        var target = ResolvedActionTarget.ForObjectId(BossId);
        Assert.True(((IActionExecutionHost)service).TrackSubmittedMovement(in first, in attempt, in target, coordinator));
        coordinator.NotifyMobilityAttemptTerminal(attempt.Id, ActionAttemptState.Confirmed, 1_050L);
        Tick(1_100L, 0f);
        AssertReserved();
        Assert.Equal(0u, coordinator.LastConfirmedMobilityActionId);
        Assert.Equal(long.MinValue, coordinator.LastConfirmedMobilityAtMs);
        Assert.True(bridge.HasDisplacementExpectation);
        Assert.False(bridge.LastDisplacementReanchorAllowed);
        Tick(1_200L, 9.1f);
        AssertReserved();
        Assert.True(bridge.LastDisplacementReanchorAllowed);
        Assert.Equal(new Vector2(0f, 9.1f), bridge.LastDisplacementReanchorPositionXZ);
        Assert.False(bridge.HasDisplacementExpectation);
        Tick(1_250L, 9.1f);
        AssertReserved();
        Assert.False(bridge.LastDisplacementReanchorAllowed);
    }

    [Theory]
    [InlineData(7386u, 9.1f, true)]
    [InlineData(7386u, 9.1f, false)]
    [InlineData(7515u, -14.9f)]
    [InlineData(94u, -14.9f)]
    [InlineData(155u, 9.1f)]
    [InlineData(2262u, 12.1f)]
    public void JournaledMovementReanchorsAtObservedPositionOnlyOnce(uint action, float actualZ, bool knockback = false)
    {
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var channel = new MechanicsWorldHintsChannel();
        channel.Publish(default, 1_000L);
        var coordinator = new MechanicsActuationCoordinator();
        using var encounter = new EncounterHost(config, computeClock: new ZeroComputeClock());
        var bridge = new TacticalActuationBridge(config, encounter, channel, coordinator);
        using var provider = CreateMovementHost(config, channel, coordinator);
        var service = provider.GetRequiredService<CombatRoutineService>();
        var frame = MakeFrame(Vector3.Zero, new(0f, 0f, 10f), 1_000L);
        var attempt = new ActionAttempt(Attempt(10L), PlayerId, new("job.mobility"),
            ActionKind.Ogcd, action, ActionLane.Ogcd, BossId, 0L, 2_000L, ActionAttemptState.Submitted)
        {
            SubmittedAtMs = 1_000L
        };
        var target = action == 2262u ? ResolvedActionTarget.ForLocation(new(0f, 0f, 12f)) : ResolvedActionTarget.ForObjectId(BossId);
        Assert.True(((IActionExecutionHost)service).TrackSubmittedMovement(in frame, in attempt, in target, coordinator));
        Assert.True(coordinator.HasDisplacementExpectation);
        coordinator.NotifyMobilityAttemptTerminal(attempt.Id, ActionAttemptState.Confirmed, 1_050L);
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var origin = new PerceptionFrameSnapshot { NowMs = 1_100L, NowSec = 1.1f, Domain = domain };
        bridge.ObserveDisplacementBeforeSolve(in frame, in origin, default, [], []);
        Assert.False(bridge.LastDisplacementReanchorAllowed);
        var landed = new PerceptionFrameSnapshot
        {
            NowMs = 1_200L, NowSec = 1.2f, PlayerXZ = new(0f, actualZ), Domain = domain
        };
        bridge.ObserveDisplacementBeforeSolve(in frame, in landed, default, [], []);
        Assert.True(bridge.LastDisplacementReanchorAllowed);
        Assert.Equal(landed.PlayerXZ, bridge.LastDisplacementReanchorPositionXZ);
        var next = new CombatObjectiveFrameOutput { HasActiveUnexemptLocalKnockback = knockback };
        bridge.ObserveDisplacementBeforeSolve(in frame, in landed, in next, [], []);
        Assert.False(bridge.LastDisplacementReanchorAllowed);
    }

    [Theory]
    [InlineData(null, ErrorCode.None, DisplacementAttributionOutcome.UnsafeLanding)]
    [InlineData(CombatEventKind.ActionRejected, ErrorCode.None, DisplacementAttributionOutcome.Rejected)]
    [InlineData(CombatEventKind.CastCancelled, ErrorCode.None, DisplacementAttributionOutcome.Cancelled)]
    [InlineData(CombatEventKind.ActionEffect, ErrorCode.RequestNotAccepted, DisplacementAttributionOutcome.Rejected)]
    [InlineData(CombatEventKind.RequestAccepted, ErrorCode.RequestNotAccepted, DisplacementAttributionOutcome.Rejected)]
    [InlineData(CombatEventKind.RequestAccepted, ErrorCode.None, DisplacementAttributionOutcome.ConfirmedLanded)]
    [InlineData(CombatEventKind.ActionRejected, ErrorCode.None, DisplacementAttributionOutcome.ConfirmedLanded, true)]
    [InlineData(CombatEventKind.CastCancelled, ErrorCode.None, DisplacementAttributionOutcome.ConfirmedLanded, true)]
    [InlineData(CombatEventKind.ActionEffect, ErrorCode.RequestNotAccepted, DisplacementAttributionOutcome.ConfirmedLanded, true)]
    [InlineData(CombatEventKind.ActionRejected, ErrorCode.None, DisplacementAttributionOutcome.ConfirmedLanded, false, 999L)]
    [InlineData(CombatEventKind.ActionRejected, ErrorCode.None, DisplacementAttributionOutcome.Rejected, false, 1_000L)]
    public void LandingHonorsTheSameFrameResultAndFutureHazards(
        CombatEventKind? kind, ErrorCode error, DisplacementAttributionOutcome expected, bool unrelatedTarget = false, long observedAtMs = 1_150L)
    {
        var config = new Configuration();
        var coordinator = new MechanicsActuationCoordinator();
        using var encounter = new EncounterHost(config, computeClock: new ZeroComputeClock());
        var bridge = new TacticalActuationBridge(config, encounter, new MechanicsWorldHintsChannel(), coordinator);
        var frame = MakeFrame(new(0f, 0f, 9f), new(0f, 0f, 10f), 1_200L);
        var attempt = new ActionAttempt(Attempt(10L), PlayerId, new("job.onslaught"),
            ActionKind.Ogcd, OnslaughtId, ActionLane.Ogcd, BossId, 0L, 2_000L, ActionAttemptState.Submitted)
        {
            SubmittedAtMs = 1_000L
        };
        if (kind is { } eventKind)
        {
            var evt = new CombatEvent(eventKind, PlayerId, OnslaughtId, observedAtMs, 0, 1UL, unrelatedTarget ? BossId + 1 : BossId, error);
            frame = frame with { Events = new(950L, 1_200L, default, new[] { evt }) };
        }
        var landing = new Vector2(0f, 9f);
        ((IMobilityScheduleSource)coordinator).ConfirmUnscheduledMovement(in attempt, 1L, Vector2.Zero, landing, false);
        var perception = new PerceptionFrameSnapshot
        {
            NowMs = 1_200L, NowSec = 1.2f,
            PlayerXZ = landing, Domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f))
        };
        var circle = HazardPrimitive.CreateCircle(landing, 2f, 1.5f, 2f, id: 123u);
        bridge.ObserveDisplacementBeforeSolve(in frame, in perception, default, [], kind.HasValue ? [] : [circle]);
        Assert.Equal(expected == DisplacementAttributionOutcome.ConfirmedLanded, bridge.LastDisplacementReanchorAllowed);
        Assert.False(bridge.HasDisplacementExpectation);
        Assert.Equal(expected, bridge.LastDisplacementOutcome);
    }

    [Fact]
    public void ReanchorDiscardsOldPlansOnlyAtMatchingWalkableLanding()
    {
        var guard = new SyncRealtimeGuard();
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var plan = new CommittedTrajectoryPlan { Epoch = 2UL, Generation = 1, IsValid = true };
        Assert.True(guard.AdoptSyncPlan(plan, 2UL));
        plan.Generation = 2;
        Assert.True(guard.StageCandidatePlan(plan, 2UL));
        Assert.False(guard.TryReanchorAfterDisplacement(new(3f, 0f), Vector2.Zero, in domain, 1f));
        Assert.False(guard.TryReanchorAfterDisplacement(new(30f, 0f), new(30f, 0f), in domain, 1f));
        Assert.True(guard.TryGetActivePlan(out var active));
        Assert.Equal(1, active.Generation);
        Assert.True(guard.TryReanchorAfterDisplacement(new(3f, 0f), new(3f, 0f), in domain, 1f));
        Assert.False(guard.TryGetActivePlan(out _));
        plan.Generation = 1;
        Assert.True(guard.StageCandidatePlan(plan, 2UL));
    }

    // ───────────────────────── 测试辅助 ─────────────────────────

    private static ExecutionHostState MakeHost(in CombatFrame frame, FacingConstraintSnapshot snapshot, bool suppressOld) =>
        new ExecutionHostState(frame.Header.SampledAtMs, PlayerId, 0f, 2_500f, 0f, IsCasting: false)
        {
            SuppressTargetFacingActions = suppressOld,
            FacingGate = snapshot
        };

    private static CombatFrame FrameWithPlayer() => MakeFrame(
        playerPos: Vector3.Zero,
        targetPos: new Vector3(0f, 0f, 5f),
        nowMs: 10_000L);

    private static CombatFrame MakeFrame(
        Vector3 playerPos,
        Vector3 targetPos,
        long nowMs,
        Vector3? gazeSourcePos = null)
    {
        var entities = new List<EntitySnapshot>
        {
            MakeEntity(BossId, targetPos, isHostile: true)
        };
        if (gazeSourcePos is { } gazePos)
            entities.Add(MakeEntity(SecondEyeId, gazePos, isHostile: true));

        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, 100u, 1UL),
            Player = new PlayerSnapshot(
                PlayerId, JobId.Warrior, 100, playerPos, 0f, 1000u, 1000u, 10_000u, 10_000u,
                IsMoving: false, IsCasting: false, IsDead: false, InCombat: true)
            {
                Role = JobRole.Tank
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 100u,
                DutyState = DutyState.InProgress,
                InCombat = true,
                CombatElapsedMs = 5_000L,
                IsHighEndDuty = true,
                IsPvp = false,
            },
            Entities = entities.ToArray(),
        };
    }

    private static CombatFrame MakeFrameWithTargetAt(Vector3 playerPos, float bearingRad, float distance, long nowMs)
    {
        var targetPos = playerPos + (new Vector3(MathF.Sin(bearingRad), 0f, MathF.Cos(bearingRad)) * distance);
        var frame = MakeFrame(playerPos: playerPos, targetPos: targetPos, nowMs: nowMs);
        return frame with
        {
            Entities = new[] { MakeEntity(BossId, targetPos, isHostile: true) }
        };
    }

    private static EntitySnapshot MakeEntity(ulong objectId, Vector3 position, bool isHostile) => new(
        ObjectId: objectId,
        DataId: 1001u,
        Category: isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
        PositionYalms: position,
        HitboxRadiusYalms: 1f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: 100u,
        MaxHp: 100u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null);

    private sealed class ZeroComputeClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class EmptyFacingGeometryData : IMemApiData
    {
        public string? GetActionName(uint id) => null;
        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint id) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info)
        {
            info = default;
            return false;
        }
    }
}
