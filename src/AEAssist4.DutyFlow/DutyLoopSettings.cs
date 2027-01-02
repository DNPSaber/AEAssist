using System.Runtime.Serialization;
using System.Text.Json.Serialization;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyLoopOptions : IJsonOnDeserializing, IJsonOnDeserialized
{
    // 旧版仅在外部插件里配置白名单和消费上限，不能把已勾选的动作直接迁移到新规则。
    public int CompanyRulesVersion { get; set; } = 1;

    [OnDeserializing]
    private void BeforeLoad(StreamingContext _) => CompanyRulesVersion = 0;
    void IJsonOnDeserializing.OnDeserializing() => CompanyRulesVersion = 0;

    [OnDeserialized]
    private void AfterLoad(StreamingContext _) => MigrateMaintenanceRules();
    void IJsonOnDeserialized.OnDeserialized() => MigrateMaintenanceRules();

    private void MigrateMaintenanceRules()
    {
        RestrictInventoryPhases();
        if (CompanyRulesVersion == 1) return;
        ExchangePhases = DutyLoopPhase.None;
        foreach (var phase in new[] { DutyLoopPhase.Before, DutyLoopPhase.Between, DutyLoopPhase.After })
            if ((ExistingSettings(phase)?.TurnInProvider ?? TurnInProvider) != DutyTurnInProvider.AutoRetainer)
                TurnInPhases &= ~phase;
        CompanyRulesVersion = 1;
    }

    private DutyLoopPhase _resolvedPhase;

    /// <summary>只允许从已进入维护阶段的执行快照取本次参数。</summary>
    public DutyLoopPhaseSettings? ResolvedPhaseSettings() => ExistingSettings(_resolvedPhase);

    // 旧版只有开关，目标保存在外部插件。没有明确有效的本阶段参数时不得沿用开关。
    private void RestrictInventoryPhases()
    {
        DesynthPhases &= IndependentPhases;
        RestockPhases &= IndependentPhases;
        StoragePhases &= IndependentPhases;
        Check(BeforeSettings, DutyLoopPhase.Before);
        Check(BetweenSettings, DutyLoopPhase.Between);
        Check(AfterSettings, DutyLoopPhase.After);

        void Check(DutyLoopPhaseSettings? settings, DutyLoopPhase phase)
        {
            if ((DesynthPhases & phase) != 0 && settings?.ValidDesynthRules() != true) DesynthPhases &= ~phase;
            if ((RestockPhases & phase) != 0 && settings?.ValidRestockRules() != true) RestockPhases &= ~phase;
            if ((StoragePhases & phase) != 0 && settings?.ValidStorageRules() != true) StoragePhases &= ~phase;
        }
    }

    // 仅供已解析的执行快照使用。旧配置已开启的精炼不能扩大到全部装备。
    [System.Text.Json.Serialization.JsonIgnore]
    public DutyMateriaProvider MateriaProvider { get; private set; } = DutyMateriaProvider.CrossSort;

    // null 表示仍使用旧版共享参数。加载后未打开设置页的方案也能直接运行。
    public DutyLoopPhaseSettings? BeforeSettings { get; set; }
    public DutyLoopPhaseSettings? BetweenSettings { get; set; }
    public DutyLoopPhaseSettings? AfterSettings { get; set; }

    private DutyLoopPhase IndependentPhases =>
        (BeforeSettings == null ? 0 : DutyLoopPhase.Before) |
        (BetweenSettings == null ? 0 : DutyLoopPhase.Between) |
        (AfterSettings == null ? 0 : DutyLoopPhase.After);

    internal DutyLoopPhaseSettings? ExistingSettings(DutyLoopPhase phase) => phase switch
    {
        DutyLoopPhase.Before => BeforeSettings,
        DutyLoopPhase.Between => BetweenSettings,
        DutyLoopPhase.After => AfterSettings,
        _ => null
    };

    internal void SetSettings(DutyLoopPhase phase, DutyLoopPhaseSettings? value)
    {
        switch (phase)
        {
            case DutyLoopPhase.Before: BeforeSettings = value; break;
            case DutyLoopPhase.Between: BetweenSettings = value; break;
            case DutyLoopPhase.After: AfterSettings = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(phase));
        }
    }

    /// <summary>首次编辑前从旧方案导入各阶段参数；重复调用不覆盖已修改的设置。</summary>
    public void EnsurePhaseSettings(DutyPrepOptions prep)
    {
        ArgumentNullException.ThrowIfNull(prep);
        Settings(DutyLoopPhase.Before, prep);
        Settings(DutyLoopPhase.Between, prep);
        Settings(DutyLoopPhase.After, prep);
        MigrateStopItem();
    }

    /// <summary>返回该阶段独享的可编辑参数。</summary>
    public DutyLoopPhaseSettings Settings(DutyLoopPhase phase) => Settings(phase, null);

    private DutyLoopPhaseSettings Settings(DutyLoopPhase phase, DutyPrepOptions? prep)
    {
        if (ExistingSettings(phase) is { } settings) return settings;
        if (phase is not (DutyLoopPhase.Before or DutyLoopPhase.Between or DutyLoopPhase.After))
            throw new ArgumentOutOfRangeException(nameof(phase));
        // 原条件为严格小于。旧门槛为 0 时永不交装，不得变成背包满时交装。
        if (TurnInBelowSlots is <= 0 or > 140) TurnInPhases &= ~phase;
        settings = new DutyLoopPhaseSettings
        {
            RepairMode = prep?.RepairMode ?? DutyRepairMode.Disabled,
            RepairThresholdPercent = prep?.RepairThresholdPercent ?? 20,
            RepairNpcSearchRangeYalms = prep?.RepairNpcSearchRangeYalms ?? 50f,
            FoodItemId = prep?.FoodItemId ?? 0,
            FoodRefreshRemainingSec = prep?.FoodRefreshRemainingSec ?? 300f,
            PotionItemId = PotionItemId,
            MinimumFreeSlots = MinimumFreeSlots,
            TurnInProvider = TurnInProvider,
            TurnInAtMostSlots = Math.Clamp(TurnInBelowSlots, 1, 140) - 1,
            ExchangeAbove = ExchangeAbove,
            KeepSeals = KeepSeals,
            ExchangeItemId = ExchangeItemId,
            MaxExchangeQuantity = MaxExchangeQuantity,
            TravelToCompany = TravelToCompany,
            TimeoutSec = TimeoutSec
        };
        settings.Normalize(this, phase);
        SetSettings(phase, settings);
        return settings;
    }

    /// <summary>在阶段边界生成执行快照，继续使用宿主及 CrossSort 约定的严格小于门槛。</summary>
    internal DutyLoopOptions Resolve(DutyLoopPhase phase)
    {
        var copy = Clone();
        copy.Normalize();
        copy._resolvedPhase = phase;
        if (copy.ExistingSettings(phase) is not { } p) return copy;
        copy.MateriaProvider = p.MateriaProvider ?? DutyMateriaProvider.CrossSort;
        copy.MinimumFreeSlots = p.MinimumFreeSlots;
        copy.TurnInProvider = p.TurnInProvider;
        // 剩余 140 格即主背包全空，无装备可交。
        copy.TurnInBelowSlots = p.TurnInUseSlotLimit ? Math.Min(140, p.TurnInAtMostSlots + 1) : 140;
        copy.ExchangeAbove = p.ExchangeAbove;
        copy.KeepSeals = p.KeepSeals;
        copy.ExchangeItemId = p.ExchangeItemId;
        copy.MaxExchangeQuantity = p.MaxExchangeQuantity;
        copy.TravelToCompany = p.TravelToCompany;
        copy.TimeoutSec = p.TimeoutSec;
        copy.PotionItemId = p.PotionItemId;
        return copy;
    }
}
