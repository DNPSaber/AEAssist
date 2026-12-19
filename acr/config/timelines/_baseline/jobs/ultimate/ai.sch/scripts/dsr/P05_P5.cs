using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Scholar;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82362, 92170);

        plan.OnMechanic("p5", "p5_27530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 风枪螺旋枪（分摊死刑交深谋远虑之策）", "P5 Spiral Pierce (Magical Tankbuster / Lethal) - Excogitation (single-target heal) [2 hits]")
            .UseCommand("mit.ally.excogitation");
        plan.OnMechanic("p5", "p5_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 古代爆震 #1（落地致命AOE交野战治疗阵）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [post-retarget]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p5", "p5_25542_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 古代爆震 #1（召唤炽天铺慰藉盾）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p5", "p5_25542_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("P5 古代爆震 #1（叠加异想的幻光减魔伤+增疗）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p5", "p5_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 天踵 #1（换T致命死刑交生命回生法）", "P5 Heavenly Heel (Physical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p5", "p5_25542_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 古代爆震 #2（死刻落地致命AOE交野战治疗阵）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [post-retarget]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p5", "p5_25542_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 古代爆震 #2（叠加疾风怒涛之计）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient");
        plan.OnMechanic("p5", "p5_25531_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 尾段平A（死刑交深谋远虑之策）", "P5 attack (Physical Tankbuster / High) - Excogitation (single-target heal) [finale, tank swap]")
            .UseCommand("mit.ally.excogitation");
        plan.OnMechanic("p5", "p5_25543_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 天踵 #2（死刑交生命回生法）", "P5 Heavenly Heel (Physical Tankbuster / High) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction");
    }
}
