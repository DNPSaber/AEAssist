using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Samurai;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46_317, 54_317);
        plan.AllowBurstWindow("p2", 73_845, 88_845);
        plan.AllowBurstWindow("p2", 106_317, 114_317);

        plan.OnMechanic("p2_26382_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 黑暗高跳（麻将物理分摊死刑交牵制）", "P2 Dark High Jump (Physical Tankbuster / Medium) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26388_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 暴君之瞳1（致命全团AOE交天眼通）", "P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26388_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 暴君之瞳2（致命全团AOE交天眼通）", "P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26416_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 末尾攻击2（高伤死刑交天眼通）", "P2 attack (Magical Tankbuster / Medium) - Tengentsu (personal mitigation) [4 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
