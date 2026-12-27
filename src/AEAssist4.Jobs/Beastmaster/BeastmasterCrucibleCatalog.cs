namespace AEAssist4.Jobs.Beastmaster;

/// <summary>驯兽师试炼道具枚举（对应 BossModReborn <c>CrucibleID</c>，含 68 种硬编码道具）。</summary>
public enum CrucibleItemId : uint
{
    /// <summary>无道具。</summary>
    None = 0,
    G1BeastPotion,
    G2BeastPotion,
    G3BeastPotion,
    G4BeastPotion,
    G1CrucibleAsh,
    G2CrucibleAsh,
    G3CrucibleAsh,
    CrucibleAntidote,
    CrucibleNeedle,
    CrucibleEyeDrops,
    G1AntipoisonSoulSerum,
    G2AntipoisonSoulSerum,
    G1AntiparalysisSoulSerum,
    G2AntiparalysisSoulSerum,
    G1AntiblindSoulSerum,
    G2AntiblindSoulSerum,
    G1AntipetrificationSoulSerum,
    G2AntipetrificationSoulSerum,
    G1AntisleepSoulSerum,
    G2AntisleepSoulSerum,
    BlessedHorn,
    BeastlySmokebomb,
    G1BeastmasterReraiser,
    G2BeastmasterReraiser,
    ThiefsEye,
    MerchantsEye,
    CrucibleTannin,
    CrucibleStimulant,
    PotionOfTemperedStrength,
    PotionOfFeralStrength,
    PotionOfTemperedMagic,
    PotionOfFeralMagic,
    PotionOfTemperedIntensity,
    PotionOfFeralIntensity,
    PotionOfTemperedEvasion,
    PotionOfFeralEvasion,
    PotionOfTemperedConstitution,
    PotionOfFeralConstitution,
    PotionOfBreathtakingSwiftness,
    CrucibleFeather,
    G1WildfireWeakener,
    G2WildfireWeakener,
    G1WildwaveWeakener,
    G2WildwaveWeakener,
    G1WildearthWeakener,
    G2WildearthWeakener,
    G1WildthunderWeakener,
    G2WildthunderWeakener,
    G1WildgaleWeakener,
    G2WildgaleWeakener,
    G1WildfreezeWeakener,
    G2WildfreezeWeakener,
    FangOfFire,
    FangOfIce,
    FangOfWater,
    FangOfLightning,
    FangOfEarth,
    FangOfWind,
    VampiricFang,
    VampiricEssence,
    TomeOfReflection,
    TomeOfTheImpervious,
    TemporalSand,
    CelestialSand,
    BeastPotionKit,
    BeastRemedyKit,
    SpellforgeTome,
    SteelstingTome,
    /// <summary>枚举总数上限。</summary>
    Count
}

/// <summary>驯兽师兽族亲和类型（对应 BossModReborn <c>BST.Kinship</c>）。</summary>
public enum BeastmasterKinship : byte
{
    /// <summary>无。</summary>
    None = 0,
    /// <summary>百兽。</summary>
    Beast = 1,
    /// <summary>妖虫。</summary>
    Vile = 2,
    /// <summary>飞云。</summary>
    Cloud = 3,
    /// <summary>草木。</summary>
    Seed = 4,
    /// <summary>水波。</summary>
    Wave = 5,
    /// <summary>甲鳞。</summary>
    Scale = 6,
    /// <summary>魂灵。</summary>
    Soul = 7,
    /// <summary>烬灰。</summary>
    Ash = 8
}

/// <summary>驯兽师宠物绝技倾向（对应 BossModReborn <c>ActionAffinity</c>）。</summary>
public enum BeastmasterTrickAffinity : byte
{
    /// <summary>无倾向。</summary>
    None = 0,
    /// <summary>猛（红）。</summary>
    Red = 1,
    /// <summary>坚（蓝）。</summary>
    Blue = 2,
    /// <summary>魔（黄）。</summary>
    Yellow = 3,
    /// <summary>翔（绿）。</summary>
    Green = 4
}

/// <summary>不屈试炼对手推荐兽族亲和条目。</summary>
public readonly record struct PreferredKinshipEntry(
    string Board,
    string OpponentClass,
    uint GroupId,
    uint NameId,
    BeastmasterKinship Kinship,
    string Reason);

