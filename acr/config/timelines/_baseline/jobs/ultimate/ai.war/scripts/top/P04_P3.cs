using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Warrior;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 41977, 49977);
        plan.AllowBurstWindow("p3", 104071, 119071);

        plan.OnMechanic("p3_31744_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击（你好世界后平A开原初的血气）", "P3 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap, 4 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31574_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误：同步（一轮分摊连线AOE交雪仇）", "P3 Critical Synchronization Bug (Magical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（二轮传毒前平A开铁壁）", "P3 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击（二轮传毒后平A开原初的血气）", "P3 Attack (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（三轮传毒后平A开复仇）", "P3 Attack (Physical Tankbuster / Medium) - Damnation (major personal mitigation) [3 hits]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击（四轮传毒后平A开原初的血气）", "P3 Attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap, 4 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误（收尾致命全团AOE交雪仇）", "P3 Critical Error (Magical Raidwide / Lethal) - Reprisal (party mitigation) [finale]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 攻击（狂暴前平A开战栗抬血线）", "P3 Attack (Physical Tankbuster / Medium) - Thrill of Battle (max HP & healing boost) [3 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击（转场前平A开原初的血气）", "P3 Attack (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [pre-intermission]")
            .UseCommand("mit.self.bloodwhetting");
    }
}
