namespace AEAssist4.Jobs.RedMage;

/// <summary>国服 7.58 PvE 赤魔法师量谱、解锁等级、冷却与状态常数。</summary>
public static class RedMageJobFacts
{
    /// <summary>
    /// 赤魔法师事实与动作表的确定性 SHA-256 指纹：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// </summary>
    public const string FactsHash = "8c99a5df0daafbdf5b6698405a0d6e1cc6fac15e49d89a3ccaae9f5d7fb72b18";

    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;
    public const byte ManaCap = 100;
    public const byte ManaStacksCap = 3;

    public const byte RiposteManaCost = 20;
    public const byte ZwerchhauManaCost = 15;
    public const byte RedoublementManaCost = 15;
    public const byte MoulinetManaCost = 20;
    public const byte MoulinetDeuxManaCost = 15;
    public const byte MoulinetTroisManaCost = 15;
    public const byte RepriseManaCost = 5;
    public const byte ManaImbalanceThreshold = 30;

    public const byte JoltLevel = 2;
    public const byte VerthunderLevel = 4;
    public const byte CorpsACorpsLevel = 6;
    public const byte AddleLevel = 8;
    public const byte VeraeroLevel = 10;
    public const byte LucidDreamingLevel = 14;
    public const byte ScatterLevel = 15;
    public const byte SwiftcastLevel = 18;
    public const byte VerthunderIILevel = 18;
    public const byte VeraeroIILevel = 22;
    public const byte VerfireLevel = 26;
    public const byte VerstoneLevel = 30;
    public const byte ZwerchhauLevel = 35;
    public const byte DisplacementLevel = 40;
    public const byte EngagementLevel = 40;
    public const byte SurecastLevel = 44;
    public const byte FlecheLevel = 45;
    public const byte RedoublementLevel = 50;
    public const byte AccelerationLevel = 50;
    public const byte MoulinetLevel = 52;
    public const byte VercureLevel = 54;
    public const byte ContreSixteLevel = 56;
    public const byte EmboldenLevel = 58;
    public const byte ManaficationLevel = 60;
    public const byte JoltIILevel = 62;
    public const byte VerraiseLevel = 64;
    public const byte ImpactLevel = 66;
    public const byte VerflareLevel = 68;
    public const byte VerholyLevel = 70;
    public const byte RedMagicMasteryLevel = 74;
    public const byte RepriseLevel = 76;
    public const byte ScorchLevel = 80;
    public const byte VerthunderIIILevel = 82;
    public const byte VeraeroIIILevel = 82;
    public const byte JoltIIILevel = 84;
    public const byte MagickBarrierLevel = 86;
    public const byte EnhancedAccelerationLevel = 88;
    public const byte ResolutionLevel = 90;
    public const byte ViceOfThornsLevel = 92;
    public const byte EnchantedBladeMasteryLevel = 94;
    public const byte GrandImpactLevel = 96;
    public const byte EnhancedAddleLevel = 98;
    public const byte PrefulgenceLevel = 100;

    public const float SpellRange = 25;
    public const float MeleeRange = 3;
    /// <summary>魔元化状态下的近战三连强化射程（yalms，对应 BossModReborn RDM GetAdjustedRange）。</summary>
    public const float ManaficationMeleeRange = 25;
    public const float DisplacementRange = 5;
    public const float MoulinetRange = 8;
    public const float HealRange = 30;
    public const float SplashRadius = 5;
    public const float ContreSixteRadius = 6;
    public const float PartyBuffRadius = 30;
    public const float ResolutionLength = 25;
    public const float ResolutionLineHalfWidth = 2;
    public const float MoulinetConeHalfAngleRadians = MathF.PI / 3f;

    public const int StandardRecastMs = 2500;
    public const int EnchantedMeleeShortRecastMs = 1500;
    public const int EnchantedRedoublementRecastMs = 2200;
    public const int JoltCastMs = 2000;
    public const int LongSpellCastMs = 5000;
    public const int VerfireCastMs = 2000;
    public const int VercureCastMs = 2000;
    public const int VerraiseCastMs = 10000;

    public const int CorpsACorpsRecastMs = 35_000;
    public const int EngagementRecastMs = 35_000;
    public const int FlecheRecastMs = 25_000;
    public const int ContreSixteBaseRecastMs = 45_000;
    public const int ContreSixteMasteryRecastMs = 35_000;
    public const int AccelerationRecastMs = 55_000;
    public const int EmboldenRecastMs = 120_000;
    public const int ManaficationRecastMs = 110_000;
    public const int MagickBarrierRecastMs = 120_000;
    public const int AddleRecastMs = 90_000;
    public const int SurecastRecastMs = 120_000;
    public const int LucidDreamingRecastMs = 60_000;

    public const int DualcastDurationMs = 15_000;
    public const int ProcDurationMs = 30_000;
    public const int ComboDurationMs = 30_000;
    public const int AccelerationDurationMs = 20_000;
    public const int EmboldenDurationMs = 20_000;
    public const int ManaficationDurationMs = 30_000;
    public const int MagickBarrierDurationMs = 10_000;
    public const int SwiftcastDurationMs = 10_000;
    public const int SurecastDurationMs = 6_000;
    public const int LucidDreamingDurationMs = 21_000;

    // 7.58 国服状态 ID（经 statuses.json 核对）。
    public const uint DualcastStatus = 1249;
    public const uint VerfireReadyStatus = 1234;
    public const uint VerstoneReadyStatus = 1235;
    public const uint AccelerationStatus = 1238;
    public const uint EmboldenSelfStatus = 1239;
    public const uint EmboldenPartyStatus = 1297;
    public const uint ManaficationStatus = 1971;
    public const uint MagickBarrierStatus = 2707;
    public const uint MagickedSwordplayStatus = 3875;
    public const uint ThornedFlourishStatus = 3876;
    public const uint GrandImpactReadyStatus = 3877;
    public const uint PrefulgenceReadyStatus = 3878;
    public const uint SwiftcastStatus = 167;
    public const uint SurecastStatus = 160;
    public const uint AddleStatus = 1203;
    public const uint LucidDreamingStatus = 1204;
    public const uint RaisePendingStatus = 148;

    /// <summary>根据是否持有魔元化状态返回赤魔近战三连的实际可用射程（yalms）。</summary>
    public static float GetAdjustedMeleeRange(bool hasManafication) =>
        hasManafication ? ManaficationMeleeRange : MeleeRange;

    /// <summary>
    /// 离线确定性计算赤魔法师公开常量、动作目录、增伤修正、时序与 1..100 级动作表的 SHA-256 指纹。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(RedMageJobFacts),
            catalog: RedMageActions.Catalog,
            damageModifiers: RedMageJobWorld.Modifiers,
            spellTiming: RedMageJobWorld.SpellTiming,
            actionsForLevel: RedMageActionTable.ForLevel);
}
