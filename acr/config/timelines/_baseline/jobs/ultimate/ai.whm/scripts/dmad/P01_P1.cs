using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 恶狠狠毁荡1（致命死刑交水流幕）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_50401_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 恶狠狠毁荡1（致命死刑交神祝祷）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 爆炸（致命多段AOE交节制）", "P1 Explosion (Magical Multi-Hit / Lethal) - Temperance (party mitigation & healing boost) [4 hits]")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 制裁之光1（致命全屏AOE交全大赦）", "P1 Light of Judgment (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 超驱动1（致命死刑交神祝祷）", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 恶狠狠毁荡2（致命死刑交水流幕）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_50401_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 恶狠狠毁荡2（致命死刑交神祝祷）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 制裁之光2（致命全屏AOE交全大赦）", "P1 Light of Judgment (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 超驱动2（致命死刑交神祝祷）", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
    }
}
