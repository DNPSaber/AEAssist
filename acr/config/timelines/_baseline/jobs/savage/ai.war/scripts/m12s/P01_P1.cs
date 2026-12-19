using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Warrior;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手 (致死魔法全屏AOE) · 雪仇团减", "P1 The Fixer (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46230_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("致命灾变三连死刑 · 复仇40%覆罩全段", "P1 Mortal Slayer (Magical Tankbuster / High) - Damnation (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命灾变末段 (致死魔法死刑) · 铁壁叠减", "P1 Mortal Slayer (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46291_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("灾变后平A · 原初的血气吸血", "P1 Attack (Magical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("细胞轰炸 (致死魔法全屏AOE) · 雪仇团减", "P1 Fourth-wall Fusion (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("脏腑爆裂 (致死魔法死刑) · 死斗硬吃兜底", "P1 Visceral Burst (Magical Tankbuster / Lethal) - Holmgang (invuln) [2 hits]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手二轮 (致死魔法全屏AOE) · 摆脱团队护盾", "P1 The Fixer (Magical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("细胞爆炸一段 (高伤魔法死刑) · 原初的血气", "P1 Dramatic Lysis (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46260_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("细胞爆炸二三段 (高伤魔法死刑) · 复仇40%覆罩", "P1 Dramatic Lysis (Magical Tankbuster / High) - Damnation (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46291_10", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("细胞爆炸后平A · 原初的血气自持", "P1 Attack (Magical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
