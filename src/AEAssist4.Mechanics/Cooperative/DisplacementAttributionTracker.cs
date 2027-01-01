using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>位移预期生命周期阶段。</summary>
public enum DisplacementAttributionPhase : byte
{
    /// <summary>没有正在跟踪的位移预期。</summary>
    None = 0,
    /// <summary>请求已受理并记账，等待实际坐标/落点证据。</summary>
    Pending = 1,
    /// <summary>已由匹配的实测落点确认，可以按实测位置重锚。</summary>
    Confirmed = 2,
    /// <summary>预期已清除；迟到事件不再恢复。</summary>
    Cleared = 3
}

/// <summary>位移归属观测结果（每次观测/事件后返回，供调用方记录与决定是否重锚）。</summary>
public enum DisplacementAttributionOutcome : byte
{
    /// <summary>没有相关预期，按普通实测处理。</summary>
    None = 0,
    /// <summary>仍在预期在途；坐标尚未变化。</summary>
    Waiting = 1,
    /// <summary>已收到动作回执但坐标尚未变化，继续等待实测。</summary>
    ReceiptBeforeLanding = 2,
    /// <summary>实测落点匹配且安全，已确认并允许按实测位置重锚。</summary>
    ConfirmedLanded = 3,
    /// <summary>实测位置/落点与预期不符，预期已清除。</summary>
    LandingMismatch = 4,
    /// <summary>实测落点不安全（越界/坑内/危险），预期已清除。</summary>
    UnsafeLanding = 5,
    /// <summary>滑行路径观测到不可行走点（跨坑/穿墙），预期已清除。</summary>
    CrossedUnsafeGround = 6,
    /// <summary>动作被拒绝，预期已清除。</summary>
    Rejected = 7,
    /// <summary>动作尝试超时，预期已清除。</summary>
    TimedOut = 8,
    /// <summary>动作被取消，预期已清除。</summary>
    Cancelled = 9,
    /// <summary>预期到期，仅清理空间预期，不改写账本终态。</summary>
    Expired = 10,
    /// <summary>换代清除预期。</summary>
    GenerationChanged = 11,
    /// <summary>会话更换清除预期。</summary>
    SessionChanged = 12,
    /// <summary>与击退重叠，不得把随后的坐标变化归因为本位移，预期已清除。</summary>
    KnockbackOverlap = 13,
    /// <summary>预期已清除后的迟到事件，忽略且不重锚。</summary>
    LateIgnored = 14,
    /// <summary>坐标变化先于动作回执：只作普通实测纠偏，不归因为本位移，预期已清除。</summary>
    CoordinateBeforeReceipt = 15
}

/// <summary>位移受理后记录的预期：关联 attempt/session/actualId/origin/预期落点区域/到期时刻。</summary>
public readonly struct DisplacementExpectation
{
    /// <summary>触发本次位移的尝试 id。</summary>
    public AttemptId Attempt { get; init; }
    public long SubmittedAtMs { get; init; }
    /// <summary>宿主会话标识（换代会话时变化）。</summary>
    public long Session { get; init; }
    /// <summary>求解代次（换代会清除预期）。</summary>
    public int Generation { get; init; }
    /// <summary>实际动作 id。</summary>
    public uint ActualId { get; init; }
    /// <summary>Zero when the displacement has no object target.</summary>
    public ulong TargetObjectId { get; init; }
    /// <summary>受理时的起点坐标 XZ。</summary>
    public Vector2 OriginXZ { get; init; }
    /// <summary>预期落点/区域中心 XZ。</summary>
    public Vector2 ExpectedLandingXZ { get; init; }
    /// <summary>预期落点区域半径（yalms）。</summary>
    public float ExpectedRadiusYalms { get; init; }
    /// <summary>到期时刻（毫秒）；取 attempt 截止与在途保护期限较早者。</summary>
    public long ExpiryMs { get; init; }
    /// <summary>确认策略是否为 FireAndForget（提交当帧确认不等于实际落地）。</summary>
    public bool IsFireAndForget { get; init; }
    /// <summary>是否为瞬移类（Blink 跳过沿途地面检查，只核验落点）。</summary>
    public bool IsBlink { get; init; }
}

/// <summary>
/// 位移归属跟踪器（单线程、热路径零堆分配）：
/// 只在动作受理且记账后登记预期；只有实际坐标进入匹配落点且落点安全才确认并允许重锚。
/// FireAndForget 当帧确认、回执先于坐标、迟到事件、击退重叠、队友换位、滑行跨坑与落点越界均不会被误判为成功位移。
/// 到期只清空间预期，不改写外部账本终态；本类型不持有也不修改 attempt 账本。
/// </summary>
public sealed class DisplacementAttributionTracker
{
    /// <summary>起点判定容差（yalms）：坐标变化不超过该值视为尚未离开起点。</summary>
    public const float OriginToleranceYalms = 0.08f;
    /// <summary>沿预期方向的路径横向容差（yalms）；超出视为被击退/换位等其它移动。</summary>
    public const float PathLateralToleranceYalms = 0.75f;
    /// <summary>默认预期落点半径（yalms）。</summary>
    public const float DefaultLandingRadiusYalms = 0.6f;

