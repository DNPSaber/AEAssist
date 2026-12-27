using System.Collections.Immutable;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace AEAssist4.Framework.Automation;

/// <summary>博兹雅战线失落技能盒（Holster）条目枚举（对齐 Lumina <c>MYCTemporaryItem</c> 行号，共 99 项有效条目）。</summary>
public enum BozjaHolsterId : uint
{
    /// <summary>空槽位。</summary>
    None = 0,
    LostParalyze = 1,
    LostBanish = 2,
    LostManawall = 3,
    LostDispel = 4,
    LostStealth = 5,
    LostSpellforge = 6,
    LostSteelsting = 7,
    LostSwift = 8,
    LostProtect1 = 9,
    LostShell1 = 10,
    LostReflect = 11,
    LostStoneskin1 = 12,
    LostBravery = 13,
    LostFocus = 14,
    LostFontOfMagic = 15,
    LostFontOfSkill = 16,
    LostFontOfPower = 17,
    LostSlash = 18,
    LostDeath = 19,
    BannerNobleEnds = 20,
    BannerHonoredSacrifice = 21,
    BannerTirelessConviction = 22,
    BannerFirmResolve = 23,
    BannerSolemnClarity = 24,
    BannerHonedAcuity = 25,
    LostCure1 = 26,
    LostCure2 = 27,
    LostCure3 = 28,
    LostCure4 = 29,
    LostArise = 30,
    LostIncense = 31,
    LostFairTrade = 32,
    Mimic = 33,
    DynamisDice = 34,
    ResistancePhoenix = 35,
    ResistanceReraiser = 36,
    ResistancePotionKit = 37,
    ResistanceEtherKit = 38,
    ResistanceMedikit = 39,
    ResistancePotion = 40,
    EssenceAetherweaver = 41,
    EssenceMartialist = 42,
    EssenceSavior = 43,
    EssenceVeteran = 44,
    EssencePlatebearer = 45,
    EssenceGuardian = 46,
    EssenceOrdained = 47,
    EssenceSkirmisher = 48,
    EssenceWatcher = 49,
    EssenceProfane = 50,
    EssenceIrregular = 51,
    EssenceBreathtaker = 52,
    EssenceBloodsucker = 53,
    EssenceBeast = 54,
    EssenceTemplar = 55,
    DeepEssenceAetherweaver = 56,
    DeepEssenceMartialist = 57,
    DeepEssenceSavior = 58,
    DeepEssenceVeteran = 59,
    DeepEssencePlatebearer = 60,
    DeepEssenceGuardian = 61,
    DeepEssenceOrdained = 62,
    DeepEssenceSkirmisher = 63,
    DeepEssenceWatcher = 64,
    DeepEssenceProfane = 65,
    DeepEssenceIrregular = 66,
    DeepEssenceBreathtaker = 67,
    DeepEssenceBloodsucker = 68,
    DeepEssenceBeast = 69,
    DeepEssenceTemplar = 70,
    LostPerception = 71,
    LostSacrifice = 72,
    PureEssenceGambler = 73,
    PureEssenceElder = 74,
    PureEssenceDuelist = 75,
    PureEssenceFiendhunter = 76,
    PureEssenceIndomitable = 77,
    PureEssenceDivine = 78,
    LostFlareStar = 79,
    LostRendArmor = 80,
    LostSeraphStrike = 81,
    LostAethershield = 82,
    LostDervish = 83,
    Lodestone = 84,
    LostStoneskin2 = 85,
    LostBurst = 86,
    LostRampage = 87,
    LightCurtain = 88,
    LostReraise = 89,
    LostChainspell = 90,
    LostAssassination = 91,
    LostProtect2 = 92,
    LostShell2 = 93,
    LostBubble = 94,
    LostImpetus = 95,
    LostExcellence = 96,
    LostFullCure = 97,
    LostBloodRage = 98,
    ResistanceElixir = 99,
    /// <summary>枚举总数上限（非有效条目）。</summary>
    Count = 100
}

