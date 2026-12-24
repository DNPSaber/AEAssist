using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1_45677_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("超增压抽雾 (Knockback/Medium) · 沉稳咏唱防击退", "P1 Dead Man's Windpipe (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p1_45680_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("无控急行致命全屏：提前放置礼仪之铃", "P1 Unlimited Express (Physical Raidwide / Lethal) - Liturgy of the Bell (party reactive heal)")
            .UseCommand("mit.party.liturgy")
            .RetryUntilWindowEnd()
            .Confirm("liturgy-of-the-bell", timeoutMs: 4000, phaseBound: true);
    }
}
