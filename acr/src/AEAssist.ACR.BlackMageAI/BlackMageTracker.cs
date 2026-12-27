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

/// <summary>黑魔法师 CVaR 瞬发预留与时间轴脚本租约的只读标量快照（零堆分配）。</summary>
internal readonly record struct BlackMageTurretLeaseSnapshot(
    int CachedInstantFloor,
    int CachedPolyFloor,
    bool ReserveBlocksGreedySwift,
    bool ReserveBlocksGreedyTriple,
    int ReserveMinInstants,
    BlmReservePrefer ReservePrefer,
    bool ReserveAllowPolyOvercap,
    bool LeyLinesHeld,
    bool LeyLinesRequested,
    bool LeyLinesForceOverHold,
    BlmRetraceMode RetraceMode,
    long RetraceMinRemainingMs,
    bool RetraceRequested,
    bool BtlRequested,
    BlmAmMode AmMode,
    float AmMinDistanceYalms,
    BlmTurretMode TurretMode,
    BlmAddRetargetMode AddRetargetMode,
    long LeyLinesDisplacedDurationMs,
    bool PlanUsesSlidecastChain = false,
    byte PlanSlidecastChainK = 0,
    int PlanSlidecastCastMs = 0,
    bool PlanAllDowntime = false);

/// <summary>单帧 <see cref="MovementPlanIntent"/> 规划结果与 <see cref="CasterMoveCommitment"/> 值快照（零堆分配）。</summary>
internal readonly record struct BlmMovementPlanEval(
    bool HasPlan,
    bool AllDowntime,
    int DemandInstantGcds,
    bool UsesSlidecastChain,
    byte SlidecastChainK,
    int PlannedSlidecastCastMs,
    CasterMoveCommitment Commitment);

/// <summary>黑魔法师跨帧追踪器的只读值快照，供纯求值阶段零可变写入地读取。</summary>
internal readonly record struct BlackMageTrackerSnapshot(
    long CombatStartSampledAtMs,
    long IceMpRestorePendingUntilMs,
    long IceHeartsPendingUntilMs,
    long PendingIceMpGainUntilMs,
    uint PendingIceMpGainAmount,
    uint PendingIceMpBaseline,
    BlackMageElementTransition ElementTransition,
    long ElementTransitionUntilMs,
    long TransposePendingUntilMs,
    BlackMageElementTransition TransposeDirection,
    long StarSpiritEntryUntilMs,
    long TargetLostDurationMs,
    long StationaryDurationMs,
    SelfBurstCadenceSnapshot BurstCadence,
    BlackMageTurretLeaseSnapshot TurretLease,
    long HardcastCancelReflexUntilMs = long.MinValue)
{
    internal const long TransposeEffectGraceMs = 1_200;
    internal const long StarSpiritEntryGraceMs = 4_000;

    /// <summary>判断近期硬读条是否连续被取消，需要立即改用瞬发资源打破打断循环。</summary>
    public bool IsHardcastRepeatedlyCancelled(ICombatFrame frame) =>
        frame.Header.SampledAtMs <= HardcastCancelReflexUntilMs;

    /// <summary>计算当前时间轴推进毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);
        return CombatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - CombatStartSampledAtMs)
            : 0;
    }

    /// <summary>判断灵极冰刚咏唱冰澈/玄冰后的回蓝事件是否仍在宽限期内。</summary>
    public bool IsIceMpPending(ICombatFrame frame, in BlackMageGauge gauge) =>
        gauge.InUmbralIce
        && gauge.UmbralIceStacks >= ElementStackCap
        && (frame.Player.CurrentMp ?? 0) < 9_000
        && frame.Header.SampledAtMs <= IceMpRestorePendingUntilMs;

    /// <summary>判断灵极冰刚咏唱冰澈/玄冰后的灵极心事件是否仍在宽限期内。</summary>
    public bool IsIceHeartsPending(ICombatFrame frame, in BlackMageGauge gauge) =>
        gauge.InUmbralIce
        && gauge.UmbralHearts < UmbralHeartCap
        && frame.Header.SampledAtMs <= IceHeartsPendingUntilMs;

    /// <summary>获取冰相普通法术（冰结/冰冻/高冰冻/灵极魂）仍在途的预测回蓝增量。</summary>
    public uint GetPendingIceMpGain(ICombatFrame frame, in BlackMageGauge gauge)
    {
        if (!gauge.InUmbralIce || PendingIceMpGainAmount == 0 || frame.Header.SampledAtMs > PendingIceMpGainUntilMs)
            return 0;

        if (frame.Player.CurrentMp is { } mp && mp > PendingIceMpBaseline)
            return 0;

        return PendingIceMpGainAmount;
    }

    /// <summary>判断当前是否处于刚完成切冰/切火长读条等待量谱翻转的宽限期内。</summary>
    public bool IsElementTransitionPending(ICombatFrame frame, in BlackMageGauge gauge) =>
        frame.Header.SampledAtMs <= ElementTransitionUntilMs
        && ElementTransition switch
        {
            BlackMageElementTransition.ToUmbralIce => gauge.InAstralFire,
            BlackMageElementTransition.ToAstralFire => gauge.InUmbralIce,
            _ => false,
        };

    /// <summary>判断星灵移位切火/切冰状态是否仍在服务端回包宽限期内。</summary>
    public bool IsTransposeEffectPending(ICombatFrame frame, byte level, in BlackMageGauge gauge, bool iceMpPending, uint? effectiveIceMp)
    {
        if (gauge.InUmbralIce)
        {
            if (TransposeDirection == BlackMageElementTransition.ToAstralFire
                && frame.Header.SampledAtMs <= TransposePendingUntilMs)
            {
                return true;
            }

            return (gauge.UmbralIceStacks >= ElementStackCap || (level < BlizzardIIILevel && effectiveIceMp >= 9_000))
                && (effectiveIceMp >= 9_000 || iceMpPending)
                && FrameQuery.Action(frame, Transpose.Key) is { CooldownDurationMs: > 0, CooldownRemainingMs: > 0 } tr
                && tr.CooldownDurationMs - tr.CooldownRemainingMs <= TransposeEffectGraceMs;
        }

        if (gauge.InAstralFire)
        {
            if (TransposeDirection == BlackMageElementTransition.ToUmbralIce
                && frame.Header.SampledAtMs <= TransposePendingUntilMs)
            {
                return true;
            }

            return gauge.AstralFireStacks >= ElementStackCap
                && (frame.Player.CurrentMp ?? 0) < DespairMinMp
                && (level < FlareStarLevel || gauge.AstralSoulStacks < AstralSoulCap)
                && FrameQuery.Action(frame, Transpose.Key) is { CooldownDurationMs: > 0, CooldownRemainingMs: > 0 } tr
                && tr.CooldownDurationMs - tr.CooldownRemainingMs <= TransposeEffectGraceMs;
        }

        return false;
    }

    /// <summary>判断单体「星灵移位进冰 + 瞬发冰封 III」流程是否仍在宽限期内。</summary>
    public bool IsStarSpiritEntryActive(ICombatFrame frame) =>
        frame.Header.SampledAtMs <= StarSpiritEntryUntilMs;

    /// <summary>判断玩家当前是否已停稳且连续静止达到指定阈值。</summary>
    public bool IsSettled(ICombatFrame frame, long minStationaryMs) =>
        frame.Player.IsMoving != true && StationaryDurationMs >= minStationaryMs;
}

