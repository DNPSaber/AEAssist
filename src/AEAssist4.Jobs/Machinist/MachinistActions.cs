using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Machinist;

/// <summary>把机工动作事实接到宿主目录；键独立于客户端的热键栏替换。</summary>
public static class MachinistActions
{
    /// <summary>热分裂弹。</summary>
    public static readonly ActionCatalogEntry Split = Gcd("heated-split-shot", MachinistJobFacts.SplitShot, resolve: true);
    /// <summary>热独头弹。</summary>
    public static readonly ActionCatalogEntry Slug = Gcd("heated-slug-shot", MachinistJobFacts.SlugShot, resolve: true);
    /// <summary>热狙击弹。</summary>
    public static readonly ActionCatalogEntry Clean = Gcd("heated-clean-shot", MachinistJobFacts.CleanShot, resolve: true);
    /// <summary>钻头。</summary>
    public static readonly ActionCatalogEntry Drill = Gcd("drill", MachinistJobFacts.Drill);
    /// <summary>空气锚。</summary>
    public static readonly ActionCatalogEntry Anchor = Gcd("air-anchor", MachinistJobFacts.HotShot, resolve: true);
    /// <summary>回转飞锯。</summary>
    public static readonly ActionCatalogEntry ChainSaw = Gcd("chain-saw", MachinistJobFacts.ChainSaw, resolve: true) with { DealsAreaDamage = true };
    /// <summary>掘地飞轮。</summary>
    public static readonly ActionCatalogEntry Excavator = Gcd("excavator", MachinistJobFacts.Excavator) with { DealsAreaDamage = true };
    /// <summary>全金属爆发。</summary>
    public static readonly ActionCatalogEntry FullMetal = Gcd("full-metal-field", MachinistJobFacts.FullMetalField) with { DealsAreaDamage = true };
    /// <summary>烈焰弹。</summary>
    public static readonly ActionCatalogEntry HeatShot = Gcd("blazing-shot", MachinistJobFacts.HeatBlast, resolve: true);
    /// <summary>散射。</summary>
    public static readonly ActionCatalogEntry Spread = Gcd("scattergun", MachinistJobFacts.SpreadShot, resolve: true) with { IsOffensiveAoe = true };
    /// <summary>自动弩。</summary>
    public static readonly ActionCatalogEntry Crossbow = Gcd("auto-crossbow", MachinistJobFacts.AutoCrossbow) with { IsOffensiveAoe = true };
    /// <summary>毒菌冲击。</summary>
    public static readonly ActionCatalogEntry Bioblaster = Gcd("bioblaster", MachinistJobFacts.Bioblaster) with { IsOffensiveAoe = true };
    /// <summary>整备。</summary>
    public static readonly ActionCatalogEntry Reassemble = Ogcd("reassemble", MachinistJobFacts.Reassemble, self: true) with { StartsBurst = true };
    /// <summary>野火。</summary>
    public static readonly ActionCatalogEntry Wildfire = Ogcd("wildfire", MachinistJobFacts.Wildfire, resolve: true) with { StartsBurst = true };
    /// <summary>枪管加热。</summary>
    public static readonly ActionCatalogEntry Barrel = Ogcd("barrel-stabilizer", MachinistJobFacts.BarrelStabilizer, self: true) with { StartsBurst = true };
    /// <summary>超荷。</summary>
    public static readonly ActionCatalogEntry Hypercharge = Ogcd("hypercharge", MachinistJobFacts.Hypercharge, self: true);
    /// <summary>后式自走人偶。</summary>
    public static readonly ActionCatalogEntry Robot = Ogcd("automaton-queen", MachinistJobFacts.RookAutoturret, self: true, resolve: true);
    /// <summary>超档指令，随等级从车式浮空炮升级为后式自走人偶。</summary>
    public static readonly ActionCatalogEntry Overdrive = Ogcd("queen-overdrive", MachinistJobFacts.RookOverdrive, resolve: true);
    /// <summary>双炎弹。</summary>
    public static readonly ActionCatalogEntry Gauss = Ogcd("double-check", MachinistJobFacts.GaussRound, resolve: true)
        with { AreaDamageReplacementId = MachinistJobFacts.DoubleCheck };
    /// <summary>将死。</summary>
    public static readonly ActionCatalogEntry Ricochet = Ogcd("checkmate", MachinistJobFacts.Ricochet, resolve: true) with { DealsAreaDamage = true };
    /// <summary>策动。</summary>
    public static readonly ActionCatalogEntry Tactician = Ogcd("tactician", MachinistJobFacts.Tactician, self: true);
    /// <summary>武装解除。</summary>
    public static readonly ActionCatalogEntry Dismantle = Ogcd("dismantle", MachinistJobFacts.Dismantle);
    /// <summary>亲疏自行。</summary>
    public static readonly ActionCatalogEntry ArmsLength = Ogcd("arms-length", MachinistJobFacts.ArmsLength, self: true);
    /// <summary>伤头。</summary>
    public static readonly ActionCatalogEntry HeadGraze = Ogcd("head-graze", 7551);
    /// <summary>爆发药（按宿主物品配置解析实际道具 ID）。</summary>
    public static readonly ActionCatalogEntry Potion = new(new("potion"), ActionKind.Potion, 0, ActionTargetCompatibility.Self, false);

    /// <summary>机工士 PvE 动作目录。</summary>
    public static readonly ActionCatalog Catalog = new([
        Split, Slug, Clean, Drill, Anchor, ChainSaw, Excavator, FullMetal, HeatShot, Spread, Crossbow, Bioblaster,
        Reassemble, Wildfire, Barrel, Hypercharge, Robot, Overdrive, Gauss, Ricochet, Tactician, Dismantle, ArmsLength, HeadGraze, Potion]);

    /// <summary>接受同一动作的等级升级，排除姿态替换里的引爆、超档等其他动作。</summary>
    public static bool Accepts(ActionCatalogEntry entry, uint id)
        => id == entry.CanonicalId || id == MachinistJobFacts.UpgradeOf(entry.CanonicalId);

    private static ActionCatalogEntry Gcd(string key, uint id, bool resolve = false)
        => new(new(key), ActionKind.Gcd, id, ActionTargetCompatibility.Hostile, resolve);

    private static ActionCatalogEntry Ogcd(string key, uint id, bool self = false, bool resolve = false)
        => new(new(key), ActionKind.Ogcd, id, self ? ActionTargetCompatibility.Self : ActionTargetCompatibility.Hostile, resolve);
}
