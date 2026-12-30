using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using CsCheck;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Formal;

/// <summary>
/// 运动起步锁存（<see cref="MovementStartLatch"/>）、统一运动主权仲裁（<see cref="MovementArbiter"/>）
/// 与位移归属跟踪器（<see cref="DisplacementAttributionTracker"/>）的多步有状态属性测试（<c>CsCheck</c>）。
/// </summary>
public sealed class MovementAndDisplacementStatefulPropertyTests
{
    private enum LatchResetOp : byte
    {
        None = 0,
        ResetKeepSuppression = 1,
        ResetClearSuppression = 2,
    }

    private readonly record struct LatchFrameStep(
        long DtMs,
        bool Active,
        bool StarvationRising,
        bool MovementRequestActive,
        int RequestKey,
        int SessionKey,
        int TargetKey,
        bool ManualTakeover,
        bool ArrivedAndReleased,
        bool IsCasting,
        LatchResetOp ResetOp);

    private sealed class ReferenceStartLatchModel
    {
        public bool IsActive { get; private set; }
        public long ArmedAtMs { get; private set; }
        public long DeadlineMs { get; private set; }
        public int ArmCount { get; private set; }
        public int EarlyReleaseCount { get; private set; }
        public MovementStartLatchRelease ReleaseReason { get; private set; }

        private int _sessionKey;
        private int _requestKey;
        private int _targetKey;
        private bool _suppressed;
        private int _suppressedSessionKey;
        private int _suppressedRequestKey;
        private int _suppressedTargetKey;

        public void Reset(bool clearSuppression)
        {
            IsActive = false;
            ArmedAtMs = 0L;
            DeadlineMs = 0L;
            _sessionKey = 0;
            _requestKey = 0;
            _targetKey = 0;
            ReleaseReason = MovementStartLatchRelease.None;
            if (clearSuppression)
                ClearSuppression();
        }

        public bool Evaluate(in LatchFrameStep s, long nowMs)
        {
            if (!s.Active)
            {
                Release(MovementStartLatchRelease.Inactive);
                return false;
            }

            if (s.ManualTakeover)
            {
                Release(MovementStartLatchRelease.ManualTakeover);
                ClearSuppression();
                return false;
            }

            if (!s.MovementRequestActive)
            {
                Release(MovementStartLatchRelease.RequestRevoked);
                ClearSuppression();
                return false;
            }

            if (s.ArrivedAndReleased)
            {
                Release(MovementStartLatchRelease.ArrivedAndReleased);
                ClearSuppression();
                return false;
            }

            if (IsActive)
            {
                if (s.SessionKey != _sessionKey || s.TargetKey != _targetKey)
                {
                    Release(MovementStartLatchRelease.GenerationOrTargetChanged);
                    ClearSuppression();
                    return false;
                }

                if (s.RequestKey != _requestKey)
                {
                    Release(MovementStartLatchRelease.RequestChanged);
                    ClearSuppression();
                    return false;
                }

                if (nowMs >= DeadlineMs)
                {
                    var expReq = _requestKey;
                    var expSes = _sessionKey;
                    var expTgt = _targetKey;
                    Release(MovementStartLatchRelease.Expired);
                    _suppressed = true;
                    _suppressedRequestKey = expReq;
                    _suppressedSessionKey = expSes;
                    _suppressedTargetKey = expTgt;
                    return false;
                }

                return true;
            }

            if (_suppressed
                && (s.RequestKey != _suppressedRequestKey
                    || s.SessionKey != _suppressedSessionKey
                    || s.TargetKey != _suppressedTargetKey
                    || !s.StarvationRising))
            {
                ClearSuppression();
            }

            if (!s.StarvationRising || _suppressed || s.IsCasting)
                return false;

            IsActive = true;
            ArmedAtMs = nowMs;
            DeadlineMs = nowMs + MovementStartLatch.DefaultHoldMs;
            _sessionKey = s.SessionKey;
            _requestKey = s.RequestKey;
            _targetKey = s.TargetKey;
            ArmCount++;
            ReleaseReason = MovementStartLatchRelease.None;
            return true;
        }

        private void Release(MovementStartLatchRelease reason)
        {
            if (IsActive)
            {
                IsActive = false;
                EarlyReleaseCount++;
            }

            ReleaseReason = reason;
        }

        private void ClearSuppression()
        {
            _suppressed = false;
            _suppressedRequestKey = 0;
            _suppressedSessionKey = 0;
            _suppressedTargetKey = 0;
        }
    }

