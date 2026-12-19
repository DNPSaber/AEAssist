using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 67148);

        plan.OnMechanic("p1_45716_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("开场高频普攻/死刑 (TankBuster/Magical/Low) · 覆盖至黑夜", "P1 unknown_b294 (Magical Tankbuster / Low) - The Blackest Night (personal shield) [opener, 3 hits]")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p1_45716_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("普攻连击 (TankBuster/Magical/Low) · 覆盖奉献", "P1 unknown_b294 (Magical Tankbuster / Low) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45670_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("超增压急行 (Knockback/Physical/Medium) · 覆盖亲疏自行防击退", "P1 Dead Man's Express (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45716_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("普攻点名 (TankBuster/Magical/Low) · 覆盖至黑夜", "P1 unknown_b294 (Magical Tankbuster / Low) - The Blackest Night (personal shield)")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p1_45716_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔法普攻 (TankBuster/Magical/Low) · 覆盖弃暗投明", "P1 unknown_b294 (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45696_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("超增压抽雾 (TankBuster/Magical/Low) · 覆盖行尸走肉", "P1 Dead Man's Windpipe (Magical Tankbuster / Low) - Living Dead (invuln)")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无控急行 (Raidwide/Physical/Lethal) · 覆盖雪仇", "P1 Unlimited Express (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45716_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("上天回归普攻连击 (TankBuster/Magical/Low) · 覆盖至黑夜", "P1 unknown_b294 (Magical Tankbuster / Low) - The Blackest Night (personal shield) [3 hits]")
            .UseCommand("mit.self.blackest_night");
    }
}
