using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Warrior;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end", "p5");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 15446);
        plan.AllowBurstWindow("p4", 25371, 33371);

        plan.OnMechanic("p4_25369_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 光翼闪（救奥尔什方首轮死刑开原初的血气）", "P4 Brightwing (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_25369_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 光翼闪（二轮死刑开战栗抬血线）", "P4 Brightwing (Magical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [2 hits]")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_25316_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 纯洁心灵（致命全团AOE交雪仇）", "P4 Pure of Heart (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
