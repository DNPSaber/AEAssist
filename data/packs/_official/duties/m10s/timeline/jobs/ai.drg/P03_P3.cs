using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Dragoon;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 3497);
        plan.AllowBurstWindow("p3", 55497, 75497);
        plan.AllowBurstWindow("p3", 115497, 123497);

        plan.OnMechanic("p3", "p3_46464_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 炽焰冲击（Physical/TankBuster/Low）· 牵制物理减伤", "[D1] P3 Hot Impact (Physical TankBuster / Low) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 深海冲击（Physical/TankBuster/Lethal）· 牵制物理减伤", "[D2] P3 Deep Impact (Physical TankBuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 惊涛骇浪（Magical/Knockback/Medium）· 亲疏自行防击退", "[D1] P3 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p3", "p3_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 惊涛骇浪（Magical/Knockback/Medium）· 亲疏自行防击退", "[D2] P3 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
    }
}