    /// <summary>
    /// 随机帧序列验证 <see cref="MovementStartLatch"/>：单次持续饥饿至多武装一次（上限 800ms 且不续期、到期后同一饥饿不重武装），
    /// 到达释放、请求撤销、手动接管、暂停或换代时当帧立即解除。
    /// </summary>
    [Fact]
    public void MovementStartLatch_RandomFrameTraces_SingleArmBoundedBy800msAndImmediateRelease()
    {
        var dtGen = Gen.OneOf(
            Gen.Const(0L),
            Gen.Const(1L),
            Gen.Const(16L),
            Gen.Const(50L),
            Gen.Const(180L),
            Gen.Const(400L),
            Gen.Const(799L),
            Gen.Const(800L),
            Gen.Const(801L),
            Gen.Long[5L, 650L]);

        var stepGen = Gen.Select(
            Gen.Select(
                dtGen,
                Gen.Int[0, 9].Select(v => v != 0),
                Gen.Bool,
                Gen.Int[0, 4].Select(v => v != 0),
                Gen.Int[1, 3],
                Gen.Int[1, 3]),
            Gen.Select(
                Gen.Int[1, 3],
                Gen.Int[0, 7].Select(v => v == 0),
                Gen.Int[0, 6].Select(v => v == 0),
                Gen.Int[0, 4].Select(v => v == 0),
                Gen.Int[0, 19]),
            (a, b) => new LatchFrameStep(
                DtMs: a.Item1,
                Active: a.Item2,
                StarvationRising: a.Item3,
                MovementRequestActive: a.Item4,
                RequestKey: a.Item5,
                SessionKey: a.Item6,
                TargetKey: b.Item1,
                ManualTakeover: b.Item2,
                ArrivedAndReleased: b.Item3,
                IsCasting: b.Item4,
                ResetOp: b.Item5 switch
                {
                    0 => LatchResetOp.ResetClearSuppression,
                    1 => LatchResetOp.ResetKeepSuppression,
                    _ => LatchResetOp.None,
                }));

        stepGen.Array[8, 40].Sample(trace =>
        {
            var latch = new MovementStartLatch();
            var model = new ReferenceStartLatchModel();
            var nowMs = 1_000L;

            var inUnbrokenStarvationEpisode = false;
            var epReq = 0;
            var epSes = 0;
            var epTgt = 0;
            var epBaseArmCount = 0;
            long? epArmedAtMs = null;
            var epExpiredOnce = false;

            foreach (var step in trace)
            {
                nowMs += step.DtMs;

                if (step.ResetOp == LatchResetOp.ResetClearSuppression)
                {
                    latch.Reset(clearSuppression: true);
                    model.Reset(clearSuppression: true);
                    inUnbrokenStarvationEpisode = false;
                    epArmedAtMs = null;
                    epExpiredOnce = false;
                }
                else if (step.ResetOp == LatchResetOp.ResetKeepSuppression)
                {
                    latch.Reset(clearSuppression: false);
                    model.Reset(clearSuppression: false);
                    inUnbrokenStarvationEpisode = false;
                    epArmedAtMs = null;
                }

                var eligibleContinuous = step.Active
                    && !step.ManualTakeover
                    && step.MovementRequestActive
                    && !step.ArrivedAndReleased
                    && step.StarvationRising;

                if (!eligibleContinuous
                    || !inUnbrokenStarvationEpisode
                    || step.RequestKey != epReq
                    || step.SessionKey != epSes
                    || step.TargetKey != epTgt)
                {
                    inUnbrokenStarvationEpisode = eligibleContinuous;
                    epReq = step.RequestKey;
                    epSes = step.SessionKey;
                    epTgt = step.TargetKey;
                    epBaseArmCount = latch.ArmCount;
                    epArmedAtMs = latch.IsActive
                        && eligibleContinuous
                        && latch.DeadlineMs > nowMs
                        ? latch.ArmedAtMs
                        : null;
                    epExpiredOnce = false;
                }

                var prevDeadline = latch.IsActive ? latch.DeadlineMs : (long?)null;
                var prevArmed = latch.IsActive;
                var actual = latch.Evaluate(
                    nowMs,
                    step.Active,
                    step.StarvationRising,
                    step.MovementRequestActive,
                    step.RequestKey,
                    step.SessionKey,
                    step.TargetKey,
                    step.ManualTakeover,
                    step.ArrivedAndReleased,
                    step.IsCasting);
                var expected = model.Evaluate(in step, nowMs);

                Assert.Equal(expected, actual);
                Assert.Equal(model.IsActive, latch.IsActive);
                Assert.Equal(model.ArmCount, latch.ArmCount);
                Assert.Equal(model.EarlyReleaseCount, latch.EarlyReleaseCount);
                Assert.Equal(model.ReleaseReason, latch.ReleaseReason);
                Assert.Equal(latch.IsActive && nowMs < latch.DeadlineMs, latch.IsHolding(nowMs));

                // 立即释放不变量：失活、手操、请求撤销或实测到达释放必须当帧清零锁存。
                if (!step.Active || step.ManualTakeover || !step.MovementRequestActive || step.ArrivedAndReleased)
                {
                    Assert.False(actual);
                    Assert.False(latch.IsActive);
                }

                // 锁存上限与单次不续期不变量。
                if (latch.IsActive)
                {
                    Assert.Equal(latch.ArmedAtMs + MovementStartLatch.DefaultHoldMs, latch.DeadlineMs);
                    Assert.InRange(nowMs - latch.ArmedAtMs, 0L, MovementStartLatch.DefaultHoldMs - 1L);
                    if (prevArmed && prevDeadline is { } pd && inUnbrokenStarvationEpisode)
                        Assert.Equal(pd, latch.DeadlineMs);
                }

                if (inUnbrokenStarvationEpisode)
                {
                    Assert.True(
                        latch.ArmCount - epBaseArmCount <= 1,
                        $"Single starvation episode armed more than once: delta={latch.ArmCount - epBaseArmCount}");

                    if (latch.IsActive && epArmedAtMs is null)
                        epArmedAtMs = latch.ArmedAtMs;

                    if (epArmedAtMs is { } armedAt && nowMs >= armedAt + MovementStartLatch.DefaultHoldMs)
                        epExpiredOnce = true;

                    if (epExpiredOnce)
                    {
                        Assert.False(actual);
                        Assert.False(latch.IsActive);
                    }
                }
            }
        }, iter: 250, threads: 1);
    }

