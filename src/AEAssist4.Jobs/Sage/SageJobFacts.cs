namespace AEAssist4.Jobs.Sage;

/// <summary>国服 7.58 PvE 贤者状态、等级特性、量谱上界与射程事实。</summary>
public static class SageJobFacts
{
    /// <summary>
    /// 贤者事实与动作表的确定性 SHA-256 指纹：等于 <see cref="ComputeFactsHash"/> 的输出，以编译期常量提交。
    /// </summary>
    public const string FactsHash = "70f8c47c1900166cd8f341c83c7738c3add685c0b00adcbcdd177cb3b7e33537";

    public const byte MaxLevel = 100;
    public const byte PhlegmaLevel = 26;
    public const byte EukrasiaLevel = 30;
    public const byte AddersgallLevel = 45;
    public const byte DyskrasiaLevel = 46;
    public const byte AdderstingLevel = 66;
    public const byte DosisIILevel = 72;
    public const byte PhlegmaIILevel = 72;
    public const byte RhizomataLevel = 74;
    public const byte DosisIIILevel = 82;
    public const byte PhlegmaIIILevel = 82;
    public const byte DyskrasiaIILevel = 82;
    public const byte EukrasianDyskrasiaLevel = 82;
    public const byte ToxikonIILevel = 82;
    public const byte PneumaLevel = 90;
    public const byte PsycheLevel = 92;
    public const byte EnhancedSoteriaLevel = 94;
    public const byte EukrasianPrognosisIILevel = 96;
    public const byte EnhancedPhysisIILevel = 98;
    public const byte PhilosophiaLevel = 100;

    public const byte AddersgallCap = 3;
    public const byte AdderstingCap = 3;
    public const long AddersgallIntervalMs = 20_000;
    public const long DotDurationMs = 30_000;
    public const int EukrasiaRecastMs = 1_000;
    public const int EukrasianSpellRecastMs = 1_500;

    // 7.58 国服状态 ID（经 Lumina Status 表核对）。
    public const uint KardiaStatus = 2604;
    public const uint KardionStatus = 2605;
    public const uint EukrasiaStatus = 2606;
    public const uint EukrasianDiagnosisStatus = 2607;
    public const uint DifferentialDiagnosisStatus = 2608;
    public const uint EukrasianPrognosisStatus = 2609;
    public const uint SoteriaStatus = 2610;
    public const uint ZoeStatus = 2611;
    public const uint HaimaStatus = 2612;
    public const uint HaimatinonStatus = 2642;
    public const uint PanhaimaStatus = 2613;
    public const uint PanhaimatinonStatus = 2643;
    public const uint EukrasianDosisStatus = 2614;
    public const uint EukrasianDosisIIStatus = 2615;
    public const uint EukrasianDosisIIIStatus = 2616;
    public const uint PhysisStatus = 2617;
    public const uint KeracholeStatus = 2618;
    public const uint KerakeiaStatus = 2938;
    public const uint TaurocholeStatus = 2619;
    public const uint PhysisIIStatus = 2620;
    public const uint AutophysisStatus = 2621;
    public const uint KrasisStatus = 2622;
    public const uint HolosStatus = 3003;
    public const uint HolosakosStatus = 3365;
    public const uint EukrasianDyskrasiaStatus = 3897;
    public const uint PhilosophiaStatus = 3898;
    public const uint EudaimoniaStatus = 3899;

    public const uint SwiftcastStatus = 167;
    public const uint SurecastStatus = 160;
    public const uint LucidDreamingStatus = 1204;
    public const uint RaisePendingStatus = 148;

    public const float AttackRange = 25;
    public const float PhlegmaRange = 6;
    public const float HealRange = 30;
    public const float DyskrasiaRadius = 5;
    public const float PhlegmaRadius = 5;
    public const float ToxikonRadius = 5;
    public const float PsycheRadius = 5;
    public const float PneumaRange = 25;
    public const float PneumaLineHalfWidth = 2;
    public const float PneumaHealRadius = 20;
    public const float PrognosisRadius = 20;
    public const float IxocholeRadius = 20;
    public const float PepsisRadius = 20;
    public const float PhysisRadius = 20;
    public const float PhysisIIRadius = 30;
    public const float KeracholeRadius = 30;
    public const float HolosRadius = 30;
    public const float PanhaimaRadius = 30;
    public const float PhilosophiaRadius = 30;

    /// <summary>
    /// 离线确定性计算贤者公开常量、动作目录、时序与 1..100 级动作表的 SHA-256 指纹（小写十六进制）。
    /// 不在运行期启动路径调用，专供 Fidelity 对账与更新 <see cref="FactsHash"/> 常量。
    /// </summary>
    public static string ComputeFactsHash() =>
        JobFactsHasher.ComputeHash(
            typeof(SageJobFacts),
            catalog: SageActions.Catalog,
            damageModifiers: SageJobWorld.Damage,
            spellTiming: SageJobWorld.SpellTiming,
            actionsForLevel: SageActionTable.ForLevel);
}
