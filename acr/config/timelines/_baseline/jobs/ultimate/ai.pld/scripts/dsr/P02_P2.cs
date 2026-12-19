using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Paladin;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46317, 54317);
        plan.AllowBurstWindow("p2", 73845, 88845);
        plan.AllowBurstWindow("p2", 106317, 114317);

        plan.OnMechanic("p2_26382_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 黑暗高跳（麻将阶段死刑交圣盾阵）", "P2 Dark High Jump (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_26383_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 黑暗破碎冲（麻将阶段死刑开铁壁）", "P2 Dark Spineshatter Dive (Physical Tankbuster / Medium) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_26388_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 暴君之瞳（一轮塔分摊致命AOE开武装戍卫）", "P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_26384_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 黑暗回避跳跃（二轮物理冲锋死刑开壁垒）", "P2 Dark Elusive Jump (Physical Tankbuster / Medium) - Bulwark (guaranteed block)")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_26385_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 黑暗龙炎冲（二轮连线伤害交圣盾阵）", "P2 Darkdragon Dive (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_26416_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击（四塔后平A交圣盾阵）", "P2 attack (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 追魂炮（致命双T分摊死刑开警戒）", "P2 Soul Tether (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 追魂炮（致命双T分摊死刑叠圣盾阵）", "P2 Soul Tether (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_26416_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击（收尾平A交圣盾阵）", "P2 attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [finale]")
            .UseCommand("mit.self.sheltron");
    }
}
