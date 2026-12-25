using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay.Evaluation;

/// <summary>
/// 四轴自动化评测流式累积器：
/// 在线回放与离线合成测试共用同一套统计内核，确保机制零失误、输出保持、极速转火与移动精简/位移收益口径完全一致。
/// </summary>
public sealed class FourAxisMetricsTracker
{
    /// <summary>标准战斗徒步跑速（yalms/s）。</summary>
    public const double NormalRunSpeedYalmsPerSec = 6.0;

    /// <summary>冲刺跑速（yalms/s，+30%）。</summary>
    public const double SprintSpeedYalmsPerSec = 7.8;

    /// <summary>标准 GCD 周期（秒）。</summary>
    public const double DefaultStandardGcdSec = 2.5;

    /// <summary>判定短窗折返抖动的最大相邻移动间隔（毫秒）。</summary>
    public const long OscillationWindowMs = 1_000L;

    /// <summary>判定方向急转折返的余弦阈值（cos(120°) = -0.5）。</summary>
    public const float OscillationReversalCosThreshold = -0.5f;

    /// <summary>计入移动步长的最小平面位移（yalms，用于过滤浮点噪声）。</summary>
    public const float MinWalkStepYalms = 0.02f;

    /// <summary>默认凝视背对判定半锥角（45°）。</summary>
    public const float DefaultGazeHalfConeRad = MathF.PI * 0.25f;

    private readonly double _standardGcdSec;

    // 轴 1：机制零失误
    private int _unplannedHits;
    private int _fatalViolations;
    private int _mandatoryGoalsTotal;
    private int _mandatoryGoalsSucceeded;
    private int _stayStillViolations;
    private int _lookAwayViolations;
    private readonly HashSet<long> _recordedStayStillWindows = [];
    private readonly HashSet<long> _recordedLookAwayWindows = [];
    private bool _inStayStillViolationStreak;
    private bool _inLookAwayViolationStreak;

    // 轴 2：输出保持
    private long _bossTargetableMs;
    private long _activeGcdMs;
    private int _totalGcdCount;
    private int _totalCastInterrupts;
    private int _involuntaryCastInterrupts;
    private int _unforcedCastInterrupts;
    private long _outOfMeleeRangeMs;
    private int _positionalAttempts;
    private int _positionalNaturalHits;
    private int _positionalTrueNorthCoveredHits;

    // 轴 3：极速转火
    private readonly Dictionary<ulong, OpenPriorityTargetWindow> _openPriorityTargets = [];
    private readonly List<PriorityTargetSwitchRecord> _closedPriorityTargets = [];
    private ulong _lastObservedTargetId;

    // 轴 4：移动精简与位移收益
    private bool _hasLastPosition;
    private Vector2 _lastPositionXZ;
    private bool _hasLastWalkDir;
    private Vector2 _lastWalkDir;
    private long _lastWalkAtMs;
    private double _walkMoveDistanceYalms;
    private double _displacementDistanceYalms;
    private double _effectiveDisplacementSavedYalms;
    private double _oscillationDistanceYalms;
    private int _reversalCount;
    private int _sprintTriggerCount;
    private double _sprintMovingDistanceYalms;
    private int _mobilityActionTriggerCount;
    private int _tier0MobilityCount;
    private int _tier1MobilityCount;
    private int _tier2MobilityCount;
    private int _wastedMobilityActionCount;

    private long _firstFrameMs = long.MaxValue;
    private long _lastFrameMs;
    private long _totalFrames;

    /// <summary>构造四轴指标流式累积器。</summary>
    public FourAxisMetricsTracker(double standardGcdSec = DefaultStandardGcdSec)
    {
        _standardGcdSec = double.IsFinite(standardGcdSec) && standardGcdSec > 0.1
            ? standardGcdSec
            : DefaultStandardGcdSec;
    }

