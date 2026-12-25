using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>跨帧零分配追踪玩家静止/移动持续时长与战斗内失目标持续时长。</summary>
public sealed class MotionStateTracker
{
    private long _stationarySinceMs = long.MaxValue;
    private long _movingSinceMs = long.MaxValue;
    private long _lastMovedAtMs = long.MinValue;
    private long _targetLostSinceMs = long.MaxValue;
    private long _lastObservedMs = long.MinValue;
    private ulong _lastSessionId;
    private uint? _lastTerritoryId;

    /// <summary>重置所有时间锚点（进入副本或切换循环时调用）。</summary>
    public void Reset()
    {
        _stationarySinceMs = long.MaxValue;
        _movingSinceMs = long.MaxValue;
        _lastMovedAtMs = long.MinValue;
        _targetLostSinceMs = long.MaxValue;
        _lastObservedMs = long.MinValue;
        _lastSessionId = 0;
        _lastTerritoryId = null;
    }

    /// <summary>在每帧更新时观察玩家移动状态与当前战斗目标是否有效。</summary>
    public void Observe(ICombatFrame frame, bool hasAttackTarget)
    {
        var nowMs = frame.Header.SampledAtMs;
        if ((_lastObservedMs != long.MinValue && nowMs < _lastObservedMs)
            || (_lastSessionId != 0 && frame.Header.RuntimeSessionId != _lastSessionId)
            || (_lastTerritoryId is not null && frame.Encounter.TerritoryId is { } territoryId && territoryId != _lastTerritoryId))
        {
            Reset();
        }

        _lastObservedMs = nowMs;
        _lastSessionId = frame.Header.RuntimeSessionId;
        _lastTerritoryId = frame.Encounter.TerritoryId;

        if (frame.Player.IsDead == true)
        {
            _stationarySinceMs = long.MaxValue;
            _movingSinceMs = long.MaxValue;
            _lastMovedAtMs = long.MinValue;
            _targetLostSinceMs = long.MaxValue;
            return;
        }

        if (frame.Player.IsMoving == true)
        {
            _stationarySinceMs = long.MaxValue;
            _lastMovedAtMs = nowMs;
            if (_movingSinceMs == long.MaxValue)
                _movingSinceMs = nowMs;
        }
        else if (frame.Player.IsMoving == false)
        {
            _movingSinceMs = long.MaxValue;
            if (_stationarySinceMs == long.MaxValue)
                _stationarySinceMs = nowMs;
        }
        else
        {
            _movingSinceMs = long.MaxValue;
        }

        if (frame.Encounter.InCombat == true && !hasAttackTarget)
        {
            if (_targetLostSinceMs == long.MaxValue)
                _targetLostSinceMs = nowMs;
        }
        else
        {
            _targetLostSinceMs = long.MaxValue;
        }
    }

    /// <summary>返回当前已连续静止的毫秒数；若离线未采样移动状态且从未移动则返回 <see cref="long.MaxValue"/>。</summary>
    public long StationaryDurationMs(ICombatFrame frame)
    {
        if (frame.Player.IsMoving == true)
            return 0;

        if (_stationarySinceMs != long.MaxValue)
            return Math.Max(0, frame.Header.SampledAtMs - _stationarySinceMs);

        return frame.Player.IsMoving is null && _movingSinceMs == long.MaxValue ? long.MaxValue : 0;
    }

    /// <summary>判断玩家当前是否已停稳且连续静止达到指定阈值（兼容未采样 <c>IsMoving</c> 的离线测试帧）。</summary>
    public bool IsSettled(ICombatFrame frame, long minStationaryMs) =>
        frame.Player.IsMoving != true && StationaryDurationMs(frame) >= minStationaryMs;

    /// <summary>判断玩家当前是否移动中或在最近指定毫秒窗口内刚发生过移动（从未移动过时返回 false）。</summary>
    public bool MovedRecently(ICombatFrame frame, long windowMs) =>
        frame.Player.IsMoving == true
        || (_lastMovedAtMs != long.MinValue && frame.Header.SampledAtMs - _lastMovedAtMs < windowMs);

    /// <summary>返回当前已连续移动的毫秒数。</summary>
    public long MovingDurationMs(ICombatFrame frame) =>
        frame.Player.IsMoving == true && _movingSinceMs != long.MaxValue
            ? Math.Max(0, frame.Header.SampledAtMs - _movingSinceMs)
            : 0;

    /// <summary>返回当前战斗内连续失去可攻击目标的毫秒数。</summary>
    public long TargetLostDurationMs(ICombatFrame frame) =>
        frame.Encounter.InCombat == true && _targetLostSinceMs != long.MaxValue
            ? Math.Max(0, frame.Header.SampledAtMs - _targetLostSinceMs)
            : 0;
}
