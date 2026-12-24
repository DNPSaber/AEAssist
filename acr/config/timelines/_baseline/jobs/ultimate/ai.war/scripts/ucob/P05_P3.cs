using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Warrior;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32347, 40347);
        plan.AllowBurstWindow("p3", 92347, 100976);
        plan.AllowBurstWindow("p3", 212347, 218923);

        plan.OnMechanic("p3_9943_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 风暴之翼（高伤死刑开战栗抬血线）", "P3 Tempest Wing (Magical Tankbuster / High) - Thrill of Battle (max HP & healing boost)")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9941_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 夷为平地（二轮致命死刑开原初的直觉）", "P3 Flatten (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（天地转场致命AOE交雪仇）", "P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation) [intermission]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9940_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 核爆吐息（高伤死刑开原初的直觉）", "P3 Flare Breath (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap, 3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9943_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 风暴之翼（黑炎后高伤死刑开复仇）", "P3 Tempest Wing (Magical Tankbuster / High) - Damnation (major personal mitigation)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9941_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（三轮致命死刑开铁壁）", "P3 Flatten (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 夷为平地（三轮致命死刑补原初的直觉）", "P3 Flatten (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9942_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（天崩后致命AOE交雪仇）", "P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9940_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 核爆吐息（群龙前高伤死刑开原初的直觉）", "P3 Flare Breath (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap, 3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9920_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 陨石流（连击点名多段AOE交摆脱护盾）", "P3 Meteor Stream (Physical Multi-Hit / High) - Shake It Off (party shield) [8 hits]")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9942_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 十亿核爆（尾声致命AOE交雪仇）", "P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（四轮致命死刑开铁壁）", "P3 Flatten (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 夷为平地（四轮致命死刑补原初的直觉）", "P3 Flatten (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
