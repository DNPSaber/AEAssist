using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Dancer;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 32805, 40805);
        plan.AllowBurstWindow("p2", 92805, 112805);

        plan.OnMechanic("p2_18882_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P2 龙卷风 #1（双体开场AOE交治疗之华尔兹抬血）", "P2 Whirlwind (Magical Raidwide / High) - Curing Waltz (party heal) [opener]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光子炮（水雷分摊致命多段交防守之桑巴）", "P2 Photon (Magical Multi-Hit / Lethal) - Shield Samba (party mitigation) [8 hits]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_18496_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P2 冲击波 #2（全屏AOE交治疗之华尔兹抬血）", "P2 Crashing Wave (Magical Raidwide / High) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