    /// <summary>记录单帧采样并更新四轴连续统计量。</summary>
    public void RecordFrame(in FourAxisFrameSample sample)
    {
        _totalFrames++;
        if (sample.AtMs < _firstFrameMs)
            _firstFrameMs = sample.AtMs;
        if (sample.AtMs > _lastFrameMs)
            _lastFrameMs = sample.AtMs;

        var stepMs = Math.Max(0L, sample.StepMs);
        var curPos = new Vector2(FiniteOrZero(sample.PlayerX), FiniteOrZero(sample.PlayerZ));
        var movedThisFrame = false;

        if (_hasLastPosition)
        {
            var delta = curPos - _lastPositionXZ;
            var dist = delta.Length();
            if (float.IsFinite(dist) && dist >= MinWalkStepYalms)
            {
                movedThisFrame = true;
                _walkMoveDistanceYalms += dist;
                if (sample.SprintActive)
                    _sprintMovingDistanceYalms += dist;

                var dir = delta / dist;
                if (_hasLastWalkDir
                    && sample.AtMs >= _lastWalkAtMs
                    && (sample.AtMs - _lastWalkAtMs) <= OscillationWindowMs
                    && Vector2.Dot(dir, _lastWalkDir) < OscillationReversalCosThreshold)
                {
                    _reversalCount++;
                    _oscillationDistanceYalms += dist;
                }

                _hasLastWalkDir = true;
                _lastWalkDir = dir;
                _lastWalkAtMs = sample.AtMs;
            }
        }

        _hasLastPosition = true;
        _lastPositionXZ = curPos;

        // 轴 1：帧级静止与背对违规检测。
        if (sample.RequireStayStill)
        {
            var violated = movedThisFrame || sample.ActedWhileStayStill;
            if (violated)
            {
                if (sample.StayStillWindowId != 0L)
                {
                    if (_recordedStayStillWindows.Add(sample.StayStillWindowId))
                        _stayStillViolations++;
                }
                else if (!_inStayStillViolationStreak)
                {
                    _stayStillViolations++;
                    _inStayStillViolationStreak = true;
                }
            }
            else if (sample.StayStillWindowId == 0L)
            {
                _inStayStillViolationStreak = false;
            }
        }
        else
        {
            _inStayStillViolationStreak = false;
        }

        if (sample.RequireLookAway)
        {
            var lookAwayViolated = sample.ExplicitLookAwayViolated
                || IsFacingGazeOrigin(
                    curPos,
                    FiniteOrZero(sample.PlayerFacingRad),
                    new Vector2(FiniteOrZero(sample.GazeOriginX), FiniteOrZero(sample.GazeOriginZ)),
                    sample.GazeHalfConeRad > 0f ? sample.GazeHalfConeRad : DefaultGazeHalfConeRad);

            if (lookAwayViolated)
            {
                if (sample.LookAwayWindowId != 0L)
                {
                    if (_recordedLookAwayWindows.Add(sample.LookAwayWindowId))
                        _lookAwayViolations++;
                }
                else if (!_inLookAwayViolationStreak)
                {
                    _lookAwayViolations++;
                    _inLookAwayViolationStreak = true;
                }
            }
            else if (sample.LookAwayWindowId == 0L)
            {
                _inLookAwayViolationStreak = false;
            }
        }
        else
        {
            _inLookAwayViolationStreak = false;
        }

        // 轴 2：可攻击窗 GCD 与近战超距累计。
        if (sample.BossTargetable)
        {
            _bossTargetableMs += stepMs;
            if (sample.GcdActiveThisFrame)
                _activeGcdMs += stepMs;
            if (sample.IsMeleeRole && sample.OutOfMeleeRange)
                _outOfMeleeRangeMs += stepMs;
        }

        // 轴 3：观测目标变化自动结算优先目标切换延迟。
        if (sample.CurrentTargetObjectId is { } targetId && targetId != 0UL)
        {
            if (targetId != _lastObservedTargetId)
            {
                _lastObservedTargetId = targetId;
                RecordPlayerTargetChanged(targetId, sample.AtMs);
            }
            else if (_openPriorityTargets.TryGetValue(targetId, out var alreadyTargeted) && !alreadyTargeted.FirstSwitchAtMs.HasValue)
            {
                alreadyTargeted.FirstSwitchAtMs = sample.AtMs;
            }
        }
    }

    /// <summary>记录一次可规避非预期受击。</summary>
    public void RecordUnplannedHit(bool isFatal = false)
    {
        _unplannedHits++;
        if (isFatal)
            _fatalViolations++;
    }

    /// <summary>记录一次强制目标（踩塔/分摊/必站位）结算结果。</summary>
    public void RecordMandatoryGoalOutcome(bool succeeded)
    {
        _mandatoryGoalsTotal++;
        if (succeeded)
            _mandatoryGoalsSucceeded++;
    }

