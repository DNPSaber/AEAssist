using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.RedMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P1 光焰圆光（Magical/Raidwide/Lethal）· 昏乱", "[D4] P1 Burnished Glory (Magical Raidwide / Lethal) - Addle")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P1 光焰圆光（Magical/Raidwide/Lethal）· 抗死", "[D4] P1 Burnished Glory (Magical Raidwide / Lethal) - Magick Barrier")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();
    }
}
