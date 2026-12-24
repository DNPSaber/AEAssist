using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-door", "p1");

        plan.AllowBurstWindow("p1-door", 5000, 20000);
        plan.AllowBurstWindow("p1-door", 65000, 73000);
        plan.AllowBurstWindow("p1-door", 125000, 140000);

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.HoldBurstWindow("p1", 101_891, 152_528);
        plan.AllowBurstWindow("p1", 152_528, 167_528);
        plan.AllowBurstWindow("p1", 185_000, 193_000);

        plan.OnMechanic("p1_25542_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("P1 古代爆震（雷枪后致命全团AOE交天眼通）", "P1 Ancient Quaga (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 天踵（物理致命死刑交牵制）", "P1 Heavenly Heel (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25571_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 神圣裂斩（圣杖上天多段物理分摊开天眼通自保）", "P1 Sacred Sever (Physical Multi-Hit / High) - Tengentsu (personal mitigation) [4 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_25308_1", TimelineAnchor.Start, leadMs: 0, windowMs: 6500)
            .Note("P1 圣杖·坚定信仰（远离骑士时防击退）", "P1 Faith Unmoving (prevent knockback away from the knight)")
            .Poll(TryPreventFaithUnmovingKnockback);

        plan.OnMechanic("p1_25534_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 万物终结（致命全团AOE交天眼通）", "P1 Ultimate End (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 灭绝之诗（转P2致命全团AOE交天眼通）", "P1 Final Chorus (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryPreventFaithUnmovingKnockback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.GetDistantCastRemainingMs(12602, 25308, 4f) is not (> 650 and <= 2500))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
    }
}
