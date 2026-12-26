using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 12500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 炽焰冲击（Physical/TankBuster/Lethal）· 提前牵制避开忍者起手结印", "[D1] P1 Hot Impact (Physical TankBuster / Lethal) - Feint (early pre-opener window)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 12000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 火浪回切（Magical/Raidwide/High）· 提前残影避开1分钟结印", "[D1] P1 Cutback Blaze (Magical Raidwide / High) - Shade Shift (early personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 12000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 火浪回切（Magical/Raidwide/High）· 提前残影避开1分钟结印", "[D2] P1 Cutback Blaze (Magical Raidwide / High) - Shade Shift (early personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}
