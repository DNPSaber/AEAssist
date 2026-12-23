using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;

namespace AEAssist.ACR.BardAI;

/// <summary>诗人决策空间动作枚举（与 <see cref="BardActions.Defs"/> 下标严格一一对应）。</summary>
public enum BardAction : byte
{
    BurstShot,
    RefulgentArrow,
    CausticBite,
    Stormbite,
    IronJaws,
    ApexArrow,
    BlastArrow,
    ResonantArrow,
    RadiantEncore,
    Ladonsbite,
    Shadowbite,
    RagingStrikes,
    BattleVoice,
    RadiantFinale,
    Barrage,
    EmpyrealArrow,
    HeartbreakShot,
    RainOfDeath,
    Sidewinder,
    PitchPerfect,
    WanderersMinuet,
    MagesBallad,
    ArmysPaeon,
    Troubadour,
    NaturesMinne,
    WardensPaean,
    SecondWind,
    ArmsLength,
    HeadGraze,

    // 低级替换形态：1–99 级等级同步回退使用，升级后由宿主按解析 ID 自动判为不可用。
    HeavyShot,
    StraightShot,
    VenomousBite,
    Windbite,
    QuickNock,
    WideVolley,
    Bloodletter,
}

/// <summary>动作分类标签：用于控制面过滤、目录爆发标注与 AoE 判定。</summary>
[Flags]
public enum BardActionTag : ushort
{
    None = 0,
    Gcd = 1 << 0,
    Ogcd = 1 << 1,
    Dot = 1 << 2,
    DotRefresh = 1 << 3,
    Proc = 1 << 4,
    Aoe = 1 << 5,
    BurstBuff = 1 << 6,
    BurstCooldown = 1 << 7,
    Song = 1 << 8,
    Defensive = 1 << 9,
}

/// <summary>单个诗人动作的静态定义（键、规范 ID、目标兼容性、复唱与分类标签）。</summary>
public readonly record struct BardActionDef(
    BardAction Id,
    ActionCatalogKey Key,
    uint CanonicalId,
    ActionKind Kind,
    ActionTargetCompatibility Target,
    float RecastMs,
    byte Charges,
    BardActionTag Tags)
{
    /// <summary>是否按宿主解析出的替换动作 ID 判定就绪；低级形态需为真，升级形态保持假。</summary>
    public bool RequiresReplacementResolution { get; init; }
}

/// <summary>诗人动作目录与键查表的唯一定义处（零估值算术）。</summary>
public static class BardActions
{
    private const ActionTargetCompatibility Hostile = ActionTargetCompatibility.Hostile;
    private const ActionTargetCompatibility Friendly = ActionTargetCompatibility.Friendly;
    private const ActionTargetCompatibility Self = ActionTargetCompatibility.Self;

    /// <summary>动作槽位编译期容量（= <see cref="BardAction"/> 成员数）。</summary>
    public const int SlotCapacity = 36;

    /// <summary>爆发药目录键：物品 ID 由宿主按玩家设置解析（<c>CanonicalId = 0</c>）。</summary>
    public static readonly ActionCatalogKey PotionKey = new("potion");

