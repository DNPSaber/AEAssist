using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.RedMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10607, 17636);
        plan.AllowBurstWindow("p6", 65472, 73472);
        plan.AllowBurstWindow("p6", 130607, 150607);
        plan.AllowBurstWindow("p6", 185472, 193472);
        plan.AllowBurstWindow("p6", 250607, 268472);

        plan.OnMechanic("p6_47929_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P6 究极连发 #3（Magical/Raidwide/Lethal）· 昏乱 · 昏乱(魔法)", "[D4] P6 Ultima Spam #3 (47929) (Magical Raidwide / Lethal) - Addle - Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47926_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P6 究极连发 #4（Magical/Raidwide/Lethal）· 抗死", "[D4] P6 Ultima Spam #4 (47926) (Magical Raidwide / Lethal) - Magick Barrier")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
    }
}