    private DisplacementExpectation _expectation;
    private bool _hasExpectation;
    private bool _receiptObserved;
    private bool _cleared;
    private AttemptId _clearedAttempt;
    private bool _hasClearedAttempt;
    private DisplacementAttributionPhase _phase = DisplacementAttributionPhase.None;
    private DisplacementAttributionOutcome _lastOutcome = DisplacementAttributionOutcome.None;
    private bool _reanchorAllowed;
    private Vector2 _reanchorPositionXZ;

    /// <summary>当前是否跟踪着有效预期（等待坐标或等待落点证据）。</summary>
    public bool HasExpectation => _hasExpectation;
    /// <summary>当前阶段。</summary>
    public DisplacementAttributionPhase Phase => _phase;
    /// <summary>最近一次观测结果。</summary>
    public DisplacementAttributionOutcome LastOutcome => _lastOutcome;
    /// <summary>是否允许按实测位置重锚（仅匹配落点且安全后为 true）。</summary>
    public bool ReanchorAllowed => _reanchorAllowed;
    /// <summary>允许重锚时使用的实测位置 XZ。</summary>
    public Vector2 ReanchorPositionXZ => _reanchorPositionXZ;
    /// <summary>当前/最近一次登记的预期。</summary>
    public DisplacementExpectation ActiveExpectation => _expectation;
    /// <summary>是否已收到动作回执（含 FireAndForget 当帧确认）；回执本身不代表落地。</summary>
    public bool ReceiptObserved => _receiptObserved;
    /// <summary>空间预期是否仍然有效（到期/清除后为 false；账本终态由外部账本独立维护）。</summary>
    public bool HasSpatialExpectation => _hasExpectation;

    /// <summary>清空全部状态（切区/禁用/复位）。</summary>
    public void Reset()
    {
        _expectation = default;
        _hasExpectation = false;
        _receiptObserved = false;
        _cleared = false;
        _hasClearedAttempt = false;
        _clearedAttempt = default;
        _phase = DisplacementAttributionPhase.None;
        _lastOutcome = DisplacementAttributionOutcome.None;
        _reanchorAllowed = false;
        _reanchorPositionXZ = default;
    }

    /// <summary>
    /// 在位移请求受理且 attempt 已记账后登记预期。重复登记覆盖旧预期（旧预期被替换，不保留重锚）。
    /// </summary>
    public void Begin(in DisplacementExpectation expectation)
    {
        if (!float.IsFinite(expectation.OriginXZ.X) || !float.IsFinite(expectation.OriginXZ.Y)
            || !float.IsFinite(expectation.ExpectedLandingXZ.X) || !float.IsFinite(expectation.ExpectedLandingXZ.Y)
            || !float.IsFinite(expectation.ExpectedRadiusYalms) || expectation.ExpectedRadiusYalms < 0f
            || expectation.ActualId == 0u)
        {
            // 几何/动作不可靠时不启用特殊重锚。
            Reset();
            return;
        }

        _expectation = expectation with
        {
            ExpectedRadiusYalms = expectation.ExpectedRadiusYalms > 0f
                ? expectation.ExpectedRadiusYalms
                : DefaultLandingRadiusYalms
        };
        _hasExpectation = true;
        _receiptObserved = false;
        _cleared = false;
        _hasClearedAttempt = false;
        _clearedAttempt = default;
        _phase = DisplacementAttributionPhase.Pending;
        _lastOutcome = DisplacementAttributionOutcome.Waiting;
        _reanchorAllowed = false;
        _reanchorPositionXZ = default;
    }

    /// <summary>
    /// 收到动作受理/确认回执（含 FireAndForget 当帧确认）。只记录回执；坐标未变化时继续等待实测，不重锚。
    /// 已清除后的迟到回执不恢复预期。
    /// </summary>
    public DisplacementAttributionOutcome ObserveReceipt(AttemptId attempt, long nowMs)
    {
        if (!_hasExpectation)
        {
            if (_cleared && _hasClearedAttempt && _clearedAttempt == attempt)
            {
                _lastOutcome = DisplacementAttributionOutcome.LateIgnored;
                return _lastOutcome;
            }
            if (_phase == DisplacementAttributionPhase.Confirmed && _expectation.Attempt == attempt)
                return _lastOutcome;
            return DisplacementAttributionOutcome.None;
        }

        if (_expectation.Attempt != attempt)
        {
            _lastOutcome = DisplacementAttributionOutcome.LateIgnored;
            return _lastOutcome;
        }

        if (nowMs >= _expectation.ExpiryMs)
        {
            Clear(DisplacementAttributionOutcome.Expired, nowMs);
            return _lastOutcome;
        }

        _receiptObserved = true;
        _reanchorAllowed = false;
        _lastOutcome = DisplacementAttributionOutcome.ReceiptBeforeLanding;
        return _lastOutcome;
    }

