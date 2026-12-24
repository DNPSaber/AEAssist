using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Dancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 49682, 57682);
        plan.HoldBurstWindow("p3", 64618, 84311);

        plan.OnMechanic("p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 苦闷怒嚎（开场全屏AOE交防守之桑巴）", "P3 Resentment (Magical Raidwide / High) - Shield Samba (party mitigation) [opener]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_26817_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P3 核爆灾祸（双龙魂分摊多段后交治疗之华尔兹抬血）", "P3 Flare Nova (Magical Multi-Hit / High) - Curing Waltz (party heal) [3 hits]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
