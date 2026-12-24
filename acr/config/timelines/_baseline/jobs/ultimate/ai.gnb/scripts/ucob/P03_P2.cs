using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Gunbreaker;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 0, 4_355);
        plan.AllowBurstWindow("p2", 49_355, 57_355);
        plan.AllowBurstWindow("p2", 109_355, 124_355);

        plan.OnMechanic("p2", "p2_9909_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 巴哈姆特之爪 #1（死刑交石之心）", "P2 Bahamut's Claw (Physical Tankbuster / High) - Heart of Corundum (personal mitigation) [tank swap, 5 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 热离子光束 #1（全屏AOE交雪仇）", "P2 Thermionic Beam (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9927_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 雷光链 #3（高压期间补极光自保）", "P2 Chain Lightning (Magical Tankbuster / Low) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9909_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 巴哈姆特之爪 #2（死刑交石之心）", "P2 Bahamut's Claw (Physical Tankbuster / Low) - Heart of Corundum (personal mitigation) [5 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9910_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 凶鸟尖喙（死刑交石之心）", "P2 Ravensbeak (Physical Tankbuster / High) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9919_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 超新星（点名期间补极光自保）", "P2 Hypernova (Magical Tankbuster / Low) - Aurora (regen) [4 hits]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_9920_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 陨石流（高伤连击交雪仇）", "P2 Meteor Stream (Physical Multi-Hit / High) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);


        plan.OnMechanic("p2", "p2_9909_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 巴哈姆特之爪 #3（死刑交石之心）", "P2 Bahamut's Claw (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [5 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
