using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Paladin;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50030, 65030);

        plan.OnMechanic("p4_49937_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P4 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_49937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P4 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_49985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("聚能波动 (TankBuster/Medium) · 圣盾阵自保", "P4 Passage of Naught (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_49937_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("死刑/攻击 (TankBuster/Medium) · 圣盾阵自保", "P4 Attack (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_49937_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P4 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_49937_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("死刑/攻击 (TankBuster/Medium) · 圣盾阵自保", "P4 Attack (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
    }
}
