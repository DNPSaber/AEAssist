using System.Collections.Frozen;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 减伤状态表：状态 ID → 玩家减伤 / 敌方伤害下降的百分比（0–1）。
/// 数值取自游戏内技能说明与 Better Deaths（MIT）的 DefensiveStatusDefinitions（2026-11 版），随版本维护。
/// 同源/互斥状态共用 Group（1–64），预测时每组最多计一次；PreventsDeath 表示只保不死、不免疫伤害；
/// Persistent 表示区域/引导光环，真机以 RemainingMs == 0 表示持续生效。
/// </summary>
internal static class DefensiveMitigationTable
{
    /// <summary>单条状态的减伤画像；百分比均按 0–1 存。</summary>
    internal readonly record struct MitigationProfile(
        float All, float Physical, float Magical, bool Invulnerable = false, bool PreventsDeath = false,
        ushort Group = 0, bool Persistent = false);

    private static readonly FrozenDictionary<uint, MitigationProfile> IncomingStatuses = BuildIncoming();
    private static readonly FrozenDictionary<uint, MitigationProfile> OutgoingStatuses = BuildOutgoing();

    /// <summary>查玩家身上的减伤状态；未知状态返回 false。</summary>
    internal static bool TryGetIncoming(uint statusId, out MitigationProfile profile) =>
        IncomingStatuses.TryGetValue(statusId, out profile);

    /// <summary>查施法者身上的伤害下降状态（雪仇/牵制/昏乱/武装解除）；未知状态返回 false。</summary>
    internal static bool TryGetOutgoing(uint statusId, out MitigationProfile profile) =>
        OutgoingStatuses.TryGetValue(statusId, out profile);

    private static void Add(Dictionary<uint, MitigationProfile> map, MitigationProfile profile, params uint[] statusIds)
    {
        foreach (var statusId in statusIds)
            map[statusId] = profile;
    }

    private static FrozenDictionary<uint, MitigationProfile> BuildIncoming()
    {
        var map = new Dictionary<uint, MitigationProfile>(128);
        // 共通与极限技
        Add(map, new(0.20f, 0f, 0f, Group: 1), 71, 1191, 1978, 4168); // 铁壁
        Add(map, new(0.20f, 0f, 0f), 194);
        Add(map, new(0.40f, 0f, 0f), 195);
        Add(map, new(0.80f, 0f, 0f), 196, 863);
        // 骑士
        Add(map, new(0.15f, 0f, 0f), 1856, 2674, 2675);
        Add(map, new(0.30f, 0f, 0f), 74);
        Add(map, new(0.40f, 0f, 0f), 3829);
        Add(map, new(0.10f, 0f, 0f), 1174, 2020);
        // 武装戍卫给队友的 15% 全减；1175 对骑士自身是格挡，不计固定减伤。1176 为引导光环，真机报 RemainingMs == 0。
        Add(map, new(0.15f, 0f, 0f, Persistent: true), 1176);
        Add(map, new(0f, 0f, 0f, Invulnerable: true), 82, 1302);
        // 战士
        Add(map, new(0.10f, 0f, 0f), 735, 2678, 1858, 2062, 2679);
        Add(map, new(0.30f, 0f, 0f), 89);
        Add(map, new(0.40f, 0f, 0f), 3832);
        Add(map, new(0f, 0f, 0f, PreventsDeath: true), 409, 1304);
        // 暗黑骑士
        Add(map, new(0f, 0.10f, 0.20f), 746);
        Add(map, new(0f, 0.05f, 0.10f, Group: 8), 1894, 2171);
        Add(map, new(0.30f, 0f, 0f), 747);
        Add(map, new(0.40f, 0f, 0f), 3835);
        Add(map, new(0.10f, 0f, 0f), 2682);
        Add(map, new(0f, 0f, 0f, PreventsDeath: true), 810, 811, 3255, 3039);
        Add(map, new(0.80f, 0f, 0f), 864);
        // 绝枪战士
        Add(map, new(0.10f, 0f, 0f), 1832);
        Add(map, new(0.30f, 0f, 0f), 1834);
        Add(map, new(0.40f, 0f, 0f), 3838);
        Add(map, new(0.15f, 0f, 0f), 1840, 2683, 4295, 2684);
        Add(map, new(0f, 0.05f, 0.10f, Group: 9), 1839, 2000);
        Add(map, new(0f, 0f, 0f, Invulnerable: true), 1836);
        Add(map, new(0.80f, 0f, 0f), 1931);
        // 白魔法师
        Add(map, new(0.10f, 0f, 0f, Group: 2), 1872, 1873, 3985); // 节制：自身与团队状态同源，只计一次
        Add(map, new(0.10f, 0f, 0f), 1219);
        Add(map, new(0.15f, 0f, 0f), 2708);
        // 学者
        // 野战治疗阵：光环与施放者状态同源；299 是场地光环，真机报 RemainingMs == 0。
        Add(map, new(0.10f, 0f, 0f, Group: 3), 298, 1944, 2637, 2638);
        Add(map, new(0.10f, 0f, 0f, Group: 3, Persistent: true), 299);
        Add(map, new(0.10f, 0f, 0f), 2711);
        Add(map, new(0f, 0f, 0.05f, Group: 10), 317, 1875);
        // 占星术士
        Add(map, new(0.10f, 0f, 0f, Persistent: true), 849); // 命运之轮：引导光环，真机报 RemainingMs == 0
        Add(map, new(0.10f, 0f, 0f), 2283, 1206, 2717, 3896);
        Add(map, new(0.10f, 0f, 0f, Group: 11), 830, 1339, 3890);
        // 贤者
        Add(map, new(0.10f, 0f, 0f), 2618, 2619, 3003);
        // 近战
        Add(map, new(0.20f, 0f, 0f, Group: 12), 1179, 1310, 2008);
        Add(map, new(0.10f, 0f, 0f), 1232, 3853, 3854);
        // 远敏
        Add(map, new(0.15f, 0f, 0f), 1934, 1826);
        Add(map, new(0.15f, 0f, 0f, Group: 13), 1951, 2177);
        // 法系
        Add(map, new(0f, 0f, 0.10f), 2707, 3240);
        return map.ToFrozenDictionary();
    }

    private static FrozenDictionary<uint, MitigationProfile> BuildOutgoing()
    {
        var map = new Dictionary<uint, MitigationProfile>(4);
        Add(map, new(0f, 0.05f, 0.10f), 1203); // 昏乱
        Add(map, new(0f, 0.10f, 0.05f), 1195); // 牵制
        Add(map, new(0.10f, 0f, 0f), 1193); // 雪仇
        Add(map, new(0.10f, 0f, 0f), 860); // 武装解除
        return map.ToFrozenDictionary();
    }
}
