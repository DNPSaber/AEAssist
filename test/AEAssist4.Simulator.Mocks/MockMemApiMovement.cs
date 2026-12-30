using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin.Services;

namespace AEAssist4.Simulator.Mocks;

/// <summary>
/// IMemApiMovement 的离线模拟实现：按 <c>dt * speed</c> 积分回写 <c>SimulatedPlayer.PositionYalms</c> 与 <c>IsMoving</c>，
/// 并支持模拟用户手动按键抢占与跳跃计数。
/// </summary>
public sealed class MockMemApiMovement : IMemApiMovement
{
    /// <summary>默认常速水平移动速度（yalms/s）。</summary>
    public const float DefaultBaseMovementSpeedYalmsPerSec = 6.0f;

    /// <summary>疾跑状态（StatusId=50）下的水平移动速度（yalms/s）。</summary>
    public const float DefaultSprintMovementSpeedYalmsPerSec = 7.8f;

    private const float SprintSpeedMultiplier = 1.3f;

    private readonly SimulatedCombatWorld _world;
    private readonly IKeyState? _keyState;
    private readonly List<Action<long>> _advanceCallbacks = [];
    private MockCondition? _condition;
    private float _baseMovementSpeedYalmsPerSec = DefaultBaseMovementSpeedYalmsPerSec;
    private float? _movementSpeedOverrideYalmsPerSec;
    private bool _overrideActive;
    private Vector3? _desiredDirection;
    private Vector3? _desiredDestination;
    private float _arrivalToleranceYalms = 0.3f;
    private const long StopLagFrameMs = 50L;

    private long _stopLagRemainingMs;
    private bool _flightActive;
    private bool _flightOwnsJumpingFlag;
    private Vector3 _flightStartPos;
    private Vector3 _flightEndPos;
    private long _flightDurationMs;
    private long _flightElapsedMs;
    private float _flightArcHeight;

    public MockMemApiMovement(SimulatedCombatWorld world, IKeyState? keyState = null, MockCondition? condition = null)
    {
        _world = world;
        _keyState = keyState;
        _condition = condition;
        _world.SetMovementIntegrator(Step, ResetMovementState);
    }

    /// <summary>模拟真机 <c>RMIWalk</c> 停步惯性帧数（默认 0，按每帧 50ms 折算为毫秒，保证切片无关的确定性）。</summary>
    public int StopLagFrames { get; set; }

    /// <summary>Optional explicit stop lag in milliseconds; overrides <see cref="StopLagFrames"/> when set.</summary>
    public long? StopLagMs { get; set; }

    private long ResolveStopLagMs() => StopLagMs is { } ms ? Math.Max(0L, ms) : Math.Max(0, StopLagFrames) * StopLagFrameMs;

    /// <summary>挂接模拟条件服务，供跳板抛物线飞行自动同步 <see cref="MockCondition.IsJumping61"/>。</summary>
    public void AttachCondition(MockCondition? condition) => _condition = condition;

    /// <summary>注册在模拟世界每次推进时间步时触发的附加回调（如刷新延迟生效的副本动作）。</summary>
    public void RegisterAdvanceCallback(Action<long> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        _advanceCallbacks.Add(callback);
    }

    /// <summary>当前是否处于跳板抛物线腾空飞行态。</summary>
    public bool IsJumpPadFlightActive => _flightActive;

    /// <summary>跳板飞行期间检测到合成移动覆盖仍处于激活态的步进次数（用于验证防抢方向逻辑）。</summary>
    public int MidFlightOverrideAttemptCount { get; private set; }

    /// <summary>模拟水平移动速度（yalms/s）：默认 6.0f，联动玩家冲刺状态（50）动态返回 7.8f / 6.0f。</summary>
    public float MovementSpeedYalmsPerSec
    {
        get => ResolveEffectiveMovementSpeed();
        set => _baseMovementSpeedYalmsPerSec = value;
    }

    /// <summary>可选手动移动速度覆盖值（非 null 时忽略冲刺状态直接返回该速度，供特定单测覆盖）。</summary>
    public float? MovementSpeedOverrideYalmsPerSec
    {
        get => _movementSpeedOverrideYalmsPerSec;
        set => _movementSpeedOverrideYalmsPerSec = value;
    }

    /// <summary>显式模拟用户按下手动移动键（抢占自动移动）。</summary>
    public bool SimulatedUserManualOverride { get; set; }

    /// <summary>显式模拟读条门控触发的键鼠/手柄轻微输入（如 10%-18% 摇杆偏转或跳跃）。</summary>
    public bool SimulatedCastInterruptInput { get; set; }

