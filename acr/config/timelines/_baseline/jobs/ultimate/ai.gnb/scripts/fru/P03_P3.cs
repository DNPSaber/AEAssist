using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Gunbreaker;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 68172);
        plan.AllowBurstWindow("p3", 105432, 113432);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 时间压缩·绝AOE（光之心全队魔法减伤）", "P3 Ultimate Relativity (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40276_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P3 黑暗爆炎死刑（星云高额魔法减伤）", "P3 Dark Fire III (Magical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40276_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P3 黑暗爆炎死刑（刚玉之心减伤回血）", "P3 Dark Fire III (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40277_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 时间压缩·绝末端分摊/神圣（雪仇覆盖高额群体伤害）", "P3 Unholy Darkness (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40235_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 罪熔毁点名阶段（刚玉之心单体减伤）", "P3 Sinbound Meltdown (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P3 黑色光环物理死刑（铁壁减伤）", "P3 Black Halo (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("P3 黑色光环物理死刑（刚玉之心补强）", "P3 Black Halo (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40264_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 二运前平A（极光自回稳血）", "P3 Attack (Magical Tankbuster / Medium) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40182_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P3 暗夜舞蹈引导物理死刑（伪装物理减伤）", "P3 Darkest Dance (Physical Tankbuster / Lethal) - Camouflage (personal mitigation & parry)")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40182_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 暗夜舞蹈引导物理死刑（刚玉之心减伤）", "P3 Darkest Dance (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 脉冲星震波AOE（雪仇群体减伤）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40264_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 记忆终结前平A（极光恢复）", "P3 Attack (Magical Tankbuster / Medium) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40335_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 记忆终结狂暴AOE（光之心全队魔法减伤）", "P3 Memory's End (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
    }
}
