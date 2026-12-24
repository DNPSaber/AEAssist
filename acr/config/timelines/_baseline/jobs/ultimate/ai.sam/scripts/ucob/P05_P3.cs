using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Samurai;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32_347, 40_347);
        plan.AllowBurstWindow("p3", 92_347, 100_976);
        plan.AllowBurstWindow("p3", 212347, 218923);

        plan.OnMechanic("p3_9950_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 百万核爆1（高伤全团AOE交天眼通）", "P3 Megaflare (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_9942_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("P3 十亿核爆1（天地/黑炎前落地致命AOE交天眼通）", "P3 Gigaflare (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [post-retarget]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_9942_2", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("P3 十亿核爆2（黑炎落地致命AOE交天眼通）", "P3 Gigaflare (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [post-retarget]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_9941_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地3（物理死刑交牵制）", "P3 Flatten (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_9940_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 核爆吐息4（高伤死刑交天眼通）", "P3 Flare Breath (Magical Tankbuster / High) - Tengentsu (personal mitigation) [tank swap]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_9942_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆3（天地后致命AOE交天眼通）", "P3 Gigaflare (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_9920_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 陨石流2（连击高伤点名交天眼通）", "P3 Meteor Stream (Physical Multi-Hit / High) - Tengentsu (personal mitigation) [8 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_9942_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 十亿核爆4（群龙前致命AOE交天眼通）", "P3 Gigaflare (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_9941_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地4（物理死刑交牵制）", "P3 Flatten (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
