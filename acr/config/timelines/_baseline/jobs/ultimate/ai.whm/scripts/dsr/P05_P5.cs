using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.WhiteMage;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82362, 92170);

        plan.OnMechanic("p5_29346_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 至天风枪穿天（运动会坦克保护交神祝祷）", "P5 Skyward Leap (Magical Tankbuster / Medium) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p5_27530_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 至天风枪螺旋枪（致命死刑交水流幕）", "P5 Spiral Pierce (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p5_25542_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 至天风枪古代爆震（致命AOE交全大赦）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p5_25543_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 天踵1（致命死刑交神祝祷）", "P5 Heavenly Heel (Physical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p5_25553_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 死刻龙眼之邪（运动会坦克保护交神祝祷）", "P5 the Dragon's Gaze (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p5_25542_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死刻后古代爆震（致命AOE交节制）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p5_25531_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 天踵前平砍（死刑保护交水流幕）", "P5 attack (Physical Tankbuster / High) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p5_25543_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 天踵2（高伤死刑交神祝祷）", "P5 Heavenly Heel (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison");
    }
}
