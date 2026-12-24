using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Bard;

/// <summary>
/// 格莱杨拉波尔歼殛战 P1（末日列车 前半）：开场爆发、超增压急行防击退与无控急行行吟减伤。
/// </summary>
public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        plan.OnMechanic("p1_45677_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("超增压抽雾 (Knockback/Medium) · 亲疏自行防击退", "P1 Dead Man's Windpipe (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无控急行（物理全屏/Lethal）：行吟 15% 团减覆盖判定", "P1 Unlimited Express (Physical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
    }
}
