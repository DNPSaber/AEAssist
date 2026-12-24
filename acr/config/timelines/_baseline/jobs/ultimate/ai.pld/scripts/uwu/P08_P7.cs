using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Paladin;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32840, 73112);
        plan.AllowBurstWindow("p7", 73112, 86330);

        plan.OnMechanic("p7_11081_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 中高压（三运上天连击死刑开铁壁）", "P7 Mesohigh (Magical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 羽枪（三运上天死刑交圣盾阵）", "P7 Featherlance (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 究极（三运落地致命全屏AOE开神圣幕帘）", "P7 Ultima (Magical Raidwide / Lethal) - Divine Veil (party shield) [post-retarget]")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_11144_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 以太波动（全团击退前开亲疏自行）", "P7 Aetheric Boom (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_11145_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 以太炸弹（三运连爆致命AOE交雪仇）", "P7 Aetheroplasm (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
