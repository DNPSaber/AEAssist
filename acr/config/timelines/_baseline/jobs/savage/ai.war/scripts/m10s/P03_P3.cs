using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Warrior;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 3497);
        plan.AllowBurstWindow("p3", 55497, 70497);
        plan.AllowBurstWindow("p3", 115497, 123497);

        plan.OnMechanic("p3_46586_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("立式水浪 (致死魔法死刑) · 原初的血气", "P3 Vertical Plunge (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46586_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("立式水浪 (致死魔法死刑) · 死斗硬吃兜底", "P3 Vertical Plunge (Magical Tankbuster / Lethal) - Holmgang (invuln)")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p3_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (双体高伤魔法AOE) · 雪仇团减", "P3 Divers' Dare (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48640_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("水蛇后平A · 原初的血气自持", "P3 Attack (Physical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48639_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("空中旋火前平A · 原初的血气自持", "P3 Attack (Physical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47390_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("腾火踏浪连击 (高伤魔法死刑) · 复仇40%覆罩全段", "P3 Hot Aerial (Magical Tankbuster / High) - Damnation (major personal mitigation)")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48639_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("双体击退攻击 · 亲疏自行防击退", "P3 Attack (Physical Knockback / Medium) - Arm's Length (knockback immunity) [2 hits]")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (全屏魔法AOE) · 雪仇团减", "P3 Cutback Blaze (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深海冲击 (致死物理死刑) · 铁壁覆罩并衔接平A", "P3 Deep Impact (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_44486_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("深海冲击 (致死物理死刑) · 原初的血气", "P3 Deep Impact (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46564_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("腾水踏浪 (转场前死刑) · 战栗抬一击线", "P3 Deep Aerial (Magical Tankbuster / Medium) - Thrill of Battle (max HP & healing boost) [pre-intermission]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
    }
}
