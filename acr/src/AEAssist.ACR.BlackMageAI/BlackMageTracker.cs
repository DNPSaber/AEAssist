using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>元素切换后等待服务端量谱翻转的目标相态。</summary>
internal enum BlackMageElementTransition : byte
{
    None,
    ToUmbralIce,
    ToAstralFire,
}

/// <summary>瞬发预留偏好类型。</summary>
internal enum BlmReservePrefer : byte
{
    Any = 0,
    Xenoglossy = 1,
    Triple = 2,
    Swift = 3,
}

/// <summary>魔纹搬迁（Retrace）脚本策略模式。</summary>
internal enum BlmRetraceMode : byte
{
    Auto = 0,
    Hold = 1,
    PreferMove = 2,
    Disabled = 3,
}

/// <summary>以太步（Aetherial Manipulation）脚本策略模式。</summary>
internal enum BlmAmMode : byte
{
    Auto = 0,
    Conservative = 1,
    Aggressive = 2,
    Disabled = 3,
}

/// <summary>炮台风险偏好模式（默认稳健档 Conservative）。</summary>
internal enum BlmTurretMode : byte
{
    Normal = 0,
    Conservative = 1,
    Greedy = 2,
    Mobile = 3,
}

/// <summary>非 Boss 小怪转火策略模式。</summary>
internal enum BlmAddRetargetMode : byte
{
    Default = 0,
    Lazy = 1,
    Eager = 2,
    BossOnly = 3,
}

/// <summary>
/// 黑魔法师跨帧运行态追踪器：由 <see cref="Observe"/> 与提交后钩子维护星灵移位宽限、
/// 冰相回蓝/灵极心待生效窗口、元素切换防重放、战斗起始基准与移动/失目标时长，向求值阶段提供不可变值快照。
/// </summary>
internal sealed partial class BlackMageTracker
{
    private const long IcePendingGraceMs = 1_500;
    private const long ElementTransitionGraceMs = 1_200;
    private const long FailureLookupWindowMs = 5_000;

    private readonly MotionStateTracker _motion = new();
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private long? _lastPrecombatNonFireMs;
    private byte _lastUmbralHearts;
    private bool _lastInstantReady;
    private bool _lastFirestarter;

    private uint? _lastCastActionId;
    private long _lastCastRemainingMs = long.MaxValue;
    private bool _lastCastStartedInUmbralIce;
    private bool _lastCastStartedInAstralFire;
    private byte _lastCastStartUiStacks;
    private uint _lastCastStartMp;

    private long _iceMpRestorePendingUntilMs = long.MinValue;
    private long _iceHeartsPendingUntilMs = long.MinValue;
    private uint _icePendingActionId;
    private ActionCatalogKey _icePendingActionKey;

    private long _pendingIceMpGainUntilMs = long.MinValue;
    private uint _pendingIceMpGainAmount;
    private uint _pendingIceMpBaseline;
    private uint _pendingIceMpActionId;
    private ActionCatalogKey _pendingIceMpActionKey;

    private BlackMageElementTransition _elementTransition;
    private long _elementTransitionUntilMs = long.MinValue;
    private uint _elementTransitionActionId;
    private ActionCatalogKey _elementTransitionActionKey;

    private long _transposePendingUntilMs = long.MinValue;
    private BlackMageElementTransition _transposeDirection;
    private long _starSpiritEntryUntilMs = long.MinValue;
    private long _starSpiritEntryArmedUntilMs = long.MinValue;
    private long _firestarterPendingUntilMs = long.MinValue;
    // v3 受限窗口候选的受理记录（仅 accepted 通知写入；效果窗口与清理由 Observe 观测证据建立/回收）。
    private AttemptId _acceptedCandidateAttemptId;
    private long _acceptedCandidateSubmittedAtMs = long.MinValue;
    private int _acceptedCandidateLocalId;
    private uint _acceptedCandidateActualId;
    private ActionCatalogKey _acceptedCandidateActionKey;
    private bool _acceptedCandidateWasInstant;
    private bool _acceptedCandidateEffectApplied;
    private long _handledInstantSequence;
    private long _handledCancelHistorySequence;
    private ulong _lastCancelEventSequence;
    private int _consecutiveEventCancels;
    private long _lastEventCancelMs = long.MinValue;
    private int _consecutiveHistoryCancels;
    private long _lastHistoryCancelMs = long.MinValue;
    private long _hardcastCancelReflexUntilMs = long.MinValue;
    private SelfBurstCadenceTracker _burstCadence;