    /// <summary>当前是否处于读条期间禁止移动锁定状态。</summary>
    public bool IsCastMovementLockActive { get; private set; }

    /// <summary>设置读条期间禁止移动锁定状态（供宿主回归测试验证锁定/解锁时机）。</summary>
    public void SetCastMovementLock(bool active) => IsCastMovementLockActive = active;

    /// <summary>Game-controlled movement, independent of physical input.</summary>
    public bool SimulatedMovementLock { get; set; }

    /// <summary>模拟 <see cref="TrySetPosition"/> 失败（用于验证失败保护与看门狗中止）。</summary>
    public bool SimulatedSetPositionFailure { get; set; }

    public bool IsMovementLocked() => SimulatedMovementLock;

    /// <summary>累计合法跳跃调用次数。</summary>
    public int JumpCount { get; private set; }

    /// <summary>最近一次跳跃时刻（模拟世界单调毫秒）。</summary>
    public long? LastJumpAtMs { get; private set; }

    /// <summary>累计 <see cref="TrySetPosition"/> 成功调用次数。</summary>
    public int SetPositionCallCount { get; private set; }

    /// <summary>最近一次 <see cref="TrySetPosition"/> 写入的世界坐标。</summary>
    public Vector3? LastSetPosition { get; private set; }

    public bool IsOverrideActive => _overrideActive;

    public Vector3? DesiredDirection => _overrideActive ? _desiredDirection : null;

    public Vector3? DesiredDestination => _overrideActive ? _desiredDestination : null;

    public void MoveInDirection(Vector3 worldDirection)
    {
        var flat = new Vector3(worldDirection.X, 0f, worldDirection.Z);
        if (!float.IsFinite(flat.X) || !float.IsFinite(flat.Z) || flat.LengthSquared() < 1e-6f)
        {
            Stop();
            return;
        }

        _desiredDestination = null;
        _desiredDirection = Vector3.Normalize(flat);
        _overrideActive = true;
        _stopLagRemainingMs = 0;
    }

    public void MoveTowards(Vector3 worldDestination, float arrivalToleranceYalms = 0.3f)
    {
        if (!float.IsFinite(worldDestination.X) || !float.IsFinite(worldDestination.Y) || !float.IsFinite(worldDestination.Z))
        {
            Stop();
            return;
        }

        var tol = float.IsFinite(arrivalToleranceYalms) ? Math.Clamp(arrivalToleranceYalms, 0.05f, 10f) : 0.3f;
        var playerPos = _world.Player.PositionYalms;
        var delta = new Vector3(worldDestination.X - playerPos.X, 0f, worldDestination.Z - playerPos.Z);
        if (delta.LengthSquared() <= tol * tol)
        {
            Stop();
            return;
        }

        _desiredDestination = worldDestination;
        _desiredDirection = Vector3.Normalize(delta);
        _arrivalToleranceYalms = tol;
        _overrideActive = true;
        _stopLagRemainingMs = 0;
    }

    public void SetFacing(float radians)
    {
        if (_world.IsSourceLost || _world.Player.IsDead || !float.IsFinite(radians))
            return;

        _world.SetPlayer(_world.Player with { FacingRadians = NormalizeAngle(radians) });
    }

    public void Stop()
    {
        var wasActive = _overrideActive;
        _overrideActive = false;
        _desiredDirection = null;
        _desiredDestination = null;
        if (wasActive && !_world.IsSourceLost && _world.Player.IsMoving)
        {
            var lagMs = ResolveStopLagMs();
            if (lagMs <= 0)
            {
                _stopLagRemainingMs = 0;
                _world.SetPlayer(_world.Player with { IsMoving = false });
            }
            else
            {
                _stopLagRemainingMs = lagMs;
            }
        }
    }

    public bool TryJump()
    {
        if (_world.IsSourceLost || _world.Player.IsDead)
            return false;

        JumpCount++;
        LastJumpAtMs = _world.MonotonicTimeMs;
        return true;
    }

    public bool TrySetPosition(Vector3 worldPosition)
    {
        if (SimulatedSetPositionFailure
            || _world.IsSourceLost
            || _world.Player.IsDead
            || IsMovementLocked()
            || !float.IsFinite(worldPosition.X)
            || !float.IsFinite(worldPosition.Y)
            || !float.IsFinite(worldPosition.Z))
        {
            return false;
        }

        _overrideActive = false;
        _desiredDirection = null;
        _desiredDestination = null;
        _stopLagRemainingMs = 0;
        SetPositionCallCount++;
        LastSetPosition = worldPosition;
        _world.SetPlayer(_world.Player with
        {
            PositionYalms = worldPosition,
            IsMoving = false
        });
        return true;
    }

