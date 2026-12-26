using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Machinist;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53_172, 68_172);

        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 脉冲星震波（Magical/Raidwide/Lethal）· 武装解除", "[D3] P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 脉冲星震波（Magical/Raidwide/Lethal）· 策动", "[D3] P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();
    }
}
