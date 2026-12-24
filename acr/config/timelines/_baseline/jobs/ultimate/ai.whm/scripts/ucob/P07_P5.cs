using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.WhiteMage;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 70606, 85606);
        plan.AllowBurstWindow("p5", 190606, 205606);

        plan.OnMechanic("p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 黄金巴哈无尽顿悟1（致命分摊AOE交节制）", "P5 Morn Afah (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_9962_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 死亡轮回1（致命死刑交水流幕）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_9962_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 死亡轮回2（致命死刑交神祝祷）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_9964_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 黄金巴哈无尽顿悟2（致命分摊AOE交全大赦）", "P5 Morn Afah (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_9962_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 死亡轮回3（高伤死刑交水流幕）", "P5 Akh Morn (Magical Tankbuster / High) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_9963_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 死亡轮回3（副段死刑交神祝祷）", "P5 Akh Morn (Magical Tankbuster / High) - Divine Benison (single-target shield) [tank swap, 4 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 黄金巴哈无尽顿悟4（致命分摊AOE交节制）", "P5 Morn Afah (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9963_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 慢击杀死亡轮回4（死刑交神祝祷）", "P5 Akh Morn (Magical Tankbuster / Medium) - Divine Benison (single-target shield) [3 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
    }
}
