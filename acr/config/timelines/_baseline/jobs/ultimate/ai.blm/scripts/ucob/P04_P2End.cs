using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.BlackMage;

public sealed class P04_P2EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2-end");

        plan.OnMechanic("p2-end_9940_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 退场核爆吐息（转场接敌前开魔罩保命）", "P2 Flare Breath (Magical Tankbuster / Lethal) - Manaward (personal shield) [intermission, tank swap]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
    }
}
