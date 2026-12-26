using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Monk;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 36718);
        plan.AllowBurstWindow("p5", 74333, 82333);
        plan.AllowBurstWindow("p5", 136718, 156718);

        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 掉落 (物理2连全屏/高伤) · 牵制物理团减", "[D1] P5 Plummet (Physical Raidwide/High, 2 hits) - Feint (Physical, staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 掉落 (物理2连全屏/高伤) · 真言团疗增益", "[D1] P5 Plummet (Physical Raidwide/High, 2 hits) - Mantra")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 掉落 (物理2连全屏/高伤) · 金刚极意AoE减伤", "[D1] P5 Plummet (Physical Raidwide/High, 2 hits) - Riddle of Earth (AoE)")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5 掉落 (物理2连全屏/高伤) · 金刚极意AoE减伤", "[D2] P5 Plummet (Physical Raidwide/High, 2 hits) - Riddle of Earth (AoE)")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5 掉落 (物理3连多段/高伤) · 牵制物理团减", "[D2] P5 Plummet (Physical MultiHit/High, 3 hits) - Feint (Physical, staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5 掉落 (物理3连多段/高伤) · 真言团疗增益", "[D2] P5 Plummet (Physical MultiHit/High, 3 hits) - Mantra")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 掉落 (物理多段/轻伤) · 牵制物理团减", "[D1] P5 Plummet (Physical MultiHit/Low) - Feint (Physical, staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 掉落 (物理多段/轻伤) · 真言团疗增益", "[D1] P5 Plummet (Physical MultiHit/Low) - Mantra")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
    }
}
