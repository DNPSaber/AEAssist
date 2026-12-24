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

        plan.OnMechanic("p5_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (物理致命死刑) · 牵制", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 (全屏物理高伤AOE) · 真言", "P5 Plummet (Physical Raidwide / High) - Mantra (party healing boost) [2 hits]")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45669_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("掉落 (物理高伤多段分摊) · 金刚极意", "P5 Plummet (Physical Multi-Hit / High) - Riddle of Earth (personal mitigation) [3 hits]")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
    }
}
