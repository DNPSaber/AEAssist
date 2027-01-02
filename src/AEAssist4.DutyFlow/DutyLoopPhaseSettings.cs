namespace AEAssist4.DutyFlow;

/// <summary>精炼来源。旧方案只处理穿戴中的装备。</summary>
public enum DutyMateriaProvider : byte { DailyRoutines, CrossSort }

/// <summary>单个阶段的独立参数。动作开关、顺序和循环终止条件由方案管理。</summary>
public sealed record DutyLoopPhaseSettings
{
    /// <summary>换装时也从四页主背包选装备。旧方案仍走游戏原生推荐。</summary>
    public bool EquipFromBags { get; set; }
    public DutyRepairMode RepairMode { get; set; }
    public int RepairThresholdPercent { get; set; } = 20;
    public float RepairNpcSearchRangeYalms { get; set; } = 50f;
    public uint FoodItemId { get; set; }
    public float FoodRefreshRemainingSec { get; set; } = 300f;
    public uint PotionItemId { get; set; } = 27960;
    public int MinimumFreeSlots { get; set; } = 10;
    public DutyMateriaProvider? MateriaProvider { get; set; }
    // 旧存档缺少模式时仍只分解原来指定的物品。切换到类别模式也保留原目标。
    public bool DesynthByCategory { get; set; }
    public int DesynthCategories { get; set; } = 1;
    public bool DesynthAllMatches { get; set; }
    public uint DesynthItemId { get; set; }
    public int DesynthLimit { get; set; } = 1;
    public int DesynthMinLevel { get; set; } = 1;
    public int DesynthMaxLevel { get; set; } = 9999;
    public bool DesynthCommonOnly { get; set; }
    public bool DesynthSkillUp { get; set; }
    public int DesynthSkillUpLimit { get; set; } = 50;
    public bool DesynthGuaranteeNq { get; set; }
    public bool DesynthProtectGearsets { get; set; } = true;
    public bool DesynthProtectGearsetter { get; set; }
    public bool DesynthProtectRecommended { get; set; }
    public int RestockFreeSlots { get; set; }
    public List<DutyRestockItem> RestockItems { get; set; } = [];
    public int StoreBelowFreeSlots { get; set; } = 8;
    public int StorageTargetFreeSlots { get; set; } = 20;
    public DutyTurnInProvider TurnInProvider { get; set; } = DutyTurnInProvider.CrossSort;
    public bool TurnInUseSlotLimit { get; set; } = true;
    public int TurnInAtMostSlots { get; set; } = 9;
    public int TurnInLimit { get; set; } = 1;
    public int TurnInMinLevel { get; set; } = 1;
    public int TurnInMaxLevel { get; set; } = 9999;
    public List<uint> TurnInBlacklist { get; set; } = [];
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

    internal DutyLoopPhaseSettings Copy() => this with
    {
        Commands = Commands is null ? [] : [..Commands],
        RestockItems = RestockItems is null ? [] : [..RestockItems],
        TurnInBlacklist = TurnInBlacklist is null ? [0] : [..TurnInBlacklist]
    };

    /// <summary>只验证当前模式的目标；无效类别不可回落到上次指定的装备，反向亦然。</summary>
    public bool ValidDesynthRules() =>
        (DesynthByCategory ? DesynthCategories is >= 1 and <= 255 : DesynthItemId is > 19 and <= 999999) &&
        DesynthLimit is >= 1 and <= 99 && DesynthSkillUpLimit is >= 0 and <= 50 &&
        DesynthMinLevel >= 1 && DesynthMinLevel <= DesynthMaxLevel && DesynthMaxLevel <= 9999 &&
        (!DesynthProtectGearsetter || DesynthProtectGearsets);

    /// <summary>触发时至少要有一个可腾出的格子，且目标不低于触发线。</summary>
    public bool ValidStorageRules() =>
        StoreBelowFreeSlots >= 1 && StoreBelowFreeSlots <= StorageTargetFreeSlots && StorageTargetFreeSlots <= 140;

    /// <summary>背包目标按物品去重，任何一条无效都不执行部分清单。</summary>
    public bool ValidRestockRules()
    {
        if (RestockFreeSlots is < 0 or > 140 || RestockItems is not { Count: >= 1 and <= 140 }) return false;
        for (var i = 0; i < RestockItems.Count; i++)
        {
            var item = RestockItems[i];
            if (!item.Valid()) return false;
            for (var j = 0; j < i; j++)
                if (RestockItems[j].ItemId == item.ItemId) return false;
        }
        return true;
    }

    /// <summary>交装黑名单为空表示不限装备 ID。无效规则不可截断或当作空名单使用。</summary>
    public bool ValidTurnInRules()
    {
        if (TurnInLimit is < 1 or > 140 || TurnInMinLevel < 1 || TurnInMaxLevel > 9999 ||
            TurnInMinLevel > TurnInMaxLevel || TurnInBlacklist is not { Count: <= 512 }) return false;
        for (var i = 0; i < TurnInBlacklist.Count; ++i)
        {
            var id = TurnInBlacklist[i];
            if (id is 0 or > 999999 || TurnInBlacklist.IndexOf(id, 0, i) >= 0) return false;
        }
        return true;
    }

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
        RestockItems ??= [];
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
        TurnInBlacklist ??= [0]; // 保留无效状态，须手动修复后方可再次开启。
        if (!Enum.IsDefined(TurnInProvider) || TurnInAtMostSlots is < 0 or > 140 ||
            TurnInProvider == DutyTurnInProvider.CrossSort && !ValidTurnInRules())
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
