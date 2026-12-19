using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Warrior;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 45386);
        plan.AllowBurstWindow("p2", 90386, 94889);

        plan.OnMechanic("p2_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("惊涛骇浪 (上天期间击退) · 亲疏自行防击退", "P2 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深海冲击 (致死物理死刑) · 铁壁", "P2 Deep Impact (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_44486_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("深海冲击 (致死物理死刑) · 原初的血气", "P2 Deep Impact (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (全屏魔法AOE) · 雪仇团减", "P2 Divers' Dare (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_48640_4", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("深海后平A换坦 (高伤物理) · 战栗抬一击线", "P2 Attack (Physical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [tank swap, 2 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限炫技 (上天致死全屏AOE) · 摆脱自身施放团队护盾", "P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
    }
}
