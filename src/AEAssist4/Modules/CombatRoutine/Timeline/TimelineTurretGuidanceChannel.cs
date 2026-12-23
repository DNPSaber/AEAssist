using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 时间轴与机制求解器之间的零分配炮台引导叶节点通道（单线程、无构造依赖，避免宿主 DI 循环依赖）。
/// </summary>
[Service(typeof(ITimelineTurretGuidanceChannel))]
public sealed class TimelineTurretGuidanceChannel : ITimelineTurretGuidanceChannel
{
    private TurretPrePositionHint _prePosition;
    private TurretHoldPolicyHint _holdPolicy;
    private PreferredAmAlliesHint _preferredAmAllies;

    /// <inheritdoc />
    public bool ClearedByCircuitBreaker { get; private set; }

    /// <inheritdoc />
    public long LastWrittenAtMs { get; private set; } = long.MinValue;

    /// <inheritdoc />
    public long RunGeneration { get; private set; }

    /// <inheritdoc />
    public void SetPrePosition(in TurretPrePositionHint hint, long nowMs, long runGeneration)
    {
        _prePosition = hint;
        LastWrittenAtMs = nowMs;
        RunGeneration = runGeneration;
        ClearedByCircuitBreaker = false;
    }

    /// <inheritdoc />
    public void ClearPrePosition() => _prePosition = default;

    /// <inheritdoc />
    public void SetHoldPolicy(in TurretHoldPolicyHint hint, long nowMs, long runGeneration)
    {
        _holdPolicy = hint;
        LastWrittenAtMs = nowMs;
        RunGeneration = runGeneration;
        ClearedByCircuitBreaker = false;
    }

    /// <inheritdoc />
    public void SetPreferredAmAllies(in PreferredAmAlliesHint hint, long nowMs, long runGeneration)
    {
        _preferredAmAllies = hint;
        LastWrittenAtMs = nowMs;
        RunGeneration = runGeneration;
        ClearedByCircuitBreaker = false;
    }

    /// <inheritdoc />
    public bool TryGetPrePosition(long nowMs, out TurretPrePositionHint hint)
    {
        if (_prePosition.Active && nowMs < _prePosition.ExpiresAtMs)
        {
            hint = _prePosition;
            return true;
        }

        if (_prePosition.Active)
            _prePosition = default;

        hint = default;
        return false;
    }

    /// <inheritdoc />
    public bool TryGetHoldPolicy(long nowMs, out TurretHoldPolicyHint hint)
    {
        if (_holdPolicy.Mode != TimelineTurretHoldMode.Default && nowMs < _holdPolicy.ExpiresAtMs)
        {
            hint = _holdPolicy;
            return true;
        }

        if (_holdPolicy.Mode != TimelineTurretHoldMode.Default)
            _holdPolicy = default;

        hint = default;
        return false;
    }

    /// <inheritdoc />
    public bool TryGetPreferredAmAllies(long nowMs, out PreferredAmAlliesHint hint)
    {
        if (_preferredAmAllies.PreferredMask != PartyPositionMask.None && nowMs < _preferredAmAllies.ExpiresAtMs)
        {
            hint = _preferredAmAllies;
            return true;
        }

        if (_preferredAmAllies.PreferredMask != PartyPositionMask.None)
            _preferredAmAllies = default;

        hint = default;
        return false;
    }

    /// <inheritdoc />
    public void ClearPhaseBound()
    {
        if (_prePosition.PhaseBound)
            _prePosition = default;
        if (_holdPolicy.PhaseBound)
            _holdPolicy = default;
        if (_preferredAmAllies.PhaseBound)
            _preferredAmAllies = default;
    }

    /// <inheritdoc />
    public void ClearAll(bool clearedByCircuitBreaker = false)
    {
        _prePosition = default;
        _holdPolicy = default;
        _preferredAmAllies = default;
        LastWrittenAtMs = long.MinValue;
        RunGeneration = 0;
        ClearedByCircuitBreaker = clearedByCircuitBreaker;
    }
}
