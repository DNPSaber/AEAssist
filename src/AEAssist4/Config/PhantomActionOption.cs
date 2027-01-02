namespace AEAssist4.Config;

// 按实际技能 ID 持久化的选项键。未保存的选项使用各技能自己的默认值。
public enum PhantomActionOption
{
    HpAtMost,
    MpAtMost,
    SelfOnly,
    OnlyInstant,
    OnlyBoss,
    OwnBuffOnly
}
