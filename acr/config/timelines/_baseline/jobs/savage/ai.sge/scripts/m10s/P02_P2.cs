using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Sage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 50386);

        plan.OnMechanic("p2", "p2_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 惊涛骇浪（Magical/Knockback/Medium）· 沉稳咏唱防击退", "[H1] P2 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p2", "p2_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 惊涛骇浪（Magical/Knockback/Medium）· 沉稳咏唱防击退", "[H2] P2 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p2", "p2_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 斗志昂扬（Magical/Raidwide/Medium）· 哲学增疗群HoT", "[H2] P2 Divers' Dare (Magical Raidwide / Medium) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 极限炫技（Magical/Raidwide/Lethal）· 坚角清汁10%减伤 [untargetable]", "[H2] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen) [untargetable]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 极限炫技（Magical/Raidwide/Lethal）· 坚角清汁10%减伤 [untargetable]", "[H1] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen) [untargetable]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 深海冲击（Physical/TankBuster/Lethal）· 白牛清汁10%减伤给ST", "[H1] P2 Deep Impact (Physical TankBuster / Lethal) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 深海冲击（Physical/TankBuster/Lethal）· 白牛清汁10%减伤给ST", "[H2] P2 Deep Impact (Physical TankBuster / Lethal) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
