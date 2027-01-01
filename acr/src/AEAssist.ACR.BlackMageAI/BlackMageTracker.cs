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
    bool PlanAllDowntime = false,
    bool ReserveConservative = false,
    bool ReserveCoverageKnown = false,
    long ResolvedNextDowntimeInMs = long.MaxValue,
    bool ResolvedUsingWorldDowntime = false);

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
    long HardcastCancelReflexUntilMs = long.MinValue,
    long AcceptedCandidateSubmittedAtMs = long.MinValue,
    int AcceptedCandidateLocalId = 0,
    uint AcceptedCandidateActualId = 0,
    bool AcceptedCandidateEffectApplied = false,
    long ManualLeyLinesExitSuppressUntilMs = long.MinValue,
    long FirestarterPendingUntilMs = long.MinValue)
{
    internal const long TransposeEffectGraceMs = 1_200;
    internal const long StarSpiritEntryGraceMs = 4_000;
    internal const long FirestarterPendingGraceMs = 1_200;

    /// <summary>判断近期硬读条是否连续被取消，需要立即改用瞬发资源打破打断循环。</summary>
    public bool IsHardcastRepeatedlyCancelled(ICombatFrame frame) =>
        frame.Header.SampledAtMs <= HardcastCancelReflexUntilMs;

    /// <summary>判断玩家手动离开黑魔纹后的自动回跳冷却抑制是否仍在生效。</summary>
    public bool IsManualLeyLinesExitSuppressed(ICombatFrame frame) =>
        ManualLeyLinesExitSuppressUntilMs != long.MinValue
        && frame.Header.SampledAtMs <= ManualLeyLinesExitSuppressUntilMs;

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
        // 星灵移位进冰（星灵进冰路径）由 StarSpiritEntryActive 表达，不叠加通用切态宽限，避免压制随后的瞬发增益织入。
        if (IsStarSpiritEntryActive(frame))
            return false;

        if (gauge.InUmbralIce)
        {
            if (TransposeDirection == BlackMageElementTransition.ToAstralFire
                && frame.Header.SampledAtMs <= TransposePendingUntilMs)
            {
                return true;
            }

            return ((gauge.UmbralIceStacks >= ElementStackCap || (level < BlizzardIIILevel && effectiveIceMp >= 9_000))
                    && (effectiveIceMp >= 9_000 || iceMpPending)
                    || (level >= FlareStarLevel && gauge.UmbralHearts >= UmbralHeartCap && (effectiveIceMp >= 2_500 || iceMpPending)))
                && FrameQuery.Action(frame, Transpose.Key) is { ResolvedId: { } resolvedId, CooldownDurationMs: > 0, CooldownRemainingMs: > 0 } tr
                && resolvedId == Transpose.CanonicalId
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
                && FrameQuery.Action(frame, Transpose.Key) is { ResolvedId: { } resolvedId, CooldownDurationMs: > 0, CooldownRemainingMs: > 0 } tr
                && resolvedId == Transpose.CanonicalId
                && tr.CooldownDurationMs - tr.CooldownRemainingMs <= TransposeEffectGraceMs;
        }

        return false;
    }

    /// <summary>判断单体「星灵移位进冰 + 瞬发冰封 III」流程是否仍在宽限期内。</summary>
    public bool IsStarSpiritEntryActive(ICombatFrame frame) =>
        frame.Header.SampledAtMs <= StarSpiritEntryUntilMs;

    /// <summary>判断星极火（未满 3 层）悖论已消耗后火苗状态是否仍在服务端回包宽限期内。</summary>
    public bool IsFirestarterPending(ICombatFrame frame, in BlackMageGauge gauge) =>
        gauge.InAstralFire
        && gauge.AstralFireStacks < ElementStackCap
        && !gauge.IsParadoxActive
        && frame.Header.SampledAtMs <= FirestarterPendingUntilMs;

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
        _planUsesSlidecastChain = false;
        _planSlidecastChainK = 0;
        _planSlidecastCastMs = 0;
        _planAllDowntime = false;
        _lastDowntime = BlackMageDowntimeBudget.Unknown;
        _reserveConservative = false;
        _reserveCoverageKnown = false;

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
        var eval = EvaluateMovementPlan(frame, level, gauge, playerBuffs, dotRemainingMs, gcdMs, hasAttackTarget, in _lastDowntime);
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

    /// <summary>
    /// 在决策提交后记录瞬发冰相/切相法术的待生效窗口。
    /// 星灵移位与一次性魔纹/回跳/搬圈请求不在 resolver 内提前写状态或清除，改由后续观测（冷却启动、执行历史、
    /// 量谱翻转）建立/释放，未受理或拒绝时不留下错误待确认状态。
    /// </summary>
    public void TrackPostDecision(ICombatFrame frame, in ResolverResult result, string? matchedRuleId = null)
    {
        var nowMs = frame.Header.SampledAtMs;
        if (result.Outcome != ResolverOutcome.Execute)
            return;

        var key = result.Intent.ActionKey;
        if (key == LeyLines.Key || key == Retrace.Key || key == BetweenTheLines.Key)
            return;

        var gauge = frame.JobGauge?.BlackMage;

        // 星灵移位进冰：resolver 只登记待观测意图，下一帧观测到受理后的冷却启动才建立临星灵进冰宽限。
        if (key == Transpose.Key
            && matchedRuleId == BlackMageOgcdRules.TransposeStarSpiritRuleId
            && gauge is { InAstralFire: true })
        {
            _starSpiritEntryArmedUntilMs = nowMs + BlackMageTrackerSnapshot.TransposeEffectGraceMs;
            return;
        }

        // 其余星灵移位：仅由受理后观测到的冷却/量谱证据建立宽限，见 IsTransposeEffectPending。
        if (key == Transpose.Key)
            return;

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

        if (key == Paradox.Key)
        {
            if (g.InAstralFire && g.AstralFireStacks < ElementStackCap && !firestarter)
                _firestarterPendingUntilMs = nowMs + BlackMageTrackerSnapshot.FirestarterPendingGraceMs;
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

    private const long AcceptedCandidateGraceMs = 1_500L;
    private const long AcceptedCandidateStaleMs = 6_000L;

    /// <summary>v3 受理通知记录：仅保存获选候选已被游戏受理的事实（含替换后的实际动作/目标与是否瞬发），不在此写效果窗口或承诺。</summary>
    public void RecordWindowCandidateAccepted(in AcceptedCandidate accepted, ActionCatalogKey actualKey, bool wasInstant)
    {
        _acceptedCandidateAttemptId = accepted.AttemptId;
        _acceptedCandidateSubmittedAtMs = accepted.SubmittedAtMs;
        _acceptedCandidateLocalId = accepted.LocalId;
        _acceptedCandidateActualId = accepted.ActualId;
        _acceptedCandidateActionKey = actualKey;
        _acceptedCandidateWasInstant = wasInstant;
        _acceptedCandidateEffectApplied = false;
    }

    private void ClearAcceptedCandidate()
    {
        _acceptedCandidateAttemptId = default;
        _acceptedCandidateSubmittedAtMs = long.MinValue;
        _acceptedCandidateLocalId = 0;
        _acceptedCandidateActualId = 0;
        _acceptedCandidateActionKey = default;
        _acceptedCandidateWasInstant = false;
        _acceptedCandidateEffectApplied = false;
    }

    /// <summary>
    /// 受理与效果分离：受理通知只记录事实；本帧按执行历史确认受理（Submitted/Confirmed）后才建立一次待生效窗口，
    /// Rejected/TimedOut/Cancelled 或长期无确认则清理该受理记录及对应待生效状态。
    /// </summary>
    private void ReconcileAcceptedCandidate(ICombatFrame frame, long nowMs, bool inUi, bool inAf, byte uiStacks, uint mp, byte uh)
    {
        if (_acceptedCandidateSubmittedAtMs == long.MinValue)
            return;

        var failed = false;
        var confirmed = false;
        var submitted = false;
        var entries = frame.ExecutionHistory.Entries.Span;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.ActorObjectId != frame.Player.ObjectId)
                continue;
            var sameAttempt = (_acceptedCandidateAttemptId.Epoch != 0 || _acceptedCandidateAttemptId.Sequence != 0)
                && entry.AttemptId == _acceptedCandidateAttemptId;
            var sameAction = !sameAttempt
                && _acceptedCandidateActualId != 0
                && entry.ActualId == _acceptedCandidateActualId
                && entry.ActionKey == _acceptedCandidateActionKey
                && entry.OccurredAtMs >= _acceptedCandidateSubmittedAtMs
                && entry.OccurredAtMs <= nowMs + 1;
            if (!sameAttempt && !sameAction)
                continue;
            switch (entry.State)
            {
                case ExecutionHistoryState.Submitted:
                    submitted = true;
                    break;
                case ExecutionHistoryState.Confirmed:
                    submitted = true;
                    confirmed = true;
                    break;
                case ExecutionHistoryState.Rejected:
                case ExecutionHistoryState.TimedOut:
                case ExecutionHistoryState.Cancelled:
                    failed = true;
                    break;
            }
        }

        if (failed)
        {
            ClearAcceptedCandidatePendingEffect();
            ClearAcceptedCandidate();
            return;
        }

        if (confirmed)
        {
            // 执行历史已确认动作发生：受理记录退出；待生效窗口仍由量谱/状态实测与既有超时清理，避免量谱滞后时重复施放。
            ClearAcceptedCandidate();
            return;
        }

        if (_acceptedCandidateEffectApplied && IsAcceptedCandidateEffectObserved(inUi, inAf, mp, uh))
        {
            // 量谱/状态实测已观测到对应切态/回蓝/灵极心变化（效果确认）：清理待生效窗口与受理记录。
            ClearAcceptedCandidatePendingEffect();
            ClearAcceptedCandidate();
            return;
        }

        if (!submitted)
        {
            if (nowMs - _acceptedCandidateSubmittedAtMs > AcceptedCandidateGraceMs)
            {
                ClearAcceptedCandidatePendingEffect();
                ClearAcceptedCandidate();
            }
            return;
        }

        if (!_acceptedCandidateEffectApplied)
        {
            _acceptedCandidateEffectApplied = true;
            ApplyAcceptedCandidatePendingEffect(frame, nowMs, inUi, inAf, uiStacks, mp, uh);
        }
        else if (nowMs - _acceptedCandidateSubmittedAtMs > AcceptedCandidateStaleMs)
        {
            // 长期只有 Submitted 无确认：按超时回滚待生效状态，避免陈旧受理记录继续压制正常决策。
            ClearAcceptedCandidatePendingEffect();
            ClearAcceptedCandidate();
        }
    }

    /// <summary>受理后建立的待生效窗口是否已由量谱/状态实测确认（证据仅取对应状态变化，不凭请求凭据）。</summary>
    private bool IsAcceptedCandidateEffectObserved(bool inUi, bool inAf, uint mp, byte uh)
    {
        var actionId = _acceptedCandidateActualId;
        if (actionId == 0)
            return false;
        if (_elementTransitionActionId == actionId)
        {
            return _elementTransition switch
            {
                BlackMageElementTransition.ToUmbralIce => inUi,
                BlackMageElementTransition.ToAstralFire => inAf,
                _ => false,
            };
        }
        if (_pendingIceMpActionId == actionId)
            return !inUi || mp > _pendingIceMpBaseline || mp >= MaxMp;
        if (_icePendingActionId == actionId)
            return !inUi || (uh >= UmbralHeartCap && mp >= 9_000);
        return false;
    }

    /// <summary>为已受理的瞬发候选建立待生效窗口（与 resolver 路径 TrackPostDecision 的瞬发分支同口径）；硬读条不在此建立。</summary>
    private void ApplyAcceptedCandidatePendingEffect(ICombatFrame frame, long nowMs, bool inUi, bool inAf, byte uiStacks, uint mp, byte uh)
    {
        var actionId = _acceptedCandidateActualId;
        var key = _acceptedCandidateActionKey;
        if (actionId == 0 || key == default)
            return;
        if (actionId == UmbralSoul.CanonicalId)
        {
            if (inUi && mp < MaxMp)
                SetPendingIceMpGain(nowMs, actionId, key, uiStacks, mp);
            return;
        }
        if (actionId == Paradox.CanonicalId)
        {
            if (inAf && !HasOwnedStatus(frame, FirestarterStatus)
                && frame.JobGauge?.BlackMage is { AstralFireStacks: < ElementStackCap })
            {
                _firestarterPendingUntilMs = nowMs + BlackMageTrackerSnapshot.FirestarterPendingGraceMs;
            }
            return;
        }
        if (!_acceptedCandidateWasInstant)
            return;
        if ((actionId == BlizzardIV.CanonicalId || actionId == Freeze.CanonicalId) && inUi)
            SetIceHeartAndMpPending(nowMs, actionId, key, uh, mp);
        else if ((actionId == Blizzard.CanonicalId || actionId == BlizzardII.CanonicalId || actionId == HighBlizzardII.CanonicalId) && inUi && mp < MaxMp)
            SetPendingIceMpGain(nowMs, actionId, key, uiStacks, mp);
        else if ((actionId == BlizzardIII.CanonicalId || actionId == HighBlizzardII.CanonicalId) && inAf)
            SetElementTransition(nowMs, BlackMageElementTransition.ToUmbralIce, actionId, key);
        else if ((actionId == FireIII.CanonicalId || actionId == HighFireII.CanonicalId) && inUi)
            SetElementTransition(nowMs, BlackMageElementTransition.ToAstralFire, actionId, key);
    }

    /// <summary>拒绝/超时/回滚时仅清理与该受理实际动作绑定的待生效窗口，不误伤其它动作的既有观测状态。</summary>
    private void ClearAcceptedCandidatePendingEffect()
    {
        var actionId = _acceptedCandidateActualId;
        if (actionId == 0)
            return;
        if (_elementTransitionActionId == actionId)
            ClearElementTransition();
        if (_icePendingActionId == actionId)
            ClearIceHeartAndMpPending();
        if (_pendingIceMpActionId == actionId)
            ClearPendingIceMpGain();
        if (actionId == Paradox.CanonicalId)
            _firestarterPendingUntilMs = long.MinValue;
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
            PlanAllDowntime: _planAllDowntime,
            ReserveConservative: _reserveConservative,
            ReserveCoverageKnown: _reserveCoverageKnown,
            ResolvedNextDowntimeInMs: _lastDowntime.NextDowntimeInMs,
            ResolvedUsingWorldDowntime: _lastDowntime.UsingWorldDowntime);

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
            _hardcastCancelReflexUntilMs,
            _acceptedCandidateSubmittedAtMs,
            _acceptedCandidateLocalId,
            _acceptedCandidateActualId,
            _acceptedCandidateEffectApplied,
            _manualLeyLinesExitSuppressUntilMs,
            _firestarterPendingUntilMs);
    }

    /// <summary>
    /// 一次性魔纹/回跳/搬圈请求仅在窗口过期或观测到已受理的活跃执行记录后才释放；未被受理（拒绝/超时/取消）时保留请求。
    /// </summary>
    private void ObserveRequestCompletions(ICombatFrame frame, long nowMs)
    {
        const long observedUseWindowMs = 500;
        if (_requestLeyLinesUntilMs != long.MinValue
            && (nowMs > _requestLeyLinesUntilMs
                || FrameQuery.RecentlyUsedAction(frame, LeyLines.Key, observedUseWindowMs)))
        {
            _requestLeyLinesUntilMs = long.MinValue;
            _requestLeyLinesForceOverHold = false;
        }
        if (_requestRetraceUntilMs != long.MinValue
            && (nowMs > _requestRetraceUntilMs
                || FrameQuery.RecentlyUsedAction(frame, Retrace.Key, observedUseWindowMs)))
        {
            _requestRetraceUntilMs = long.MinValue;
        }
        if (_requestBtlUntilMs != long.MinValue
            && (nowMs > _requestBtlUntilMs
                || FrameQuery.RecentlyUsedAction(frame, BetweenTheLines.Key, observedUseWindowMs)))
        {
            _requestBtlUntilMs = long.MinValue;
        }
    }

    /// <summary>消费上帧星灵移位进冰的待观测意图；只有本帧观测到 Transpose 冷却启动（受理证据）才建立进冰宽限。</summary>
    private void ObserveArmedStarSpiritEntry(ICombatFrame frame, long nowMs)
    {
        if (_starSpiritEntryArmedUntilMs == long.MinValue)
            return;

        var armed = nowMs <= _starSpiritEntryArmedUntilMs;
        _starSpiritEntryArmedUntilMs = long.MinValue;
        if (!armed || !HasRecentTransposeCooldown(frame))
            return;

        _starSpiritEntryUntilMs = nowMs + BlackMageTrackerSnapshot.StarSpiritEntryGraceMs;
        SetElementTransition(nowMs, BlackMageElementTransition.ToUmbralIce, Transpose.CanonicalId, Transpose.Key);
    }

    private static bool HasRecentTransposeCooldown(ICombatFrame frame) =>
        FrameQuery.Action(frame, Transpose.Key) is { ResolvedId: { } resolvedId, CooldownDurationMs: > 0, CooldownRemainingMs: > 0 } transpose
        && resolvedId == Transpose.CanonicalId
        && transpose.CooldownDurationMs - transpose.CooldownRemainingMs <= BlackMageTrackerSnapshot.TransposeEffectGraceMs;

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
        var timelineNowMs = TimelineNowMs(frame);
        var downtime = BlackMageDowntimeBudget.Resolve(frame, timeline, timelineNowMs, hasAttackTarget);
        _lastDowntime = downtime;
        var nextDowntimeMs = downtime.NextDowntimeInMs;
        var planEval = EvaluateMovementPlan(frame, level, gauge, playerBuffs, dotRemainingMs, gcdMs, hasAttackTarget, in downtime);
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
            _reserveConservative = false;
            _reserveCoverageKnown = true;
            return;
        }

        var fightRemainingMs = timeline is not null ? timeline.FightRemainingMs(timelineNowMs) : long.MaxValue;
        var fightEnding = fightRemainingMs <= Math.Max(10_000L, gcdMs * 5L);
        var downtimeSoon = downtime.IsImminent(gcdMs * 2L) && downtime.AutoRelaxEligible;
        // 终战收尾与停手迫近只放宽自动储备；脚本/人工保留下限（scriptReserveMin）继续参与 rInst 与阻断。
        var autoReserveRelaxed = fightEnding || downtimeSoon;

        var liveMechanicsConservative = mob.IsAvailable
            && _turretMode == BlmTurretMode.Conservative
            && frame.Encounter.InCombat == true
            && !(hasAttackTarget && IsCurrentTargetDummy(frame));

        ref readonly var tune = ref BlackMageTuning.Active;
        var alpha = Math.Clamp(tune.StochasticCvarAlpha, 0.0, 1.0);
        var rMax = Math.Max(0, (int)Math.Round(tune.StochasticMaxReserveInstants));

        int mergedDemand;
        bool coverageKnown;
        if (autoReserveRelaxed)
        {
            mergedDemand = 0;
            coverageKnown = true;
        }
        else
        {
            var stochDemand = BlackMageForecastDemand.ComputeStochasticDemand(in mob, gcdMs, alpha, rMax);
            var movementPlan = frame.WorldHints.MovementPlan;
            mergedDemand = BlackMageForecastDemand.MergeInstantDemand(
                hasPlan: planEval.HasPlan,
                planAllDowntime: false,
                planHorizonMs: movementPlan.IsAvailable ? movementPlan.HorizonMs : 0,
                planDemandGcds: planEval.DemandInstantGcds,
                hasStoch: hasStoch,
                stochHorizonMs: mob.StochasticWindowHorizonMs,
                stochDemandGcds: stochDemand,
                out coverageKnown);
        }

        // 只有随机先验存在且视界来源覆盖充分（或已到终战/停手放宽窗口）才放宽保守；仅移动计划不单独解除保守档。
        var relaxable = autoReserveRelaxed || (hasStoch && coverageKnown);
        var conservative = liveMechanicsConservative && !relaxable;
        var rInst = Math.Max(scriptReserveMin, Math.Min(rMax, mergedDemand));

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
            || nextDowntimeMs == 0;

        var polyCap = Math.Max(0, maxPoly - 1);
        int polyFloor;
        if (inHighBuff || polyOvercapping || dumpForEnd || dumpForDowntime || inUntargetableWindow)
        {
            polyFloor = 0;
        }
        else
        {
            polyFloor = Math.Clamp(mergedDemand - nonPolyInstants, 0, polyCap);
            if (scriptReserveMin > 0 && _reservePrefer == BlmReservePrefer.Xenoglossy)
                polyFloor = Math.Min(polyCap, Math.Max(polyFloor, Math.Min(scriptReserveMin, 2)));
        }

        var dRes = Math.Max(0.0, rInst - iAvail);
        _cachedInstantFloor = rInst;
        _cachedPolyFloor = polyFloor;
        _reserveBlocksGreedySwift = (rInst > 0 && iAvail <= rInst + 1.0) || conservative;
        _reserveBlocksGreedyTriple = dRes > 0.0 || conservative;
        _reserveConservative = conservative;
        _reserveCoverageKnown = coverageKnown;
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
        bool hasAttackTarget,
        in BlackMageDowntimeBudget downtime)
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

        // 计算跨上天被动 CD / 通晓回复（仅用于上天后的位移段）；停手起点/时长与储备、倾泻、读条上限同源。
        var postDowntimeRegen = 0.0;
        var dtStart = downtime.IsKnown
            ? (int)Math.Min(int.MaxValue, downtime.NextDowntimeInMs)
            : -1;
        var dtDuration = dtStart >= 0
            ? (int)Math.Min(int.MaxValue, downtime.NextDowntimeDurationMs)
            : 0;
        var dtEnd = dtStart >= 0 && dtDuration > 0 ? (long)dtStart + dtDuration : -1L;
        if (dtStart >= 0 && dtDuration > 0)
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
            var mobility = frame.WorldHints.CasterMobility;
            var canRelaxPlannedInstantStop = mobility.IsAvailable
                && mobility.Regime == CasterMovementRegime.PlannedInstant
                && frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.Pyretic
                && frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.Freezing;
            const int snapshotCushionMs = 350;
            for (var i = 0; i < plan.SegmentCount; i++)
            {
                var seg = plan.GetSegment(i);
                if (seg.Probability <= 0f || (seg.Flags & MovementSegmentFlags.OverlapsUntargetable) != 0)
                    continue;

                var isFutureSeg = (seg.Flags & MovementSegmentFlags.IsFutureLookahead) != 0;
                var evalSeg = seg;
                if (!isFutureSeg
                    && canRelaxPlannedInstantStop
                    && (seg.Flags & MovementSegmentFlags.RequiresSprint) == 0
                    && seg.MaxSingleStopMs == 0
                    && seg.DeadlineMs > seg.StartEarliestMs)
                {
                    var physMoveMs = (int)Math.Ceiling(Math.Max(0f, seg.DistanceYalms) / BlackMageContext.PlayerMoveSpeedYps * 1_000.0);
                    var physStopMs = seg.DeadlineMs - seg.StartEarliestMs - physMoveMs - snapshotCushionMs;
                    if (physStopMs > 0)
                    {
                        evalSeg = seg with
                        {
                            MaxSingleStopMs = physStopMs,
                            Flags = seg.Flags & ~MovementSegmentFlags.ContinuousRequired
                        };
                    }
                }

                anyTargetableSegment = true;
                var isContinuous = (evalSeg.Flags & MovementSegmentFlags.ContinuousRequired) != 0
                    || evalSeg.MaxSingleStopMs == 0;
                var segMoveMs = Math.Max(0f, evalSeg.DistanceYalms) / BlackMageContext.PlayerMoveSpeedYps * 1_000.0;
                var segCastMs = 0;
                byte segK = 0;
                var slidecastOk = !isContinuous
                    && TryPlanSlidecastChain(in evalSeg, gcdMs, segMoveMs, out segCastMs, out segK);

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
                frame,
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

            var key = OpenerAndManualRecoveryPolicy.IsManual(in entry) && entry.ActualId != 0
                ? KeyForActionId(entry.ActualId)
                : entry.ActionKey;
            var isUmbralSoul = key == UmbralSoul.Key;
            var isParadox = key == Paradox.Key;
            var isInstant = isUmbralSoul
                || isParadox
                || currentInstantReady
                || _lastInstantReady
                || (key == FireIII.Key && (currentFirestarter || _lastFirestarter));
            if (!isInstant)
                continue;

            var actionId = entry.ActualId != 0 ? entry.ActualId : CanonicalIdForKey(key);
            if (actionId == 0)
                continue;

            _handledInstantSequence = Math.Max(_handledInstantSequence, entry.Sequence);
            ApplyCompletedCast(
                frame,
                actionId,
                key,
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
        ICombatFrame frame,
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
        var nowMs = frame.Header.SampledAtMs;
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

        // Below Aspect Mastery III, Blizzard II ends in neutral. The pending state clears as soon as fire drops.
        if (inAf && startedInAf
            && (actionId == BlizzardIII.CanonicalId || actionId == HighBlizzardII.CanonicalId
                || (actionId == BlizzardII.CanonicalId && RoutineGuard.EffectiveLevel(frame) is >= FireIILevel and < BlizzardIIILevel)))
        {
            SetElementTransition(nowMs, BlackMageElementTransition.ToUmbralIce, actionId, key);
        }
        else if ((actionId == FireIII.CanonicalId || actionId == HighFireII.CanonicalId) && inUi && startedInUi)
        {
            SetElementTransition(nowMs, BlackMageElementTransition.ToAstralFire, actionId, key);
        }
        else if (actionId == Paradox.CanonicalId
            && inAf
            && startedInAf
            && frame.JobGauge?.BlackMage is { AstralFireStacks: < ElementStackCap }
            && !HasOwnedStatus(frame, FirestarterStatus))
        {
            _firestarterPendingUntilMs = nowMs + BlackMageTrackerSnapshot.FirestarterPendingGraceMs;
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

    private static bool IsPermanentOwnedStatus(uint statusId) =>
        statusId is CircleOfPowerStatus or ThunderheadStatus or FirestarterStatus;

    private static bool HasOwnedStatus(ICombatFrame frame, uint statusId)
    {
        var permanent = IsPermanentOwnedStatus(statusId);
        var remaining = FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, statusId);
        if (permanent ? remaining is >= 0 : remaining is > 0)
            return true;

        var playerId = frame.Player.ObjectId;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId == playerId
                && status.SourceObjectId == playerId
                && status.StatusId == statusId
                && (permanent ? status.RemainingMs is null or >= 0 : status.RemainingMs is > 0))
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
            var matched = key != default && entry.ActionKey == key
                || (actionId != 0 && entry.ActualId == actionId && (key == default || OpenerAndManualRecoveryPolicy.IsManual(in entry)));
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

    internal static ActionCatalogKey KeyForActionId(uint actionId)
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
        if (actionId == Paradox.CanonicalId) return Paradox.Key;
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
        if (key == Paradox.Key) return Paradox.CanonicalId;
        return 0;
    }
}