    /// <summary>按 <see cref="BardAction"/> 下标索引的静态定义表。</summary>
    public static readonly BardActionDef[] Defs =
    [
        Gcd(BardAction.BurstShot, "burst-shot", BardActionIds.BurstShot, BardActionTag.Gcd),
        Gcd(BardAction.RefulgentArrow, "refulgent-arrow", BardActionIds.RefulgentArrow, BardActionTag.Gcd | BardActionTag.Proc),
        Gcd(BardAction.CausticBite, "caustic-bite", BardActionIds.CausticBite, BardActionTag.Gcd | BardActionTag.Dot),
        Gcd(BardAction.Stormbite, "stormbite", BardActionIds.Stormbite, BardActionTag.Gcd | BardActionTag.Dot),
        Gcd(BardAction.IronJaws, "iron-jaws", BardActionIds.IronJaws, BardActionTag.Gcd | BardActionTag.DotRefresh),
        Gcd(BardAction.ApexArrow, "apex-arrow", BardActionIds.ApexArrow, BardActionTag.Gcd),
        Gcd(BardAction.BlastArrow, "blast-arrow", BardActionIds.BlastArrow, BardActionTag.Gcd | BardActionTag.Proc),
        Gcd(BardAction.ResonantArrow, "resonant-arrow", BardActionIds.ResonantArrow, BardActionTag.Gcd | BardActionTag.Proc),
        Gcd(BardAction.RadiantEncore, "radiant-encore", BardActionIds.RadiantEncore, BardActionTag.Gcd | BardActionTag.Proc),
        Gcd(BardAction.Ladonsbite, "ladonsbite", BardActionIds.Ladonsbite, BardActionTag.Gcd | BardActionTag.Aoe),
        Gcd(BardAction.Shadowbite, "shadowbite", BardActionIds.Shadowbite, BardActionTag.Gcd | BardActionTag.Aoe | BardActionTag.Proc),

        Ogcd(BardAction.RagingStrikes, "raging-strikes", BardActionIds.RagingStrikes, 120_000f, 1, Self, BardActionTag.BurstBuff | BardActionTag.BurstCooldown),
        Ogcd(BardAction.BattleVoice, "battle-voice", BardActionIds.BattleVoice, 120_000f, 1, Self, BardActionTag.BurstBuff | BardActionTag.BurstCooldown),
        Ogcd(BardAction.RadiantFinale, "radiant-finale", BardActionIds.RadiantFinale, 110_000f, 1, Self, BardActionTag.BurstBuff | BardActionTag.BurstCooldown),
        Ogcd(BardAction.Barrage, "barrage", BardActionIds.Barrage, 120_000f, 1, Self, BardActionTag.BurstCooldown),
        Ogcd(BardAction.EmpyrealArrow, "empyreal-arrow", BardActionIds.EmpyrealArrow, 15_000f, 1, Hostile, BardActionTag.Ogcd),
        Ogcd(BardAction.HeartbreakShot, "heartbreak-shot", BardActionIds.HeartbreakShot, 15_000f, 3, Hostile, BardActionTag.Ogcd),
        Ogcd(BardAction.RainOfDeath, "rain-of-death", BardActionIds.RainOfDeath, 15_000f, 3, Hostile, BardActionTag.Ogcd | BardActionTag.Aoe),
        Ogcd(BardAction.Sidewinder, "sidewinder", BardActionIds.Sidewinder, 60_000f, 1, Hostile, BardActionTag.Ogcd),
        Ogcd(BardAction.PitchPerfect, "pitch-perfect", BardActionIds.PitchPerfect, 1_000f, 1, Hostile, BardActionTag.Ogcd),
        Ogcd(BardAction.WanderersMinuet, "wanderers-minuet", BardActionIds.WanderersMinuet, 120_000f, 1, Self, BardActionTag.Song),
        Ogcd(BardAction.MagesBallad, "mages-ballad", BardActionIds.MagesBallad, 120_000f, 1, Self, BardActionTag.Song),
        Ogcd(BardAction.ArmysPaeon, "armys-paeon", BardActionIds.ArmysPaeon, 120_000f, 1, Self, BardActionTag.Song),
        Ogcd(BardAction.Troubadour, "troubadour", BardActionIds.Troubadour, 90_000f, 1, Self, BardActionTag.Defensive),
        Ogcd(BardAction.NaturesMinne, "natures-minne", BardActionIds.NaturesMinne, 120_000f, 1, Self, BardActionTag.Defensive),
        Ogcd(BardAction.WardensPaean, "wardens-paean", BardActionIds.WardensPaean, 45_000f, 1, Friendly, BardActionTag.Defensive),
        Ogcd(BardAction.SecondWind, "second-wind", BardActionIds.SecondWind, 120_000f, 1, Self, BardActionTag.Defensive),
        Ogcd(BardAction.ArmsLength, "arms-length", BardActionIds.ArmsLength, 120_000f, 1, Self, BardActionTag.Defensive),
        Ogcd(BardAction.HeadGraze, "head-graze", BardActionIds.HeadGraze, 30_000f, 1, Hostile, BardActionTag.Defensive),

        // 低级替换形态：与宿主 BardActionTable 的替换链保持一致；升级后需按解析后的动作 ID 判定就绪。
        Gcd(BardAction.HeavyShot, "heavy-shot", BardActionIds.HeavyShot, BardActionTag.Gcd, replace: true),
        Gcd(BardAction.StraightShot, "straight-shot", BardActionIds.StraightShot, BardActionTag.Gcd | BardActionTag.Proc, replace: true),
        Gcd(BardAction.VenomousBite, "venomous-bite", BardActionIds.VenomousBite, BardActionTag.Gcd | BardActionTag.Dot, replace: true),
        Gcd(BardAction.Windbite, "windbite", BardActionIds.Windbite, BardActionTag.Gcd | BardActionTag.Dot, replace: true),
        Gcd(BardAction.QuickNock, "quick-nock", BardActionIds.QuickNock, BardActionTag.Gcd | BardActionTag.Aoe, replace: true),
        Gcd(BardAction.WideVolley, "wide-volley", BardActionIds.WideVolley, BardActionTag.Gcd | BardActionTag.Aoe | BardActionTag.Proc, replace: true),
        Ogcd(BardAction.Bloodletter, "bloodletter", BardActionIds.Bloodletter, 15_000f, 3, Hostile, BardActionTag.Ogcd, replace: true),
    ];

    private static readonly ActionCatalogEntry PotionEntry = new(
        PotionKey,
        ActionKind.Potion,
        CanonicalId: 0,
        ActionTargetCompatibility.Self,
        RequiresReplacementResolution: false);

