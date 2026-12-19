using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.DarkKnight;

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
            .Note("后半开场普攻 (TankBuster/Magical/Low) · 覆盖至黑夜", "P3 Attack (Magical Tankbuster / Low) - The Blackest Night (personal shield) [opener, 2 hits]")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("至高无上 (Raidwide/Magical/High) · 覆盖雪仇", "P3 Almagest (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("六连魔法普攻 (TankBuster/Magical/Low) · 覆盖奉献", "P3 Attack (Magical Tankbuster / Low) - Oblation (10% mitigation) [6 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50046_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("暗影神圣 (Raidwide/Magical/High) · 覆盖暗黑布道", "P3 Shrouded Holy (Magical Raidwide / High) - Dark Missionary (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动 (Raidwide/Magical/Lethal) · 覆盖雪仇", "P3 Great Return to Nothing (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔法普攻 (TankBuster/Magical/Low) · 覆盖弃暗投明", "P3 Attack (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重击普攻 (TankBuster/Magical/Medium) · 覆盖铁壁", "P3 Attack (Magical Tankbuster / Medium) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强爆炸 第一轮 (TankBuster/Magical/Medium) · 覆盖暗影墙（15s 持续覆盖两轮强爆炸）", "P3 Violent Burst (Magical Tankbuster / Medium) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50006_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("爆炸 第二轮 (MultiHit/Magical/High) · 覆盖雪仇", "P3 Burst (Magical Multi-Hit / High) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("强爆炸 第二轮 (TankBuster/Magical/Medium) · 覆盖奉献", "P3 Violent Burst (Magical Tankbuster / Medium) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("魔法普攻 (TankBuster/Magical/Low) · 覆盖弃暗投明", "P3 Attack (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("至高无上 (Raidwide/Magical/High) · 覆盖暗黑布道", "P3 Almagest (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
    }
}
