using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Dancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 3497);
        plan.AllowBurstWindow("p3", 55497, 75497);
        plan.AllowBurstWindow("p3", 115497, 123497);

        plan.OnMechanic("p3_46521_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("斗志昂扬 · 魔法全屏高伤 → 治疗之华尔兹", "P3 Divers' Dare (Magical Raidwide / High) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P3 惊涛骇浪（全团击退）· 亲疏自行防击退", "P3 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 · 魔法全屏高伤 → 守卫之桑巴", "P3 Cutback Blaze (Magical Raidwide / High) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46520_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("斗志昂扬 · 魔法全屏中伤 → 治疗之华尔兹", "P3 Divers' Dare (Magical Raidwide / Medium) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
    }
}
