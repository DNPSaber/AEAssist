using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Warrior;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_46085_1", TimelineAnchor.Impact, leadMs: 764, windowMs: 2000)
            .Note("开场平A换坦 (高伤物理) · 原初的血气", "P1 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [opener, tank swap, 2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (致死物理全屏AOE) · 雪仇团减", "P1 Crown of Arcadia (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46085_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("换坦平A (高伤物理) · 铁壁覆罩", "P1 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46085_3", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("换坦平A (高伤物理) · 原初的血气", "P1 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap, 2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46107_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("重打击与重斩波 (高伤物理连击AOE) · 摆脱团队护盾", "P1 Heavy Weight (Physical Raidwide / High) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
    }
}
