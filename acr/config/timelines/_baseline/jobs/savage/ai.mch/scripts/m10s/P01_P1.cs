using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Machinist;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 炽焰冲击（Physical/TankBuster/Lethal）· 武装解除降伤", "[D3] P1 Hot Impact (Physical TankBuster / Lethal) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 火浪回切（Magical/Raidwide/High）· 策动团减", "[D3] P1 Cutback Blaze (Magical Raidwide / High) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
