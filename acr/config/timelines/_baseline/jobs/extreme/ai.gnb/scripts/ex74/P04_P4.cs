using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Gunbreaker;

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
            .Note("[ST] P4 重雷 (魔法多段/轻伤) · 光之心魔法团减", "[ST] P4 Hyperconductive Plasma (Magical MultiHit/Low) - Heart of Light (magic)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45713_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷光雨 (魔法死刑/中伤) · 刚玉之心", "[MT] P4 Hail of Thunder (Magical TB/Medium) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45713_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷光雨 (魔法死刑/中伤) · 刚玉之心援护MT", "[ST] P4 Hail of Thunder (Magical TB/Medium) - Heart of Corundum (cotank)")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45714_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 重雷 (魔法多段/轻伤) · 光之心魔法团减", "[MT] P4 Hyperconductive Plasma (Magical MultiHit/Low) - Heart of Light (magic)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45714_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 重雷 (魔法多段/轻伤) · 雪仇团减", "[ST] P4 Hyperconductive Plasma (Magical MultiHit/Low) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45715_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷电爆发 (魔法2连死刑/致命) · 刚玉之心", "[MT] P4 Lightning Burst (Magical TB/Lethal, 2 hits) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45715_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷电爆发 (魔法2连死刑/致命) · 刚玉之心", "[ST] P4 Lightning Burst (Magical TB/Lethal, 2 hits) - Heart of Corundum")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
