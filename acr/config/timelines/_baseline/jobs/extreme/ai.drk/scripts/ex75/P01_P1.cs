using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_49937_1", TimelineAnchor.Impact, leadMs: 760, windowMs: 2000)
            .Note("开场四连换T死刑 (TankBuster/Magical/High) · 覆盖至黑夜", "P1 Attack (Magical Tankbuster / High) - The Blackest Night (personal shield) [opener, tank swap, 4 hits]")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p1_49937_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("换T死刑 (TankBuster/Magical/High) · 覆盖至黑夜", "P1 Attack (Magical Tankbuster / High) - The Blackest Night (personal shield) [tank swap]")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动 (Raidwide/Magical/Lethal) · 覆盖雪仇", "P1 Great Return to Nothing (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49937_3", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("二连魔法普攻 (TankBuster/Magical/Low) · 覆盖至黑夜", "P1 Attack (Magical Tankbuster / Low) - The Blackest Night (personal shield) [2 hits]")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p1_49937_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("二连魔法普攻 (TankBuster/Magical/Low) · 覆盖弃暗投明", "P1 Attack (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("核心熔毁 (MultiHit/Magical/High) · 覆盖暗黑布道", "P1 Meltdown (Magical Multi-Hit / High) - Dark Missionary (party magic mitigation) [8 hits]")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49937_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("二连魔法普攻 (TankBuster/Magical/Low) · 覆盖至黑夜", "P1 Attack (Magical Tankbuster / Low) - The Blackest Night (personal shield) [2 hits]")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p1_50007_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("强爆炸 第一轮 (TankBuster/Magical/High) · 覆盖至黑夜", "P1 Violent Burst (Magical Tankbuster / High) - The Blackest Night (personal shield)")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p1_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("强爆炸 第二轮 (TankBuster/Magical/High) · 覆盖奉献", "P1 Violent Burst (Magical Tankbuster / High) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50035_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("集束波动 (Raidwide/Magical/High) · 覆盖弃暗投明", "P1 Dense Emptiness (Magical Raidwide / High) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49937_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("二连魔法普攻 (TankBuster/Magical/Low) · 覆盖至黑夜", "P1 Attack (Magical Tankbuster / Low) - The Blackest Night (personal shield) [2 hits]")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深度冻结 (Raidwide/Magical/Lethal) · 覆盖雪仇", "P1 Deep Freeze (Magical Raidwide / Lethal) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50049_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("流星雨 (Raidwide/Magical/Lethal) · 覆盖暗黑布道", "P1 Meteorain (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49937_8", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("转场前普攻 (TankBuster/Magical/Low) · 覆盖至黑夜", "P1 Attack (Magical Tankbuster / Low) - The Blackest Night (personal shield) [pre-intermission, 2 hits]")
            .UseCommand("mit.self.blackest_night");
    }
}
