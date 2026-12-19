using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 64618, 84311);

        plan.OnMechanic("p3", "p3_26811_1", TimelineAnchor.Impact, leadMs: 1114, windowMs: 2000)
            .Note("P3 龙眼开场平A（高伤死刑交深谋远虑之策）", "P3 attack (Physical Tankbuster / High) - Excogitation (single-target heal) [opener, tank swap, 4 hits]")
            .UseCommand("mit.ally.excogitation");
        plan.OnMechanic("p3", "p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 苦闷怒嚎（开场全屏魔法AOE交异想的幻光）", "P3 Resentment (Magical Raidwide / High) - Fey Illumination (party magic mitigation & heal boost) [opener]")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p3", "p3_26817_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆灾祸（连线分摊跑位开疾风怒涛之计）", "P3 Flare Nova (Magical Multi-Hit / High) - Expedient (party mitigation & sprint) [3 hits]")
            .UseCommand("mit.party.expedient");
        plan.OnMechanic("p3", "p3_26815_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 耀星（撞球多段伤害交野战治疗阵）", "P3 Flare Star (Magical Multi-Hit / High) - Sacred Soil (party 10% mitigation & regen) [2 hits]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3", "p3_26820_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 幻象冲 #1（死刑交生命回生法）", "P3 Mirage Dive (Physical Tankbuster / High) - Protraction (max HP & healing boost) [3 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3", "p3_26820_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 幻象冲 #3（死刑交深谋远虑之策）", "P3 Mirage Dive (Physical Tankbuster / High) - Excogitation (single-target heal) [3 hits]")
            .UseCommand("mit.ally.excogitation");
    }
}
