using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Dancer;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end", "p5");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 20446);
        plan.AllowBurstWindow("p4", 25371, 33371);

        plan.OnMechanic("p4_25368_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P4 冲击波（光翼阶段多段AOE交治疗之华尔兹抬血）", "P4 Shockwave (Magical Multi-Hit / High) - Curing Waltz (party heal) [10 hits]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_25316_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 纯洁心灵（软狂暴致命全屏AOE交防守之桑巴）", "P4 Pure of Heart (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
    }
}
