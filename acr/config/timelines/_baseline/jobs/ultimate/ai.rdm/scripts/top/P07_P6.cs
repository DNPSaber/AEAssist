using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.RedMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 40381, 60381);
        plan.AllowBurstWindow("p6", 160381, 178147);
        plan.AllowBurstWindow("p6", 218287, 226287);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 二运·代码：＊能＊（西格玛）（开场致命AOE交抗魔振奋）", "P5 Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Magick Barrier (party magic mitigation & heal boost) [opener]")
            .UseCommand("mit.party.magick_barrier");

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 三运·代码：＊能＊（欧米茄）（致命全屏AOE交昏乱）", "P5 Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
    }
}
