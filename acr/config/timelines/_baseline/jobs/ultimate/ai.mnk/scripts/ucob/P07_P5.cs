using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Monk;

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

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 无尽顿悟（AOE自保）· 金刚极意", "[D1] P5 Morn Afah (AoE personal) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5 无尽顿悟（AOE自保）· 金刚极意", "[D2] P5 Morn Afah (AoE personal) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 无尽顿悟（AOE）· 真言增疗", "[D1] P5 Morn Afah (AoE) - Mantra (party heal boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_9964_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5 无尽顿悟（AOE）· 真言增疗", "[D2] P5 Morn Afah (AoE) - Mantra (party heal boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd();
    }
}
