using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Sage;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 太阳射线（德尔塔前双坦死刑交白牛清汁）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 太阳射线（德尔塔前双坦死刑交输血）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [tank swap]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd()
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 代码：＊能＊（德尔塔）（一运致命AOE交坚角清汁）", "P5 Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_31587_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 补丁（德尔塔连线拉断交整体论）", "P5 Patch (Magical Multi-Hit / Medium) - Holos (party heal, shield & 10% mitigation) [4 hits]")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_31597_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 探测式波动炮（小电视连击交坚角清汁）", "P5 Oversampled Wave Cannon (Magical Multi-Hit / High) - Kerachole (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_31529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 能量投射（德尔塔大圈高伤AOE交智慧之爱）", "P5 Pile Pitch (Magical Raidwide / High) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 太阳射线（德尔塔后双坦死刑交白牛清汁）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
    }
}
