namespace AEAssist4.DutyFlow;

/// <summary>精炼来源。旧方案只处理穿戴中的装备。</summary>
public enum DutyMateriaProvider : byte { DailyRoutines, CrossSort }

/// <summary>单个阶段的独立参数。动作开关、顺序和循环终止条件由方案管理。</summary>
public sealed record DutyLoopPhaseSettings
{
    public DutyRepairMode RepairMode { get; set; }
    public int RepairThresholdPercent { get; set; } = 20;
    public float RepairNpcSearchRangeYalms { get; set; } = 50f;
    public uint FoodItemId { get; set; }
    public float FoodRefreshRemainingSec { get; set; } = 300f;
    public uint PotionItemId { get; set; } = 27960;
    public int MinimumFreeSlots { get; set; } = 10;
    public DutyMateriaProvider? MateriaProvider { get; set; }
    public DutyTurnInProvider TurnInProvider { get; set; } = DutyTurnInProvider.CrossSort;
    public bool TurnInUseSlotLimit { get; set; } = true;
    public int TurnInAtMostSlots { get; set; } = 9;
    public int ExchangeAbove { get; set; } = 70000;
    public int KeepSeals { get; set; } = 50000;
    public uint ExchangeItemId { get; set; }
    public int MaxExchangeQuantity { get; set; } = 99;
    public bool TravelToCompany { get; set; }
    public int TimeoutSec { get; set; } = 180;
    public int WaitMs { get; set; } = 1000;
    public bool WaitForLifestream { get; set; }
    public bool WaitForSnd { get; set; }
    public string[] Commands { get; set; } = [];

    internal DutyLoopPhaseSettings Copy() => this with { Commands = Commands is null ? [] : [..Commands] };

    /// <summary>整组插件命令须满足数量、长度和单行格式要求，插件是否注册由宿主核实。</summary>
    public bool ValidCommands()
    {
        if (Commands is not { Length: >= 1 and <= 16 }) return false;
        foreach (var command in Commands)
        {
            if (command is not { Length: >= 2 and <= 500 } || command[0] != '/' || char.IsWhiteSpace(command[1]))
                return false;
            foreach (var ch in command)
                if (char.IsControl(ch) || ch is '\u2028' or '\u2029') return false;
        }
        return true;
    }

    internal void Normalize(DutyLoopOptions loop, DutyLoopPhase phase)
    {
        if (MateriaProvider is { } provider && !Enum.IsDefined(provider))
        {
            loop.MateriaPhases &= ~phase;
            MateriaProvider = null;
        }
        if (!Enum.IsDefined(RepairMode)) RepairMode = DutyRepairMode.Disabled;
        RepairThresholdPercent = Math.Clamp(RepairThresholdPercent, 0, 99);
        RepairNpcSearchRangeYalms = float.IsFinite(RepairNpcSearchRangeYalms)
            ? Math.Clamp(RepairNpcSearchRangeYalms, 5f, 60f) : 50f;
        FoodRefreshRemainingSec = float.IsFinite(FoodRefreshRemainingSec)
            ? Math.Clamp(FoodRefreshRemainingSec, 30f, 1800f) : 300f;
        if (PotionItemId is not (7059 or 19885 or 27960))
        {
            loop.PotionPhases &= ~phase;
            PotionItemId = 27960;
        }
        // 损坏的消费参数仅关闭该阶段相应动作，避免修正范围时放宽触发条件。
        if (!Enum.IsDefined(TurnInProvider) || TurnInAtMostSlots is < 0 or > 140)
            loop.TurnInPhases &= ~phase;
        if (!Enum.IsDefined(TurnInProvider)) TurnInProvider = DutyTurnInProvider.CrossSort;
        if (ExchangeAbove is < 0 or > 99999 || KeepSeals is < 0 or > 99999 || MaxExchangeQuantity is < 1 or > 99)
            loop.ExchangePhases &= ~phase;
        MinimumFreeSlots = Math.Clamp(MinimumFreeSlots, 0, 140);
        TurnInAtMostSlots = Math.Clamp(TurnInAtMostSlots, 0, 140);
        ExchangeAbove = Math.Clamp(ExchangeAbove, 0, 99999);
        KeepSeals = Math.Clamp(KeepSeals, 0, 99999);
        MaxExchangeQuantity = Math.Clamp(MaxExchangeQuantity, 1, 99);
        TimeoutSec = Math.Clamp(TimeoutSec, 1, 1800);
        WaitMs = Math.Clamp(WaitMs, 0, 3600000);
        Commands ??= [];
    }
}
