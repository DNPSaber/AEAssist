using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Dragoon;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        // 03:09.5..03:13 衔接3分钟小爆发 / 04:05..04:25 4分钟爆发 / 05:05..05:13 5分钟小爆发
        plan.AllowBurstWindow("p3", 0, 3497);
        plan.AllowBurstWindow("p3", 55497, 75497);
        plan.AllowBurstWindow("p3", 115497, 123497);

        plan.OnMechanic("p3_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P3 惊涛骇浪（全团击退）· 亲疏自行防击退", "P3 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深海冲击（物理致命死刑）→ 牵制减伤", "P3 Deep Impact (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
