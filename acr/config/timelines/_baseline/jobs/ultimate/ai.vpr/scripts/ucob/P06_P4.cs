using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Viper;

public sealed class P06_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62_442, 70_442);
        plan.AllowBurstWindow("p4", 82_612, 93_849);
        plan.AllowBurstWindow("p4", 182_442, 190_442);
        plan.AllowBurstWindow("p4", 202_612, 222_612);

        plan.OnMechanic("p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 旋风冲与百万核爆（击退前开亲疏自行）", "P4 Twisting Dive (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 双体·死刑与凶鸟尖喙（双物理死刑交牵制）", "P4 Death Sentence (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
