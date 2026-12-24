using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Warrior;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end_9940_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 退场核爆吐息（致命死刑开铁壁）", "P2 Flare Breath (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2-end_9940_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 退场核爆吐息（致命死刑补原初的直觉）", "P2 Flare Breath (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
