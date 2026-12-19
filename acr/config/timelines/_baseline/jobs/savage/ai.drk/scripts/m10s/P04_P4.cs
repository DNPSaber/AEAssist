using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.DarkKnight;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 37397);
        plan.AllowBurstWindow("p4", 82397, 90397);
        plan.AllowBurstWindow("p4", 142397, 157397);

        plan.OnMechanic("p4_46546_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("极限浪波 (TankBuster/Magical/Low) - 弃明投暗", "P4 Xtreme Wave (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46545_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限浪波 (Raidwide/Magical/Medium) - 雪仇", "P4 Xtreme Wave (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46546_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("极限浪波 (TankBuster/Magical/Low) - 献奉", "P4 Xtreme Wave (Magical Tankbuster / Low) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48640_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Low) - 铁壁", "P4 Attack (Physical Tankbuster / Low) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限火蛇夺浪 (Raidwide/Magical/Lethal) - 雪仇", "P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46511_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限水蛇夺浪 (Raidwide/Magical/High) - 暗黑布道", "P4 Xtreme Watersnaking (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("立式火浪 (TankBuster/Magical/High) - 弃明投暗", "P4 Vertical Blast (Magical Tankbuster / High) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("立式水浪 (TankBuster/Magical/Lethal) - 献奉", "P4 Vertical Plunge (Magical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48639_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Medium) - 铁壁", "P4 Attack (Physical Tankbuster / Medium) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46578_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("水浪急转 (TankBuster/Magical/Medium) - 暗影墙", "P4 Plunging Snap (Magical Tankbuster / Medium) - Shadowed Vigil (major personal mitigation) [4 hits]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48640_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Medium) - 行尸走肉", "P4 Attack (Physical Tankbuster / Medium) - Living Dead (invuln)")
            .UseCommand("mit.self.living_dead");
    }
}