    /// <summary>显式记录一次静止/热病违规（支持按 WindowId 去重）。</summary>
    public void RecordStayStillViolation(long windowId = 0L)
    {
        if (windowId != 0L)
        {
            if (_recordedStayStillWindows.Add(windowId))
                _stayStillViolations++;
        }
        else
        {
            _stayStillViolations++;
        }
    }

    /// <summary>显式记录一次背对/凝视违规（支持按 WindowId 去重）。</summary>
    public void RecordLookAwayViolation(long windowId = 0L)
    {
        if (windowId != 0L)
        {
            if (_recordedLookAwayWindows.Add(windowId))
                _lookAwayViolations++;
        }
        else
        {
            _lookAwayViolations++;
        }
    }

    /// <summary>记录一次机制离散事件。</summary>
    public void RecordMechanicEvent(in FourAxisMechanicEvent ev)
    {
        switch (ev.Kind)
        {
            case FourAxisMechanicEventKind.UnplannedHit:
                RecordUnplannedHit(isFatal: false);
                break;
            case FourAxisMechanicEventKind.FatalHit:
                RecordUnplannedHit(isFatal: true);
                break;
            case FourAxisMechanicEventKind.MandatoryGoalSucceeded:
                RecordMandatoryGoalOutcome(succeeded: true);
                break;
            case FourAxisMechanicEventKind.MandatoryGoalFailed:
                RecordMandatoryGoalOutcome(succeeded: false);
                break;
            case FourAxisMechanicEventKind.StayStillViolation:
                RecordStayStillViolation(ev.WindowId);
                break;
            case FourAxisMechanicEventKind.LookAwayViolation:
                RecordLookAwayViolation(ev.WindowId);
                break;
        }
    }

    /// <summary>记录一次读条中断事件。</summary>
    public void RecordCastInterrupt(bool isInvoluntary = true, bool isUnforced = true)
    {
        _totalCastInterrupts++;
        if (isInvoluntary)
            _involuntaryCastInterrupts++;
        if (isUnforced)
            _unforcedCastInterrupts++;
    }

    /// <summary>记录一次完成的 GCD 施放。</summary>
    public void RecordCompletedGcd() => _totalGcdCount++;

    /// <summary>记录一次近战身位判定结果（区分自然站位命中与真北覆盖救回）。</summary>
    public void RecordPositionalOutcome(bool hitNaturally, bool coveredByTrueNorth)
    {
        _positionalAttempts++;
        if (hitNaturally)
            _positionalNaturalHits++;
        else if (coveredByTrueNorth)
            _positionalTrueNorthCoveredHits++;
    }

    /// <summary>记录一个优先目标进入可攻击态。</summary>
    public void RecordPriorityTargetBecameAttackable(ulong targetObjectId, long atMs, string? label = null)
    {
        if (targetObjectId == 0UL)
            return;

        if (_openPriorityTargets.ContainsKey(targetObjectId))
            return;

        var win = new OpenPriorityTargetWindow(
            targetObjectId,
            string.IsNullOrWhiteSpace(label) ? $"Target#{targetObjectId}" : label!,
            atMs);
        if (_lastObservedTargetId == targetObjectId)
            win.FirstSwitchAtMs = atMs;
        _openPriorityTargets[targetObjectId] = win;
    }

    /// <summary>记录玩家切换选中目标。</summary>
    public void RecordPlayerTargetChanged(ulong targetObjectId, long atMs)
    {
        _lastObservedTargetId = targetObjectId;
        if (targetObjectId == 0UL)
            return;

        if (_openPriorityTargets.TryGetValue(targetObjectId, out var win) && !win.FirstSwitchAtMs.HasValue)
            win.FirstSwitchAtMs = Math.Max(win.BecameAttackableAtMs, atMs);
    }

    /// <summary>记录玩家对指定目标产生了有效攻击命中。</summary>
    public void RecordPlayerActionHitOnTarget(ulong targetObjectId, long atMs)
    {
        if (targetObjectId == 0UL)
            return;

        if (_openPriorityTargets.TryGetValue(targetObjectId, out var win))
        {
            var clampedAt = Math.Max(win.BecameAttackableAtMs, atMs);
            if (!win.FirstSwitchAtMs.HasValue)
                win.FirstSwitchAtMs = clampedAt;
            if (!win.FirstHitAtMs.HasValue)
                win.FirstHitAtMs = clampedAt;
        }
    }

