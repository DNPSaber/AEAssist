using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Paladin;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_48639_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P1 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炽焰冲击 (致命物理死刑) - 守护者", "P1 Hot Impact (Physical Tankbuster / Lethal) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炽焰冲击 (致命物理死刑) - 圣盾阵叠减", "P1 Hot Impact (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_48639_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 铁壁", "P1 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46523_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("浪顶炽火 (高伤魔法连击) - 圣盾阵", "P1 Flame Floater (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_46525_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("浪顶炽火 (高伤魔法连击) - 圣盾阵", "P1 Flame Floater (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_46526_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("浪顶炽火 (中伤魔法连击) - 神圣领域无敌", "P1 Flame Floater (Magical Tankbuster / Medium) - Hallowed Ground (invuln)")
            .UseCommand("mit.self.hallowed_ground");
        plan.OnMechanic("p1_48639_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 壁垒", "P1 Attack (Physical Tankbuster / High) - Bulwark (guaranteed block) [tank swap, 2 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48639_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (高伤物理平A) - 圣盾阵", "P1 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("空中旋火 (中伤多段分摊) - 雪仇", "P1 Alley-oop Inferno (Magical Multi-Hit / Medium) - Reprisal (party mitigation) [8 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48639_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P1 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (高伤魔法全屏) - 神圣幕帘", "P1 Cutback Blaze (Magical Raidwide / High) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48639_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P1 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_48639_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P1 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_48639_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P1 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_48640_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P1 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
    }
}
