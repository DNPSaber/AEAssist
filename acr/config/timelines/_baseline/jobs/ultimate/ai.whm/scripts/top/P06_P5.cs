using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.WhiteMage;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 德尔塔太阳射线1（致命死刑交水流幕）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 德尔塔太阳射线2（致命死刑交神祝祷）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 代码＊能＊德尔塔（致命AOE交全大赦）", "P5 Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 德尔塔盾连击S（运动会坦克保护交神祝祷）", "P5 Beyond Defense (Physical Tankbuster / Medium) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 德尔塔后太阳射线1（致命死刑交水流幕）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 德尔塔后太阳射线2（致命死刑交神祝祷）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
    }
}
