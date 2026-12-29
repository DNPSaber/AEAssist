using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Gunbreaker;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 45386);
        plan.AllowBurstWindow("p2", 90386, 94889);

        plan.OnMechanic("p2", "p2_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 斗志昂扬（Magical/Raidwide/Medium）· 雪仇团减", "[ST] P2 Divers' Dare (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 极限炫技（Magical/Raidwide/Lethal）· 光之心魔法团减 [untargetable]", "[MT] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation) [untargetable]")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 极限炫技（Magical/Raidwide/Lethal）· 光之心魔法团减 [untargetable]", "[ST] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation) [untargetable]")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_46519_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 深海冲击（Physical/Knockback/Medium）· 亲疏自行防击退", "[MT] P2 Deep Impact (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p2", "p2_46519_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 深海冲击（Physical/Knockback/Medium）· 亲疏自行防击退", "[ST] P2 Deep Impact (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 深海冲击（Physical/TankBuster/Lethal）· 刚玉之心支援ST", "[MT] P2 Deep Impact (Physical TankBuster / Lethal) - Heart of Corundum (co-tank mitigation) [target=cotank]")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P2 深海冲击（Physical/TankBuster/Lethal）· 极光支援ST", "[MT] P2 Deep Impact (Physical TankBuster / Lethal) - Aurora (co-tank regen) [target=cotank]")
            .UseCommand("mit.ally.aurora", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 深海冲击（Physical/TankBuster/Lethal）· 铁壁20%减伤 [可选超火流星无敌单吃 / optional Superbolide invuln]", "[ST] P2 Deep Impact (Physical TankBuster / Lethal) - Rampart (20% personal mitigation) [可选超火流星无敌单吃 / optional Superbolide invuln]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 深海冲击（Physical/TankBuster/Lethal）· 刚玉之心", "[ST] P2 Deep Impact (Physical TankBuster / Lethal) - Heart of Corundum (short mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 深海冲击（Physical/TankBuster/Lethal）· 伪装", "[ST] P2 Deep Impact (Physical TankBuster / Lethal) - Camouflage (physical mitigation & parry)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
    }
}
