using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine.Ui;

// 框架开关由调度服务读写，浮层布局只保存格子的摆放与显隐。
internal sealed record FrameworkCombatToggle(
    string Key,
    string LabelKey,
    string ShortLabelKey,
    string DescriptionKey,
    Func<ICombatRoutineService, bool> Read,
    Action<ICombatRoutineService, bool> Write,
    bool DefaultHidden = false)
{
    private const string KeyPrefix = "host.combat.";

    public static readonly FrameworkCombatToggle AutoMitigation = new(
        KeyPrefix + "auto-mitigation",
        "combat.auto_mitigation", // 自动减伤
        "combat.auto_mitigation_short", // 减伤
        "combat.auto_mitigation_hint", // 统一控制自动自保、护盾、团减与死刑减伤
        static combat => combat.IsAutoMitigationEnabled,
        static (combat, enabled) => combat.IsAutoMitigationEnabled = enabled);

    public static readonly FrameworkCombatToggle Burst = new(
        KeyPrefix + "burst",
        "combat.burst_enabled", // 启用爆发
        "combat.burst_enabled_short", // 爆发
        "combat.burst_enabled_hint", // 控制所有 ACR 的自动爆发和爆发药
        static combat => combat.IsBurstEnabled,
        static (combat, enabled) => combat.IsBurstEnabled = enabled);

    public static readonly FrameworkCombatToggle Aoe = new(
        KeyPrefix + "aoe",
        "combat.aoe_enabled", // 启用AoE
        "combat.aoe_enabled_short", // AoE
        "combat.aoe_enabled_hint", // 控制所有 ACR 的范围伤害技能与AoE目标推荐
        static combat => combat.IsAoeEnabled,
        static (combat, enabled) => combat.IsAoeEnabled = enabled);

    public static readonly FrameworkCombatToggle AutoInterrupt = new(
        KeyPrefix + "auto-interrupt",
        "actions.auto_interrupt", // 自动打断读条
        "actions.auto_interrupt_short", // 打断
        "actions.auto_interrupt_hint", // 自动打断读条说明
        static combat => combat.IsAutoInterruptEnabled,
        static (combat, enabled) => combat.IsAutoInterruptEnabled = enabled);

    public static readonly FrameworkCombatToggle AutoPotion = new(
        KeyPrefix + "auto-potion",
        "combat.auto_potion", // 自动爆发药
        "combat.auto_potion_short", // 爆发药
        "combat.auto_potion_hint", // 爆发窗口内自动使用当前主属性爆发药
        static combat => combat.IsAutoPotionEnabled,
        static (combat, enabled) => combat.IsAutoPotionEnabled = enabled);

    public static IReadOnlyList<FrameworkCombatToggle> All { get; } = [AutoMitigation, Burst, Aoe, AutoInterrupt, AutoPotion];

    public string OverlayKey(IReadOnlyList<UiControl> controls, IReadOnlyList<RotationHotkey> hotkeys)
    {
        // ACR 已经声明的同名键保有原来的身份及布局位置。
        var key = Key;
        while (ContainsKey(controls, key) || ContainsKey(hotkeys, key))
            key += "~";
        return key;
    }

    private static bool ContainsKey(IReadOnlyList<UiControl> controls, string key)
    {
        for (var i = 0; i < controls.Count; i++)
            if (controls[i].Key == key)
                return true;
        return false;
    }

    private static bool ContainsKey(IReadOnlyList<RotationHotkey> hotkeys, string key)
    {
        for (var i = 0; i < hotkeys.Count; i++)
            if (hotkeys[i].Key == key)
                return true;
        return false;
    }

    public static FrameworkCombatToggle? FindOverlayToggle(string key,
        IReadOnlyList<UiControl> controls, IReadOnlyList<RotationHotkey> hotkeys)
    {
        if (key.StartsWith(KeyPrefix, StringComparison.Ordinal))
            foreach (var toggle in All)
                if (key == toggle.OverlayKey(controls, hotkeys))
                    return toggle;
        return null;
    }
}
