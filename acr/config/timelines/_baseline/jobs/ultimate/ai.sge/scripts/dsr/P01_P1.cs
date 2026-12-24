using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-door", "p1");

        plan.AllowBurstWindow("p1-door", 5000, 25000);
        plan.AllowBurstWindow("p1-door", 125000, 145000);

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.HoldBurstWindow("p1", 101891, 152528);
        plan.AllowBurstWindow("p1", 152528, 172528);

        plan.OnMechanic("p1_25541_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 阿斯卡隆之威（高伤死刑交输血）", "P1 Ascalon's Might (Physical Tankbuster / High) - Haima (multi-stack single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd()
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_25565_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 穿天（雷枪阶段多段AOE交坚角清汁）", "P1 Skyward Leap (Magical Multi-Hit / Lethal) - Kerachole (party 10% mitigation & regen) [3 hits]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_25551_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 邪龙魔炎（雷枪分摊致命AOE交泛输血）", "P1 the Dragon's Rage (Magical Raidwide / Lethal) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 古代爆震（全屏致命AOE交整体论）", "P1 Ancient Quaga (Magical Raidwide / Lethal) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 天踵（换坦致命死刑交白牛清汁）", "P1 Heavenly Heel (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_25571_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 神圣裂斩（圣杖分摊连击交坚角清汁）", "P1 Sacred Sever (Physical Multi-Hit / High) - Kerachole (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_25308_1", TimelineAnchor.Start, leadMs: 0, windowMs: 6500)
            .Note("P1 圣杖·坚定信仰（远离骑士时防击退）", "P1 Faith Unmoving (prevent knockback away from the knight)")
            .Poll(TryPreventFaithUnmovingKnockback);
        plan.OnMechanic("p1_25534_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万物终结（托尔丹大招致命AOE交坚角清汁）", "P1 Ultimate End (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 灭绝之诗（P2转场落地致命AOE交泛输血）", "P1 Final Chorus (Magical Raidwide / Lethal) - Panhaima (party multi-stack shield) [post-retarget]")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryPreventFaithUnmovingKnockback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.GetDistantCastRemainingMs(12602, 25308, 4f) is not (> 650 and <= 2500))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
    }
}
