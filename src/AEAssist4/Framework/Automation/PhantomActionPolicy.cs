using AEAssist4.Config;
using static AEAssist4.Config.PhantomActionOption;

namespace AEAssist4.Framework.Automation;

// 从技能声明和旧配置或当前覆盖值读取生效选项。
internal readonly struct PhantomActionPolicy(PhantomAction action, Dictionary<PhantomActionOption, int>? overrides)
{
    public int this[PhantomActionOption key]
    {
        get
        {
            foreach (var option in action.Options)
                if (option.Key == key)
                    return overrides?.TryGetValue(key, out var value) == true
                        ? Math.Clamp(value, option.Min, option.Max) : option.Default;
            return 0;
        }
    }
}

// 每项参数的默认值和边界供调度与设置控件共同使用。
internal readonly record struct PhantomOptionDefinition(PhantomActionOption Key, int Default, int Min = 0, int Max = 100)
{
    public static PhantomOptionDefinition[] Describe(uint id, PhantomTrigger trigger, int parameter) => trigger switch
    {
        PhantomTrigger.SelfHeal => [new(HpAtMost, parameter)],
        PhantomTrigger.SelfRegen => [new(HpAtMost, 75)],
        PhantomTrigger.Chakra => [new(HpAtMost, parameter), new(MpAtMost, parameter)],
        PhantomTrigger.Heal when id == 41631 => [new(HpAtMost, parameter), new(SelfOnly, 0, 0, 1)],
        PhantomTrigger.Heal => [new(HpAtMost, parameter)],
        PhantomTrigger.ManaHeal => [new(MpAtMost, parameter), new(SelfOnly, 0, 0, 1)],
        PhantomTrigger.AreaHealTarget or PhantomTrigger.WhiteWind => [new(HpAtMost, 65)],
        PhantomTrigger.PartyHeal => [new(HpAtMost, 70)],
        PhantomTrigger.PartyElixir => [new(HpAtMost, 35), new(MpAtMost, 35)],
        PhantomTrigger.Attack when id == 41606 => [new(OnlyBoss, 1, 0, 1), new(OwnBuffOnly, 0, 0, 1)], // 扔钱
        PhantomTrigger.Attack when id == 41623 => [new(OnlyInstant, 1, 0, 1), new(OwnBuffOnly, 0, 0, 1)], // 魔彗星
        PhantomTrigger.Attack or PhantomTrigger.HpCostAttack => [new(OwnBuffOnly, 0, 0, 1)],
        _ => []
    };
}
