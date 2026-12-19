using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Paladin;

/// <summary>妖星乱舞绝境战 P1 凯夫卡：物理顺劈与死刑减伤分配。</summary>
public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_49746_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("开场物理重击：壁垒替代缺忠义值圣盾阵", "P1 Attack (Physical Tankbuster / High) - Bulwark (guaranteed block) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("恶狠狠毁荡：极致防御应对致命魔法死刑", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("恶狠狠毁荡：圣盾阵叠加自减", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_49746_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：干预支援副坦", "P1 Attack (Physical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p1_50401_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("恶狠狠毁荡：铁壁应对魔法死刑", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49746_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P1 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_49746_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P1 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("爆炸多段致命：圣光幕帘提供团盾", "P1 Explosion (Magical Multi-Hit / Lethal) - Divine Veil (party shield) [4 hits]")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("爆炸多段致命：武装戍卫覆盖全队", "P1 Explosion (Magical Multi-Hit / Lethal) - Passage of Arms (party mitigation) [4 hits]")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49746_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P1 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_49746_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P1 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("制裁之光：雪仇覆盖全屏 AOE", "P1 Light of Judgment (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49746_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：干预支援副坦", "P1 Attack (Physical Tankbuster / High) - Intervention (co-tank mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("超驱动：神圣领域无敌吃死刑", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Hallowed Ground (invuln) [tank swap, 3 hits]")
            .UseCommand("mit.self.hallowed_ground");
        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("超驱动：圣盾阵兜底（接后续物理顺劈）", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_49746_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理重击：圣盾阵减伤", "P1 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_49746_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理重击：圣盾阵减伤", "P1 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("恶狠狠毁荡：干预支援副坦", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("恶狠狠毁荡：圣盾阵减伤", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_49746_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理重击：壁垒吃高伤物理死刑", "P1 Attack (Physical Tankbuster / High) - Bulwark (guaranteed block) [tank swap, 4 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49746_11", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理重击：圣盾阵减伤", "P1 Attack (Physical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 5 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_47791_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强重力：干预支援副坦", "P1 Gravity III (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p1_49746_12", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P1 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("制裁之光：雪仇覆盖全屏 AOE", "P1 Light of Judgment (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49746_13", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：干预支援副坦", "P1 Attack (Physical Tankbuster / Medium) - Intervention (co-tank mitigation) [3 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("超驱动：极致防御覆盖致命魔法死刑及后续顺劈", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sentinel");
        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("超驱动：圣盾阵叠加自减", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_49746_15", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P1 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_49746_16", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P1 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_49746_17", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P1 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_49746_18", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：干预支援副坦", "P1 Attack (Physical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
    }
}
