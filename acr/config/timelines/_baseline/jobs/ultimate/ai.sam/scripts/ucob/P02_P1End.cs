using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Samurai;

public sealed class P02_P1EndScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-end");

        plan.AllowBurstWindow("p1-end", 0, 4_355);

        plan.OnMechanic("p1-end_9912_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1-End 天崩地裂（上天高伤AOE交天眼通自保）", "P1-End Heavensfall (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu");
    }
}