    /// <summary>
    /// 观测一帧实际坐标：仅在坐标确实变化、进入预期落点区域且落点安全时确认并允许重锚。
    /// 中途滑行观测允许沿预期路径前进（需可通行），但跨坑/越界/偏离路径/落点不符一律清除预期。
    /// </summary>
    /// <param name="actualXZ">实测位置 XZ。</param>
    /// <param name="nowMs">当前单调毫秒。</param>
    /// <param name="pointWalkable">当前观测点是否可通行（滑行中途跨坑/穿墙时为 false）。</param>
    /// <param name="landingSafe">落点安全探针（危险/越界/坑内为 false）。</param>
    /// <param name="sampleIsLanding">调用方是否已确认该观测是落点后稳定位置；false 时仅作为路径采样。</param>
    public DisplacementAttributionOutcome ObservePosition(
        Vector2 actualXZ,
        long nowMs,
        bool pointWalkable = true,
        bool landingSafe = true,
        bool sampleIsLanding = true)
    {
        if (!_hasExpectation)
        {
            _reanchorAllowed = false;
            if (_cleared)
            {
                _lastOutcome = DisplacementAttributionOutcome.LateIgnored;
                return _lastOutcome;
            }
            return DisplacementAttributionOutcome.None;
        }

        if (nowMs >= _expectation.ExpiryMs)
        {
            Clear(DisplacementAttributionOutcome.Expired, nowMs);
            return _lastOutcome;
        }

        if (!float.IsFinite(actualXZ.X) || !float.IsFinite(actualXZ.Y))
        {
            Clear(DisplacementAttributionOutcome.LandingMismatch, nowMs);
            return _lastOutcome;
        }

        var origin = _expectation.OriginXZ;
        var expected = _expectation.ExpectedLandingXZ;
        var radius = _expectation.ExpectedRadiusYalms;
        var distFromOrigin = Vector2.Distance(actualXZ, origin);

        // 坐标仍在起点：回执已到也只是“等待实测”，绝不按预期点提前重锚。
        if (distFromOrigin <= OriginToleranceYalms)
        {
            _reanchorAllowed = false;
            _lastOutcome = _receiptObserved
                ? DisplacementAttributionOutcome.ReceiptBeforeLanding
                : DisplacementAttributionOutcome.Waiting;
            return _lastOutcome;
        }

        // 坐标先于回执变化：只做普通实测纠偏，不把这次移动当成本动作成功位移，也不按预期点重锚。
        if (!_receiptObserved)
        {
            Clear(DisplacementAttributionOutcome.CoordinateBeforeReceipt, nowMs);
            return _lastOutcome;
        }

        // 滑行/传送过程中的不可行走点（跨坑、穿墙）不得确认成功。
        if (!_expectation.IsBlink && !pointWalkable)
        {
            Clear(DisplacementAttributionOutcome.CrossedUnsafeGround, nowMs);
            return _lastOutcome;
        }

        var distToExpected = Vector2.Distance(actualXZ, expected);
        if (distToExpected <= radius)
        {
            if (!landingSafe || !pointWalkable)
            {
                Clear(DisplacementAttributionOutcome.UnsafeLanding, nowMs);
                return _lastOutcome;
            }

            // 落点匹配且安全：确认并按实测位置重锚（而非预期点）。
            _hasExpectation = false;
            _phase = DisplacementAttributionPhase.Confirmed;
            _reanchorAllowed = true;
            _reanchorPositionXZ = actualXZ;
            _lastOutcome = DisplacementAttributionOutcome.ConfirmedLanded;
            return _lastOutcome;
        }

        // 尚未到达预期落点：判断是否只是沿预期路径的中途观测。
        var path = expected - origin;
        var pathLenSq = path.LengthSquared();
        if (pathLenSq > 1e-6f && !sampleIsLanding)
        {
            var rel = actualXZ - origin;
            var t = Vector2.Dot(rel, path) / pathLenSq;
            var projection = origin + (path * Math.Clamp(t, 0f, 1f));
            var lateral = Vector2.Distance(actualXZ, projection);
            if (t > 0f && t < 1f && lateral <= PathLateralToleranceYalms && distToExpected < Vector2.Distance(origin, expected))
            {
                _reanchorAllowed = false;
                _lastOutcome = _receiptObserved
                    ? DisplacementAttributionOutcome.ReceiptBeforeLanding
                    : DisplacementAttributionOutcome.Waiting;
                return _lastOutcome;
            }
        }
        else if (pathLenSq > 1e-6f && sampleIsLanding)
        {
            // 落点采样仍明显在途中，但尚未越界也未见非路径移动；保持在途等待。
            var rel = actualXZ - origin;
            var t = Vector2.Dot(rel, path) / pathLenSq;
            var projection = origin + (path * Math.Clamp(t, 0f, 1f));
            var lateral = Vector2.Distance(actualXZ, projection);
            if (t > 0f && t < 1f && lateral <= PathLateralToleranceYalms && distToExpected < Vector2.Distance(origin, expected))
            {
                _reanchorAllowed = false;
                _lastOutcome = _receiptObserved
                    ? DisplacementAttributionOutcome.ReceiptBeforeLanding
                    : DisplacementAttributionOutcome.Waiting;
                return _lastOutcome;
            }
        }

        // 坐标变化方向/落点与预期不符：击退重叠、队友换位、其它位移或落点错误，清除预期且不重锚。
        Clear(DisplacementAttributionOutcome.LandingMismatch, nowMs);
        return _lastOutcome;
    }

