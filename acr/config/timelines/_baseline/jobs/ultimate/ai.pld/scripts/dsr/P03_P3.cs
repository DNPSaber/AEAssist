using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Paladin;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 49682, 57682);
        plan.HoldBurstWindow("p3", 64618, 84311);

        plan.OnMechanic("p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 苦闷怒嚎（Magical/Raidwide/High）· 神圣幕帘 · 错峰90s团减", "[ST] P3 Resentment (Magical Raidwide / High) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 苦闷怒嚎（Magical/Raidwide/High）· 雪仇 · 错峰雪仇", "[ST] P3 Resentment (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 幻象冲（Physical/TankBuster/High）· 铁壁", "[MT] P3 Mirage Dive (Physical TankBuster / High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 幻象冲（Physical/TankBuster/High）· 壁垒", "[MT] P3 Mirage Dive (Physical TankBuster / High) - Bulwark")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 幻象冲（Physical/TankBuster/High）· 干预(COTANK) · 支援主T", "[ST] P3 Mirage Dive (Physical TankBuster / High) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 幻象冲（Physical/TankBuster/High）· 圣盾阵", "[MT] P3 Mirage Dive (Physical TankBuster / High) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_26820_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 幻象冲（Physical/TankBuster/High）· 铁壁", "[ST] P3 Mirage Dive (Physical TankBuster / High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_26820_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 幻象冲（Physical/TankBuster/High）· 壁垒", "[ST] P3 Mirage Dive (Physical TankBuster / High) - Bulwark")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_26820_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 幻象冲（Physical/TankBuster/High）· 干预(COTANK) · 支援副T", "[MT] P3 Mirage Dive (Physical TankBuster / High) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_26820_3", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P3 幻象冲（Physical/TankBuster/High）· 圣盾阵", "[ST] P3 Mirage Dive (Physical TankBuster / High) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_26813_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P3 愤怒波动（Magical/Raidwide/Low）· 神圣幕帘 · 错峰90s团减", "[MT] P3 Steep in Rage (Magical Raidwide / Low) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
    }
}
