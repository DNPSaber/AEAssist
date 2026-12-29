using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Monk;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        plan.OnMechanic("p1", "p1_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 粗暴之雨 (魔法多段/中伤) · 真言团队增疗", "[D1] P1 Brutal Rain (Magical MultiHit/Med, 3 hits) - Mantra (party heal boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45942_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 共振波 (魔法多段/中伤) · 金刚极意个人减伤", "[D1] P1 Blast Beat (Magical MultiHit/Med, 12 hits) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 粗暴之雨 (魔法多段/中伤) · 真言团队增疗", "[D2] P1 Brutal Rain (Magical MultiHit/Med, 3 hits) - Mantra (party heal boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45942_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 共振波 (魔法多段/中伤) · 金刚极意个人减伤", "[D2] P1 Blast Beat (Magical MultiHit/Med, 12 hits) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
    }
}
