using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Dancer;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82362, 92170);

        plan.OnMechanic("p5_25542_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P5 古代爆震 #1（风枪后致命AOE交治疗之华尔兹抬血）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_25542_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 古代爆震 #2（死刻后致命AOE交防守之桑巴）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
    }
}
