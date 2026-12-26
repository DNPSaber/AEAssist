using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Machinist;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 77_047, 92_047);
        plan.HoldBurstWindow("p2", 179_036, 204_787);
        plan.AllowBurstWindow("p2", 204_787, 219_787);

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 钻石星尘（Magical/Raidwide/Lethal）· 策动", "[D3] P2 Diamond Dust (Magical Raidwide / Lethal) - Tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 光之失控（Magical/Raidwide/Lethal）· 武装解除", "[D3] P2 Light Rampant (Magical Raidwide / Lethal) - Dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 光之失控（Magical/Raidwide/Lethal）· 策动", "[D3] P2 Light Rampant (Magical Raidwide / Lethal) - Tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 融合光波（Magical/Raidwide/Lethal）· 武装解除", "[D3] P2 Junction (Magical Raidwide / Lethal) - Dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 融合光波（Magical/Raidwide/Lethal）· 策动", "[D3] P2 Junction (Magical Raidwide / Lethal) - Tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();
    }
}
