namespace AEAssist4.Framework.MemApi;

/// <summary>深层迷宫（死宫/天之御柱/正统优雷卡/朝圣交错路）魔土器与原初器枚举。</summary>
public enum PomanderId : uint
{
    /// <summary>空槽位。</summary>
    None = 0,

    // 死者宫殿 / 天之御柱（PotD / HoH）
    /// <summary>咒印解除。</summary>
    Safety = 1,
    /// <summary>全景。</summary>
    Sight = 2,
    /// <summary>强化自身。</summary>
    Strength = 3,
    /// <summary>强化防御。</summary>
    Steel = 4,
    /// <summary>宝箱增加。</summary>
    Affluence = 5,
    /// <summary>减少敌人。</summary>
    Flight = 6,
    /// <summary>改变敌人。</summary>
    Alteration = 7,
    /// <summary>解除弱化。</summary>
    Purity = 8,
    /// <summary>运气上升。</summary>
    Fortune = 9,
    /// <summary>形态变化。</summary>
    Witching = 10,
    /// <summary>魔法效果解除。</summary>
    Serenity = 11,
    /// <summary>曼提克化（仅死宫）。</summary>
    Rage = 12,
    /// <summary>梦魔化（仅死宫）。</summary>
    Lust = 13,
    /// <summary>财宝感知。</summary>
    Intuition = 14,
    /// <summary>重生。</summary>
    Raising = 15,
    /// <summary>天使化（仅死宫）。</summary>
    Resolution = 16,
    /// <summary>弱化敌人（仅天之御柱）。</summary>
    Frailty = 17,
    /// <summary>隐身（仅天之御柱）。</summary>
    Concealment = 18,
    /// <summary>石化（仅天之御柱）。</summary>
    Petrification = 19,

    // 正统优雷卡（EO）原初器
    /// <summary>原初·减速。</summary>
    ProtoLethargy = 20,
    /// <summary>原初·风暴。</summary>
    ProtoStorms = 21,
    /// <summary>原初·恐惧。</summary>
    ProtoDread = 22,
    /// <summary>原初·咒印解除。</summary>
    ProtoSafety = 23,
    /// <summary>原初·全景。</summary>
    ProtoSight = 24,
    /// <summary>原初·强化自身。</summary>
    ProtoStrength = 25,
    /// <summary>原初·强化防御。</summary>
    ProtoSteel = 26,
    /// <summary>原初·宝箱增加。</summary>
    ProtoAffluence = 27,
    /// <summary>原初·减少敌人。</summary>
    ProtoFlight = 28,
    /// <summary>原初·改变敌人。</summary>
    ProtoAlteration = 29,
    /// <summary>原初·解除弱化。</summary>
    ProtoPurity = 30,
    /// <summary>原初·运气上升。</summary>
    ProtoFortune = 31,
    /// <summary>原初·形态变化。</summary>
    ProtoWitching = 32,
    /// <summary>原初·魔法效果解除。</summary>
    ProtoSerenity = 33,
    /// <summary>原初·财宝感知。</summary>
    ProtoIntuition = 34,
    /// <summary>原初·重生。</summary>
    ProtoRaising = 35,

    // 朝圣交错路（PT）
    /// <summary>加速。</summary>
    Haste = 36,
    /// <summary>净化。</summary>
    Purification = 37,
    /// <summary>奉献。</summary>
    Devotion = 38,

    /// <summary>枚举总数上限（非有效 ID）。</summary>
    Count = 39
}
