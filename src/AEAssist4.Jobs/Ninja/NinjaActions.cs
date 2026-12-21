using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.Ninja;

/// <summary>稳定动作键与国服 7.58 PvE 忍者动作 ID。</summary>
public static class NinjaActions
{
    public const uint DokumoriId = 36957;
    public const uint KunaisBaneId = 36958;
    public const uint DreamWithinADreamId = 3566;
    public const uint FumaShurikenId = 2265;
    public const uint KatonId = 2266;
    public const uint RaitonId = 2267;
    public const uint HyotonId = 2268;
    public const uint HutonId = 2269;
    public const uint DotonId = 2270;
    public const uint SuitonId = 2271;
    public const uint GokaMekkyakuId = 16491;
    public const uint HyoshoRanryuId = 16492;

    public static readonly ActionCatalogEntry SpinningEdge = Gcd("spinning-edge", 2240);
    public static readonly ActionCatalogEntry GustSlash = Gcd("gust-slash", 2242);
    public static readonly ActionCatalogEntry AeolianEdge = Gcd("aeolian-edge", 2255);
    public static readonly ActionCatalogEntry ArmorCrush = Gcd("armor-crush", 3563);
    public static readonly ActionCatalogEntry ThrowingDagger = Gcd("throwing-dagger", 2247);
    public static readonly ActionCatalogEntry DeathBlossom = Gcd("death-blossom", 2254, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry HakkeMujinsatsu = Gcd("hakke-mujinsatsu", 16488, Self) with { IsOffensiveAoe = true };

    public static readonly ActionCatalogEntry Ten = Gcd("ten", 2259, Self, replace: true);
    public static readonly ActionCatalogEntry Chi = Gcd("chi", 2261, Self, replace: true);
    public static readonly ActionCatalogEntry Jin = Gcd("jin", 2263, Self, replace: true);
    public static readonly ActionCatalogEntry Ninjutsu = Gcd("ninjutsu", 2260, Any, replace: true);

    public static readonly ActionCatalogEntry TcjFuma = Gcd("tcj-fuma-shuriken", 18873, Hostile);
    public static readonly ActionCatalogEntry TcjFumaChi = Gcd("tcj-fuma-chi", 18874, Hostile);
    public static readonly ActionCatalogEntry TcjFumaJin = Gcd("tcj-fuma-jin", 18875, Hostile);
    public static readonly ActionCatalogEntry TcjKaton = Gcd("tcj-katon", 18876, Hostile) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry TcjRaiton = Gcd("tcj-raiton", 18877, Hostile);
    public static readonly ActionCatalogEntry TcjHyoton = Gcd("tcj-hyoton", 18878, Hostile);
    public static readonly ActionCatalogEntry TcjHuton = Gcd("tcj-huton", 18879, Hostile) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry TcjDoton = Gcd("tcj-doton", 18880, Self) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry TcjSuiton = Gcd("tcj-suiton", 18881, Hostile);

    public static readonly ActionCatalogEntry ForkedRaiju = Gcd("forked-raiju", 25777, Hostile);
    public static readonly ActionCatalogEntry FleetingRaiju = Gcd("fleeting-raiju", 25778, Hostile);
    public static readonly ActionCatalogEntry PhantomKamaitachi = Gcd("phantom-kamaitachi", 25774, Hostile) with { DealsAreaDamage = true };

    public static readonly ActionCatalogEntry TrickAttack = Ogcd("trick-attack", 2258, Hostile, replace: true) with { StartsBurst = true, AreaDamageReplacementId = KunaisBaneId };
    public static readonly ActionCatalogEntry Mug = Ogcd("mug", 2248, Hostile, replace: true) with { StartsBurst = true, AreaDamageReplacementId = DokumoriId };
    public static readonly ActionCatalogEntry Assassinate = Ogcd("assassinate", 2246, Hostile, replace: true);
    public static readonly ActionCatalogEntry Kassatsu = Ogcd("kassatsu", 2264, Self) with { StartsBurst = true };
    public static readonly ActionCatalogEntry HellfrogMedium = Ogcd("hellfrog-medium", 7401, Hostile) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry DeathfrogMedium = Ogcd("deathfrog-medium", 36959, Hostile) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Bhavacakra = Ogcd("bhavacakra", 7402, Hostile);
    public static readonly ActionCatalogEntry ZeshoMeppo = Ogcd("zesho-meppo", 36960, Hostile);
    public static readonly ActionCatalogEntry TenChiJin = Ogcd("ten-chi-jin", 7403, Self) with { StartsBurst = true };
    public static readonly ActionCatalogEntry TenriJindo = Ogcd("tenri-jindo", 36961, Hostile) with { DealsAreaDamage = true };
    public static readonly ActionCatalogEntry Meisui = Ogcd("meisui", 16489, Self);
    public static readonly ActionCatalogEntry Bunshin = Ogcd("bunshin", 16493, Self) with { StartsBurst = true };

    public static readonly ActionCatalogEntry Hide = Ogcd("hide", 2245, Self);
    public static readonly ActionCatalogEntry Shukuchi = Ogcd("shukuchi", 2262, Ground);
    public static readonly ActionCatalogEntry ShadeShift = Ogcd("shade-shift", 2241, Self);
    public static readonly ActionCatalogEntry Feint = Ogcd("feint", 7549, Hostile);
    public static readonly ActionCatalogEntry TrueNorth = Ogcd("true-north", 7546, Self);
    public static readonly ActionCatalogEntry ArmsLength = Ogcd("arms-length", 7548, Self);
    public static readonly ActionCatalogEntry SecondWind = Ogcd("second-wind", 7541, Self);
    public static readonly ActionCatalogEntry Bloodbath = Ogcd("bloodbath", 7542, Self);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        SpinningEdge, GustSlash, AeolianEdge, ArmorCrush, ThrowingDagger, DeathBlossom, HakkeMujinsatsu,
        Ten, Chi, Jin, Ninjutsu,
        TcjFuma, TcjFumaChi, TcjFumaJin, TcjKaton, TcjRaiton, TcjHyoton, TcjHuton, TcjDoton, TcjSuiton,
        ForkedRaiju, FleetingRaiju, PhantomKamaitachi,
        TrickAttack, Mug, Assassinate, Kassatsu,
        HellfrogMedium, DeathfrogMedium, Bhavacakra, ZeshoMeppo,
        TenChiJin, TenriJindo, Meisui, Bunshin,
        Hide, Shukuchi, ShadeShift, Feint, TrueNorth, ArmsLength, SecondWind, Bloodbath, Potion
    ]);

    /// <summary>校验解析后的动作 ID 是否属于指定目录条目的合法升级或忍术演化形态。</summary>
    public static bool Accepts(in ActionCatalogEntry entry, uint id) =>
        id == entry.CanonicalId
        || (entry.CanonicalId, id) is (2248, DokumoriId)
            or (2258, KunaisBaneId)
            or (2246, DreamWithinADreamId)
            or (2259, 18805) or (2261, 18806) or (2263, 18807)
        || (entry.CanonicalId == 2260 && id is FumaShurikenId or KatonId or RaitonId
            or HyotonId or HutonId or DotonId or SuitonId or GokaMekkyakuId or HyoshoRanryuId);

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target = Hostile, bool replace = false) =>
        new(new(key), ActionKind.Gcd, id, target, replace);

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target = Self, bool replace = false) =>
        new(new(key), ActionKind.Ogcd, id, target, replace);
}