    // CVaR 瞬发预留与离纹防抖标量（零堆分配）。
    internal const long ManualLeyLinesExitSuppressionMs = 4_000L;
    private long _leyLinesDisplacedSinceMs = long.MinValue;
    private bool _wasInLeyLinesCircle;
    private long _lastLeyLinesRemainingMs;
    private long _manualLeyLinesExitSuppressUntilMs = long.MinValue;
    private long _lastStochasticWindowSeenMs = long.MinValue;
    private int _cachedInstantFloor;
    private int _cachedPolyFloor;
    private bool _reserveBlocksGreedySwift;
    private bool _reserveBlocksGreedyTriple;

    // 移动计划协作规划缓存与最新移动承诺（零堆分配）。
    private CasterMoveCommitment _latestCommitment;
    private bool _planUsesSlidecastChain;
    private byte _planSlidecastChainK;
    private int _planSlidecastCastMs;
    private bool _planAllDowntime;
    private BlackMageDowntimeBudget _lastDowntime;
    private bool _reserveConservative;
    private bool _reserveCoverageKnown;

    // 时间轴脚本标量租约（TTL 到期惰性失效，Reset 与 RestoreScriptDefaults 归零）。
    private int _reserveMinInstants;
    private long _reserveUntilMs = long.MinValue;
    private BlmReservePrefer _reservePrefer = BlmReservePrefer.Any;
    private bool _reserveAllowPolyOvercap = true;
    private long _holdLeyLinesUntilMs = long.MinValue;
    private long _requestLeyLinesUntilMs = long.MinValue;
    private bool _requestLeyLinesForceOverHold;
    private BlmRetraceMode _retraceMode = BlmRetraceMode.Auto;
    private long _retraceMinRemainingMs = -1;
    private long _retracePolicyUntilMs = long.MinValue;
    private long _requestRetraceUntilMs = long.MinValue;
    private long _requestBtlUntilMs = long.MinValue;
    private BlmAmMode _amMode = BlmAmMode.Auto;
    private float _amMinDistanceYalms = float.NaN;
    private long _amPolicyUntilMs = long.MinValue;
    private BlmTurretMode _turretMode = BlmTurretMode.Conservative;
    private long _turretModeUntilMs = long.MinValue;
    private BlmAddRetargetMode _addRetargetMode = BlmAddRetargetMode.Default;
    private long _addRetargetUntilMs = long.MinValue;

    /// <summary>重置所有跨帧追踪状态与脚本租约。</summary>
    public void Reset()
    {
        _motion.Reset();
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _lastPrecombatNonFireMs = null;
        _lastUmbralHearts = 0;
        _lastInstantReady = false;
        _lastFirestarter = false;

        _lastCastActionId = null;
        _lastCastRemainingMs = long.MaxValue;
        _lastCastStartedInUmbralIce = false;
        _lastCastStartedInAstralFire = false;
        _lastCastStartUiStacks = 0;
        _lastCastStartMp = 0;

        ClearIceHeartAndMpPending();
        ClearPendingIceMpGain();
        ClearElementTransition();

        _transposePendingUntilMs = long.MinValue;
        _transposeDirection = BlackMageElementTransition.None;
        _starSpiritEntryUntilMs = long.MinValue;
        _starSpiritEntryArmedUntilMs = long.MinValue;
        _firestarterPendingUntilMs = long.MinValue;
        ClearAcceptedCandidate();
        _handledInstantSequence = 0;
        _handledCancelHistorySequence = 0;
        _lastCancelEventSequence = 0;
        _consecutiveEventCancels = 0;
        _lastEventCancelMs = long.MinValue;
        _consecutiveHistoryCancels = 0;
        _lastHistoryCancelMs = long.MinValue;
        _hardcastCancelReflexUntilMs = long.MinValue;
        _burstCadence.Reset();

        _leyLinesDisplacedSinceMs = long.MinValue;
        _wasInLeyLinesCircle = false;
        _lastLeyLinesRemainingMs = 0L;
        _manualLeyLinesExitSuppressUntilMs = long.MinValue;
        _lastStochasticWindowSeenMs = long.MinValue;
        _cachedInstantFloor = 0;
        _cachedPolyFloor = 0;
        _reserveBlocksGreedySwift = false;
        _reserveBlocksGreedyTriple = false;
        _latestCommitment = default;
        ResetCommitmentHysteresis();
        _planUsesSlidecastChain = false;
        _planSlidecastChainK = 0;
        _planSlidecastCastMs = 0;
        _planAllDowntime = false;
        _lastDowntime = BlackMageDowntimeBudget.Unknown;
        _reserveConservative = false;
        _reserveCoverageKnown = false;

        RestoreScriptDefaults();
    }

