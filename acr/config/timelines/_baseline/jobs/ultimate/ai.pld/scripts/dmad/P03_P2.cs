using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Paladin;

/// <summary>妖星乱舞绝境战 P2 终末双腕凯夫卡：双腕、驱动/波动与制裁之光减伤。</summary>
public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46417, 61417);
        plan.AllowBurstWindow("p2", 106417, 114417);
        plan.AllowBurstWindow("p2", 166417, 168746);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终末双腕：铁壁应对转阶段致命死刑", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终末双腕：圣盾阵叠加自减", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_49746_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理重击：干预支援副坦", "P2 Attack (Physical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("遗弃末世：圣光幕帘提供团盾", "P2 Forsaken (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_49746_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理重击：壁垒单吃高伤物理死刑", "P2 Attack (Physical Tankbuster / High) - Bulwark (guaranteed block) [tank swap, 5 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47806_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("光之波动：干预支援副坦", "P2 the Path of Light (Magical Tankbuster / Low) - Intervention (co-tank mitigation) [2 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p2_47809_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·散碎：圣盾阵覆盖后续波动高伤魔法死刑", "P2 Spellscatter (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_47831_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("过去终结：圣盾阵减伤", "P2 Past's End (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_47810_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·波动：干预支援副坦", "P2 Spellwave (Magical Tankbuster / High) - Intervention (co-tank mitigation) [2 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p2_47809_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·散碎：圣盾阵减伤", "P2 Spellscatter (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_47810_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·波动：干预支援副坦", "P2 Spellwave (Magical Tankbuster / High) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p2_47832_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("未来终结：雪仇覆盖多段高伤", "P2 Future's End (Magical Multi-Hit / High) - Reprisal (party mitigation) [5 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47809_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·散碎：干预支援副坦", "P2 Spellscatter (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p2_47810_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·波动：圣盾阵减伤", "P2 Spellwave (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_47808_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·驱动：武装戍卫覆盖全队", "P2 Spelldriver (Magical Raidwide / High) - Passage of Arms (party mitigation) [2 hits]")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47809_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·散碎：干预支援副坦", "P2 Spellscatter (Magical Tankbuster / High) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p2_47810_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·波动：圣盾阵减伤", "P2 Spellwave (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_47809_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·散碎：圣盾阵减伤", "P2 Spellscatter (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_47810_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·波动：干预支援副坦", "P2 Spellwave (Magical Tankbuster / High) - Intervention (co-tank mitigation) [2 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p2_47809_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·散碎：干预支援副坦", "P2 Spellscatter (Magical Tankbuster / High) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p2_47810_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·波动：圣盾阵减伤", "P2 Spellwave (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_47806_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("光之波动：圣盾阵减伤", "P2 the Path of Light (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_47810_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("咏唱危机·波动：干预支援副坦", "P2 Spellwave (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p2_49746_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P2 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("制裁之光：雪仇覆盖全屏 AOE", "P2 Light of Judgment (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_49746_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理重击：圣盾阵减伤", "P2 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_49746_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P2 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_49746_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P2 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("破坏之翼：极致防御覆盖致命魔法死刑", "P2 Wings of Destruction (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("破坏之翼：圣盾阵叠加自减", "P2 Wings of Destruction (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终末双腕：铁壁应对第二轮致命死刑", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终末双腕：圣盾阵叠加自减", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_49746_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：壁垒吃尾段物理伤害", "P2 Attack (Physical Tankbuster / Medium) - Bulwark (guaranteed block) [finale]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
    }
}