    private readonly record struct ArbiterTraceFrame(
        int DtMs,
        float PlayerX,
        bool ManualActive,
        bool AirborneOrTransit,
        bool GameMovementLocked,
        byte MicroKind,
        bool ExternalFacingLock,
        byte CombatKind,
        byte MacroKind,
        bool CastingOutsideSlidecast,
        bool ChannelFreeze,
        float GcdRemainingMs,
        bool NeedStopBeforeCast);

    /// <summary>
    /// 随机多层帧轨迹验证 <see cref="MovementArbiter"/>：玩家手动输入及释放迟滞恒压制自动驱动，
    /// 滞空转场安全锁优先于自动移动层，脱战且无活跃危险/持锁/手操迟滞后绝不无限期饿死宏观寻路。
    /// </summary>
    [Fact]
    public void MovementArbiter_RandomMultiLayerTraces_ManualDominatesAndOutOfCombatNeverStarvesMacro()
    {
        var frameGen = Gen.Select(
            Gen.Select(
                Gen.Int[25, 220],
                Gen.Int[-10, 10].Select(x => (float)x),
                Gen.Int[0, 5].Select(v => v == 0),
                Gen.Int[0, 8].Select(v => v == 0),
                Gen.Int[0, 9].Select(v => v == 0),
                Gen.Byte[0, 4]),
            Gen.Select(
                Gen.Int[0, 6].Select(v => v == 0),
                Gen.Byte[0, 4],
                Gen.Byte[0, 3],
                Gen.Int[0, 4].Select(v => v == 0),
                Gen.Int[0, 7].Select(v => v == 0),
                Gen.OneOf(Gen.Const(0f), Gen.Const(45f), Gen.Const(500f), Gen.Const(1800f)),
                Gen.Bool),
            (a, b) => new ArbiterTraceFrame(
                DtMs: a.Item1,
                PlayerX: a.Item2,
                ManualActive: a.Item3,
                AirborneOrTransit: a.Item4,
                GameMovementLocked: a.Item5,
                MicroKind: a.Item6,
                ExternalFacingLock: b.Item1,
                CombatKind: b.Item2,
                MacroKind: b.Item3,
                CastingOutsideSlidecast: b.Item4,
                ChannelFreeze: b.Item5,
                GcdRemainingMs: b.Item6,
                NeedStopBeforeCast: b.Item7));

        frameGen.Array[10, 28].Sample(frames =>
        {
            var world = new SimulatedCombatWorld();
            var movement = new MockMemApiMovement(world);
            var navigation = new MockMemApiNavigation(world);
            var arbiter = new MovementArbiter(movement, navigation)
            {
                UserOverrideHysteresisSec = 0.40f,
                MicroHoldAfterClearSec = 0.50f,
                ArrivalDeadbandYalms = 0.30f,
            };

            var nowSec = 1.0f;
            var modelUserOverrideUntilSec = float.NegativeInfinity;

            foreach (var f in frames)
            {
                nowSec += f.DtMs / 1000f;
                var playerPos = new Vector3(f.PlayerX, 0f, 0f);
                world.SetPlayer(world.Player with { PositionYalms = playerPos });

                movement.SimulatedUserManualOverride = f.ManualActive;
                movement.SimulatedMovementLock = f.GameMovementLocked;
                if (f.ManualActive)
                    modelUserOverrideUntilSec = nowSec + arbiter.UserOverrideHysteresisSec;

                var micro = f.MicroKind switch
                {
                    1 => new MicroMovementRequest(IsActive: true, HasActiveHazard: true, TargetPoint3D: new Vector3(18f, 0f, 6f)),
                    2 => new MicroMovementRequest(IsActive: false, HasActiveHazard: true, TargetPoint3D: playerPos, IsTurretMode: true),
                    3 => new MicroMovementRequest(IsActive: false, HasActiveHazard: false, TargetPoint3D: playerPos, LockedFacingRad: 1.25f, PreferFacingOverMove: true),
                    4 => new MicroMovementRequest(IsActive: false, HasActiveHazard: false, TargetPoint3D: playerPos, HoldPosition: true),
                    _ => MicroMovementRequest.None,
                };

                var combat = f.CombatKind switch
                {
                    1 => new CombatPositioningRequest(true, new Vector3(22f, 0f, 0f), 0.5f, PreferNavex: false, RequireCastProtection: true, Reason: "engage"),
                    2 => new CombatPositioningRequest(true, new Vector3(25f, 0f, 4f), 0.5f, PreferNavex: true, RequireCastProtection: true, Reason: "out_of_range"),
                    3 => CombatPositioningRequest.HoldPosition("ring_blocked"),
                    _ => CombatPositioningRequest.None,
                };

                var macro = f.MacroKind switch
                {
                    1 => new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(40f, 0f, 0f)),
                    2 => new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(40f, 0f, 0f), BypassNavmesh: true),
                    3 => new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(40f, 0f, 0f), UseSetPos: true),
                    _ => MacroMovementRequest.None,
                };

                var extFacing = f.ExternalFacingLock
                    ? new ExternalFacingRequest(IsActive: true, FacingRadians: 0.75f, SuppressMovementWhileLocked: true)
                    : ExternalFacingRequest.None;

                var decision = arbiter.Update(
                    playerPos,
                    in micro,
                    in combat,
                    in macro,
                    nowSec,
                    isCastingOutsideSlidecast: f.CastingOutsideSlidecast,
                    gcdRemainingMs: f.GcdRemainingMs,
                    needStopBeforeNextCast: f.NeedStopBeforeCast,
                    stopFlushMarginMs: 60,
                    plannedNextCastMs: f.NeedStopBeforeCast ? 1500 : 0,
                    isAirborneOrTransit: f.AirborneOrTransit,
                    transitLockRemainingSec: f.AirborneOrTransit ? 0.35f : 0f,
                    externalFacing: in extFacing,
                    isChannelFreezeActive: f.ChannelFreeze);

                // 1. 手动输入及其 0.4s 迟滞期内绝对压制所有自动驱动。
                var inManualHysteresis = !f.ManualActive && nowSec < modelUserOverrideUntilSec;

                if (f.ManualActive)
                {
                    Assert.Equal(MovementOwner.UserManualOverride, decision.Owner);
                    Assert.Equal(MovementLockReason.ManualOverride, arbiter.LastLockReason);
                    Assert.False(decision.LocalMovementActive);
                    Assert.False(arbiter.IsAutoDriving);
                    Assert.False(movement.IsOverrideActive);
                    Assert.False(arbiter.IsStopFlushActive);
                    Assert.Equal(0, navigation.ActivePlanCount);
                }
                else if (inManualHysteresis)
                {
                    Assert.Equal(MovementOwner.UserManualOverride, decision.Owner);
                    Assert.Equal(MovementLockReason.ManualHysteresis, arbiter.LastLockReason);
                    Assert.False(decision.LocalMovementActive);
                    Assert.False(arbiter.IsAutoDriving);
                    Assert.False(movement.IsOverrideActive);
                    Assert.False(arbiter.IsStopFlushActive);
                }
                else if (f.AirborneOrTransit)
                {
                    // 2. 非手操期滞空/转场安全锁优先于全部自动层。
                    Assert.Equal(MovementOwner.TransitLockout, decision.Owner);
                    Assert.Equal(MovementLockReason.AirborneOrTransit, arbiter.LastLockReason);
                    Assert.False(decision.LocalMovementActive);
                    Assert.False(arbiter.IsAutoDriving);
                    Assert.False(movement.IsOverrideActive);
                    Assert.Equal(0, navigation.ActivePlanCount);
                }
                else if (!f.GameMovementLocked && f.MicroKind != 0)
                {
                    // 3. 微观避险/锁向/原地持锁同帧抢占战斗走位与宏观寻路。
                    Assert.Equal(MovementOwner.MicroSolver, decision.Owner);
                    Assert.Equal(0, navigation.ActivePlanCount);
                }
            }

