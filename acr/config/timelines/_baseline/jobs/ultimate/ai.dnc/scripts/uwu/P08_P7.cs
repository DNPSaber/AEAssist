using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Dancer;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32840, 73112);
        plan.AllowBurstWindow("p7", 73112, 86330);

        plan.OnMechanic("p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三运究极（落地致命AOE交防守之桑巴）", "P7 Ultima (Magical Raidwide / Lethal) - Shield Samba (party mitigation) [post-retarget]")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 以太波动（击退前开亲疏自行）", "P7 Aetheric Boom (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p7_11145_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P7 以太炸弹（致命多段分摊交治疗之华尔兹抬血）", "P7 Aetheroplasm (Magical Multi-Hit / Lethal) - Curing Waltz (party heal) [4 hits]")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
