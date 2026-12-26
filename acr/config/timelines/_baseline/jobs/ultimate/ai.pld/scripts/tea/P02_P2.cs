using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Paladin;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 32805, 40805);
        plan.AllowBurstWindow("p2", 92805, 107805);

        plan.OnMechanic("p2_18882_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 龙卷风（Magical/Raidwide/High）· 雪仇 · 错峰雪仇", "[MT] P2 Whirlwind (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 光子炮（Magical/MultiHit/Lethal）· 武装戍卫 · 翅膀团减", "[ST] P2 Photon (Magical MultiHit / Lethal) - Passage of Arms - Passage of Arms")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 光子炮（Magical/MultiHit/Lethal）· 雪仇 · 错峰雪仇", "[ST] P2 Photon (Magical MultiHit / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18497_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 冲击雷（Magical/TankBuster/High）· 盾阵/圣盾阵", "[MT] P2 Crashing Thunder (Magical TankBuster / High) - Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18496_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 冲击波（Magical/Raidwide/High）· 圣光幕帘 · 错峰90s团减", "[ST] P2 Crashing Wave (Magical Raidwide / High) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18497_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 冲击雷（Magical/TankBuster/High）· 盾阵/圣盾阵", "[ST] P2 Crashing Thunder (Magical TankBuster / High) - Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18514_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 地雷爆炸（Magical/TankBuster/High）· 铁壁", "[MT] P2 Hidden Mine (Magical TankBuster / High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18497_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 冲击雷（Magical/TankBuster/High）· 盾阵/圣盾阵", "[MT] P2 Crashing Thunder (Magical TankBuster / High) - Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18497_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 冲击雷（Magical/TankBuster/High）· 盾阵/圣盾阵", "[ST] P2 Crashing Thunder (Magical TankBuster / High) - Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 龙卷风（Magical/Raidwide/High）· 圣光幕帘 · 错峰90s团减", "[MT] P2 Whirlwind (Magical Raidwide / High) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 龙卷风（Magical/Raidwide/High）· 武装戍卫 · 翅膀团减", "[MT] P2 Whirlwind (Magical Raidwide / High) - Passage of Arms - Passage of Arms")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 龙卷风（Magical/Raidwide/High）· 雪仇 · 错峰雪仇", "[MT] P2 Whirlwind (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18497_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 冲击雷（Magical/TankBuster/High）· 盾阵/圣盾阵", "[MT] P2 Crashing Thunder (Magical TankBuster / High) - Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18497_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 冲击雷（Magical/TankBuster/High）· 盾阵/圣盾阵", "[ST] P2 Crashing Thunder (Magical TankBuster / High) - Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18496_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 冲击波（Magical/Raidwide/High）· 雪仇 · 错峰雪仇", "[ST] P2 Crashing Wave (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 预警/极致防御", "[MT] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Sentinel/Guardian")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 壁垒", "[MT] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Bulwark")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 干预(COTANK) · 支援副T", "[MT] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 盾阵/圣盾阵", "[MT] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 铁壁", "[ST] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 预警/极致防御", "[ST] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Sentinel/Guardian")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 壁垒", "[ST] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Bulwark")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 干预(COTANK) · 支援主T", "[ST] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 盾阵/圣盾阵", "[ST] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
    }
}
