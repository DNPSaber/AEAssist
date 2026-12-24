using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Bard;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160_381, 178_147);
        plan.HoldBurstWindow("p6", 241_126, 245_884);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（西格玛）（二运开场致命AOE交大地神增疗）", "P5 Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Nature's Minne (party healing boost) [opener]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（欧米茄）（三运开场致命AOE交行吟）", "P5 Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Troubadour (party mitigation) [opener]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
    }
}
