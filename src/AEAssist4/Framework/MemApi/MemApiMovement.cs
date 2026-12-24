using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;

namespace AEAssist4.Framework.MemApi;

/// <summary>
/// 角色原生 <c>RMIWalk</c> 移动结算 Hook 适配器（严禁 SetPos 瞬移、无 WASD 轮询、无 <c>/automove</c> 兜底；
/// 默认不激活、不启用 Hook，显式启用后经相机投影写入 <c>sumLeft/sumForward</c> 并清零 <c>haveBackwardOrStrafe</c>，
/// 外部 <see cref="Stop"/> 时禁用 Hook，不在 Detour 栈内自禁）。
/// </summary>
[Service(typeof(IMemApiMovement))]
[SuppressMessage("AEAssist4", "AEAS0010",
    Justification = "RMIWalk hook executes on the game main thread; no background threads or blocking waits are used.")]
internal sealed unsafe class MemApiMovement(
    IGameInteropProvider interop,
    IObjectTable objectTable) : IMemApiMovement, IDisposable
{
    // FFXIV 角色基础移动速度常量（雅尔姆/秒）。
    private const float BaseRunSpeedYalms = 6.0f;
    private const float WalkSpeedYalms = 2.4f;
    private const float SprintSpeedMultiplier = 1.3f;
    private const float PelotonSpeedMultiplier = 1.2f;
    private const uint SprintStatusId = 50;
    private const uint PelotonStatusId = 1199;
    private const uint JumpGeneralActionId = 2;

    // RMIWalk（地面原生移动输入结算函数）签名。
    private const string RmiWalkSignature = "E8 ?? ?? ?? ?? 80 7B 3E 00 48 8D 3D";

    private delegate void RmiWalkDelegate(
        void* self,
        float* sumLeft,
        float* sumForward,
        float* sumTurnLeft,
        byte* haveBackwardOrStrafe,
        byte* a6,
        byte bAdditiveUnk);

    private Hook<RmiWalkDelegate>? _rmiWalkHook;
    private bool _rmiWalkAttempted;
    private bool _overrideActive;
    private bool _userManualInputInHook;
    private Vector3? _desiredDirection;
    private Vector3? _desiredDestination;
    private Vector2 _smoothedWorldDir;
    private bool _hasSmoothedWorldDir;
    private float _arrivalToleranceYalms = 0.3f;
    private bool _disposed;

    // 水平方向平滑阈值：小于 ~1.5° 视为墙体微抖直接忽略，大于 45° 立即吸附以保证闪避与急转响应。
    private const float DirectionDeadbandCos = 0.99965f;
    private const float DirectionSnapCos = 0.70710678f;
    private const float DirectionBlendAlpha = 0.35f;

    public bool IsOverrideActive => _overrideActive;

    public Vector3? DesiredDirection => _overrideActive ? _desiredDirection : null;

    public Vector3? DesiredDestination => _overrideActive ? _desiredDestination : null;

    public void MoveInDirection(Vector3 worldDirection)
    {
        if (_disposed)
            return;

        var flat = new Vector3(worldDirection.X, 0f, worldDirection.Z);
        if (!float.IsFinite(flat.X) || !float.IsFinite(flat.Z) || flat.LengthSquared() < 1e-6f)
        {
            Stop();
            return;
        }

        _desiredDestination = null;
        _desiredDirection = Vector3.Normalize(flat);
        ActivateMovementControl();
    }

    public void MoveTowards(Vector3 worldDestination, float arrivalToleranceYalms = 0.3f)
    {
        if (_disposed)
            return;

        if (!float.IsFinite(worldDestination.X) || !float.IsFinite(worldDestination.Y) || !float.IsFinite(worldDestination.Z))
        {
            Stop();
            return;
        }

        var tol = float.IsFinite(arrivalToleranceYalms) ? Math.Clamp(arrivalToleranceYalms, 0.05f, 10f) : 0.3f;
        var player = objectTable.LocalPlayer;
        if (player is not null)
        {
            var delta = new Vector3(worldDestination.X - player.Position.X, 0f, worldDestination.Z - player.Position.Z);
            if (delta.LengthSquared() <= tol * tol)
            {
                Stop();
                return;
            }
            _desiredDirection = Vector3.Normalize(delta);
        }
        else
        {
            _desiredDirection = null;
        }

        _desiredDestination = worldDestination;
        _arrivalToleranceYalms = tol;
        ActivateMovementControl();
    }

    public void SetFacing(float radians)
    {
        if (_disposed || !float.IsFinite(radians))
            return;

        var player = objectTable.LocalPlayer;
        if (player is null || player.Address == 0)
            return;

        var normalized = radians % (2f * MathF.PI);
        if (normalized < 0f)
            normalized += 2f * MathF.PI;

        try
        {
            // 纯原地转向仅更新角色朝向，不启用 RMIWalk Hook，也不干扰移动输入。
            ((Character*)player.Address)->SetRotation(normalized);
        }
        catch (InvalidOperationException)
        {
            // 离线或无游戏进程时零异常降级。
        }
    }

    public void Stop()
    {
        ClearOverrideState();

        // Hook 禁用统一在主线程外部执行，绝不在 OnRmiWalk Detour 栈内自禁。
        if (_rmiWalkHook is { IsEnabled: true })
            _rmiWalkHook.Disable();
    }

    public bool TryJump()
    {
        if (_disposed || objectTable.LocalPlayer is not { Address: not 0 })
            return false;

        try
        {
            var am = ActionManager.Instance();
            if (am == null)
                return false;
            return am->UseAction(ActionType.GeneralAction, JumpGeneralActionId);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public float? GetMovementSpeed()
    {
        var player = objectTable.LocalPlayer;
        if (player is null)
            return null;

        var isWalking = false;
        try
        {
            if (Control.StaticAddressPointers.pInstance != null)
            {
                var control = Control.Instance();
                if (control != null)
                    isWalking = control->IsWalking;
            }
        }
        catch (InvalidOperationException)
        {
            // 脱离游戏进程时沿用默认奔跑速度估计。
        }

        if (isWalking)
            return WalkSpeedYalms;

        var speed = BaseRunSpeedYalms;
        if (player.Address != 0 && NativeBattleStatuses.TryRead(player.Address, out var statuses))
        {
            foreach (ref readonly var status in statuses.Status)
            {
                if (status.StatusId == SprintStatusId)
                    return BaseRunSpeedYalms * SprintSpeedMultiplier;
                if (status.StatusId == PelotonStatusId)
                    speed = MathF.Max(speed, BaseRunSpeedYalms * PelotonSpeedMultiplier);
            }
        }

        return speed;
    }

    public bool IsManualMovementActive()
    {
        if (_userManualInputInHook)
            return true;

        try
        {
            if (InputManager.StaticAddressPointers.pInstance != null
                && InputManager.MemberFunctionPointers.GetInputStatus != null)
            {
                var input = InputManager.Instance();
                if (input != null)
                {
                    if (input->GetInputStatus(InputCode.MOVE_FORE)
                        || input->GetInputStatus(InputCode.MOVE_BACK)
                        || input->GetInputStatus(InputCode.MOVE_LEFT)
                        || input->GetInputStatus(InputCode.MOVE_RIGHT)
                        || input->GetInputStatus(InputCode.MOVE_STRIFE_L)
                        || input->GetInputStatus(InputCode.MOVE_STRIFE_R))
                    {
                        return true;
                    }
                }
            }

            if (InputManager.StaticAddressPointers.pGetMouseButtonHoldState != null)
            {
                var mouse = *InputManager.StaticAddressPointers.pGetMouseButtonHoldState;
                if ((mouse & (InputManager.MouseButtonHoldState.Left | InputManager.MouseButtonHoldState.Right))
                    == (InputManager.MouseButtonHoldState.Left | InputManager.MouseButtonHoldState.Right))
                {
                    return true;
                }
            }
        }
        catch (InvalidOperationException)
        {
            // 原生输入管理器不可用时零异常降级为 false，不再回退 IKeyState 键盘轮询。
        }

        return false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        Stop();
        _disposed = true;
        if (_rmiWalkHook is not null)
        {
            _rmiWalkHook.Dispose();
            _rmiWalkHook = null;
        }
    }

    private void ClearOverrideState()
    {
        _overrideActive = false;
        _desiredDirection = null;
        _desiredDestination = null;
        _smoothedWorldDir = Vector2.Zero;
        _hasSmoothedWorldDir = false;
        _userManualInputInHook = false;
    }

    private void ActivateMovementControl()
    {
        if (!EnsureRmiWalkHook())
        {
            ClearOverrideState();
            return;
        }

        _overrideActive = true;
        if (_rmiWalkHook is { IsEnabled: false })
            _rmiWalkHook.Enable();
    }

    private bool EnsureRmiWalkHook()
    {
        if (_rmiWalkHook is not null)
            return true;
        if (_rmiWalkAttempted)
            return false;

        _rmiWalkAttempted = true;
        try
        {
            var hook = interop.HookFromSignature<RmiWalkDelegate>(RmiWalkSignature, OnRmiWalk);
            if (!NativeCaptureMemory.IsExecutable(hook.Address))
            {
                hook.Dispose();
                return false;
            }
            _rmiWalkHook = hook;
            return true;
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"MemApiMovement RMIWalk hook unavailable: {ex.Message}");
            return false;
        }
    }

    private void OnRmiWalk(
        void* self,
        float* sumLeft,
        float* sumForward,
        float* sumTurnLeft,
        byte* haveBackwardOrStrafe,
        byte* a6,
        byte bAdditiveUnk)
    {
        var hook = _rmiWalkHook;
        if (hook is null)
            return;

        hook.Original(self, sumLeft, sumForward, sumTurnLeft, haveBackwardOrStrafe, a6, bAdditiveUnk);

        if (!_overrideActive || bAdditiveUnk != 0 || sumLeft == null || sumForward == null || sumTurnLeft == null)
            return;

        // 仅在主移动结算通道（bAdditiveUnk == 0）注入移动，优先尊重原始手动输入。
        var userInput = MathF.Abs(*sumLeft) > 0.01f || MathF.Abs(*sumForward) > 0.01f || MathF.Abs(*sumTurnLeft) > 0.01f;
        _userManualInputInHook = userInput;
        if (userInput)
            return;

        Vector3? dir = _desiredDirection;
        if (_desiredDestination is { } dest)
        {
            var player = objectTable.LocalPlayer;
            if (player is null)
            {
                // Detour 内仅清状态，不在回调栈内调用 Stop() / Disable() 卸载自身 Hook。
                ClearOverrideState();
                return;
            }

            var delta = new Vector3(dest.X - player.Position.X, 0f, dest.Z - player.Position.Z);
            if (delta.LengthSquared() <= _arrivalToleranceYalms * _arrivalToleranceYalms)
            {
                // 到达容差后仅清状态，Hook 禁用延后至主线程外部 Stop() / Dispose()。
                ClearOverrideState();
                return;
            }

            dir = Vector3.Normalize(delta);
            _desiredDirection = dir;
        }

        if (dir is not { } worldDir)
            return;

        var rawXZ = new Vector2(worldDir.X, worldDir.Z);
        var rawLenSq = rawXZ.LengthSquared();
        if (!float.IsFinite(rawLenSq) || rawLenSq < 1e-6f)
            return;

        var unitXZ = rawXZ / MathF.Sqrt(rawLenSq);
        var smoothedXZ = SmoothHorizontalDirection(_smoothedWorldDir, _hasSmoothedWorldDir, unitXZ, out _);
        _smoothedWorldDir = smoothedXZ;
        _hasSmoothedWorldDir = true;

        if (!TryComputeCameraRelativeInput(new Vector3(smoothedXZ.X, 0f, smoothedXZ.Y), out var left, out var forward))
            return;

        // 无论 Standard/Legacy 模式均按相机水平前/左轴精确投影世界方向，避免盲目 SetRotation + forward=1；
        // 清零 haveBackwardOrStrafe 防止 Standard 模式将侧移/后退钳制为 2.4y/s 降速。
        *sumLeft = left;
        *sumForward = forward;
        *sumTurnLeft = 0f;
        if (haveBackwardOrStrafe != null)
            *haveBackwardOrStrafe = 0;
    }

    /// <summary>
    /// 对注入的水平单位方向施加轻度平滑与微抖死区：微小偏移（&lt; ~1.5°）保持原向防贴墙抽搐，
    /// 急转或避险（&gt; 45°）立即吸附不拖泥带水。
    /// </summary>
    internal static Vector2 SmoothHorizontalDirection(
        Vector2 currentSmoothed,
        bool hasSmoothed,
        Vector2 targetUnitDir,
        out bool snapped)
    {
        if (!hasSmoothed || currentSmoothed.LengthSquared() < 1e-6f)
        {
            snapped = true;
            return targetUnitDir;
        }

        var dot = Math.Clamp(Vector2.Dot(currentSmoothed, targetUnitDir), -1f, 1f);
        if (dot < DirectionSnapCos)
        {
            snapped = true;
            return targetUnitDir;
        }

        snapped = false;
        if (dot >= DirectionDeadbandCos)
            return currentSmoothed;

        var blended = Vector2.Lerp(currentSmoothed, targetUnitDir, DirectionBlendAlpha);
        var lenSq = blended.LengthSquared();
        return lenSq > 1e-6f ? blended / MathF.Sqrt(lenSq) : targetUnitDir;
    }

    private bool TryComputeCameraRelativeInput(Vector3 worldDir, out float sumLeft, out float sumForward)
    {
        sumLeft = 0f;
        sumForward = 0f;

        try
        {
            if (Control.StaticAddressPointers.pInstance == null)
                return false;
            var cameraManager = CameraManager.Instance();
            var camera = cameraManager != null ? cameraManager->GetActiveCamera() : null;
            if (camera == null)
                return false;

            var view = (Matrix4x4)camera->SceneCamera.ViewMatrix;
            // 视图矩阵右轴为 (M11, M31)，前轴（相机视线水平投影）为 (-M13, -M33)。
            var camForward = new Vector2(-view.M13, -view.M33);
            if (camForward.LengthSquared() < 1e-6f)
                return false;
            camForward = Vector2.Normalize(camForward);
            // 水平左向量（面向 camForward 时向左旋转 90 度）。
            var camLeft = new Vector2(camForward.Y, -camForward.X);

            var target = new Vector2(worldDir.X, worldDir.Z);
            var len = target.Length();
            if (len < 1e-6f)
                return false;
            target /= len;

            sumForward = Math.Clamp(Vector2.Dot(target, camForward), -1f, 1f);
            sumLeft = Math.Clamp(Vector2.Dot(target, camLeft), -1f, 1f);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
