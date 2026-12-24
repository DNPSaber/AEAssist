using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Paladin;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 10606, 18606);
        plan.AllowBurstWindow("p5", 70606, 85606);
        plan.AllowBurstWindow("p5", 130606, 138606);
        plan.AllowBurstWindow("p5", 190606, 205606);
        plan.AllowBurstWindow("p5", 250606, 258606);

        plan.OnMechanic("p5_9964_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 无尽顿悟（开场致命全屏AOE开神圣幕帘）", "P5 Morn Afah (Magical Raidwide / Lethal) - Divine Veil (party shield) [opener]")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（第一轮死刑开警戒）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（第一轮死刑叠圣盾阵）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd()
            .Confirm("sheltron", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（第二轮死刑开铁壁）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（第二轮死刑叠圣盾阵）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd()
            .Confirm("sheltron", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 无尽顿悟（全屏致命AOE交雪仇）", "P5 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（第三轮死刑交圣盾阵）", "P5 Akh Morn (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd()
            .Confirm("sheltron", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 无尽顿悟（全屏致命AOE交雪仇）", "P5 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（第四轮死刑开警戒）", "P5 Akh Morn (Magical Tankbuster / Low) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9963_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（第四轮死刑交圣盾阵）", "P5 Akh Morn (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd()
            .Confirm("sheltron", timeoutMs: 4000, phaseBound: true);
    }
}
