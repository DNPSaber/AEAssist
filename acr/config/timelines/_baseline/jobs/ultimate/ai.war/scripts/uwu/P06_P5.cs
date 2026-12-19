using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 29052, 37052);
        plan.AllowBurstWindow("p5", 82235, 97235);

        plan.OnMechanic("p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔导核爆 (Raidwide/High)", "P5 Tank Purge (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal");
        plan.OnMechanic("p5_11131_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("追踪射线 (TankBuster/Lethal)", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart");
        plan.OnMechanic("p5_11131_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("追踪射线 (TankBuster/Lethal)", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting");
        plan.OnMechanic("p5_11289_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("火狱之锁 (TankBuster/Low)", "P5 Infernal Fetters (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting");
        plan.OnMechanic("p5_11129_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("吸附式以太炸弹 (TankBuster/High)", "P5 Viscous Aetheroplasm (Magical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [tank swap]")
            .UseCommand("mit.self.thrill");
        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("寒风之啸 (Raidwide/Lethal)", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal");
        plan.OnMechanic("p5_11131_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("追踪射线 (TankBuster/Lethal)", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting");
        plan.OnMechanic("p5_11131_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("追踪射线 (TankBuster/Lethal)", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Holmgang (invuln) [tank swap]")
            .UseCommand("mit.self.holmgang");
    }
}
