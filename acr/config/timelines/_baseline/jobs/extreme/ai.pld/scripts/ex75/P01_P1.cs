using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Paladin;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_49937_1", TimelineAnchor.Impact, leadMs: 760, windowMs: 2000)
            .Note("开场死刑/攻击 (TankBuster/High) · 圣盾阵自保", "P1 Attack (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [opener, tank swap, 4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_49937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("死刑/攻击 (TankBuster/High) · 圣盾阵自保", "P1 Attack (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动 (Raidwide/Lethal) · 神圣幕帘全队护盾", "P1 Great Return to Nothing (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49937_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P1 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_49937_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P1 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("核心熔毁 (MultiHit/High) · 雪仇团减", "P1 Meltdown (Magical Multi-Hit / High) - Reprisal (party mitigation) [8 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49937_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P1 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强爆炸 (TankBuster/High) · 圣盾阵自保", "P1 Violent Burst (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强爆炸 (TankBuster/High) · 圣盾阵自保", "P1 Violent Burst (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_50035_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("集束波动 (Raidwide/High) · 神圣幕帘全队护盾", "P1 Dense Emptiness (Magical Raidwide / High) - Divine Veil (party shield) [2 hits]")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49937_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P1 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深度冻结 (Raidwide/Lethal) · 雪仇团减", "P1 Deep Freeze (Magical Raidwide / Lethal) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49937_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P1 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_50049_2", TimelineAnchor.Impact, leadMs: 1200, windowMs: 2000)
            .Note("流星雨 (Raidwide/Lethal) · 武装戍卫团减", "P1 Meteorain (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49937_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P1 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
    }
}
