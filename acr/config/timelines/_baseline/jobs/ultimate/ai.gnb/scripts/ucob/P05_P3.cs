using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Gunbreaker;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32_347, 40_347);
        plan.AllowBurstWindow("p3", 92_347, 100_976);
        plan.AllowBurstWindow("p3", 212347, 218923);

        plan.OnMechanic("p3", "p3_9941_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P3 夷为平地 #1（致命死刑交星云）", "P3 Flatten (Physical Tankbuster / Lethal) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 夷为平地 #1（致命死刑叠铁壁）", "P3 Flatten (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 夷为平地 #2（致命死刑交极光）", "P3 Flatten (Physical Tankbuster / Lethal) - Aurora (regen) [tank swap]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 夷为平地 #2（致命死刑叠石之心）", "P3 Flatten (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆 #1（进军后致命AOE交雪仇）", "P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9940_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 核爆吐息 #2（魔法死刑交石之心）", "P3 Flare Breath (Magical Tankbuster / High) - Heart of Corundum (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9918_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 凶鸟冲（落地后死刑交石之心）", "P3 Raven Dive (Physical Tankbuster / Low) - Heart of Corundum (personal mitigation) [post-retarget]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9943_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 风暴之翼 #2（死刑交铁壁）", "P3 Tempest Wing (Magical Tankbuster / High) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆 #2（黑炎后致命魔法AOE交光之心）", "P3 Gigaflare (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9940_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆吐息 #3（魔法死刑交星云）", "P3 Flare Breath (Magical Tankbuster / High) - Great Nebula (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地 #3（致命物理死刑交伪装）", "P3 Flatten (Physical Tankbuster / Lethal) - Camouflage (personal mitigation & parry) [tank swap]")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 夷为平地 #3（致命物理死刑叠石之心）", "P3 Flatten (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9940_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 核爆吐息 #4（魔法死刑交极光）", "P3 Flare Breath (Magical Tankbuster / High) - Aurora (regen) [tank swap]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_3", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P3 十亿核爆 #3（天地后火球接十亿核爆，提前交雪仇双覆盖）", "P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9940_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 核爆吐息 #5（魔法死刑交石之心）", "P3 Flare Breath (Magical Tankbuster / High) - Heart of Corundum (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆 #4（连击后致命AOE交雪仇）", "P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地 #4（致命物理死刑交伪装）", "P3 Flatten (Physical Tankbuster / Lethal) - Camouflage (personal mitigation & parry)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 夷为平地 #4（致命物理死刑叠石之心）", "P3 Flatten (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9940_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆吐息 #6（魔法死刑交铁壁）", "P3 Flare Breath (Magical Tankbuster / Medium) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
    }
}
