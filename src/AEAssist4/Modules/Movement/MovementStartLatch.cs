namespace AEAssist4.Movement;

/// <summary>
/// 800ms 起步锁存状态机：同一次移动请求只建立一次上限，重复采样不刷新期限；
/// 到达且驱动释放、请求撤销、目标失效、手动接管或换代立即解除；到期后同一持续饥饿信号不得重新武装。
/// </summary>
internal sealed class MovementStartLatch
{
    /// <summary>单次起步防饥饿期上限（毫秒）。</summary>
    public const long DefaultHoldMs = 800L;

    /// <summary>当前是否处于起步锁存期内。</summary>
    public bool IsActive { get; private set; }

    /// <summary>本次锁存起算时刻（毫秒）。</summary>
    public long ArmedAtMs { get; private set; }

    /// <summary>本次锁存到期时刻（毫秒）；IsActive 为 false 时无意义。</summary>
    public long DeadlineMs { get; private set; }

    /// <summary>累计武装次数（诊断与测试断言“同请求只建立一次”）。</summary>
    public int ArmCount { get; private set; }

    /// <summary>累计提前解除次数（到达/撤销/手操/换代）。</summary>
    public int EarlyReleaseCount { get; private set; }

    /// <summary>最近一次解除原因（诊断）。</summary>
    public MovementStartLatchRelease ReleaseReason { get; private set; }

    private int _sessionKey;
    private int _requestKey;
    private int _targetKey;

    // 到期后对同一持续信号抑制重新武装，直到请求/会话/目标变化或饥饿解除。
    private bool _suppressed;
    private int _suppressedSessionKey;
    private int _suppressedRequestKey;
    private int _suppressedTargetKey;

    /// <summary>
    /// 评估本帧起步锁存。返回 true 表示应暂缓新读条，让本次起步获得执行机会。
    /// </summary>
    /// <param name="nowMs">当前帧单调毫秒。</param>
    /// <param name="active">执行是否仍处于活动态（未暂停/未停止/未停手）。</param>
    /// <param name="starvationRising">当前持续读条饥饿信号（ShouldHoldCastsForMovement）；解除后再次触发才允许重新武装。</param>
    /// <param name="movementRequestActive">当前仍存在合法自动移动请求。</param>
    /// <param name="requestKey">请求身份键（来自运动仲裁器）。</param>
    /// <param name="sessionKey">会话/运动归属/目标组合键。</param>
    /// <param name="targetKey">当前目标键（目标失效或切换立即解除）。</param>
    /// <param name="manualTakeover">玩家手动移动是否接管。</param>
    /// <param name="arrivedAndReleased">已到达且驱动释放。</param>
    /// <param name="isCasting">当前是否仍在读条；读条期间暂缓武装起算，使完整 800ms 留给读条结束后起步。</param>
    public bool Evaluate(
        long nowMs,
        bool active,
        bool starvationRising,
        bool movementRequestActive,
        int requestKey,
        int sessionKey,
        int targetKey,
        bool manualTakeover,
        bool arrivedAndReleased,
        bool isCasting = false)
    {
        if (!active)
        {
            Release(MovementStartLatchRelease.Inactive);
            return false;
        }

        if (manualTakeover)
        {
            Release(MovementStartLatchRelease.ManualTakeover);
            ClearSuppression();
            return false;
        }

        if (!movementRequestActive)
        {
            // 请求撤销或目标失效：立即解除并允许后续新请求重新建立上限。
            Release(MovementStartLatchRelease.RequestRevoked);
            ClearSuppression();
            return false;
        }

        if (arrivedAndReleased)
        {
            Release(MovementStartLatchRelease.ArrivedAndReleased);
            ClearSuppression();
            return false;
        }

        if (IsActive)
        {
            if (sessionKey != _sessionKey || targetKey != _targetKey)
            {
                Release(MovementStartLatchRelease.GenerationOrTargetChanged);
                ClearSuppression();
                return false;
            }

            if (requestKey != _requestKey)
            {
                // 同一会话内切换到新的移动请求：解除旧锁存，新请求可重新建立一次上限。
                Release(MovementStartLatchRelease.RequestChanged);
                ClearSuppression();
                return false;
            }

            if (nowMs >= DeadlineMs)
            {
                // 到期：解除并抑制同一持续信号重新武装，绝不刷新到 nowMs + 800。
                var expiredRequest = _requestKey;
                var expiredSession = _sessionKey;
                var expiredTarget = _targetKey;
                Release(MovementStartLatchRelease.Expired);
                _suppressed = true;
                _suppressedRequestKey = expiredRequest;
                _suppressedSessionKey = expiredSession;
                _suppressedTargetKey = expiredTarget;
                return false;
            }

            // 同一次请求重复采样：保持原到期时刻，不续期。
            return true;
        }

        if (_suppressed
            && (requestKey != _suppressedRequestKey
                || sessionKey != _suppressedSessionKey
                || targetKey != _suppressedTargetKey
                || !starvationRising))
        {
            // 请求/会话/目标变化，或饥饿信号已解除后再触发，允许重新建立一次上限。
            ClearSuppression();
        }

        if (!starvationRising)
            return false;

        if (_suppressed)
            return false;

        // 仍在读条时暂缓起算 800ms 锁存，避免锁存在读条完成前就提前耗尽。
        if (isCasting)
            return false;

        // 新一次起步：按会话、运动归属与本次请求建立一次 800ms 上限。
        IsActive = true;
        ArmedAtMs = nowMs;
        DeadlineMs = nowMs + DefaultHoldMs;
        _sessionKey = sessionKey;
        _requestKey = requestKey;
        _targetKey = targetKey;
        ArmCount++;
        ReleaseReason = MovementStartLatchRelease.None;
        return true;
    }

    /// <summary>无副作用地查询当前是否处于锁存期内（不推进状态机）。</summary>
    public bool IsHolding(long nowMs) => IsActive && nowMs < DeadlineMs;

    /// <summary>复位锁存与抑制状态（会话切换/停止/暂停/释放时调用）。</summary>
    public void Reset(bool clearSuppression = true)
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

/// <summary>起步锁存解除原因（诊断与测试）。</summary>
internal enum MovementStartLatchRelease : byte
{
    /// <summary>未解除。</summary>
    None = 0,
    /// <summary>执行不活跃（暂停/停止/停手）。</summary>
    Inactive = 1,
    /// <summary>玩家手动移动接管。</summary>
    ManualTakeover = 2,
    /// <summary>移动请求撤销或目标失效。</summary>
    RequestRevoked = 3,
    /// <summary>已到达且驱动释放。</summary>
    ArrivedAndReleased = 4,
    /// <summary>会话或目标变化（换代）。</summary>
    GenerationOrTargetChanged = 5,
    /// <summary>切换到新的移动请求。</summary>
    RequestChanged = 6,
    /// <summary>到达 800ms 上限到期。</summary>
    Expired = 7
}
