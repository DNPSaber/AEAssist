using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Paladin;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 37397);
        plan.AllowBurstWindow("p4", 82397, 90397);
        plan.AllowBurstWindow("p4", 142397, 157397);

        plan.OnMechanic("p4_46545_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限浪波 (魔法死刑) - 圣盾阵", "P4 Xtreme Wave (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_46546_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限浪波 (魔法死刑) - 干预支援搭档", "P4 Xtreme Wave (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p4_44487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("混合爆破 (中伤魔法全屏) - 雪仇", "P4 Scathing Steam (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46546_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限浪波 (魔法死刑) - 圣盾阵", "P4 Xtreme Wave (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_46546_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限浪波 (魔法死刑) - 圣盾阵", "P4 Xtreme Wave (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_44487_3", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("混合爆破 (中伤魔法全屏) - 武装戍卫", "P4 Scathing Steam (Magical Raidwide / Medium) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46546_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限浪波 (魔法死刑) - 圣盾阵", "P4 Xtreme Wave (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_46546_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限浪波 (中伤魔法死刑) - 圣盾阵", "P4 Xtreme Wave (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_46546_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限浪波 (魔法死刑) - 圣盾阵", "P4 Xtreme Wave (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_48639_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P4 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_48640_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 壁垒", "P4 Attack (Physical Tankbuster / Low) - Bulwark (guaranteed block) [2 hits]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48639_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P4 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_48640_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P4 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_48639_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 干预支援搭档", "P4 Attack (Physical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p4_48640_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P4 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_48639_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P4 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_48640_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P4 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_48639_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P4 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_48640_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 干预支援搭档", "P4 Attack (Physical Tankbuster / Low) - Intervention (co-tank mitigation) [2 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限火蛇夺浪 (致命魔法全屏) - 神圣幕帘", "P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46511_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限水蛇夺浪 (高伤魔法全屏) - 雪仇", "P4 Xtreme Watersnaking (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48639_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P4 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_46585_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("立式火浪 (高伤魔法死刑) - 铁壁", "P4 Vertical Blast (Magical Tankbuster / High) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46586_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("立式水浪 (致命魔法死刑) - 守护者", "P4 Vertical Plunge (Magical Tankbuster / Lethal) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46586_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("立式水浪 (致命魔法死刑) - 圣盾阵叠减", "P4 Vertical Plunge (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_48639_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 圣盾阵", "P4 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_48639_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 壁垒", "P4 Attack (Physical Tankbuster / Medium) - Bulwark (guaranteed block)")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46577_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪急转 (中伤魔法死刑) - 圣盾阵", "P4 Blasting Snap (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_48640_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (中伤物理平A) - 神圣领域无敌", "P4 Attack (Physical Tankbuster / Medium) - Hallowed Ground (invuln)")
            .UseCommand("mit.self.hallowed_ground");
        plan.OnMechanic("p4_48639_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 干预支援搭档", "P4 Attack (Physical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
    }
}
