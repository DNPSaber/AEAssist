using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Paladin;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 18384);
        plan.AllowBurstWindow("p2", 123384, 138384);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 太阳射线（Magical/TankBuster/Lethal） · 预警(Lv100为极端防御)", "[MT] P2 Solar Ray (Magical TankBuster / Lethal) - Sentinel (Lv100: Guardian)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 太阳射线（Magical/TankBuster/Lethal） · 圣盾阵", "[MT] P2 Solar Ray (Magical TankBuster / Lethal) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 太阳射线（Magical/TankBuster/Lethal） · 预警(Lv100为极端防御)", "[ST] P2 Solar Ray (Magical TankBuster / Lethal) - Sentinel (Lv100: Guardian)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 太阳射线（Magical/TankBuster/Lethal） · 圣盾阵", "[ST] P2 Solar Ray (Magical TankBuster / Lethal) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.AtPhaseTime("p2", 49048, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 能量放出 · 防击退(可选)", "[MT] P2 Discharger - Anti-KB (optional)")
            .UseCommand("util.anti_kb");

        plan.AtPhaseTime("p2", 49048, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 能量放出 · 防击退(可选)", "[ST] P2 Discharger - Anti-KB (optional)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 盾连击S（Physical/TankBuster/Low） · 圣盾阵", "[MT] P2 Beyond Defense (Physical TankBuster / Low) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 盾连击S（Physical/TankBuster/Low） · 壁垒(仅物理)", "[MT] P2 Beyond Defense (Physical TankBuster / Low) - Bulwark (Physical only)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 盾连击S（Physical/TankBuster/Low） · 圣盾阵", "[ST] P2 Beyond Defense (Physical TankBuster / Low) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 盾连击S（Physical/TankBuster/Low） · 壁垒(仅物理)", "[ST] P2 Beyond Defense (Physical TankBuster / Low) - Bulwark (Physical only)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 雪仇 · 错峰雪仇", "[MT] P2 Optimized Meteor (Magical MultiHit / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 圣光幕帘 · 错峰90s团减", "[ST] P2 Optimized Meteor (Magical MultiHit / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 宇宙记忆（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[ST] P2 Cosmo Memory (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 宇宙记忆（Magical/Raidwide/Lethal） · 武装戍卫 · 额外团减", "[ST] P2 Cosmo Memory (Magical Raidwide / Lethal) - Passage of Arms - extra party mit")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
    }
}
