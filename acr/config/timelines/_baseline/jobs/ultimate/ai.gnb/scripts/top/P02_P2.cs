using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Gunbreaker;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3_384);
        plan.AllowBurstWindow("p2", 3_384, 18_384);
        plan.AllowBurstWindow("p2", 123_384, 138_384);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 太阳射线（Magical/TankBuster/Lethal） · 星云(Lv100为大星云)", "[MT] P2 Solar Ray (Magical TankBuster / Lethal) - Nebula (Lv100: Great Nebula)")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 太阳射线（Magical/TankBuster/Lethal） · 刚玉之心", "[MT] P2 Solar Ray (Magical TankBuster / Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 太阳射线（Magical/TankBuster/Lethal） · 星云(Lv100为大星云)", "[ST] P2 Solar Ray (Magical TankBuster / Lethal) - Nebula (Lv100: Great Nebula)")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 太阳射线（Magical/TankBuster/Lethal） · 刚玉之心", "[ST] P2 Solar Ray (Magical TankBuster / Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P2 盾连击S（Physical/TankBuster/Low） · 刚玉之心", "[MT] P2 Beyond Defense (Physical TankBuster / Low) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 盾连击S（Physical/TankBuster/Low） · 伪装(仅物理)", "[MT] P2 Beyond Defense (Physical TankBuster / Low) - Camouflage (Physical only)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 盾连击S（Physical/TankBuster/Low） · 刚玉之心", "[ST] P2 Beyond Defense (Physical TankBuster / Low) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 盾连击S（Physical/TankBuster/Low） · 伪装(仅物理)", "[ST] P2 Beyond Defense (Physical TankBuster / Low) - Camouflage (Physical only)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 雪仇 · 错峰雪仇", "[MT] P2 Optimized Meteor (Magical MultiHit / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 光之心 · 错峰90s团减", "[ST] P2 Optimized Meteor (Magical MultiHit / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 宇宙记忆（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[ST] P2 Cosmo Memory (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
