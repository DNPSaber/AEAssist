using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Ninja;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 3497);
        plan.AllowBurstWindow("p3", 55497, 70497);
        plan.AllowBurstWindow("p3", 115497, 123497);

        plan.OnMechanic("p3", "p3_46464_1", TimelineAnchor.Impact, leadMs: 10000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 炽焰冲击（Physical/TankBuster/Low）· 提前牵制避开忍者爆发结印", "[D1] P3 Hot Impact (Physical TankBuster / Low) - Feint (early pre-burst window)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_44486_1", TimelineAnchor.Impact, leadMs: 12000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 深海冲击（Physical/TankBuster/Lethal）· 提前牵制避开忍者结印", "[D2] P3 Deep Impact (Physical TankBuster / Lethal) - Feint (early Mudra-safe window)")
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

        plan.OnMechanic("p3", "p3_46538_1", TimelineAnchor.Impact, leadMs: 12000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 火浪回切（Magical/Raidwide/High）· 提前残影自保", "[D1] P3 Cutback Blaze (Magical Raidwide / High) - Shade Shift (early personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_46538_1", TimelineAnchor.Impact, leadMs: 12000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 火浪回切（Magical/Raidwide/High）· 提前残影自保", "[D2] P3 Cutback Blaze (Magical Raidwide / High) - Shade Shift (early personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}
