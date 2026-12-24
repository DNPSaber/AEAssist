using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Warrior;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31699, 44024);
        plan.AllowBurstWindow("p3", 44024, 59024);
        plan.AllowBurstWindow("p3", 70830, 78830);
        plan.AllowBurstWindow("p3", 130830, 138492);

        plan.OnMechanic("p3_11107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 山崩（泰坦首轮死刑开铁壁）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11107_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 山崩（泰坦首轮死刑补原初的直觉）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_11111_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 大怒震（流沙后AOE交雪仇）", "P3 Upheaval (Magical Raidwide / Medium) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11288_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 怒震（多段全团AOE交摆脱护盾）", "P3 Tumult (Magical Multi-Hit / Medium) - Shake It Off (party shield) [15 hits]")
            .UseCommand("mit.party.shake_it_off")
            .RetryUntilWindowEnd()
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11107_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 山崩（二轮致命死刑开铁壁）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_11107_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 山崩（二轮致命死刑补原初的直觉）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_11106_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 碎岩（狂暴前高伤顺劈开复仇）", "P3 Rock Buster (Physical Tankbuster / High) - Damnation (major personal mitigation)")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd();
    }
}
