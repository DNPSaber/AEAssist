using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Warrior;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 8217);
        plan.AllowBurstWindow("p5", 113217, 128217);
        plan.AllowBurstWindow("p5", 143552, 151552);
        plan.AllowBurstWindow("p5", 203552, 211552);
        plan.AllowBurstWindow("p5", 233217, 248217);
        plan.AllowBurstWindow("p5", 263552, 271552);
        plan.AllowBurstWindow("p5", 323552, 331552);
        plan.AllowBurstWindow("p5", 353217, 363552);

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（首轮连击死刑开铁壁）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（首轮连击死刑补原初的血气）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_39880_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（二段致命死刑开死斗硬吃）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Holmgang (invuln) [tank swap]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p5_40115_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 普攻连段（踩塔前后高伤平A开复仇）", "P5 unknown_9cb3 (Physical Tankbuster / High) - Damnation (major personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40115_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 普攻连段（踩塔收尾平A开原初的血气）", "P5 unknown_9cb3 (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [finale, 2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 潘多拉魔盒（致命全团AOE交雪仇）", "P5 Pandora's Box (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑（二轮地火致命AOE交摆脱护盾）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40115_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 普攻连段（死刑前平A开战栗抬血线）", "P5 unknown_9cb3 (Physical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [tank swap, 2 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（二轮连击死刑开铁壁）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（二轮连击死刑补原初的血气）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40115_11", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 普攻连段（光暗波涛后平A开原初的血气）", "P5 unknown_9cb3 (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap, 2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑（三轮地火致命AOE交雪仇）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40115_12", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 普攻连段（收尾高伤平A开复仇）", "P5 unknown_9cb3 (Physical Tankbuster / High) - Damnation (major personal mitigation) [finale, tank swap]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40312_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（三轮全团分摊致命AOE交摆脱护盾）", "P5 Akh Morn (Magical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
    }
}
