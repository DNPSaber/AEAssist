using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.DarkKnight;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 5088);
        plan.AllowBurstWindow("p4", 47703, 55703);

        plan.OnMechanic("p4", "p4_45714_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 重雷 (魔法多段/轻伤) · 雪仇团减", "[MT] P4 Hyperconductive Plasma (Magical MultiHit/Low) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45714_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 重雷 (魔法多段/轻伤) · 暗黑布道魔法团减", "[ST] P4 Hyperconductive Plasma (Magical MultiHit/Low) - Dark Missionary (magic)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45713_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷光雨 (魔法死刑/中伤) · 至黑之夜", "[MT] P4 Hail of Thunder (Magical TB/Medium) - The Blackest Night")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45713_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷光雨 (魔法死刑/中伤) · 至黑之夜援护MT", "[ST] P4 Hail of Thunder (Magical TB/Medium) - The Blackest Night (cotank)")
            .UseCommand("mit.ally.blackest_night", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45714_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 重雷 (魔法多段/轻伤) · 暗黑布道魔法团减", "[MT] P4 Hyperconductive Plasma (Magical MultiHit/Low) - Dark Missionary (magic)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45714_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 重雷 (魔法多段/轻伤) · 雪仇团减", "[ST] P4 Hyperconductive Plasma (Magical MultiHit/Low) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
