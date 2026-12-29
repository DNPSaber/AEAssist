using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 45386);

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
            .Note("[H2] P2 斗志昂扬（Magical/Raidwide/Medium）· 炽天附体全团缓回盾", "[H2] P2 Divers' Dare (Magical Raidwide / Medium) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 极限炫技（Magical/Raidwide/Lethal）· 野战治疗阵10%减伤 [untargetable]", "[H2] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [untargetable]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 极限炫技（Magical/Raidwide/Lethal）· 异想的幻光魔法减伤 [untargetable]", "[H2] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation) [untargetable]")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 极限炫技（Magical/Raidwide/Lethal）· 野战治疗阵10%减伤 [untargetable]", "[H1] P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [untargetable]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 深海冲击（Physical/TankBuster/Lethal）· 深谋远虑之策（有豆子时）", "[H1] P2 Deep Impact (Physical TankBuster / Lethal) - Excogitation if Aetherflow [target=st]")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p2", "p2_44486_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 深海冲击（Physical/TankBuster/Lethal）· 深谋远虑之策（有豆子时）", "[H2] P2 Deep Impact (Physical TankBuster / Lethal) - Excogitation if Aetherflow [target=st]")
            .Run(TryExcogitationSt);
    }

    private static void TryExcogitationSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"));
        }
    }
}
