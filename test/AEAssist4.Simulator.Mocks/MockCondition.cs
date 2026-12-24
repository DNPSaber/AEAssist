using AEAssist4.Simulation;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;

namespace AEAssist4.Simulator.Mocks;

// `ICondition` 模拟实现：`InCombat` 与 `BetweenAreas` 默认由模拟战斗世界供电，
// 同时允许测试显式覆写跳跃（Jumping/Jumping61）、跨区（BetweenAreas51）与占用（Occupied*）等条件位，
// 使真实的 `MemApiAura`（含 `ReadLocomotionFlags`）可确定性测试。
public class MockCondition(SimulatedCombatWorld world) : ICondition
{
    private readonly HashSet<ConditionFlag> _overrides = [];

    private bool _isJumping;
    private bool _isJumping61;
    private bool _isBetweenAreas51;
    private bool _isOccupied;

    /// <summary>模拟 <see cref="ConditionFlag.Jumping"/> 状态（如普通跳跃或跳板起飞）。</summary>
    public bool IsJumping
    {
        get => _isJumping;
        set => SetPropertyFlag(ref _isJumping, ConditionFlag.Jumping, value);
    }

    /// <summary>模拟 <see cref="ConditionFlag.Jumping61"/> 状态（部分跳板/强制腾空使用 61 号位）。</summary>
    public bool IsJumping61
    {
        get => _isJumping61;
        set => SetPropertyFlag(ref _isJumping61, ConditionFlag.Jumping61, value);
    }

    /// <summary>模拟 <see cref="ConditionFlag.BetweenAreas51"/> 过图态。</summary>
    public bool IsBetweenAreas51
    {
        get => _isBetweenAreas51;
        set => SetPropertyFlag(ref _isBetweenAreas51, ConditionFlag.BetweenAreas51, value);
    }

    /// <summary>模拟玩家被占用态（映射到 <see cref="ConditionFlag.OccupiedInQuestEvent"/>）。</summary>
    public bool IsOccupied
    {
        get => _isOccupied;
        set => SetPropertyFlag(ref _isOccupied, ConditionFlag.OccupiedInQuestEvent, value);
    }

    private void SetPropertyFlag(ref bool field, ConditionFlag flag, bool value)
    {
        var previous = IsSet(flag);
        field = value;
        var current = IsSet(flag);
        if (current != previous)
            ConditionChange?.Invoke(flag, current);
    }

    public int MaxEntries => 0;
    public nint Address => nint.Zero;

    public bool this[int flag] => IsSet((ConditionFlag)flag);
    public bool this[ConditionFlag flag] => IsSet(flag);

    /// <summary>显式设置或清除任意条件标志覆写。</summary>
    public void SetFlag(ConditionFlag flag, bool value)
    {
        var previous = IsSet(flag);
        if (value)
            _overrides.Add(flag);
        else
            _overrides.Remove(flag);

        var current = IsSet(flag);
        if (current != previous)
            ConditionChange?.Invoke(flag, current);
    }

    /// <summary>清除全部手动条件标志覆写。</summary>
    public void ClearOverrides()
    {
        IsJumping = false;
        IsJumping61 = false;
        IsBetweenAreas51 = false;
        IsOccupied = false;
        _overrides.Clear();
    }

    public IReadOnlySet<ConditionFlag> AsReadOnlySet()
    {
        var set = new HashSet<ConditionFlag>(_overrides);
        if (world.IsInCombat) set.Add(ConditionFlag.InCombat);
        if (world.IsBetweenAreas) set.Add(ConditionFlag.BetweenAreas);
        if (IsBetweenAreas51) set.Add(ConditionFlag.BetweenAreas51);
        if (IsJumping) set.Add(ConditionFlag.Jumping);
        if (IsJumping61) set.Add(ConditionFlag.Jumping61);
        if (IsOccupied) set.Add(ConditionFlag.OccupiedInQuestEvent);
        return set;
    }

    public bool Any() =>
        world.IsInCombat
        || world.IsBetweenAreas
        || IsBetweenAreas51
        || IsJumping
        || IsJumping61
        || IsOccupied
        || _overrides.Count > 0;

    public bool Any(params ConditionFlag[] flags) => flags.Any(IsSet);
    // 按真值集合语义实现：AnyExcept 含给定外真值；OnlyAny 全在给定内；EqualTo 集合相等。
    public bool AnyExcept(params ConditionFlag[] except) => AsReadOnlySet().Any(flag => !except.Contains(flag));
    public bool OnlyAny(params ConditionFlag[] other) => AsReadOnlySet().All(other.Contains);
    public bool EqualTo(params ConditionFlag[] other) => AsReadOnlySet().SetEquals(other);

    public event ICondition.ConditionChangeDelegate? ConditionChange;

    private bool IsSet(ConditionFlag flag) => flag switch
    {
        ConditionFlag.InCombat => world.IsInCombat || _overrides.Contains(flag),
        ConditionFlag.BetweenAreas => world.IsBetweenAreas || _overrides.Contains(flag),
        ConditionFlag.BetweenAreas51 => IsBetweenAreas51 || _overrides.Contains(flag),
        ConditionFlag.Jumping => IsJumping || _overrides.Contains(flag),
        ConditionFlag.Jumping61 => IsJumping61 || _overrides.Contains(flag),
        ConditionFlag.OccupiedInQuestEvent => IsOccupied || _overrides.Contains(flag),
        _ => _overrides.Contains(flag)
    };
}
