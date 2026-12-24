using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Gunbreaker;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.HoldBurstWindow("p1", 125_000, 132_344);
        plan.HoldBurstWindow("wind-end", 0, 6_331);

        plan.OnMechanic("p1", "p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之歌（起手AOE交雪仇）", "P1 Mistral Song (Magical Raidwide / Lethal) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_11088_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 下行突风 #1（顺劈死刑交铁壁）", "P1 Downburst (Physical Tankbuster / Medium) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_11077_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 气旋 #1（小怪死刑交石之心）", "P1 Cyclone (Magical Tankbuster / High) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_11077_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 气旋 #2（上天前魔法死刑交极光自保）", "P1 Cyclone (Magical Tankbuster / High) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_11092_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 寒风之啸（落地魔法AOE交光之心）", "P1 Mistral Shriek (Magical Raidwide / High) - Heart of Light (party magic mitigation) [post-retarget]")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_11093_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 大气爆发（觉醒大AOE交雪仇）", "P1 Aerial Blast (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_11081_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 中高压（尾段高压交铁壁）", "P1 Mesohigh (Magical Tankbuster / Low) - Rampart (20% personal mitigation) [finale]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_11088_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 下行突风 #2（尾段死刑交石之心）", "P1 Downburst (Physical Tankbuster / High) - Heart of Corundum (personal mitigation) [finale]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
