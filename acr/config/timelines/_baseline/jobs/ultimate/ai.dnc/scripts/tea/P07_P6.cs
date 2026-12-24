using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Dancer;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6670, 77913);
        plan.AllowBurstWindow("p6", 77913, 81785);
            plan.AllowBurstWindow("p6", 95967, 97913);
        plan.AllowBurstWindow("p6", 134579, 142579);
        plan.AllowBurstWindow("p6", 197913, 217913);
        plan.AllowBurstWindow("p6", 317913, 337913);
        plan.AllowBurstWindow("p6", 374579, 382579);

        plan.OnMechanic("p6_18530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 连带神判 #1（α观测高伤分摊交防守之桑巴）", "P6 Plaint of Solidarity (Magical Raidwide / High) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_18530_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P6 连带神判 #2（β观测后高伤分摊交治疗之华尔兹抬血）", "P6 Plaint of Solidarity (Magical Raidwide / High) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 株连 #1（大圣堂致命AOE交防守之桑巴）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P6 株连 #2（后期致命AOE交治疗之华尔兹抬血）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