/// <summary>禁地优雷卡文理技能动作 ID 枚举（共 56 项有效动作）。</summary>
public enum EurekaActionId : uint
{
    /// <summary>空动作。</summary>
    None = 0,
    WisdomoftheAetherweaver = 12958,
    WisdomoftheMartialist = 12959,
    WisdomofthePlatebearer = 12960,
    WisdomoftheGuardian = 12961,
    WisdomoftheOrdained = 12962,
    WisdomoftheSkirmisher = 12963,
    WisdomoftheWatcher = 12964,
    WisdomoftheTemplar = 12965,
    WisdomoftheIrregular = 12966,
    WisdomoftheBreathtaker = 12967,
    SpiritoftheRemembered = 12968,
    ProtectL = 12969,
    ShellL = 12970,
    DeathL = 12971,
    FocusL = 12972,
    ParalyzeL = 12973,
    ParalyzeLIII = 12974,
    SwiftL = 12975,
    FeatherfootL = 12976,
    SpiritDartL = 12977,
    CatastropheL = 12978,
    DispelL = 12979,
    FeintL = 12980,
    StealthL = 12981,
    AetherialManipulationL = 12982,
    BackstepL = 12983,
    TranquilizerL = 12984,
    BloodbathL = 12985,
    RejuvenateL = 12986,
    HaymakerL = 12987,
    RapidRecastL = 12988,
    CureL = 12989,
    CureLII = 12990,
    StoneskinL = 12991,
    CureLIII = 12992,
    RegenL = 12993,
    EsunaL = 12994,
    IncenseL = 12995,
    RaiseL = 12996,
    BraveryL = 12997,
    SolidShieldL = 12998,
    SpellShieldL = 12999,
    ReflectL = 13000,
    SmiteL = 13001,
    RefreshL = 13002,
    BanishL = 13003,
    BanishLIII = 13004,
    MagicBurstL = 13005,
    DoubleEdgeL = 13006,
    EagleEyeShotL = 13007,
    PerceptionL = 14476,
    WisdomoftheElder = 14477,
    WisdomoftheDuelist = 14478,
    WisdomoftheFiendhunter = 14479,
    WisdomoftheIndomitable = 14480,
    SacrificeL = 14481
}

/// <summary>优雷卡 NM 触发条目（区域、地图 ID、名称、NM 的 BNpcNameId、前置小怪 BNpcNameId 与对应 FATE ID）。</summary>
public readonly record struct EurekaNmPrepEntry(
    string Zone,
    uint TerritoryId,
    string Name,
    uint NmNameId,
    uint PrepMobNameId,
    uint FateId);

/// <summary>博兹雅/扎杜诺尔单挑触发条目（区域、地图 ID、名称、单挑 Boss 的 BNpcNameId、前置小怪 BNpcNameId 与对应 FATE ID）。</summary>
public readonly record struct BozjaDuelPrepEntry(
    string Zone,
    uint TerritoryId,
    string Name,
    uint DuelNameId,
    uint PrepMobNameId,
    uint FateId);

/// <summary>探索区域（优雷卡/博兹雅/扎杜诺尔）动作与前置触发静态目录。</summary>
public static class ForayActionCatalog
{
    /// <summary>从失落技能盒取出技能时使用的基础技能 ID。</summary>
    public const uint SlotFromHolsterActionId = 21023u;

    /// <summary>优雷卡丰水之地触发“黄金角”前置怨灵的最低等级要求。</summary>
    public const int HydatosWraithMinLevel = 61;

    /// <summary>优雷卡丰水之地“黄金角”前置怨灵的 BNpcNameId。</summary>
    public const uint HydatosWraithPrepNameId = 8058u;

