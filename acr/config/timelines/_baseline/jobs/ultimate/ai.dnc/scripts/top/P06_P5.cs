using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Dancer;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（德尔塔）（一运开场致命AOE交防守之桑巴）", "P5 Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [opener]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_31587_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P5 补丁（德尔塔拉线后交治疗之华尔兹抬血）", "P5 Patch (Magical Multi-Hit / Medium) - Curing Waltz (party heal) [4 hits]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
