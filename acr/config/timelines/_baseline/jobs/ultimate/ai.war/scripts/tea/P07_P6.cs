using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Warrior;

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

        plan.OnMechanic("p6_19083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 攻击（行动/静止命令前开铁壁减伤）", "P6 Attack (Physical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_19083_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 攻击（静止后平A开原初的勇猛）", "P6 Attack (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_19083_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 攻击（未来观测α前开战栗抬血线）", "P6 Attack (Physical Tankbuster / Low) - Thrill of Battle (max HP & healing boost) [3 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18528_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 污名神判（α收尾高伤死刑开复仇）", "P6 Plaint of Obloquy (Magical Tankbuster / High) - Damnation (major personal mitigation) [finale]")
            .UseCommand("mit.self.vengeance");
        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 诛罚（首轮致命死刑开铁壁）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 诛罚（首轮致命死刑补原初的勇猛）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 加重诛罚（二轮致命死刑开铁壁）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 加重诛罚（二轮致命死刑补原初的勇猛）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap, 3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18577_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 诛罚（二轮二段致命死刑开死斗硬吃）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Holmgang (invuln) [tank swap]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p6_19083_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 攻击（二轮死刑后平A开复仇）", "P6 Attack (Physical Tankbuster / Low) - Damnation (major personal mitigation) [3 hits]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 株连（圣魂致命分摊AOE交雪仇）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_19083_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 攻击（三轮死刑前平A开战栗抬血线）", "P6 Attack (Physical Tankbuster / Low) - Thrill of Battle (max HP & healing boost) [3 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 加重诛罚（三轮致命死刑开原初的勇猛）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap, 3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 株连（狂暴前二轮致命分摊AOE交摆脱护盾）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
    }
}
