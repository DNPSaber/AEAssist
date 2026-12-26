using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Gunbreaker;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 32_805, 40_805);
        plan.AllowBurstWindow("p2", 92_805, 107_805);

        plan.OnMechanic("p2_18882_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 龙卷风（Magical/Raidwide/High）· 雪仇 · 错峰雪仇", "[MT] P2 Whirlwind (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 光子炮（Magical/MultiHit/Lethal）· 雪仇 · 错峰雪仇", "[ST] P2 Photon (Magical MultiHit / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18497_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 冲击雷（Magical/TankBuster/High）· 刚玉之心 · Lv80为石之心", "[MT] P2 Crashing Thunder (Magical TankBuster / High) - Heart of Corundum - Lv80: Heart of Stone")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18496_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 冲击波（Magical/Raidwide/High）· 光之心 · 错峰90s团减", "[ST] P2 Crashing Wave (Magical Raidwide / High) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18497_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 冲击雷（Magical/TankBuster/High）· 刚玉之心 · Lv80为石之心", "[ST] P2 Crashing Thunder (Magical TankBuster / High) - Heart of Corundum - Lv80: Heart of Stone")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18514_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 地雷爆炸（Magical/TankBuster/High）· 铁壁", "[MT] P2 Hidden Mine (Magical TankBuster / High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18497_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 冲击雷（Magical/TankBuster/High）· 刚玉之心 · Lv80为石之心", "[MT] P2 Crashing Thunder (Magical TankBuster / High) - Heart of Corundum - Lv80: Heart of Stone")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18497_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 冲击雷（Magical/TankBuster/High）· 刚玉之心 · Lv80为石之心", "[ST] P2 Crashing Thunder (Magical TankBuster / High) - Heart of Corundum - Lv80: Heart of Stone")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 龙卷风（Magical/Raidwide/High）· 光之心 · 错峰90s团减", "[MT] P2 Whirlwind (Magical Raidwide / High) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 龙卷风（Magical/Raidwide/High）· 雪仇 · 错峰雪仇", "[MT] P2 Whirlwind (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18497_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 冲击雷（Magical/TankBuster/High）· 刚玉之心 · Lv80为石之心", "[MT] P2 Crashing Thunder (Magical TankBuster / High) - Heart of Corundum - Lv80: Heart of Stone")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18497_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 冲击雷（Magical/TankBuster/High）· 刚玉之心 · Lv80为石之心", "[ST] P2 Crashing Thunder (Magical TankBuster / High) - Heart of Corundum - Lv80: Heart of Stone")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18496_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 冲击波（Magical/Raidwide/High）· 雪仇 · 错峰雪仇", "[ST] P2 Crashing Wave (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 星云/大星云", "[MT] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Nebula")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 伪装", "[MT] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Camouflage")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 刚玉之心 · Lv80为石之心", "[MT] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Heart of Corundum - Lv80: Heart of Stone")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 星云/大星云", "[ST] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Nebula")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 铁壁", "[ST] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 伪装", "[ST] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Camouflage")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 刚玉之心 · Lv80为石之心", "[ST] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Heart of Corundum - Lv80: Heart of Stone")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
