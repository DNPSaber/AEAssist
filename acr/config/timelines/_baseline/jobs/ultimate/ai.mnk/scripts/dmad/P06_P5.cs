using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Monk;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7974, 17605);
        plan.AllowBurstWindow("p5", 17605, 37605);
        plan.AllowBurstWindow("p5", 72470, 80470);

        plan.OnMechanic("p5_47892_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 究极连击 #1（Magical/Raidwide/Lethal）· 牵制 · 错峰牵制(条件5%魔减)", "[D1] P5 Ultima Raidwide #1 (47892) (Magical Raidwide / Lethal) - Feint - staggered Feint (conditional 5% magic mit)")
            .Run(TryFeint);

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 扑腾腾究极（Magical/Raidwide/Lethal）· 真言", "[D1] P5 Ultima Upsurge (Magical Raidwide / Lethal) - Mantra")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5 扑腾腾究极（Magical/Raidwide/Lethal）· 牵制 · 错峰牵制(条件5%魔减)", "[D2] P5 Ultima Upsurge (Magical Raidwide / Lethal) - Feint - staggered Feint (conditional 5% magic mit)")
            .Run(TryFeint);

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 扑腾腾究极（Magical/Raidwide/Lethal）· 金刚极意", "[D1] P5 Ultima Upsurge (Magical Raidwide / Lethal) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.feint");
    }
}
