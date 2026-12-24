using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Gunbreaker;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 罪雷多段AOE（雪仇覆盖群体魔法伤害）", "P1 Sinsmite (Magical Multi-Hit / High) - Reprisal (party mitigation) [8 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 连锁爆印铭刻魔法死刑（铁壁延展覆盖后续物理死刑）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 连锁爆印铭刻魔法死刑（刚玉之心减伤与回血）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40169_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 爆印死刑（上天前极光自回）", "P1 Burn Mark (Magical Tankbuster / Lethal) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 1000)
            .Note("P1 第一次光焰圆光AOE（落地可选目标后雪仇）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Reprisal (party mitigation) [post-retarget]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40142_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 罪雷魔法死刑（极光持续恢复）", "P1 Sinsmite (Magical Tankbuster / High) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 第二次光焰圆光AOE（光之心全队魔法减伤）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 二次连锁爆印铭刻死刑（刚玉之心减伤）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
