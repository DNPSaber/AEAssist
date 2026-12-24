using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Dancer;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32347, 40347);
        plan.HoldBurstWindow("p3", 92347, 112517);
        plan.AllowBurstWindow("p3", 121991, 132517);
        plan.AllowBurstWindow("p3", 212347, 218923);
        plan.AllowBurstWindow("p3", 238260, 245585);

        plan.OnMechanic("p3_9942_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 十亿核爆 #1（进军落地后致命AOE交防守之桑巴）", "P3 Gigaflare (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [post-retarget]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9942_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P3 十亿核爆 #2（黑炎后致命AOE交治疗之华尔兹抬血）", "P3 Gigaflare (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 天崩地裂（天地后致命AOE交防守之桑巴）", "P3 Heavensfall (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9942_3", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P3 十亿核爆 #3（天地后连续AOE交治疗之华尔兹抬血）", "P3 Gigaflare (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9942_4", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P3 十亿核爆 #4（连击后致命AOE交治疗之华尔兹抬血）", "P3 Gigaflare (Magical Raidwide / Lethal) - Curing Waltz (party heal) [2 hits]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