    /// <summary>通过 Lumina <c>MYCTemporaryItem</c> 将 <see cref="BozjaHolsterId"/> 映射为常规技能 ID 与技能盒调用技能 ID。</summary>
    public static bool TryBuildBozjaHolsterActionMap(
        IDataManager dataManager,
        out uint[] normalActions,
        out uint[] holsterActions)
    {
        ArgumentNullException.ThrowIfNull(dataManager);
        normalActions = new uint[(int)BozjaHolsterId.Count];
        holsterActions = new uint[(int)BozjaHolsterId.Count];

        if (dataManager.GetExcelSheet<MYCTemporaryItem>() is not { } sheet)
            return false;

        for (var i = 0; i < (int)BozjaHolsterId.Count; i++)
        {
            if (!sheet.TryGetRow((uint)i, out var row))
                continue;

            var actionId = row.Action.RowId;
            normalActions[i] = actionId;
            holsterActions[i] = row.Type == 2 ? actionId : SlotFromHolsterActionId;
        }
        return true;
    }

    /// <summary>优雷卡全部 64 个 NM 的前置小怪与 FATE 静态映射表（常风 20 / 恒冰 16 / 涌火 17 / 丰水 11）。</summary>
    public static readonly ImmutableArray<EurekaNmPrepEntry> EurekaNmPreps =
    [
        // 常风之地 (Anemos, Territory 732 / ZoneModule 283) — 20
        new("Anemos", 732u, "SabotenderCorrido", 7169u, 6816u, 1332u),
        new("Anemos", 732u, "LordOfAnemos", 7151u, 6820u, 1348u),
        new("Anemos", 732u, "Teles", 7170u, 6822u, 1333u),
        new("Anemos", 732u, "EmperorOfAnemos", 7166u, 6823u, 1328u),
        new("Anemos", 732u, "Callisto", 7157u, 6826u, 1344u),
        new("Anemos", 732u, "Number", 7160u, 6827u, 1347u),
        new("Anemos", 732u, "Jahannam", 7158u, 6983u, 1345u),
        new("Anemos", 732u, "Amemet", 7171u, 6831u, 1334u),
        new("Anemos", 732u, "Caym", 7167u, 6835u, 1335u),
        new("Anemos", 732u, "Bombadeel", 7168u, 6987u, 1336u),
        new("Anemos", 732u, "Serket", 7149u, 6837u, 1339u),
        new("Anemos", 732u, "JudgmentalJulika", 7165u, 6840u, 1346u),
        new("Anemos", 732u, "WhiteRider", 7173u, 7185u, 1343u),
        new("Anemos", 732u, "Polyphemus", 7172u, 6843u, 1337u),
        new("Anemos", 732u, "SimurghStrider", 7148u, 6845u, 1342u),
        new("Anemos", 732u, "KingHazmat", 7152u, 6974u, 1341u),
        new("Anemos", 732u, "Fafnir", 7150u, 6990u, 1331u),
        new("Anemos", 732u, "Amarok", 7177u, 6977u, 1340u),
        new("Anemos", 732u, "Lamashtu", 7147u, 6980u, 1338u),
        new("Anemos", 732u, "Pazuzu", 7143u, 6989u, 1329u),

        // 恒冰之地 (Pagos, Territory 763 / ZoneModule 581) — 16
        new("Pagos", 763u, "Taxim", 7535u, 7465u, 1369u),
        new("Pagos", 763u, "AshDragon", 7520u, 7434u, 1353u),
        new("Pagos", 763u, "Glavoid", 7516u, 7453u, 1354u),
        new("Pagos", 763u, "Anapos", 7497u, 7471u, 1355u),
        new("Pagos", 763u, "Hakutaku", 7518u, 7429u, 1366u),
        new("Pagos", 763u, "KingIgloo", 7503u, 7419u, 1357u),
        new("Pagos", 763u, "Asag", 7522u, 7431u, 1356u),
        new("Pagos", 763u, "Surabhi", 7512u, 7423u, 1352u),
        new("Pagos", 763u, "KingArthro", 7508u, 7450u, 1360u),
        new("Pagos", 763u, "Mindertaur", 7515u, 7442u, 1358u),
        new("Pagos", 763u, "HolyCow", 7499u, 7447u, 1361u),
        new("Pagos", 763u, "Hadhayosh", 7523u, 7460u, 1362u),
        new("Pagos", 763u, "Horus", 7524u, 7445u, 1359u),
        new("Pagos", 763u, "AngraMainyu", 7495u, 7420u, 1363u),
        new("Pagos", 763u, "CopycatCassie", 7505u, 7462u, 1365u),
        new("Pagos", 763u, "Louhi", 7529u, 7468u, 1364u),

        // 涌火之地 (Pyros, Territory 795 / ZoneModule 598) — 17
        new("Pyros", 795u, "Leucosia", 7759u, 7776u, 1388u),
        new("Pyros", 795u, "Flauros", 7753u, 7772u, 1389u),
        new("Pyros", 795u, "Sophist", 7740u, 7808u, 1390u),
        new("Pyros", 795u, "Graffiacane", 7736u, 7812u, 1391u),
        new("Pyros", 795u, "Askalaphos", 7742u, 7814u, 1392u),
        new("Pyros", 795u, "Batym", 7746u, 7779u, 1393u),
        new("Pyros", 795u, "Aetolus", 7754u, 7821u, 1394u),
        new("Pyros", 795u, "Lesath", 7726u, 7824u, 1395u),
        new("Pyros", 795u, "Eldthurs", 7727u, 7825u, 1396u),
        new("Pyros", 795u, "Iris", 7760u, 7830u, 1397u),
        new("Pyros", 795u, "Lamebrix", 7748u, 7832u, 1398u),
        new("Pyros", 795u, "Dux", 7756u, 7836u, 1399u),
        new("Pyros", 795u, "LumberJack", 7750u, 7837u, 1400u),
        new("Pyros", 795u, "Glaukopis", 7729u, 7841u, 1401u),
        new("Pyros", 795u, "YY", 7763u, 7845u, 1402u),
        new("Pyros", 795u, "Skoll", 7739u, 7848u, 1403u),
        new("Pyros", 795u, "Penthesilea", 7731u, 7846u, 1404u),

        // 丰水之地 (Hydatos, Territory 827 / ZoneModule 639) — 11
        new("Hydatos", 827u, "Khalamari", 8063u, 8024u, 1412u),
        new("Hydatos", 827u, "Stego", 8069u, 8028u, 1413u),
        new("Hydatos", 827u, "Molech", 8070u, 8031u, 1414u),
        new("Hydatos", 827u, "Piasa", 8073u, 8032u, 1415u),
        new("Hydatos", 827u, "Frostmane", 8072u, 8037u, 1416u),
        new("Hydatos", 827u, "Daphne", 7967u, 8038u, 1417u),
        new("Hydatos", 827u, "Golde", 7966u, 8058u, 1418u),
        new("Hydatos", 827u, "Leuke", 8068u, 8045u, 1419u),
        new("Hydatos", 827u, "Barong", 7965u, 8047u, 1420u),
        new("Hydatos", 827u, "Ceto", 7955u, 8050u, 1421u),
        new("Hydatos", 827u, "PW", 8061u, 8054u, 1423u),
    ];

    /// <summary>博兹雅南方战线与扎杜诺尔高原全部 6 场单挑的前置小怪与 FATE 静态映射表。</summary>
    public static readonly ImmutableArray<BozjaDuelPrepEntry> BozjaDuelPreps =
    [
        // 博兹雅南方战线 (ZoneModule 735) — 3
        new("Bozja", 920u, "Gabriel", 9398u, 9517u, 1601u),
        new("Bozja", 920u, "Lyon", 9409u, 9539u, 1608u),
        new("Bozja", 920u, "Menenius", 9695u, 9564u, 1625u),

        // 扎杜诺尔高原 (ZoneModule 778) — 3
        new("Zadnor", 975u, "Dabog", 9958u, 10131u, 1722u),
        new("Zadnor", 975u, "Menenius", 9695u, 10138u, 1727u),
        new("Zadnor", 975u, "Lyon", 9409u, 10160u, 1739u),
    ];
}