    /// <summary>与击退重叠：清除在途预期，随后坐标变化不得归因为本位移。</summary>
    public DisplacementAttributionOutcome ObserveKnockback(long nowMs)
    {
        _reanchorAllowed = false;
        if (!_hasExpectation)
            return DisplacementAttributionOutcome.None;
        Clear(DisplacementAttributionOutcome.KnockbackOverlap, nowMs);
        return _lastOutcome;
    }

    /// <summary>动作回执明确被拒绝时清除预期。</summary>
    public DisplacementAttributionOutcome ObserveRejected(AttemptId attempt) => ObserveTerminal(attempt, DisplacementAttributionOutcome.Rejected);

    /// <summary>动作尝试超时时清除预期。</summary>
    public DisplacementAttributionOutcome ObserveTimedOut(AttemptId attempt) => ObserveTerminal(attempt, DisplacementAttributionOutcome.TimedOut);

    /// <summary>动作被取消时清除预期（含读条被打断/被新 GCD 接管）。</summary>
    public DisplacementAttributionOutcome ObserveCancelled(AttemptId attempt) => ObserveTerminal(attempt, DisplacementAttributionOutcome.Cancelled);

    private DisplacementAttributionOutcome ObserveTerminal(AttemptId attempt, DisplacementAttributionOutcome outcome)
    {
        if (!_hasExpectation)
        {
            if (_cleared && _hasClearedAttempt && _clearedAttempt == attempt)
            {
                _lastOutcome = DisplacementAttributionOutcome.LateIgnored;
                return _lastOutcome;
            }
            return DisplacementAttributionOutcome.None;
        }

        if (_expectation.Attempt != attempt)
        {
            // 其它 attempt 的事件不影响当前预期，也不得借此重锚。
            return DisplacementAttributionOutcome.None;
        }

        Clear(outcome, 0L);
        return _lastOutcome;
    }

    /// <summary>换会话（切区/换目标/重载）时清除预期；会话或代次不匹配时清除并返回对应原因。</summary>
    public DisplacementAttributionOutcome ObserveContext(long session, int generation)
    {
        if (!_hasExpectation)
            return DisplacementAttributionOutcome.None;
        if (_expectation.Session != session)
        {
            Clear(DisplacementAttributionOutcome.SessionChanged, 0L);
            return _lastOutcome;
        }
        if (_expectation.Generation != generation)
        {
            Clear(DisplacementAttributionOutcome.GenerationChanged, 0L);
            return _lastOutcome;
        }
        return DisplacementAttributionOutcome.None;
    }

    /// <summary>到期结算：只清空间预期与重锚资格，不改写任何外部账本终态；迟到事件不再生效。</summary>
    public DisplacementAttributionOutcome Expire(long nowMs)
    {
        if (!_hasExpectation)
            return DisplacementAttributionOutcome.None;
        if (nowMs < _expectation.ExpiryMs)
            return DisplacementAttributionOutcome.Waiting;
        Clear(DisplacementAttributionOutcome.Expired, nowMs);
        return _lastOutcome;
    }

    private void Clear(DisplacementAttributionOutcome outcome, long nowMs)
    {
        _ = nowMs;
        _cleared = true;
        _hasClearedAttempt = true;
        _clearedAttempt = _expectation.Attempt;
        _hasExpectation = false;
        _phase = DisplacementAttributionPhase.Cleared;
        _reanchorAllowed = false;
        _reanchorPositionXZ = default;
        _lastOutcome = outcome;
    }
}
