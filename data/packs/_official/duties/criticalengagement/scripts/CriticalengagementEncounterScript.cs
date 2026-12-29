using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement;

/// <summary>
/// Generated from BossModReborn CFC 778 for duty 'criticalengagement' (Territory 975).
/// Hand-ported custom mechanics split across partial files:
/// CriticalEngagements, Duels, Skirmishes, Dalriada.
/// </summary>
public sealed partial class CriticalengagementEncounterScript : MultiBossEncounterScript
{
    public const string Key = "criticalengagement";
    public const uint MapTerritoryId = 975u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public CriticalengagementEncounterScript()
    {
        RegisterBoss(new CE64FeelingTheBurnModule(), [0x31A0u]);
        RegisterBoss(new Duel4DabogModule(), [0x3261u]);
        RegisterBoss(new CE42FromBeyondTheGraveModule(), [0x2E35u]);
        RegisterBoss(new CE41WithDiremiteAndMainModule(), [0x31CCu]);
        RegisterBoss(new CE53HereComesTheCavalryModule(), [0x31C7u]);
        RegisterBoss(new Duel5MeneniusModule(), [0x31C4u]);
        RegisterBoss(new CE51ThereWouldBeBloodModule(), [0x319Au]);
        RegisterBoss(new CE54NeverCryWolfModule(), [0x319Cu]);
        RegisterBoss(new CE52TimeToBurnModule(), [0x31C8u]);
        RegisterBoss(new CE63WornToShadowModule(), [0x31D0u]);
        RegisterBoss(new CE44FamiliarFaceModule(), [0x2DD2u]);
        RegisterBoss(new CE62LooksToDieForModule(), [0x31C9u]);
        RegisterBoss(new Duel6LyonModule(), [0x31C1u]);
        RegisterBoss(new OfBeastsAndBraggadocioModule(), [0x3396u]);
        RegisterBoss(new DeadlyDivinationModule(), [0x3397u]);
        RegisterBoss(new BreakingTheIceModule(), [0x3332u]);
        RegisterBoss(new ChallengeAcceptedModule(), [0x334Cu]);
        RegisterBoss(new ThubanTheTerribleModule(), [0x3333u]);
        RegisterBoss(new AJustPursuitModule(), [0x3362u]);
        RegisterBoss(new DementedMentorModule(), [0x33A0u]);
        RegisterBoss(new SeverTheStringsModule(), [0x3374u]);
        RegisterBoss(new StillOnlyCountsAsOneModule(), [0x33CAu]);
        RegisterBoss(new SeeqAndYouWillFindModule(), [0x3338u]);
        RegisterBoss(new MeanSpiritedModule(), [0x32FFu]);
        RegisterBoss(new ARelicUnleashedModule(), [0x334Au]);
        RegisterBoss(new WhenMagesRageModule(), [0x3334u]);
        RegisterBoss(new DAL1GauntletModule(), [0x32BFu, 0x32C8u, 0x32CBu, 0x32CAu]);
        RegisterBoss(new DAL1SartauvoirModule(), [0x3250u]);
        RegisterBoss(new DAL2CuchulainnModule(), [0x31ABu]);
        RegisterBoss(new DAL04thLegionColossusRubricatusModule(), [0x326Cu]);
        RegisterBoss(new DAL3SaunionDawonModule(), [0x31DDu, 0x31DEu]);
        RegisterBoss(new DAL4DiabloArmamentModule(), [0x31B3u]);
    }
}
