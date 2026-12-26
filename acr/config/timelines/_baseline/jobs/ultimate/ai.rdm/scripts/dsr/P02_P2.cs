using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.RedMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46317, 54317);
        plan.AllowBurstWindow("p2", 73845, 93845);
        plan.AllowBurstWindow("p2", 106317, 114317);

        plan.OnMechanic("p2_26388_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P2 暴君之瞳（Magical/Raidwide/Lethal）· 抗死", "[D4] P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Magick Barrier")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
    }
}