/// <summary>
/// 黑魔法师跨帧运行态追踪器：由 <see cref="Observe"/> 与提交后钩子维护星灵移位宽限、
/// 冰相回蓝/灵极心待生效窗口、元素切换防重放、战斗起始基准与移动/失目标时长，向求值阶段提供不可变值快照。
/// </summary>
internal sealed class BlackMageTracker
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
    private long _leyLinesDisplacedSinceMs = long.MinValue;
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
        _lastStochasticWindowSeenMs = long.MinValue;
        _cachedInstantFloor = 0;
        _cachedPolyFloor = 0;
        _reserveBlocksGreedySwift = false;
        _reserveBlocksGreedyTriple = false;
        _latestCommitment = default;
        _planUsesSlidecastChain = false;
        _planSlidecastChainK = 0;
        _planSlidecastCastMs = 0;
        _planAllDowntime = false;

        RestoreScriptDefaults();
    }

    /// <summary>仅将全部脚本标量租约重置为默认值，不破坏战斗元素追踪状态。</summary>
    public void RestoreScriptDefaults()
    {
        _reserveMinInstants = 0;
        _reserveUntilMs = long.MinValue;
        _reservePrefer = BlmReservePrefer.Any;
        _reserveAllowPolyOvercap = true;
        _holdLeyLinesUntilMs = long.MinValue;
        _requestLeyLinesUntilMs = long.MinValue;
        _requestLeyLinesForceOverHold = false;
        _retraceMode = BlmRetraceMode.Auto;
        _retraceMinRemainingMs = -1;
        _retracePolicyUntilMs = long.MinValue;
        _requestRetraceUntilMs = long.MinValue;
        _requestBtlUntilMs = long.MinValue;
        _amMode = BlmAmMode.Auto;
        _amMinDistanceYalms = float.NaN;
        _amPolicyUntilMs = long.MinValue;
        _turretMode = BlmTurretMode.Conservative;
        _turretModeUntilMs = long.MinValue;
        _addRetargetMode = BlmAddRetargetMode.Default;
        _addRetargetUntilMs = long.MinValue;
    }

    public void SetReserveInstants(long nowMs, int minCharges, long durationMs, BlmReservePrefer prefer, bool allowPolyOvercap)
    {
        _reserveMinInstants = minCharges;
        _reserveUntilMs = minCharges > 0 ? nowMs + durationMs : long.MinValue;
        _reservePrefer = prefer;
        _reserveAllowPolyOvercap = allowPolyOvercap;
    }

    public void ReleaseReserve()
    {
        _reserveMinInstants = 0;
        _reserveUntilMs = long.MinValue;
        _reservePrefer = BlmReservePrefer.Any;
        _reserveAllowPolyOvercap = true;
    }

    public void HoldLeyLines(long nowMs, long durationMs) =>
        _holdLeyLinesUntilMs = nowMs + durationMs;

    public void ReleaseLeyLines() =>
        _holdLeyLinesUntilMs = long.MinValue;

    public void RequestLeyLines(long nowMs, long windowMs, bool forceOverHold)
    {
        _requestLeyLinesUntilMs = nowMs + windowMs;
        _requestLeyLinesForceOverHold = forceOverHold;
    }

    public void SetRetracePolicy(long nowMs, BlmRetraceMode mode, long minRemainingMs, long durationMs)
    {
        _retraceMode = mode;
        _retraceMinRemainingMs = minRemainingMs;
        _retracePolicyUntilMs = nowMs + durationMs;
    }

    public void RequestRetrace(long nowMs, long windowMs) =>
        _requestRetraceUntilMs = nowMs + windowMs;

    public void RequestBtl(long nowMs, long windowMs) =>
        _requestBtlUntilMs = nowMs + windowMs;

    public void SetAmPolicy(long nowMs, BlmAmMode mode, float minDistanceYalms, long durationMs)
    {
        _amMode = mode;
        _amMinDistanceYalms = minDistanceYalms;
        _amPolicyUntilMs = nowMs + durationMs;
    }

    public void SetTurretMode(long nowMs, BlmTurretMode mode, long durationMs)
    {
        _turretMode = mode;
        _turretModeUntilMs = nowMs + durationMs;
    }

    public void SetAddRetargetMode(long nowMs, BlmAddRetargetMode mode, long durationMs)
    {
        _addRetargetMode = mode;
        _addRetargetUntilMs = nowMs + durationMs;
    }

    /// <summary>获取当前帧有效的非 Boss 小怪转火模式。</summary>
    public BlmAddRetargetMode GetActiveAddRetargetMode(long nowMs) =>
        _addRetargetUntilMs != long.MinValue && nowMs <= _addRetargetUntilMs
            ? _addRetargetMode
            : BlmAddRetargetMode.Default;

    /// <summary>获取当前自身爆发节拍只读快照。</summary>
    internal SelfBurstCadenceSnapshot BurstCadenceSnapshot => _burstCadence.Snapshot;

    internal bool IsFreshPrecombatFire(long nowMs) =>
        _lastPrecombatNonFireMs is { } previous && nowMs - previous is >= 0 and < 2_000;

    /// <summary>获取最近一次计算得到的零分配移动承诺。</summary>
    internal CasterMoveCommitment LatestCommitment => _latestCommitment;

    /// <summary>在不改动战斗追踪状态的前提下刷新最新移动承诺（零堆分配）。</summary>
    internal CasterMoveCommitment RefreshCommitment(
        ICombatFrame frame,
        byte playerBuffs,
        long dotRemainingMs,
        bool hasAttackTarget)
    {
        var level = frame.Player.Level ?? 0;
        var gcdMs = frame.ExecutionWindow.GcdDurationMs is > 0 and var rawGcd
            ? (int)Math.Clamp(rawGcd, 1_500L, 3_000L)
            : 2_500;
        var gauge = frame.JobGauge?.BlackMage;
        var eval = EvaluateMovementPlan(frame, level, gauge, playerBuffs, dotRemainingMs, gcdMs, hasAttackTarget);
        _latestCommitment = eval.Commitment;
        _planUsesSlidecastChain = eval.UsesSlidecastChain;
        _planSlidecastChainK = eval.SlidecastChainK;
        _planSlidecastCastMs = eval.PlannedSlidecastCastMs;
        _planAllDowntime = eval.AllDowntime;
        return _latestCommitment;
    }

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
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;

        var nowMs = frame.Header.SampledAtMs;
        ExpireLeases(nowMs);

        var leyLinesActive = playerBuffs != 0
            ? (playerBuffs & BlackMagePolicy.BuffLeyLines) != 0
            : HasOwnedStatus(frame, LeyLinesStatus);
        var circleOfPowerActive = playerBuffs != 0
            ? (playerBuffs & BlackMagePolicy.BuffCircleOfPower) != 0
            : HasOwnedStatus(frame, CircleOfPowerStatus);
        if (leyLinesActive && !circleOfPowerActive)
        {
            if (_leyLinesDisplacedSinceMs == long.MinValue)
                _leyLinesDisplacedSinceMs = nowMs;
        }
        else
        {
            _leyLinesDisplacedSinceMs = long.MinValue;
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

        // 2. 观测读条滑步完成（无 CastCancelled / 拒绝）或 ActionEffect / CastFinished 事件。
        if (!isCasting && _lastCastActionId is { } completedCastId && _lastCastRemainingMs <= 500)
        {
            var castKey = KeyForActionId(completedCastId);
            if (!HasCastCancelledEvent(frame, completedCastId)
                && !IsLatestActionFailed(frame, castKey, completedCastId))
            {
                ApplyCompletedCast(
                    nowMs,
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

    /// <summary>在决策提交后记录星灵移位或瞬发冰相/切相法术的待生效窗口，并清除匹配的一次性魔纹/回跳/搬圈请求。</summary>
    public void TrackPostDecision(ICombatFrame frame, in ResolverResult result, string? matchedRuleId = null)
    {
        var nowMs = frame.Header.SampledAtMs;
        if (_requestLeyLinesUntilMs != long.MinValue && nowMs > _requestLeyLinesUntilMs)
        {
            _requestLeyLinesUntilMs = long.MinValue;
            _requestLeyLinesForceOverHold = false;
        }
        if (_requestRetraceUntilMs != long.MinValue && nowMs > _requestRetraceUntilMs)
            _requestRetraceUntilMs = long.MinValue;
        if (_requestBtlUntilMs != long.MinValue && nowMs > _requestBtlUntilMs)
            _requestBtlUntilMs = long.MinValue;

        if (result.Outcome != ResolverOutcome.Execute)
            return;

        var key = result.Intent.ActionKey;
        if (key == LeyLines.Key)
        {
            _requestLeyLinesUntilMs = long.MinValue;
            _requestLeyLinesForceOverHold = false;
            return;
        }
        if (key == Retrace.Key)
        {
            _requestRetraceUntilMs = long.MinValue;
            return;
        }
        if (key == BetweenTheLines.Key)
        {
            _requestBtlUntilMs = long.MinValue;
            return;
        }

        var gauge = frame.JobGauge?.BlackMage;

        if (key == Transpose.Key
            && matchedRuleId == BlackMageOgcdRules.TransposeStarSpiritRuleId
            && gauge is { InAstralFire: true })
        {
            _starSpiritEntryUntilMs = nowMs + BlackMageTrackerSnapshot.StarSpiritEntryGraceMs;
            SetElementTransition(nowMs, BlackMageElementTransition.ToUmbralIce, Transpose.CanonicalId, Transpose.Key);
            return;
        }

        if (key == Transpose.Key && gauge is { UmbralIceStacks: > 0 })
        {
            _transposePendingUntilMs = nowMs + BlackMageTrackerSnapshot.TransposeEffectGraceMs;
            _transposeDirection = BlackMageElementTransition.ToAstralFire;
            return;
        }

        if (key == Transpose.Key && gauge is { AstralFireStacks: > 0 })
        {
            _transposePendingUntilMs = nowMs + BlackMageTrackerSnapshot.TransposeEffectGraceMs;
            _transposeDirection = BlackMageElementTransition.ToUmbralIce;
            return;
        }

        if (gauge is not { } g)
            return;

        var instantReady = HasOwnedStatus(frame, SwiftcastStatus) || HasOwnedStatus(frame, TriplecastStatus);
        var firestarter = HasOwnedStatus(frame, FirestarterStatus);
        var mp = frame.Player.CurrentMp ?? 0;

        if (key == UmbralSoul.Key)
        {
            if (g.InUmbralIce && mp < MaxMp)
                SetPendingIceMpGain(nowMs, UmbralSoul.CanonicalId, UmbralSoul.Key, g.UmbralIceStacks, mp);
            return;
        }

        var isSpellInstant = instantReady
            || (key == FireIII.Key && firestarter);
        if (!isSpellInstant)
            return;

        if ((key == BlizzardIV.Key || key == Freeze.Key) && g.InUmbralIce)
        {
            var entry = key == BlizzardIV.Key ? BlizzardIV : Freeze;
            SetIceHeartAndMpPending(nowMs, entry.CanonicalId, entry.Key, g.UmbralHearts, mp);
        }
        else if ((key == Blizzard.Key || key == BlizzardII.Key || key == HighBlizzardII.Key) && g.InUmbralIce && mp < MaxMp)
        {
            var entry = key == Blizzard.Key ? Blizzard : key == BlizzardII.Key ? BlizzardII : HighBlizzardII;
            SetPendingIceMpGain(nowMs, entry.CanonicalId, entry.Key, g.UmbralIceStacks, mp);
        }
        else if ((key == BlizzardIII.Key || key == HighBlizzardII.Key) && g.InAstralFire)
        {
            var entry = key == BlizzardIII.Key ? BlizzardIII : HighBlizzardII;
            SetElementTransition(nowMs, BlackMageElementTransition.ToUmbralIce, entry.CanonicalId, entry.Key);
        }
        else if ((key == FireIII.Key || key == HighFireII.Key) && g.InUmbralIce)
        {
            var entry = key == FireIII.Key ? FireIII : HighFireII;
            SetElementTransition(nowMs, BlackMageElementTransition.ToAstralFire, entry.CanonicalId, entry.Key);
        }
    }

    /// <summary>采集当前帧只读追踪器快照（纯函数，不修改任何内部状态）。</summary>
    public BlackMageTrackerSnapshot CaptureSnapshot(ICombatFrame frame)
    {
        var nowMs = frame.Header.SampledAtMs;
        var reserveActive = _reserveUntilMs != long.MinValue && nowMs <= _reserveUntilMs;
        var holdLlActive = _holdLeyLinesUntilMs != long.MinValue && nowMs <= _holdLeyLinesUntilMs;
        var reqLlActive = _requestLeyLinesUntilMs != long.MinValue && nowMs <= _requestLeyLinesUntilMs;
        var retracePolicyActive = _retracePolicyUntilMs != long.MinValue && nowMs <= _retracePolicyUntilMs;
        var reqRetraceActive = _requestRetraceUntilMs != long.MinValue && nowMs <= _requestRetraceUntilMs;
        var reqBtlActive = _requestBtlUntilMs != long.MinValue && nowMs <= _requestBtlUntilMs;
        var amPolicyActive = _amPolicyUntilMs != long.MinValue && nowMs <= _amPolicyUntilMs;
        var turretModeActive = _turretModeUntilMs != long.MinValue && nowMs <= _turretModeUntilMs;
        var addRetargetActive = _addRetargetUntilMs != long.MinValue && nowMs <= _addRetargetUntilMs;
        var displacedMs = _leyLinesDisplacedSinceMs != long.MinValue && nowMs >= _leyLinesDisplacedSinceMs
            ? nowMs - _leyLinesDisplacedSinceMs
            : 0L;

        var lease = new BlackMageTurretLeaseSnapshot(
            CachedInstantFloor: _cachedInstantFloor,
            CachedPolyFloor: _cachedPolyFloor,
            ReserveBlocksGreedySwift: _reserveBlocksGreedySwift,
            ReserveBlocksGreedyTriple: _reserveBlocksGreedyTriple,
            ReserveMinInstants: reserveActive ? _reserveMinInstants : 0,
            ReservePrefer: reserveActive ? _reservePrefer : BlmReservePrefer.Any,
            ReserveAllowPolyOvercap: !reserveActive || _reserveAllowPolyOvercap,
            LeyLinesHeld: holdLlActive,
            LeyLinesRequested: reqLlActive,
            LeyLinesForceOverHold: reqLlActive && _requestLeyLinesForceOverHold,
            RetraceMode: retracePolicyActive ? _retraceMode : BlmRetraceMode.Auto,
            RetraceMinRemainingMs: retracePolicyActive ? _retraceMinRemainingMs : -1L,
            RetraceRequested: reqRetraceActive,
            BtlRequested: reqBtlActive,
            AmMode: amPolicyActive ? _amMode : BlmAmMode.Auto,
            AmMinDistanceYalms: amPolicyActive ? _amMinDistanceYalms : float.NaN,
            TurretMode: turretModeActive ? _turretMode : BlmTurretMode.Conservative,
            AddRetargetMode: addRetargetActive ? _addRetargetMode : BlmAddRetargetMode.Default,
            LeyLinesDisplacedDurationMs: displacedMs,
            PlanUsesSlidecastChain: _planUsesSlidecastChain,
            PlanSlidecastChainK: _planSlidecastChainK,
            PlanSlidecastCastMs: _planSlidecastCastMs,
            PlanAllDowntime: _planAllDowntime);

        return new BlackMageTrackerSnapshot(
            _combatStartSampledAtMs,
            _iceMpRestorePendingUntilMs,
            _iceHeartsPendingUntilMs,
            _pendingIceMpGainUntilMs,
            _pendingIceMpGainAmount,
            _pendingIceMpBaseline,
            _elementTransition,
            _elementTransitionUntilMs,
            _transposePendingUntilMs,
            _transposeDirection,
            _starSpiritEntryUntilMs,
            _motion.TargetLostDurationMs(frame),
            _motion.StationaryDurationMs(frame),
            _burstCadence.Snapshot,
            lease,
            _hardcastCancelReflexUntilMs);
    }

    private void ExpireLeases(long nowMs)
    {
        if (_reserveUntilMs != long.MinValue && nowMs > _reserveUntilMs)
            ReleaseReserve();
        if (_holdLeyLinesUntilMs != long.MinValue && nowMs > _holdLeyLinesUntilMs)
            _holdLeyLinesUntilMs = long.MinValue;
        if (_requestLeyLinesUntilMs != long.MinValue && nowMs > _requestLeyLinesUntilMs)
        {
            _requestLeyLinesUntilMs = long.MinValue;
            _requestLeyLinesForceOverHold = false;
        }
        if (_retracePolicyUntilMs != long.MinValue && nowMs > _retracePolicyUntilMs)
        {
            _retraceMode = BlmRetraceMode.Auto;
            _retraceMinRemainingMs = -1;
            _retracePolicyUntilMs = long.MinValue;
        }
        if (_requestRetraceUntilMs != long.MinValue && nowMs > _requestRetraceUntilMs)
            _requestRetraceUntilMs = long.MinValue;
        if (_requestBtlUntilMs != long.MinValue && nowMs > _requestBtlUntilMs)
            _requestBtlUntilMs = long.MinValue;
        if (_amPolicyUntilMs != long.MinValue && nowMs > _amPolicyUntilMs)
        {
            _amMode = BlmAmMode.Auto;
            _amMinDistanceYalms = float.NaN;
            _amPolicyUntilMs = long.MinValue;
        }
        if (_turretModeUntilMs != long.MinValue && nowMs > _turretModeUntilMs)
        {
            _turretMode = BlmTurretMode.Conservative;
            _turretModeUntilMs = long.MinValue;
        }
        if (_addRetargetUntilMs != long.MinValue && nowMs > _addRetargetUntilMs)
        {
            _addRetargetMode = BlmAddRetargetMode.Default;
            _addRetargetUntilMs = long.MinValue;
        }
    }

    private void UpdateCvarReserveScalars(
        ICombatFrame frame,
        long nowMs,
        AcrTimelineView? timeline,
        byte playerBuffs,
        long dotRemainingMs,
        bool inHighBuff,
        bool hasAttackTarget)
    {
        var level = frame.Player.Level ?? 0;
        var gcdMs = frame.ExecutionWindow.GcdDurationMs is > 0 and var rawGcd
            ? (int)Math.Clamp(rawGcd, 1_500L, 3_000L)
            : 2_500;
        var gauge = frame.JobGauge?.BlackMage;
        var planEval = EvaluateMovementPlan(frame, level, gauge, playerBuffs, dotRemainingMs, gcdMs, hasAttackTarget);
        _latestCommitment = planEval.Commitment;
        _planUsesSlidecastChain = planEval.UsesSlidecastChain;
        _planSlidecastChainK = planEval.SlidecastChainK;
        _planSlidecastCastMs = planEval.PlannedSlidecastCastMs;
        _planAllDowntime = planEval.AllDowntime;

        var scriptReserveMin = _reserveUntilMs != long.MinValue && nowMs <= _reserveUntilMs
            ? _reserveMinInstants
            : 0;
        var mob = frame.WorldHints.CasterMobility;
        var hasStoch = mob.IsAvailable && mob.HasStochasticPrior;
        if (hasStoch)
            _lastStochasticWindowSeenMs = nowMs;

        // 上天/全段重叠不可选中窗口：不预留任何瞬发资源。
        if (planEval.HasPlan && planEval.AllDowntime)
        {
            _cachedInstantFloor = 0;
            _cachedPolyFloor = 0;
            _reserveBlocksGreedySwift = false;
            _reserveBlocksGreedyTriple = false;
            return;
        }

        var timelineNowMs = frame.Encounter.InCombat != true
            ? 0L
            : frame.Encounter.CombatElapsedMs is { } elapsed
                ? Math.Max(0L, elapsed)
                : (_combatStartSampledAtMs != long.MinValue ? Math.Max(0L, nowMs - _combatStartSampledAtMs) : 0L);

        var fightRemainingMs = timeline is not null ? timeline.FightRemainingMs(timelineNowMs) : long.MaxValue;
        var nextDowntimeMs = timeline is not null ? timeline.NextDowntimeInMs(timelineNowMs) : long.MaxValue;
        if (nextDowntimeMs == long.MaxValue
            && fightRemainingMs == long.MaxValue
            && frame.WorldHints is { IsAvailable: true, NextDowntimeInMs: { } worldDowntimeMs and >= 0 })
        {
            nextDowntimeMs = worldDowntimeMs;
        }

        var fightEnding = fightRemainingMs <= Math.Max(10_000L, gcdMs * 5L);
        var downtimeSoon = nextDowntimeMs >= 0 && nextDowntimeMs <= gcdMs * 2L;
        if (fightEnding || downtimeSoon)
        {
            _cachedInstantFloor = 0;
            _cachedPolyFloor = 0;
            _reserveBlocksGreedySwift = false;
            _reserveBlocksGreedyTriple = false;
            return;
        }

        var liveMechanicsConservative = mob.IsAvailable
            && _turretMode == BlmTurretMode.Conservative
            && frame.Encounter.InCombat == true
            && !(hasAttackTarget && IsCurrentTargetDummy(frame));

        if (!hasStoch && !planEval.HasPlan && scriptReserveMin <= 0)
        {
            _cachedInstantFloor = 0;
            _cachedPolyFloor = 0;
            _reserveBlocksGreedySwift = liveMechanicsConservative;
            _reserveBlocksGreedyTriple = liveMechanicsConservative;
            return;
        }

        ref readonly var tune = ref BlackMageTuning.Active;
        var alpha = Math.Clamp(tune.StochasticCvarAlpha, 0.0, 1.0);
        var rMax = Math.Max(0, (int)Math.Round(tune.StochasticMaxReserveInstants));
        var stochMin = hasStoch
            ? (int)Math.Ceiling(alpha * Math.Max(0f, mob.StochasticMoveDemandCvarGcds)
                + (1.0 - alpha) * Math.Max(0f, mob.ExpectedInstantDemandMeanGcds))
            : 0;
        var demandSourceMin = planEval.HasPlan ? planEval.DemandInstantGcds : stochMin;
        var rInst = Math.Max(scriptReserveMin, Math.Min(rMax, demandSourceMin));

        var polyglot = gauge?.PolyglotStacks ?? 0;
        var maxPoly = MaxPolyglotForLevel(level);
        var tripleCharges = level >= TriplecastLevel
            ? (int)(FrameQuery.Action(frame, Triplecast.Key)?.CurrentCharges ?? 0)
            : 0;
        var swiftActive = (playerBuffs & BlackMagePolicy.BuffSwiftcast) != 0;
        var tripleActive = (playerBuffs & BlackMagePolicy.BuffTriplecast) != 0;
        var tripleActiveStacks = tripleActive
            ? (playerBuffs & BlackMagePolicy.TriplecastStacksMask) >> BlackMagePolicy.TriplecastStacksShift
            : 0;
        var swiftReady = level >= SwiftcastLevel && !swiftActive && BlackMagePolicy.Ready(frame, Swiftcast);
        var swiftAvail = (swiftActive ? 1 : 0) + (swiftReady ? 1 : 0);
        var tripleStacks = tripleCharges * 3 + tripleActiveStacks;
        var paradoxReady = level >= ParadoxLevel && gauge is { IsParadoxActive: true } ? 1 : 0;
        var f3pReady = (playerBuffs & BlackMagePolicy.BuffFirestarter) != 0 ? 1 : 0;
        var thunderhead = (playerBuffs & BlackMagePolicy.BuffThunderhead) != 0;
        var lowDot = dotRemainingMs <= (long)Math.Round(tune.MoveThunderMaxRemainingMs);
        var thunderUrgent = thunderhead && lowDot ? 1 : 0;
        var nextFireIVCost = (gauge?.UmbralHearts ?? 0) > 0 ? FireIVMpCost : FireIVMpCost * 2;
        var despairReady = level >= FlareStarLevel
            && gauge is { InAstralFire: true } afGauge
            && (frame.Player.CurrentMp ?? 0) >= DespairMinMp
            && ((frame.Player.CurrentMp ?? 0) < nextFireIVCost
                || afGauge.AstralSoulStacks >= AstralSoulCap)
            ? 1
            : 0;
        var nonPolyInstants = tripleStacks + swiftAvail + paradoxReady + f3pReady + thunderUrgent + despairReady;
        var iAvail = polyglot + nonPolyInstants;

        var overcapWindowMs = Math.Max(5_000L, (long)(gcdMs * tune.PolyOvercapWindowGcds));
        var enochianRemMs = gauge?.EnochianRemainingMs ?? 0;
        var polyOvercapping = maxPoly > 0 && polyglot >= maxPoly && enochianRemMs > 0 && enochianRemMs <= overcapWindowMs;
        var endDumpWindowMs = Math.Max(overcapWindowMs, (long)polyglot * gcdMs + gcdMs);
        var dumpForEnd = fightRemainingMs <= endDumpWindowMs
            || (fightEnding && polyglot > 0 && (gauge is not { InAstralFire: true } || (frame.Player.CurrentMp ?? 0) < FireIVMpCost));
        var polyDowntimeMaxMs = (long)Math.Round(tune.PolyDowntimeDumpMaxMs);
        var dumpForDowntime = downtimeSoon
            || (maxPoly > 0
                && polyglot >= maxPoly
                && nextDowntimeMs > 0
                && nextDowntimeMs <= polyDowntimeMaxMs
                && enochianRemMs > 0
                && enochianRemMs <= nextDowntimeMs + 5_000);
        var plan = frame.WorldHints.MovementPlan;
        var inUntargetableWindow = !hasAttackTarget
            || (plan.IsAvailable && plan.CurrentlyUntargetable)
            || nextDowntimeMs == 0
            || frame.WorldHints is { IsAvailable: true, NextDowntimeInMs: 0, NextDowntimeEndInMs: > 0 };

        var downtimePassiveRegen = 0.0;
        if (!planEval.HasPlan
            && frame.WorldHints is { IsAvailable: true, NextDowntimeInMs: { } dtStart and >= 0, NextDowntimeEndInMs: { } dtEnd }
            && dtEnd > dtStart)
        {
            var horizonMs = mob.StochasticWindowHorizonMs > 0 ? mob.StochasticWindowHorizonMs : long.MaxValue;
            if (dtStart <= horizonMs)
                downtimePassiveRegen = (dtEnd - dtStart) / (double)EnochianTimerMs;
        }

        var polyCap = Math.Max(0, maxPoly - 1);
        int polyFloor;
        if (inHighBuff || polyOvercapping || dumpForEnd || dumpForDowntime || inUntargetableWindow)
        {
            polyFloor = 0;
        }
        else if (planEval.HasPlan)
        {
            polyFloor = Math.Clamp(planEval.DemandInstantGcds - nonPolyInstants, 0, polyCap);
            if (scriptReserveMin > 0 && _reservePrefer == BlmReservePrefer.Xenoglossy)
                polyFloor = Math.Min(polyCap, Math.Max(polyFloor, Math.Min(scriptReserveMin, 2)));
        }
        else
        {
            var demandCvar = hasStoch ? Math.Max(0.0, mob.StochasticMoveDemandCvarGcds) : 0.0;
            var netDemand = (int)Math.Ceiling(Math.Max(0.0, demandCvar - downtimePassiveRegen));
            polyFloor = Math.Clamp(netDemand - nonPolyInstants, 0, polyCap);
            if (scriptReserveMin > 0 && _reservePrefer == BlmReservePrefer.Xenoglossy)
                polyFloor = Math.Min(polyCap, Math.Max(polyFloor, Math.Min(scriptReserveMin, 2)));
        }

        var dRes = Math.Max(0.0, rInst - iAvail);
        _cachedInstantFloor = rInst;
        _cachedPolyFloor = polyFloor;
        _reserveBlocksGreedySwift = (rInst > 0 && iAvail <= rInst + 1.0) || liveMechanicsConservative;
        _reserveBlocksGreedyTriple = dRes > 0.0 || liveMechanicsConservative;
    }

    private static bool IsCurrentTargetDummy(ICombatFrame frame)
    {
        if (frame.Player.CurrentTargetObjectId is not { } targetId || targetId == 0)
            return false;

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == targetId)
                return entity.IsDummy == true;
        }

        return false;
    }

    /// <summary>评估 <see cref="MovementPlanIntent"/> 的目标可选中感知瞬发需求、k=1..4 滑步链与零分配移动承诺。</summary>
    internal static BlmMovementPlanEval EvaluateMovementPlan(
        ICombatFrame frame,
        byte level,
        BlackMageGauge? gauge,
        byte playerBuffs,
        long dotRemainingMs,
        int gcdMs,
        bool hasAttackTarget)
    {
        var plan = frame.WorldHints.MovementPlan;
        var hasValidTarget = plan.IsAvailable ? plan.HasValidTarget : hasAttackTarget;

        var polyglot = gauge?.PolyglotStacks ?? 0;
        var maxPoly = MaxPolyglotForLevel(level);
        var tripleAction = level >= TriplecastLevel ? FrameQuery.Action(frame, Triplecast.Key) : null;
        var tripleCharges = tripleAction?.CurrentCharges ?? 0;
        var swiftActive = (playerBuffs & BlackMagePolicy.BuffSwiftcast) != 0;
        var tripleActive = (playerBuffs & BlackMagePolicy.BuffTriplecast) != 0;
        var tripleActiveStacks = tripleActive
            ? (playerBuffs & BlackMagePolicy.TriplecastStacksMask) >> BlackMagePolicy.TriplecastStacksShift
            : 0;
        var swiftAction = level >= SwiftcastLevel ? FrameQuery.Action(frame, Swiftcast.Key) : null;
        var swiftReady = level >= SwiftcastLevel && !swiftActive && BlackMagePolicy.Ready(frame, Swiftcast);
        var swiftAvail = (swiftActive ? 1 : 0) + (swiftReady ? 1 : 0);
        var tripleStacks = tripleCharges * 3 + tripleActiveStacks;

        var paradoxReady = level >= ParadoxLevel && gauge is { IsParadoxActive: true } ? 1 : 0;
        var f3pReady = (playerBuffs & BlackMagePolicy.BuffFirestarter) != 0 ? 1 : 0;
        var thunderhead = (playerBuffs & BlackMagePolicy.BuffThunderhead) != 0;
        var lowDot = dotRemainingMs <= (long)Math.Round(BlackMageTuning.Active.MoveThunderMaxRemainingMs);
        var thunderUrgent = thunderhead && lowDot ? 1 : 0;
        var nextFireIVCost = (gauge?.UmbralHearts ?? 0) > 0 ? FireIVMpCost : FireIVMpCost * 2;
        var despairReady = level >= FlareStarLevel
            && gauge is { InAstralFire: true } afGauge
            && (frame.Player.CurrentMp ?? 0) >= DespairMinMp
            && ((frame.Player.CurrentMp ?? 0) < nextFireIVCost
                || afGauge.AstralSoulStacks >= AstralSoulCap)
            ? 1
            : 0;

        // 无有效目标时屏蔽全部需目标瞬发 GCD（异言/悖论/火苗/雷/绝望）。
        var maskedPoly = hasValidTarget ? polyglot : 0;
        var maskedParadox = hasValidTarget ? paradoxReady : 0;
        var maskedF3p = hasValidTarget ? f3pReady : 0;
        var maskedThunder = hasValidTarget ? thunderUrgent : 0;
        var maskedDespair = hasValidTarget ? despairReady : 0;

        var availableInstantGcds = (byte)Math.Clamp(
            tripleStacks + swiftAvail + maskedPoly + maskedParadox + maskedF3p + maskedThunder + maskedDespair,
            0,
            255);
        var breakdown = (byte)(
            Math.Clamp(maskedPoly, 0, 3)
            | (Math.Clamp(tripleCharges + (tripleActive ? 1 : 0), 0, 3) << 2)
            | (swiftAvail > 0 ? (1 << 4) : 0)
            | (maskedParadox > 0 ? (1 << 5) : 0)
            | (maskedF3p > 0 ? (1 << 6) : 0)
            | ((maskedThunder > 0 || maskedDespair > 0) ? (1 << 7) : 0));

        // 计算跨上天被动 CD / 通晓回复（仅用于上天后的位移段）。
        var postDowntimeRegen = 0.0;
        var dtStart = plan.IsAvailable ? plan.NextUntargetableInMs : -1;
        var dtDuration = plan.IsAvailable ? plan.NextUntargetableDurationMs : 0;
        var dtEnd = dtStart >= 0 && dtDuration > 0 ? dtStart + dtDuration : -1;
        if (plan.IsAvailable && dtDuration > 0)
        {
            double dtMs = dtDuration;
            var keepingAspect = gauge is { IsEnochianActive: true } aspectGauge
                && (aspectGauge.InAstralFire || aspectGauge.InUmbralIce);
            var polyRegen = keepingAspect
                ? Math.Min(Math.Max(0, maxPoly - polyglot), dtMs / (double)EnochianTimerMs)
                : 0.0;

            var swiftCdMs = swiftAction?.CooldownRemainingMs is > 0 and var scd ? scd : 0L;
            var swiftRegen = level >= SwiftcastLevel && !swiftReady && !swiftActive
                ? (swiftCdMs > 0 ? (dtMs >= swiftCdMs ? 1.0 : 0.0) : Math.Min(1.0, dtMs / 40_000.0))
                : 0.0;

            var maxMissingTriple = level >= TriplecastLevel ? Math.Max(0, 2 - tripleCharges) : 0;
            var tripleRegen = 0.0;
            if (maxMissingTriple > 0)
            {
                var tripleNextCdMs = tripleAction?.NextChargeRemainingMs is > 0 and var tcd
                    ? tcd
                    : (tripleAction?.CooldownRemainingMs is > 0 and var trcd ? trcd : 0L);
                if (tripleNextCdMs > 0)
                {
                    var gained = dtMs >= tripleNextCdMs
                        ? Math.Min(maxMissingTriple, 1 + (int)((dtMs - tripleNextCdMs) / 60_000.0))
                        : 0;
                    tripleRegen = gained * 3.0;
                }
                else
                {
                    tripleRegen = Math.Min(maxMissingTriple, dtMs / 60_000.0) * 3.0;
                }
            }

            postDowntimeRegen = polyRegen + swiftRegen + tripleRegen;
        }

        var hasPlan = plan.IsAvailable && (plan.CurrentlyUntargetable || plan.SegmentCount > 0);
        var anyTargetableSegment = false;
        var hasChosenSeg = false;
        var chosenStartMs = int.MaxValue;
        var chosenDeadlineMs = int.MaxValue;
        var chosenIsContinuous = false;
        var chosenIsSlidecast = false;
        var chosenCastMs = 0;
        byte chosenK = 0;
        var preDtDemand = 0.0;
        var postDtDemand = 0.0;

        if (plan.IsAvailable && plan.SegmentCount > 0 && !plan.CurrentlyUntargetable)
        {
            for (var i = 0; i < plan.SegmentCount; i++)
            {
                var seg = plan.GetSegment(i);
                if (seg.Probability <= 0f || (seg.Flags & MovementSegmentFlags.OverlapsUntargetable) != 0)
                    continue;

                anyTargetableSegment = true;
                var isContinuous = (seg.Flags & MovementSegmentFlags.ContinuousRequired) != 0
                    || seg.MaxSingleStopMs == 0;
                var segMoveMs = Math.Max(0f, seg.DistanceYalms) / BlackMageContext.PlayerMoveSpeedYps * 1_000.0;
                var segCastMs = 0;
                byte segK = 0;
                var slidecastOk = !isContinuous
                    && TryPlanSlidecastChain(in seg, gcdMs, segMoveMs, out segCastMs, out segK);

                var segInstantGcds = slidecastOk
                    ? 0.0
                    : Math.Max(1.0, Math.Ceiling(segMoveMs / Math.Max(1_500.0, gcdMs)))
                        * Math.Clamp(seg.Probability, 0f, 1f);
                var isPostDt = dtEnd > 0 && seg.StartEarliestMs >= dtEnd;
                if (isPostDt)
                    postDtDemand += segInstantGcds;
                else
                    preDtDemand += segInstantGcds;

                if (!hasChosenSeg
                    || seg.StartEarliestMs < chosenStartMs
                    || (seg.StartEarliestMs == chosenStartMs && seg.DeadlineMs < chosenDeadlineMs))
                {
                    hasChosenSeg = true;
                    chosenStartMs = seg.StartEarliestMs;
                    chosenDeadlineMs = seg.DeadlineMs;
                    chosenIsContinuous = isContinuous;
                    chosenIsSlidecast = slidecastOk;
                    chosenCastMs = slidecastOk ? segCastMs : 0;
                    chosenK = slidecastOk ? segK : (byte)0;
                }
            }
        }

        var allDowntime = hasPlan && (plan.CurrentlyUntargetable || !anyTargetableSegment);
        var netPostDtDemand = Math.Max(0.0, postDtDemand - postDowntimeRegen);
        var totalPlanDemand = allDowntime ? 0 : (int)Math.Ceiling(preDtDemand + netPostDtDemand);

        var llActive = (playerBuffs & BlackMagePolicy.BuffLeyLines) != 0;
        var llInCircle = (playerBuffs & BlackMagePolicy.BuffCircleOfPower) != 0;
        var llRemainingMs = llActive
            ? Math.Max(0L, FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, LeyLinesStatus) ?? 0L)
            : 0L;
        var btlReady = level >= BetweenTheLinesLevel && llActive && !llInCircle && BlackMagePolicy.Ready(frame, BetweenTheLines);
        var retraceReady = level >= RetraceLevel && llActive && !llInCircle && BlackMagePolicy.Ready(frame, Retrace);
        var amReady = level >= AetherialManipulationLevel
            && !frame.WorldHints.ForbiddenDirectionsActive
            && BlackMagePolicy.Ready(frame, AetherialManipulation);

        var flags = CasterMoveCommitmentFlags.IsValid;
        if (amReady || btlReady || retraceReady)
            flags |= CasterMoveCommitmentFlags.CanWeaveTeleport;
        if (btlReady)
            flags |= CasterMoveCommitmentFlags.SelfAnchorReturnReady;
        if (amReady)
            flags |= CasterMoveCommitmentFlags.DashToAllyReady;

        int plannedNextCastMs;
        const int stopFlushMarginMs = 60;
        if (hasChosenSeg)
        {
            if (chosenIsContinuous)
            {
                plannedNextCastMs = 0;
            }
            else if (chosenIsSlidecast)
            {
                plannedNextCastMs = chosenCastMs;
                flags |= CasterMoveCommitmentFlags.RequestSlidecastAdvance | CasterMoveCommitmentFlags.NeedStopBeforeNextCast;
            }
            else
            {
                plannedNextCastMs = 0;
            }
        }
        else if (frame.Player.IsCasting == true)
        {
            plannedNextCastMs = (int)Math.Clamp(frame.Player.CastRemainingMs ?? 0L, 0L, int.MaxValue);
            flags |= CasterMoveCommitmentFlags.RequestSlidecastAdvance | CasterMoveCommitmentFlags.NeedStopBeforeNextCast;
        }
        else
        {
            plannedNextCastMs = (swiftActive || tripleActive) ? 0 : 2_000;
            if (plannedNextCastMs > 0)
            {
                var slidecastRegime = frame.WorldHints.CasterMobility.IsAvailable
                    && frame.WorldHints.CasterMobility.Regime == CasterMovementRegime.SlidecastRatchet;
                if (slidecastRegime || frame.Player.IsMoving == true)
                    flags |= CasterMoveCommitmentFlags.NeedStopBeforeNextCast;
                if (slidecastRegime)
                    flags |= CasterMoveCommitmentFlags.RequestSlidecastAdvance;
            }
        }

        var commitment = new CasterMoveCommitment
        {
            PlannedNextCastMs = plannedNextCastMs,
            StopFlushMarginMs = stopFlushMarginMs,
            SelfAnchorRemainingMs = (int)Math.Clamp(llRemainingMs, 0L, int.MaxValue),
            AvailableInstantGcds = availableInstantGcds,
            InstantGcdBreakdown = breakdown,
            Flags = flags,
            Reserved = 0,
        };

        return new BlmMovementPlanEval(
            HasPlan: hasPlan,
            AllDowntime: allDowntime,
            DemandInstantGcds: totalPlanDemand,
            UsesSlidecastChain: chosenIsSlidecast,
            SlidecastChainK: chosenK,
            PlannedSlidecastCastMs: chosenCastMs,
            Commitment: commitment);
    }

    private static bool TryPlanSlidecastChain(
        in MovementSegment seg,
        int gcdMs,
        double segMoveMs,
        out int candidateCastMs,
        out byte k)
    {
        const int slidecastMs = 450;
        var availableMs = seg.DeadlineMs > seg.StartEarliestMs
            ? seg.DeadlineMs - seg.StartEarliestMs
            : int.MaxValue;

        // 优先零成本 F4(2000ms) 滑步链，其次半读条 AF3 冰三/UI3 火三(1750ms) 滑步链（k = 1..4）。
        if (TryFitSlidecastCandidate(2_000, slidecastMs, seg.MaxSingleStopMs, gcdMs, segMoveMs, availableMs, out k))
        {
            candidateCastMs = 2_000;
            return true;
        }

        if (TryFitSlidecastCandidate(1_750, slidecastMs, seg.MaxSingleStopMs, gcdMs, segMoveMs, availableMs, out k))
        {
            candidateCastMs = 1_750;
            return true;
        }

        candidateCastMs = 0;
        k = 0;
        return false;
    }

    private static bool TryFitSlidecastCandidate(
        int castMs,
        int slidecastMs,
        int maxSingleStopMs,
        int gcdMs,
        double segMoveMs,
        int availableMs,
        out byte k)
    {
        var lockedMs = Math.Max(0, castMs - slidecastMs);
        if (maxSingleStopMs < lockedMs)
        {
            k = 0;
            return false;
        }

        var freeMsPerCast = Math.Min(gcdMs, slidecastMs + Math.Max(0, gcdMs - castMs));
        if (freeMsPerCast <= 0)
        {
            k = 0;
            return false;
        }

        var neededK = segMoveMs <= 0.0 ? 1 : (int)Math.Ceiling(segMoveMs / freeMsPerCast);
        if (neededK is < 1 or > 4)
        {
            k = 0;
            return false;
        }

        var chainDurationMs = (neededK - 1) * gcdMs + lockedMs;
        if (availableMs < chainDurationMs)
        {
            k = 0;
            return false;
        }

        k = (byte)neededK;
        return true;
    }

    private void ObserveCompletedEvents(
        ICombatFrame frame,
        long nowMs,
        bool inUi,
        bool inAf,
        byte uiStacks,
        uint mp,
        byte uh)
    {
        var events = frame.Events.Events.Span;
        var playerId = frame.Player.ObjectId;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if ((e.Kind != CombatEventKind.ActionEffect && e.Kind != CombatEventKind.CastFinished)
                || e.ErrorCode != ErrorCode.None
                || e.ActorObjectId != playerId)
            {
                continue;
            }

            if (HasCastCancelledEvent(frame, e.ActionId))
                continue;

            var key = KeyForActionId(e.ActionId);
            if (key == default || IsLatestActionFailed(frame, key, e.ActionId))
                continue;

            ApplyCompletedCast(
                nowMs,
                e.ActionId,
                key,
                inUi,
                inAf,
                startedInUi: inUi,
                startedInAf: inAf,
                uiStacks,
                _pendingIceMpActionId == e.ActionId && nowMs <= _pendingIceMpGainUntilMs ? _pendingIceMpBaseline : mp,
                mp,
                uh);
        }
    }

    private void ObserveInstantExecutionHistory(
        ICombatFrame frame,
        long nowMs,
        bool inUi,
        bool inAf,
        byte uiStacks,
        uint mp,
        byte uh,
        bool currentInstantReady,
        bool currentFirestarter)
    {
        if (frame.Player.IsCasting == true || _lastCastActionId is not null)
            return;

        var sinceMs = nowMs - IcePendingGraceMs;
        var entries = frame.ExecutionHistory.Entries.Span;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.Sequence <= _handledInstantSequence
                || entry.OccurredAtMs < sinceMs
                || entry.ActorObjectId != frame.Player.ObjectId
                || entry.State is not (ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed))
            {
                continue;
            }

            if (IsLatestActionFailed(frame, entry.ActionKey, entry.ActualId)
                || HasCastCancelledEvent(frame, entry.ActualId))
            {
                _handledInstantSequence = Math.Max(_handledInstantSequence, entry.Sequence);
                continue;
            }

            var isUmbralSoul = entry.ActionKey == UmbralSoul.Key;
            var isInstant = isUmbralSoul
                || currentInstantReady
                || _lastInstantReady
                || (entry.ActionKey == FireIII.Key && (currentFirestarter || _lastFirestarter));
            if (!isInstant)
                continue;

            var actionId = entry.ActualId != 0 ? entry.ActualId : CanonicalIdForKey(entry.ActionKey);
            if (actionId == 0)
                continue;

            _handledInstantSequence = Math.Max(_handledInstantSequence, entry.Sequence);
            ApplyCompletedCast(
                nowMs,
                actionId,
                entry.ActionKey,
                inUi,
                inAf,
                startedInUi: inUi,
                startedInAf: inAf,
                uiStacks,
                mp,
                mp,
                uh);
        }
    }

    private void ApplyCompletedCast(
        long nowMs,
        uint actionId,
        ActionCatalogKey key,
        bool inUi,
        bool inAf,
        bool startedInUi,
        bool startedInAf,
        byte uiStacks,
        uint baselineMp,
        uint currentMp,
        byte currentUh)
    {
        if ((actionId == BlizzardIV.CanonicalId || actionId == Freeze.CanonicalId) && inUi)
        {
            SetIceHeartAndMpPending(nowMs, actionId, key, currentUh, currentMp);
        }
        else if ((actionId == Blizzard.CanonicalId
                || actionId == BlizzardII.CanonicalId
                || actionId == HighBlizzardII.CanonicalId
                || actionId == UmbralSoul.CanonicalId)
            && inUi
            && (startedInUi || actionId == UmbralSoul.CanonicalId)
            && currentMp < MaxMp)
        {
            SetPendingIceMpGain(nowMs, actionId, key, uiStacks, baselineMp);
        }

        if ((actionId == BlizzardIII.CanonicalId || actionId == HighBlizzardII.CanonicalId) && inAf && startedInAf)
        {
            SetElementTransition(nowMs, BlackMageElementTransition.ToUmbralIce, actionId, key);
        }
        else if ((actionId == FireIII.CanonicalId || actionId == HighFireII.CanonicalId) && inUi && startedInUi)
        {
            SetElementTransition(nowMs, BlackMageElementTransition.ToAstralFire, actionId, key);
        }
    }

    private void SetIceHeartAndMpPending(long nowMs, uint actionId, ActionCatalogKey key, byte currentUh, uint currentMp)
    {
        _iceMpRestorePendingUntilMs = currentMp < 9_000 ? nowMs + IcePendingGraceMs : long.MinValue;
        _iceHeartsPendingUntilMs = currentUh < UmbralHeartCap ? nowMs + IcePendingGraceMs : long.MinValue;
        _icePendingActionId = actionId;
        _icePendingActionKey = key;
    }

    private void SetPendingIceMpGain(long nowMs, uint actionId, ActionCatalogKey key, byte uiStacks, uint baselineMp)
    {
        var gain = (uint)MpForUmbralIce(uiStacks);
        if (gain == 0 || baselineMp >= MaxMp)
            return;

        _pendingIceMpGainUntilMs = nowMs + IcePendingGraceMs;
        _pendingIceMpGainAmount = gain;
        _pendingIceMpBaseline = baselineMp;
        _pendingIceMpActionId = actionId;
        _pendingIceMpActionKey = key;
    }

    private void SetElementTransition(long nowMs, BlackMageElementTransition target, uint actionId, ActionCatalogKey key)
    {
        _elementTransition = target;
        _elementTransitionUntilMs = nowMs + ElementTransitionGraceMs;
        _elementTransitionActionId = actionId;
        _elementTransitionActionKey = key;
    }

    private void ClearIceHeartAndMpPending()
    {
        _iceMpRestorePendingUntilMs = long.MinValue;
        _iceHeartsPendingUntilMs = long.MinValue;
        _icePendingActionId = 0;
        _icePendingActionKey = default;
    }

    private void ClearPendingIceMpGain()
    {
        _pendingIceMpGainUntilMs = long.MinValue;
        _pendingIceMpGainAmount = 0;
        _pendingIceMpBaseline = 0;
        _pendingIceMpActionId = 0;
        _pendingIceMpActionKey = default;
    }

    private void ClearElementTransition()
    {
        _elementTransition = BlackMageElementTransition.None;
        _elementTransitionUntilMs = long.MinValue;
        _elementTransitionActionId = 0;
        _elementTransitionActionKey = default;
    }

    private static bool HasOwnedStatus(ICombatFrame frame, uint statusId)
    {
        if (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, statusId) is > 0)
            return true;

        var playerId = frame.Player.ObjectId;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId == playerId
                && status.SourceObjectId == playerId
                && status.StatusId == statusId
                && status.RemainingMs is > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasCastCancelledEvent(ICombatFrame frame, uint actionId)
    {
        var events = frame.Events.Events.Span;
        var playerId = frame.Player.ObjectId;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if (e.Kind == CombatEventKind.CastCancelled
                && e.ActorObjectId == playerId
                && (e.ActionId == actionId || e.ActionId == 0))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsLatestActionFailed(ICombatFrame frame, ActionCatalogKey key, uint actionId)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        var sinceMs = frame.Header.SampledAtMs - FailureLookupWindowMs;
        var found = false;
        ExecutionHistoryEntry latest = default;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < sinceMs)
                continue;
            var matched = key != default ? entry.ActionKey == key : (actionId != 0 && entry.ActualId == actionId);
            if (!matched)
                continue;
            if (!found || entry.Sequence > latest.Sequence)
            {
                latest = entry;
                found = true;
            }
        }

        return found && latest.State is ExecutionHistoryState.Cancelled
            or ExecutionHistoryState.Rejected
            or ExecutionHistoryState.TimedOut;
    }

    private static ActionCatalogKey KeyForActionId(uint actionId)
    {
        if (actionId == BlizzardIV.CanonicalId) return BlizzardIV.Key;
        if (actionId == Freeze.CanonicalId) return Freeze.Key;
        if (actionId == Blizzard.CanonicalId) return Blizzard.Key;
        if (actionId == BlizzardII.CanonicalId) return BlizzardII.Key;
        if (actionId == HighBlizzardII.CanonicalId) return HighBlizzardII.Key;
        if (actionId == UmbralSoul.CanonicalId) return UmbralSoul.Key;
        if (actionId == BlizzardIII.CanonicalId) return BlizzardIII.Key;
        if (actionId == FireIII.CanonicalId) return FireIII.Key;
        if (actionId == HighFireII.CanonicalId) return HighFireII.Key;
        return default;
    }

    private void ObserveRepeatedHardcastCancels(ICombatFrame frame, long nowMs, bool inCombat)
    {
        if (!inCombat || frame.Player.IsDead == true)
        {
            ResetHardcastCancelReflex();
            return;
        }

        if (_lastEventCancelMs != long.MinValue && nowMs - _lastEventCancelMs > 2_500L)
        {
            _consecutiveEventCancels = 0;
            _lastEventCancelMs = long.MinValue;
        }
        if (_lastHistoryCancelMs != long.MinValue && nowMs - _lastHistoryCancelMs > 2_500L)
        {
            _consecutiveHistoryCancels = 0;
            _lastHistoryCancelMs = long.MinValue;
        }

        var playerId = frame.Player.ObjectId;

        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if (e.ActorObjectId != playerId)
                continue;

            if (e.Kind == CombatEventKind.CastCancelled
                && (e.ActionId == 0 || IsHardcastCancelTrackedActionId(e.ActionId)))
            {
                if (e.SourceSequence != 0 && e.SourceSequence <= _lastCancelEventSequence)
                    continue;
                if (e.SourceSequence == 0 && _lastEventCancelMs == nowMs)
                    continue;
                if (e.SourceSequence != 0)
                    _lastCancelEventSequence = e.SourceSequence;
                RecordEventHardcastCancel(nowMs);
            }
            else if ((e.Kind == CombatEventKind.ActionEffect || e.Kind == CombatEventKind.CastFinished)
                && e.ErrorCode == ErrorCode.None
                && IsBlmGcdSpellActionId(e.ActionId))
            {
                ResetHardcastCancelReflex();
            }
        }

        var entries = frame.ExecutionHistory.Entries.Span;
        var sinceMs = nowMs - 2_500L;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.Sequence <= _handledCancelHistorySequence
                || entry.OccurredAtMs < sinceMs
                || entry.ActorObjectId != playerId)
            {
                continue;
            }

            if (entry.State == ExecutionHistoryState.Cancelled && IsHardcastCancelTrackedKey(entry.ActionKey))
            {
                _handledCancelHistorySequence = entry.Sequence;
                RecordHistoryHardcastCancel(nowMs);
            }
            else if (entry.State == ExecutionHistoryState.Confirmed)
            {
                _handledCancelHistorySequence = entry.Sequence;
                if (IsBlmGcdSpellKey(entry.ActionKey))
                    ResetHardcastCancelReflex();
            }
        }
    }

    private void RecordEventHardcastCancel(long nowMs)
    {
        if (_lastEventCancelMs != long.MinValue && nowMs - _lastEventCancelMs <= 2_000L)
            _consecutiveEventCancels++;
        else
            _consecutiveEventCancels = 1;
        _lastEventCancelMs = nowMs;
        if (_consecutiveEventCancels >= 2)
            _hardcastCancelReflexUntilMs = nowMs + 1_500L;
    }

    private void RecordHistoryHardcastCancel(long nowMs)
    {
        if (_lastHistoryCancelMs != long.MinValue && nowMs - _lastHistoryCancelMs <= 2_000L)
            _consecutiveHistoryCancels++;
        else
            _consecutiveHistoryCancels = 1;
        _lastHistoryCancelMs = nowMs;
        if (_consecutiveHistoryCancels >= 2)
            _hardcastCancelReflexUntilMs = nowMs + 1_500L;
    }

    private void ResetHardcastCancelReflex()
    {
        _consecutiveEventCancels = 0;
        _lastEventCancelMs = long.MinValue;
        _consecutiveHistoryCancels = 0;
        _lastHistoryCancelMs = long.MinValue;
        _hardcastCancelReflexUntilMs = long.MinValue;
    }

    private static bool IsHardcastCancelTrackedKey(ActionCatalogKey key) =>
        key == FireIV.Key
        || key == FlareStar.Key
        || key == Flare.Key
        || key == BlizzardIII.Key
        || key == BlizzardIV.Key
        || key == FireIII.Key
        || key == Fire.Key
        || key == Blizzard.Key
        || key == FireII.Key
        || key == HighFireII.Key
        || key == BlizzardII.Key
        || key == HighBlizzardII.Key
        || key == Freeze.Key;

    private static bool IsBlmGcdSpellKey(ActionCatalogKey key) =>
        IsHardcastCancelTrackedKey(key)
        || key == Xenoglossy.Key
        || key == Foul.Key
        || key == Paradox.Key
        || key == Despair.Key
        || key == HighThunder.Key
        || key == HighThunderII.Key
        || key == ThunderIII.Key
        || key == ThunderIV.Key
        || key == Thunder.Key
        || key == ThunderII.Key
        || key == UmbralSoul.Key
        || key == Scathe.Key;

    private static bool IsHardcastCancelTrackedActionId(uint actionId) =>
        actionId == FireIV.CanonicalId
        || actionId == FlareStar.CanonicalId
        || actionId == Flare.CanonicalId
        || actionId == BlizzardIII.CanonicalId
        || actionId == BlizzardIV.CanonicalId
        || actionId == FireIII.CanonicalId
        || actionId == Fire.CanonicalId
        || actionId == Blizzard.CanonicalId
        || actionId == FireII.CanonicalId
        || actionId == HighFireII.CanonicalId
        || actionId == BlizzardII.CanonicalId
        || actionId == HighBlizzardII.CanonicalId
        || actionId == Freeze.CanonicalId;

    private static bool IsBlmGcdSpellActionId(uint actionId) =>
        IsHardcastCancelTrackedActionId(actionId)
        || actionId == Xenoglossy.CanonicalId
        || actionId == Foul.CanonicalId
        || actionId == Paradox.CanonicalId
        || actionId == Despair.CanonicalId
        || actionId == HighThunder.CanonicalId
        || actionId == HighThunderII.CanonicalId
        || actionId == ThunderIII.CanonicalId
        || actionId == ThunderIV.CanonicalId
        || actionId == Thunder.CanonicalId
        || actionId == ThunderII.CanonicalId
        || actionId == UmbralSoul.CanonicalId
        || actionId == Scathe.CanonicalId;

    private static uint CanonicalIdForKey(ActionCatalogKey key)
    {
        if (key == BlizzardIV.Key) return BlizzardIV.CanonicalId;
        if (key == Freeze.Key) return Freeze.CanonicalId;
        if (key == Blizzard.Key) return Blizzard.CanonicalId;
        if (key == BlizzardII.Key) return BlizzardII.CanonicalId;
        if (key == HighBlizzardII.Key) return HighBlizzardII.CanonicalId;
        if (key == UmbralSoul.Key) return UmbralSoul.CanonicalId;
        if (key == BlizzardIII.Key) return BlizzardIII.CanonicalId;
        if (key == FireIII.Key) return FireIII.CanonicalId;
        if (key == HighFireII.Key) return HighFireII.CanonicalId;
        return 0;
    }
}
