using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Gunbreaker;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 37091, 45091);
        plan.AllowBurstWindow("p3", 97091, 112091);

        plan.OnMechanic("p3_45933_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("全场杀伤 (全屏魔法/高伤) · 光之心魔法团减", "P3 Crowd Kill (Magical Raidwide / High) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48039_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (死刑物理/低伤) · 刚玉之心", "P3 Attack (Physical Tankbuster / Low) - Heart of Corundum (personal mitigation) [3 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命的闭幕曲 (全屏魔法/致死) · 雪仇团减", "P3 Finale Fatale (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47048_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑魔法/低伤) · 极光续命", "P3 Attack (Magical Tankbuster / Low) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45970_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("以太流失 (死刑魔法/高伤) · 刚玉之心", "P3 Aetherletting (Magical Tankbuster / High) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("硬核之声 (死刑魔法/致死) · 铁壁减伤", "P3 Hardcore (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45951_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("硬核之声 (死刑魔法/致死) · 刚玉之心", "P3 Hardcore (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48039_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (死刑物理/低伤) · 伪装减伤", "P3 Attack (Physical Tankbuster / Low) - Camouflage (personal mitigation & parry) [3 hits]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48039_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (死刑物理/低伤) · 刚玉之心", "P3 Attack (Physical Tankbuster / Low) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("贪欲无厌 (全屏魔法/高伤) · 雪仇团减", "P3 Insatiable Thirst (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48039_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (死刑物理/低伤) · 大星云减伤", "P3 Attack (Physical Tankbuster / Low) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("施虐的尖啸 (全屏魔法/高伤) · 光之心魔法团减", "P3 Sadistic Screech (Magical Raidwide / High) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47048_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑魔法/低伤) · 极光续命", "P3 Attack (Magical Tankbuster / Low) - Aurora (regen) [5 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
    }
}
