using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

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

internal sealed partial class BlackMageTracker
{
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
}
