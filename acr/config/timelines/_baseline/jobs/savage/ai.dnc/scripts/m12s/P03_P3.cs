using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Dancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 54849);
        plan.AllowBurstWindow("p3", 94849, 102849);
        plan.AllowBurstWindow("p3", 154849, 174849);
        plan.AllowBurstWindow("p3", 214849, 222849);
        plan.AllowBurstWindow("p3", 274849, 294849);
        plan.AllowBurstWindow("p3", 334849, 342849);
        plan.AllowBurstWindow("p3", 394849, 414849);
        plan.AllowBurstWindow("p3", 454849, 462849);
        plan.AllowBurstWindow("p3", 514849, 534849);
        plan.AllowBurstWindow("p3", 574849, 582849);
        plan.AllowBurstWindow("p3", 634849, 654849);
        plan.AllowBurstWindow("p3", 694849, 700849);

        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("境中奇焰 · 魔法全屏致命 → 治疗之华尔兹", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强力魔法 · 魔法多段高伤 → 守卫之桑巴", "P3 Mighty Magic (Magical Multi-Hit / High) - Shield Samba (party mitigation) [4 hits]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("阴怒波 · 魔法全屏高伤 → 治疗之华尔兹", "P3 Timeless Spite (Magical Raidwide / High) - Curing Waltz (party heal) [2 hits]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇焰 · 魔法全屏致命 → 守卫之桑巴", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("境中奇梦 · 魔法全屏致命 → 治疗之华尔兹", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("林德布鲁姆陨石 · 魔法全屏致命 → 守卫之桑巴", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46361_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("重猛击 · 魔法全屏高伤 → 治疗之华尔兹", "P3 Heavy Slam (Magical Raidwide / High) - Curing Waltz (party heal) [2 hits]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("境中奇梦 · 魔法全屏致命 → 守卫之桑巴", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
    }
}
