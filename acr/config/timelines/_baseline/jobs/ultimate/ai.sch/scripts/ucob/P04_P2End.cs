using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Scholar;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end", "p2-end_9937_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2转P3 第七灵灾（上天全屏AOE交异想的幻光）", "P2 Seventh Umbral Era (Magical Raidwide / High) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2-end", "p2-end_9938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2转P3 灵灾之炎（多段连续AOE开疾风怒涛之计）", "P2 Calamitous Flame (Magical Multi-Hit / High) - Expedient (party mitigation & sprint) [3 hits]")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2-end", "p2-end_9939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2转P3 灵灾之焰（落地致命AOE交野战治疗阵）", "P2 Calamitous Blaze (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [post-retarget]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2-end", "p2-end_9940_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2转P3 核爆吐息（致命死刑交深谋远虑之策）", "P2 Flare Breath (Magical Tankbuster / Lethal) - Excogitation (single-target heal) [tank swap]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
    }
}
