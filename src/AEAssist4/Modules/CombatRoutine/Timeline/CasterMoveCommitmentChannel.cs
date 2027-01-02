using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 读条职业 ACR 向宿主发布移动承诺的零分配单线程叶节点通道（无构造依赖，避免宿主 DI 循环依赖）。
/// </summary>
[Service(typeof(ICasterMoveCommitmentChannel))]
public sealed class CasterMoveCommitmentChannel : ICasterMoveCommitmentChannel
{
    /// <summary>承诺过期时长（毫秒）；超过该窗口视为陈旧样本并自动清空。</summary>
    public const long DefaultStalenessTimeoutMs = 500L;

    /// <summary>无代次生产者触发边界翻转时的默认滞回驻留窗口（毫秒）。</summary>
    public const long DefaultHysteresisDwellMs = 220L;

    private const CasterMoveCommitmentFlags DecisionMask =
        CasterMoveCommitmentFlags.NeedStopBeforeNextCast
        | CasterMoveCommitmentFlags.RequestSlidecastAdvance;

    private CasterMoveCommitment _latest;
    private long _sampledAtMs = long.MinValue;
    private bool _hasCommitment;
    private int _lastPlanEpoch;
    private bool _lastWasProducerEpoch;
    private CasterMoveCommitmentFlags _lastDecisionFlags;
    private bool _lastHasPlannedCast;
    private int _lastCommittedCastMs;
    private byte _lastAvailableInstants;
    private long _hysteresisUntilMs = long.MinValue;

    /// <inheritdoc />
    public void Publish(in CasterMoveCommitment commitment, long sampledAtMs)
    {
        if (!commitment.IsValid)
        {
            Clear();
            return;
        }

        if (_hasCommitment && (sampledAtMs < _sampledAtMs || sampledAtMs - _sampledAtMs > DefaultStalenessTimeoutMs))
            Clear();

        var incomingDecisionFlags = commitment.Flags & DecisionMask;
        var incomingHasPlannedCast = commitment.PlannedNextCastMs > 0;
        CasterMoveCommitment accepted;

        if (commitment.PlanEpoch > 0)
        {
            if (_hasCommitment && _lastWasProducerEpoch && commitment.PlanEpoch == _lastPlanEpoch)
            {
                // 同代次更新视为稳定延续：保持决策标志与读条有无一致，防止高频边界抖动穿透通道。
                var differs = incomingDecisionFlags != _lastDecisionFlags
                    || incomingHasPlannedCast != _lastHasPlannedCast;
                if (differs)
                {
                    accepted = commitment with
                    {
                        PlannedNextCastMs = incomingHasPlannedCast == _lastHasPlannedCast
                            ? commitment.PlannedNextCastMs
                            : _lastCommittedCastMs,
                        Flags = (commitment.Flags & ~DecisionMask)
                            | _lastDecisionFlags
                            | CasterMoveCommitmentFlags.HysteresisHeld,
                    };
                }
                else
                {
                    accepted = commitment;
                    _lastCommittedCastMs = commitment.PlannedNextCastMs;
                }
            }
            else
            {
                accepted = commitment;
                _lastPlanEpoch = commitment.PlanEpoch;
                _lastWasProducerEpoch = true;
                _lastDecisionFlags = incomingDecisionFlags;
                _lastHasPlannedCast = incomingHasPlannedCast;
                _lastCommittedCastMs = commitment.PlannedNextCastMs;
                _hysteresisUntilMs = sampledAtMs + DefaultHysteresisDwellMs;
            }
        }
        else if (!_hasCommitment || _lastWasProducerEpoch)
        {
            var nextEpoch = _lastWasProducerEpoch ? 1 : NextEpoch(_lastPlanEpoch);
            accepted = commitment with
            {
                PlanEpoch = nextEpoch,
                Flags = commitment.Flags & ~CasterMoveCommitmentFlags.HysteresisHeld,
            };
            _lastPlanEpoch = nextEpoch;
            _lastWasProducerEpoch = false;
            _lastDecisionFlags = incomingDecisionFlags;
            _lastHasPlannedCast = incomingHasPlannedCast;
            _lastCommittedCastMs = commitment.PlannedNextCastMs;
            _hysteresisUntilMs = sampledAtMs + DefaultHysteresisDwellMs;
        }
        else
        {
            var instantsDropped = commitment.AvailableInstantGcds < _lastAvailableInstants;
            var differs = incomingDecisionFlags != _lastDecisionFlags
                || incomingHasPlannedCast != _lastHasPlannedCast;
            if (!differs)
            {
                accepted = commitment with
                {
                    PlanEpoch = _lastPlanEpoch,
                    Flags = commitment.Flags & ~CasterMoveCommitmentFlags.HysteresisHeld,
                };
                _lastCommittedCastMs = commitment.PlannedNextCastMs;
                if (instantsDropped)
                    _hysteresisUntilMs = long.MinValue;
            }
            else if (!instantsDropped && _hysteresisUntilMs != long.MinValue && sampledAtMs < _hysteresisUntilMs)
            {
                accepted = commitment with
                {
                    PlannedNextCastMs = incomingHasPlannedCast == _lastHasPlannedCast
                        ? commitment.PlannedNextCastMs
                        : _lastCommittedCastMs,
                    Flags = (commitment.Flags & ~DecisionMask)
                        | _lastDecisionFlags
                        | CasterMoveCommitmentFlags.HysteresisHeld,
                    PlanEpoch = _lastPlanEpoch,
                };
            }
            else
            {
                var nextEpoch = NextEpoch(_lastPlanEpoch);
                accepted = commitment with
                {
                    PlanEpoch = nextEpoch,
                    Flags = commitment.Flags & ~CasterMoveCommitmentFlags.HysteresisHeld,
                };
                _lastPlanEpoch = nextEpoch;
                _lastDecisionFlags = incomingDecisionFlags;
                _lastHasPlannedCast = incomingHasPlannedCast;
                _lastCommittedCastMs = commitment.PlannedNextCastMs;
                _hysteresisUntilMs = sampledAtMs + DefaultHysteresisDwellMs;
            }
        }

        _latest = accepted;
        _sampledAtMs = sampledAtMs;
        _lastAvailableInstants = commitment.AvailableInstantGcds;
        _hasCommitment = true;
    }

    /// <inheritdoc />
    public bool TryGetLatest(long nowMs, out CasterMoveCommitment commitment)
    {
        if (!_hasCommitment || !_latest.IsValid)
        {
            commitment = default;
            return false;
        }

        var ageMs = nowMs - _sampledAtMs;
        if (ageMs < 0L)
        {
            commitment = default;
            return false;
        }

        if (ageMs > DefaultStalenessTimeoutMs)
        {
            Clear();
            commitment = default;
            return false;
        }

        commitment = _latest;
        return true;
    }

    /// <inheritdoc />
    public void Clear()
    {
        _latest = default;
        _sampledAtMs = long.MinValue;
        _hasCommitment = false;
        ResetHysteresisState();
    }

    private void ResetHysteresisState()
    {
        _lastPlanEpoch = 0;
        _lastWasProducerEpoch = false;
        _lastDecisionFlags = CasterMoveCommitmentFlags.None;
        _lastHasPlannedCast = false;
        _lastCommittedCastMs = 0;
        _lastAvailableInstants = 0;
        _hysteresisUntilMs = long.MinValue;
    }

    private static int NextEpoch(int current) => current == int.MaxValue ? 1 : current + 1;
}
