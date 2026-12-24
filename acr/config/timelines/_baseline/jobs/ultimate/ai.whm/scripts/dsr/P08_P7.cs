using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.WhiteMage;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 99086);
        plan.AllowBurstWindow("p7", 204086, 219086);

        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体1（双T高伤死刑交水流幕）", "P7 Trinity (Magical Tankbuster / High) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28064_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体1（双T高伤死刑交神祝祷）", "P7 Trinity (Magical Tankbuster / High) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28058_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑1（致命多段AOE交节制）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28114_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 十亿核爆剑1（致命多段AOE交全大赦）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体2（高伤死刑交神祝祷）", "P7 Trinity (Magical Tankbuster / High) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28063_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体2（高伤死刑交水流幕）", "P7 Trinity (Magical Tankbuster / High) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_29454_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 死亡轮回剑2（高伤死刑交神祝祷）", "P7 Akh Morn's Edge (Magical Tankbuster / High) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 十亿核爆剑2（致命多段AOE交全大赦）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28065_11", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体4（高伤死刑交神祝祷）", "P7 Trinity (Physical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_29453_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑3（连续分摊AOE交节制）", "P7 Akh Morn's Edge (Magical Raidwide / Medium) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 死亡轮回剑3（致命死刑交水流幕）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap, 6 hits]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28064_15", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 狂暴前三剑一体（致命死刑交神祝祷）", "P7 Trinity (Magical Tankbuster / Lethal) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
    }
}
