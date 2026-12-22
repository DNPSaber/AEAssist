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
    /// <summary>默认常速水平移动速度（雅尔姆/秒）。</summary>
    public const float DefaultBaseMovementSpeedYalmsPerSec = 6.0f;

    /// <summary>疾跑状态（StatusId=50）下的水平移动速度（雅尔姆/秒）。</summary>
    public const float DefaultSprintMovementSpeedYalmsPerSec = 7.8f;

    private const float SprintSpeedMultiplier = 1.3f;

    private readonly SimulatedCombatWorld _world;
    private readonly IKeyState? _keyState;
    private float _baseMovementSpeedYalmsPerSec = DefaultBaseMovementSpeedYalmsPerSec;
    private float? _movementSpeedOverrideYalmsPerSec;
    private bool _overrideActive;
    private Vector3? _desiredDirection;
    private Vector3? _desiredDestination;
    private float _arrivalToleranceYalms = 0.3f;

    public MockMemApiMovement(SimulatedCombatWorld world, IKeyState? keyState = null)
    {
        _world = world;
        _keyState = keyState;
        _world.SetMovementIntegrator(Step, ResetMovementState);
    }

    /// <summary>模拟水平移动速度（雅尔姆/秒）：默认 6.0f，联动玩家冲刺状态（50）动态返回 7.8f / 6.0f。</summary>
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

    /// <summary>累计合法跳跃调用次数。</summary>
    public int JumpCount { get; private set; }

    /// <summary>最近一次跳跃时刻（模拟世界单调毫秒）。</summary>
    public long? LastJumpAtMs { get; private set; }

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
            _world.SetPlayer(_world.Player with { IsMoving = false });
    }

    public bool TryJump()
    {
        if (_world.IsSourceLost || _world.Player.IsDead)
            return false;

        JumpCount++;
        LastJumpAtMs = _world.MonotonicTimeMs;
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

    /// <summary>按时间步长 <paramref name="deltaMs"/> 积分玩家位置并同步 <c>IsMoving</c> 与面向。</summary>
    public void Step(long deltaMs)
    {
        if (deltaMs <= 0 || !_overrideActive || _world.IsSourceLost || _world.Player.IsDead)
            return;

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
                    _world.SetPlayer(player with { IsMoving = false });
                return;
            }

            var dir = delta / dist;
            var step = MathF.Min(maxStep, dist);
            var nextPos = new Vector3(pos.X + dir.X * step, dest.Y, pos.Z + dir.Z * step);
            var remaining = Vector2.Distance(new Vector2(nextPos.X, nextPos.Z), new Vector2(dest.X, dest.Z));
            var arrived = remaining <= _arrivalToleranceYalms;
            if (arrived)
            {
                _overrideActive = false;
                _desiredDirection = null;
                _desiredDestination = null;
            }
            else
            {
                _desiredDirection = dir;
            }

            _world.SetPlayer(player with
            {
                PositionYalms = nextPos,
                FacingRadians = NormalizeAngle(MathF.Atan2(dir.X, dir.Z)),
                IsMoving = !arrived
            });
            return;
        }

        if (_desiredDirection is { } moveDir)
        {
            var nextPos = new Vector3(pos.X + moveDir.X * maxStep, pos.Y, pos.Z + moveDir.Z * maxStep);
            _world.SetPlayer(player with
            {
                PositionYalms = nextPos,
                FacingRadians = NormalizeAngle(MathF.Atan2(moveDir.X, moveDir.Z)),
                IsMoving = true
            });
        }
    }

    private void ResetMovementState()
    {
        _overrideActive = false;
        _desiredDirection = null;
        _desiredDestination = null;
        JumpCount = 0;
        LastJumpAtMs = null;
    }

    private static float NormalizeAngle(float rad)
    {
        if (!float.IsFinite(rad))
            return 0f;
        rad %= 2f * MathF.PI;
        return rad < 0f ? rad + 2f * MathF.PI : rad;
    }
}
