using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.CombatRoutine.Contracts.ActionTargetCompatibility;

namespace AEAssist4.Jobs.Beastmaster;

/// <summary>驯兽师（7.56/7.58）稳定动作键与国服 PvE 动作 ID 目录。</summary>
public static class BeastmasterActions
{
    public static readonly ActionCatalogEntry Smash = Gcd("smash", 44879);
    public static readonly ActionCatalogEntry Capture = Gcd("capture", 44880);
    public static readonly ActionCatalogEntry Battlehorn1 = Ogcd("battlehorn-1", 44881);
    public static readonly ActionCatalogEntry Inspect = Ogcd("inspect", 44882, Hostile);
    public static readonly ActionCatalogEntry Bite = Gcd("bite", 44883);
    public static readonly ActionCatalogEntry MountainBuster = Axe("mountain-buster", 44884, 44930);
    public static readonly ActionCatalogEntry ShieldSplitter = Gcd("shield-splitter", 44885);
    public static readonly ActionCatalogEntry BeastTech = Gcd("beast-tech", 44886, Self);
    public static readonly ActionCatalogEntry ColdWind = Axe("cold-wind", 44887, 44931);
    public static readonly ActionCatalogEntry SpinningAxe = Axe("spinning-axe", 44888, 44932);
    public static readonly ActionCatalogEntry GaleAxe = Axe("gale-axe", 44889, 44933);
    public static readonly ActionCatalogEntry Release = Ogcd("release", 44890);
    public static readonly ActionCatalogEntry FinalSting = Ogcd("final-sting", 44891, Hostile) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Battlehorn2 = Ogcd("battlehorn-2", 44892);
    public static readonly ActionCatalogEntry ShieldBash = Ogcd("shield-bash", 44893, Hostile) with { IsOffensiveAoe = true };
    public static readonly ActionCatalogEntry Battlehorn3 = Ogcd("battlehorn-3", 44894);
    public static readonly ActionCatalogEntry Borrow = Ogcd("borrow", 44895);
    public static readonly ActionCatalogEntry Cheering = Ogcd("cheering", 44904);
    public static readonly ActionCatalogEntry Encouragement = Ogcd("encouragement", 44905);
    public static readonly ActionCatalogEntry SignatureMove = Ogcd("signature-move", 47093, Hostile);
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, Self, false);

    public static readonly ActionCatalog Catalog = new([
        Smash, Bite, ShieldSplitter,
        MountainBuster, ColdWind, SpinningAxe, GaleAxe,
        Battlehorn1, Battlehorn2, Battlehorn3,
        SignatureMove, Release, Borrow, BeastTech,
        ShieldBash, Encouragement, Cheering, FinalSting,
        Capture, Inspect, Potion
    ]);

    /// <summary>校验解析后的原生动作 ID 是否命中目录条目。</summary>
    public static bool Accepts(in ActionCatalogEntry entry, uint id) =>
        id == entry.CanonicalId || (entry.AoeReplacementId != 0 && id == entry.AoeReplacementId);

    /// <summary>判断强化斧是否附带突进。</summary>
    public static bool IsDashAxe(uint id) =>
        id == MountainBuster.AoeReplacementId || id == ColdWind.AoeReplacementId;

    /// <summary>判断动作是否为满技力时的强化斧。</summary>
    public static bool IsUpgradedAxe(uint id) =>
        IsDashAxe(id) || id == SpinningAxe.AoeReplacementId || id == GaleAxe.AoeReplacementId;

    /// <summary>返回当前斧技能的选敌距离上限。</summary>
    public static float AxeRange(uint id) =>
        id == GaleAxe.AoeReplacementId ? BeastmasterJobFacts.UpgradedGaleAxeRange
        : IsUpgradedAxe(id) ? BeastmasterJobFacts.UpgradedInstinctualRange
        : BeastmasterJobFacts.MeleeRange;

    // 50 级满技力时，四把斧均可替换为对应的范围攻击。
    private static ActionCatalogEntry Axe(string key, uint id, uint upgraded) =>
        Gcd(key, id) with { RequiresReplacementResolution = true, AoeReplacementId = upgraded };

    private static ActionCatalogEntry Gcd(string key, uint id, ActionTargetCompatibility target = Hostile) =>
        new(new(key), ActionKind.Gcd, id, target, false);

    private static ActionCatalogEntry Ogcd(string key, uint id, ActionTargetCompatibility target = Self) =>
        new(new(key), ActionKind.Ogcd, id, target, false);
}
