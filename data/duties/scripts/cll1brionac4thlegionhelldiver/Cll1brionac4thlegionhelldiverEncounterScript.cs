using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Cll1brionac4thlegionhelldiver;

/// <summary>
/// Hand-ported from BossModReborn Shadowbringers/Foray (CFC 735) for duty 'cll1brionac4thlegionhelldiver' (Territory 920).
/// Contains 24 Bozjan Southern Front bosses (12 CEs, 3 Duels, 5 Skirmishes, 4 Castrum Lacus Litore encounters).
/// </summary>
public sealed partial class Cll1brionac4thlegionhelldiverEncounterScript : MultiBossEncounterScript
{
    public const string Key = "cll1brionac4thlegionhelldiver";
    public const uint MapTerritoryId = 920u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Cll1brionac4thlegionhelldiverEncounterScript()
    {
        RegisterBoss(new CE13KillItWithFireModule(), [0x2E2Fu]);
        RegisterBoss(new CE12BayingOfHoundsModule(), [0x2E66u]);
        RegisterBoss(new CE14VigilForLostModule(), [0x2DBDu]);
        RegisterBoss(new Duel1GabrielModule(), [0x2DB7u]);
        RegisterBoss(new CE11ShadowOfDeathHandModule(), [0x2DA7u]);
        RegisterBoss(new CE21FinalFurlongModule(), [0x2DBBu]);
        RegisterBoss(new CE22TheHuntForRedChoctoberModule(), [0x2E68u]);
        RegisterBoss(new Duel2LyonModule(), [0x2E8Du]);
        RegisterBoss(new CE23FiresOfWarModule(), [0x2E75u, 0x2E74u, 0x2E72u, 0x2E73u, 0x2E77u]);
        RegisterBoss(new CE24PatriotGamesModule(), [0x2E14u]);
        RegisterBoss(new CE34TrampledUnderHoofModule(), [0x2ECFu]);
        RegisterBoss(new Duel3SartauvoirModule(), [0x2E6Eu]);
        RegisterBoss(new CE31MetalFoxChaosModule(), [0x2DB5u]);
        RegisterBoss(new CE32RiseOfTheRobotsModule(), [0x2E8Cu]);
        RegisterBoss(new CE33WhereStrodeTheBehemothModule(), [0x2DCBu]);
        RegisterBoss(new ConflictingWithTheFirstLawModule(), [0x2EA3u]);
        RegisterBoss(new HeavyBootsOfLeadModule(), [0x2EA5u]);
        RegisterBoss(new PyromancerSupremeModule(), [0x2EF7u]);
        RegisterBoss(new MyFamilyAndOtherAnimalsModule(), [0x2FCFu]);
        RegisterBoss(new CacusModule(), [0x2FAEu, 0x2FADu]);
        RegisterBoss(new CLL2AlbeleoTheMaleficentModule(), [0x2F06u]);
        RegisterBoss(new CLL1Brionac4thLegionHelldiverModule(), [0x2ECCu, 0x2ED3u, 0x2F4Eu]);
        RegisterBoss(new CLL3AdrammelechModule(), [0x2E01u]);
        RegisterBoss(new CLL4DawonModule(), [0x2EBDu, 0x2EBBu]);
    }
}
