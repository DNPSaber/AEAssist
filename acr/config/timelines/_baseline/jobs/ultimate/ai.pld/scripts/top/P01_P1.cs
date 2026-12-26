using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Paladin;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.HoldBurstWindow("p1-end", 0, 3384);
        plan.AllowBurstWindow("p1-end", 3384, 4586);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 冲击波（Magical/TankBuster/Lethal） · 铁壁", "[MT] P1 Blaster (Magical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 冲击波（Magical/TankBuster/Lethal） · 圣盾阵", "[MT] P1 Blaster (Magical TankBuster / Lethal) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 冲击波（Magical/TankBuster/Lethal） · 圣盾阵", "[MT] P1 Blaster (Magical TankBuster / Lethal) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 冲击波（Magical/TankBuster/Lethal） · 干预(cotank) · 支援搭档坦克", "[MT] P1 Blaster (Magical TankBuster / Lethal) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 冲击波（Magical/TankBuster/Lethal） · 铁壁", "[ST] P1 Blaster (Magical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31498_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 冲击波（Magical/TankBuster/Lethal） · 圣盾阵", "[ST] P1 Blaster (Magical TankBuster / Lethal) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 大功率波动炮P（Magical/Raidwide/High） · 雪仇 · 错峰雪仇", "[MT] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 大功率波动炮P（Magical/Raidwide/High） · 圣光幕帘 · 错峰90s团减", "[ST] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 大功率波动炮P（Magical/Raidwide/High） · 圣光幕帘 · 错峰90s团减", "[MT] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31503_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 大功率波动炮P（Magical/Raidwide/High） · 雪仇 · 错峰雪仇", "[ST] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_31504_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 扩散波动炮P（Magical/TankBuster/Lethal） · 圣盾阵 · 可选神圣领域单吃", "[MT] P1 Diffuse Wave Cannon Kyrios (Magical TankBuster / Lethal) - Holy Sheltron - optional Hallowed Ground")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_31504_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 扩散波动炮P（Magical/TankBuster/Lethal） · 圣盾阵 · 可选神圣领域单吃", "[ST] P1 Diffuse Wave Cannon Kyrios (Magical TankBuster / Lethal) - Holy Sheltron - optional Hallowed Ground")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
    }
}