    /// <summary>记录优先目标死亡、消失或退出可攻击态。</summary>
    public void RecordPriorityTargetEnded(ulong targetObjectId, long atMs)
    {
        if (targetObjectId == 0UL)
            return;

        if (_openPriorityTargets.Remove(targetObjectId, out var win))
            _closedPriorityTargets.Add(win.ToRecord(atMs));
    }

    /// <summary>记录一次优先目标状态流转事件。</summary>
    public void RecordPriorityTargetEvent(in FourAxisPriorityTargetEvent ev)
    {
        switch (ev.Kind)
        {
            case FourAxisPriorityTargetEventKind.BecameAttackable:
                RecordPriorityTargetBecameAttackable(ev.TargetObjectId, ev.AtMs, ev.Label);
                break;
            case FourAxisPriorityTargetEventKind.SwitchedTo:
                RecordPlayerTargetChanged(ev.TargetObjectId, ev.AtMs);
                break;
            case FourAxisPriorityTargetEventKind.FirstEffectiveHit:
                RecordPlayerActionHitOnTarget(ev.TargetObjectId, ev.AtMs);
                break;
            case FourAxisPriorityTargetEventKind.Ended:
                RecordPriorityTargetEnded(ev.TargetObjectId, ev.AtMs);
                break;
        }
    }

    /// <summary>记录一次冲刺激活。</summary>
    public void RecordSprintTriggered() => _sprintTriggerCount++;

    /// <summary>
    /// 记录一次职业位移技能触发与瞬时位移距离；若提供落点坐标则同步刷新位置基线，避免下帧重复计为徒步或误判折返。
    /// </summary>
    public void RecordMobilityAction(
        MobilityTier tier,
        float distanceYalms,
        bool wasWasted = false,
        float? newPlayerX = null,
        float? newPlayerZ = null)
    {
        var safeDist = float.IsFinite(distanceYalms) && distanceYalms > 0f ? distanceYalms : 0f;
        _mobilityActionTriggerCount++;
        switch (tier)
        {
            case MobilityTier.Tier0PureUtility:
                _tier0MobilityCount++;
                break;
            case MobilityTier.Tier1Conditional:
                _tier1MobilityCount++;
                break;
            case MobilityTier.Tier2Damaging:
                _tier2MobilityCount++;
                break;
        }

        _displacementDistanceYalms += safeDist;
        if (wasWasted)
            _wastedMobilityActionCount++;
        else
            _effectiveDisplacementSavedYalms += safeDist;

        if (newPlayerX.HasValue && newPlayerZ.HasValue)
            NotifyTeleportPosition(newPlayerX.Value, newPlayerZ.Value);
    }

    /// <summary>同步位移技能或强制传送后的最新坐标基线，防止下一帧将其重复计入徒步距离或折返抖动。</summary>
    public void NotifyTeleportPosition(float x, float z)
    {
        _lastPositionXZ = new Vector2(FiniteOrZero(x), FiniteOrZero(z));
        _hasLastPosition = true;
        _hasLastWalkDir = false;
    }

