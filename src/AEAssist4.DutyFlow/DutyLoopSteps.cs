namespace AEAssist4.DutyFlow;

/// <summary>装备与修理成组，军团内部保留预兑换和余额复核顺序，空格检查始终在最后。</summary>
public enum DutyMaintenanceStep : byte
{
    // 旧方案中的 2 是已移除的背包开箱。保留后续编号，避免把旧开箱步骤读成分解。
    Equipment = 0, ExtractMateria = 1, Desynthesize = 3, Restock = 4, Supplies = 5,
    Company = 6, Wait = 7, Commands = 8, StoreToFreeSlots = 9
}

public sealed partial class DutyLoopOptions
{
    private static DutyMaintenanceStep[] DefaultOrder => Enum.GetValues<DutyMaintenanceStep>();
    public DutyLoopPhase EnabledPhases { get; set; } = DutyLoopPhase.Before | DutyLoopPhase.Between | DutyLoopPhase.After;
    public DutyLoopPhase MateriaPhases { get; set; }
    public DutyLoopPhase DesynthPhases { get; set; }
    public DutyLoopPhase RestockPhases { get; set; }
    public DutyLoopPhase StoragePhases { get; set; }
    public DutyLoopPhase PotionPhases { get; set; }
    public DutyLoopPhase ManualPhases { get; set; }
    public DutyLoopPhase WaitPhases { get; set; }
    public DutyLoopPhase CommandPhases { get; set; }
    public uint PotionItemId { get; set; } = 27960;
    public const uint BattleManual = 14948;
    public DutyMaintenanceStep[] BeforeOrder { get; set; } = [..DefaultOrder];
    public DutyMaintenanceStep[] BetweenOrder { get; set; } = [..DefaultOrder];
    public DutyMaintenanceStep[] AfterOrder { get; set; } = [..DefaultOrder];

    public DutyMaintenanceStep[] Order(DutyLoopPhase phase) => phase switch
    {
        DutyLoopPhase.Before => BeforeOrder,
        DutyLoopPhase.Between => BetweenOrder,
        _ => AfterOrder
    };

    private static DutyMaintenanceStep[] NormalizeOrder(DutyMaintenanceStep[]? value)
        => (value ?? []).Where(Enum.IsDefined).Concat(DefaultOrder).Distinct().ToArray();

    private void NormalizeSteps(DutyLoopPhase all)
    {
        EnabledPhases &= all;
        MateriaPhases &= all;
        RestrictInventoryPhases();
        WaitPhases &= all;
        CommandPhases &= all;
        PotionPhases &= DutyLoopPhase.Before | DutyLoopPhase.Between;
        ManualPhases &= DutyLoopPhase.Before | DutyLoopPhase.Between;
        if (PotionItemId is not (7059 or 19885 or 27960))
        {
            PotionPhases &= IndependentPhases;
            PotionItemId = 27960;
        }
        BeforeOrder = NormalizeOrder(BeforeOrder);
        BetweenOrder = NormalizeOrder(BetweenOrder);
        AfterOrder = NormalizeOrder(AfterOrder);
    }

    public bool Enabled(DutyLoopPhase phase) => (EnabledPhases & phase) != 0;

    public DutyLoopPhase PhasesFor(DutyMaintenanceStep step) => step switch
    {
        DutyMaintenanceStep.ExtractMateria => MateriaPhases,
        DutyMaintenanceStep.Desynthesize => DesynthPhases,
        DutyMaintenanceStep.Restock => RestockPhases,
        DutyMaintenanceStep.StoreToFreeSlots => StoragePhases,
        DutyMaintenanceStep.Company => TurnInPhases | ExchangePhases,
        DutyMaintenanceStep.Wait => WaitPhases,
        DutyMaintenanceStep.Commands => CommandPhases,
        _ => DutyLoopPhase.None
    };

    /// <summary>复制顺序、独立参数和目标阶段支持的勾选项，保留各阶段总开关。</summary>
    public void CopyPhase(DutyLoopPhase source, DutyLoopPhase destination)
    {
        if (source == destination || source is not (DutyLoopPhase.Before or DutyLoopPhase.Between or DutyLoopPhase.After) ||
            destination is not (DutyLoopPhase.Before or DutyLoopPhase.Between or DutyLoopPhase.After)) return;
        DutyLoopPhase Copy(DutyLoopPhase phases)
            => (phases & ~destination) | ((phases & source) == 0 ? 0 : destination);
        RepairPhases = Copy(RepairPhases);
        InventoryPhases = Copy(InventoryPhases);
        EquipPhases = Copy(EquipPhases) & ~DutyLoopPhase.After;
        FoodPhases = Copy(FoodPhases) & ~DutyLoopPhase.After;
        PotionPhases = Copy(PotionPhases) & ~DutyLoopPhase.After;
        ManualPhases = Copy(ManualPhases) & ~DutyLoopPhase.After;
        TurnInPhases = Copy(TurnInPhases);
        ExchangePhases = Copy(ExchangePhases);
        MateriaPhases = Copy(MateriaPhases);
        DesynthPhases = Copy(DesynthPhases);
        RestockPhases = Copy(RestockPhases);
        StoragePhases = Copy(StoragePhases);
        WaitPhases = Copy(WaitPhases);
        CommandPhases = Copy(CommandPhases);
        SetSettings(destination, ExistingSettings(source)?.Copy());
        var order = NormalizeOrder(Order(source));
        switch (destination)
        {
            case DutyLoopPhase.Before: BeforeOrder = order; break;
            case DutyLoopPhase.Between: BetweenOrder = order; break;
            case DutyLoopPhase.After: AfterOrder = order; break;
        }
    }
}