/// <summary>驯兽师不屈试炼静态目录：68 种道具技能映射、XBMItem 行偏移、47 条推荐亲和与 50 只宠物绝技倾向。</summary>
public static class BeastmasterCrucibleCatalog
{
    /// <summary>XBMItem 表行号偏移（RowId = 75 + (uint)CrucibleItemId）。</summary>
    public const uint XbmItemRowOffset = 75u;

    /// <summary>硬编码道具数量（不含 <see cref="CrucibleItemId.None"/>）。</summary>
    public const int HardcodedItemCount = 68;

    /// <summary>推荐亲和条目总数（覆盖 31 个对手）。</summary>
    public const int PreferredKinshipCount = 47;

    /// <summary>宠物绝技倾向数量（不含下标 0 占位）。</summary>
    public const int TrickAffinityCount = 50;

    private static readonly uint[] SpellIds =
    [
        0u, // None
        46959u, // G1BeastPotion
        46960u, // G2BeastPotion
        46961u, // G3BeastPotion
        46962u, // G4BeastPotion
        46963u, // G1CrucibleAsh
        46964u, // G2CrucibleAsh
        46965u, // G3CrucibleAsh
        46966u, // CrucibleAntidote
        46967u, // CrucibleNeedle
        46968u, // CrucibleEyeDrops
        46969u, // G1AntipoisonSoulSerum
        46970u, // G2AntipoisonSoulSerum
        46971u, // G1AntiparalysisSoulSerum
        46972u, // G2AntiparalysisSoulSerum
        46973u, // G1AntiblindSoulSerum
        46974u, // G2AntiblindSoulSerum
        46975u, // G1AntipetrificationSoulSerum
        46976u, // G2AntipetrificationSoulSerum
        46977u, // G1AntisleepSoulSerum
        46978u, // G2AntisleepSoulSerum
        46979u, // BlessedHorn
        46980u, // BeastlySmokebomb
        46981u, // G1BeastmasterReraiser
        46982u, // G2BeastmasterReraiser
        46983u, // ThiefsEye
        46984u, // MerchantsEye
        46985u, // CrucibleTannin
        46986u, // CrucibleStimulant
        46987u, // PotionOfTemperedStrength
        48376u, // PotionOfFeralStrength
        46988u, // PotionOfTemperedMagic
        48377u, // PotionOfFeralMagic
        46989u, // PotionOfTemperedIntensity
        48378u, // PotionOfFeralIntensity
        46990u, // PotionOfTemperedEvasion
        48379u, // PotionOfFeralEvasion
        46991u, // PotionOfTemperedConstitution
        48380u, // PotionOfFeralConstitution
        46992u, // PotionOfBreathtakingSwiftness
        46993u, // CrucibleFeather
        46994u, // G1WildfireWeakener
        46995u, // G2WildfireWeakener
        46996u, // G1WildwaveWeakener
        46997u, // G2WildwaveWeakener
        46998u, // G1WildearthWeakener
        46999u, // G2WildearthWeakener
        47000u, // G1WildthunderWeakener
        47001u, // G2WildthunderWeakener
        47002u, // G1WildgaleWeakener
        47003u, // G2WildgaleWeakener
        47004u, // G1WildfreezeWeakener
        47005u, // G2WildfreezeWeakener
        47006u, // FangOfFire
        47007u, // FangOfIce
        47008u, // FangOfWater
        47009u, // FangOfLightning
        47010u, // FangOfEarth
        47011u, // FangOfWind
        47012u, // VampiricFang
        47013u, // VampiricEssence
        47014u, // TomeOfReflection
        47015u, // TomeOfTheImpervious
        47016u, // TemporalSand
        47017u, // CelestialSand
        47018u, // BeastPotionKit
        47019u, // BeastRemedyKit
        48381u, // SpellforgeTome
        48382u, // SteelstingTome
    ];

