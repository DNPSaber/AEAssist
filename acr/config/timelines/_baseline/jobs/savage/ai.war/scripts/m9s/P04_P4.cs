using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Warrior;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 14607, 22607);
        plan.AllowBurstWindow("p4", 74607, 89607);
        plan.AllowBurstWindow("p4", 134607, 142607);
        plan.AllowBurstWindow("p4", 194607, 209607);

        plan.OnMechanic("p4_45963_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落二段 (双段物理死刑) · 铁壁覆罩", "P4 Plummet (Physical Tankbuster / Medium) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45963_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("掉落三段 (双段物理死刑) · 原初的血气", "P4 Plummet (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45926_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("施虐的尖啸 (全屏魔法AOE) · 雪仇团减", "P4 Sadistic Screech (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命的闭幕曲 (致死魔法AOE) · 摆脱团队护盾", "P4 Finale Fatale (Magical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47235_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("音速流散 (致死魔法死刑) · 铁壁覆罩", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45983_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("音速集聚 (高伤魔法分摊AOE) · 雪仇团减", "P4 Ultrasonic Amp (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45977_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("血棘鞭打连击 · 战栗抬血线", "P4 Blood Lash (Magical Tankbuster / Low) - Thrill of Battle (max HP & healing boost) [2 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47235_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("音速流散二轮 (致死魔法死刑) · 原初的血气", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47235_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("音速流散二轮 (致死魔法死刑) · 死斗硬吃兜底", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Holmgang (invuln)")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p4_47048_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("血锁牢狱后平A · 复仇覆罩", "P4 Attack (Magical Tankbuster / Low) - Damnation (major personal mitigation)")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45987_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("爆炸 (高伤魔法死刑) · 原初的血气", "P4 Explosion (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("粗暴之雨 (收尾AOE) · 雪仇团减", "P4 Brutal Rain (Magical Raidwide / Medium) - Reprisal (party mitigation) [finale]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
