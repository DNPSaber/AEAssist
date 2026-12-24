using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.RedMage;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32840, 73112);
        plan.AllowBurstWindow("p7", 73112, 86330);

        plan.OnMechanic("p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三运究极（落地致命AOE交昏乱）", "P7 Ultima (Magical Raidwide / Lethal) - Addle (party magic mitigation) [post-retarget]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 以太波动（击退前开沉稳咏唱）", "P7 Aetheric Boom (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p7_11145_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 撞球以太炸弹（连环致命AOE交抗魔振奋）", "P7 Aetheroplasm (Magical Multi-Hit / Lethal) - Magick Barrier (party magic mitigation & heal boost) [4 hits]")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();
    }
}
