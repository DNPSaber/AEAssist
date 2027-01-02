namespace AEAssist4.DutyFlow;

/// <summary>仅在副本外执行的循环战备时机。</summary>
[Flags]
public enum DutyLoopPhase : byte
{
    None = 0,
    Before = 1,
    Between = 2,
    After = 4
}

/// <summary>军队筹备交装服务。</summary>
public enum DutyTurnInProvider : byte
{
    AutoRetainer = 0,
    CrossSort = 1
}

/// <summary>循环战备选项。装备和修理还须由原战备选项开启，交装与军票消费须显式启用。</summary>
public sealed partial class DutyLoopOptions
{
    public DutyLoopPhase RepairPhases { get; set; } = DutyLoopPhase.Before | DutyLoopPhase.Between;
    public DutyLoopPhase EquipPhases { get; set; } = DutyLoopPhase.Before | DutyLoopPhase.Between;
    public DutyLoopPhase FoodPhases { get; set; } = DutyLoopPhase.Before | DutyLoopPhase.Between;
    public DutyLoopPhase InventoryPhases { get; set; }
    public DutyLoopPhase TurnInPhases { get; set; }
    public DutyLoopPhase ExchangePhases { get; set; }
    public int MinimumFreeSlots { get; set; } = 10;
    public int TurnInBelowSlots { get; set; } = 10;
    public DutyTurnInProvider TurnInProvider { get; set; } = DutyTurnInProvider.CrossSort;
    public int ExchangeAbove { get; set; } = 70000;
    public int KeepSeals { get; set; } = 50000;
    public uint ExchangeItemId { get; set; }
    public int MaxExchangeQuantity { get; set; } = 99;
    public bool TravelToCompany { get; set; }
    public int TimeoutSec { get; set; } = 180;
    /// <summary>退本落地后的额外等待秒数，默认不等待。关闭轮间阶段时保留此值。</summary>
    public int BetweenDelaySec { get; set; }
    public bool NotifyOnFinish { get; set; }
    public bool PlaySoundOnFinish { get; set; }

    /// <summary>复制当前参数，使进行中的操作不受设置修改影响。</summary>
    public DutyLoopOptions Clone()
    {
        var copy = (DutyLoopOptions)MemberwiseClone();
        copy.BeforeOrder = NormalizeOrder(BeforeOrder);
        copy.BetweenOrder = NormalizeOrder(BetweenOrder);
        copy.AfterOrder = NormalizeOrder(AfterOrder);
        copy.BeforeSettings = BeforeSettings?.Copy();
        copy.BetweenSettings = BetweenSettings?.Copy();
        copy.AfterSettings = AfterSettings?.Copy();
        copy.StopItems = StopItems?.Where(item => item != null).Select(item => item with { }).ToList() ?? [];
        copy.StopBlueSpells = StopBlueSpells is null ? [] : [..StopBlueSpells];
        if (CollectionGoal is { } goal)
            copy.CollectionGoal = goal with { ItemIds = goal.ItemIds is null ? [] : [..goal.ItemIds] };
        return copy;
    }

    /// <summary>收敛持久化选项的范围，忽略未知阶段标记。</summary>
    public void Normalize()
    {
        const DutyLoopPhase all = DutyLoopPhase.Before | DutyLoopPhase.Between | DutyLoopPhase.After;
        NormalizeSteps(all);
        NormalizeStops();
        RepairPhases &= all;
        EquipPhases &= DutyLoopPhase.Before | DutyLoopPhase.Between;
        FoodPhases &= DutyLoopPhase.Before | DutyLoopPhase.Between;
        InventoryPhases &= all;
        TurnInPhases &= all;
        ExchangePhases &= all;
        // 持久化参数损坏时关闭相关动作，不得自动切换交装插件或以放宽后的阈值消费。
        if (!Enum.IsDefined(TurnInProvider) || TurnInBelowSlots is < 0 or > 140)
            TurnInPhases &= IndependentPhases;
        if (ExchangeAbove is < 0 or > 99999 || KeepSeals is < 0 or > 99999 || MaxExchangeQuantity is < 1 or > 99)
            ExchangePhases &= IndependentPhases;
        if (!Enum.IsDefined(TurnInProvider))
            TurnInProvider = DutyTurnInProvider.CrossSort;
        MinimumFreeSlots = Math.Clamp(MinimumFreeSlots, 0, 140);
        TurnInBelowSlots = Math.Clamp(TurnInBelowSlots, 0, 140);
        ExchangeAbove = Math.Clamp(ExchangeAbove, 0, 99999);
        KeepSeals = Math.Clamp(KeepSeals, 0, 99999);
        MaxExchangeQuantity = Math.Clamp(MaxExchangeQuantity, 1, 99);
        TimeoutSec = Math.Clamp(TimeoutSec, 1, 1800);
        BetweenDelaySec = Math.Clamp(BetweenDelaySec, 0, 600);
        BeforeSettings?.Normalize(this, DutyLoopPhase.Before);
        BetweenSettings?.Normalize(this, DutyLoopPhase.Between);
        AfterSettings?.Normalize(this, DutyLoopPhase.After);
    }
}
