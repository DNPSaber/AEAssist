using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Paladin;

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
            .Note("[MT] P2 极限炫技（Magical/Raidwide/Lethal）· 神圣幕帘群盾 [untargetable]", "[MT] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Divine Veil (party shield) [untargetable]")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 极限炫技（Magical/Raidwide/Lethal）· 神圣幕帘群盾 [untargetable]", "[ST] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Divine Veil (party shield) [untargetable]")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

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
            .Note("[MT] P2 深海冲击（Physical/TankBuster/Lethal）· 干预支援ST", "[MT] P2 Deep Impact (Physical TankBuster / Lethal) - Intervention (co-tank mitigation) [target=cotank]")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 深海冲击（Physical/TankBuster/Lethal）· 铁壁20%减伤 [可选神圣领域无敌单吃 / optional Hallowed Ground invuln]", "[ST] P2 Deep Impact (Physical TankBuster / Lethal) - Rampart (20% personal mitigation) [可选神圣领域无敌单吃 / optional Hallowed Ground invuln]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 深海冲击（Physical/TankBuster/Lethal）· 圣盾阵", "[ST] P2 Deep Impact (Physical TankBuster / Lethal) - Holy Sheltron (short mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P2 深海冲击（Physical/TankBuster/Lethal）· 壁垒", "[ST] P2 Deep Impact (Physical TankBuster / Lethal) - Bulwark (physical parry)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
    }
}
