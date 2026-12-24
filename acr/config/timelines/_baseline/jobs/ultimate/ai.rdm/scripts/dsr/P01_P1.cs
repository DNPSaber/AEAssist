using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.RedMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-door", "p1");

        plan.AllowBurstWindow("p1-door", 5000, 25000);
        plan.AllowBurstWindow("p1-door", 65000, 73000);
        plan.AllowBurstWindow("p1-door", 125000, 145000);

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.HoldBurstWindow("p1", 101891, 152528);
        plan.AllowBurstWindow("p1", 152528, 172528);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_25565_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 雷枪·穿天（不可选中上天连击AOE交抗魔振奋）", "P1 Skyward Leap (Magical Multi-Hit / Lethal) - Magick Barrier (party magic mitigation & heal boost) [3 hits]")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 古代爆震（落地致命AOE交昏乱）", "P1 Ancient Quaga (Magical Raidwide / Lethal) - Addle (party magic mitigation) [post-retarget]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25308_1", TimelineAnchor.Start, leadMs: 0, windowMs: 6500)
            .Note("P1 圣杖·坚定信仰（远离骑士时防击退）", "P1 Faith Unmoving (prevent knockback away from the knight)")
            .Poll(TryPreventFaithUnmovingKnockback);

        plan.OnMechanic("p1_25534_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万物终结（狂暴前致命AOE交昏乱）", "P1 Ultimate End (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 灭绝之诗（入P2转场致命AOE交抗魔振奋）", "P1 Final Chorus (Magical Raidwide / Lethal) - Magick Barrier (party magic mitigation & heal boost) [intermission]")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();
    }

    private static bool TryPreventFaithUnmovingKnockback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.GetDistantCastRemainingMs(12602, 25308, 4f) is not (> 650 and <= 2500))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
    }
}
