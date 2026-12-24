using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Scholar;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end", "p5");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 15446);

        plan.OnMechanic("p4", "p4_25368_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 战女神冲击波（连续多段伤害交野战治疗阵）", "P4 Shockwave (Magical Multi-Hit / High) - Sacred Soil (party 10% mitigation & regen) [10 hits]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_25369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 光翼闪 #1（高伤死刑交深谋远虑之策）", "P4 Brightwing (Magical Tankbuster / High) - Excogitation (single-target heal) [2 hits]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_25369_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 光翼闪 #3（高伤死刑交生命回生法）", "P4 Brightwing (Magical Tankbuster / High) - Protraction (max HP & healing boost) [2 hits]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_25316_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 纯洁心灵（转场致命AOE交野战治疗阵）", "P4 Pure of Heart (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [intermission]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
    }
}