    public float? GetMovementSpeed() => _world.IsSourceLost ? null : ResolveEffectiveMovementSpeed();

    private float ResolveEffectiveMovementSpeed()
    {
        if (_movementSpeedOverrideYalmsPerSec is { } manualOverride)
            return manualOverride;
        if (_world.HasPlayerStatus(SharedCombatFacts.SprintStatusId))
        {
            return MathF.Abs(_baseMovementSpeedYalmsPerSec - DefaultBaseMovementSpeedYalmsPerSec) < 1e-4f
                ? DefaultSprintMovementSpeedYalmsPerSec
                : _baseMovementSpeedYalmsPerSec * SprintSpeedMultiplier;
        }
        return _baseMovementSpeedYalmsPerSec;
    }

    public bool IsManualMovementActive()
    {
        if (SimulatedUserManualOverride)
            return true;

        if (_keyState is null)
            return false;

        return _keyState[VirtualKey.W]
            || _keyState[VirtualKey.A]
            || _keyState[VirtualKey.S]
            || _keyState[VirtualKey.D]
            || _keyState[VirtualKey.UP]
            || _keyState[VirtualKey.DOWN]
            || _keyState[VirtualKey.LEFT]
            || _keyState[VirtualKey.RIGHT];
    }

    public bool IsManualCastInterruptInputActive()
        => SimulatedCastInterruptInput || IsManualMovementActive()
            || (_keyState is not null && _keyState[VirtualKey.SPACE]);

    /// <summary>
    /// 启动一次确定性的跳板抛物线飞行，在 <paramref name="durationSec"/> 秒内将玩家从当前位置抛物线移至
    /// <paramref name="dest3D"/>，期间同步设置关联 <see cref="MockCondition.IsJumping"/> 并在落地后自动清除。
    /// </summary>
    public void SimulateJumpPadFlight(Vector3 dest3D, float durationSec, float arcHeightYalms = 6f)
    {
        if (_world.IsSourceLost || _world.Player.IsDead)
            return;
        if (!float.IsFinite(dest3D.X) || !float.IsFinite(dest3D.Y) || !float.IsFinite(dest3D.Z))
            return;

        if (!float.IsFinite(durationSec) || durationSec <= 0f)
        {
            CompleteJumpPadFlightImmediate(dest3D);
            return;
        }

        _flightStartPos = _world.Player.PositionYalms;
        _flightEndPos = dest3D;
        _flightDurationMs = Math.Max(1L, (long)MathF.Round(durationSec * 1000f));
        _flightElapsedMs = 0L;
        _flightArcHeight = float.IsFinite(arcHeightYalms) && arcHeightYalms > 0f ? arcHeightYalms : 0f;
        _flightActive = true;

        if (_condition is not null)
        {
            _condition.IsJumping61 = true;
            _flightOwnsJumpingFlag = true;
        }

        _world.SetPlayer(_world.Player with { IsMoving = true });
    }

    private void CompleteJumpPadFlightImmediate(Vector3 dest3D)
    {
        _flightActive = false;
        _flightElapsedMs = 0L;
        _flightDurationMs = 0L;
        if (_flightOwnsJumpingFlag && _condition is not null)
            _condition.IsJumping61 = false;
        _flightOwnsJumpingFlag = false;
        _world.SetPlayer(_world.Player with { PositionYalms = dest3D, IsMoving = false });
    }

