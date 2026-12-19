using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Paladin;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 14607, 22607);
        plan.AllowBurstWindow("p4", 74607, 89607);
        plan.AllowBurstWindow("p4", 134607, 142607);
        plan.AllowBurstWindow("p4", 194607, 209607);

        plan.OnMechanic("p4_45963_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 (中伤物理死刑) - 圣盾阵", "P4 Plummet (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魅亡之音 (高伤魔法全屏) - 雪仇", "P4 Killer Voice (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47048_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (魔法平A) - 圣盾阵", "P4 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_45963_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 (中伤物理死刑) - 圣盾阵", "P4 Plummet (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_47048_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (魔法平A) - 铁壁", "P4 Attack (Magical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45956_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魅亡之音 (高伤魔法全屏) - 武装戍卫", "P4 Killer Voice (Magical Raidwide / High) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47048_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (魔法平A) - 圣盾阵", "P4 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_45963_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 (中伤物理死刑) - 圣盾阵", "P4 Plummet (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_47048_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (魔法平A) - 圣盾阵", "P4 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_47048_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (魔法平A) - 圣盾阵", "P4 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_48039_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P4 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_45933_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("全场杀伤 (高伤魔法全屏) - 雪仇", "P4 Crowd Kill (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48039_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P4 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命的闭幕曲 (致命魔法全屏) - 神圣幕帘", "P4 Finale Fatale (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47048_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (魔法平A) - 圣盾阵", "P4 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_45977_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("血棘鞭打 (魔法死刑) - 干预支援搭档", "P4 Blood Lash (Magical Tankbuster / Low) - Intervention (co-tank mitigation) [2 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p4_45978_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("血棘鞭打 (魔法死刑) - 圣盾阵", "P4 Blood Lash (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_47235_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("音速流散 (致命魔法死刑) - 守护者", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47235_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("音速流散 (致命魔法死刑) - 圣盾阵叠减", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_45979_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("血棘鞭打 (魔法死刑) - 掩护救场", "P4 Blood Lash (Magical Tankbuster / Low) - Cover (ally protection) [4 hits]")
            .UseCommand("mit.ally.cover");
        plan.OnMechanic("p4_45977_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("血棘鞭打 (魔法死刑) - 圣盾阵", "P4 Blood Lash (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_45978_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("血棘鞭打 (魔法死刑) - 神圣领域无敌", "P4 Blood Lash (Magical Tankbuster / Low) - Hallowed Ground (invuln) [3 hits]")
            .UseCommand("mit.self.hallowed_ground");
        plan.OnMechanic("p4_45979_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("血棘鞭打 (魔法死刑) - 干预支援搭档", "P4 Blood Lash (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p4_45983_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("音速集聚 (高伤魔法全屏) - 雪仇", "P4 Ultrasonic Amp (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47235_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("音速流散 (致命魔法死刑) - 铁壁", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47235_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("音速流散 (致命魔法死刑) - 圣盾阵叠减", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_47048_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (魔法平A) - 干预支援搭档", "P4 Attack (Magical Tankbuster / Low) - Intervention (co-tank mitigation) [3 hits]")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("血锁牢狱 (高伤魔法全屏) - 武装戍卫", "P4 Bloody Bondage (Magical Raidwide / High) - Passage of Arms (party mitigation) [2 hits]")
            .UseCommand("mit.party.passage_of_arms")
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47048_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (魔法平A) - 圣盾阵", "P4 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_47048_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (魔法平A) - 圣盾阵", "P4 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_45987_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("爆炸 (高伤魔法死刑) - 圣盾阵", "P4 Explosion (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p4_47048_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (魔法平A) - 干预支援搭档", "P4 Attack (Magical Tankbuster / Low) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention");
        plan.OnMechanic("p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("粗暴之雨 (中伤魔法全屏) - 雪仇", "P4 Brutal Rain (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48039_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (物理平A) - 圣盾阵", "P4 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
    }
}
