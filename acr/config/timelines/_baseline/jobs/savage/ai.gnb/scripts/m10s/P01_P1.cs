using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Gunbreaker;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_48639_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (死刑物理/高伤) · 铁壁减伤", "P1 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炽焰冲击 (死刑物理/致死) · 伪装减伤", "P1 Hot Impact (Physical Tankbuster / Lethal) - Camouflage (personal mitigation & parry)")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("炽焰冲击 (死刑物理/致死) · 刚玉之心", "P1 Hot Impact (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48639_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (死刑物理/高伤) · 大星云减伤", "P1 Attack (Physical Tankbuster / High) - Great Nebula (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46523_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("浪顶炽火 (死刑魔法/高伤) · 极光续命", "P1 Flame Floater (Magical Tankbuster / High) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46525_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("浪顶炽火 (死刑魔法/高伤) · 超火流星", "P1 Flame Floater (Magical Tankbuster / High) - Superbolide (invuln)")
            .UseCommand("mit.self.superbolide");
        plan.OnMechanic("p1_48639_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (死刑物理/高伤) · 刚玉之心", "P1 Attack (Physical Tankbuster / High) - Heart of Corundum (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("空中旋火 (连击魔法/中伤) · 光之心魔法团减", "P1 Alley-oop Inferno (Magical Multi-Hit / Medium) - Heart of Light (party magic mitigation) [8 hits]")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (全屏魔法/高伤) · 雪仇团减", "P1 Cutback Blaze (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48639_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (死刑物理/中伤) · 刚玉之心", "P1 Attack (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [3 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
