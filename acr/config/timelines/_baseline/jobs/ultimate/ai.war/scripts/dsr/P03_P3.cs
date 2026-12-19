using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Warrior;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 49682, 57682);
        plan.HoldBurstWindow("p3", 64618, 84311);

        plan.OnMechanic("p3_26811_1", TimelineAnchor.Impact, leadMs: 1114, windowMs: 2000)
            .Note("P3 攻击（双龙眼开场平A开原初的血气）", "P3 attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [opener, tank swap, 4 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 苦闷怒嚎（开场全团AOE交雪仇）", "P3 Resentment (Magical Raidwide / High) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 幻象冲（首轮拉线死刑开原初的血气）", "P3 Mirage Dive (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26820_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 幻象冲（二轮拉线死刑开铁壁）", "P3 Mirage Dive (Physical Tankbuster / High) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26820_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 幻象冲（三轮拉线死刑开复仇）", "P3 Mirage Dive (Physical Tankbuster / High) - Damnation (major personal mitigation) [3 hits]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
    }
}
