using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Gunbreaker;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1_48039_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (死刑物理/高伤) · 伪装减伤", "P1 Attack (Physical Tankbuster / High) - Camouflage (personal mitigation & parry) [tank swap]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魅亡之音 (全屏魔法/高伤) · 雪仇团减", "P1 Killer Voice (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48039_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (死刑物理/低伤) · 极光续命", "P1 Attack (Physical Tankbuster / Low) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45951_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("硬核之声 (死刑魔法/致死) · 铁壁减伤", "P1 Hardcore (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("硬核之声 (死刑魔法/致死) · 刚玉之心", "P1 Hardcore (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48039_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (死刑物理/中伤) · 大星云减伤", "P1 Attack (Physical Tankbuster / Medium) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48039_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (死刑物理/低伤) · 超火流星", "P1 Attack (Physical Tankbuster / Low) - Superbolide (invuln)")
            .UseCommand("mit.self.superbolide");
        plan.OnMechanic("p1_48039_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (死刑物理/低伤) · 刚玉之心", "P1 Attack (Physical Tankbuster / Low) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45926_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("施虐的尖啸 (全屏魔法/高伤) · 光之心魔法团减", "P1 Sadistic Screech (Magical Raidwide / High) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
    }
}
