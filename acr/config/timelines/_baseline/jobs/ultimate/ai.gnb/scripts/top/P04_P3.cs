using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Gunbreaker;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 41_977, 49_977);
        plan.AllowBurstWindow("p3", 104_071, 119_071);

        plan.OnMechanic("p3", "p3_31744_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击 #1（开场物理平A死刑交石之心）", "P3 Attack (Physical Tankbuster / High) - Heart of Corundum (personal mitigation) [opener, tank swap, 4 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31574_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误：同步 #1（一塔AOE交雪仇）", "P3 Critical Synchronization Bug (Magical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31583_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 潜在错误：下溢 #1（小AoE点名补极光）", "P3 Cascading Latent Defect (Magical Tankbuster / Low) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31744_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击 #2（物理平A死刑交伪装）", "P3 Attack (Physical Tankbuster / High) - Camouflage (personal mitigation & parry) [tank swap, 3 hits]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31583_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 潜在错误：下溢 #2（二运接毒期间开星云）", "P3 Cascading Latent Defect (Magical Tankbuster / Low) - Great Nebula (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31744_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击 #3（平A死刑交石之心）", "P3 Attack (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [3 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31574_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误：同步 #3（三塔魔法AOE交光之心）", "P3 Critical Synchronization Bug (Magical Raidwide / Medium) - Heart of Light (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31744_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击 #4（平A死刑交铁壁）", "P3 Attack (Physical Tankbuster / Medium) - Rampart (20% personal mitigation) [3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31744_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击 #5（四塔后平A死刑交石之心）", "P3 Attack (Physical Tankbuster / High) - Heart of Corundum (personal mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误（狂暴前致命AOE交雪仇）", "P3 Critical Error (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31744_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 攻击 #6（尾段平A交极光）", "P3 Attack (Physical Tankbuster / Medium) - Aurora (regen) [finale, 3 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31744_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击 #7（尾段平A交石之心）", "P3 Attack (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [finale]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