    /// <summary>汇总并输出不可变的四轴自动化评测报告。</summary>
    public FourAxisEvaluationReport FinalizeReport(
        string fightKey,
        string encounterKey,
        string perspectiveJob,
        string strategyPresetId,
        long? durationMsOverride = null,
        long? bossTargetableMsOverride = null,
        long? activeGcdMsOverride = null,
        int? totalGcdCountOverride = null,
        int? totalCastInterruptsOverride = null,
        int? involuntaryCastInterruptsOverride = null,
        int? unforcedCastInterruptsOverride = null,
        long? outOfMeleeRangeMsOverride = null,
        int? positionalAttemptsOverride = null,
        int? positionalNaturalHitsOverride = null,
        int? positionalTrueNorthSavesOverride = null)
    {
        var durationMs = durationMsOverride.HasValue
            ? Math.Max(0L, durationMsOverride.Value)
            : (_totalFrames > 0 && _lastFrameMs >= _firstFrameMs ? _lastFrameMs - _firstFrameMs : 0L);

        // 收尾仍处于开启状态的优先目标窗口。
        var allSwitchRecords = new List<PriorityTargetSwitchRecord>(_closedPriorityTargets.Count + _openPriorityTargets.Count);
        allSwitchRecords.AddRange(_closedPriorityTargets);
        foreach (var open in _openPriorityTargets.Values)
            allSwitchRecords.Add(open.ToRecord(durationMs > 0 ? durationMs : _lastFrameMs));
        allSwitchRecords.Sort(static (a, b) => a.BecameAttackableAtMs.CompareTo(b.BecameAttackableAtMs));

        // 轴 1：机制零失误。
        var mandatoryRate = _mandatoryGoalsTotal > 0
            ? Math.Clamp((double)_mandatoryGoalsSucceeded / _mandatoryGoalsTotal, 0.0, 1.0)
            : 1.0;
        var mechanism = new MechanismReliabilityAxis
        {
            UnplannedHits = _unplannedHits,
            FatalViolations = _fatalViolations,
            MandatoryGoalsTotal = _mandatoryGoalsTotal,
            MandatoryGoalsSucceeded = _mandatoryGoalsSucceeded,
            MandatoryGoalSuccessRate = Math.Round(mandatoryRate, 6),
            StayStillViolations = _stayStillViolations,
            LookAwayViolations = _lookAwayViolations,
        };

        // 轴 2：输出保持。
        var targetableMs = Math.Max(0L, bossTargetableMsOverride ?? _bossTargetableMs);
        var activeGcdMs = Math.Clamp(activeGcdMsOverride ?? _activeGcdMs, 0L, targetableMs > 0L ? targetableMs : long.MaxValue);
        var gcdUptime = targetableMs > 0L
            ? Math.Clamp((double)activeGcdMs / targetableMs, 0.0, 1.0)
            : 1.0;
        var totalGcds = Math.Max(0, totalGcdCountOverride ?? _totalGcdCount);
        var totalInterrupts = Math.Max(0, totalCastInterruptsOverride ?? _totalCastInterrupts);
        var involuntaryInterrupts = Math.Max(0, involuntaryCastInterruptsOverride ?? _involuntaryCastInterrupts);
        var unforcedInterrupts = Math.Max(0, unforcedCastInterruptsOverride ?? _unforcedCastInterrupts);
        var oorMs = Math.Max(0L, outOfMeleeRangeMsOverride ?? _outOfMeleeRangeMs);
        var oorRatio = targetableMs > 0L
            ? Math.Clamp((double)oorMs / targetableMs, 0.0, 1.0)
            : 0.0;

        var posAttempts = Math.Max(0, positionalAttemptsOverride ?? _positionalAttempts);
        var posNatural = Math.Max(0, positionalNaturalHitsOverride ?? _positionalNaturalHits);
        var posTn = Math.Max(0, positionalTrueNorthSavesOverride ?? _positionalTrueNorthCoveredHits);
        if (posAttempts > 0 && posNatural + posTn > posAttempts)
        {
            posNatural = Math.Min(posNatural, posAttempts);
            posTn = Math.Min(posTn, posAttempts - posNatural);
        }

        var posTotalHits = posNatural + posTn;
        var posHitRate = posAttempts > 0 ? Math.Clamp((double)posTotalHits / posAttempts, 0.0, 1.0) : 1.0;
        var posNaturalRate = posAttempts > 0 ? Math.Clamp((double)posNatural / posAttempts, 0.0, 1.0) : 1.0;
        var nonNaturalAttempts = Math.Max(0, posAttempts - posNatural);
        var tnCoverageRate = nonNaturalAttempts > 0 ? Math.Clamp((double)posTn / nonNaturalAttempts, 0.0, 1.0) : 1.0;

        var output = new OutputRetentionAxis
        {
            BossTargetableMs = targetableMs,
            ActiveGcdMs = activeGcdMs,
            GcdUptimeRatio = Math.Round(gcdUptime, 6),
            TotalGcdCount = totalGcds,
            TotalCastInterrupts = totalInterrupts,
            InvoluntaryCastInterrupts = involuntaryInterrupts,
            UnforcedCastInterrupts = unforcedInterrupts,
            OutOfMeleeRangeMs = oorMs,
            OutOfMeleeRangeRatio = Math.Round(oorRatio, 6),
            PositionalAttempts = posAttempts,
            PositionalNaturalHits = posNatural,
            PositionalTrueNorthCoveredHits = posTn,
            PositionalHitRate = Math.Round(posHitRate, 6),
            PositionalNaturalHitRate = Math.Round(posNaturalRate, 6),
            TrueNorthCoverageRate = Math.Round(tnCoverageRate, 6),
        };

        // 轴 3：极速转火（P50/P95/Max ms）。
        var switchLatencies = new List<long>(allSwitchRecords.Count);
        var hitLatencies = new List<long>(allSwitchRecords.Count);
        var effectiveLatencies = new List<long>(allSwitchRecords.Count);
        var missedWindows = 0;

        for (var i = 0; i < allSwitchRecords.Count; i++)
        {
            var rec = allSwitchRecords[i];
            if (rec.SwitchLatencyMs.HasValue)
                switchLatencies.Add(rec.SwitchLatencyMs.Value);
            if (rec.FirstHitLatencyMs.HasValue)
                hitLatencies.Add(rec.FirstHitLatencyMs.Value);
            if (rec.FirstHitLatencyMs.HasValue)
                effectiveLatencies.Add(rec.FirstHitLatencyMs.Value);
            else if (rec.SwitchLatencyMs.HasValue)
                effectiveLatencies.Add(rec.SwitchLatencyMs.Value);
            if (rec.Missed)
                missedWindows++;
        }

        ComputeLatencyStats(switchLatencies, out var swP50, out var swP95, out var swMax, out var swMean);
        ComputeLatencyStats(hitLatencies, out var hitP50, out var hitP95, out var hitMax, out var hitMean);
        ComputeLatencyStats(effectiveLatencies, out var effP50, out var effP95, out var effMax, out _);

        var targetSwitch = new TargetSwitchAxis
        {
            PriorityTargetWindows = allSwitchRecords.Count,
            SwitchedWindows = switchLatencies.Count,
            HitWindows = hitLatencies.Count,
            MissedWindows = missedWindows,
            SwitchLatencyP50Ms = Math.Round(swP50, 2),
            SwitchLatencyP95Ms = Math.Round(swP95, 2),
            SwitchLatencyMaxMs = swMax,
            SwitchLatencyMeanMs = Math.Round(swMean, 2),
            FirstHitLatencyP50Ms = Math.Round(hitP50, 2),
            FirstHitLatencyP95Ms = Math.Round(hitP95, 2),
            FirstHitLatencyMaxMs = hitMax,
            FirstHitLatencyMeanMs = Math.Round(hitMean, 2),
            EffectiveResponseP50Ms = Math.Round(effP50, 2),
            EffectiveResponseP95Ms = Math.Round(effP95, 2),
            EffectiveResponseMaxMs = effMax,
        };

        // 轴 4：移动精简与位移收益。
        var totalMove = _walkMoveDistanceYalms + _displacementDistanceYalms;
        var oscillationRatio = _walkMoveDistanceYalms > 1e-6
            ? Math.Clamp(_oscillationDistanceYalms / _walkMoveDistanceYalms, 0.0, 1.0)
            : 0.0;

        // 冲刺提速收益：跑 d_sprint 距离时耗时 d/7.8 相对常态 d/6.0 节省时间 d*(1/6 - 1/7.8)，折算常态跑动等效距离 = 节省时间 * 6.0。
        var sprintTimeSavedSec = _sprintMovingDistanceYalms * ((1.0 / NormalRunSpeedYalmsPerSec) - (1.0 / SprintSpeedYalmsPerSec));
        var sprintEquivalentDistanceSaved = sprintTimeSavedSec * NormalRunSpeedYalmsPerSec;
        var mobilityTimeSavedSec = _effectiveDisplacementSavedYalms / NormalRunSpeedYalmsPerSec;
        var totalDistanceSaved = _effectiveDisplacementSavedYalms + sprintEquivalentDistanceSaved;
        var totalTimeSavedSec = mobilityTimeSavedSec + sprintTimeSavedSec;
        var estimatedGcdsSaved = totalTimeSavedSec / _standardGcdSec;

        var movement = new MovementEfficiencyAxis
        {
            TotalMoveDistanceYalms = Math.Round(totalMove, 4),
            WalkMoveDistanceYalms = Math.Round(_walkMoveDistanceYalms, 4),
            DisplacementDistanceYalms = Math.Round(_displacementDistanceYalms, 4),
            OscillationDistanceYalms = Math.Round(_oscillationDistanceYalms, 4),
            ReversalCount = _reversalCount,
            OscillationRatio = Math.Round(oscillationRatio, 6),
            SprintTriggerCount = _sprintTriggerCount,
            SprintMovingDistanceYalms = Math.Round(_sprintMovingDistanceYalms, 4),
            MobilityActionTriggerCount = _mobilityActionTriggerCount,
            Tier0MobilityCount = _tier0MobilityCount,
            Tier1MobilityCount = _tier1MobilityCount,
            Tier2MobilityCount = _tier2MobilityCount,
            WastedMobilityActionCount = _wastedMobilityActionCount,
            EstimatedWalkDistanceSavedYalms = Math.Round(totalDistanceSaved, 4),
            EstimatedTimeSavedSec = Math.Round(totalTimeSavedSec, 4),
            EstimatedGcdsSaved = Math.Round(estimatedGcdsSaved, 4),
        };

        return new FourAxisEvaluationReport
        {
            FightKey = fightKey ?? string.Empty,
            EncounterKey = encounterKey ?? string.Empty,
            PerspectiveJob = perspectiveJob ?? string.Empty,
            StrategyPresetId = strategyPresetId ?? string.Empty,
            DurationMs = durationMs,
            TotalFrames = _totalFrames,
            Mechanism = mechanism,
            Output = output,
            TargetSwitch = targetSwitch,
            Movement = movement,
            PriorityTargetDetails = allSwitchRecords,
        };
    }

