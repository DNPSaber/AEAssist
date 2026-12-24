using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Movement;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 时间轴/宿主命令「背对」租约：在持续时间内每帧把本地玩家转向触发时锁定目标的反方向。
/// 接入统一运动仲裁器时经 <see cref="IExternalFacingSource"/> 输出朝向锁定意图，受手动输入与微观避险锁向优先级约束；
/// 仅在无仲裁器的独立测试路径保留直接调用 <see cref="IMemApiCombat.SetRotation"/> 的兼容回退。
/// </summary>
internal sealed class TimelineFaceAwayController(
    IMemApiCombat? combat,
    bool delegateFacingToArbiter = false) : IExternalFacingSource
{
    private bool _active;
    private long _deadlineMs;
    private ulong? _targetObjectId;
    private ExternalFacingRequest _latestRequest = ExternalFacingRequest.None;

    /// <summary>当前是否存在有效背对租约。</summary>
    public bool IsActive => _active;

    /// <inheritdoc />
    public ExternalFacingRequest LatestExternalFacingRequest => _latestRequest;

    /// <summary>
    /// 开启或延长背对租约并锁定目标。重叠触发只延长、不缩短；<paramref name="durationMs"/> 非正数或无宿主能力时直接停止。
    /// </summary>
    public bool Arm(long nowMs, long durationMs, ulong? targetObjectId)
    {
        if ((!delegateFacingToArbiter && combat is null) || durationMs <= 0)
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

    /// <summary>立即停止背对并清除锁定目标与外部朝向意图。</summary>
    public void Stop()
    {
        _active = false;
        _targetObjectId = null;
        _latestRequest = ExternalFacingRequest.None;
    }

    /// <summary>清空本帧外部朝向意图但不销毁既有租约（用于单帧采样缺失时避免陈旧角度滞留仲裁器）。</summary>
    public void ClearRequest() => _latestRequest = ExternalFacingRequest.None;

    /// <summary>判断租约在当前帧是否仍处于生效期（不修改朝向，供调度器在提交前决定是否拦截面向技能）。</summary>
    public bool IsActiveAt(in CombatFrame frame, bool allowed)
    {
        if (!_active)
            return false;

        return allowed
            && (delegateFacingToArbiter || combat is not null)
            && frame.Player.IsDead != true
            && (frame.Encounter.InCombat == true || frame.Encounter.CountdownRemainingMs is not null)
            && frame.Header.SampledAtMs < _deadlineMs;
    }

    /// <summary>每帧（调度器提交动作之后）发布外部朝向意图或执行兼容直写；硬停止条件或到期时自动结束。</summary>
    public void Tick(in CombatFrame frame, bool allowed = true)
    {
        if (!_active)
        {
            _latestRequest = ExternalFacingRequest.None;
            return;
        }

        if (!IsActiveAt(in frame, allowed))
        {
            Stop();
            return;
        }

        var targetId = _targetObjectId ?? frame.CurrentTarget.ObjectId;
        if (targetId is not > 0)
        {
            _latestRequest = ExternalFacingRequest.None;
            return;
        }

        _targetObjectId ??= targetId;
        if (!FrameQuery.TryFindEntity(in frame, targetId.Value, out var target)
            || frame.Player.PositionYalms is not { } playerPosition
            || target.PositionYalms is not { } targetPosition)
        {
            _latestRequest = ExternalFacingRequest.None;
            return;
        }

        var dx = playerPosition.X - targetPosition.X;
        var dz = playerPosition.Z - targetPosition.Z;
        var distSq = dx * dx + dz * dz;
        if (!float.IsFinite(dx) || !float.IsFinite(dz) || !float.IsFinite(distSq) || distSq < 0.000001f)
        {
            _latestRequest = ExternalFacingRequest.None;
            return;
        }

        var facingRad = MathF.Atan2(dx, dz);
        if (!float.IsFinite(facingRad))
        {
            _latestRequest = ExternalFacingRequest.None;
            return;
        }
        _latestRequest = new ExternalFacingRequest(
            IsActive: true,
            FacingRadians: facingRad,
            SuppressMovementWhileLocked: true);
        if (!delegateFacingToArbiter)
            combat?.SetRotation(facingRad);
    }
}