    /// <summary>按时间步长 <paramref name="deltaMs"/> 积分玩家位置并同步 <c>IsMoving</c> 与面向。</summary>
    public void Step(long deltaMs)
    {
        if (deltaMs <= 0)
            return;

        for (var index = 0; index < _advanceCallbacks.Count; index++)
            _advanceCallbacks[index](deltaMs);

        if (_world.IsSourceLost || _world.Player.IsDead)
        {
            _stopLagRemainingMs = 0;
            return;
        }

        if (_flightActive)
        {
            _stopLagRemainingMs = 0;
            StepJumpPadFlight(deltaMs);
            return;
        }

        if (!_overrideActive)
        {
            if (_stopLagRemainingMs > 0)
            {
                _stopLagRemainingMs = Math.Max(0L, _stopLagRemainingMs - deltaMs);
                if (_stopLagRemainingMs == 0 && _world.Player.IsMoving)
                    _world.SetPlayer(_world.Player with { IsMoving = false });
            }
            return;
        }

        if (IsManualMovementActive())
            return;

        var speed = MathF.Max(0f, ResolveEffectiveMovementSpeed());
        var maxStep = speed * (deltaMs / 1000f);
        if (maxStep <= 0f)
            return;

        var player = _world.Player;
        var pos = player.PositionYalms;

        if (_desiredDestination is { } dest)
        {
            var delta = new Vector3(dest.X - pos.X, 0f, dest.Z - pos.Z);
            var dist = delta.Length();
            if (dist <= _arrivalToleranceYalms)
            {
                _overrideActive = false;
                _desiredDirection = null;
                _desiredDestination = null;
                if (player.IsMoving)
                {
                    var lagMs = ResolveStopLagMs();
                    if (lagMs <= 0)
                    {
                        _stopLagRemainingMs = 0;
                        _world.SetPlayer(player with { IsMoving = false });
                    }
                    else
                    {
                        _stopLagRemainingMs = lagMs;
                    }
                }
                return;
            }

            var dir = delta / dist;
            var step = MathF.Min(maxStep, dist);
            var nextPos = new Vector3(pos.X + dir.X * step, dest.Y, pos.Z + dir.Z * step);
            var remaining = Vector2.Distance(new Vector2(nextPos.X, nextPos.Z), new Vector2(dest.X, dest.Z));
            var arrived = remaining <= _arrivalToleranceYalms;
            var keepMovingAfterArrive = false;
            if (arrived)
            {
                _overrideActive = false;
                _desiredDirection = null;
                _desiredDestination = null;
                var lagMs = ResolveStopLagMs();
                if (lagMs > 0)
                {
                    _stopLagRemainingMs = lagMs;
                    keepMovingAfterArrive = true;
                }
                else
                {
                    _stopLagRemainingMs = 0;
                }
            }
            else
            {
                _desiredDirection = dir;
                _stopLagRemainingMs = 0;
            }

            _world.SetPlayer(player with
            {
                PositionYalms = nextPos,
                FacingRadians = NormalizeAngle(MathF.Atan2(dir.X, dir.Z)),
                IsMoving = !arrived || keepMovingAfterArrive
            });
            return;
        }

        if (_desiredDirection is { } moveDir)
        {
            _stopLagRemainingMs = 0;
            var nextPos = new Vector3(pos.X + moveDir.X * maxStep, pos.Y, pos.Z + moveDir.Z * maxStep);
            _world.SetPlayer(player with
            {
                PositionYalms = nextPos,
                FacingRadians = NormalizeAngle(MathF.Atan2(moveDir.X, moveDir.Z)),
                IsMoving = true
            });
        }
    }

    private void StepJumpPadFlight(long deltaMs)
    {
        if (_overrideActive)
            MidFlightOverrideAttemptCount++;

        _flightElapsedMs = Math.Min(_flightDurationMs, _flightElapsedMs + deltaMs);
        var t = (float)_flightElapsedMs / _flightDurationMs;
        var landed = _flightElapsedMs >= _flightDurationMs;

        Vector3 nextPos;
        if (landed)
        {
            nextPos = _flightEndPos;
            _flightActive = false;
            if (_flightOwnsJumpingFlag && _condition is not null)
                _condition.IsJumping61 = false;
            _flightOwnsJumpingFlag = false;
        }
        else
        {
            var linear = Vector3.Lerp(_flightStartPos, _flightEndPos, t);
            var parabolicY = 4f * _flightArcHeight * t * (1f - t);
            nextPos = new Vector3(linear.X, linear.Y + parabolicY, linear.Z);
        }

        var player = _world.Player;
        var horizontal = new Vector2(_flightEndPos.X - _flightStartPos.X, _flightEndPos.Z - _flightStartPos.Z);
        var facing = horizontal.LengthSquared() > 1e-6f
            ? NormalizeAngle(MathF.Atan2(horizontal.X, horizontal.Y))
            : player.FacingRadians;

        _world.SetPlayer(player with
        {
            PositionYalms = nextPos,
            FacingRadians = facing,
            IsMoving = !landed
        });
    }

    private void ResetMovementState()
    {
        SimulatedMovementLock = false;
        SimulatedSetPositionFailure = false;
        _overrideActive = false;
        _desiredDirection = null;
        _desiredDestination = null;
        _stopLagRemainingMs = 0;
        _flightActive = false;
        _flightElapsedMs = 0L;
        _flightDurationMs = 0L;
        if (_flightOwnsJumpingFlag && _condition is not null)
            _condition.IsJumping61 = false;
        _flightOwnsJumpingFlag = false;
        MidFlightOverrideAttemptCount = 0;
        JumpCount = 0;
        LastJumpAtMs = null;
        SetPositionCallCount = 0;
        LastSetPosition = null;
    }

    private static float NormalizeAngle(float rad)
    {
        if (!float.IsFinite(rad))
            return 0f;
        rad %= 2f * MathF.PI;
        return rad < 0f ? rad + 2f * MathF.PI : rad;
    }
}
