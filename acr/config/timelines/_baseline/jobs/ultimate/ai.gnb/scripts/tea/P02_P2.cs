using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Gunbreaker;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 32_805, 40_805);
        plan.AllowBurstWindow("p2", 92_805, 107_805);

        plan.OnMechanic("p2", "p2_18810_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 攻击 #1（双BOSS起手平A交极光）", "P2 Attack (Physical Tankbuster / Low) - Aurora (regen) [opener, 4 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光子炮（致命分摊连击交雪仇）", "P2 Photon (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [8 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18496_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 冲击波 #1（雷水爆破魔法AOE交光之心）", "P2 Crashing Wave (Magical Raidwide / High) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18497_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 冲击雷 #1（水雷点名交石之心）", "P2 Crashing Thunder (Magical Tankbuster / High) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18810_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击 #5（双BOSS平A高压交星云）", "P2 Attack (Physical Tankbuster / Medium) - Great Nebula (major personal mitigation) [4 hits]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18514_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 地雷爆炸（踩雷死刑交铁壁）", "P2 Hidden Mine (Magical Tankbuster / High) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18497_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 冲击雷 #2（水雷点名交石之心）", "P2 Crashing Thunder (Magical Tankbuster / High) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18502_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 大火炎放射（引导喷火交极光抬血）", "P2 Flarethrower (Magical Tankbuster / Medium) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 龙卷风 #2（全屏AOE交雪仇）", "P2 Whirlwind (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18497_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 冲击雷 #3（水雷点名交石之心）", "P2 Crashing Thunder (Magical Tankbuster / High) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 双重火箭飞拳（致命物理死刑交伪装）", "P2 Double Rocket Punch (Physical Tankbuster / Lethal) - Camouflage (personal mitigation & parry)")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_18503_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 双重火箭飞拳（致命物理死刑叠石之心）", "P2 Double Rocket Punch (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
