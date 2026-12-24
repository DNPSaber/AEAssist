using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 145000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 爆炸（一运连环陷阱后致命多段交防守之桑巴）", "P1 Explosion (Magical Multi-Hit / Lethal) - Shield Samba (party mitigation) [4 hits]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P1 制裁之光 #1（致命全屏AOE交治疗之华尔兹抬血）", "P1 Light of Judgment (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P1 制裁之光 #2（二轮致命全屏交治疗之华尔兹抬血）", "P1 Light of Judgment (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
