using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 罪雷（多段分摊AOE交全大赦）", "P1 Sinsmite (Magical Multi-Hit / High) - Plenary Indulgence (party AoE heal boost) [8 hits]")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 连锁爆印铭刻1（死刑交水流幕）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p1_40116_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 连击死刑平砍（坦克保护交神祝祷）", "P1 Attack (Physical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.benison")
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 光焰圆光1（致命AOE交节制）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40142_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 雾龙罪雷（高伤死刑交神祝祷）", "P1 Sinsmite (Magical Tankbuster / High) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison")
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 光焰圆光2（致命AOE交全大赦）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 连锁爆印铭刻2（死刑交水流幕）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil");
    }
}
