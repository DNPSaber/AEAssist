using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Gunbreaker;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 49_682, 57_682);
        plan.HoldBurstWindow("p3", 64_618, 84_311);

        plan.OnMechanic("p3", "p3_26811_1", TimelineAnchor.Impact, leadMs: 1114, windowMs: 2000)
            .Note("P3 攻击 #1（开场平A死刑交石之心）", "P3 attack (Physical Tankbuster / High) - Heart of Corundum (personal mitigation) [opener, tank swap, 4 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 苦闷怒嚎（开场全屏AOE交雪仇）", "P3 Resentment (Magical Raidwide / High) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_26817_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆灾祸（双塔魔法连击交光之心）", "P3 Flare Nova (Magical Multi-Hit / High) - Heart of Light (party magic mitigation) [3 hits]")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_26811_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击 #3（平A高压交星云）", "P3 attack (Physical Tankbuster / Low) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_26820_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 幻象冲 #1（换位死刑交石之心）", "P3 Mirage Dive (Physical Tankbuster / High) - Heart of Corundum (personal mitigation) [3 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_26820_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 幻象冲 #2（物理死刑交伪装）", "P3 Mirage Dive (Physical Tankbuster / High) - Camouflage (personal mitigation & parry) [2 hits]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_26811_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 攻击 #4（平A补极光抬血）", "P3 attack (Physical Tankbuster / Low) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_26820_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 幻象冲 #3（尾段死刑交铁壁）", "P3 Mirage Dive (Physical Tankbuster / High) - Rampart (20% personal mitigation) [finale, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
    }
}
