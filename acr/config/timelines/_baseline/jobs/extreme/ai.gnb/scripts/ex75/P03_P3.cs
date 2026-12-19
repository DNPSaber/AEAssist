using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Gunbreaker;

/// <summary>
/// 恩欧歼殛战 P3（恩欧 后半）绝枪战士脚本。
/// </summary>
public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 8125);
        plan.AllowBurstWindow("p3", 53125, 61125);
        plan.AllowBurstWindow("p3", 113125, 128125);
        plan.AllowBurstWindow("p3", 173125, 181125);

        plan.OnMechanic("p3_49937_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("平A死刑 (TankBuster/Magical/Low) - 刚玉之心", "P3 Attack (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("至高无上 (Raidwide/Magical/High) - 雪仇", "P3 Almagest (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("平A死刑 (TankBuster/Magical/Low) - 刚玉之心", "P3 Attack (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50046_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("暗影神圣 (Raidwide/Magical/High) - 光之心全团魔法减伤", "P3 Shrouded Holy (Magical Raidwide / High) - Heart of Light (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("平A死刑 (TankBuster/Magical/Low) - 刚玉之心", "P3 Attack (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动 (Raidwide/Magical/Lethal) - 雪仇", "P3 Great Return to Nothing (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A死刑 (TankBuster/Magical/Low) - 铁壁", "P3 Attack (Magical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("平A死刑 (TankBuster/Magical/Medium) - 刚玉之心", "P3 Attack (Magical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A死刑 (TankBuster/Magical/Low) - 大星云", "P3 Attack (Magical Tankbuster / Low) - Great Nebula (major personal mitigation) [3 hits]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50007_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("强爆炸第一段 (TankBuster/Magical/Medium) - 刚玉之心", "P3 Violent Burst (Magical Tankbuster / Medium) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("强爆炸第二段 (TankBuster/Magical/Medium) - 极光覆盖", "P3 Violent Burst (Magical Tankbuster / Medium) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50006_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("爆炸第二轮 (MultiHit/Magical/High) - 雪仇", "P3 Burst (Magical Multi-Hit / High) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("至高无上 (Raidwide/Magical/High) - 光之心全团魔法减伤", "P3 Almagest (Magical Raidwide / High) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
    }
}
