using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Warrior;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_48639_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("赤热开场平A换坦 (高伤物理) · 战栗抬一击线", "P1 Attack (Physical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炽焰冲击 (致死物理死刑) · 铁壁覆罩并衔接后续平A", "P1 Hot Impact (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("炽焰冲击 (致死物理死刑) · 原初的血气", "P1 Hot Impact (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46523_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("浪顶炽火连击 (高伤魔法死刑) · 复仇覆罩全段", "P1 Flame Floater (Magical Tankbuster / High) - Damnation (major personal mitigation)")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48639_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("浪顶后平A换坦 (高伤物理) · 原初的血气", "P1 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap, 2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (全屏魔法AOE) · 雪仇团减", "P1 Cutback Blaze (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_48639_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("转阶段前平A (中伤物理) · 原初的血气自持", "P1 Attack (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
