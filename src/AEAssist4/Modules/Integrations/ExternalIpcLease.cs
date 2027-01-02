namespace AEAssist4.Integrations;

/// <summary>
/// 外部 IPC 覆写租约：为跨插件/外部窗口控制（如 DR 动画跳过、NPC 修理窗口关闭等）
/// 提供幂等的 <see cref="Acquire"/>、<see cref="Renew"/>、<see cref="Release"/> 与 <see cref="Dispose"/> 生命周期保证，
/// 确保停止、异常或释放时不会遗留仍处于激活态的外部覆写。
/// </summary>
/// <typeparam name="TState">租约关联的不可变状态值。</typeparam>
internal sealed class ExternalIpcLease<TState> : IDisposable
{
    private readonly Action<TState>? _onAcquire;
    private readonly Action<TState>? _onRenew;
    private readonly Func<TState, bool> _tryRelease;
    private readonly IEqualityComparer<TState> _comparer;
    private bool _active;
    private bool _releasePending;
    private bool _disposed;
    private TState _state = default!;

    /// <summary>构造一个具备幂等获取与可重试释放语义的外部 IPC 租约。</summary>
    /// <param name="onAcquire">首次进入激活态或状态变更重新获取时调用。</param>
    /// <param name="onRelease">释放租约时调用（视为一次性成功）。</param>
    /// <param name="onRenew">在已激活态续期时调用（可空）。</param>
    /// <param name="comparer">状态相等比较器（默认 <see cref="EqualityComparer{T}.Default"/>）。</param>
    public ExternalIpcLease(
        Action<TState>? onAcquire,
        Action<TState> onRelease,
        Action<TState>? onRenew = null,
        IEqualityComparer<TState>? comparer = null)
        : this(
            onAcquire,
            state =>
            {
                onRelease(state);
                return true;
            },
            onRenew,
            comparer)
    {
        ArgumentNullException.ThrowIfNull(onRelease);
    }

    /// <summary>构造一个支持可重试释放判定（例如需多帧关闭的外部窗口）的外部 IPC 租约。</summary>
    /// <param name="onAcquire">首次进入激活态或状态变更重新获取时调用（可空）。</param>
    /// <param name="tryRelease">尝试释放租约；返回 <c>false</c> 时保留待重试状态。</param>
    /// <param name="onRenew">在已激活态续期时调用（可空）。</param>
    /// <param name="comparer">状态相等比较器（默认 <see cref="EqualityComparer{T}.Default"/>）。</param>
    public ExternalIpcLease(
        Action<TState>? onAcquire,
        Func<TState, bool> tryRelease,
        Action<TState>? onRenew = null,
        IEqualityComparer<TState>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(tryRelease);
        _onAcquire = onAcquire;
        _tryRelease = tryRelease;
        _onRenew = onRenew;
        _comparer = comparer ?? EqualityComparer<TState>.Default;
    }

    /// <summary>当前租约是否处于激活态。</summary>
    public bool IsActive => _active;

    /// <summary>当前租约是否处于等待释放重试态。</summary>
    public bool IsReleasePending => _releasePending;

    /// <summary>当前租约关联的状态（仅在 <see cref="IsActive"/> 或 <see cref="IsReleasePending"/> 为真时有意义）。</summary>
    public TState State => _state;

    /// <summary>幂等获取租约：若已持有相等状态则直接跳过；若持有不同状态则先释放再重新获取。</summary>
    public bool Acquire(TState state)
    {
        if (_disposed)
            return false;

        if (_active && _comparer.Equals(_state, state))
            return false;

        if (_active || _releasePending)
            ReleaseCore(force: true);

        _onAcquire?.Invoke(state);
        _state = state;
        _active = true;
        _releasePending = false;
        return true;
    }

    /// <summary>续期租约：未激活时等价于 <see cref="Acquire"/>；已激活时更新状态并触发续期回调。</summary>
    public bool Renew(TState state)
    {
        if (_disposed)
            return false;

        if (!_active)
            return Acquire(state);

        _state = state;
        _releasePending = false;
        _onRenew?.Invoke(state);
        return true;
    }

    /// <summary>幂等释放租约；若未激活且无待重试释放则直接返回 <c>true</c>。</summary>
    /// <param name="force">为 <c>true</c> 时无论回调返回值如何均清除激活与待重试标记。</param>
    public bool Release(bool force = false)
    {
        if (!_active && !_releasePending)
            return true;

        return ReleaseCore(force);
    }

    /// <summary>若存在待重试释放的覆写，则再次调用释放回调；无待重试项时零开销返回 <c>true</c>。</summary>
    public bool RetryPendingRelease()
    {
        if (!_releasePending)
            return true;

        return ReleaseCore(force: false);
    }

    /// <summary>释放租约并禁止后续重新获取；即使释放回调抛出异常也会清除内部激活标记。</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_active || _releasePending)
            ReleaseCore(force: true);
    }

    private bool ReleaseCore(bool force)
    {
        var previousState = _state;
        _active = false;
        if (force)
        {
            _releasePending = false;
            _state = default!;
            try
            {
                return _tryRelease(previousState);
            }
            catch
            {
                // 强制释放/Dispose 绝不能让 _active 残留为 true，异常继续向上抛出供调用方感知。
                throw;
            }
        }

        _releasePending = true;
        var released = _tryRelease(previousState);
        if (released)
        {
            _releasePending = false;
            _state = default!;
        }

        return released;
    }
}
