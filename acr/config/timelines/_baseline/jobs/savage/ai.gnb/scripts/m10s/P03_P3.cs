using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Gunbreaker;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 3497);
        plan.AllowBurstWindow("p3", 55497, 70497);
        plan.AllowBurstWindow("p3", 115497, 123497);

        plan.OnMechanic("p3_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("立式火浪 (死刑魔法/高伤) · 极光续命", "P3 Vertical Blast (Magical Tankbuster / High) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46586_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("立式水浪 (死刑魔法/致死) · 铁壁减伤", "P3 Vertical Plunge (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46586_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("立式水浪 (死刑魔法/致死) · 刚玉之心", "P3 Vertical Plunge (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (全屏魔法/高伤) · 雪仇团减", "P3 Divers' Dare (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48640_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (死刑物理/低伤) · 刚玉之心", "P3 Attack (Physical Tankbuster / Low) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48639_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (死刑物理/低伤) · 刚玉之心", "P3 Attack (Physical Tankbuster / Low) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46529_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("空中旋火 (连击魔法/中伤) · 光之心魔法团减", "P3 Alley-oop Inferno (Magical Multi-Hit / Medium) - Heart of Light (party magic mitigation) [4 hits]")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47390_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("腾火踏浪 (死刑魔法/高伤) · 大星云减伤", "P3 Hot Aerial (Magical Tankbuster / High) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47391_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("腾火踏浪 (死刑魔法/高伤) · 极光续命", "P3 Hot Aerial (Magical Tankbuster / High) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48639_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (击退物理/中伤) · 亲疏自行防击退", "P3 Attack (Physical Knockback / Medium) - Arm's Length (knockback immunity) [2 hits]")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (全屏魔法/高伤) · 雪仇团减", "P3 Cutback Blaze (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_44486_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("深海冲击 (死刑物理/致死) · 伪装减伤", "P3 Deep Impact (Physical Tankbuster / Lethal) - Camouflage (personal mitigation & parry)")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48640_8", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("攻击 (死刑物理/高伤) · 铁壁减伤", "P3 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_44486_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("深海冲击 (死刑物理/致死) · 刚玉之心", "P3 Deep Impact (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
