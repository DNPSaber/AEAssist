using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Paladin;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6670, 77913);
        plan.AllowBurstWindow("p6", 77913, 92913);
        plan.AllowBurstWindow("p6", 134579, 142579);
        plan.AllowBurstWindow("p6", 197913, 212913);
        plan.AllowBurstWindow("p6", 317913, 332913);
        plan.AllowBurstWindow("p6", 374579, 382579);

        plan.OnMechanic("p6_19083_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 攻击（静止/行动期间物理平A交圣盾阵）", "P6 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p6_18528_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 污名神判（未来观测α高伤死刑交圣盾阵）", "P6 Plaint of Obloquy (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p6_18530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 连带神判（未来观测α全团分摊开神圣幕帘）", "P6 Plaint of Solidarity (Magical Raidwide / High) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil");
        plan.OnMechanic("p6_18579_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 加重诛罚（第一轮前置死刑交圣盾阵）", "P6 Ordained Capital Punishment (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 诛罚（第一轮致命魔法死刑开警戒）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 诛罚（第一轮致命魔法死刑叠圣盾阵）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p6_19083_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 攻击（物理平A开壁垒）", "P6 Attack (Physical Tankbuster / Low) - Bulwark (guaranteed block)")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18530_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 连带神判（未来观测β全团分摊开武装戍卫，兼顾正义之跃）", "P6 Plaint of Solidarity (Magical Raidwide / High) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms");
        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 加重诛罚（第二轮致命魔法死刑开铁壁）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 加重诛罚（第二轮致命魔法死刑叠圣盾阵）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p6_18577_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 诛罚（第二轮致命魔法死刑开神圣领域无敌单吃）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Hallowed Ground (invuln) [tank swap]")
            .UseCommand("mit.self.hallowed_ground");
        plan.OnMechanic("p6_19083_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 攻击（物理平A开壁垒）", "P6 Attack (Physical Tankbuster / Low) - Bulwark (guaranteed block) [3 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 株连（第一轮大审判致命AOE交雪仇）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 加重诛罚（第三轮致命魔法死刑开警戒）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 加重诛罚（第三轮致命魔法死刑叠圣盾阵）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p6_18577_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 诛罚（第三轮致命魔法死刑支援搭档交干预）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p6_18577_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 诛罚（第三轮致命魔法死刑补圣盾阵）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 株连（第二轮大审判致命AOE开神圣幕帘）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_19083_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 攻击（狂暴前物理平A交圣盾阵）", "P6 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
    }
}
