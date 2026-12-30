using System.Numerics;

namespace AEAssist4.Framework.MemApi;

/// <summary>角色原生移动控制（RMIWalk）、运动状态读取与显式副本流程 SetPos 传送 MemApi 接口（默认不抢占直至显式启用）。</summary>
public interface IMemApiMovement
{
    /// <summary>当前本地移动控制器是否处于接管激活状态（默认 false，未显式启用不抢占输入）。</summary>
    bool IsOverrideActive { get; }

    /// <summary>当前本地期望移动方向（世界坐标水平单位向量）；未激活时为 null。</summary>
    Vector3? DesiredDirection { get; }

    /// <summary>当前本地期望目标点（世界坐标）；未设置目标点或未激活时为 null。</summary>
    Vector3? DesiredDestination { get; }

    /// <summary>启用移动控制并沿指定世界方向向量（XZ 平面）持续移动；零向量等价于停止。</summary>
    void MoveInDirection(Vector3 worldDirection);

    /// <summary>启用移动控制并向指定世界目标点直线移动，到达容差内清除接管状态。</summary>
    void MoveTowards(Vector3 worldDestination, float arrivalToleranceYalms = 0.3f);

    /// <summary>原地设置角色面向弧度（归一化至 [0, 2π)），不干扰移动输入。</summary>
    void SetFacing(float radians);

    /// <summary>立即停止本地移动控制并禁用 RMIWalk Hook（应在主线程外部调用，不在 Detour 内调用）。</summary>
    void Stop();

    /// <summary>触发一次合法跳跃动作（通用动作 Jump）；成功发起返回 true。</summary>
    bool TryJump();

    /// <summary>读取玩家当前水平移动速度（yalms/s）；不可读时返回 null。</summary>
    float? GetMovementSpeed();

    /// <summary>仅经原生 <c>RMIWalk</c> 原始输入与 <c>InputManager</c> 检测玩家当前是否手动移动（用于抢占仲裁）。</summary>
    bool IsManualMovementActive();

    /// <summary>检测玩家当前是否存在会打断读条的键盘/鼠标/手柄移动或跳跃输入（使用更灵敏的读条门控死区）。</summary>
    bool IsManualCastInterruptInputActive() => IsManualMovementActive();

    /// <summary>当前是否处于读条期间禁止移动锁定状态（供移动检测区分被屏蔽的误触输入）。</summary>
    bool IsCastMovementLockActive => false;

    /// <summary>设置读条期间禁止移动锁状态（主线程调用；启用时在 <c>RMIWalk</c> 中屏蔽键盘与手柄水平位移，不屏蔽视角转向与跳跃）。</summary>
    void SetCastMovementLock(bool active) { }

    /// <summary>True while the game owns movement or the live control state is unreadable.</summary>
    bool IsMovementLocked() => false;

    /// <summary>
    /// 将本地玩家坐标直接设至指定世界位置（仅限用户显式开启副本流程 SetPos 模式时经运动仲裁器调用）；
    /// 非主线程、坐标非法、角色死亡、移动被锁或原生函数不可用时安全返回 false。
    /// </summary>
    bool TrySetPosition(Vector3 worldPosition) => false;
}