    private static readonly BeastmasterTrickAffinity[] TrickAffinityTable =
    [
        BeastmasterTrickAffinity.None, // #0
        BeastmasterTrickAffinity.Red, // #1 cu sith, cone
        BeastmasterTrickAffinity.Red, // #2 squirrel, line (in both directions)
        BeastmasterTrickAffinity.Red, // #3 lamb, line
        BeastmasterTrickAffinity.Blue, // #4 pugil, cone
        BeastmasterTrickAffinity.Red, // #5 opo, circle
        BeastmasterTrickAffinity.Yellow, // #6 dodo, cone
        BeastmasterTrickAffinity.Yellow, // #7 coblyn, ST
        BeastmasterTrickAffinity.Red, // #8 diremite, ST
        BeastmasterTrickAffinity.Blue, // #9 megacrab, circle
        BeastmasterTrickAffinity.Green, // #10 wespe, ST (poison)
        BeastmasterTrickAffinity.Green, // #11 vulture, cone
        BeastmasterTrickAffinity.Red, // #12 mandragora, ST
        BeastmasterTrickAffinity.Yellow, // #13 geshunpest, circle
        BeastmasterTrickAffinity.Red, // #14 puk, circle
        BeastmasterTrickAffinity.Blue, // #15 crab, cone
        BeastmasterTrickAffinity.Blue, // #16 mantis, ST
        BeastmasterTrickAffinity.Yellow, // #17 slime, ST (lifesteal)
        BeastmasterTrickAffinity.Blue, // #18 dullahan, cone
        BeastmasterTrickAffinity.Green, // #19 bat, ST (lifesteal)
        BeastmasterTrickAffinity.Green, // #20 flytrap, cone (poison)
        BeastmasterTrickAffinity.Blue, // #21 ziz, cone
        BeastmasterTrickAffinity.Red, // #22 cactuar, line
        BeastmasterTrickAffinity.Yellow, // #23 golem, cone
        BeastmasterTrickAffinity.Blue, // #24 apkallu, ST
        BeastmasterTrickAffinity.Yellow, // #25 turtle, circle
        BeastmasterTrickAffinity.Red, // #26 buffalo, cone
        BeastmasterTrickAffinity.Blue, // #27 uragnite, cone
        BeastmasterTrickAffinity.Yellow, // #28 worm, cone
        BeastmasterTrickAffinity.Red, // #29 spriggan, cone
        BeastmasterTrickAffinity.Red, // #30 goob, line
        BeastmasterTrickAffinity.Yellow, // #31 gigantoad, circle
        BeastmasterTrickAffinity.Green, // #32 colibri, ST
        BeastmasterTrickAffinity.Yellow, // #33 coeurl, ST
        BeastmasterTrickAffinity.Blue, // #34 raptor, cone
        BeastmasterTrickAffinity.Red, // #35 drake, cone
        BeastmasterTrickAffinity.Yellow, // #36 treant, circle
        BeastmasterTrickAffinity.Red, // #37 antling, ST
        BeastmasterTrickAffinity.Red, // #38 chimera, cone
        BeastmasterTrickAffinity.Red, // #39 morbol, line
        BeastmasterTrickAffinity.Green, // #40 ghost, cone
        BeastmasterTrickAffinity.Blue, // #41 salamander, cone
        BeastmasterTrickAffinity.Blue, // #42 cobra, ST (poison)
        BeastmasterTrickAffinity.Blue, // #43 hydra, ST
        BeastmasterTrickAffinity.Green, // #44 damselfly, circle
        BeastmasterTrickAffinity.Yellow, // #45 rotting goob, ST
        BeastmasterTrickAffinity.Green, // #46 zu, circle
        BeastmasterTrickAffinity.Blue, // #47 ice golem, cone
        BeastmasterTrickAffinity.Blue, // #48 karlabos, ST
        BeastmasterTrickAffinity.Yellow, // #49 rafflesia, circle
        BeastmasterTrickAffinity.Yellow, // #50 behemoth, cone
    ];

