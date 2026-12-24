using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Dancer;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160381, 178147);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P5 代码：＊能＊（西格玛）（二运开场致命AOE交治疗之华尔兹抬血）", "P5 Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Curing Waltz (party heal) [opener]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（欧米茄）（三运开场致命AOE交防守之桑巴）", "P5 Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [opener]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P5 盲信（转P6前全屏高伤AOE交治疗之华尔兹抬血）", "P5 Blind Faith (Magical Raidwide / High) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
