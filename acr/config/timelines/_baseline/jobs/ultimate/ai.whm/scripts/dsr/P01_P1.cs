using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.HoldBurstWindow("p1", 101891, 152528);
        plan.AllowBurstWindow("p1", 152528, 167528);

        plan.OnMechanic("p1_25531_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 骑神开场平砍（死刑保护交水流幕）", "P1 attack (Physical Tankbuster / High) - Aquaveil (single-target mitigation) [opener, tank swap, 2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p1_25541_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 阿斯卡隆之威（顺劈死刑交神祝祷）", "P1 Ascalon's Might (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p1_25565_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 雷枪穿天（致命多段AOE交节制覆盖魔炎）", "P1 Skyward Leap (Magical Multi-Hit / Lethal) - Temperance (party mitigation & healing boost) [3 hits]")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p1_25299_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 雷枪圣光剑舞（高伤死刑交神祝祷）", "P1 Holy Bladedance (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap, 5 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p1_25542_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 古代爆震（全屏致命AOE交全大赦）", "P1 Ancient Quaga (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 天踵（致命换T死刑交水流幕）", "P1 Heavenly Heel (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p1_25553_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 圣杖龙眼之邪（运动会死刑保护交神祝祷）", "P1 the Dragon's Gaze (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p1_25308_1", TimelineAnchor.Start, leadMs: 0, windowMs: 6500)
            .Note("P1 圣杖·坚定信仰（远离骑士时防击退）", "P1 Faith Unmoving (prevent knockback away from the knight)")
            .Poll(TryPreventFaithUnmovingKnockback);
        plan.OnMechanic("p1_25534_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 万物终结（致命转场AOE交全大赦）", "P1 Ultimate End (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost) [intermission]")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 灭绝之诗（转P2致命AOE交节制）", "P1 Final Chorus (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p1_26416_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 尾声平砍（死刑保护交水流幕）", "P1 attack (Magical Tankbuster / High) - Aquaveil (single-target mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.aquaveil");
    }

    private static bool TryPreventFaithUnmovingKnockback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.GetDistantCastRemainingMs(12602, 25308, 4f) is not (> 650 and <= 2500))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
    }
}
