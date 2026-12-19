using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Paladin;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 45386);
        plan.AllowBurstWindow("p2", 90386, 94889);

        plan.OnMechanic("p2_48640_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P2 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_46540_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("惊涛骇浪 (击退机制) - 亲疏自行防击退", "P2 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_48640_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P2 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_48640_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P2 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深海冲击 (致命物理死刑) - 守护者", "P2 Deep Impact (Physical Tankbuster / Lethal) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深海冲击 (致命物理死刑) - 圣盾阵叠减", "P2 Deep Impact (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (中伤魔法全屏) - 雪仇", "P2 Divers' Dare (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_48640_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P2 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限炫技 (致命魔法全屏) - 神圣幕帘", "P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_48640_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 壁垒", "P2 Attack (Physical Tankbuster / Low) - Bulwark (guaranteed block) [2 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_48639_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P2 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
    }
}