    private static readonly PreferredKinshipEntry[] PreferredKinshipTable =
    [
        new("01FirstBoard", "BanemitePiece", 1088u, 14536u, BeastmasterKinship.Ash, "Cleanse Poison from Deadly Thrust and Venom Web"),
        new("01FirstBoard", "BoneBishop", 1088u, 14532u, BeastmasterKinship.Soul, "Interrupt Bone Knight's Ossify"),
        new("01FirstBoard", "BoneBishop", 1088u, 14532u, BeastmasterKinship.Wave, "Remove Bone Knight's Physical Damage Up if Ossify goes off"),
        new("01FirstBoard", "BoneBishop", 1088u, 14532u, BeastmasterKinship.Ash, "Cleanse Windburn from Ancient Aero"),
        new("01FirstBoard", "PasDeSeul", 1088u, 14541u, BeastmasterKinship.Soul, "Interrupt Succubus Mage's Fanaticism"),
        new("01FirstBoard", "PasDeSeul", 1088u, 14541u, BeastmasterKinship.Wave, "Remove Pas de Seul's Damage Up if Fanaticism goes off"),
        new("01FirstBoard", "PasDeSeul", 1088u, 14541u, BeastmasterKinship.Ash, "Cleanse Poison from Cold Caress"),
        new("01FirstBoard", "PiscodemonPiece", 1088u, 14535u, BeastmasterKinship.Wave, "Remove Damage Up from Clear Mind"),
        new("02SecondBoard", "AethericChargePiece", 1089u, 14560u, BeastmasterKinship.Soul, "Interrupt Demon Piece's Void Paralyze"),
        new("02SecondBoard", "AethericChargePiece", 1089u, 14560u, BeastmasterKinship.Ash, "Cleanse Paralysis from Void Paralyze"),
        new("02SecondBoard", "LoosefroxInkyjots", 1089u, 14561u, BeastmasterKinship.Wave, "Remove Popoto Skin from Kinborrow"),
        new("02SecondBoard", "LoosefroxInkyjots", 1089u, 14561u, BeastmasterKinship.Ash, "Cleanse Blind from Sand Breath"),
        new("02SecondBoard", "WyvernPiece", 1089u, 14549u, BeastmasterKinship.Vile, "Ignore Typhoon's knockback"),
        new("02SecondBoard", "YoungerTablitaurPiece", 1089u, 14556u, BeastmasterKinship.Soul, "Interrupt Rallying Cheer"),
        new("02SecondBoard", "YoungerTablitaurPiece", 1089u, 14556u, BeastmasterKinship.Wave, "Remove Elder Tablitaur's Damage Up if Rallying Cheer goes off"),
        new("02SecondBoard", "YoungerTablitaurPiece", 1089u, 14556u, BeastmasterKinship.Vile, "Ignore Shockwave's knockback"),
        new("03ThirdBoard", "CavalierPiece", 1090u, 14564u, BeastmasterKinship.Vile, "Ignore Crushing Blade's knockback"),
        new("03ThirdBoard", "GuttlerTheGutter", 1090u, 14592u, BeastmasterKinship.Vile, "Ignore Beastly Aura's knockbacks"),
        new("03ThirdBoard", "GuttlerTheGutter", 1090u, 14592u, BeastmasterKinship.Ash, "Cleanse Poison from Deadly Demesne"),
        new("03ThirdBoard", "LakhamuPiece", 1090u, 14580u, BeastmasterKinship.Vile, "Ignore Landslip's knockback"),
        new("03ThirdBoard", "YmirPiece", 1090u, 14569u, BeastmasterKinship.Soul, "Interrupt Sahagin Piece's Dreadwash"),
        new("03ThirdBoard", "YmirPiece", 1090u, 14569u, BeastmasterKinship.Vile, "Ignore Tsunami's knockback"),
        new("03ThirdBoard", "ZuPiece", 1090u, 14572u, BeastmasterKinship.Soul, "Interrupt Pullet Piece's Caustic Vomit"),
        new("04FirstMasterBoard", "AdministratorPiece", 1091u, 14610u, BeastmasterKinship.Soul, "Interrupt Confound"),
        new("04FirstMasterBoard", "AdministratorPiece", 1091u, 14610u, BeastmasterKinship.Ash, "Cleanse Poison from Cobra Piece"),
        new("04FirstMasterBoard", "BorgnyTheVenomous", 1091u, 14628u, BeastmasterKinship.Vile, "Ignore Touchdown's knockback"),
        new("04FirstMasterBoard", "GargoylePiece", 1091u, 14608u, BeastmasterKinship.Vile, "Ignore Fivefold Fallout's knockback"),
        new("04FirstMasterBoard", "GolemPiece", 1091u, 14617u, BeastmasterKinship.Vile, "Ignore Obliterate's knockback"),
        new("04FirstMasterBoard", "IceDragonPiece", 1091u, 14606u, BeastmasterKinship.Vile, "Ignore Cauterize's knockback"),
        new("04FirstMasterBoard", "MorbolPiece", 1091u, 14599u, BeastmasterKinship.Vile, "Ignore Tremblor's knockback"),
        new("04FirstMasterBoard", "MorbolPiece", 1091u, 14599u, BeastmasterKinship.Ash, "Cleanse Paralysis from Carrion Broth"),
        new("04FirstMasterBoard", "ProgenitrixPiece", 1091u, 14623u, BeastmasterKinship.Wave, "Remove Ice Spikes"),
        new("04FirstMasterBoard", "ProgenitrixPiece", 1091u, 14623u, BeastmasterKinship.Vile, "Ignore Meltdown and Fiery Fury knockbacks"),
        new("04FirstMasterBoard", "ProgenitrixPiece", 1091u, 14623u, BeastmasterKinship.Ash, "Cleanse Slow from hitting Ice Spikes"),
        new("04FirstMasterBoard", "StrixPiece", 1091u, 14596u, BeastmasterKinship.Wave, "Remove Magic Damage Up from Ultimate Focus"),
        new("04FirstMasterBoard", "StrixPiece", 1091u, 14596u, BeastmasterKinship.Vile, "Ignore Aero III's knockback"),
        new("05SecondMasterBoard", "AtomosPiece", 1092u, 14642u, BeastmasterKinship.Vile, "Ignore Shockwave and Water III knockbacks"),
        new("05SecondMasterBoard", "BoogymanPiece", 1092u, 14638u, BeastmasterKinship.Vile, "Ignore Swing Round's knockback"),
        new("05SecondMasterBoard", "BoogymanPiece", 1092u, 14638u, BeastmasterKinship.Ash, "Cleanse Blind"),
        new("05SecondMasterBoard", "ChimeraPiece", 1092u, 14663u, BeastmasterKinship.Ash, "Cleanse Poison, Frostbite and Ball Lightning's Paralysis"),
        new("05SecondMasterBoard", "DrakePiece", 1092u, 14651u, BeastmasterKinship.Wave, "Remove Blaze Spikes"),
        new("05SecondMasterBoard", "DurgaPiece", 1092u, 14657u, BeastmasterKinship.Vile, "Ignore Thermobaric Charge's knockback"),
        new("05SecondMasterBoard", "FlaurosPiece", 1092u, 14631u, BeastmasterKinship.Ash, "Cleanse Paralysis from Erratic Blaster"),
        new("05SecondMasterBoard", "GigantisPiece", 1092u, 14670u, BeastmasterKinship.Soul, "Interrupt Cyclops Piece's Camaraderie and the slimes' Rupture"),
        new("05SecondMasterBoard", "LaudaTheSpellcleaver", 1092u, 14693u, BeastmasterKinship.Vile, "Ignore Beastly Aura, Unseen Force and Guttler Glutter knockbacks"),
        new("05SecondMasterBoard", "MedusaPiece", 1092u, 14660u, BeastmasterKinship.Soul, "Interrupt Lamia Piece's Raise"),
        new("05SecondMasterBoard", "MindflayerPiece", 1092u, 14633u, BeastmasterKinship.Ash, "Cleanse Paralysis from Void Paralyze III"),
    ];