            // 4. 脱战收敛不变量：清空手操、滞空、微观危险与战斗走位，仅保留未到达的宏观目标；
            //    跨过有限迟滞窗（> max(0.40s, 0.50s)）后必须由 MacroNavex 正常接管并实际驱动移动。
            movement.SimulatedUserManualOverride = false;
            movement.SimulatedMovementLock = false;
            var oocPos = Vector3.Zero;
            world.SetPlayer(world.Player with { PositionYalms = oocPos });
            var oocMacro = new MacroMovementRequest(IsActive: true, Destination3D: new Vector3(35f, 0f, 0f));

            nowSec += 0.30f;
            _ = arbiter.Update(oocPos, MicroMovementRequest.None, CombatPositioningRequest.None, in oocMacro, nowSec);
            nowSec += 0.35f;
            var oocDecision = arbiter.Update(oocPos, MicroMovementRequest.None, CombatPositioningRequest.None, in oocMacro, nowSec);

            Assert.Equal(MovementOwner.MacroNavex, oocDecision.Owner);
            Assert.Equal(MovementLockReason.MacroNavex, arbiter.LastLockReason);
            Assert.True(oocDecision.LocalMovementActive);
            Assert.True(arbiter.IsAutoDriving);
            Assert.Equal(MovementMacroBlockKind.None, arbiter.MacroBlockKind);
        }, iter: 200, threads: 1);
    }

    private readonly record struct StopFlushStep(
        int DtMs,
        bool NeedStop,
        int PlannedCastMs,
        float GcdRemainingMs,
        int MarginMs,
        byte ReasonKind,
        bool IsCasting);

    /// <summary>
    /// 随机帧步进验证 <see cref="MovementArbiter"/> 战斗走位预读条刹停（StopFlush）：
    /// GCD 归零后连续刹停不超过 <c>150ms</c> 超时窗，破锁后 <c>600ms</c> 冷却窗内绝不重入刹停，且超距/视线受阻始终豁免。
    /// </summary>
    [Fact]
    public void MovementArbiter_CombatStopFlushTraces_Respect150msTimeoutAnd600msCooldown()
    {
        var stepGen = Gen.Select(
            Gen.Int[15, 85],
            Gen.Int[0, 5].Select(v => v != 0),
            Gen.OneOf(Gen.Const(0), Gen.Const(1500), Gen.Const(2400)),
            Gen.OneOf(Gen.Const(0f), Gen.Const(0f), Gen.Const(0f), Gen.Const(30f), Gen.Const(120f)),
            Gen.Int[25, 110],
            Gen.Byte[0, 4],
            Gen.Int[0, 8].Select(v => v == 0),
            (dt, needStop, plannedMs, gcdMs, marginMs, reasonKind, casting) =>
                new StopFlushStep(dt, needStop, plannedMs, gcdMs, marginMs, reasonKind, casting));

        stepGen.Array[12, 36].Sample(steps =>
        {
            var world = new SimulatedCombatWorld();
            var playerPos = Vector3.Zero;
            world.SetPlayer(world.Player with { PositionYalms = playerPos });
            var movement = new MockMemApiMovement(world);
            var navigation = new MockMemApiNavigation(world);
            var arbiter = new MovementArbiter(movement, navigation);

            var nowSec = 2.0f;
            var modelFlushStartSec = float.NegativeInfinity;
            var modelCooldownUntilSec = float.NegativeInfinity;

            foreach (var s in steps)
            {
                nowSec += s.DtMs / 1000f;
                var reason = s.ReasonKind switch
                {
                    3 => "out_of_range",
                    4 => "los_blocked",
                    _ => "engage",
                };
                var exempt = s.ReasonKind is 3 or 4;
                var request = new CombatPositioningRequest(
                    IsActive: true,
                    Destination3D: new Vector3(16f, 0f, 0f),
                    ArrivalToleranceYalms: 0.5f,
                    PreferNavex: false,
                    RequireCastProtection: true,
                    Reason: reason);

                var clampedMargin = MovementArbiter.ClampStopFlushMarginMs(s.MarginMs);
                var rawDemand = s.NeedStop && s.PlannedCastMs > 0 && s.GcdRemainingMs <= clampedMargin;
                bool expectedFlush;

                if (exempt)
                {
                    expectedFlush = false;
                    if (s.IsCasting)
                    {
                        modelFlushStartSec = float.NegativeInfinity;
                        modelCooldownUntilSec = float.NegativeInfinity;
                    }
                    else
                    {
                        // 非读条正常驱动位移会重置 _stopFlushStartedSec 但保留 _stopFlushTimedOutUntilSec。
                        modelFlushStartSec = float.NegativeInfinity;
                    }
                }
                else if (s.IsCasting)
                {
                    expectedFlush = false;
                    modelFlushStartSec = float.NegativeInfinity;
                    modelCooldownUntilSec = float.NegativeInfinity;
                }
                else if (nowSec < modelCooldownUntilSec)
                {
                    expectedFlush = false;
                    modelFlushStartSec = float.NegativeInfinity;
                }
                else if (!rawDemand)
                {
                    expectedFlush = false;
                    modelFlushStartSec = float.NegativeInfinity;
                }
                else
                {
                    if (float.IsNegativeInfinity(modelFlushStartSec))
                        modelFlushStartSec = nowSec;

                    if (s.GcdRemainingMs <= 1e-3f && (nowSec - modelFlushStartSec) >= MovementArbiter.MaxStopFlushHoldSec)
                    {
                        modelFlushStartSec = float.NegativeInfinity;
                        modelCooldownUntilSec = nowSec + MovementArbiter.StopFlushTimeoutCooldownSec;
                        expectedFlush = false;
                    }
                    else
                    {
                        expectedFlush = true;
                    }
                }

                var decision = arbiter.Update(
                    playerPos,
                    MicroMovementRequest.None,
                    in request,
                    MacroMovementRequest.None,
                    nowSec,
                    isCastingOutsideSlidecast: s.IsCasting,
                    gcdRemainingMs: s.GcdRemainingMs,
                    needStopBeforeNextCast: s.NeedStop,
                    stopFlushMarginMs: s.MarginMs,
                    plannedNextCastMs: s.PlannedCastMs);

                Assert.Equal(expectedFlush, decision.StopFlushActive);
                Assert.Equal(expectedFlush, arbiter.IsStopFlushActive);

                if (exempt)
                    Assert.False(decision.StopFlushActive);

                // 冷却期内（未因读条清除）绝不重新进入 MicroStopFlush，而是放行移动。
                if (!s.IsCasting && nowSec < modelCooldownUntilSec - 1e-5f)
                {
                    Assert.False(decision.StopFlushActive);
                    Assert.True(decision.LocalMovementActive);
                }

                // GCD 已就绪（0ms）时的连续 StopFlush 持锁时长绝不超过 150ms。
                if (decision.StopFlushActive && s.GcdRemainingMs <= 1e-3f && !float.IsNegativeInfinity(modelFlushStartSec))
                    Assert.True((nowSec - modelFlushStartSec) < MovementArbiter.MaxStopFlushHoldSec + 1e-5f);
            }
        }, iter: 250, threads: 1);
    }

    private enum DisplacementOpKind : byte
    {
        Begin = 0,
        ObserveReceiptMatching = 1,
        ObserveReceiptForeign = 2,
        ObservePosOrigin = 3,
        ObservePosMidWalkable = 4,
        ObservePosMidPit = 5,
        ObservePosLandingSafe = 6,
        ObservePosLandingUnsafe = 7,
        ObservePosLandingUnwalkable = 8,
        ObservePosOffPath = 9,
        ObserveKnockback = 10,
        ObserveRejected = 11,
        ObserveTimedOut = 12,
        ObserveCancelled = 13,
        ObserveContextSame = 14,
        ObserveContextNewGen = 15,
        ObserveContextNewSession = 16,
        Expire = 17,
        Reset = 18,
    }

    private readonly record struct DisplacementStep(
        DisplacementOpKind Kind,
        long DtMs,
        bool IsBlink,
        bool IsFireAndForget,
        byte InitialLedgerTerminal,
        bool SampleIsLanding);

    /// <summary>
    /// 随机事件与空间采样序列验证 <see cref="DisplacementAttributionTracker"/>：
    /// 仅在已观测匹配回执、未跨不可走地面/击退/换代/超时且实测落入预期安全落点时才允许按实测位置重锚；
    /// 空间预期到期仅清除空间预期与重锚资格，绝不篡改 <see cref="AttemptLedger"/> 已有终态。
    /// </summary>
    [Fact]
    public void DisplacementAttributionTracker_RandomEventAndSpatialTraces_ReanchorsOnlyOnMatchedSafeLandingAndPreservesLedgerTerminalState()
    {
        var opGen = Gen.Select(
            Gen.Byte[0, 18].Select(b => (DisplacementOpKind)b),
            Gen.OneOf(Gen.Const(0L), Gen.Const(25L), Gen.Const(120L), Gen.Const(600L), Gen.Const(1_500L)),
            Gen.Bool,
            Gen.Bool,
            Gen.Byte[0, 3],
            Gen.Bool,
            (kind, dt, blink, faf, term, isLanding) =>
                new DisplacementStep(kind, dt, blink, faf, term, isLanding));

        opGen.Array[10, 32].Sample(steps =>
        {
            var tracker = new DisplacementAttributionTracker();
            var ledger = new AttemptLedger(attemptCapacity: 16, historyCapacity: 32);

            var nowMs = 1_000L;
            var nextSeq = 1L;
            var currentSession = 10L;
            var currentGen = 1;
            var currentAttempt = new AttemptId(1L, 1L);
            var origin = Vector2.Zero;
            var expectedLanding = new Vector2(10f, 0f);
            const float radius = 0.6f;

            var refHasExpectation = false;
            var refReceiptObserved = false;
            var refCleared = false;
            var refConfirmed = false;
            var refReanchorAllowed = false;
            var refExpiryMs = 0L;
            var refIsBlink = false;
            AttemptId? refClearedAttempt = null;
            AttemptId? pairedLedgerAttemptId = null;
            ActionAttemptState? lockedLedgerTerminalState = null;
            var lockedLedgerHistoryCount = 0;

            foreach (var step in steps)
            {
                nowMs += step.DtMs;

                switch (step.Kind)
                {
                    case DisplacementOpKind.Begin:
                    {
                        currentAttempt = new AttemptId(1L, nextSeq++);
                        currentSession++;
                        currentGen++;
                        refExpiryMs = nowMs + 1_000L;
                        refIsBlink = step.IsBlink;

                        var attemptRecord = new ActionAttempt(
                            Id: currentAttempt,
                            ActorId: 1UL,
                            ActionKey: new ActionCatalogKey("formal.dash"),
                            ActionKind: ActionKind.Ogcd,
                            ActualId: 7001u,
                            Lane: ActionLane.Ogcd,
                            TargetObjectId: 2UL,
                            SubmittedAfterEventSequence: 0L,
                            DeadlineMs: refExpiryMs,
                            State: ActionAttemptState.Submitted,
                            GcdCycle: 1L,
                            Source: "formal")
                        {
                            SubmittedAtMs = nowMs,
                            ConfirmPolicy = step.IsFireAndForget ? ConfirmPolicy.FireAndForget : ConfirmPolicy.AwaitServer,
                        };
                        ledger.Add(attemptRecord);
                        ledger.RecordSubmitted(attemptRecord, nowMs);
                        pairedLedgerAttemptId = currentAttempt;

                        // 配对账本条目可处于 FireAndForget 同帧已确认、已取消或仍在途状态。
                        if (step.IsFireAndForget || step.InitialLedgerTerminal == 1)
                        {
                            ledger.ConfirmNow(currentAttempt, static (_, _, _) => { }, nowMs);
                            lockedLedgerTerminalState = ActionAttemptState.Confirmed;
                        }
                        else if (step.InitialLedgerTerminal == 2)
                        {
                            ledger.CancelAttempt(currentAttempt, nowMs, static (_, _, _) => { });
                            lockedLedgerTerminalState = ActionAttemptState.Cancelled;
                        }
                        else
                        {
                            lockedLedgerTerminalState = null;
                        }
                        lockedLedgerHistoryCount = ledger.Snapshot().Entries.Length;

                        var exp = new DisplacementExpectation
                        {
                            Attempt = currentAttempt,
                            Session = currentSession,
                            Generation = currentGen,
                            ActualId = 7001u,
                            OriginXZ = origin,
                            ExpectedLandingXZ = expectedLanding,
                            ExpectedRadiusYalms = radius,
                            ExpiryMs = refExpiryMs,
                            IsFireAndForget = step.IsFireAndForget,
                            IsBlink = step.IsBlink,
                        };
                        tracker.Begin(in exp);

                        refHasExpectation = true;
                        refReceiptObserved = false;
                        refCleared = false;
                        refConfirmed = false;
                        refReanchorAllowed = false;
                        refClearedAttempt = null;
                        break;
                    }

                    case DisplacementOpKind.ObserveReceiptMatching:
                    {
                        _ = tracker.ObserveReceipt(currentAttempt, nowMs);
                        if (refHasExpectation)
                        {
                            if (nowMs > refExpiryMs)
                            {
                                ClearRef();
                            }
                            else
                            {
                                refReceiptObserved = true;
                                refReanchorAllowed = false;
                            }
                        }
                        break;
                    }

                    case DisplacementOpKind.ObserveReceiptForeign:
                    {
                        var foreign = new AttemptId(99L, 999L);
                        _ = tracker.ObserveReceipt(foreign, nowMs);
                        break;
                    }

                    case DisplacementOpKind.ObservePosOrigin:
                    case DisplacementOpKind.ObservePosMidWalkable:
                    case DisplacementOpKind.ObservePosMidPit:
                    case DisplacementOpKind.ObservePosLandingSafe:
                    case DisplacementOpKind.ObservePosLandingUnsafe:
                    case DisplacementOpKind.ObservePosLandingUnwalkable:
                    case DisplacementOpKind.ObservePosOffPath:
                    {
                        var (pos, walkable, safe) = step.Kind switch
                        {
                            DisplacementOpKind.ObservePosOrigin => (new Vector2(0.03f, 0f), true, true),
                            DisplacementOpKind.ObservePosMidWalkable => (new Vector2(4.5f, 0.2f), true, true),
                            DisplacementOpKind.ObservePosMidPit => (new Vector2(4.5f, 0f), false, true),
                            DisplacementOpKind.ObservePosLandingSafe => (new Vector2(10.15f, -0.1f), true, true),
                            DisplacementOpKind.ObservePosLandingUnsafe => (new Vector2(10.1f, 0f), true, false),
                            DisplacementOpKind.ObservePosLandingUnwalkable => (new Vector2(10.05f, 0f), false, true),
                            _ => (new Vector2(6.0f, -4.0f), true, true),
                        };

                        var outcome = tracker.ObservePosition(pos, nowMs, walkable, safe, step.SampleIsLanding);
                        if (!refHasExpectation)
                        {
                            refReanchorAllowed = false;
                        }
                        else if (nowMs > refExpiryMs)
                        {
                            Assert.Equal(DisplacementAttributionOutcome.Expired, outcome);
                            ClearRef();
                        }
                        else if (Vector2.Distance(pos, origin) <= DisplacementAttributionTracker.OriginToleranceYalms)
                        {
                            refReanchorAllowed = false;
                        }
                        else if (!refReceiptObserved)
                        {
                            Assert.Equal(DisplacementAttributionOutcome.CoordinateBeforeReceipt, outcome);
                            ClearRef();
                        }
                        else if (!refIsBlink && !walkable)
                        {
                            Assert.Equal(DisplacementAttributionOutcome.CrossedUnsafeGround, outcome);
                            ClearRef();
                        }
                        else if (Vector2.Distance(pos, expectedLanding) <= radius)
                        {
                            if (!safe || !walkable)
                            {
                                Assert.Equal(DisplacementAttributionOutcome.UnsafeLanding, outcome);
                                ClearRef();
                            }
                            else
                            {
                                Assert.Equal(DisplacementAttributionOutcome.ConfirmedLanded, outcome);
                                refHasExpectation = false;
                                refConfirmed = true;
                                refReanchorAllowed = true;
                                Assert.Equal(pos, tracker.ReanchorPositionXZ);
                            }
                        }
                        else if (step.Kind is DisplacementOpKind.ObservePosMidWalkable or DisplacementOpKind.ObservePosMidPit)
                        {
                            // MidPit with IsBlink == true stays on corridor waiting for landing!
                            refReanchorAllowed = false;
                        }
                        else
                        {
                            Assert.Equal(DisplacementAttributionOutcome.LandingMismatch, outcome);
                            ClearRef();
                        }
                        break;
                    }

                    case DisplacementOpKind.ObserveKnockback:
                    {
                        _ = tracker.ObserveKnockback(nowMs);
                        if (refHasExpectation)
                            ClearRef();
                        break;
                    }

                    case DisplacementOpKind.ObserveRejected:
                    {
                        _ = tracker.ObserveRejected(currentAttempt);
                        if (refHasExpectation)
                            ClearRef();
                        break;
                    }

                    case DisplacementOpKind.ObserveTimedOut:
                    {
                        _ = tracker.ObserveTimedOut(currentAttempt);
                        if (refHasExpectation)
                            ClearRef();
                        break;
                    }

                    case DisplacementOpKind.ObserveCancelled:
                    {
                        _ = tracker.ObserveCancelled(currentAttempt);
                        if (refHasExpectation)
                            ClearRef();
                        break;
                    }

                    case DisplacementOpKind.ObserveContextSame:
                    {
                        _ = tracker.ObserveContext(currentSession, currentGen);
                        break;
                    }

                    case DisplacementOpKind.ObserveContextNewGen:
                    {
                        _ = tracker.ObserveContext(currentSession, currentGen + 1);
                        if (refHasExpectation)
                            ClearRef();
                        break;
                    }

                    case DisplacementOpKind.ObserveContextNewSession:
                    {
                        _ = tracker.ObserveContext(currentSession + 1, currentGen);
                        if (refHasExpectation)
                            ClearRef();
                        break;
                    }

                    case DisplacementOpKind.Expire:
                    {
                        var expOutcome = tracker.Expire(nowMs);
                        if (refHasExpectation && nowMs >= refExpiryMs)
                        {
                            Assert.Equal(DisplacementAttributionOutcome.Expired, expOutcome);
                            ClearRef();
                        }
                        break;
                    }

                    case DisplacementOpKind.Reset:
                    {
                        tracker.Reset();
                        refHasExpectation = false;
                        refReceiptObserved = false;
                        refCleared = false;
                        refConfirmed = false;
                        refReanchorAllowed = false;
                        refClearedAttempt = null;
                        break;
                    }
                }

                // 每步核验状态机与重锚不变量。
                Assert.Equal(refHasExpectation, tracker.HasSpatialExpectation);
                Assert.Equal(refReanchorAllowed, tracker.ReanchorAllowed);

                if (refCleared)
                {
                    Assert.Equal(DisplacementAttributionPhase.Cleared, tracker.Phase);
                    Assert.False(tracker.ReanchorAllowed);
                    Assert.False(tracker.HasSpatialExpectation);
                }
                else if (refConfirmed)
                {
                    Assert.Equal(DisplacementAttributionPhase.Confirmed, tracker.Phase);
                }

                // 账本隔离不变量：位移归属过期/清除绝不反向篡改已终结的 AttemptLedger 记录与历史。
                if (pairedLedgerAttemptId is { } ledgerId && lockedLedgerTerminalState is { } expectedLedgerState)
                {
                    var match = ledger.Attempts.FirstOrDefault(a => a.Id == ledgerId);
                    if (match.Id == ledgerId)
                        Assert.Equal(expectedLedgerState, match.State);
                    Assert.Equal(lockedLedgerHistoryCount, ledger.Snapshot().Entries.Length);
                }

                void ClearRef()
                {
                    refCleared = true;
                    refClearedAttempt = currentAttempt;
                    _ = refClearedAttempt;
                    refHasExpectation = false;
                    refConfirmed = false;
                    refReanchorAllowed = false;
                }
            }
        }, iter: 250, threads: 1);
    }
}
