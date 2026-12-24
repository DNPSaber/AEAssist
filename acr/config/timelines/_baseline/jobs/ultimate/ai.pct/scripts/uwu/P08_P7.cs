using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Pictomancer;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32840, 73112);
        plan.AllowBurstWindow("p7", 73112, 86330);

        plan.OnMechanic("p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三运 究极（落地致命魔法AOE，交昏乱）", "P7 Ultima (Magical Raidwide / Lethal) - Addle (party magic mitigation) [post-retarget]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三运 以太波动（击退前开沉稳咏唱防击退）", "P7 Aetheric Boom (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
    }
}
