using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_48639_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("开场换T连击普攻 (TankBuster/Physical/High) - 铁壁覆盖至炽焰冲击", "P1 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("炽焰冲击 (TankBuster/Physical/Lethal) - 献奉", "P1 Hot Impact (Physical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("炽焰冲击 (TankBuster/Physical/Lethal) - 至黑之夜", "P1 Hot Impact (Physical Tankbuster / Lethal) - The Blackest Night (personal shield)")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p1_46523_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("浪顶炽火 (TankBuster/Magical/High) - 弃明投暗", "P1 Flame Floater (Magical Tankbuster / High) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46525_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("浪顶炽火 (TankBuster/Magical/High) - 暗影墙", "P1 Flame Floater (Magical Tankbuster / High) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48639_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("换T连击普攻 (TankBuster/Physical/High) - 行尸走肉", "P1 Attack (Physical Tankbuster / High) - Living Dead (invuln) [tank swap, 2 hits]")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p1_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("空中旋火 (MultiHit/Magical/Medium) - 暗黑布道", "P1 Alley-oop Inferno (Magical Multi-Hit / Medium) - Dark Missionary (party magic mitigation) [8 hits]")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (Raidwide/Magical/High) - 雪仇", "P1 Cutback Blaze (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
