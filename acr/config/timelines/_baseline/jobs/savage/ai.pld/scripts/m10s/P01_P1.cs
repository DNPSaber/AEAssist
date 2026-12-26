using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Paladin;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 火浪回切（Magical/Raidwide/High）· 雪仇团减", "[MT] P1 Cutback Blaze (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46520_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 斗志昂扬（Magical/Raidwide/Medium）· 雪仇团减", "[ST] P1 Divers' Dare (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 空中旋火（Magical/MultiHit/Medium）· 神圣幕帘群盾", "[MT] P1 Alley-oop Inferno (Magical MultiHit / Medium) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 火浪回切（Magical/Raidwide/High）· 神圣幕帘群盾", "[ST] P1 Cutback Blaze (Magical Raidwide / High) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 炽焰冲击（Physical/TankBuster/Lethal）· 铁壁20%减伤", "[MT] P1 Hot Impact (Physical TankBuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 炽焰冲击（Physical/TankBuster/Lethal）· 圣盾阵", "[MT] P1 Hot Impact (Physical TankBuster / Lethal) - Holy Sheltron (short mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 炽焰冲击（Physical/TankBuster/Lethal）· 壁垒", "[MT] P1 Hot Impact (Physical TankBuster / Lethal) - Bulwark (physical parry)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 炽焰冲击（Physical/TankBuster/Lethal）· 铁壁20%减伤", "[ST] P1 Hot Impact (Physical TankBuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 炽焰冲击（Physical/TankBuster/Lethal）· 圣盾阵", "[ST] P1 Hot Impact (Physical TankBuster / Lethal) - Holy Sheltron (short mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 炽焰冲击（Physical/TankBuster/Lethal）· 壁垒", "[ST] P1 Hot Impact (Physical TankBuster / Lethal) - Bulwark (physical parry)")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46523_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P1 浪顶炽火（Magical/TankBuster/High）· 守护者", "[MT] P1 Flame Floater (Magical TankBuster / High) - Guardian (major mitigation)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46523_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P1 浪顶炽火（Magical/TankBuster/High）· 干预支援搭档", "[ST] P1 Flame Floater (Magical TankBuster / High) - Intervention (co-tank mitigation) [target=cotank]")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
    }
}
