using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Gunbreaker;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 14607, 22607);
        plan.AllowBurstWindow("p4", 74607, 89607);
        plan.AllowBurstWindow("p4", 134607, 142607);
        plan.AllowBurstWindow("p4", 194607, 209607);

        plan.OnMechanic("p4_45963_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("掉落 (死刑物理/中伤) · 刚玉之心", "P4 Plummet (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47048_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (死刑魔法/低伤) · 铁壁减伤", "P4 Attack (Magical Tankbuster / Low) - Rampart (20% personal mitigation) [4 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45963_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("掉落 (死刑物理/中伤) · 刚玉之心", "P4 Plummet (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45963_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 (死刑物理/中伤) · 伪装减伤", "P4 Plummet (Physical Tankbuster / Medium) - Camouflage (personal mitigation & parry) [2 hits]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47048_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑魔法/低伤) · 极光续命", "P4 Attack (Magical Tankbuster / Low) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45936_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("致命的闭幕曲 (全屏魔法/致死) · 雪仇团减", "P4 Finale Fatale (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45979_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("血棘鞭打 (死刑魔法/低伤) · 超火流星", "P4 Blood Lash (Magical Tankbuster / Low) - Superbolide (invuln)")
            .UseCommand("mit.self.superbolide");
        plan.OnMechanic("p4_45982_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("音速流散 (全屏魔法/高伤) · 光之心魔法团减", "P4 Ultrasonic Spread (Magical Raidwide / High) - Heart of Light (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47235_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("音速流散 (死刑魔法/致死) · 大星云减伤", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47235_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("音速流散 (死刑魔法/致死) · 刚玉之心", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47235_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("音速流散 (死刑魔法/致死) · 铁壁减伤", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47235_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("音速流散 (死刑魔法/致死) · 刚玉之心", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("血锁牢狱 (全屏魔法/高伤) · 雪仇团减", "P4 Bloody Bondage (Magical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45987_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("爆炸 (死刑魔法/高伤) · 刚玉之心", "P4 Explosion (Magical Tankbuster / High) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47048_10", TimelineAnchor.Impact, leadMs: 1200, windowMs: 2000)
            .Note("攻击 (死刑魔法/低伤) · 极光续命", "P4 Attack (Magical Tankbuster / Low) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48039_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (死刑物理/低伤) · 伪装减伤", "P4 Attack (Physical Tankbuster / Low) - Camouflage (personal mitigation & parry)")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
    }
}
