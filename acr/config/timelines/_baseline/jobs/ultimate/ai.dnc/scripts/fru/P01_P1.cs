using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P1 罪雷（起手多段高伤AOE交治疗之华尔兹抬血）", "P1 Sinsmite (Magical Multi-Hit / High) - Curing Waltz (party heal) [opener, 8 hits]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 光焰圆光 #1（分身机制后致命AOE交防守之桑巴）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P1 光焰圆光 #2（致命全屏AOE交治疗之华尔兹抬血）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
