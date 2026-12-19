using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Warrior;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73898, 88898);
        plan.AllowBurstWindow("p4", 133898, 141898);
        plan.AllowBurstWindow("p4", 193898, 208898);
        plan.AllowBurstWindow("p4", 253898, 261898);

        plan.OnMechanic("p4_49744_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 攻击（双BOSS开场平A开原初的血气）", "P4 Attack (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [opener, 4 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49744_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 攻击（平A段开战栗抬血线）", "P4 Attack (Physical Tankbuster / Medium) - Thrill of Battle (max HP & healing boost) [6 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47858_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 全团AOE（高伤全团伤害交雪仇）", "P4 _rsv_47858_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命死刑（首轮死刑开铁壁）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 致命死刑（首轮死刑补原初的血气）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47861_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命死刑（换T死刑开复仇）", "P4 _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Damnation (major personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49746_8", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 攻击（平A段给搭档原初的闪光）", "P4 Attack (Physical Tankbuster / Medium) - Nascent Flash (co-tank mitigation)")
            .UseCommand("mit.ally.nascent_flash")
            .Confirm("nascent-flash", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命多段AOE（全团连击交雪仇）", "P4 _rsv_47864_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [8 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 致命死刑（二轮死刑开原初的血气）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49744_10", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 攻击（中段平A开原初的血气）", "P4 Attack (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49746_15", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 攻击（中段平A开战栗抬血线）", "P4 Attack (Physical Tankbuster / Medium) - Thrill of Battle (max HP & healing boost) [2 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命死刑（三轮死刑开铁壁）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 致命死刑（三轮死刑补原初的血气）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命多段AOE（后段多段分摊交雪仇）", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [3 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 致命死刑（四轮死刑开原初的血气）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 致命死刑（四轮死刑同步开死斗硬吃）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Holmgang (invuln)")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p4_49744_17", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 攻击（后段平A开战栗抬血线）", "P4 Attack (Physical Tankbuster / Medium) - Thrill of Battle (max HP & healing boost) [2 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命死刑（收尾强袭开铁壁）", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [finale]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 致命死刑（收尾强袭补原初的血气）", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [finale]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47875_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命全团AOE（狂暴前AOE交雪仇）", "P4 _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47856_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 致命死刑（转场前双T死刑开复仇）", "P4 _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Damnation (major personal mitigation) [pre-intermission]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
    }
}
