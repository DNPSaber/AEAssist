using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 时间轴/宿主命令「背对」租约：在持续时间内每帧把本地玩家转向触发时锁定目标的反方向。
/// 只写朝向、不提交动作；到期、脱战、死亡、停用或停止时自动结束。
/// </summary>
internal sealed class TimelineFaceAwayController(IMemApiCombat? combat)
{
    private bool _active;
    private long _deadlineMs;
    private ulong? _targetObjectId;

    /// <summary>当前是否存在有效背对租约。</summary>
    public bool IsActive => _active;

    /// <summary>
    /// 开启或延长背对租约并锁定目标。重叠触发只延长、不缩短；<paramref name="durationMs"/> 非正数或无宿主能力时直接停止。
    /// </summary>
    public bool Arm(long nowMs, long durationMs, ulong? targetObjectId)
    {
        if (combat is null || durationMs <= 0)
        {
            Stop();
            return false;
        }

        var capped = Math.Min(durationMs, FrameworkHostCommands.FaceAwayMaxDurationMs);
        var deadline = nowMs > long.MaxValue - capped ? long.MaxValue : nowMs + capped;
        if (_active)
        {
            _deadlineMs = Math.Max(_deadlineMs, deadline);
            if (_targetObjectId is null && targetObjectId is > 0)
                _targetObjectId = targetObjectId;
            return true;
        }

        _active = true;
        _deadlineMs = deadline;
        _targetObjectId = targetObjectId is > 0 ? targetObjectId : null;
        return true;
    }

    /// <summary>立即停止背对并清除锁定目标。</summary>
    public void Stop()
    {
        _active = false;
        _targetObjectId = null;
    }

    /// <summary>每帧（调度器提交动作之后）执行朝向覆盖；硬停止条件或到期时自动结束。</summary>
    public void Tick(in CombatFrame frame, bool allowed = true)
    {
        if (!_active)
            return;
        if (!allowed
            || combat is null
            || frame.Player.IsDead == true
            || (frame.Encounter.InCombat != true && frame.Encounter.CountdownRemainingMs is null)
            || frame.Header.SampledAtMs >= _deadlineMs)
        {
            Stop();
            return;
        }

        var targetId = _targetObjectId ?? frame.CurrentTarget.ObjectId;
        if (targetId is not > 0)
            return;
        _targetObjectId ??= targetId;
        if (!FrameQuery.TryFindEntity(in frame, targetId.Value, out var target)
            || frame.Player.PositionYalms is not { } playerPosition
            || target.PositionYalms is not { } targetPosition)
        {
            return;
        }

        var dx = playerPosition.X - targetPosition.X;
        var dz = playerPosition.Z - targetPosition.Z;
        if (dx * dx + dz * dz < 0.000001f)
            return;
        combat.SetRotation(MathF.Atan2(dx, dz));
    }
}
