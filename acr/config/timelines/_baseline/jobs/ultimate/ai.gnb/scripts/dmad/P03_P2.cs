using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Gunbreaker;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46417, 61417);
        plan.AllowBurstWindow("p2", 106417, 114417);
        plan.AllowBurstWindow("p2", 166417, 168746);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 终末双腕（Physical/TankBuster/Lethal）· 大星云 · 可选超火流星单吃", "[MT] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Great Nebula - optional Superbolide")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 终末双腕（Physical/TankBuster/Lethal）· 大星云 · 可选超火流星单吃", "[ST] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Great Nebula - optional Superbolide")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 终末双腕（Physical/TankBuster/Lethal）· 伪装", "[MT] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Camouflage")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 终末双腕（Physical/TankBuster/Lethal）· 伪装", "[ST] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Camouflage")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 终末双腕（Physical/TankBuster/Lethal）· 刚玉之心", "[MT] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 终末双腕（Physical/TankBuster/Lethal）· 刚玉之心(COTANK) · 支援主T", "[ST] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 遗弃末世（Magical/Raidwide/Lethal）· 光之心 · 错峰90s团减", "[MT] P2 Forsaken (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 遗弃末世（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P2 Forsaken (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47809_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 咏唱危机·散碎（Magical/TankBuster/High）· 铁壁", "[MT] P2 Spellscatter (Magical TankBuster / High) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47809_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 咏唱危机·散碎（Magical/TankBuster/High）· 刚玉之心", "[MT] P2 Spellscatter (Magical TankBuster / High) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47809_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 咏唱危机·散碎（Magical/TankBuster/High）· 刚玉之心(COTANK) · 支援主T", "[ST] P2 Spellscatter (Magical TankBuster / High) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47810_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 咏唱危机·波动（Magical/TankBuster/High）· 刚玉之心", "[MT] P2 Spellwave (Magical TankBuster / High) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47810_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 咏唱危机·波动（Magical/TankBuster/High）· 刚玉之心", "[MT] P2 Spellwave (Magical TankBuster / High) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47810_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 咏唱危机·波动（Magical/TankBuster/High）· 刚玉之心(COTANK) · 支援主T", "[ST] P2 Spellwave (Magical TankBuster / High) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 制裁之光（Magical/Raidwide/Lethal）· 光之心 · 错峰90s团减", "[ST] P2 Light of Judgment (Magical Raidwide / Lethal) - Heart of Light - staggered 90s party mit")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 制裁之光（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P2 Light of Judgment (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 破坏之翼（Magical/TankBuster/Lethal）· 铁壁", "[MT] P2 Wings of Destruction (Magical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 破坏之翼（Magical/TankBuster/Lethal）· 铁壁", "[ST] P2 Wings of Destruction (Magical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 破坏之翼（Magical/TankBuster/Lethal）· 刚玉之心", "[MT] P2 Wings of Destruction (Magical TankBuster / Lethal) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 破坏之翼（Magical/TankBuster/Lethal）· 刚玉之心(COTANK) · 支援主T", "[ST] P2 Wings of Destruction (Magical TankBuster / Lethal) - Heart of Corundum [target=cotank] - support co-tank")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 终末双腕（Physical/TankBuster/Lethal）· 大星云 · 可选超火流星单吃", "[MT] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Great Nebula - optional Superbolide")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 终末双腕（Physical/TankBuster/Lethal）· 大星云 · 可选超火流星单吃", "[ST] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Great Nebula - optional Superbolide")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 终末双腕（Physical/TankBuster/Lethal）· 伪装", "[MT] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Camouflage")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 终末双腕（Physical/TankBuster/Lethal）· 伪装", "[ST] P2 Ultimate Embrace (Physical TankBuster / Lethal) - Camouflage")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
    }
}
