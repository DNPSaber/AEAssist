using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Warrior;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 37397);
        plan.AllowBurstWindow("p4", 82397, 90397);
        plan.AllowBurstWindow("p4", 142397, 157397);

        plan.OnMechanic("p4_46545_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("极限浪波初段 · 原初的血气", "P4 Xtreme Wave (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46545_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限浪波连续AOE · 雪仇团减", "P4 Xtreme Wave (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46546_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("极限浪波中段死刑 · 原初的血气", "P4 Xtreme Wave (Magical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48639_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("深海坟场后平A · 原初的血气自持", "P4 Attack (Physical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48640_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("空中旋火后平A · 战栗抬血线", "P4 Attack (Physical Tankbuster / Low) - Thrill of Battle (max HP & healing boost) [3 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48639_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("惊涛骇浪前平A · 原初的血气自持", "P4 Attack (Physical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46521_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (衔接后续极限蛇浪) · 摆脱团队护盾", "P4 Divers' Dare (Magical Raidwide / Medium) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限火蛇/水蛇夺浪 (致死魔法AOE) · 雪仇团减", "P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46586_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("立式水浪 (致死魔法死刑) · 铁壁", "P4 Vertical Plunge (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46585_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("立式火浪 (高伤魔法死刑) · 死斗硬吃兜底", "P4 Vertical Blast (Magical Tankbuster / High) - Holmgang (invuln)")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p4_46586_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("立式水浪 (致死魔法死刑) · 原初的血气", "P4 Vertical Plunge (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48639_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("狂暴前平A · 复仇覆罩", "P4 Attack (Physical Tankbuster / Medium) - Damnation (major personal mitigation)")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46577_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("火浪急转 (终盘死刑) · 原初的血气", "P4 Blasting Snap (Magical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [finale, 4 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