    /// <summary>按 FFXIV 朝向约定 <c>(sin f, cos f)</c> 判定玩家当前是否面向凝视来源扇区。</summary>
    public static bool IsFacingGazeOrigin(Vector2 playerXZ, float playerFacingRad, Vector2 gazeOriginXZ, float halfConeRad)
    {
        var toGaze = gazeOriginXZ - playerXZ;
        var distSq = toGaze.LengthSquared();
        if (!float.IsFinite(distSq) || distSq < 0.0001f)
            return false;

        var forward = new Vector2(MathF.Sin(playerFacingRad), MathF.Cos(playerFacingRad));
        var dirToGaze = toGaze / MathF.Sqrt(distSq);
        var cosThreshold = MathF.Cos(Math.Clamp(halfConeRad, 0.01f, MathF.PI));
        return Vector2.Dot(forward, dirToGaze) > cosThreshold;
    }

    /// <summary>计算升序样本的分位数（R-7 线性插值 P50/P95）、最大值与均值。</summary>
    public static void ComputeLatencyStats(
        List<long> samples,
        out double p50,
        out double p95,
        out long max,
        out double mean)
    {
        if (samples.Count == 0)
        {
            p50 = 0.0;
            p95 = 0.0;
            max = 0L;
            mean = 0.0;
            return;
        }

        samples.Sort();
        long sum = 0L;
        for (var i = 0; i < samples.Count; i++)
            sum += samples[i];

        p50 = PercentileSorted(samples, 0.50);
        p95 = PercentileSorted(samples, 0.95);
        max = samples[^1];
        mean = (double)sum / samples.Count;
    }

