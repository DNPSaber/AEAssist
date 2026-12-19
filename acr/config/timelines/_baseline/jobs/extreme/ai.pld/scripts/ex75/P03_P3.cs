using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Paladin;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 8125);
        plan.AllowBurstWindow("p3", 53125, 61125);
        plan.AllowBurstWindow("p3", 113125, 128125);
        plan.AllowBurstWindow("p3", 173125, 181125);

        plan.OnMechanic("p3_50030_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无光的世界 (MultiHit/Medium) · 雪仇团减", "P3 Lightless World (Magical Multi-Hit / Medium) - Reprisal (party mitigation) [8 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P3 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("至高无上 (Raidwide/High) · 神圣幕帘全队护盾", "P3 Almagest (Magical Raidwide / High) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P3 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_49937_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P3 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [6 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_50046_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("暗影神圣 (Raidwide/High) · 雪仇团减", "P3 Shrouded Holy (Magical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P3 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动 (Raidwide/Lethal) · 武装戍卫团减", "P3 Great Return to Nothing (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P3 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_49937_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("死刑/攻击 (TankBuster/Medium) · 圣盾阵自保", "P3 Attack (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_49937_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P3 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("核心熔毁 (MultiHit/High) · 神圣幕帘全队护盾", "P3 Meltdown (Magical Multi-Hit / High) - Divine Veil (party shield) [8 hits]")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强爆炸 (TankBuster/Medium) · 圣盾阵自保", "P3 Violent Burst (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强爆炸 (TankBuster/Medium) · 圣盾阵自保", "P3 Violent Burst (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_50006_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("爆炸 (MultiHit/High) · 雪仇团减", "P3 Burst (Magical Multi-Hit / High) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P3 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_49937_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A/攻击 (TankBuster/Low) · 圣盾阵自保", "P3 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
    }
}
