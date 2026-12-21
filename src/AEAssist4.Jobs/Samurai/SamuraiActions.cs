using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.Samurai;

/// <summary>国服 7.58 武士 PvE 稳定动作键与动作 ID 目录。</summary>
public static class SamuraiActions
{
    public const uint GyofuId = 36963;
    public const uint TengentsuId = 36962;

    // ── 单体连击与远程 ──
    public static readonly ActionCatalogEntry Hakaze = Gcd("hakaze", 7477, replace: true);
    public static readonly ActionCatalogEntry Jinpu = Gcd("jinpu", 7478);
    public static readonly ActionCatalogEntry Shifu = Gcd("shifu", 7479);
    public static readonly ActionCatalogEntry Yukikaze = Gcd("yukikaze", 7480);
    public static readonly ActionCatalogEntry Gekko = Gcd("gekko", 7481);
    public static readonly ActionCatalogEntry Kasha = Gcd("kasha", 7482);
    public static readonly ActionCatalogEntry Enpi = Gcd("enpi", 7486);

    // ── 群体连击 ──
    public static readonly ActionCatalogEntry Fuga = Gcd("fuga", 7483, Hostile, area: true);
    public static readonly ActionCatalogEntry Fuko = Gcd("fuko", 25780, Self, area: true);
    public static readonly ActionCatalogEntry Mangetsu = Gcd("mangetsu", 7484, Self, area: true);
    public static readonly ActionCatalogEntry Oka = Gcd("oka", 7485, Self, area: true);

    // ── 居合术、燕回返与奥义斩浪 ──
    public static readonly ActionCatalogEntry Higanbana = Gcd("higanbana", 7489, Hostile);
    public static readonly ActionCatalogEntry TenkaGoken = Gcd("tenka-goken", 7488, Self, area: true);
    public static readonly ActionCatalogEntry MidareSetsugekka = Gcd("midare-setsugekka", 7487, Hostile);
    public static readonly ActionCatalogEntry TendoGoken = Gcd("tendo-goken", 36965, Self, area: true);
    public static readonly ActionCatalogEntry TendoSetsugekka = Gcd("tendo-setsugekka", 36966, Hostile);
    public static readonly ActionCatalogEntry KaeshiGoken = Gcd("kaeshi-goken", 16485, Self, area: true);
    public static readonly ActionCatalogEntry KaeshiSetsugekka = Gcd("kaeshi-setsugekka", 16486, Hostile);
    public static readonly ActionCatalogEntry TendoKaeshiGoken = Gcd("tendo-kaeshi-goken", 36967, Self, area: true);
    public static readonly ActionCatalogEntry TendoKaeshiSetsugekka = Gcd("tendo-kaeshi-setsugekka", 36968, Hostile);
    public static readonly ActionCatalogEntry OgiNamikiri = Gcd("ogi-namikiri", 25781, Hostile, splash: true);
    public static readonly ActionCatalogEntry KaeshiNamikiri = Gcd("kaeshi-namikiri", 25782, Hostile, splash: true);

    // ── 剑气、剑压与爆发能力技 ──
    public static readonly ActionCatalogEntry Shinten = Ogcd("shinten", 7490, Hostile);
    public static readonly ActionCatalogEntry Kyuten = Ogcd("kyuten", 7491, Self, area: true);
    public static readonly ActionCatalogEntry Gyoten = Ogcd("gyoten", 7492, Hostile);
    public static readonly ActionCatalogEntry Yaten = Ogcd("yaten", 7493, Hostile);
    public static readonly ActionCatalogEntry Hagakure = Ogcd("hagakure", 7495, Self);
    public static readonly ActionCatalogEntry Guren = Ogcd("guren", 7496, Hostile, area: true);
    public static readonly ActionCatalogEntry Senei = Ogcd("senei", 16481, Hostile);
    public static readonly ActionCatalogEntry Meditate = Ogcd("meditate", 7497, Self);
    public static readonly ActionCatalogEntry MeikyoShisui = Ogcd("meikyo-shisui", 7499, Self) with { StartsBurst = true };
    public static readonly ActionCatalogEntry Ikishoten = Ogcd("ikishoten", 16482, Self) with { StartsBurst = true };
    public static readonly ActionCatalogEntry Shoha = Ogcd("shoha", 16487, Hostile, splash: true);
    public static readonly ActionCatalogEntry Zanshin = Ogcd("zanshin", 36964, Hostile, splash: true);

    // ── 个人减伤与近战职能技能 ──
    public static readonly ActionCatalogEntry ThirdEye = Ogcd("third-eye", 7498, Self, replace: true);
    public static readonly ActionCatalogEntry SecondWind = Ogcd("second-wind", 7541, Self);
    public static readonly ActionCatalogEntry LegSweep = Ogcd("leg-sweep", 7863, Hostile);
    public static readonly ActionCatalogEntry Bloodbath = Ogcd("bloodbath", 7542, Self);
    public static readonly ActionCatalogEntry Feint = Ogcd("feint", 7549, Hostile);
    public static readonly ActionCatalogEntry ArmsLength = Ogcd("arms-length", 7548, Self);
    public static readonly ActionCatalogEntry TrueNorth = Ogcd("true-north", 7546, Self);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        Hakaze, Jinpu, Shifu, Yukikaze, Gekko, Kasha, Enpi,
        Fuga, Fuko, Mangetsu, Oka,
        Higanbana, TenkaGoken, MidareSetsugekka, TendoGoken, TendoSetsugekka,
        KaeshiGoken, KaeshiSetsugekka, TendoKaeshiGoken, TendoKaeshiSetsugekka,
        OgiNamikiri, KaeshiNamikiri,
        Shinten, Kyuten, Gyoten, Yaten, Hagakure, Guren, Senei, Meditate, MeikyoShisui, Ikishoten, Shoha, Zanshin,
        ThirdEye, SecondWind, LegSweep, Bloodbath, Feint, ArmsLength, TrueNorth, Potion
    ]);

    /// <summary>校验解析后的动作 ID 是否属于指定条目的升级或替换链。</summary>
    public static bool Accepts(in ActionCatalogEntry entry, uint id) =>
        id == entry.CanonicalId
        || (entry.CanonicalId, id) is (7477, GyofuId) or (7498, TengentsuId);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target = Hostile,
        bool replace = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace) { IsOffensiveAoe = area, DealsAreaDamage = splash };

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target = Self,
        bool replace = false, bool area = false, bool splash = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace) { IsOffensiveAoe = area, DealsAreaDamage = splash };
}