    /// <summary>向宿主声明的动作目录条目（包含爆发药占位条目）。</summary>
    public static readonly ActionCatalogEntry[] Entries =
    [
        .. Defs.Where(static def => IsRoutineAction(def.Id)).Select(static def => new ActionCatalogEntry(
            def.Key, def.Kind, def.CanonicalId, def.Target, def.RequiresReplacementResolution)
        {
            StartsBurst = (def.Tags & BardActionTag.BurstCooldown) != 0,
            IsOffensiveAoe = IsPureAoeAction(def),
            DealsAreaDamage = IsSplashAreaAction(def),
        }),
        PotionEntry,
    ];

    /// <summary>只读动作目录：策略与宿主共用同一份采样边界。</summary>
    public static readonly ActionCatalog Catalog = new(Entries);

    // 紧跟 Defs 之后初始化：按目录顺序映射动作索引，支持热点 O(1) 访问。
    private static readonly ActionCatalogEntry[] CatalogEntriesByAction = BuildCatalogByAction();
    private static readonly Dictionary<string, BardAction> ByKey = BuildByKey();

    static BardActions()
    {
        var values = Enum.GetValues<BardAction>();
        if (values.Length != SlotCapacity || Defs.Length != SlotCapacity)
            throw new InvalidOperationException("BardAction enum and BardActions.Defs length mismatch.");

        for (var i = 0; i < values.Length; i++)
        {
            if ((int)values[i] != i || Defs[i].Id != values[i])
                throw new InvalidOperationException($"BardAction.{values[i]} must stay dense and aligned with BardActions.Defs.");
        }
    }

    /// <summary>按枚举下标读取动作静态定义。</summary>
    public static ref readonly BardActionDef Of(BardAction action) => ref Defs[(int)action];

    /// <summary>按枚举下标读取对应动作的目录条目（零分配）。</summary>
    public static ref readonly ActionCatalogEntry EntryOf(BardAction action) => ref CatalogEntriesByAction[(int)action];

    /// <summary>内丹由宿主「技能」页统一调度，不进诗人 ACR 动作目录。</summary>
    internal static bool IsRoutineAction(BardAction action) => action != BardAction.SecondWind;

    /// <summary>按目录字符串键反查动作；未知键返回 false。</summary>
    public static bool TryParseKey(string key, out BardAction action) => ByKey.TryGetValue(key, out action);

    /// <summary>按规范动作 ID 反查动作枚举。</summary>
    public static bool TryFindByCanonicalId(uint canonicalId, out BardAction action)
    {
        for (var index = 0; index < Defs.Length; index++)
        {
            if (Defs[index].CanonicalId != canonicalId)
                continue;
            action = (BardAction)index;
            return true;
        }

        action = default;
        return false;
    }

    private static bool IsPureAoeAction(BardActionDef def) => (def.Tags & BardActionTag.Aoe) != 0;

    private static bool IsSplashAreaAction(BardActionDef def) => def.Id is BardAction.ApexArrow
        or BardAction.BlastArrow
        or BardAction.ResonantArrow
        or BardAction.RadiantEncore
        or BardAction.PitchPerfect;

    private static ActionCatalogEntry[] BuildCatalogByAction()
    {
        var entries = new ActionCatalogEntry[Defs.Length];
        for (var i = 0; i < Defs.Length; i++)
        {
            var def = Defs[i];
            entries[i] = new ActionCatalogEntry(
                def.Key, def.Kind, def.CanonicalId, def.Target, def.RequiresReplacementResolution)
            {
                StartsBurst = (def.Tags & BardActionTag.BurstCooldown) != 0,
                IsOffensiveAoe = IsPureAoeAction(def),
                DealsAreaDamage = IsSplashAreaAction(def),
            };
        }

        return entries;
    }

    private static Dictionary<string, BardAction> BuildByKey()
    {
        var map = new Dictionary<string, BardAction>(Defs.Length, StringComparer.Ordinal);
        foreach (ref readonly var def in Defs.AsSpan())
        {
            if (IsRoutineAction(def.Id))
                map[def.Key.Value] = def.Id;
        }

        return map;
    }

    private static BardActionDef Gcd(BardAction id, string key, uint canonicalId, BardActionTag tags, bool replace = false) =>
        new(id, new ActionCatalogKey(key), canonicalId, ActionKind.Gcd, Hostile, BardJobFacts.GcdSlotMs, 1, tags | BardActionTag.Gcd)
        {
            RequiresReplacementResolution = replace,
        };

    private static BardActionDef Ogcd(BardAction id, string key, uint canonicalId, float recastMs, byte charges,
        ActionTargetCompatibility target, BardActionTag tags, bool replace = false) =>
        new(id, new ActionCatalogKey(key), canonicalId, ActionKind.Ogcd, target, recastMs, charges, tags | BardActionTag.Ogcd)
        {
            RequiresReplacementResolution = replace,
        };
}
