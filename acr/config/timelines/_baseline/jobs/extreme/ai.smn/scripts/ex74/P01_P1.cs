using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Summoner;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 23000);
        plan.AllowBurstWindow("p1", 65000, 67148);

        plan.OnMechanic("p1_45677_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("超增压抽雾 (Knockback/Medium) · 沉稳咏唱防击退", "P1 Dead Man's Windpipe (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_45680_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("无控急行 (全屏AOE/致命物理) - 守护之光自保", "P1 Unlimited Express (Physical Raidwide / Lethal) - Radiant Aegis (personal shield)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd()
            .Confirm("radiant-aegis", timeoutMs: 4000, phaseBound: true);
    }
}
