using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.RedMage;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 10606, 18606);
        plan.AllowBurstWindow("p5", 70606, 78606);
        plan.AllowBurstWindow("p5", 90776, 110776);
        plan.AllowBurstWindow("p5", 130606, 138606);
        plan.AllowBurstWindow("p5", 190606, 198606);
        plan.AllowBurstWindow("p5", 210776, 230776);
        plan.AllowBurstWindow("p5", 250606, 258606);

        plan.OnMechanic("p5", "p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 无尽顿悟（魔法AOE）· 昏乱（Lv8）", "[D4] P5 Morn Afah (Magical AoE) - Addle (Lv8)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 无尽顿悟（魔法AOE）· 昏乱（Lv8）", "[D4] P5 Morn Afah (Magical AoE) - Addle (Lv8)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 无尽顿悟（魔法AOE）· 抗死（Lv86+，70级同步不可用）", "[D4] P5 Morn Afah (Magical AoE) - Magick Barrier (Lv86+)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();
    }
}
