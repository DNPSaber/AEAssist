using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Warrior;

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

        plan.OnMechanic("p5_9962_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（首轮致命死刑开铁壁）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 死亡轮回（首轮致命死刑补原初的直觉）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（二轮致命死刑开复仇覆盖连段）", "P5 Akh Morn (Magical Tankbuster / Lethal) - Damnation (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9964_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 无尽顿悟（二轮致命AOE交雪仇）", "P5 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9962_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 死亡轮回（三轮高伤死刑开原初的直觉）", "P5 Akh Morn (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9963_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（三轮二段高伤死刑开铁壁）", "P5 Akh Morn (Magical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9964_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 无尽顿悟（四轮致命AOE交雪仇）", "P5 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_9963_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 死亡轮回（四轮二段补原初的直觉）", "P5 Akh Morn (Magical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