    /// <summary>全部宠物绝技倾向（下标 0 为 None，1..50 为宠物）。</summary>
    public static ReadOnlySpan<BeastmasterTrickAffinity> TrickAffinities => TrickAffinityTable;

    /// <summary>全部不屈试炼对手推荐亲和条目。</summary>
    public static ReadOnlySpan<PreferredKinshipEntry> PreferredKinships => PreferredKinshipTable;

    /// <summary>查询试炼道具对应的原生动作 ID；越界返回 0。</summary>
    public static uint GetSpellId(CrucibleItemId id)
    {
        var index = (uint)id;
        return index < (uint)SpellIds.Length ? SpellIds[index] : 0u;
    }

    /// <summary>将试炼道具枚举换算为 XBMItem 行号（偏移 75）。</summary>
    public static uint GetXbmRow(CrucibleItemId id) => XbmItemRowOffset + (uint)id;

    /// <summary>从 XBMItem 行号还原试炼道具枚举；越界或小于等于偏移返回 <see cref="CrucibleItemId.None"/>。</summary>
    public static CrucibleItemId GetFromXbmRow(uint rowId)
    {
        if (rowId <= XbmItemRowOffset)
            return CrucibleItemId.None;

        var raw = rowId - XbmItemRowOffset;
        return raw < (uint)CrucibleItemId.Count ? (CrucibleItemId)raw : CrucibleItemId.None;
    }

    /// <summary>按宠物编号查询其绝技倾向；越界返回 false。</summary>
    public static bool TryGetTrickAffinity(int petIndex, out BeastmasterTrickAffinity affinity)
    {
        if ((uint)petIndex < (uint)TrickAffinityTable.Length)
        {
            affinity = TrickAffinityTable[petIndex];
            return true;
        }

        affinity = BeastmasterTrickAffinity.None;
        return false;
    }
}
