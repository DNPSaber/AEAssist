namespace AEAssist4.Framework.MemApi;

/// <summary>玩家位移、跨区与占用状态位标志（零分配只读枚举，由 <see cref="IMemApiAura.ReadLocomotionFlags"/> 返回）。</summary>
[Flags]
public enum PlayerLocomotionFlags : byte
{
    /// <summary>无特殊位移或占用状态。</summary>
    None = 0,
    /// <summary>玩家处于跳板或特殊强制腾空态（ConditionFlag.Jumping61）；为兼容既有调用方，普通跳跃也会同步置位 <see cref="IsJumping"/>。</summary>
    IsSpecialJumping = 1 << 0,
    /// <summary>向后兼容综合跳跃位（普通跳跃或跳板特殊腾空均置位）。</summary>
    IsJumping = IsSpecialJumping,
    /// <summary>玩家处于区域切换/读图态（ConditionFlag.BetweenAreas / BetweenAreas51）。</summary>
    IsBetweenAreas = 1 << 1,
    /// <summary>玩家被游戏事件、过场、骑乘等状态占用（对应 <see cref="IMemApiAura.IsPlayerOccupied"/>）。</summary>
    IsOccupied = 1 << 2,
    /// <summary>玩家处于普通起跳态（ConditionFlag.Jumping），单独置位时不触发跳板滞空锁。</summary>
    IsNormalJumping = 1 << 3,
    /// <summary>普通跳跃与跳板特殊腾空同时置位时的消歧位，保证 <see cref="PlayerLocomotionFlagsExtensions.HasSpecialJumping"/> 四态完全可逆。</summary>
    IsForcedAirborne = 1 << 4
}

/// <summary><see cref="PlayerLocomotionFlags"/> 位标志便捷判定扩展。</summary>
public static class PlayerLocomotionFlagsExtensions
{
    /// <summary>是否处于跳板或特殊强制腾空态（<c>ConditionFlag.Jumping61</c>，严格排除纯普通起跳）。</summary>
    public static bool HasSpecialJumping(this PlayerLocomotionFlags flags) =>
        (flags & PlayerLocomotionFlags.IsForcedAirborne) != 0
        || ((flags & PlayerLocomotionFlags.IsSpecialJumping) != 0 && (flags & PlayerLocomotionFlags.IsNormalJumping) == 0);

    /// <summary>是否处于任意跳跃态（普通跳跃或跳板特殊腾空）。</summary>
    public static bool IsAnyJumping(this PlayerLocomotionFlags flags) =>
        (flags & (PlayerLocomotionFlags.IsJumping | PlayerLocomotionFlags.IsNormalJumping | PlayerLocomotionFlags.IsForcedAirborne)) != 0;
}

// 战斗/区域状态 MemApi 接口。
// 本接口仅暴露非帧内的全局环境标量（IsInCombat / IsBetweenAreas / IsPlayerOccupied / ReadLocomotionFlags）。
// 状态与 Aura 的详细查询统一走每帧的 StatusSnapshot 与 FrameQuery（见 MemApi/AGENTS.md 的"环境面"一节）。
public interface IMemApiAura
{
    /// <summary>是否处于战斗状态</summary>
    bool IsInCombat();
    /// <summary>是否处于区域切换（读图）状态</summary>
    bool IsBetweenAreas();
    /// <summary>
    /// 玩家是否被游戏状态占住、此刻不该提交动作（骑乘 / 过场 / 任务事件 / 潜水 / 游泳 / 镶嵌 …）。
    /// <para>与 <see cref="IsBetweenAreas"/> 分开：读图是宿主单独报的一位事实（`ACR state:` 那行里它自己一位），
    /// 这个方法覆盖的是其余那些"游戏不会执行我们请求的动作、甚至会把我们带到一个不想要的状态里去"的情形
    /// ——骑乘时用动作**会下坐骑**。</para>
    /// </summary>
    bool IsPlayerOccupied();
    /// <summary>是否处于任务对话或过场动画中（不含骑乘/游泳等占用状态）。</summary>
    bool IsInQuestEventOrCutscene() => false;
    /// <summary>读取玩家当前的跳跃/读图/占用复合状态标志；来源不可用或未覆写时返回 <see cref="PlayerLocomotionFlags.None"/>。</summary>
    PlayerLocomotionFlags ReadLocomotionFlags() => PlayerLocomotionFlags.None;
    /// <summary>玩家当前是否持有会替换常规技能栏或阻断默认循环施法的变身/角色扮演状态。</summary>
    bool HasActionReplacingTransformation() => false;
}
