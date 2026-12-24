using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Dragoon;

public sealed class P06_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62442, 70442);
        plan.AllowBurstWindow("p4", 82612, 93849);
        plan.AllowBurstWindow("p4", 182442, 190442);
        plan.AllowBurstWindow("p4", 202612, 222612);

        plan.OnMechanic("p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 群龙八重奏旋风冲（击退前开亲疏自行，同时覆盖百万核爆击退）", "P4 Twisting Dive (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 双体死刑（致命物理死刑交牵制，同步覆盖凶鸟尖喙）", "P4 Death Sentence (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
