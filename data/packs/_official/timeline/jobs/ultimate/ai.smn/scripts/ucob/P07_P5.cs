using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Summoner;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 10606, 18606);
        plan.AllowBurstWindow("p5", 70606, 88606);
        plan.AllowBurstWindow("p5", 130606, 138606);
        plan.AllowBurstWindow("p5", 190606, 208606);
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

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 无尽顿悟（AOE自保）· 守护之光（Lv2）", "[D4] P5 Morn Afah (AoE personal) - Radiant Aegis (Lv2)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9964_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 无尽顿悟（AOE自保）· 守护之光（Lv2）", "[D4] P5 Morn Afah (AoE personal) - Radiant Aegis (Lv2)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
