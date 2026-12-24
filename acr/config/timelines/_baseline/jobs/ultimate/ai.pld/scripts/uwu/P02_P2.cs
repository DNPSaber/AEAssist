using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Paladin;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13525);
        plan.AllowBurstWindow("p2", 13525, 28525);
        plan.AllowBurstWindow("p2", 52656, 60656);

        plan.OnMechanic("p2_11095_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 火神爆裂（击退前开亲疏自行）", "P2 Vulcan Burst (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_11094_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 烈焰焚烧（第一段死刑交圣盾阵）", "P2 Incinerate (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_11094_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 烈焰焚烧（第二段死刑开铁壁）", "P2 Incinerate (Magical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_11289_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 火狱之锁（连线伤害交圣盾阵）", "P2 Infernal Fetters (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_11099_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 灼热咆哮（支援搭档交干预）", "P2 Inferno Howl (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_11096_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 火狱之炎（全团分摊连击开武装戍卫）", "P2 Infernal Surge (Magical Multi-Hit / Medium) - Passage of Arms (party mitigation) [6 hits]")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 地狱之火炎（觉醒致命全屏AOE交雪仇）", "P2 Hellfire (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_11099_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 灼热咆哮（死刑点名交圣盾阵）", "P2 Inferno Howl (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_11099_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 灼热咆哮（收尾点名交圣盾阵）", "P2 Inferno Howl (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [finale]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
    }
}
