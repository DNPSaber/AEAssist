using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Warrior;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 68172);
        plan.AllowBurstWindow("p3", 105432, 113432);

        plan.OnMechanic("p3_40276_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑暗爆炎（一运分散死刑开铁壁）", "P3 Dark Fire III (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40276_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 黑暗爆炎（一运分散死刑补原初的血气）", "P3 Dark Fire III (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40277_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑暗神圣（一运收尾致命AOE交雪仇）", "P3 Unholy Darkness (Magical Raidwide / Lethal) - Reprisal (party mitigation) [finale]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40235_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 罪熔毁（一运后开原初的血气）", "P3 Sinbound Meltdown (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting");
        plan.OnMechanic("p3_40264_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 攻击（脉冲星前平A开战栗抬血线）", "P3 Attack (Magical Tankbuster / Medium) - Thrill of Battle (max HP & healing boost)")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 黑色光环（二运前死刑开原初的血气）", "P3 Black Halo (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting");
        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 黑色光环（二运前致命死刑开死斗硬吃）", "P3 Black Halo (Physical Tankbuster / Lethal) - Holmgang (invuln)")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p3_40264_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（碎灵一击前平A开复仇）", "P3 Attack (Magical Tankbuster / Medium) - Damnation (major personal mitigation)")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40182_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 暗夜舞蹈（二运拉线致命死刑开铁壁）", "P3 Darkest Dance (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40182_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 暗夜舞蹈（二运拉线致命死刑补原初的血气）", "P3 Darkest Dance (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 脉冲星震波（二轮致命全团AOE交雪仇）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40335_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 记忆终结（P3狂暴前致命AOE交摆脱护盾）", "P3 Memory's End (Magical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off");
    }
}
