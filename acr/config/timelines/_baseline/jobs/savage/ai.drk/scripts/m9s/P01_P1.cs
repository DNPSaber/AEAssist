using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1_48039_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("开场换T普攻 (TankBuster/Physical/High) - 至黑之夜", "P1 Attack (Physical Tankbuster / High) - The Blackest Night (personal shield) [opener, tank swap]")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魅亡之音 (Raidwide/Magical/High) - 雪仇", "P1 Killer Voice (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48039_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Boss 普攻 (TankBuster/Physical/Low) - 铁壁覆盖至硬核之声", "P1 Attack (Physical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("硬核之声 (TankBuster/Magical/Lethal) - 献奉", "P1 Hardcore (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45951_1", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .Note("硬核之声 (TankBuster/Magical/Lethal) - 弃明投暗", "P1 Hardcore (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45951_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("硬核之声 (TankBuster/Magical/Lethal) - 至黑之夜", "P1 Hardcore (Magical Tankbuster / Lethal) - The Blackest Night (personal shield) [2 hits]")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p1_48039_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Boss 普攻 (TankBuster/Physical/Low) - 暗影墙", "P1 Attack (Physical Tankbuster / Low) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48039_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("Boss 普攻 (TankBuster/Physical/Low) - 至黑之夜", "P1 Attack (Physical Tankbuster / Low) - The Blackest Night (personal shield) [3 hits]")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p1_48039_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("Boss 普攻 (TankBuster/Physical/Low) - 行尸走肉", "P1 Attack (Physical Tankbuster / Low) - Living Dead (invuln) [2 hits]")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p1_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("施虐的尖啸 (Raidwide/Magical/High) - 暗黑布道", "P1 Sadistic Screech (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
    }
}
