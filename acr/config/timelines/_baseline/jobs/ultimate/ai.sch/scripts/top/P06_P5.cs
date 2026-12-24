using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Scholar;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5", "p5_33196_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 太阳射线 #1（开场死刑交深谋远虑之策）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Excogitation (single-target heal) [opener, tank swap]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_31489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 太阳射线 #1（双T死刑交生命回生法）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 德尔塔（运动会起手致命AOE交野战治疗阵）", "P5 Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [opener]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_31587_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 德尔塔补丁（连续魔法伤害交异想的幻光）", "P5 Patch (Magical Multi-Hit / Medium) - Fey Illumination (party magic mitigation & heal boost) [4 hits]")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_31597_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 德尔塔探测式波动炮（高伤连击交野战治疗阵）", "P5 Oversampled Wave Cannon (Magical Multi-Hit / High) - Sacred Soil (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_31529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 德尔塔能量投射（跑位+AOE开疾风怒涛之计）", "P5 Pile Pitch (Magical Raidwide / High) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_33196_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 太阳射线 #2（双T死刑交深谋远虑之策）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Excogitation (single-target heal) [tank swap]")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_31489_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 太阳射线 #2（双T死刑交生命回生法）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
    }
}
