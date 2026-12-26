using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.RedMage;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7974, 17605);
        plan.AllowBurstWindow("p5", 17605, 37605);
        plan.AllowBurstWindow("p5", 72470, 80470);

        plan.OnMechanic("p5_47892_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 究极连击 #3（Magical/Raidwide/Lethal）· 昏乱 · 昏乱(魔法)", "[D4] P5 Ultima Raidwide #3 (47892) (Magical Raidwide / Lethal) - Addle - Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 扑腾腾究极（Magical/Raidwide/Lethal）· 抗死", "[D4] P5 Ultima Upsurge (Magical Raidwide / Lethal) - Magick Barrier")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
    }
}
