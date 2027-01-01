namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>宿主开放给 ACR 自绘面板双向同步的全局战斗开关白名单。</summary>
public enum HostCombatToggle : byte
{
    /// <summary>启用自动爆发。</summary>
    Burst = 0,
    /// <summary>启用进攻性 AoE。</summary>
    Aoe = 1,
    /// <summary>启用自动打断读条。</summary>
    AutoInterrupt = 2,
    /// <summary>启用自动减伤。</summary>
    AutoMitigation = 3,
    /// <summary>启用自动爆发药。</summary>
    AutoPotion = 4,
    /// <summary>启用副本道中保留爆发。</summary>
    DungeonSaveBurst = 5,
    /// <summary>启用远敏自动速行。</summary>
    AutoPeloton = 6,
}

/// <summary>宿主全局战斗开关当前被临时限制的原因掩码。</summary>
[Flags]
public enum HostToggleRestriction : byte
{
    /// <summary>无限制。</summary>
    None = 0,
    /// <summary>受时间轴静态禁区或脚本暂缓限制。</summary>
    Timeline = 1 << 0,
    /// <summary>受命名命令限时爆发抑制限制。</summary>
    CommandSuppression = 1 << 1,
    /// <summary>受前置依赖开关关闭或受限影响（如自动爆发药依赖爆发）。</summary>
    DependencyDisabled = 1 << 2,
}

/// <summary>宿主全局战斗开关的只读状态快照（区分玩家偏好与当前生效状态）。</summary>
public readonly record struct HostToggleState(
    bool Setting,
    bool Effective,
    HostToggleRestriction Restrictions)
{
    /// <summary>当前是否存在任何临时限制或依赖受限。</summary>
    public bool IsRestricted => Restrictions != HostToggleRestriction.None;
}

/// <summary>宿主副本战斗模式的只读状态快照。</summary>
public readonly record struct HostDutyModeState(
    CombatDutyMode Mode,
    bool EffectiveIsHighEnd);

/// <summary>宿主战斗循环运行态只读摘要。</summary>
public readonly record struct HostCombatRunState(
    bool IsEnabled,
    bool IsPaused,
    bool IsStopped);

/// <summary>自绘面板请求修改宿主全局设置的结果分类。</summary>
public enum HostSettingWriteOutcome : byte
{
    /// <summary>已接受并同步（值未变时幂等返回）。</summary>
    Accepted = 0,
    /// <summary>请求的开关项不受支持。</summary>
    Unsupported = 1,
    /// <summary>调用脱离当前绘制作用域或会话已失效/被替换。</summary>
    SessionInactive = 2,
    /// <summary>传入的设置值非法。</summary>
    InvalidValue = 3,
    /// <summary>宿主未接入该能力。</summary>
    Unavailable = 4,
    /// <summary>同一次绘制内对同一设置项反复翻转写入。</summary>
    RateLimited = 5,
}

/// <summary>自绘面板请求修改宿主全局设置的纯值结果。</summary>
public readonly record struct HostSettingWriteResult(HostSettingWriteOutcome Outcome)
{
    /// <summary>是否已成功接受。</summary>
    public bool Accepted => Outcome == HostSettingWriteOutcome.Accepted;
}

/// <summary>
/// 宿主提供给 ACR 自绘面板的受控全局战斗开关与副本模式双向同步门面；
/// 仅在当次 <c>Draw</c> 调用内有效，切勿跨帧或静态缓存。
/// </summary>
public interface IHostCombatControls
{
    /// <summary>当前调用作用域内是否可用。</summary>
    bool IsAvailable { get; }
    /// <summary>宿主当前战斗循环运行态摘要（循环暂停或停手时仍可读取）。</summary>
    HostCombatRunState RunState { get; }
    /// <summary>请求设置循环总启用状态；未接入时默认不可用。</summary>
    HostSettingWriteResult SetEnabled(bool enabled) => new(HostSettingWriteOutcome.Unavailable);
    /// <summary>请求设置循环暂停状态；恢复时保留时间轴与外部限制。</summary>
    HostSettingWriteResult SetPaused(bool paused) => new(HostSettingWriteOutcome.Unavailable);
    /// <summary>请求设置循环停止状态；停止沿用宿主原生清理语义，恢复不额外清除限制。</summary>
    HostSettingWriteResult SetStopped(bool stopped) => new(HostSettingWriteOutcome.Unavailable);
    /// <summary>读取指定全局开关的玩家偏好与当前生效状态。</summary>
    bool TryReadToggle(HostCombatToggle toggle, out HostToggleState state);
    /// <summary>请求修改指定全局开关的玩家偏好；不会清除时间轴或命令临时限制。</summary>
    HostSettingWriteResult SetToggle(HostCombatToggle toggle, bool enabled);
    /// <summary>读取当前副本战斗模式与实时生效的高难判定。</summary>
    bool TryReadDutyMode(out HostDutyModeState state);
    /// <summary>请求修改副本战斗模式覆盖（自动/日常/高难）。</summary>
    HostSettingWriteResult SetDutyMode(CombatDutyMode mode);
}

/// <summary>不可用的默认空实现：用于未挂载宿主能力的最小上下文。</summary>
internal sealed class UnavailableHostCombatControls : IHostCombatControls
{
    public static UnavailableHostCombatControls Instance { get; } = new();

    private UnavailableHostCombatControls() { }

    public bool IsAvailable => false;
    public HostCombatRunState RunState => default;

    public bool TryReadToggle(HostCombatToggle toggle, out HostToggleState state)
    {
        state = default;
        return false;
    }

    public HostSettingWriteResult SetToggle(HostCombatToggle toggle, bool enabled)
        => new(HostSettingWriteOutcome.Unavailable);

    public bool TryReadDutyMode(out HostDutyModeState state)
    {
        state = default;
        return false;
    }

    public HostSettingWriteResult SetDutyMode(CombatDutyMode mode)
        => new(HostSettingWriteOutcome.Unavailable);
}
