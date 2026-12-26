using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Machinist;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 8_217);
        plan.AllowBurstWindow("p5", 113_217, 128_217);
        plan.AllowBurstWindow("p5", 233_217, 248_217);
        plan.AllowBurstWindow("p5", 353_217, 363_552);

        plan.OnMechanic("p5_40306_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 光尘之剑（Physical/Raidwide/Lethal）· 策动", "[D3] P5 Fulgent Blade (Physical Raidwide / Lethal) - Tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 光尘之剑（Physical/Raidwide/Lethal）· 策动", "[D3] P5 Fulgent Blade (Physical Raidwide / Lethal) - Tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40312_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 死亡轮回（Magical/Raidwide/Lethal）· 武装解除", "[D3] P5 Akh Morn (Magical Raidwide / Lethal) - Dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P5 光尘之剑（Physical/Raidwide/Lethal）· 策动", "[D3] P5 Fulgent Blade (Physical Raidwide / Lethal) - Tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();
    }
}
