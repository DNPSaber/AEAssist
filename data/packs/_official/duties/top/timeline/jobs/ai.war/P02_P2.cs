using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Warrior;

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
            .Note("[MT] P2 太阳射线（Magical/TankBuster/Lethal） · 复仇(Lv100为戮罪)", "[MT] P2 Solar Ray (Magical TankBuster / Lethal) - Vengeance (Lv100: Damnation)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 太阳射线（Magical/TankBuster/Lethal） · 原初的血气", "[MT] P2 Solar Ray (Magical TankBuster / Lethal) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 太阳射线（Magical/TankBuster/Lethal） · 复仇(Lv100为戮罪)", "[ST] P2 Solar Ray (Magical TankBuster / Lethal) - Vengeance (Lv100: Damnation)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 太阳射线（Magical/TankBuster/Lethal） · 原初的血气", "[ST] P2 Solar Ray (Magical TankBuster / Lethal) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P2 盾连击S（Physical/TankBuster/Low） · 原初的血气", "[MT] P2 Beyond Defense (Physical TankBuster / Low) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 盾连击S（Physical/TankBuster/Low） · 原初的血气", "[ST] P2 Beyond Defense (Physical TankBuster / Low) - Bloodwhetting")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 雪仇 · 错峰雪仇", "[MT] P2 Optimized Meteor (Magical MultiHit / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 摆脱 · 错峰90s团减", "[ST] P2 Optimized Meteor (Magical MultiHit / Lethal) - Shake It Off - staggered 90s party mit")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 宇宙记忆（Magical/Raidwide/Lethal） · 雪仇 · 错峰雪仇", "[ST] P2 Cosmo Memory (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
