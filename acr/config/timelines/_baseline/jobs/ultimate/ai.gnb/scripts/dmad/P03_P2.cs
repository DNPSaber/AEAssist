using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Gunbreaker;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46417, 61417);
        plan.AllowBurstWindow("p2", 106417, 114417);
        plan.AllowBurstWindow("p2", 166417, 168746);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P2 终末双腕物理死刑（铁壁减伤）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 终末双腕物理死刑（刚玉之心补强）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_49746_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 终末双腕后物理攻击（星云高额减伤）", "P2 Attack (Physical Tankbuster / High) - Great Nebula (major personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 遗弃末世全屏AOE（雪仇群体减伤）", "P2 Forsaken (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_49746_2", TimelineAnchor.Impact, leadMs: 3200, windowMs: 2000)
            .Note("P2 咏唱危机前物理攻击（伪装长效物理减伤）", "P2 Attack (Physical Tankbuster / High) - Camouflage (personal mitigation & parry) [tank swap, 5 hits]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_49746_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 咏唱危机前物理攻击（极光持续恢复）", "P2 Attack (Physical Tankbuster / High) - Aurora (regen) [tank swap, 5 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47808_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 咏唱危机·驱动AOE（光之心全队魔法减伤）", "P2 Spelldriver (Magical Raidwide / High) - Heart of Light (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47809_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 第一轮咏唱危机死刑（刚玉之心单体减伤）", "P2 Spellscatter (Magical Tankbuster / High) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47810_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 中段咏唱危机·波动（刚玉之心减伤）", "P2 Spellwave (Magical Tankbuster / High) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47809_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 咏唱危机·散碎（极光续航回血）", "P2 Spellscatter (Magical Tankbuster / High) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47810_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 末段咏唱危机·波动（刚玉之心减伤）", "P2 Spellwave (Magical Tankbuster / High) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 制裁之光全屏AOE（雪仇覆盖团队伤害）", "P2 Light of Judgment (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_49746_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 制裁之光后物理重击（刚玉之心减伤）", "P2 Attack (Physical Tankbuster / High) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 破坏之翼魔法死刑（极光覆盖后续连段回血）", "P2 Wings of Destruction (Magical Tankbuster / Lethal) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 1800, windowMs: 2000)
            .Note("P2 破坏之翼魔法死刑（刚玉之心减伤）", "P2 Wings of Destruction (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P2 收尾终末双腕物理死刑（星云高额减伤）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [finale]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 收尾终末双腕物理死刑（铁壁叠加减伤）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [finale]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P2 收尾终末双腕物理死刑（伪装补充物理减伤）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Camouflage (personal mitigation & parry) [finale]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
    }
}