    /// <summary>获取当前自身爆发节拍只读快照。</summary>
    internal SelfBurstCadenceSnapshot BurstCadenceSnapshot => _burstCadence.Snapshot;

    internal bool IsFreshPrecombatFire(long nowMs) =>
        _lastPrecombatNonFireMs is { } previous && nowMs - previous is >= 0 and < 2_000;

    /// <summary>计算当前时间轴推进毫秒数（无副作用只读辅助）。</summary>
    internal long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);
        return _combatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - _combatStartSampledAtMs)
            : 0;
    }

    /// <summary>在每帧更新时观测战斗起止、自身爆发节拍、冰相回蓝/灵极心窗口、切冰切火宽限、星灵移位回落、CVaR 瞬发预留与移动/失目标状态。</summary>
    public void Observe(
        ICombatFrame frame,
        bool hasAttackTarget,
        AcrTimelineView? timeline = null,
        byte playerBuffs = 0,
        long dotRemainingMs = 0,
        bool inHighBuff = false)
    {
        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
        {
            _combatStartSampledAtMs = long.MinValue;
            if (_inCombat)
            {
                ResetCommitmentHysteresis();
                _latestCommitment = default;
            }
        }
        _inCombat = inCombat;

        var nowMs = frame.Header.SampledAtMs;
        ExpireLeases(nowMs);
        ObserveRequestCompletions(frame, nowMs);
        ObserveArmedStarSpiritEntry(frame, nowMs);

        var leyLinesActive = playerBuffs != 0
            ? (playerBuffs & BlackMagePolicy.BuffLeyLines) != 0
            : HasOwnedStatus(frame, LeyLinesStatus);
        var circleOfPowerActive = playerBuffs != 0
            ? (playerBuffs & BlackMagePolicy.BuffCircleOfPower) != 0
            : HasOwnedStatus(frame, CircleOfPowerStatus);
        var leyLinesRemainingMs = leyLinesActive
            ? Math.Max(0L, FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, LeyLinesStatus) ?? 0L)
            : 0L;
        if (!leyLinesActive)
        {
            _leyLinesDisplacedSinceMs = long.MinValue;
            _wasInLeyLinesCircle = false;
            _lastLeyLinesRemainingMs = 0L;
            _manualLeyLinesExitSuppressUntilMs = long.MinValue;
        }
        else if (circleOfPowerActive)
        {
            _leyLinesDisplacedSinceMs = long.MinValue;
            _wasInLeyLinesCircle = true;
            _lastLeyLinesRemainingMs = leyLinesRemainingMs;
            _manualLeyLinesExitSuppressUntilMs = long.MinValue;
        }
        else
        {
            if (_leyLinesDisplacedSinceMs == long.MinValue)
                _leyLinesDisplacedSinceMs = nowMs;

            var freshLeyLines = leyLinesRemainingMs > _lastLeyLinesRemainingMs + 2_000L
                || FrameQuery.RecentlyUsedAction(frame, LeyLines.Key, 500);
            if (freshLeyLines)
                _manualLeyLinesExitSuppressUntilMs = long.MinValue;

            var mob = frame.WorldHints.CasterMobility;
            var hostDrivingAvoidance = frame.HoldCasts
                || FrameQuery.IsPositionUnsafe(frame)
                || (mob.IsAvailable
                    && (mob.Regime is CasterMovementRegime.PlannedInstant or CasterMovementRegime.EmergencyBreak
                        || !mob.IsStationAnchorCenterSafe));
            if (!hostDrivingAvoidance && (_wasInLeyLinesCircle || frame.Player.IsMoving == true))
                _manualLeyLinesExitSuppressUntilMs = nowMs + ManualLeyLinesExitSuppressionMs;

            _wasInLeyLinesCircle = false;
            _lastLeyLinesRemainingMs = leyLinesRemainingMs;
        }

        if (inCombat)
        {
            var ownBurstActive = leyLinesActive || FrameQuery.RecentlyUsedAction(frame, Amplifier.Key, 20_000);
            _burstCadence.ObserveOwnBurst(frame, ownBurstActive);
        }
        else
        {
            _burstCadence.ObserveOwnBurst(frame, false);
        }

        var gauge = frame.JobGauge?.BlackMage;
        var mp = frame.Player.CurrentMp ?? 0;
        var inUi = gauge is { InUmbralIce: true };
        var inAf = gauge is { InAstralFire: true };
        var ui = gauge?.UmbralIceStacks ?? 0;
        var uh = gauge?.UmbralHearts ?? 0;

        // The gauge can reach AF III before the opening hit sets the combat flag.
        if (frame.Encounter.InCombat != false || frame.Encounter.IsBetweenAreas == true
            || !hasAttackTarget || frame.Player.IsDead == true
            || gauge is null || (inAf && gauge.Value.AstralFireStacks < ElementStackCap))
            _lastPrecombatNonFireMs = null;
        else if (!inAf)
            _lastPrecombatNonFireMs = nowMs;

        if ((_transposeDirection == BlackMageElementTransition.ToAstralFire && !inUi)
            || (_transposeDirection == BlackMageElementTransition.ToUmbralIce && !inAf)
            || nowMs > _transposePendingUntilMs)
        {
            _transposePendingUntilMs = long.MinValue;
            _transposeDirection = BlackMageElementTransition.None;
        }

        if (!inCombat
            || frame.Player.IsDead == true
            || (inUi && ui >= ElementStackCap)
            || nowMs > _starSpiritEntryUntilMs)
        {
            _starSpiritEntryUntilMs = long.MinValue;
        }

        // v3 受限窗口候选：受理通知只记录受理事实；待生效状态只在本帧执行历史/量谱证据下建立一次，
        // 拒绝/超时/取消或过期时连同对应待生效窗口一并清理（不依赖未获选候选的 resolver 写入）。
        ReconcileAcceptedCandidate(frame, nowMs, inUi, inAf, ui, mp, uh);

        // 1. 清理已满足或失效的待生效窗口（离冰/离火、已回蓝/满心、超时或施法取消/拒绝）。
        if (!inUi || (uh >= UmbralHeartCap && mp >= 9_000) || nowMs > Math.Max(_iceMpRestorePendingUntilMs, _iceHeartsPendingUntilMs))
        {
            ClearIceHeartAndMpPending();
        }
        else
        {
            if (uh >= UmbralHeartCap)
                _iceHeartsPendingUntilMs = long.MinValue;
            if (mp >= 9_000)
                _iceMpRestorePendingUntilMs = long.MinValue;
            if (_icePendingActionId != 0
                && (HasCastCancelledEvent(frame, _icePendingActionId)
                    || IsLatestActionFailed(frame, _icePendingActionKey, _icePendingActionId)))
            {
                ClearIceHeartAndMpPending();
            }
        }

        if (!inUi
            || mp > _pendingIceMpBaseline
            || nowMs > _pendingIceMpGainUntilMs
            || (_pendingIceMpActionId != 0
                && (HasCastCancelledEvent(frame, _pendingIceMpActionId)
                    || IsLatestActionFailed(frame, _pendingIceMpActionKey, _pendingIceMpActionId))))
        {
            ClearPendingIceMpGain();
        }

        if ((_elementTransition == BlackMageElementTransition.ToUmbralIce && !inAf)
            || (_elementTransition == BlackMageElementTransition.ToAstralFire && !inUi)
            || nowMs > _elementTransitionUntilMs
            || (_elementTransitionActionId != 0
                && (HasCastCancelledEvent(frame, _elementTransitionActionId)
                    || IsLatestActionFailed(frame, _elementTransitionActionKey, _elementTransitionActionId))))
        {
            ClearElementTransition();
        }

        var currentInstantReady = HasOwnedStatus(frame, SwiftcastStatus) || HasOwnedStatus(frame, TriplecastStatus);
        var currentFirestarter = HasOwnedStatus(frame, FirestarterStatus);
        var isCasting = frame.Player.IsCasting == true;

        if (!inAf
            || (gauge?.AstralFireStacks ?? 0) >= ElementStackCap
            || currentFirestarter
            || nowMs > _firestarterPendingUntilMs
            || (_firestarterPendingUntilMs != long.MinValue
                && (HasCastCancelledEvent(frame, Paradox.CanonicalId)
                    || IsLatestActionFailed(frame, Paradox.Key, Paradox.CanonicalId))))
        {
            _firestarterPendingUntilMs = long.MinValue;
        }

        // 2. 观测读条滑步完成（无 CastCancelled / 拒绝）或 ActionEffect / CastFinished 事件。
        if (!isCasting && _lastCastActionId is { } completedCastId && _lastCastRemainingMs <= 500)
        {
            var castKey = KeyForActionId(completedCastId);
            if (!HasCastCancelledEvent(frame, completedCastId)
                && !IsLatestActionFailed(frame, castKey, completedCastId))
            {
                ApplyCompletedCast(
                    frame,
                    completedCastId,
                    castKey,
                    inUi,
                    inAf,
                    _lastCastStartedInUmbralIce,
                    _lastCastStartedInAstralFire,
                    _lastCastStartUiStacks > 0 ? _lastCastStartUiStacks : ui,
                    _lastCastStartMp,
                    mp,
                    uh);
            }
        }

        ObserveCompletedEvents(frame, nowMs, inUi, inAf, ui, mp, uh);
        ObserveInstantExecutionHistory(frame, nowMs, inUi, inAf, ui, mp, uh, currentInstantReady, currentFirestarter);
        ObserveRepeatedHardcastCancels(frame, nowMs, inCombat);

        // 3. 兼容仅观测灵极心跃迁（无读条事件快照）的轻量帧测试。
        if (inUi && ui >= ElementStackCap && mp < 9_000 && uh >= UmbralHeartCap && _lastUmbralHearts < UmbralHeartCap)
        {
            _iceMpRestorePendingUntilMs = nowMs + IcePendingGraceMs;
            _iceHeartsPendingUntilMs = long.MinValue;
        }

        _lastUmbralHearts = uh;
        _lastInstantReady = currentInstantReady;
        _lastFirestarter = currentFirestarter;

        if (isCasting && frame.Player.CastActionId is { } castingId and > 0)
        {
            if (_lastCastActionId != castingId)
            {
                _lastCastStartedInUmbralIce = inUi;
                _lastCastStartedInAstralFire = inAf;
                _lastCastStartUiStacks = ui;
                _lastCastStartMp = mp;
            }
            _lastCastActionId = castingId;
            _lastCastRemainingMs = frame.Player.CastRemainingMs ?? long.MaxValue;
        }
        else
        {
            _lastCastActionId = null;
            _lastCastRemainingMs = long.MaxValue;
            _lastCastStartedInUmbralIce = false;
            _lastCastStartedInAstralFire = false;
            _lastCastStartUiStacks = 0;
            _lastCastStartMp = 0;
        }

        _motion.Observe(frame, hasAttackTarget);
        UpdateCvarReserveScalars(frame, nowMs, timeline, playerBuffs, dotRemainingMs, inHighBuff, hasAttackTarget);
    }
}
