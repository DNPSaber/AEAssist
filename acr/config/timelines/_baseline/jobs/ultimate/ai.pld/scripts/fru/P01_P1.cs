using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Paladin;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 罪雷（第一轮雷电全团分摊交雪仇）", "P1 Sinsmite (Magical Multi-Hit / High) - Reprisal (party mitigation) [8 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 连锁爆印铭刻（第一轮致命死刑开警戒）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 连锁爆印铭刻（第一轮致命死刑叠圣盾阵）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 光焰圆光（第一轮全屏致命AOE开神圣幕帘）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40142_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 罪雷（点名高压死刑交圣盾阵）", "P1 Sinsmite (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 光焰圆光（第二轮全屏致命AOE交雪仇）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 连锁爆印铭刻（第二轮致命死刑开铁壁）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 连锁爆印铭刻（第二轮致命死刑叠圣盾阵）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
    }
}
