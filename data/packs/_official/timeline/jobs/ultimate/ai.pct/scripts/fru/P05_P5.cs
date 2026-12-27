using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Pictomancer;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 10605);
        plan.AllowBurstWindow("p5", 113217, 133217);
        plan.AllowBurstWindow("p5", 143552, 151552);
        plan.AllowBurstWindow("p5", 203552, 211552);
        plan.AllowBurstWindow("p5", 233217, 253217);
        plan.AllowBurstWindow("p5", 263552, 271552);
        plan.AllowBurstWindow("p5", 323552, 331552);
        plan.AllowBurstWindow("p5", 353217, 363552);

        plan.OnMechanic("p5_40311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 死亡轮回（Magical/Raidwide/Lethal）· 昏乱", "[D4] P5 Akh Morn (Magical Raidwide / Lethal) - Addle")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40312_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 死亡轮回（Magical/Raidwide/Lethal）· 昏乱", "[D4] P5 Akh Morn (Magical Raidwide / Lethal) - Addle")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40312_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 死亡轮回（Magical/Raidwide/Lethal）· 油性坦培拉", "[D4] P5 Akh Morn (Magical Raidwide / Lethal) - Tempera Grassa")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40312_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 死亡轮回（Magical/Raidwide/Lethal）· 昏乱", "[D4] P5 Akh Morn (Magical Raidwide / Lethal) - Addle")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