    private static double PercentileSorted(List<long> sorted, double p)
    {
        if (sorted.Count == 0)
            return 0.0;
        if (sorted.Count == 1)
            return sorted[0];

        var clamped = Math.Clamp(p, 0.0, 1.0);
        var pos = clamped * (sorted.Count - 1);
        var lo = (int)Math.Floor(pos);
        var hi = (int)Math.Ceiling(pos);
        if (lo == hi)
            return sorted[lo];

        var frac = pos - lo;
        return sorted[lo] + (sorted[hi] - sorted[lo]) * frac;
    }

    private static float FiniteOrZero(float v) => float.IsFinite(v) ? v : 0f;

    private sealed class OpenPriorityTargetWindow(ulong targetObjectId, string label, long becameAttackableAtMs)
    {
        public ulong TargetObjectId { get; } = targetObjectId;
        public string Label { get; } = label;
        public long BecameAttackableAtMs { get; } = becameAttackableAtMs;
        public long? FirstSwitchAtMs { get; set; }
        public long? FirstHitAtMs { get; set; }

        public PriorityTargetSwitchRecord ToRecord(long endedAtMs) => new()
        {
            TargetObjectId = TargetObjectId,
            Label = Label,
            BecameAttackableAtMs = BecameAttackableAtMs,
            FirstSwitchAtMs = FirstSwitchAtMs,
            FirstHitAtMs = FirstHitAtMs,
            EndedAtMs = endedAtMs,
            SwitchLatencyMs = FirstSwitchAtMs.HasValue ? Math.Max(0L, FirstSwitchAtMs.Value - BecameAttackableAtMs) : null,
            FirstHitLatencyMs = FirstHitAtMs.HasValue ? Math.Max(0L, FirstHitAtMs.Value - BecameAttackableAtMs) : null,
            Missed = !FirstHitAtMs.HasValue,
        };
    }
}
