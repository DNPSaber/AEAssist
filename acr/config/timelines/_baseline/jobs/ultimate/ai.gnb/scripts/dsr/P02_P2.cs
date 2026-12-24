using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Gunbreaker;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46_317, 54_317);
        plan.AllowBurstWindow("p2", 73_845, 88_845);
        plan.AllowBurstWindow("p2", 106_317, 114_317);

        plan.OnMechanic("p2", "p2_26382_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P2 黑暗高跳（麻将连跳交铁壁）", "P2 Dark High Jump (Physical Tankbuster / Medium) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_26383_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 黑暗破碎冲 #1（麻将冲锋叠星云）", "P2 Dark Spineshatter Dive (Physical Tankbuster / Medium) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_26384_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 黑暗回避跳跃 #2（后半跳交极光抬血）", "P2 Dark Elusive Jump (Physical Tankbuster / Medium) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_26383_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 黑暗破碎冲 #2（后半冲锋交石之心）", "P2 Dark Spineshatter Dive (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_26388_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 暴君之瞳 #2（麻将收尾致命AOE交雪仇）", "P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Reprisal (party mitigation) [finale]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_26396_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 追魂炮（致命魔法死刑交极光抬血）", "P2 Soul Tether (Magical Tankbuster / Lethal) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_26396_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 追魂炮（致命魔法死刑叠石之心）", "P2 Soul Tether (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
