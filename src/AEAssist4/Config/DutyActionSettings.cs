namespace AEAssist4.Config;

// 副本技能自动化设置。新月岛开关按实际动作 ID 持久化；多变技能按同一技能的设置项 ID 持久化。
public sealed class DutyActionSettings
{
    public bool AutoUseOccultCrescentActions { get; set; } = true;
    public bool AutoUseVariantActions { get; set; }
    public HashSet<uint> DisabledOccultCrescentActions { get; set; } = [];
    public HashSet<uint> EnabledOptInOccultCrescentActions { get; set; } = [];
    public HashSet<uint> DisabledVariantActions { get; set; } = [];
    public Dictionary<uint, Dictionary<PhantomActionOption, int>> OccultCrescentConditions { get; set; } = [];
    public int VariantCureHpPercent { get; set; } = 50;
    public bool VariantCureAllowParty { get; set; } = true;
    public bool VariantRaiseAllowHardcast { get; set; } = true;
    public bool VariantRaiseUseSwiftcast { get; set; }
    public bool VariantRaiseUseLimitedRaiseII { get; set; }
    public int VariantRampartHpPercent { get; set; }
    public bool VariantRampartUseOnAoe { get; set; } = true;
    public int VariantSpiritDartRemainingMs { get; set; } = 2000;

    internal bool IsActionEnabled(uint id, bool optInOnly = false) =>
        optInOnly
            ? EnabledOptInOccultCrescentActions.Contains(id) && !DisabledOccultCrescentActions.Contains(id)
            : !DisabledOccultCrescentActions.Contains(id);
    internal bool IsVariantActionEnabled(uint settingsId) => !DisabledVariantActions.Contains(settingsId);
    internal int EffectiveVariantCureHpPercent => Math.Clamp(VariantCureHpPercent, 1, 100);
    internal int EffectiveVariantRampartHpPercent => Math.Clamp(VariantRampartHpPercent, 0, 100);
    internal int EffectiveVariantSpiritDartRemainingMs => Math.Clamp(VariantSpiritDartRemainingMs, 0, 10_000);
}
