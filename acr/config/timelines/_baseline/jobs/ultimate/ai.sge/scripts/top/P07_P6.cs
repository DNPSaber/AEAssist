using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Sage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 160381, 178147);
        plan.HoldBurstWindow("p6", 241126, 245884);

        plan.OnMechanic("p6_32788_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5西格玛 代码：＊能＊（西格玛）（二运致命AOE交坚角清汁）", "P5 Run: ****mi* (Sigma Version) (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_31493_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5西格玛 清除记忆污染S（激光连击交坚角清汁）", "P5 Storage Violation (Magical Raidwide / Medium) - Kerachole (party 10% mitigation & regen) [2 hits]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_33197_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5西格玛 太阳射线（西格玛后双坦死刑交白牛清汁）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_31490_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5西格玛 太阳射线（西格玛后双坦死刑交输血）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [tank swap]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd()
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_32789_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5欧米茄 代码：＊能＊（欧米茄）（三运致命AOE交坚角清汁）", "P5 Run: ****mi* (Omega Version) (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_33197_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5欧米茄 太阳射线（欧米茄后双坦死刑交白牛清汁）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_32626_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5欧米茄 盲信（进P6转场高伤AOE交坚角清汁）", "P5 Blind Faith (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen) [intermission]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
    }
}
