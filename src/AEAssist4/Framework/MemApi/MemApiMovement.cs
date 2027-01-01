using AEAssist4.Framework.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Mechanics;
using Dalamud.Game.Config;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using Dalamud.Utility.Signatures;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using NativeFramework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;

namespace AEAssist4.Framework.MemApi;

/// <summary>
/// 角色原生 <c>RMIWalk</c> 移动结算 Hook 适配器（无 WASD 轮询、无 <c>/automove</c> 兜底；
/// <see cref="TrySetPosition"/> 仅限用户显式开启副本流程 SetPos 模式时经运动仲裁器调用；
/// 默认不激活、不启用 Hook，启用后按游戏移动模式投影到 <c>sumLeft/sumForward</c> 并清零 <c>haveBackwardOrStrafe</c>，
/// 外部 <see cref="Stop"/> 时禁用 Hook，不在 Detour 栈内自禁）。
/// </summary>
[Service(typeof(IMemApiMovement))]
[SuppressMessage("AEAssist4", "AEAS0010",
    Justification = "RMIWalk hook executes on the game main thread; no background threads or blocking waits are used.")]
internal sealed unsafe class MemApiMovement(
    IGameInteropProvider interop,
    IObjectTable objectTable,
    IGameConfig gameConfig,
    IFramework? framework = null,
    IDataManager? dataManager = null,
    ICondition? condition = null) : IMemApiMovement, IDisposable
{
    internal enum MovementBasis : byte { Unavailable, Character, Camera }

    // FFXIV 角色基础移动速度常量（yalms/s）。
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

    [return: MarshalAs(UnmanagedType.I1)]
    internal delegate bool WalkInputEnabled(nint controller);

    [Signature("E8 ?? ?? ?? ?? 84 C0 75 10 38 43 3C", Fallibility = Fallibility.Fallible)]
    private nint InputEnabled1Address { get; set; }

    [Signature("E8 ?? ?? ?? ?? 84 C0 75 03 88 47 3F", Fallibility = Fallibility.Fallible)]
    private nint InputEnabled2Address { get; set; }

    private readonly MovementControlLock _controlLock = new(dataManager, condition);
    private WalkInputEnabled? _inputEnabled1;
    private WalkInputEnabled? _inputEnabled2;
    private Hook<RmiWalkDelegate>? _rmiWalkHook;
    private bool _rmiWalkAttempted;
    private volatile bool _overrideActive;
    private volatile bool _castMovementLockActive;
    private MovementBasis _movementBasis;
    private volatile bool _userManualInputInHook;
    private Vector3? _desiredDirection;
    private Vector3? _desiredDestination;
    private Vector2 _smoothedWorldDir;
    private bool _hasSmoothedWorldDir;
    private float _arrivalToleranceYalms = 0.3f;
    private volatile bool _disposed;

    // 水平方向平滑阈值：小于 ~1.5° 视为墙体微抖直接忽略，大于 45° 立即吸附以保证闪避与急转响应。
    private const float DirectionDeadbandCos = 0.99965f;
    private const float DirectionSnapCos = 0.70710678f;
    private const float DirectionBlendAlpha = 0.35f;

    // 手柄移动摇杆检测常量：InputData.GetAxisInput(3/4) 返回 [-100, 100] 的标定移动轴（已适配摇杆互换设置）。
    internal const float GamepadStickDeadzone = 0.18f;
    // 读条前移动门控使用更低死区（10%），覆盖游戏较低摇杆死区下即可打断读条的轻微推杆。
    internal const float CastGateGamepadStickDeadzone = 0.10f;
    private const float GamepadAxisScale = 100f;
    private const int MovementStickAxisX = 3;
    private const int MovementStickAxisY = 4;

    public bool IsOverrideActive => _overrideActive;

    public bool IsCastMovementLockActive => _castMovementLockActive;

    public bool IsMovementLocked() => _controlLock.IsLocked(objectTable.LocalPlayer);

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
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 离线或无游戏进程时零异常降级。
        }
    }

    public bool TrySetPosition(Vector3 worldPosition)
    {
        if (_disposed
            || !float.IsFinite(worldPosition.X)
            || !float.IsFinite(worldPosition.Y)
            || !float.IsFinite(worldPosition.Z))
        {
            return false;
        }

        if (framework is not null && !framework.IsInFrameworkUpdateThread)
            return false;

        var player = objectTable.LocalPlayer;
        if (player is null || player.Address == 0 || player.IsDead)
            return false;

        if (IsMovementLocked())
            return false;

        if (GameObject.MemberFunctionPointers.SetPosition == null)
            return false;

        // 先停止原生 RMIWalk 覆盖，避免传送落地后残留步行向量继续推跑角色。
        Stop();

        try
        {
            ((Character*)player.Address)->SetPosition(worldPosition.X, worldPosition.Y, worldPosition.Z);
            return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 离线或无游戏进程时零异常降级。
            return false;
        }
    }

    public void Stop()
    {
        ClearOverrideState();

        // Hook 禁用统一在主线程外部执行，绝不在 OnRmiWalk Detour 栈内自禁；
        // 读条移动锁生效期间保留 Hook 以继续拦截移动输入，仅清除自动移动接管态。
        if (!_castMovementLockActive
            && (framework is null || framework.IsInFrameworkUpdateThread)
            && Volatile.Read(ref _rmiWalkHook) is { IsEnabled: true } hook)
        {
            hook.Disable();
        }
    }

    public void SetCastMovementLock(bool active)
    {
        if (_disposed)
            return;
        if (_castMovementLockActive == active)
            return;

        if (active)
        {
            if (!EnsureRmiWalkHook())
                return;
            _castMovementLockActive = true;
            if (Volatile.Read(ref _rmiWalkHook) is { IsEnabled: false } enableHook)
                enableHook.Enable();
            return;
        }

        _castMovementLockActive = false;
        if (!_overrideActive
            && (framework is null || framework.IsInFrameworkUpdateThread)
            && Volatile.Read(ref _rmiWalkHook) is { IsEnabled: true } disableHook)
        {
            disableHook.Disable();
        }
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
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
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
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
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
        => IsManualInputActiveCore(GamepadStickDeadzone, includeJump: false);

    public bool IsManualCastInterruptInputActive()
        => IsManualInputActiveCore(CastGateGamepadStickDeadzone, includeJump: true);

    private bool IsManualInputActiveCore(float gamepadDeadzone, bool includeJump)
    {
        if (_userManualInputInHook)
            return true;

        try
        {
            if (InputManager.MemberFunctionPointers.IsAutoRunning != null
                && InputManager.IsAutoRunning())
            {
                return true;
            }

            if (InputManager.StaticAddressPointers.pInstance != null)
            {
                var input = InputManager.Instance();
                if (input != null
                    && InputManager.MemberFunctionPointers.GetInputStatus != null
                    && (input->GetInputStatus(InputCode.MOVE_FORE)
                        || input->GetInputStatus(InputCode.MOVE_BACK)
                        || input->GetInputStatus(InputCode.MOVE_LEFT)
                        || input->GetInputStatus(InputCode.MOVE_RIGHT)
                        || input->GetInputStatus(InputCode.MOVE_STRIFE_L)
                        || input->GetInputStatus(InputCode.MOVE_STRIFE_R)))
                {
                    return true;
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

            if (IsGamepadMovementActive(gamepadDeadzone, includeJump))
                return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 原生输入管理器不可用时零异常降级为 false，不再回退 IKeyState 键盘轮询。
        }

        return false;
    }

    /// <summary>
    /// 判定手柄移动摇杆原始轴值（FFXIV <c>InputData.GetAxisInput(3/4)</c> 与 <c>GamepadInputData.LeftStickX/Y</c> 标定范围 [-100, 100]）
    /// 的径向模长是否严格超过死区阈值。
    /// </summary>
    internal static bool IsGamepadStickActive(int rawAxisX, int rawAxisY, float deadzone = GamepadStickDeadzone) =>
        IsNormalizedStickActive(rawAxisX / GamepadAxisScale, rawAxisY / GamepadAxisScale, deadzone);

    /// <summary>
    /// 判定归一化二维摇杆向量（各轴 [-1, 1]）的径向模长是否严格超过死区阈值；非有限值安全返回 false。
    /// </summary>
    internal static bool IsNormalizedStickActive(float normalizedX, float normalizedY, float deadzone = GamepadStickDeadzone)
    {
        if (!float.IsFinite(normalizedX) || !float.IsFinite(normalizedY))
            return false;

        var threshold = float.IsFinite(deadzone) ? Math.Clamp(deadzone, 0f, 1f) : GamepadStickDeadzone;
        var magSq = (normalizedX * normalizedX) + (normalizedY * normalizedY);
        return float.IsFinite(magSq) && magSq > threshold * threshold;
    }

    private static bool IsGamepadMovementActive(float deadzone = GamepadStickDeadzone, bool includeJump = false)
    {
        if (NativeFramework.StaticAddressPointers.ppInstance != null
            && NativeFramework.MemberFunctionPointers.GetUIModule != null)
        {
            var uiInput = UIInputData.Instance();
            if (uiInput != null)
            {
                if (includeJump
                    && InputData.MemberFunctionPointers.IsInputIdDown != null
                    && (uiInput->IsInputIdDown(InputId.JUMP)
                        || uiInput->IsInputIdDown(InputId.PAD_JUMPANDCANCELCAST)))
                {
                    return true;
                }

                if (InputData.MemberFunctionPointers.GetAxisInput != null)
                {
                    return IsGamepadStickActive(
                        uiInput->GetAxisInput(MovementStickAxisX),
                        uiInput->GetAxisInput(MovementStickAxisY),
                        deadzone);
                }

                return IsGamepadStickActive(
                    uiInput->GamepadInputs.LeftStickX,
                    uiInput->GamepadInputs.LeftStickY,
                    deadzone);
            }
        }

        if (InputDeviceManager.StaticAddressPointers.ppInstance != null)
        {
            var deviceManager = InputDeviceManager.Instance();
            var pad = deviceManager != null ? deviceManager->PadDevice : null;
            if (pad != null && pad->Settings.PadAvailable)
            {
                return IsGamepadStickActive(
                    pad->GamepadInputData.LeftStickX,
                    pad->GamepadInputData.LeftStickY,
                    deadzone);
            }
        }

        return false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _castMovementLockActive = false;
        ClearOverrideState();
        Interlocked.Exchange(ref _rmiWalkHook, null)?.Dispose();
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
        // UiControl 随键鼠/手柄配置切换。在框架线程发出移动请求时读取，避免在原生回调中查询配置。
        _movementBasis = ReadMovementBasis(gameConfig);
        if (_movementBasis == MovementBasis.Unavailable)
        {
            Stop();
            return;
        }

        if (!EnsureRmiWalkHook())
        {
            ClearOverrideState();
            return;
        }

        _overrideActive = true;
        if (Volatile.Read(ref _rmiWalkHook) is { IsEnabled: false } hook)
            hook.Enable();
    }

    private bool EnsureRmiWalkHook()
    {
        if (Volatile.Read(ref _rmiWalkHook) is not null)
            return true;
        if (_rmiWalkAttempted)
            return false;

        _rmiWalkAttempted = true;
        try
        {
            interop.InitializeFromAttributes(this);
            if (!NativeCaptureMemory.IsExecutable(InputEnabled1Address)
                || !NativeCaptureMemory.IsExecutable(InputEnabled2Address)
                || InputEnabled1Address == InputEnabled2Address)
            {
                CoreLogger.Warning("MemApiMovement disabled: walk input checks unavailable.");
                return false;
            }

            _inputEnabled1 = Marshal.GetDelegateForFunctionPointer<WalkInputEnabled>(InputEnabled1Address);
            _inputEnabled2 = Marshal.GetDelegateForFunctionPointer<WalkInputEnabled>(InputEnabled2Address);
            var hook = interop.HookFromSignature<RmiWalkDelegate>(RmiWalkSignature, OnRmiWalk);
            if (!NativeCaptureMemory.IsExecutable(hook.Address))
            {
                hook.Dispose();
                return false;
            }
            Volatile.Write(ref _rmiWalkHook, hook);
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
        var hook = Volatile.Read(ref _rmiWalkHook);
        if (hook is null)
            return;

        hook.Original(self, sumLeft, sumForward, sumTurnLeft, haveBackwardOrStrafe, a6, bAdditiveUnk);

        if ((framework is not null && !framework.IsInFrameworkUpdateThread) || bAdditiveUnk != 0)
            return;

        // 读条期间禁止移动锁：在 RMIWalk 统一入口清零键盘、鼠标双键、自动奔跑与手柄摇杆的水平位移，
        // 保留视角转向（sumTurnLeft），跳跃与取消读条不受此钩子限制。
        if (_castMovementLockActive)
        {
            if (sumLeft != null && sumForward != null)
            {
                var strafe = haveBackwardOrStrafe != null ? *haveBackwardOrStrafe : (byte)0;
                ApplyCastMovementLock(ref *sumLeft, ref *sumForward, ref strafe);
                if (haveBackwardOrStrafe != null)
                    *haveBackwardOrStrafe = strafe;
            }
            ClearOverrideState();
            return;
        }

        if (!_overrideActive)
            return;

        // A skipped native input sample must never inherit an automated direction.
        var player = objectTable.LocalPlayer;
        if (player is null || sumLeft == null || sumForward == null || sumTurnLeft == null)
        {
            ClearOverrideState();
            return;
        }

        if (!CanOverrideWalkInput((nint)self, player.Address, _inputEnabled1, _inputEnabled2,
                *sumLeft, *sumForward, *sumTurnLeft, out var manual))
        {
            ClearOverrideState();
            _userManualInputInHook = manual;
            return;
        }

        Vector3? dir = _desiredDirection;
        if (_desiredDestination is { } dest)
        {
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
        {
            ClearOverrideState();
            return;
        }

        var rawXZ = new Vector2(worldDir.X, worldDir.Z);
        var rawLenSq = rawXZ.LengthSquared();
        if (!float.IsFinite(rawLenSq) || rawLenSq < 1e-6f)
        {
            ClearOverrideState();
            return;
        }

        var unitXZ = rawXZ / MathF.Sqrt(rawLenSq);
        var smoothedXZ = SmoothHorizontalDirection(_smoothedWorldDir, _hasSmoothedWorldDir, unitXZ, out _);
        _smoothedWorldDir = smoothedXZ;
        _hasSmoothedWorldDir = true;

        if (!TryComputeMovementInput(new Vector3(smoothedXZ.X, 0f, smoothedXZ.Y), out var left, out var forward))
        {
            ClearOverrideState();
            return;
        }

        // 清零 haveBackwardOrStrafe 防止 Standard 模式将侧移/后退钳制为 2.4y/s 降速。
        *sumLeft = left;
        *sumForward = forward;
        *sumTurnLeft = 0f;
        if (haveBackwardOrStrafe != null)
            *haveBackwardOrStrafe = 0;
    }

    /// <summary>在读条禁止移动期间清零 <c>RMIWalk</c> 水平移动分量，保留视角转向。</summary>
    internal static void ApplyCastMovementLock(ref float sumLeft, ref float sumForward, ref byte haveBackwardOrStrafe)
    {
        sumLeft = 0f;
        sumForward = 0f;
        haveBackwardOrStrafe = 0;
    }

    internal static bool CanOverrideWalkInput(
        nint controller, nint player, WalkInputEnabled? first, WalkInputEnabled? second,
        float left, float forward, float turn, out bool manual)
    {
        manual = false;
        if (controller == 0 || player == 0 || first is null || second is null
            || !float.IsFinite(left) || !float.IsFinite(forward) || !float.IsFinite(turn)
            || !first(controller) || !second(controller))
            return false;

        manual = IsHookManualInputActive(left, forward, turn);
        return !manual;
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

    /// <summary>
    /// 统一判定 <c>RMIWalk</c> 原始结算输出是否属于有效人工移动/转向输入；
    /// 使用与手柄摇杆检测一致的径向死区（<see cref="GamepadStickDeadzone"/>），避免微漂移引发反复抢占。
    /// </summary>
    internal static bool IsHookManualInputActive(
        float sumLeft,
        float sumForward,
        float sumTurnLeft,
        float deadzone = GamepadStickDeadzone)
    {
        if (!float.IsFinite(sumLeft) || !float.IsFinite(sumForward) || !float.IsFinite(sumTurnLeft))
            return false;

        var threshold = float.IsFinite(deadzone) ? Math.Clamp(deadzone, 0f, 1f) : GamepadStickDeadzone;
        var moveMagSq = (sumLeft * sumLeft) + (sumForward * sumForward);
        return (float.IsFinite(moveMagSq) && moveMagSq > threshold * threshold)
            || MathF.Abs(sumTurnLeft) > threshold;
    }

    internal static MovementBasis ReadMovementBasis(IGameConfig config)
    {
        try
        {
            if (config.TryGet(UiControlOption.MoveMode, out uint mode))
            {
                return mode switch
                {
                    0 => MovementBasis.Character, // 标准
                    1 => MovementBasis.Camera,    // 传统
                    _ => MovementBasis.Unavailable,
                };
            }
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 读图或卸载时配置可能暂不可用。下次请求重新读取，不沿用旧模式。
        }

        return MovementBasis.Unavailable;
    }

    private bool TryComputeMovementInput(Vector3 worldDir, out float sumLeft, out float sumForward)
    {
        sumLeft = 0f;
        sumForward = 0f;

        try
        {
            // 标准模式按角色当前朝向解释轴值，施法自动面向等操作会改变该朝向。
            // 每次结算时读取，避免强制转身干扰凝视或玩家操作。
            if (_movementBasis == MovementBasis.Character)
            {
                var player = objectTable.LocalPlayer;
                return player is not null && TryProjectWorldDirectionToCharacter(
                    player.Rotation, worldDir, out sumLeft, out sumForward);
            }

            if (_movementBasis != MovementBasis.Camera || Control.StaticAddressPointers.pInstance == null)
                return false;
            var cameraManager = CameraManager.Instance();
            var camera = cameraManager != null ? cameraManager->GetActiveCamera() : null;
            if (camera == null)
                return false;

            var view = (Matrix4x4)camera->SceneCamera.ViewMatrix;
            return TryProjectWorldDirectionToCamera(in view, worldDir, out sumLeft, out sumForward);
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    internal static bool TryProjectWorldDirectionToCharacter(
        float rotation, Vector3 worldDir, out float sumLeft, out float sumForward)
    {
        sumLeft = sumForward = 0f;
        return float.IsFinite(rotation) && TryProjectToAxes(
            MechanicsMath.DirectionFromFacing(rotation), worldDir, out sumLeft, out sumForward);
    }

    /// <summary>
    /// 经相机视图矩阵水平右轴 <c>(M11, M31)</c> 构造正交水平前/左基底并投影世界方向，
    /// 在近垂直俯视角（前向量水平分量趋零）下依然保持数值稳定；仅在右轴退化时回退前向列。
    /// </summary>
    internal static bool TryProjectWorldDirectionToCamera(
        in Matrix4x4 view,
        Vector3 worldDir,
        out float sumLeft,
        out float sumForward)
    {
        sumLeft = 0f;
        sumForward = 0f;

        Vector2 camForward;
        var camRight = new Vector2(view.M11, view.M31);
        var rightLenSq = camRight.LengthSquared();
        if (float.IsFinite(rightLenSq) && rightLenSq >= 1e-6f)
        {
            camRight /= MathF.Sqrt(rightLenSq);
            // FFXIV 右手系 (+X 东, +Y 上, +Z 南)：Up(0,1,0) × Right(rx,0,rz) = (rz, 0, -rx)。
            camForward = new Vector2(camRight.Y, -camRight.X);
        }
        else
        {
            camForward = new Vector2(-view.M13, -view.M33);
            var fwdLenSq = camForward.LengthSquared();
            if (!float.IsFinite(fwdLenSq) || fwdLenSq < 1e-6f)
                return false;
            camForward /= MathF.Sqrt(fwdLenSq);
        }

        return TryProjectToAxes(camForward, worldDir, out sumLeft, out sumForward);
    }

    private static bool TryProjectToAxes(
        Vector2 forward, Vector3 worldDir, out float sumLeft, out float sumForward)
    {
        sumLeft = sumForward = 0f;
        var target = new Vector2(worldDir.X, worldDir.Z);
        var lenSq = target.LengthSquared();
        if (!float.IsFinite(lenSq) || lenSq < 1e-6f)
            return false;
        target /= MathF.Sqrt(lenSq);

        var left = new Vector2(forward.Y, -forward.X);
        sumForward = Math.Clamp(Vector2.Dot(target, forward), -1f, 1f);
        sumLeft = Math.Clamp(Vector2.Dot(target, left), -1f, 1f);
        return true;
    }
}
